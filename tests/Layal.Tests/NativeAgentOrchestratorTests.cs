using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativeAgentOrchestratorTests
{
    [TestMethod]
    public async Task UnsupportedGoalFailsClosedWithoutApprovalOrFileChanges()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalled = false;
        var events = new System.Collections.Generic.List<string>();

        var task = await orchestrator.RunTaskAsync(
            "Please autonomously refactor my entire codebase",
            (_, _, _) => { approvalCalled = true; return Task.FromResult(true); },
            events.Add,
            CancellationToken.None,
            "en");

        Assert.AreEqual("Failed", task.Status);
        Assert.IsFalse(approvalCalled, "An unknown intent must not reach any tool approval or execution.");
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
        StringAssert.Contains(task.Result, "No tool action was executed");
        StringAssert.Contains(task.Result, "action, target, and expected result");
        Assert.IsTrue(events.Any(item => item.Contains("no model fallback", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(learning.GetRecentExperiences().Any(item =>
            item.Intent == NativeIntent.Unknown.ToString() && !item.Verified));
    }

    [TestMethod]
    public async Task UnknownArabicGoalAsksForActionTargetAndExpectedResultWithoutExecutingTools()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalled = false;

        var task = await orchestrator.RunTaskAsync(
            "عايزك تتصرف في الموضوع ده",
            (_, _, _) => { approvalCalled = true; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "ar");

        Assert.AreEqual("Failed", task.Status);
        Assert.IsFalse(approvalCalled);
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
        StringAssert.Contains(task.Result, "الفعل المطلوب");
        StringAssert.Contains(task.Result, "النتيجة المتوقعة");
        StringAssert.Contains(task.Result, "لم يُنفذ أي إجراء");
    }

    [TestMethod]
    public async Task CreateFileRequiresApprovalAndLocalReadBackBeforeCompletedStatus()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = new System.Collections.Generic.List<string>();
        var events = new System.Collections.Generic.List<string>();

        var task = await orchestrator.RunTaskAsync(
            "create file notes.txt with content Hello Layal",
            (title, _, _) => { approvals.Add(title); return Task.FromResult(true); },
            events.Add,
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        CollectionAssert.AreEqual(new[] { "Create file", "Read file locally" }, approvals);
        Assert.AreEqual("Hello Layal", File.ReadAllText(Path.Combine(workspace, "notes.txt")));
        CollectionAssert.Contains(task.Artifacts.ToArray(), "notes.txt");
        Assert.IsTrue(events.Any(item => item.Contains("Local verification passed", StringComparison.Ordinal)));
        Assert.IsTrue(learning.GetRecentExperiences().Any(item =>
            item.Intent == NativeIntent.CreateTextFile.ToString() && item.Verified));
    }

    [TestMethod]
    public async Task DecliningFileCreationLeavesNoArtifactOrDependentRead()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file notes.txt with content Hello Layal",
            (_, _, _) => { approvalCalls++; return Task.FromResult(false); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Stopped", task.Status);
        Assert.AreEqual(1, approvalCalls, "A declined creation must prevent the dependent verification read.");
        Assert.IsFalse(File.Exists(Path.Combine(workspace, "notes.txt")));
        Assert.AreEqual(0, task.Artifacts.Count);
        Assert.IsTrue(task.Result.Contains("declined", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task DeclinedReadBackNeverReportsCreatedFileAsFullyVerified()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file notes.txt with content Hello Layal",
            (_, _, _) =>
            {
                approvalCalls++;
                return Task.FromResult(approvalCalls == 1);
            },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("CompletedWithWarnings", task.Status);
        Assert.AreEqual(2, approvalCalls, "Creation and local read-back require separate approvals.");
        Assert.IsTrue(File.Exists(Path.Combine(workspace, "notes.txt")));
        Assert.IsTrue(task.Result.Contains("could not be verified", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(learning.GetRecentExperiences().Any(item =>
            item.Intent == NativeIntent.CreateTextFile.ToString() && item.Verified));
    }

    [TestMethod]
    public async Task PreCancelledTaskStartsNoApprovalOrFileOperation()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var approvalCalled = false;

        var task = await orchestrator.RunTaskAsync(
            "create file notes.txt with content Hello Layal",
            (_, _, _) => { approvalCalled = true; return Task.FromResult(true); },
            _ => { },
            cancellation.Token,
            "en");

        Assert.AreEqual("Cancelled", task.Status);
        Assert.IsTrue(task.Result.Contains("task was cancelled", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(approvalCalled);
        Assert.IsFalse(File.Exists(Path.Combine(workspace, "notes.txt")));
    }

    [TestMethod]
    public async Task ExplicitCommandSequenceIsFullyPlannedAndEachFileIsVerified()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = new System.Collections.Generic.List<string>();
        var events = new System.Collections.Generic.List<string>();

        var task = await orchestrator.RunTaskAsync(
            "create file first.txt with content First value\ncreate file second.txt with content Second value",
            (title, _, _) => { approvals.Add(title); return Task.FromResult(true); },
            events.Add,
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(4, approvals.Count, "Each create and each local read-back must receive a separate approval.");
        Assert.AreEqual("First value", File.ReadAllText(Path.Combine(workspace, "first.txt")));
        Assert.AreEqual("Second value", File.ReadAllText(Path.Combine(workspace, "second.txt")));
        CollectionAssert.AreEquivalent(new[] { "first.txt", "second.txt" }, task.Artifacts.ToArray());
        Assert.AreEqual(2, events.Count(item => item.Contains("Local verification passed", StringComparison.Ordinal)));
        Assert.IsTrue(events.Any(item => item.Contains("complete request into 2 explicit commands", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task NaturalSequenceWordInsideFileContentIsPreservedLiterally()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file sentence.txt with content First then list files",
            (_, _, _) => { approvalCalls++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(2, approvalCalls, "One create approval and one read-back approval are expected.");
        Assert.AreEqual("First then list files", File.ReadAllText(Path.Combine(workspace, "sentence.txt")));
        Assert.AreEqual(1, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length,
            "A natural-language connector inside literal file content must never trigger another command.");
    }

    [TestMethod]
    public async Task SemicolonInsideFileContentIsPreservedLiterally()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file sentence.txt with content first; second",
            (_, _, _) => { approvalCalls++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(2, approvalCalls);
        Assert.AreEqual("first; second", File.ReadAllText(Path.Combine(workspace, "sentence.txt")));
    }

    [TestMethod]
    public async Task UnknownCommandInSequenceRejectsWholePlanBeforeFirstSideEffect()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalled = false;

        var task = await orchestrator.RunTaskAsync(
            "create file first.txt with content First value\ndo something outside native capabilities",
            (_, _, _) => { approvalCalled = true; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Failed", task.Status);
        Assert.IsFalse(approvalCalled, "All commands must be parsed before the first approval or side effect.");
        Assert.IsFalse(File.Exists(Path.Combine(workspace, "first.txt")));
        Assert.AreEqual(0, task.Artifacts.Count);
        StringAssert.Contains(task.Result, "one or more steps are unclear or unsupported");
    }

    [TestMethod]
    public async Task SixCreateCommandsFitTheCommandLimitIncludingVerificationActions()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;
        var commands = Enumerable.Range(1, 6)
            .Select(index => $"create file file-{index}.txt with content Item {index}");
        var goal = string.Join(Environment.NewLine, commands);

        var task = await orchestrator.RunTaskAsync(
            goal,
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(12, approvals, "Six creates each require a separate creation and read-back approval.");
        Assert.AreEqual(6, task.Artifacts.Count);
        Assert.AreEqual(6, Directory.GetFiles(workspace, "*.txt", SearchOption.TopDirectoryOnly).Length);
    }

    [TestMethod]
    public async Task SequenceLongerThanSixCommandsIsRejectedBeforeApproval()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalled = false;
        var commands = Enumerable.Range(1, 7)
            .Select(index => $"create file file-{index}.txt with content Item {index}");
        var goal = string.Join(Environment.NewLine, commands);

        var task = await orchestrator.RunTaskAsync(
            goal,
            (_, _, _) => { approvalCalled = true; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Failed", task.Status);
        Assert.IsFalse(approvalCalled);
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
        StringAssert.Contains(task.Result, "at most 6 explicit commands");
    }

    [TestMethod]
    public async Task NonzeroDotnetBuildExitStopsDependentCommandsAndMarksTaskFailed()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        File.WriteAllText(Path.Combine(workspace, "failing.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <NuGetAudit>false</NuGetAudit>
                <RestoreIgnoreFailedSources>true</RestoreIgnoreFailedSources>
              </PropertyGroup>
              <Target Name="FailNativeBuild" BeforeTargets="CoreCompile">
                <Exec Command="cmd /c exit 23" />
              </Target>
            </Project>
            """);

        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;
        var task = await orchestrator.RunTaskAsync(
            "build failing.csproj" + Environment.NewLine +
            "create file must-not-exist.txt with content This must not run",
            (_, _, _) => { approvalCalls++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Failed", task.Status, task.Result);
        Assert.AreEqual(1, approvalCalls, "The dependent file action must never reach its approval after build failure.");
        StringAssert.Contains(task.Result, "Exit code: ");
        Assert.IsFalse(task.Result.Contains("Exit code: 0", StringComparison.Ordinal),
            "A dotnet process with a nonzero exit code must not be reported as successful.");
        StringAssert.Contains(task.Result, "STDERR");
        Assert.IsFalse(File.Exists(Path.Combine(workspace, "must-not-exist.txt")));
        Assert.IsFalse(learning.GetRecentExperiences().Any(item =>
            item.Intent == "BuildProject" && item.Verified),
            "A nonzero process exit must never be recorded as a verified success.");
    }

    [TestMethod]
    public async Task ExternalProgramLaunchIsNotRecordedAsVerifiedBeforeObservation()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));

        var task = await orchestrator.RunTaskAsync(
            "open notepad",
            (_, _, _) => Task.FromResult(true),
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("CompletedWithWarnings", task.Status, task.Result);
        Assert.IsTrue(task.Result.Contains("external outcome", StringComparison.OrdinalIgnoreCase));

        var experience = learning.GetRecentExperiences(1).Single();
        Assert.AreEqual(nameof(NativeIntent.LaunchProgram), experience.Intent);
        Assert.IsFalse(experience.Verified,
            "Dispatching a program launch is not evidence that the requested external application state was observed.");

        const string marker = "Process ID:";
        var markerIndex = task.Result.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex >= 0)
        {
            var processText = task.Result[(markerIndex + marker.Length)..].TrimStart();
            var processIdText = processText.Split(new[] { '.', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (int.TryParse(processIdText, out var processId))
            {
                try
                {
                    using var launched = Process.GetProcessById(processId);
                    launched.Kill(entireProcessTree: true);
                    launched.WaitForExit(5_000);
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        }
    }

    [TestMethod]
    public async Task ModelProposedDependenciesAreValidatedAndOrderedBeforeExecution()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;

        var proposal = new NativePlanProposal(new[]
        {
            new NativePlanProposalCommand("read", "read file planned.txt", new[] { "create" }),
            new NativePlanProposalCommand("create", "create file planned.txt with content Plan output", Array.Empty<string>())
        });

        var task = await orchestrator.RunTaskWithPlanProposalAsync(
            "Create planned.txt containing Plan output, then read planned.txt to inspect it",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) => Task.FromResult(proposal));

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(3, approvals,
            "The create action, its exact read-back, and the dependent read each require approval.");
        Assert.AreEqual("Plan output", File.ReadAllText(Path.Combine(workspace, "planned.txt")));
        Assert.IsTrue(learning.GetRecentExperiences(1).Single().Verified);
    }

    [TestMethod]
    public async Task MissingProposedDependencyFailsBeforeApprovalOrSideEffect()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;
        var proposal = new NativePlanProposal(new[]
        {
            new NativePlanProposalCommand("create", "create file planned.txt with content Plan output", new[] { "missing" })
        });

        var task = await orchestrator.RunTaskWithPlanProposalAsync(
            "Create planned.txt containing Plan output",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) => Task.FromResult(proposal));

        Assert.AreEqual("Failed", task.Status);
        Assert.AreEqual(0, approvals);
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    public async Task UnknownFreeFormGoalUsesLocalTextProposalOnlyAfterNativeValidation()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var proposalCalls = 0;
        var approvals = new System.Collections.Generic.List<string>();

        var task = await orchestrator.RunTaskAsync(
            "Create a file named proposed.txt containing exactly the text 'Local proposal'",
            (title, _, _) => { approvals.Add(title); return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) =>
            {
                proposalCalls++;
                return Task.FromResult<IReadOnlyList<string>>(
                    new[] { "create file proposed.txt with content Local proposal" });
            });

        Assert.AreEqual(1, proposalCalls);
        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(2, approvals.Count,
            "The create action and its independent local read-back must each require approval.");
        Assert.AreEqual("Local proposal", File.ReadAllText(Path.Combine(workspace, "proposed.txt")));
        Assert.IsTrue(learning.GetRecentExperiences().Any(item =>
            item.Intent == "ModelAssistedPlan" && item.Verified));
    }

    [TestMethod]
    public async Task UnsupportedLocalModelProposalFailsBeforeAnyApprovalOrSideEffect()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;

        var task = await orchestrator.RunTaskAsync(
            "Please perform an unsupported autonomous action",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) => Task.FromResult<IReadOnlyList<string>>(
                new[] { "run arbitrary powershell code" }));

        Assert.AreEqual("Failed", task.Status);
        Assert.AreEqual(0, approvals);
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
        Assert.IsTrue(task.Result.Contains("unsupported, high-impact, or ambiguous command", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(learning.GetRecentExperiences().Any(item =>
            item.Intent == "ModelAssistedPlan" && item.Verified));
    }

    [TestMethod]
    public async Task LocalPlannerCannotInventFilePathOrContentNotPresentInUserRequest()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;

        var task = await orchestrator.RunTaskAsync(
            "Please create a short note",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) => Task.FromResult<IReadOnlyList<string>>(
                new[] { "create file invented.txt with content fabricated payload" }));

        Assert.AreEqual("Failed", task.Status);
        Assert.AreEqual(0, approvals);
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
        StringAssert.Contains(task.Result, "not explicitly present in the user's request");
    }

    [TestMethod]
    public async Task LocalPlannerCannotProposeHighImpactNativeIntents()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;

        var task = await orchestrator.RunTaskAsync(
            "Please open a useful application for me",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) => Task.FromResult<IReadOnlyList<string>>(new[] { "open notepad" }));

        Assert.AreEqual("Failed", task.Status);
        Assert.AreEqual(0, approvals);
        StringAssert.Contains(task.Result, "high-impact");
        Assert.AreEqual(0, Directory.GetFiles(workspace, "*", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    public async Task KnownNativeCommandNeverCallsTheOptionalLocalPlanner()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var proposalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file explicit.txt with content Explicit native command",
            (_, _, _) => Task.FromResult(true),
            _ => { },
            CancellationToken.None,
            "en",
            (_, _) =>
            {
                proposalCalls++;
                return Task.FromResult<IReadOnlyList<string>>(new[] { "list files" });
            });

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(0, proposalCalls,
            "Known deterministic commands must remain on the existing parser path without model involvement.");
        Assert.AreEqual("Explicit native command", File.ReadAllText(Path.Combine(workspace, "explicit.txt")));
    }

    private static void EnsureWindowsDpapi()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native task history, memory, and learning stores use Windows DPAPI.");
    }
    [TestMethod]
    public async Task FileReadBackRejectsContentThatOnlyContainsTheExpectedText()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var filePath = Path.Combine(workspace, "evidence.txt");
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var tampered = false;

        var task = await orchestrator.RunTaskAsync(
            "create file evidence.txt with content Verified value",
            (_, _, _) => Task.FromResult(true),
            message =>
            {
                if (!tampered && message.Contains("Verifying the intended result locally:", StringComparison.Ordinal))
                {
                    File.AppendAllText(filePath, " extra content");
                    tampered = true;
                }
            },
            CancellationToken.None,
            "en");

        Assert.IsTrue(tampered, "The test must alter the created file immediately before its verification read.");
        Assert.AreEqual("CompletedWithWarnings", task.Status, task.Result);
        Assert.IsTrue(task.Result.Contains("could not be verified", StringComparison.OrdinalIgnoreCase));
        var experience = learning.GetRecentExperiences(1).Single();
        Assert.IsFalse(experience.Verified,
            "A read-back containing the expected phrase plus extra data must not count as exact verification.");
    }

    [TestMethod]
    public async Task VerifiedCreateFollowedByReadKeepsTheWholeSequenceVerified()
    {
        EnsureWindowsDpapi();

        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = 0;

        var task = await orchestrator.RunTaskAsync(
            "create file evidence.txt with content Verified value" + Environment.NewLine + "read file evidence.txt",
            (_, _, _) => { approvals++; return Task.FromResult(true); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual(3, approvals, "Create, its verification read-back, and the explicit read each require approval.");
        var experience = learning.GetRecentExperiences(1).Single();
        Assert.AreEqual("Sequence", experience.Intent);
        Assert.IsTrue(experience.Verified,
            "A later successful read-only step must not erase evidence from an earlier verified file-creation step.");
    }

}
