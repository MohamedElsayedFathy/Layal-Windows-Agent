using System;

namespace Layal.Services;

/// <summary>
/// Energy-based utterance endpointing for 16 kHz mono PCM16 chunks.
/// This is a lightweight silence gate, not a neural or semantic speech recognizer.
/// </summary>
public sealed class EnergyVoiceActivityEndpointDetector
{
    public const int SampleRate = 16000;
    public const double SpeechStartThresholdDbfs = -42d;
    public const double SpeechContinueThresholdDbfs = -48d;
    public static readonly TimeSpan MinimumSpeechDuration = TimeSpan.FromMilliseconds(180);
    public static readonly TimeSpan EndOfSpeechSilenceDuration = TimeSpan.FromMilliseconds(900);

    private double _speechCandidateSeconds;
    private double _silenceSeconds;
    private bool _speechActive;

    public bool IsSpeechActive => _speechActive;
    public TimeSpan CurrentSilenceDuration => TimeSpan.FromSeconds(_silenceSeconds);

    public VoiceActivityEndpointResult Process(ReadOnlySpan<byte> pcm16Bytes)
    {
        if (pcm16Bytes.Length == 0)
            return new VoiceActivityEndpointResult(false, _speechActive, false, -120d, CurrentSilenceDuration);
        if ((pcm16Bytes.Length & 1) != 0)
            throw new ArgumentException("PCM16 input must contain complete 16-bit samples.", nameof(pcm16Bytes));

        var sampleCount = pcm16Bytes.Length / 2;
        double sumSquares = 0d;
        for (var offset = 0; offset < pcm16Bytes.Length; offset += 2)
        {
            var sample = (short)(pcm16Bytes[offset] | (pcm16Bytes[offset + 1] << 8));
            sumSquares += (double)sample * sample;
        }

        var rms = Math.Sqrt(sumSquares / sampleCount);
        var dbfs = rms <= 0d ? -120d : Math.Max(-120d, 20d * Math.Log10(rms / 32768d));
        var frameSeconds = sampleCount / (double)SampleRate;
        var started = false;
        var ended = false;

        if (!_speechActive)
        {
            _silenceSeconds = 0d;
            if (dbfs >= SpeechStartThresholdDbfs)
            {
                _speechCandidateSeconds += frameSeconds;
                if (_speechCandidateSeconds >= MinimumSpeechDuration.TotalSeconds)
                {
                    _speechActive = true;
                    _speechCandidateSeconds = 0d;
                    started = true;
                }
            }
            else
            {
                _speechCandidateSeconds = 0d;
            }
        }
        else if (dbfs >= SpeechContinueThresholdDbfs)
        {
            _silenceSeconds = 0d;
        }
        else
        {
            _silenceSeconds += frameSeconds;
            // Frame durations are accumulated as doubles; tolerate sub-nanosecond rounding
            // so an exact sequence of PCM frames at the 900 ms boundary is not delayed.
            if (_silenceSeconds + 1e-9 >= EndOfSpeechSilenceDuration.TotalSeconds)
            {
                _speechActive = false;
                _speechCandidateSeconds = 0d;
                _silenceSeconds = 0d;
                ended = true;
            }
        }

        return new VoiceActivityEndpointResult(
            started,
            _speechActive,
            ended,
            dbfs,
            CurrentSilenceDuration);
    }

    public void Reset()
    {
        _speechCandidateSeconds = 0d;
        _silenceSeconds = 0d;
        _speechActive = false;
    }
}

public readonly record struct VoiceActivityEndpointResult(
    bool SpeechStarted,
    bool SpeechActive,
    bool EndOfSpeechDetected,
    double LevelDbfs,
    TimeSpan SilenceDuration);
