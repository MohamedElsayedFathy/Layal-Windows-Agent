using System;
using System.Text.RegularExpressions;

namespace Layal.Services;

/// <summary>
/// Display-only text for <see cref="Layal.Models.SkillRecord.ValidationStatus"/>.
/// The importer writes its validation result in English into the skills index JSON.
/// This class never changes that stored value: it maps a known value to the interface
/// language at render time, and returns the stored text unchanged for any value it does
/// not recognise, so an older or newer record still shows its original information
/// instead of an empty line.
/// </summary>
public static class SkillValidationStatusText
{
    /// <summary>Default status carried by <see cref="Layal.Models.SkillRecord"/>.</summary>
    public const string MetadataOnly = "Validated metadata; scripts not executed";

    /// <summary>Status written when a local ZIP package is imported.</summary>
    public const string LocalPackage =
        "Archive paths and expanded sizes validated; package SHA-256 recorded; scripts not executed";

    private static readonly Regex GitHubPackage = new(
        @"^Archive paths validated; GitHub revision (?<sha>[0-9A-Fa-f]{7,64}) pinned; package SHA-256 recorded; scripts not executed$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Returns the text to show for a stored validation status.
    /// An empty or whitespace status stays empty: there is nothing to translate and
    /// nothing may be invented.
    /// </summary>
    public static string Describe(string? stored, bool isArabic)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return string.Empty;

        var value = stored.Trim();

        if (string.Equals(value, MetadataOnly, StringComparison.Ordinal))
        {
            return isArabic
                ? "تم التحقق من البيانات الوصفية؛ لم تُنفَّذ أي سكريبتات"
                : MetadataOnly;
        }

        if (string.Equals(value, LocalPackage, StringComparison.Ordinal))
        {
            return isArabic
                ? "تم التحقق من مسارات الأرشيف وأحجامه بعد الفك؛ حُفظت بصمة SHA-256 للحزمة؛ لم تُنفَّذ أي سكريبتات"
                : LocalPackage;
        }

        var github = GitHubPackage.Match(value);
        if (github.Success)
        {
            return isArabic
                ? "تم التحقق من مسارات الأرشيف؛ تم تثبيت مراجعة GitHub " + github.Groups["sha"].Value +
                  "؛ حُفظت بصمة SHA-256 للحزمة؛ لم تُنفَّذ أي سكريبتات"
                : value;
        }

        return stored;
    }
}
