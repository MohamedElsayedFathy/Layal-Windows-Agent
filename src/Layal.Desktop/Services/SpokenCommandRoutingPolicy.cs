using System;
using System.Linq;
using Layal.SpeechLanguage;

namespace Layal.Services;

public enum SpokenCommandRouteKind
{
    Conversation,
    ExecuteNativeTask,
    UnsupportedCommand,
    EndVoiceSession
}

public sealed record SpokenCommandRouteDecision(
    SpokenCommandRouteKind Kind,
    SpeechLanguageAnalysis Analysis,
    NativeCommand? Command = null);

/// <summary>
/// Routes a completed voice transcript without asking a model to invent executable commands.
/// A strict native parser match is required before the task orchestrator can receive the text.
/// </summary>
public static class SpokenCommandRoutingPolicy
{
    private static readonly string[] ExplicitCommandPrefixes =
    [
        "وريني", "ورينيلي", "هاتلي", "افتحلي", "اعرضلي", "اعرض لي", "دورلي على", "دور لي على",
        "اقرالي", "اقرألي", "اقرأ لي", "اقرأ الملف", "اعمليلي", "اعمللي", "اكتبلي",
        "أنشئ لي", "ابنيلي", "ابني لي", "اختبرلي", "اختبر لي", "شغل الاختبارات", "شغل اختبارات",
        "شغللي", "شغل لي", "افتح من فضلك", "ابعتلي", "نفذلي", "تحققلي", "فحصلي", "بدللي", "بدل لي", "احفظلي", "احفظ لي", "سجللي", "سجل لي", "افحصلي", "فعّللي", "فعللي", "اضغطلي", "املالي", "اضبطلي", "اكتبلي", "نزلي", "ارفعلي", "ابحث عن", "أوقف الاستماع", "ألغ المهمة",
        "show me", "open for me", "find the", "look for", "stop listening", "cancel the task",
        "read file", "create file", "run tests for", "launch", "start",
        "open", "create", "make", "run", "execute", "search", "read", "build", "test"
    ];

    private static readonly string[] EndVoiceSessionPhrases =
    [
        "stop listening",
        "stop the voice session",
        "end voice session",
        "اوقف الاستماع",
        "انهاء جلسة الصوت",
        "انهي جلسة الصوت"
    ];

    public static SpokenCommandRouteDecision Evaluate(
        string? transcript,
        SpeechLanguageEngine languageEngine,
        NativeLanguageParser parser)
    {
        ArgumentNullException.ThrowIfNull(languageEngine);
        ArgumentNullException.ThrowIfNull(parser);

        SpeechLanguageAnalysis analysis;
        try
        {
            analysis = languageEngine.Analyze(transcript);
        }
        catch (ArgumentOutOfRangeException)
        {
            // An over-limit transcript must not escape the routing boundary as an exception
            // or reach the native command parser. Return a fail-closed decision with no command.
            analysis = languageEngine.Analyze(string.Empty);
            return new SpokenCommandRouteDecision(SpokenCommandRouteKind.UnsupportedCommand, analysis);
        }

        var normalized = SpeechTextNormalizer.NormalizeForLookup(analysis.NormalizedText);
        if (normalized.Length == 0)
            return new SpokenCommandRouteDecision(SpokenCommandRouteKind.Conversation, analysis);

        var command = parser.Parse(analysis.NormalizedText);
        if (IsTaskIntent(command.Intent))
        {
            // Learned aliases are intentionally not accepted from ASR in this phase.
            // Recognition errors must not accidentally activate a user-defined shortcut.
            if (command.WasLearnedAlias)
                return new SpokenCommandRouteDecision(SpokenCommandRouteKind.UnsupportedCommand, analysis);
            return new SpokenCommandRouteDecision(SpokenCommandRouteKind.ExecuteNativeTask, analysis, command);
        }

        if (analysis.Intent != DialogueIntent.Command || !HasLeadingCommandSignal(normalized, analysis))
            return new SpokenCommandRouteDecision(SpokenCommandRouteKind.Conversation, analysis);

        if (EndVoiceSessionPhrases.Any(phrase => string.Equals(
                normalized,
                SpeechTextNormalizer.NormalizeForLookup(phrase),
                StringComparison.Ordinal)))
            return new SpokenCommandRouteDecision(SpokenCommandRouteKind.EndVoiceSession, analysis);

        return new SpokenCommandRouteDecision(SpokenCommandRouteKind.UnsupportedCommand, analysis);
    }

    private static bool IsTaskIntent(NativeIntent intent) =>
        intent is not (
            NativeIntent.Unknown or
            NativeIntent.Greeting or
            NativeIntent.Identity or
            NativeIntent.Capabilities or
            NativeIntent.CurrentTime or
            NativeIntent.CurrentDate or
            NativeIntent.SystemInfo or
            NativeIntent.TeachAlias);

    private static bool HasLeadingCommandSignal(string normalized, SpeechLanguageAnalysis analysis)
    {
        var referenceSignals = analysis.MatchingDialoguePatterns
            .Where(pattern => string.Equals(pattern.Intent, nameof(DialogueIntent.Command), StringComparison.OrdinalIgnoreCase))
            .SelectMany(pattern => pattern.Triggers)
            .Concat(ExplicitCommandPrefixes);

        return referenceSignals
            .Select(SpeechTextNormalizer.NormalizeForLookup)
            .Where(phrase => phrase.Length > 0)
            .Any(phrase => normalized.Equals(phrase, StringComparison.Ordinal) ||
                           normalized.StartsWith(phrase + " ", StringComparison.Ordinal));
    }
}
