using System;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class ExperimentalNlmsEchoCancellerTests
{
    [TestMethod]
    public void LearnsAndSuppressesAConfiguredDelayedSingleTapEcho()
    {
        const int delaySamples = 37;
        const int frameCount = 240;
        const int frameSize = SpeechDuplexFrameProcessor.RequiredSamplesPerFrame;
        const int totalSamples = frameCount * frameSize;
        var random = new Random(12345);
        var render = new short[totalSamples];
        var microphone = new short[totalSamples];
        var randomHistory = new short[delaySamples];

        for (var i = 0; i < totalSamples; i++)
        {
            render[i] = (short)random.Next(-5_000, 5_001);
            var delayedReference = i < delaySamples ? 0 : render[i - delaySamples];
            microphone[i] = (short)Math.Round(delayedReference * 0.45);
        }

        using var canceller = new ExperimentalNlmsEchoCanceller(
            referenceDelaySamples: delaySamples,
            filterLengthSamples: 128,
            adaptationStep: 0.25,
            doubleTalkProtectionEnabled: false);
        var output = new short[frameSize];
        double inputEnergy = 0.0;
        double outputEnergy = 0.0;

        for (var frameIndex = 0; frameIndex < frameCount; frameIndex++)
        {
            var offset = frameIndex * frameSize;
            canceller.Process(
                microphone.AsMemory(offset, frameSize),
                render.AsMemory(offset, frameSize),
                output,
                ExperimentalNlmsEchoCanceller.RequiredSampleRateHz);

            if (frameIndex < 80)
                continue;

            for (var i = 0; i < frameSize; i++)
            {
                var input = microphone[offset + i];
                var cleaned = output[i];
                inputEnergy += (double)input * input;
                outputEnergy += (double)cleaned * cleaned;
            }
        }

        Assert.IsTrue(canceller.AdaptationUpdateSamples > 0);
        Assert.IsTrue(inputEnergy > 0);
        var residualRatio = Math.Sqrt(outputEnergy / inputEnergy);
        Assert.IsTrue(residualRatio < 0.20,
            $"Expected the synthetic delayed echo residual ratio below 0.20, got {residualRatio:F3}.");
    }

    [TestMethod]
    public void FreezesLearningWhenMicrophoneEnergySuggestsDoubleTalk()
    {
        using var canceller = new ExperimentalNlmsEchoCanceller(
            filterLengthSamples: 64,
            doubleTalkProtectionEnabled: true,
            doubleTalkRmsRatio: 2.0);
        var render = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var microphone = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var output = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Array.Fill(render, (short)500);
        Array.Fill(microphone, (short)8_000);

        canceller.Process(microphone, render, output, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz);

        Assert.AreEqual(0L, canceller.AdaptationUpdateSamples);
        CollectionAssert.AreEqual(microphone, output,
            "A zero-initialized canceller must not alter near-end speech when learning is frozen.");
    }

    [TestMethod]
    public void ResetClearsAdaptationHistoryAndAllowsReuse()
    {
        using var canceller = new ExperimentalNlmsEchoCanceller(filterLengthSamples: 64);
        var render = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var microphone = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var output = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        Array.Fill(render, (short)1_000);
        Array.Fill(microphone, (short)500);

        canceller.Process(microphone, render, output, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz);
        Assert.IsTrue(canceller.AdaptationUpdateSamples > 0);

        canceller.Reset();

        Assert.AreEqual(0L, canceller.AdaptationUpdateSamples);
        canceller.Process(microphone, render, output, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz);
        Assert.IsTrue(canceller.AdaptationUpdateSamples > 0);
    }

    [TestMethod]
    public void RejectsMismatchedSampleRateAndFrameLengths()
    {
        using var canceller = new ExperimentalNlmsEchoCanceller();
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var shortFrame = new short[frame.Length - 1];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            canceller.Process(frame, frame, frame, 48_000));
        Assert.ThrowsExactly<ArgumentException>(() =>
            canceller.Process(shortFrame, frame, frame, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz));
        Assert.ThrowsExactly<ArgumentException>(() =>
            canceller.Process(frame, frame, shortFrame, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz));
    }

    [TestMethod]
    public void DisposeClearsAndPreventsFurtherProcessing()
    {
        var canceller = new ExperimentalNlmsEchoCanceller(filterLengthSamples: 64);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var output = new short[frame.Length];
        canceller.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            canceller.Process(frame, frame, output, ExperimentalNlmsEchoCanceller.RequiredSampleRateHz));
        Assert.ThrowsExactly<ObjectDisposedException>(() => canceller.Reset());
    }

    [TestMethod]
    public void RejectsUnsafeConfiguration()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExperimentalNlmsEchoCanceller(filterLengthSamples: 8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExperimentalNlmsEchoCanceller(referenceDelaySamples: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExperimentalNlmsEchoCanceller(adaptationStep: 0.9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExperimentalNlmsEchoCanceller(doubleTalkRmsRatio: 0.5));
    }
}
