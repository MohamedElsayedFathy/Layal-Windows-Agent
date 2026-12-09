using System;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WebRtcVad.NET;

namespace Layal.Tests;

[TestClass]
public sealed class WebRtcVadActivityDetectorTests
{
    [TestMethod]
    public void QuietFrameIsClassifiedAsNonSpeech()
    {
        using var detector = new WebRtcVadActivityDetector();
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        var result = detector.Detect(frame, SpeechDuplexFrameProcessor.RequiredSampleRateHz);

        Assert.IsFalse(result.SpeechDetected);
        Assert.AreEqual(0.0, result.Probability);
    }

    [TestMethod]
    public void RejectsUnsupportedSampleRate()
    {
        using var detector = new WebRtcVadActivityDetector();
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => detector.Detect(frame, 48000));
    }

    [TestMethod]
    public void RejectsFrameThatIsNotExactlyTenMilliseconds()
    {
        using var detector = new WebRtcVadActivityDetector();
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame - 1];

        Assert.ThrowsExactly<ArgumentException>(() =>
            detector.Detect(frame, SpeechDuplexFrameProcessor.RequiredSampleRateHz));
    }

    [TestMethod]
    public void SupportsExplicitWebRtcAggressivenessMode()
    {
        using var detector = new WebRtcVadActivityDetector(OperatingMode.Aggressive);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        var result = detector.Detect(frame, SpeechDuplexFrameProcessor.RequiredSampleRateHz);

        Assert.IsFalse(result.SpeechDetected);
    }

    [TestMethod]
    public void DisposedDetectorCannotProcessMoreFrames()
    {
        var detector = new WebRtcVadActivityDetector();
        detector.Dispose();
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            detector.Detect(frame, SpeechDuplexFrameProcessor.RequiredSampleRateHz));
    }
}
