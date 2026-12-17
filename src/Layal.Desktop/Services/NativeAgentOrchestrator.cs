using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Layal.Models;

namespace Layal.Services;

/// <summary>
/// Executes rule-planned local tasks without a language model. Every step is selected by the native
/// intent parser, sent through Layal's existing allow-listed tool executor, and verified where possible.
/// </summary>
public sealed class NativeAgentOrchestrator
{
    private const int MaximumPlanCommands = NativePlanProposalParser.MaximumCommands;
    // The dependency graph is capped at 12 command nodes. A file-creation node performs
    // its bounded read-back verification inside that node; verification is a second tool call,
    // not a separate DAG node.
    private const int MaximumPlanSteps = NativePlanDependencyGraph.MaximumNodes;
    private static readonly Regex ExplicitGoalSequenceSeparator = new(
        @"[\r\n]+",
        RegexOptions.CultureInvariant);
    private readonly NativeLanguageParser _parser;
    private readonly NativeLearningService _learning;
    private readonly AgentToolExecutor _tools;
    private readonly TaskHistoryService _history;

    public NativeAgentOrchestrator(
        NativeLanguageParser parser,
        NativeLearningService learning,
        AgentToolExecutor tools,
        TaskHistoryService history)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _learning = learning ?? throw new ArgumentNullException(nameof(learning));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _history = history ?? throw new ArgumentNullException(nameof(history));
    }

    public Task<AgentTaskRecord> RunTaskAsync(
        string goal,
        Func<string, string, CancellationToken, Task<bool>> confirm,
        Action<string> onEvent,
        CancellationToken cancellationToken,
        string interfaceLanguage = "ar",
        Func<string, CancellationToken, Task<IReadOnlyList<string>>>? proposeLocalPlan = null) =>
        RunTaskCoreAsync(
            goal,
            confirm,
            onEvent,
            cancellationToken,
            interfaceLanguage,
            proposeLocalPlan is null
                ? null
                : async (request, token) => NativePlanProposalParser.CreateSequential(
                    await proposeLocalPlan(request, token).ConfigureAwait(false)));

    public Task<AgentTaskRecord> RunTaskAsync(
        string goal,
        Func<string, string, CancellationToken, Task<bool>> confirm,
        Action<string> onEvent,
        CancellationToken cancellationToken,
        string interfaceLanguage,
        Func<string, CancellationToken, Task<NativePlanProposal>>? proposeLocalPlan) =>
        RunTaskCoreAsync(goal, confirm, onEvent, cancellationToken, interfaceLanguage, proposeLocalPlan);

    private async Task<AgentTaskRecord> RunTaskCoreAsync(
        string goal,
        Func<string, string, CancellationToken, Task<bool>> confirm,
        Action<string> onEvent,
        CancellationToken cancellationToken,
        string interfaceLanguage,
        Func<string, CancellationToken, Task<NativePlanProposal>>? proposeLocalPlan)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(goal);
        ArgumentNullException.ThrowIfNull(confirm);
        ArgumentNullException.ThrowIfNull(onEvent);

        var task = new AgentTaskRecord { Goal = goal.Trim(), Status = "Running" };
        var lastPersist = DateTimeOffset.MinValue;
        void Log(string message)
        {
            var line = $"{DateTimeOffset.Now:HH:mm:ss}  {message}";
            task.Events.Add(line);
            if (task.Events.Count > 300) task.Events.RemoveAt(0);
            task.UpdatedAt = DateTimeOffset.Now;
            if (DateTimeOffset.UtcNow - lastPersist >= TimeSpan.FromSeconds(2))
            {
                lastPersist = DateTimeOffset.UtcNow;
                _history.Upsert(task);
            }
            onEvent(line);
        }

        _history.Upsert(task);
        var verified = false;
        var allStepsVerified = true;
        var isArabic = !string.Equals(interfaceLanguage, "en", StringComparison.OrdinalIgnoreCase);
        var intentName = "Unknown";
        var outputs = new List<string>();
        var executionBudget = new NativePlanExecutionBudget();
        using var executionCancellation = executionBudget.CreateCancellationSource(cancellationToken);
        var executionToken = executionCancellation.Token;
        try
        {
            executionToken.ThrowIfCancellationRequested();
            Log("Native execution safety, allow-listed tools, per-action approvals, and result verification are active. No remote model or API will be used for this task.");

            if (_learning.TryTeachFromUtterance(goal, out var learnedMessage, interfaceLanguage))
            {
                task.Status = "Completed";
                task.Result = learnedMessage;
                intentName = "TeachAlias";
                Log("A user-directed command alias was saved to encrypted local learning state.");
                _learning.RecordExperience(intentName, task.Status, verified: true);
                _history.Upsert(task);
                return task;
            }

            var commandTexts = SplitGoalSequence(goal);
            if (commandTexts.Count == 0)
                throw new InvalidOperationException("The command sequence is empty or contains a dangling separator. Nothing was executed.");
            if (commandTexts.Count > MaximumPlanCommands)
                throw new InvalidOperationException($"The native planner supports at most {MaximumPlanCommands} explicit commands per task. Nothing was executed.");

            // Parse and plan the complete sequence before the first tool is called. One unknown
            // segment invalidates the whole sequence, so a partially understood goal cannot
            // trigger an earlier side effect.
            var commands = commandTexts.Select(text => _parser.Parse(text)).ToList();
            var plan = BuildCompleteVerifiedPlan(commands);
            var usedLocalPlanProposal = false;

            // The optional planner is consulted only for one genuinely unknown free-form request.
            // Explicit command sequences, known intents, and partially understood multi-line goals
            // are never rewritten by a model.
            if (plan.Count == 0 &&
                commandTexts.Count == 1 &&
                commands.Count == 1 &&
                commands[0].Intent == NativeIntent.Unknown &&
                proposeLocalPlan is not null)
            {
                executionToken.ThrowIfCancellationRequested();
                executionBudget.BeginPlannerCall();
                Log("The request is not a known native phrase. Asking the configured loopback-only local model for command text; no tool calls or raw tool arguments are accepted.");
                var proposedPlan = await proposeLocalPlan(goal.Trim(), executionToken).ConfigureAwait(false);
                var validatedProposal = ValidateProposedCommands(proposedPlan, goal);
                commands = validatedProposal.Select(item => item.Command).ToList();
                plan = BuildProposedVerifiedPlan(validatedProposal);
                if (plan.Count == 0)
                    throw new InvalidOperationException(
                        "The local model's proposed commands did not map completely to verified native capabilities. Nothing was executed.");

                usedLocalPlanProposal = true;
                Log("The local model proposed command text only. Every command passed the native parser and allow-listed planner before any action could start.");
            }

            intentName = usedLocalPlanProposal
                ? "ModelAssistedPlan"
                : commands.Count == 1 ? commands[0].Intent.ToString() : "Sequence";

            if (plan.Count == 0)
            {
                task.Status = "Failed";
                task.Result = UnsupportedIntentMessage(interfaceLanguage, commands.Count > 1);
                Log("At least one command has no verified native plan. The complete request was rejected before execution; no tool action was started and no model fallback was attempted for this explicit command sequence.");
                _learning.RecordExperience(intentName, task.Status, verified: false);
                _history.Upsert(task);
                return task;
            }

            if (plan.Count > MaximumPlanSteps)
                throw new InvalidOperationException($"The native planner supports at most {MaximumPlanSteps} plan steps. Nothing was executed.");

            if (commands.Count > 1)
                Log($"Parsed the complete request into {commands.Count} explicit commands; every command matched a verified native rule.");
            Log($"Native plan created: {plan.Count} bounded step(s).");
            foreach (var step in plan)
                Log("Planned: " + step.Description);

            var completedSideEffects = 0;
            var replanAttempts = 0;
            for (var stepIndex = 0; stepIndex < plan.Count; stepIndex++)
            {
                var step = plan[stepIndex];
                executionToken.ThrowIfCancellationRequested();
                executionBudget.EnsureWithinTimeBudget();
                Log("Starting native action: " + step.Description);
                string output;
                try
                {
                    executionBudget.BeginToolInvocation();
                    output = await _tools.ExecuteAsync(
                        step.ToolName, step.ArgumentsJson, confirm, Log, executionToken, keepReadDataLocal: true);
                }
                catch (Exception exception) when (
                    NativePlanReplanningPolicy.IsRecoverableFailure(exception) &&
                    NativePlanReplanningPolicy.CanReplanAfterFailure(
                        step.ToolName,
                        completedSideEffects,
                        replanAttempts,
                        proposeLocalPlan is not null))
                {
                    executionToken.ThrowIfCancellationRequested();
                    executionBudget.RecordPlanRevision();
                    replanAttempts++;
                    Log("A read-only planning/precondition step failed before any side effect. Requesting one bounded local replan; no tool calls or raw tool arguments are accepted directly from the model.");
                    var recoveryRequest =
                        "Original user goal:\n" + goal.Trim() +
                        "\n\nA read-only planning/precondition step could not be completed: " + step.Description +
                        "\nPropose a revised bounded list of command text using only details already present in the original goal. Do not invent targets or values.";
                    var localPlanner = proposeLocalPlan;
                    if (localPlanner is null)
                        throw new InvalidOperationException(
                            "The local planner is unavailable; no revised action was started.");

                    executionBudget.BeginPlannerCall();
                    var revisedProposal = await localPlanner(recoveryRequest, executionToken).ConfigureAwait(false);
                    executionBudget.EnsureWithinTimeBudget();
                    var revisedCommands = ValidateProposedCommands(revisedProposal, goal);
                    var revisedPlan = BuildProposedVerifiedPlan(revisedCommands);
                    if (revisedPlan.Count == 0 || revisedPlan.Count > MaximumPlanSteps)
                        throw new InvalidOperationException(
                            "The revised local plan did not map completely to bounded verified capabilities. No revised action was started.");

                    commands = revisedCommands.Select(item => item.Command).ToList();
                    plan = revisedPlan;
                    usedLocalPlanProposal = true;
                    intentName = "ModelAssistedPlanRecovery";
                    Log($"A revised plan passed the native parser and allow-list validation ({plan.Count} bounded step(s)).");
                    stepIndex = -1;
                    continue;
                }

                outputs.Add(output);
                Log($"Native action returned: {step.ToolName}.");

                if (IsDeclined(output))
                {
                    task.Status = "Stopped";
                    task.Result = output + Environment.NewLine + (isArabic
                        ? "لم تبدأ ليال أي خطوة تابعة بعد رفض الموافقة."
                        : "Layal did not start any dependent step after approval was declined.");
                    Log("The user declined the action. No dependent steps were started.");
                    _learning.RecordExperience(intentName, task.Status, verified: false);
                    _history.Upsert(task);
                    return task;
                }

                if (step.ToolName == "create_text_file" && output.StartsWith("File created: ", StringComparison.Ordinal))
                {
                    var relative = output["File created: ".Length..]
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                    if (!string.IsNullOrWhiteSpace(relative) && !task.Artifacts.Contains(relative, StringComparer.OrdinalIgnoreCase))
                        task.Artifacts.Add(relative);
                }
                else if (step.ToolName == "replace_text_in_file" && output.StartsWith("Updated file: ", StringComparison.Ordinal))
                {
                    var relative = output["Updated file: ".Length..]
                        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                    if (!string.IsNullOrWhiteSpace(relative) && !task.Artifacts.Contains(relative, StringComparer.OrdinalIgnoreCase))
                        task.Artifacts.Add(relative);
                }

                if (step.VerifyToolName is not null)
                {
                    executionBudget.BeginToolInvocation();
                    Log("Verifying the intended result locally: " + step.VerificationDescription);
                    var verification = await _tools.ExecuteAsync(
                        step.VerifyToolName, step.VerifyArgumentsJson ?? "{}", confirm, Log, executionToken, keepReadDataLocal: true);
                    var passed = !IsDeclined(verification) &&
                        (step.ExpectedText is null || MatchesExactReadBackContent(verification, step.ExpectedText));
                    if (!passed)
                    {
                        task.Status = "CompletedWithWarnings";
                        task.Result = string.Join(Environment.NewLine + Environment.NewLine, outputs) +
                            Environment.NewLine + Environment.NewLine +
                            (isArabic
                                ? "تعذر التحقق من النتيجة بعد التنفيذ. لم أعتبر المهمة مكتملة بالكامل."
                                : "The result could not be verified after execution. I did not mark the task as fully complete.");
                        Log("Verification did not pass. The action result is retained, but completion is not claimed.");
                        _learning.RecordExperience(intentName, task.Status, verified: false);
                        _history.Upsert(task);
                        return task;
                    }
                    outputs.Add(verification);
                    Log("Local verification passed.");
                }

                // Enforce the aggregate wall-clock limit after preserving the current action output.
                // If the last call consumed the remaining budget, the task must not be reported complete.
                executionBudget.EnsureWithinTimeBudget();
                if (!NativePlanReplanningPolicy.IsReadOnlyTool(step.ToolName))
                    completedSideEffects++;

                // Verification is a property of every planned step, not merely the last step.
                // Use an explicit plan flag rather than comparing user-facing English prose.
                var stepVerified = step.VerifyToolName is not null || step.ToolResultIsSufficientEvidence;
                allStepsVerified &= stepVerified;
            }

            executionBudget.EnsureWithinTimeBudget();
            task.Result = string.Join(Environment.NewLine + Environment.NewLine, outputs);
            task.Status = plan.Any(step => step.RequiresExternalOutcomeCheck) ? "CompletedWithWarnings" : "Completed";
            if (task.Status == "CompletedWithWarnings")
                task.Result += Environment.NewLine + Environment.NewLine +
                    (isArabic
                        ? "تم تنفيذ الإجراء المحلي، لكن النتيجة الخارجية (مثل تحميل صفحة أو ظهور تطبيق) لم تُرصد بصورة مستقلة."
                        : "The local action was dispatched, but its external outcome (such as a page loading or an application appearing) was not independently observed.");
            Log(task.Status == "Completed"
                ? "Native task completed with the available result verified."
                : "Native action was dispatched, but its external outcome still needs observation.");
            // A tool dispatch is not proof that an external application or website
            // reached the requested state. Keep that outcome explicitly unverified.
            verified = allStepsVerified && !plan.Any(step => step.RequiresExternalOutcomeCheck);
            _learning.RecordExperience(intentName, task.Status, verified);
            _history.Upsert(task);
            return task;
        }
        catch (AgentToolExecutionException ex)
        {
            task.Status = "Failed";
            var previousOutputs = outputs.Count == 0
                ? string.Empty
                : string.Join(Environment.NewLine + Environment.NewLine, outputs) + Environment.NewLine + Environment.NewLine;
            task.Result = previousOutputs + ex.Output;
            Log(ex.Message + " The task stopped; no dependent command was started.");
            _learning.RecordExperience(intentName, task.Status, verified: false);
            _history.Upsert(task);
            return task;
        }
        catch (OperationCanceledException)
        {
            var deadlineExpired = executionCancellation.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            task.Status = deadlineExpired ? "Failed" : "Cancelled";
            task.Result = deadlineExpired
                ? (isArabic
                    ? "تجاوزت المهمة حد التنفيذ البالغ 15 دقيقة؛ أُرسلت إشارة إلغاء إلى الأداة أو المخطط الجاري، ولم تبدأ أي خطوة تابعة جديدة."
                    : "The task exceeded its 15-minute execution limit. Cancellation was signalled to the active tool or planner, and no dependent step was started.")
                : (isArabic
                    ? "تم إلغاء المهمة. أي آثار اكتملت قبل الإلغاء موضحة في سجل التنفيذ، ولا يمكن التراجع تلقائيًا عن كل أثر خارجي."
                    : "The task was cancelled. Any effects completed before cancellation are listed in the execution log; external effects cannot always be rolled back automatically.");
            Log(deadlineExpired
                ? "Native task deadline expired. Cancellation was signalled; no new action will be started."
                : "Native task cancelled. No new action will be started.");
            _learning.RecordExperience(intentName, task.Status, verified: false);
            _history.Upsert(task);
            return task;
        }
        catch (Exception ex)
        {
            task.Status = "Failed";
            var previousOutputs = outputs.Count == 0
                ? string.Empty
                : string.Join(Environment.NewLine + Environment.NewLine, outputs) + Environment.NewLine + Environment.NewLine;
            task.Result = previousOutputs + ex.Message;
            Log("Native task failed: " + ex.Message);
            _learning.RecordExperience(intentName, task.Status, verified: false);
            _history.Upsert(task);
            return task;
        }
    }

    private List<ValidatedProposedCommand> ValidateProposedCommands(
        NativePlanProposal? proposedPlan,
        string originalGoal)
    {
        if (proposedPlan?.Commands is null ||
            proposedPlan.Commands.Count is < 1 or > NativePlanProposalParser.MaximumCommands)
            throw new InvalidOperationException(
                $"The local planner must return 1 to {NativePlanProposalParser.MaximumCommands} bounded commands.");

        var commands = new List<ValidatedProposedCommand>(proposedPlan.Commands.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var totalSteps = 0;
        foreach (var proposed in proposedPlan.Commands)
        {
            if (proposed is null ||
                string.IsNullOrWhiteSpace(proposed.Id) ||
                proposed.Id.Length > 32 ||
                proposed.Id.Any(character =>
                    !(character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-')) ||
                !ids.Add(proposed.Id))
                throw new InvalidOperationException("Every proposed command must have a unique bounded id.");

            var text = proposed.Command?.Trim();
            if (string.IsNullOrWhiteSpace(text) ||
                text.Length > NativePlanProposalParser.MaximumCommandCharacters ||
                text.Any(char.IsControl))
                throw new InvalidOperationException("A proposed command is empty, multi-line, oversized, or contains control characters.");

            if (proposed.DependsOn is null)
                throw new InvalidOperationException($"Plan command '{proposed.Id}' has a null dependency list.");

            var command = _parser.Parse(text);
            var commandPlan = CreatePlan(command);
            if (command.Intent == NativeIntent.Unknown ||
                !IsAllowedInModelProposedPlan(command.Intent) ||
                commandPlan.Count == 0)
                throw new InvalidOperationException(
                    "The local planner proposed an unsupported, high-impact, or ambiguous command. The complete plan was rejected before execution.");

            EnsureProposedArgumentsAreGrounded(command, originalGoal);
            totalSteps += commandPlan.Count;
            if (totalSteps > MaximumPlanSteps)
                throw new InvalidOperationException($"The local planner exceeded the {MaximumPlanSteps}-step native execution limit.");

            commands.Add(new ValidatedProposedCommand(proposed.Id, command, proposed.DependsOn.ToArray(), commandPlan));
        }

        // Validate missing dependencies and cycles before any tool approval or side effect.
        _ = BuildProposedVerifiedPlan(commands);
        return commands;
    }

    private static List<NativePlanStep> BuildProposedVerifiedPlan(
        IReadOnlyList<ValidatedProposedCommand> commands)
    {
        if (commands.Count == 0 || commands.Sum(item => item.Steps.Count) > MaximumPlanSteps)
            return new List<NativePlanStep>();

        var finalStepIds = commands.ToDictionary(
            item => item.Id,
            item => $"{item.Id}-{item.Steps.Count}",
            StringComparer.Ordinal);
        var nodes = new List<NativePlanDependencyNode<NativePlanStep>>();

        foreach (var command in commands)
        {
            for (var index = 0; index < command.Steps.Count; index++)
            {
                IReadOnlyList<string> dependencies;
                if (index > 0)
                {
                    dependencies = new[] { $"{command.Id}-{index}" };
                }
                else
                {
                    var resolved = new List<string>();
                    foreach (var dependency in command.DependsOn)
                    {
                        if (!finalStepIds.TryGetValue(dependency, out var finalStepId))
                            throw new InvalidOperationException(
                                $"Plan command '{command.Id}' depends on missing command '{dependency}'.");
                        resolved.Add(finalStepId);
                    }
                    dependencies = resolved;
                }

                nodes.Add(new NativePlanDependencyNode<NativePlanStep>(
                    $"{command.Id}-{index + 1}",
                    command.Steps[index],
                    dependencies));
            }
        }

        return NativePlanDependencyGraph.Order(nodes, MaximumPlanSteps)
            .Select(node => node.Value)
            .ToList();
    }

    private static void EnsureProposedArgumentsAreGrounded(
        NativeCommand command,
        string originalGoal)
    {
        // A model may translate phrasing, but it must not invent an operand that can
        // change the target or payload of an operation.
        var requiredValues = command.Intent switch
        {
            NativeIntent.ListWorkspaceFiles => new[] { command.Directory },
            NativeIntent.ReadTextFile => new[] { command.Path },
            NativeIntent.CreateTextFile => new[] { command.Path, command.Content },
            NativeIntent.ReplaceTextInFile => new[] { command.Path, command.OldText, command.Content },
            NativeIntent.FactCheckClaim => new[] { command.Query },
            NativeIntent.SearchWeb => new[] { command.Query },
            NativeIntent.OpenUrl or NativeIntent.NavigateBrowser => new[] { command.Url },
            NativeIntent.InspectWindowControls => new[] { command.WindowTitle },
            NativeIntent.SaveMemory => new[] { command.Title, command.Content },
            _ => Array.Empty<string?>()
        };

        foreach (var value in requiredValues)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;

            if (!originalGoal.Contains(value, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "The local planner introduced an argument that was not explicitly present in the user's request. The complete plan was rejected before execution; ask the user for the missing value instead of guessing.");
        }
    }

    private static bool IsAllowedInModelProposedPlan(NativeIntent intent) => intent is
        NativeIntent.CurrentTime or
        NativeIntent.SystemInfo or
        NativeIntent.WorkspaceInfo or
        NativeIntent.ListWorkspaceFiles or
        NativeIntent.ReadTextFile or
        NativeIntent.CreateTextFile or
        NativeIntent.ReplaceTextInFile or
        NativeIntent.FactCheckClaim or
        NativeIntent.SearchWeb or
        NativeIntent.OpenUrl or
        NativeIntent.NavigateBrowser or
        NativeIntent.ReadBrowserPage or
        NativeIntent.ListOpenWindows or
        NativeIntent.InspectWindowControls or
        NativeIntent.SaveMemory;

    private static List<NativePlanStep> BuildCompleteVerifiedPlan(IReadOnlyList<NativeCommand> commands)
    {
        var plan = new List<NativePlanStep>();
        foreach (var command in commands)
        {
            var commandPlan = CreatePlan(command);
            if (commandPlan.Count == 0)
                return new List<NativePlanStep>();
            plan.AddRange(commandPlan);
            if (plan.Count > MaximumPlanSteps)
                return new List<NativePlanStep>();
        }

        if (plan.Count == 0)
            return plan;

        // Preserve the current sequential semantics while validating every native plan
        // through the same bounded dependency-graph rules that future planners must use.
        var dependencyNodes = plan.Select((step, index) =>
            new NativePlanDependencyNode<NativePlanStep>(
                $"step-{index + 1}",
                step,
                index == 0 ? Array.Empty<string>() : new[] { $"step-{index}" }))
            .ToArray();

        return NativePlanDependencyGraph.Order(dependencyNodes, MaximumPlanSteps)
            .Select(node => node.Value)
            .ToList();
    }

    private static List<string> SplitGoalSequence(string goal)
    {
        var commands = ExplicitGoalSequenceSeparator.Split(goal)
            .Select(command => command.Trim())
            .ToList();

        // A line break is the only multi-command separator. Natural language connectors
        // and semicolons may be literal file/search/memory content, so they are never
        // interpreted as an instruction boundary.
        return commands.Count == 0 || commands.Any(string.IsNullOrWhiteSpace)
            ? new List<string>()
            : commands;
    }

    private static List<NativePlanStep> CreatePlan(NativeCommand command)
    {
        var plan = new List<NativePlanStep>();
        switch (command.Intent)
        {
            case NativeIntent.CurrentTime:
                plan.Add(new NativePlanStep("Read the current local time", "get_current_time", "{}",
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.SystemInfo:
                plan.Add(new NativePlanStep("Read non-sensitive system information", "get_system_info", "{}",
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.WorkspaceInfo:
                plan.Add(new NativePlanStep("Read approved workspace metadata", "get_workspace_info", "{}",
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.ListWorkspaceFiles:
                plan.Add(new NativePlanStep("List entries inside the approved workspace", "list_workspace_files",
                    JsonSerializer.Serialize(new { directory = command.Directory ?? string.Empty }),
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.ReadTextFile when !string.IsNullOrWhiteSpace(command.Path):
                plan.Add(new NativePlanStep("Read one approved workspace text file locally", "read_text_file",
                    JsonSerializer.Serialize(new { path = command.Path, start_character = 0, max_characters = 18000 }),
                    VerificationDescription: "The approved file slice was returned to Layal's local core.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.CreateTextFile when !string.IsNullOrWhiteSpace(command.Path) && command.Content is not null:
                plan.Add(new NativePlanStep("Create a new file after showing its exact content for approval", "create_text_file",
                    JsonSerializer.Serialize(new { path = command.Path, content = command.Content }),
                    VerifyToolName: "read_text_file",
                    VerifyArgumentsJson: JsonSerializer.Serialize(new { path = command.Path, start_character = 0, max_characters = 18000 }),
                    ExpectedText: command.Content,
                    VerificationDescription: "Read the created file back locally and compare its content."));
                break;
            case NativeIntent.ReplaceTextInFile when !string.IsNullOrWhiteSpace(command.Path) &&
                                                         !string.IsNullOrWhiteSpace(command.OldText) &&
                                                         command.Content is not null:
                plan.Add(new NativePlanStep(
                    "Replace one exact unique text span in an approved workspace file after showing both texts for local approval",
                    "replace_text_in_file",
                    JsonSerializer.Serialize(new
                    {
                        path = command.Path,
                        old_text = command.OldText,
                        new_text = command.Content
                    }),
                    VerificationDescription: "The bounded file editor revalidates the approved snapshot, atomically replaces one unique match, and retains a byte-identical backup.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.FactCheckClaim when !string.IsNullOrWhiteSpace(command.Query):
                plan.Add(new NativePlanStep(
                    "Collect claim-related and contrary-source evidence through separately approved searches and source pages; do not produce an automatic truth verdict",
                    "fact_check_claim",
                    JsonSerializer.Serialize(new { claim = command.Query }),
                    VerificationDescription: "A bounded source-evidence register was returned. It is evidence for human or model synthesis, not a truth verdict.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.SearchWeb when !string.IsNullOrWhiteSpace(command.Query):
                plan.Add(new NativePlanStep("Search the web through the dedicated browser after local approval", "web_search",
                    JsonSerializer.Serialize(new { query = command.Query }),
                    VerificationDescription: "The bounded search result itself is the returned evidence.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.OpenUrl when !string.IsNullOrWhiteSpace(command.Url):
                plan.Add(new NativePlanStep("Open the approved URL in the default browser", "open_url",
                    JsonSerializer.Serialize(new { url = command.Url }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.LaunchProgram when !string.IsNullOrWhiteSpace(command.ProgramId):
                plan.Add(new NativePlanStep("Launch one allow-listed Windows application after approval", "launch_allowed_program",
                    JsonSerializer.Serialize(new { program = command.ProgramId }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The tool result itself is the final read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.BuildProject when !string.IsNullOrWhiteSpace(command.Path):
                plan.Add(new NativePlanStep("Build the specified workspace project after approval", "run_dotnet_build",
                    JsonSerializer.Serialize(new { project_file = command.Path, configuration = "Release" }),
                    VerificationDescription: "The build tool returned its final process result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.TestProject when !string.IsNullOrWhiteSpace(command.Path):
                plan.Add(new NativePlanStep("Run tests for the specified workspace project after approval", "run_dotnet_test",
                    JsonSerializer.Serialize(new { project_file = command.Path, configuration = "Release" }),
                    VerificationDescription: "The test tool returned its final process result.",
                    ToolResultIsSufficientEvidence: true));
                break;

            case NativeIntent.NavigateBrowser when !string.IsNullOrWhiteSpace(command.Url):
                plan.Add(new NativePlanStep("Navigate the dedicated Layal Edge profile after local approval", "browser_navigate",
                    JsonSerializer.Serialize(new { url = command.Url }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The tool reports the browser page identity; actual site content or outcome still needs review."));
                break;
            case NativeIntent.ReadBrowserPage:
                plan.Add(new NativePlanStep("Read the active page in the dedicated Layal Edge profile after disclosure approval", "browser_read_page", "{}",
                    VerificationDescription: "The bounded visible page text and page identity were returned for review.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.ListOpenWindows:
                plan.Add(new NativePlanStep("List visible application windows after local consent", "get_open_window_titles", "{}",
                    VerificationDescription: "The visible window-title list is the bounded read-only result.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.InspectWindowControls when !string.IsNullOrWhiteSpace(command.WindowTitle):
                plan.Add(new NativePlanStep("Inspect controls in the explicitly named window after local consent", "inspect_window_controls",
                    JsonSerializer.Serialize(new { window_title = command.WindowTitle }),
                    VerificationDescription: "The bounded control labels and identifiers were returned; editable values are not read.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.ActivateWindow when !string.IsNullOrWhiteSpace(command.WindowTitle):
                plan.Add(new NativePlanStep("Activate the explicitly named visible window after approval", "activate_window",
                    JsonSerializer.Serialize(new { title = command.WindowTitle }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The activation request was dispatched; the target application's resulting state is not inferred."));
                break;
            case NativeIntent.ClickUiControl when !string.IsNullOrWhiteSpace(command.WindowTitle) &&
                                                   !string.IsNullOrWhiteSpace(command.ControlType) &&
                                                   !string.IsNullOrWhiteSpace(command.AutomationId):
                plan.Add(new NativePlanStep("Invoke one exact UI Automation control after per-action approval", "click_ui_control",
                    JsonSerializer.Serialize(new { window_title = command.WindowTitle, control_type = command.ControlType, automation_id = command.AutomationId }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "InvokePattern was dispatched to the approved control; the application's business outcome is not assumed."));
                break;
            case NativeIntent.FillUiText when !string.IsNullOrWhiteSpace(command.WindowTitle) &&
                                                !string.IsNullOrWhiteSpace(command.AutomationId) &&
                                                command.Text is not null:
                plan.Add(new NativePlanStep("Set one exact non-password UI Automation Edit field after per-action approval", "fill_ui_text",
                    JsonSerializer.Serialize(new { window_title = command.WindowTitle, automation_id = command.AutomationId, text = command.Text }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "ValuePattern.SetValue was requested; no Enter or form submission was issued."));
                break;
            case NativeIntent.SetUiCheckbox when !string.IsNullOrWhiteSpace(command.WindowTitle) &&
                                                   !string.IsNullOrWhiteSpace(command.AutomationId) &&
                                                   command.Checked.HasValue:
                plan.Add(new NativePlanStep("Set one exact two-state UI Automation CheckBox after per-action approval", "set_ui_checkbox",
                    JsonSerializer.Serialize(new { window_title = command.WindowTitle, automation_id = command.AutomationId, @checked = command.Checked.Value }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "TogglePattern was used to set the approved state; the application's downstream effect is not assumed."));
                break;
            case NativeIntent.ClickBrowser when !string.IsNullOrWhiteSpace(command.Selector):
                plan.Add(new NativePlanStep("Click one uniquely matched visible browser element after approval", "browser_click",
                    JsonSerializer.Serialize(new { selector = command.Selector }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The browser click was dispatched; the site outcome must be checked separately."));
                break;
            case NativeIntent.FillBrowser when !string.IsNullOrWhiteSpace(command.Selector) && command.Text is not null:
                plan.Add(new NativePlanStep("Fill one uniquely matched visible browser text field after approval", "browser_fill",
                    JsonSerializer.Serialize(new { selector = command.Selector, text = command.Text }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "Text was sent to the approved field; page handlers may react immediately, and no submit action was issued."));
                break;
            case NativeIntent.DownloadBrowser when !string.IsNullOrWhiteSpace(command.Selector):
                plan.Add(new NativePlanStep("Download one visible same-origin approved browser file after consent", "browser_download",
                    JsonSerializer.Serialize(new { selector = command.Selector }),
                    VerificationDescription: "The safe downloader validates the file and publishes it atomically in the approved workspace.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.UploadBrowser when !string.IsNullOrWhiteSpace(command.Path) && !string.IsNullOrWhiteSpace(command.Selector):
                plan.Add(new NativePlanStep("Select one approved workspace file in one browser file input after explicit consent", "browser_upload_file",
                    JsonSerializer.Serialize(new { selector = command.Selector, path = command.Path }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "File selection may trigger an immediate site upload; check the destination site before claiming its result."));
                break;
            case NativeIntent.ListAppApiConnections:
                plan.Add(new NativePlanStep("List configured REST API connections without credentials after metadata-sharing approval", "list_app_api_connections",
                    JsonSerializer.Serialize(new { query = command.Query ?? string.Empty }),
                    VerificationDescription: "Only non-secret connection metadata is returned.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.ListMcpTools when !string.IsNullOrWhiteSpace(command.ConnectionName):
                plan.Add(new NativePlanStep("List tools from one configured loopback MCP server after local approval", "list_mcp_tools",
                    JsonSerializer.Serialize(new { server_name = command.ConnectionName }),
                    VerificationDescription: "The bounded tool catalog was returned. Tool descriptions and schemas are untrusted server data.",
                    ToolResultIsSufficientEvidence: true));
                break;
            case NativeIntent.CallMcpTool when !string.IsNullOrWhiteSpace(command.ConnectionName) &&
                                                !string.IsNullOrWhiteSpace(command.Title) &&
                                                command.McpArgumentsJson is not null:
                plan.Add(new NativePlanStep("Call one exact tool on the configured loopback MCP server after schema review and per-call approval", "call_mcp_tool",
                    JsonSerializer.Serialize(new
                    {
                        server_name = command.ConnectionName,
                        tool_name = command.Title,
                        arguments_json = command.McpArgumentsJson
                    }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The MCP server returned untrusted tool output. The response is not proof that any connected-system side effect succeeded."));
                break;
            case NativeIntent.CallAppApi when !string.IsNullOrWhiteSpace(command.ConnectionName) &&
                                               !string.IsNullOrWhiteSpace(command.Method) &&
                                               !string.IsNullOrWhiteSpace(command.Path):
                plan.Add(new NativePlanStep("Send one exact REST API request after per-request local approval", "call_app_api",
                    JsonSerializer.Serialize(new
                    {
                        connection_name = command.ConnectionName,
                        method = command.Method,
                        path = command.Path,
                        query_json = command.QueryJson ?? string.Empty,
                        body_json = command.BodyJson ?? string.Empty
                    }),
                    RequiresExternalOutcomeCheck: true,
                    VerificationDescription: "The service reports the HTTP response; resource-specific business state is not assumed."));
                break;
            case NativeIntent.SaveMemory when !string.IsNullOrWhiteSpace(command.Title) && !string.IsNullOrWhiteSpace(command.Content):
                plan.Add(new NativePlanStep("Save the explicitly requested note to encrypted local memory", "save_memory",
                    JsonSerializer.Serialize(new { title = command.Title, content = command.Content }),
                    VerificationDescription: "The memory tool returned its saved-note result.",
                    ToolResultIsSufficientEvidence: true));
                break;
        }
        return plan;
    }

    private static bool IsDeclined(string output) =>
        output.StartsWith("User declined", StringComparison.OrdinalIgnoreCase) ||
        output.StartsWith("WEB SEARCH NOT SHARED", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesExactReadBackContent(string verification, string expected)
    {
        const string startMarker = "----- BEGIN UNTRUSTED FILE DATA -----\n";
        const string endMarker = "\n----- END UNTRUSTED FILE DATA -----";
        var contentStart = verification.IndexOf(startMarker, StringComparison.Ordinal);
        if (contentStart < 0)
            return false;

        contentStart += startMarker.Length;
        var contentEnd = verification.LastIndexOf(endMarker, StringComparison.Ordinal);
        if (contentEnd < contentStart)
            return false;

        var actual = verification.Substring(contentStart, contentEnd - contentStart);
        return string.Equals(actual, expected, StringComparison.Ordinal);
    }

    private static string UnsupportedIntentMessage(string language, bool partialSequence)
    {
        if (string.Equals(language, "en", StringComparison.OrdinalIgnoreCase))
        {
            return partialSequence
                ? "I understood part of the request, but one or more steps are unclear or unsupported. No tool action was executed. Please clarify the missing step, or split the request into smaller actions and state the target for each one."
                : "I could not determine the requested action, target, and expected result. No tool action was executed. Please restate the goal in one sentence and specify what should be changed or produced, and where.";
        }

        return partialSequence
            ? "فهمت جزءًا من الطلب، لكن توجد خطوة أو أكثر غير واضحة أو غير مدعومة. لم يُنفذ أي إجراء. وضّح الخطوة الناقصة، أو قسّم الطلب إلى مهام أصغر وحدد الهدف في كل مهمة."
            : "لم يتضح لي الفعل المطلوب ولا الهدف أو النتيجة المتوقعة. لم يُنفذ أي إجراء. أعد صياغة الهدف في جملة واحدة، وحدد ما الذي تريد تغييره أو إنتاجه وأين.";
    }

    private sealed record ValidatedProposedCommand(
        string Id,
        NativeCommand Command,
        IReadOnlyList<string> DependsOn,
        IReadOnlyList<NativePlanStep> Steps);

    private sealed record NativePlanStep(
        string Description,
        string ToolName,
        string ArgumentsJson,
        string? VerifyToolName = null,
        string? VerifyArgumentsJson = null,
        string? ExpectedText = null,
        bool RequiresExternalOutcomeCheck = false,
        string? VerificationDescription = null,
        bool ToolResultIsSufficientEvidence = false);
}
