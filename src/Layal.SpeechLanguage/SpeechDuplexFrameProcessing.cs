using System;
using System.Threading;

namespace Layal.SpeechLanguage;

/// <summary>
/// Synchronous, provider-specific echo cancellation for one bounded PCM frame.
/// Implementations must not retain microphone, render-reference, or output buffers.
/// </summary>
public interface ISpeechEchoCanceller
{
    void Process(
        ReadOnlyMemory<short> microphoneFrame,
        ReadOnlyMemory<short> renderReferenceFrame,
        Memory<short> cleanedOutputFrame,
        int sampleRateHz);
}

/// <summary>
/// Local voice activity detection for one already echo-cancelled PCM frame.
/// </summary>
public interface ISpeechActivityDetector
{
    SpeechActivityDetectionResult Detect(
        ReadOnlyMemory<short> cleanedAudioFrame,
        int sampleRateHz);
}

public readonly record struct SpeechActivityDetectionResult(
    bool SpeechDetected,
    double Probability);

/// <summary>
/// Owns one processed PCM frame. Dispose it as soon as the caller has consumed it;
/// disposal clears the buffer so the cleaned transcript precursor is not retained.
/// </summary>
public sealed class SpeechDuplexProcessedFrame : IDisposable
{
    private short[]? _cleanedSamples;

    public int SampleRateHz { get; }
    public bool SpeechDetected { get; }
    public double SpeechProbability { get; }

    internal SpeechDuplexProcessedFrame(
        short[] cleanedSamples,
        int sampleRateHz,
        SpeechActivityDetectionResult detection)
    {
        _cleanedSamples = cleanedSamples ?? throw new ArgumentNullException(nameof(cleanedSamples));
        SampleRateHz = sampleRateHz;
        SpeechDetected = detection.SpeechDetected;
        SpeechProbability = detection.Probability;
    }

    public ReadOnlyMemory<short> CleanedSamples =>
        _cleanedSamples is { } samples
            ? samples
            : throw new ObjectDisposedException(nameof(SpeechDuplexProcessedFrame));

    public void Dispose()
    {
        var samples = Interlocked.Exchange(ref _cleanedSamples, null);
        if (samples is not null)
            Array.Clear(samples);
    }
}

/// <summary>
/// Applies a locally supplied AEC provider before a locally supplied VAD provider.
/// It does not open devices, store audio, schedule playback, or grant microphone consent.
/// The host remains responsible for capture/playback timing and device lifecycle.
/// </summary>
public sealed class SpeechDuplexFrameProcessor
{
    public const int RequiredSampleRateHz = 16_000;
    public const int RequiredSamplesPerFrame = 160; // 10 ms at 16 kHz, mono PCM16.

    /// <summary>
    /// Maximum allowed skew between a microphone frame and its TTS render-reference frame.
    /// Both timestamps must come from the same monotonic host clock (for example Stopwatch.GetTimestamp mapped to TimeSpan).
    /// </summary>
    public static readonly TimeSpan MaximumFrameTimestampSkew = TimeSpan.FromMilliseconds(10);

    /// <summary>
    /// Processes only a time-aligned microphone/render pair. Hosts should use this entry point
    /// when integrating AEC so delayed render-reference frames cannot be silently treated as aligned.
    /// </summary>
    public SpeechDuplexProcessedFrame ProcessSynchronizedFrame(
        ReadOnlyMemory<short> microphoneFrame,
        ReadOnlyMemory<short> renderReferenceFrame,
        TimeSpan microphoneCapturedAt,
        TimeSpan renderReferenceCapturedAt,
        bool microphoneConsentGranted,
        bool privacyShieldEnabled,
        CancellationToken cancellationToken = default)
    {
        if (microphoneCapturedAt < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(microphoneCapturedAt));
        if (renderReferenceCapturedAt < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(renderReferenceCapturedAt));

        var skew = microphoneCapturedAt >= renderReferenceCapturedAt
            ? microphoneCapturedAt - renderReferenceCapturedAt
            : renderReferenceCapturedAt - microphoneCapturedAt;
        if (skew > MaximumFrameTimestampSkew)
            throw new ArgumentException(
                $"Microphone and render-reference timestamps must be aligned within {MaximumFrameTimestampSkew.TotalMilliseconds:0} ms.");

        return ProcessFrame(
            microphoneFrame,
            renderReferenceFrame,
            microphoneConsentGranted,
            privacyShieldEnabled,
            cancellationToken);
    }

    private readonly ISpeechEchoCanceller _echoCanceller;
    private readonly ISpeechActivityDetector _activityDetector;
    private int _processing;

    public SpeechDuplexFrameProcessor(
        ISpeechEchoCanceller echoCanceller,
        ISpeechActivityDetector activityDetector)
    {
        _echoCanceller = echoCanceller ?? throw new ArgumentNullException(nameof(echoCanceller));
        _activityDetector = activityDetector ?? throw new ArgumentNullException(nameof(activityDetector));
    }

    public SpeechDuplexProcessedFrame ProcessFrame(
        ReadOnlyMemory<short> microphoneFrame,
        ReadOnlyMemory<short> renderReferenceFrame,
        bool microphoneConsentGranted,
        bool privacyShieldEnabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!microphoneConsentGranted)
            throw new UnauthorizedAccessException("Microphone consent is required before processing a duplex frame.");
        if (privacyShieldEnabled)
            throw new InvalidOperationException("Privacy Shield blocks microphone frame processing.");

        if (microphoneFrame.Length != RequiredSamplesPerFrame ||
            renderReferenceFrame.Length != RequiredSamplesPerFrame)
            throw new ArgumentException(
                $"Microphone and render-reference frames must each contain exactly {RequiredSamplesPerFrame} PCM16 samples.");

        if (Interlocked.Exchange(ref _processing, 1) != 0)
            throw new InvalidOperationException("Speech duplex frame processing must be serialized by the audio host.");

        var cleaned = new short[RequiredSamplesPerFrame];
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            _echoCanceller.Process(
                microphoneFrame,
                renderReferenceFrame,
                cleaned,
                RequiredSampleRateHz);

            cancellationToken.ThrowIfCancellationRequested();
            var detection = _activityDetector.Detect(cleaned, RequiredSampleRateHz);
            if (!double.IsFinite(detection.Probability) ||
                detection.Probability is < 0.0 or > 1.0)
                throw new InvalidOperationException("VAD provider returned an invalid speech probability.");

            cancellationToken.ThrowIfCancellationRequested();
            var result = new SpeechDuplexProcessedFrame(cleaned, RequiredSampleRateHz, detection);
            cleaned = Array.Empty<short>();
            return result;
        }
        finally
        {
            if (cleaned.Length > 0)
                Array.Clear(cleaned);
            Volatile.Write(ref _processing, 0);
        }
    }
}
