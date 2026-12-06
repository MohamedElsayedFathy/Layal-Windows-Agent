using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Layal.Services;

/// <summary>
/// Parses a local model's proposed command list. The model may propose only text commands;
/// the native intent parser and planner remain the sole authority for executable tools.
/// </summary>
public static class NativePlanProposalParser
{
    public const int MaximumResponseBytes = 16 * 1024;
    public const int MaximumCommands = 6;
    public const int MaximumCommandCharacters = 600;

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
            if (value[index] is '\\u200C' or '\\u200D')
                continue;

            return true;
        }

        return false;
    }

}
