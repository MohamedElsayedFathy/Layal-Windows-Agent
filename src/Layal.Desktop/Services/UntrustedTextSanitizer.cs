using System.Globalization;
using System.Text;

namespace Layal.Services;

/// <summary>
/// Makes invisible formatting controls visible before untrusted document or browser text
/// is placed in a model context or approval preview. Arabic join controls are preserved.
/// </summary>
public static class UntrustedTextSanitizer
{
    public static string EscapeInvisibleFormatting(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var output = new StringBuilder(input.Length);
        foreach (var rune in input.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category == UnicodeCategory.Format && rune.Value is not (0x200C or 0x200D))
                output.Append("[U+").Append(rune.Value.ToString("X4", CultureInfo.InvariantCulture)).Append(']');
            else if (category == UnicodeCategory.Control && rune.Value is not (0x09 or 0x0A or 0x0D))
                output.Append("[U+").Append(rune.Value.ToString("X4", CultureInfo.InvariantCulture)).Append(']');
            else
                output.Append(rune.ToString());
        }

        return output.ToString();
    }
}
