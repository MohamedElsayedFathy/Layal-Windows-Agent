using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.Services;

/// <summary>
/// A conservative noise-adaptive energy gate for 16 kHz mono PCM16 input.
/// It calibrates on the first 500 ms, then requires speech energy above the measured
/// ambient floor. This is not neural VAD, semantic speech recognition, or echo cancellation.
/// </summary>
public sealed class NoiseAdaptiveVoiceActivityEndpointDetector
{
    public const int SampleRate = 16000;
    public static readonly TimeSpan CalibrationDuration = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan MinimumSpeechDuration = TimeSpan.FromMilliseconds(180);
    public static readonly TimeSpan EndOfSpeechSilenceDuration = TimeSpan.FromMilliseconds(900);
    public const double FixedMinimumStartThresholdDbfs = -42d;
    public const double FixedMinimumContinueThresholdDbfs = -48d;
    public const double SpeechStartMarginDb = 9d;
    public const double SpeechContinueMarginDb = 4d;
    public const double MaximumCalibratedNoiseFloorDbfs = -22d;

    private readonly List<double> _calibrationLevels = [];
    private double _calibrationSeconds;
    private double _noiseFloorDbfs = -120d;
    private double _speechCandidateSeconds;
    private double _silenceSeconds;
    private bool _calibrated;
    private bool _speechActive;

    public bool IsCalibrated => _calibrated;
    public bool CanDetectSpeech => _calibrated &&
        _noiseFloorDbfs <= MaximumCalibratedNoiseFloorDbfs;
    public bool IsSpeechActive => _speechActive;
    public double NoiseFloorDbfs => _noiseFloorDbfs;
    public TimeSpan CurrentSilenceDuration => TimeSpan.FromSeconds(_silenceSeconds);

    public double SpeechStartThresholdDbfs => Math.Max(
        FixedMinimumStartThresholdDbfs,
        _noiseFloorDbfs + SpeechStartMarginDb);

    public double SpeechContinueThresholdDbfs => Math.Max(
        FixedMinimumContinueThresholdDbfs,
        _noiseFloorDbfs + SpeechContinueMarginDb);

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

        if (!_calibrated)
        {
            _calibrationLevels.Add(dbfs);
            _calibrationSeconds += frameSeconds;
            if (_calibrationSeconds + 1e-9 >= CalibrationDuration.TotalSeconds)
            {
                var ordered = _calibrationLevels.OrderBy(level => level).ToArray();
                var percentileIndex = (int)Math.Floor((ordered.Length - 1) * 0.20d);
                _noiseFloorDbfs = ordered[Math.Clamp(percentileIndex, 0, ordered.Length - 1)];
                _calibrated = true;
                _calibrationLevels.Clear();
            }

            // The microphone service keeps buffering this PCM. Calibration only delays
            // automatic endpoint decisions; it never discards the opening audio samples.
            return new VoiceActivityEndpointResult(false, false, false, dbfs, TimeSpan.Zero);
        }

        if (!_speechActive)
        {
            _silenceSeconds = 0d;
            if (CanDetectSpeech && dbfs >= SpeechStartThresholdDbfs)
            {
                _speechCandidateSeconds += frameSeconds;
                if (_speechCandidateSeconds + 1e-9 >= MinimumSpeechDuration.TotalSeconds)
                {
                    _speechActive = true;
                    _speechCandidateSeconds = 0d;
                    started = true;
                }
            }
            else
            {
                _speechCandidateSeconds = 0d;
                UpdateNoiseFloor(dbfs);
            }
        }
        else if (dbfs >= SpeechContinueThresholdDbfs)
        {
            _silenceSeconds = 0d;
        }
        else
        {
            _silenceSeconds += frameSeconds;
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

    private void UpdateNoiseFloor(double dbfs)
    {
        // Follow quieter ambient conditions quickly so a temporary loud environment
        // does not permanently disable endpointing. Follow rising noise slowly and only
        // while no speech candidate is active.
        var alpha = dbfs < _noiseFloorDbfs ? 0.35d : 0.05d;
        _noiseFloorDbfs = Math.Clamp(
            _noiseFloorDbfs + ((dbfs - _noiseFloorDbfs) * alpha),
            -120d,
            0d);
    }

    public void Reset()
    {
        _calibrationLevels.Clear();
        _calibrationSeconds = 0d;
        _noiseFloorDbfs = -120d;
        _speechCandidateSeconds = 0d;
        _silenceSeconds = 0d;
        _calibrated = false;
        _speechActive = false;
    }
}
