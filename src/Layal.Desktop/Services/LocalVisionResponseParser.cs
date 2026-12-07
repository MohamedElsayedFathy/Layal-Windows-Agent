using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Layal.Services;

public sealed record LocalVisionObservation(string Category, string Description, string EvidenceStrength);
public sealed record LocalVisionResponse(
    IReadOnlyList<LocalVisionObservation> Observations,
    IReadOnlyList<string> VisibleText,
    IReadOnlyList<string> Uncertainties);

/// <summary>
/// Strict parser for structured local-model vision output. Parsed descriptions remain
/// display-only untrusted data; this type never calls tools, opens files, or performs I/O.
/// </summary>
public static class LocalVisionResponseParser
{
    public const int MaximumResponseCharacters = 20_000;
    public const int MaximumEntriesPerSection = 20;
    public const int MaximumDescriptionCharacters = 800;

    private static readonly HashSet<string> Categories = new(StringComparer.Ordinal)
    {
        "object", "text", "scene", "spatial_relation", "other"
    };

    private static readonly HashSet<string> EvidenceStrengths = new(StringComparer.Ordinal)
    {
        "clear", "tentative"
    };

    public static LocalVisionResponse Parse(string? response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw new InvalidOperationException("The local vision response is empty.");
        if (response.Length > MaximumResponseCharacters)
            throw new InvalidOperationException("The local vision response exceeds the supported size.");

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
                "The local vision model must return one strict JSON object without Markdown or free text.",
                exception);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count() != 3 ||
                !root.TryGetProperty("observations", out var observationsElement) ||
                !root.TryGetProperty("visibleText", out var visibleTextElement) ||
                !root.TryGetProperty("uncertainties", out var uncertaintiesElement))
                throw new InvalidOperationException(
                    "The local vision response must contain exactly observations, visibleText, and uncertainties.");

            return new LocalVisionResponse(
                ParseObservations(observationsElement),
                ParseStrings(visibleTextElement, "visibleText"),
                ParseStrings(uncertaintiesElement, "uncertainties"));
        }
    }

    private static IReadOnlyList<LocalVisionObservation> ParseObservations(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array ||
            element.GetArrayLength() > MaximumEntriesPerSection)
            throw new InvalidOperationException(
                $"The local vision observations must be an array with at most {MaximumEntriesPerSection} entries.");

        var result = new List<LocalVisionObservation>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                item.EnumerateObject().Count() != 3 ||
                !item.TryGetProperty("category", out var categoryElement) ||
                !item.TryGetProperty("description", out var descriptionElement) ||
                !item.TryGetProperty("evidenceStrength", out var strengthElement))
                throw new InvalidOperationException(
                    "Each vision observation must contain exactly category, description, and evidenceStrength.");

            var category = ReadBoundedString(categoryElement, "observation.category", 32);
            var description = ReadBoundedString(
                descriptionElement, "observation.description", MaximumDescriptionCharacters);
            var strength = ReadBoundedString(strengthElement, "observation.evidenceStrength", 16);
            if (!Categories.Contains(category))
                throw new InvalidOperationException("The local vision observation has an unsupported category.");
            if (!EvidenceStrengths.Contains(strength))
                throw new InvalidOperationException("The local vision observation has an unsupported evidenceStrength.");

            result.Add(new LocalVisionObservation(category, description, strength));
        }

        return result;
    }

    private static IReadOnlyList<string> ParseStrings(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Array ||
            element.GetArrayLength() > MaximumEntriesPerSection)
            throw new InvalidOperationException(
                $"The local vision {name} section must be an array with at most {MaximumEntriesPerSection} entries.");

        var result = new List<string>();
        foreach (var item in element.EnumerateArray())
            result.Add(ReadBoundedString(item, name, MaximumDescriptionCharacters));
        return result;
    }

    private static string ReadBoundedString(JsonElement element, string name, int maximumLength)
    {
        if (element.ValueKind != JsonValueKind.String)
            throw new InvalidOperationException($"The local vision {name} value must be a string.");

        var value = element.GetString()?.Trim() ?? string.Empty;
        if (value.Length < 1 || value.Length > maximumLength || ContainsUnsafeFormatting(value))
            throw new InvalidOperationException(
                $"The local vision {name} value must contain 1 to {maximumLength} printable characters without hidden formatting controls.");
        return value;
    }

    private static bool ContainsUnsafeFormatting(string value)
    {
        foreach (var rune in value.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or
                UnicodeCategory.LineSeparator or
                UnicodeCategory.ParagraphSeparator ||
                (category == UnicodeCategory.Format && rune.Value is not 0x200C and not 0x200D))
                return true;
        }

        return false;
    }

    public static string FormatForDisplay(LocalVisionResponse report, bool isArabic)
    {
        ArgumentNullException.ThrowIfNull(report);
        var lines = new List<string>
        {
            isArabic ? "الملاحظات المرئية:" : "Visible observations:"
        };

        if (report.Observations.Count == 0)
            lines.Add(isArabic ? "- لا توجد ملاحظة مؤكدة من الصورة." : "- No reliable visual observation was returned.");
        else
        {
            foreach (var item in report.Observations)
            {
                var category = FormatCategory(item.Category, isArabic);
                var evidence = item.EvidenceStrength == "clear"
                    ? (isArabic ? "واضح" : "clear")
                    : (isArabic ? "مبدئي" : "tentative");
                lines.Add($"- [{category} / {evidence}] {item.Description}");
            }
        }

        if (report.VisibleText.Count > 0)
        {
            lines.Add(isArabic ? "النص الظاهر:" : "Visible text:");
            lines.AddRange(report.VisibleText.Select(value => "- " + value));
        }

        if (report.Uncertainties.Count > 0)
        {
            lines.Add(isArabic ? "ما يحتاج إلى تحقق:" : "Uncertainties:");
            lines.AddRange(report.Uncertainties.Select(value => "- " + value));
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatCategory(string category, bool isArabic) =>
        isArabic
            ? category switch
            {
                "object" => "شيء",
                "text" => "نص",
                "scene" => "مشهد",
                "spatial_relation" => "علاقة مكانية",
                _ => "أخرى"
            }
            : category switch
            {
                "object" => "object",
                "text" => "text",
                "scene" => "scene",
                "spatial_relation" => "spatial relation",
                _ => "other"
            };
}
