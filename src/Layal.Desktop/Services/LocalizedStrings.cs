namespace Layal.Services;

/// <summary>
/// Chooses the Arabic or English form of a message at the moment it is shown, using the same
/// saved language setting the windows read, so text produced inside a service follows the UI.
/// </summary>
public static class LocalizedStrings
{
    public static bool IsArabic => AppRuntime.Settings.Language == "ar";

    public static string Pick(string arabic, string english) => IsArabic ? arabic : english;
}
