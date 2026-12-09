using System;
using WebRtcVad.NET;

namespace Layal.SpeechLanguage;

/// <summary>
/// Optional classic WebRTC GMM voice-activity detector for the duplex frame contract.
/// This is not a neural VAD and does not open or capture an audio device.
/// </summary>
public sealed class WebRtcVadActivityDetector : ISpeechActivityDetector, IDisposable
{
    private readonly object _sync = new();
    private WebRtcVad.NET.WebRtcVad? _detector;

    public WebRtcVadActivityDetector(OperatingMode operatingMode = OperatingMode.Quality)
    {
        _detector = new WebRtcVad.NET.WebRtcVad
        {
            SampleRate = SampleRate.Rate16kHz,
            FrameLength = FrameLength.Length10ms,
            OperatingMode = operatingMode
        };
    }

    /// <summary>
    /// Classifies exactly one 10 ms, 16 kHz, mono PCM16 frame.
    /// Probability is 1 or 0 to preserve the current contract; it is not calibrated confidence.
    /// </summary>
    public SpeechActivityDetectionResult Detect(
        ReadOnlyMemory<short> cleanedAudioFrame,
        int sampleRateHz)
    {
        if (sampleRateHz != SpeechDuplexFrameProcessor.RequiredSampleRateHz)
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz),
                "WebRtcVadActivityDetector requires 16 kHz audio.");
        if (cleanedAudioFrame.Length != SpeechDuplexFrameProcessor.RequiredSamplesPerFrame)
            throw new ArgumentException(
                $"WebRtcVadActivityDetector requires exactly {SpeechDuplexFrameProcessor.RequiredSamplesPerFrame} PCM16 samples.",
                nameof(cleanedAudioFrame));

        lock (_sync)
        {
            var detector = _detector ?? throw new ObjectDisposedException(nameof(WebRtcVadActivityDetector));
            var speechDetected = detector.HasSpeech(
                cleanedAudioFrame.Span,
                SampleRate.Rate16kHz,
                FrameLength.Length10ms);
            return new SpeechActivityDetectionResult(speechDetected, speechDetected ? 1.0 : 0.0);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _detector?.Dispose();
            _detector = null;
        }
    }
}
