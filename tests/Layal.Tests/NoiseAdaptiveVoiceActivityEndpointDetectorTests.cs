using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NoiseAdaptiveVoiceActivityEndpointDetectorTests
{
    [TestMethod]
    public void CalibratesForFiveHundredMillisecondsBeforeMakingEndpointDecisions()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var silence = CreatePcmFrame(0, 1600);

        for (var index = 0; index < 4; index++)
        {
            var result = detector.Process(silence);
            Assert.IsFalse(detector.IsCalibrated);
            Assert.IsFalse(result.SpeechStarted);
            Assert.IsFalse(result.SpeechActive);
        }

        detector.Process(silence);
        Assert.IsTrue(detector.IsCalibrated);
        Assert.IsTrue(detector.CanDetectSpeech);
        Assert.AreEqual(-120d, detector.NoiseFloorDbfs, 0.01d);
    }

    [TestMethod]
    public void SpeechAboveMeasuredAmbientNoiseStartsAfterMinimumDuration()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var ambient = CreatePcmFrame(80, 1600);
        var speech = CreatePcmFrame(4200, 1600);

        for (var index = 0; index < 5; index++)
            detector.Process(ambient);

        Assert.IsTrue(detector.CanDetectSpeech);
        Assert.IsFalse(detector.Process(speech).SpeechStarted);
        var started = detector.Process(speech);
        Assert.IsTrue(started.SpeechStarted);
        Assert.IsTrue(started.SpeechActive);
    }

    [TestMethod]
    public void SustainedHighAmbientNoiseDisablesAutomaticEndpointingButKeepsManualCapturePossible()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var loudNoise = CreatePcmFrame(5000, 1600);

        for (var index = 0; index < 5; index++)
            detector.Process(loudNoise);

        Assert.IsTrue(detector.IsCalibrated);
        Assert.IsFalse(detector.CanDetectSpeech);
        for (var index = 0; index < 20; index++)
        {
            var result = detector.Process(loudNoise);
            Assert.IsFalse(result.SpeechStarted);
            Assert.IsFalse(result.EndOfSpeechDetected);
        }
    }

    [TestMethod]
    public void EndsSpeechAfterNineHundredMillisecondsBelowAdaptiveContinueThreshold()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var ambient = CreatePcmFrame(80, 1600);
        var speech = CreatePcmFrame(4200, 1600);
        var silence = CreatePcmFrame(0, 1600);
        for (var index = 0; index < 5; index++)
            detector.Process(ambient);
        detector.Process(speech);
        Assert.IsTrue(detector.Process(speech).SpeechStarted);

        for (var index = 0; index < 8; index++)
            Assert.IsFalse(detector.Process(silence).EndOfSpeechDetected);

        Assert.IsTrue(detector.Process(silence).EndOfSpeechDetected);
        Assert.IsFalse(detector.IsSpeechActive);
    }

    [TestMethod]
    public void SpeechDuringInitialCalibrationIsExcludedAndFallsBackToManualStop()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var openingSpeech = CreatePcmFrame(4200, 1600);

        for (var index = 0; index < 5; index++)
            detector.Process(openingSpeech);

        Assert.IsTrue(detector.IsCalibrated);
        Assert.IsFalse(detector.CanDetectSpeech);

        for (var index = 0; index < 20; index++)
        {
            var result = detector.Process(openingSpeech);
            Assert.IsFalse(result.SpeechStarted);
            Assert.IsFalse(result.EndOfSpeechDetected);
        }
    }

    [TestMethod]
    public void LowVolumeOpeningSpeechIsNotLearnedAsAmbientNoise()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var lowVolumeSpeech = CreatePcmFrame(150, 1600);

        for (var index = 0; index < 5; index++)
            detector.Process(lowVolumeSpeech);

        Assert.IsTrue(detector.IsCalibrated);
        Assert.IsFalse(detector.CanDetectSpeech);
    }

    [TestMethod]
    public void ResetRestartsCalibrationAndClearsTheNoiseFloor()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
        var ambient = CreatePcmFrame(80, 1600);
        for (var index = 0; index < 5; index++)
            detector.Process(ambient);
        Assert.IsTrue(detector.IsCalibrated);

        detector.Reset();

        Assert.IsFalse(detector.IsCalibrated);
        Assert.IsFalse(detector.CanDetectSpeech);
        Assert.AreEqual(-120d, detector.NoiseFloorDbfs, 0.01d);
        Assert.IsFalse(detector.IsSpeechActive);
    }

    [TestMethod]
    public void OddLengthPcmIsRejectedAndEmptyChunksAreIgnored()
    {
        var detector = new NoiseAdaptiveVoiceActivityEndpointDetector();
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
