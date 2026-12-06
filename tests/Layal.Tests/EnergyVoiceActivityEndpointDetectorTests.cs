using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class EnergyVoiceActivityEndpointDetectorTests
{
    [TestMethod]
    public void SilenceAloneNeverStartsOrEndsSpeech()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var silence = CreatePcmFrame(0, 1600);

        for (var index = 0; index < 20; index++)
        {
            var result = detector.Process(silence);
            Assert.IsFalse(result.SpeechStarted);
            Assert.IsFalse(result.EndOfSpeechDetected);
            Assert.IsFalse(result.SpeechActive);
        }
    }

    [TestMethod]
    public void SpeechStartsOnlyAfterMinimumAboveThresholdDuration()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var speech = CreatePcmFrame(8000, 1600);

        var first = detector.Process(speech);
        Assert.IsFalse(first.SpeechStarted);
        Assert.IsFalse(first.SpeechActive);

        var second = detector.Process(speech);
        Assert.IsTrue(second.SpeechStarted);
        Assert.IsTrue(second.SpeechActive);
        Assert.IsFalse(second.EndOfSpeechDetected);
    }

    [TestMethod]
    public void EndpointRequiresTheFullSilenceHangoverAfterSpeech()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var speech = CreatePcmFrame(8000, 1600);
        var silence = CreatePcmFrame(0, 1600);

        detector.Process(speech);
        Assert.IsTrue(detector.Process(speech).SpeechStarted);

        for (var index = 0; index < 8; index++)
        {
            var result = detector.Process(silence);
            Assert.IsFalse(result.EndOfSpeechDetected);
            Assert.IsTrue(result.SpeechActive);
        }

        var endpoint = detector.Process(silence);
        Assert.IsTrue(endpoint.EndOfSpeechDetected);
        Assert.IsFalse(endpoint.SpeechActive);
    }

    [TestMethod]
    public void HysteresisKeepsLowButAudibleSpeechActive()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var speech = CreatePcmFrame(8000, 1600);
        var quieterSpeech = CreatePcmFrame(2000, 1600);

        detector.Process(speech);
        detector.Process(speech);
        var continued = detector.Process(quieterSpeech);

        Assert.IsTrue(continued.SpeechActive);
        Assert.IsFalse(continued.EndOfSpeechDetected);
    }

    [TestMethod]
    public void LowLevelNoiseBelowStartThresholdDoesNotOpenSpeechState()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var quietNoise = CreatePcmFrame(100, 1600);

        for (var index = 0; index < 20; index++)
            Assert.IsFalse(detector.Process(quietNoise).SpeechActive);
    }

    [TestMethod]
    public void ResetClearsSpeechAndSilenceState()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();
        var speech = CreatePcmFrame(8000, 1600);
        detector.Process(speech);
        detector.Process(speech);
        Assert.IsTrue(detector.IsSpeechActive);

        detector.Reset();

        Assert.IsFalse(detector.IsSpeechActive);
        Assert.AreEqual(TimeSpan.Zero, detector.CurrentSilenceDuration);
        Assert.IsFalse(detector.Process(CreatePcmFrame(0, 1600)).EndOfSpeechDetected);
    }

    [TestMethod]
    public void OddLengthPcmIsRejectedAndEmptyChunkIsIgnored()
    {
        var detector = new EnergyVoiceActivityEndpointDetector();

        Assert.ThrowsExactly<ArgumentException>(() => detector.Process(new byte[] { 1 }));
        var empty = detector.Process(Array.Empty<byte>());
        Assert.IsFalse(empty.SpeechStarted);
        Assert.IsFalse(empty.EndOfSpeechDetected);
    }

    private static byte[] CreatePcmFrame(short amplitude, int sampleCount)
    {
        var bytes = new byte[sampleCount * 2];
        for (var sample = 0; sample < sampleCount; sample++)
        {
            bytes[sample * 2] = (byte)(amplitude & 0xFF);
            bytes[sample * 2 + 1] = (byte)((amplitude >> 8) & 0xFF);
        }
        return bytes;
    }
}
