using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Layal.Services;

public sealed record NativePlanProposalCommand(
    string Id,
    string Command,
    IReadOnlyList<string> DependsOn);

public sealed record NativePlanProposal(IReadOnlyList<NativePlanProposalCommand> Commands);

/// <summary>
/// Parses a local model's proposed command list. The model may propose only text commands;
/// the native intent parser and planner remain the sole authority for executable tools.
/// </summary>
public static class NativePlanProposalParser
{
    public const int MaximumResponseBytes = 16 * 1024;
    public const int MaximumCommands = 12;
    public const int MaximumCommandCharacters = 600;

    public static NativePlanProposal ParsePlan(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw new InvalidOperationException("The local planner returned an empty response.");
        if (System.Text.Encoding.UTF8.GetByteCount(response) > MaximumResponseBytes)
            throw new InvalidOperationException("The local planner response exceeds the 16 KiB limit.");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(response, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                "The local planner must return strict JSON with a commands array of id/command/dependsOn records.",
                exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count() != 1 ||
                !root.TryGetProperty("commands", out var commands) ||
                commands.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("The local planner response must contain only one 'commands' array.");

            if (commands.GetArrayLength() is < 1 or > MaximumCommands)
                throw new InvalidOperationException($"The local planner must propose between 1 and {MaximumCommands} commands.");

            var output = new List<NativePlanProposalCommand>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var uniqueCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in commands.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    item.EnumerateObject().Count() != 3 ||
                    !item.TryGetProperty("id", out var idElement) ||
                    !item.TryGetProperty("command", out var commandElement) ||
                    !item.TryGetProperty("dependsOn", out var dependenciesElement) ||
                    idElement.ValueKind != JsonValueKind.String ||
                    commandElement.ValueKind != JsonValueKind.String ||
                    dependenciesElement.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException("Each planned command must contain exactly id, command, and dependsOn.");

                var id = idElement.GetString()?.Trim();
                if (!IsSafeIdentifier(id) || !ids.Add(id!))
                    throw new InvalidOperationException("Every planned command id must be unique and contain only ASCII letters, digits, '_' or '-'.");

                var command = commandElement.GetString()?.Trim();
                ValidateCommandText(command);
                if (!uniqueCommands.Add(command!))
                    throw new InvalidOperationException("The local planner returned a duplicate command.");

                var dependencies = new List<string>();
                var uniqueDependencies = new HashSet<string>(StringComparer.Ordinal);
                foreach (var dependencyElement in dependenciesElement.EnumerateArray())
                {
                    if (dependencyElement.ValueKind != JsonValueKind.String)
                        throw new InvalidOperationException("Every dependsOn value must be a command id string.");
                    var dependency = dependencyElement.GetString()?.Trim();
                    if (!IsSafeIdentifier(dependency) || !uniqueDependencies.Add(dependency!))
                        throw new InvalidOperationException("Each dependsOn list must contain unique valid command ids.");
                    if (string.Equals(id, dependency, StringComparison.Ordinal))
                        throw new InvalidOperationException("A planned command cannot depend on itself.");
                    dependencies.Add(dependency!);
                }

                output.Add(new NativePlanProposalCommand(id!, command!, dependencies));
            }

            var graph = output.Select(command =>
                new NativePlanDependencyNode<NativePlanProposalCommand>(
                    command.Id,
                    command,
                    command.DependsOn)).ToArray();
            _ = NativePlanDependencyGraph.Order(graph, MaximumCommands);
            return new NativePlanProposal(output);
        }
    }

    public static NativePlanProposal CreateSequential(IReadOnlyList<string> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (commands.Count is < 1 or > MaximumCommands)
            throw new InvalidOperationException($"The local planner must return between 1 and {MaximumCommands} commands.");

        var output = new List<NativePlanProposalCommand>(commands.Count);
        for (var index = 0; index < commands.Count; index++)
        {
            var command = commands[index]?.Trim();
            ValidateCommandText(command);
            output.Add(new NativePlanProposalCommand(
                $"step-{index + 1}",
                command!,
                index == 0 ? Array.Empty<string>() : new[] { $"step-{index}" }));
        }
        return new NativePlanProposal(output);
    }

    private static bool IsSafeIdentifier(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 32 &&
        value.All(character =>
            character is >= 'a' and <= 'z' or
            >= 'A' and <= 'Z' or
            >= '0' and <= '9' or '_' or '-');

    private static void ValidateCommandText(string? command)
    {
        if (string.IsNullOrWhiteSpace(command) ||
            command.Length > MaximumCommandCharacters ||
            command.Any(char.IsControl) ||
            ContainsUnsafeInvisibleFormatting(command))
            throw new InvalidOperationException(
                $"Each proposed command must contain 1 to {MaximumCommandCharacters} printable characters on one line.");
    }

    public static IReadOnlyList<string> ParseCommands(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw new InvalidOperationException("The local planner returned an empty response.");
        if (System.Text.Encoding.UTF8.GetByteCount(response) > MaximumResponseBytes)
            throw new InvalidOperationException("The local planner response exceeds the 16 KiB limit.");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(response, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8
            });
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                "The local planner must return one strict JSON object containing a commands array; Markdown and free text are rejected.",
                exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count() != 1 ||
                !root.TryGetProperty("commands", out var commands) ||
                commands.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("The local planner response must contain only one 'commands' array.");

            if (commands.GetArrayLength() is < 1 or > MaximumCommands)
                throw new InvalidOperationException($"The local planner must propose between 1 and {MaximumCommands} commands.");

            var output = new List<string>();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in commands.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    throw new InvalidOperationException("Every proposed command must be a JSON string.");

                var command = item.GetString()?.Trim();
                if (string.IsNullOrWhiteSpace(command) ||
                    command.Length > MaximumCommandCharacters ||
                    command.Any(char.IsControl) ||
                    ContainsUnsafeInvisibleFormatting(command))
                    throw new InvalidOperationException(
                        $"Each proposed command must contain 1 to {MaximumCommandCharacters} printable characters on one line.");

                if (!unique.Add(command))
                    throw new InvalidOperationException("The local planner returned a duplicate command.");

                output.Add(command);
            }

            return output;
        }
    }
    private static bool ContainsUnsafeInvisibleFormatting(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(value, index);
            if (category != System.Globalization.UnicodeCategory.Format)
                continue;

            // ZWNJ and ZWJ are retained because they are meaningful in Arabic/Persian
            // shaping. Other invisible format controls can reorder or conceal command
            // text in approval previews, so model-proposed commands reject them.
            if (value[index] is '\u200C' or '\u200D')
                continue;

            return true;
        }

        return false;
    }

}
