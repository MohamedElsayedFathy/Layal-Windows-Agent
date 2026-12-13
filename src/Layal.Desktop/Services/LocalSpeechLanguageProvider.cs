using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Layal.SpeechLanguage;

namespace Layal.Services;

/// <summary>
/// Adapts local Whisper recognition and VoiceTut Voice Design synthesis.
/// Speech-language classification selects the TTS locale; no cloud fallback is introduced.
/// </summary>
public sealed class LocalSpeechLanguageProvider : ISpeechRecognitionProvider, ISpeechSynthesisProvider
{
    private readonly LocalVoiceService _voiceService;
    private readonly Func<VoiceTutGenerationSettings>? _settingsFactory;
    private readonly SpeechLanguageEngine _languageEngine;

    public LocalSpeechLanguageProvider(
        LocalVoiceService voiceService,
        Func<VoiceTutGenerationSettings>? settingsFactory = null,
        SpeechLanguageEngine? languageEngine = null)
    {
        _voiceService = voiceService ?? throw new ArgumentNullException(nameof(voiceService));
        _settingsFactory = settingsFactory;
        _languageEngine = languageEngine ?? SpeechLanguageEngine.CreateDefault();
    }

    public async Task<string> RecognizeAsync(ReadOnlyMemory<byte> waveAudio, CancellationToken cancellationToken)
    {
        var audioCopy = waveAudio.ToArray();
        try
        {
            return await _voiceService.TranscribeAsync(audioCopy, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Array.Clear(audioCopy, 0, audioCopy.Length);
        }
    }

    public Task SynthesizeAndPlayAsync(
        string text,
        SpeechSynthesisOptions options,
        CancellationToken cancellationToken)
    {
        var languageCode = SelectLanguageCode(_languageEngine.Analyze(text));
        return _voiceService.SpeakAsync(
            text,
            cancellationToken,
            options.OutputDeviceId,
            options.DeliveryStyleId,
            _settingsFactory?.Invoke() ?? new VoiceTutGenerationSettings(
                options.VoiceDesignInstruction ?? VoiceTutLocalService.DefaultVoiceDesign,
                options.QualitySteps,
                options.GuidanceScale,
                options.Speed,
                options.NormalizeText),
            languageCode);
    }

    /// <summary>
    /// Maps text-language classifications to VoiceTut's accepted runtime identifiers.
    /// Egyptian Arabic uses "arz"; MSA and unspecified Arabic use the generic "ar" route.
    /// Mixed text follows its Arabic segments instead of treating every Arabic mixture as Egyptian.
    /// These routes are language hints, not evidence of human-approved pronunciation quality.
    /// </summary>
    public static string SelectLanguageCode(SpeechLanguageAnalysis analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        return analysis.Language.PrimaryLanguage switch
        {
            SpeechLanguageKind.English => "en",
            SpeechLanguageKind.ArabicStandard => "ar",
            SpeechLanguageKind.EgyptianArabic => "arz",
            SpeechLanguageKind.Mixed => SelectMixedArabicLanguageCode(analysis),
            SpeechLanguageKind.ArabicUnspecified => "ar",
            _ => "en"
        };
    }

    private static string SelectMixedArabicLanguageCode(SpeechLanguageAnalysis analysis)
    {
        var arabicSegments = analysis.Language.Segments
            .Where(segment => segment.Language is
                SpeechLanguageKind.EgyptianArabic or
                SpeechLanguageKind.ArabicStandard or
                SpeechLanguageKind.ArabicUnspecified)
            .ToArray();

        // Only an explicit Egyptian segment selects the Egyptian route for mixed text.
        return arabicSegments.Any(segment => segment.Language == SpeechLanguageKind.EgyptianArabic)
            ? "arz"
            : "ar";
    }
}
