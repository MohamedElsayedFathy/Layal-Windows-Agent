using System;
using System.Threading;

namespace Layal.SpeechLanguage;

/// <summary>
/// Experimental normalized-LMS acoustic echo canceller for one 16 kHz mono PCM16 stream.
/// The host must provide a time-aligned render-reference frame and calibrate its delay.
/// This class does not capture audio, play audio, or enable a microphone.
/// </summary>
public sealed class ExperimentalNlmsEchoCanceller : ISpeechEchoCanceller, IDisposable
{
    public const int RequiredSampleRateHz = 16_000;
    public const int RequiredSamplesPerFrame = 160;
    private const int MaximumReferenceDelaySamples = 16_000;
    private const int MaximumFilterLengthSamples = 2_048;
    private const double NormalizationFloor = 1.0;

    private readonly object _sync = new();
    private readonly int _referenceDelaySamples;
    private readonly int _filterLengthSamples;
    private readonly double _adaptationStep;
    private readonly bool _doubleTalkProtectionEnabled;
    private readonly double _doubleTalkRmsRatio;
    private readonly double _minimumReferenceRms;
    private readonly short[] _referenceHistory;
    private readonly double[] _coefficients;
    private int _writeIndex;
    private bool _disposed;
    private long _adaptationUpdateSamples;

    public ExperimentalNlmsEchoCanceller(
        int referenceDelaySamples = 0,
        int filterLengthSamples = 1_024,
        double adaptationStep = 0.2,
        bool doubleTalkProtectionEnabled = true,
        double doubleTalkRmsRatio = 2.5,
        double minimumReferenceRms = 16.0)
    {
        if (referenceDelaySamples is < 0 or > MaximumReferenceDelaySamples)
            throw new ArgumentOutOfRangeException(nameof(referenceDelaySamples));
        if (filterLengthSamples is < 16 or > MaximumFilterLengthSamples)
            throw new ArgumentOutOfRangeException(nameof(filterLengthSamples));
        if (!double.IsFinite(adaptationStep) || adaptationStep is < 0.01 or > 0.5)
            throw new ArgumentOutOfRangeException(nameof(adaptationStep));
        if (!double.IsFinite(doubleTalkRmsRatio) || doubleTalkRmsRatio is < 1.0 or > 10.0)
            throw new ArgumentOutOfRangeException(nameof(doubleTalkRmsRatio));
        if (!double.IsFinite(minimumReferenceRms) || minimumReferenceRms is < 0.0 or > short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(minimumReferenceRms));

        _referenceDelaySamples = referenceDelaySamples;
        _filterLengthSamples = filterLengthSamples;
        _adaptationStep = adaptationStep;
        _doubleTalkProtectionEnabled = doubleTalkProtectionEnabled;
        _doubleTalkRmsRatio = doubleTalkRmsRatio;
        _minimumReferenceRms = minimumReferenceRms;
        _referenceHistory = new short[referenceDelaySamples + filterLengthSamples + RequiredSamplesPerFrame + 1];
        _coefficients = new double[filterLengthSamples];
    }

    public int ReferenceDelaySamples => _referenceDelaySamples;
    public int FilterLengthSamples => _filterLengthSamples;
    public long AdaptationUpdateSamples => Interlocked.Read(ref _adaptationUpdateSamples);

    public void Process(
        ReadOnlyMemory<short> microphoneFrame,
        ReadOnlyMemory<short> renderReferenceFrame,
        Memory<short> cleanedOutputFrame,
        int sampleRateHz)
    {
        if (sampleRateHz != RequiredSampleRateHz)
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz), "NLMS AEC requires a 16 kHz stream.");
        if (microphoneFrame.Length != RequiredSamplesPerFrame ||
            renderReferenceFrame.Length != RequiredSamplesPerFrame ||
            cleanedOutputFrame.Length != RequiredSamplesPerFrame)
            throw new ArgumentException(
                $"Microphone, render-reference, and output buffers must each contain exactly {RequiredSamplesPerFrame} PCM16 samples.");

        lock (_sync)
        {
            ThrowIfDisposed();

            var microphone = microphoneFrame.Span;
            var render = renderReferenceFrame.Span;
            var output = cleanedOutputFrame.Span;
            var microphoneEnergy = CalculateEnergy(microphone);
            var renderEnergy = CalculateEnergy(render);
            var microphoneRms = Math.Sqrt(microphoneEnergy / RequiredSamplesPerFrame);
            var renderRms = Math.Sqrt(renderEnergy / RequiredSamplesPerFrame);

            // Freeze coefficient learning when the microphone is likely dominated by near-end speech.
            // This is a conservative heuristic, not a standards-compliant double-talk detector.
            var doubleTalk = _doubleTalkProtectionEnabled &&
                renderRms >= _minimumReferenceRms &&
                microphoneRms > renderRms * _doubleTalkRmsRatio;
            var mayAdapt = !doubleTalk && renderRms >= _minimumReferenceRms;
            var updatedSamples = 0L;

            for (var sampleIndex = 0; sampleIndex < RequiredSamplesPerFrame; sampleIndex++)
            {
                _referenceHistory[_writeIndex] = render[sampleIndex];

                var historyIndex = _writeIndex - _referenceDelaySamples;
                if (historyIndex < 0)
                    historyIndex += _referenceHistory.Length;

                double estimatedEcho = 0.0;
                double normalization = NormalizationFloor;
                var cursor = historyIndex;

                for (var tap = 0; tap < _filterLengthSamples; tap++)
                {
                    var referenceSample = _referenceHistory[cursor];
                    estimatedEcho += _coefficients[tap] * referenceSample;
                    normalization += (double)referenceSample * referenceSample;

                    cursor--;
                    if (cursor < 0)
                        cursor = _referenceHistory.Length - 1;
                }

                var error = microphone[sampleIndex] - estimatedEcho;
                output[sampleIndex] = (short)Math.Clamp(
                    (int)Math.Round(error),
                    short.MinValue,
                    short.MaxValue);

                if (mayAdapt && normalization > NormalizationFloor)
                {
                    var correction = _adaptationStep * error / normalization;
                    cursor = historyIndex;
                    for (var tap = 0; tap < _filterLengthSamples; tap++)
                    {
                        _coefficients[tap] += correction * _referenceHistory[cursor];
                        cursor--;
                        if (cursor < 0)
                            cursor = _referenceHistory.Length - 1;
                    }
                    updatedSamples++;
                }

                _writeIndex++;
                if (_writeIndex == _referenceHistory.Length)
                    _writeIndex = 0;
            }

            if (updatedSamples > 0)
                Interlocked.Add(ref _adaptationUpdateSamples, updatedSamples);
        }
    }

    /// <summary>Clears learned coefficients and render history when the route/session changes.</summary>
    public void Reset()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            Array.Clear(_referenceHistory);
            Array.Clear(_coefficients);
            _writeIndex = 0;
            Interlocked.Exchange(ref _adaptationUpdateSamples, 0);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            Array.Clear(_referenceHistory);
            Array.Clear(_coefficients);
            _writeIndex = 0;
            _disposed = true;
        }
    }

    private static double CalculateEnergy(ReadOnlySpan<short> samples)
    {
        double energy = 0.0;
        foreach (var sample in samples)
            energy += (double)sample * sample;
        return energy;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ExperimentalNlmsEchoCanceller));
    }
}
