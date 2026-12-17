using System;
using System.Linq;
using System.Threading;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SpeechDuplexFrameProcessingTests
{
    [TestMethod]
    public void ProcessesTenMillisecondPcmFrameThroughAecBeforeVad()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.95));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var microphone = Enumerable.Repeat((short)120, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();
        var render = Enumerable.Repeat((short)20, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();

        using var result = processor.ProcessFrame(microphone, render, true, false);

        Assert.AreEqual(SpeechDuplexFrameProcessor.RequiredSampleRateHz, result.SampleRateHz);
        Assert.AreEqual(100, result.CleanedSamples.Span[0]);
        Assert.IsTrue(result.SpeechDetected);
        Assert.AreEqual(0.95, result.SpeechProbability, 0.0001);
        Assert.AreEqual(1, vad.CallCount);
        Assert.AreEqual(1, aec.CallCount);
    }

    [TestMethod]
    public void RequiresExplicitMicrophoneConsentBeforeCallingProviders()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(false, 0));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
            processor.ProcessFrame(frame, frame, false, false));

        Assert.AreEqual(0, aec.CallCount);
        Assert.AreEqual(0, vad.CallCount);
    }

    [TestMethod]
    public void PrivacyShieldBlocksFrameBeforeCallingProviders()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(false, 0));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            processor.ProcessFrame(frame, frame, true, true));

        Assert.AreEqual(0, aec.CallCount);
        Assert.AreEqual(0, vad.CallCount);
    }

    [TestMethod]
    public void RejectsMismatchedFramesBeforeProcessing()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(false, 0));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var microphone = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        var render = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame - 1];

        Assert.ThrowsExactly<ArgumentException>(() =>
            processor.ProcessFrame(microphone, render, true, false));
        Assert.AreEqual(0, aec.CallCount);
    }

    [TestMethod]
    public void SynchronizedFramesAcceptTheMaximumAllowedTimestampSkew()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.8));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        using var result = processor.ProcessSynchronizedFrame(
            frame, frame, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(110), true, false);

        Assert.IsTrue(result.SpeechDetected);
        Assert.AreEqual(1, aec.CallCount);
        Assert.AreEqual(1, vad.CallCount);
    }

    [TestMethod]
    public void RejectsStaleRenderReferenceBeforeCallingAudioProviders()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.8));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<ArgumentException>(() =>
            processor.ProcessSynchronizedFrame(
                frame, frame, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(111), true, false));

        Assert.AreEqual(0, aec.CallCount);
        Assert.AreEqual(0, vad.CallCount);
    }

    [TestMethod]
    public void RejectsNegativeHostTimestampsBeforeCallingAudioProviders()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.8));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            processor.ProcessSynchronizedFrame(
                frame, frame, TimeSpan.FromMilliseconds(-1), TimeSpan.Zero, true, false));

        Assert.AreEqual(0, aec.CallCount);
        Assert.AreEqual(0, vad.CallCount);
    }

    [TestMethod]
    public void CancellationBeforeProcessingDoesNotCallProviders()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(false, 0));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = new short[SpeechDuplexFrameProcessor.RequiredSamplesPerFrame];
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            processor.ProcessFrame(frame, frame, true, false, cancellation.Token));
        Assert.AreEqual(0, aec.CallCount);
        Assert.AreEqual(0, vad.CallCount);
    }

    [TestMethod]
    public void DisposeClearsTheProcessedPcmBuffer()
    {
        var processor = new SpeechDuplexFrameProcessor(
            new FakeEchoCanceller(),
            new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.8)));
        var frame = Enumerable.Repeat((short)123, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();
        var result = processor.ProcessFrame(frame, new short[frame.Length], true, false);

        var ownedBuffer = result.CleanedSamples;
        result.Dispose();

        Assert.IsTrue(ownedBuffer.Span.ToArray().All(sample => sample == 0));
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = result.CleanedSamples);
    }

    [TestMethod]
    public void InvalidVadProbabilityFailsAndClearsTheIntermediateBuffer()
    {
        var aec = new FakeEchoCanceller();
        var vad = new FakeActivityDetector(new SpeechActivityDetectionResult(true, double.NaN));
        var processor = new SpeechDuplexFrameProcessor(aec, vad);
        var frame = Enumerable.Repeat((short)50, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            processor.ProcessFrame(frame, new short[frame.Length], true, false));
        Assert.AreEqual(1, aec.CallCount);
        Assert.AreEqual(1, vad.CallCount);
    }

    [TestMethod]
    public void ClearsIntermediateBufferAfterVadFailureAndReleasesProcessingGate()
    {
        var detector = new ThrowOnceActivityDetector();
        var processor = new SpeechDuplexFrameProcessor(new FakeEchoCanceller(), detector);
        var frame = Enumerable.Repeat((short)321, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            processor.ProcessFrame(frame, new short[frame.Length], true, false));

        Assert.IsTrue(detector.LastFrame.HasValue);
        Assert.IsTrue(detector.LastFrame.Value.Span.ToArray().All(sample => sample == 0),
            "The intermediate audio buffer must be cleared when VAD fails.");

        using var retry = processor.ProcessFrame(frame, new short[frame.Length], true, false);
        Assert.IsTrue(retry.SpeechDetected);
        Assert.AreEqual(2, detector.CallCount,
            "A provider failure must not leave the processor permanently locked.");
    }

    [TestMethod]
    public void ClearsIntermediateBufferAfterAecFailureAndReleasesProcessingGate()
    {
        var echoCanceller = new ThrowOnceEchoCanceller();
        var processor = new SpeechDuplexFrameProcessor(
            echoCanceller,
            new FakeActivityDetector(new SpeechActivityDetectionResult(true, 0.8)));
        var frame = Enumerable.Repeat((short)222, SpeechDuplexFrameProcessor.RequiredSamplesPerFrame).ToArray();

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            processor.ProcessFrame(frame, new short[frame.Length], true, false));

        Assert.IsTrue(echoCanceller.LastOutput.HasValue);
        Assert.IsTrue(echoCanceller.LastOutput.Value.Span.ToArray().All(sample => sample == 0),
            "A partially produced buffer must be cleared when AEC fails.");

        using var retry = processor.ProcessFrame(frame, new short[frame.Length], true, false);
        Assert.IsTrue(retry.CleanedSamples.Span.ToArray().All(sample => sample == 222));
        Assert.AreEqual(2, echoCanceller.CallCount,
            "A provider failure must not leave the processor permanently locked.");
    }

    private sealed class FakeEchoCanceller : ISpeechEchoCanceller
    {
        public int CallCount { get; private set; }

        public void Process(
            ReadOnlyMemory<short> microphoneFrame,
            ReadOnlyMemory<short> renderReferenceFrame,
            Memory<short> cleanedOutputFrame,
            int sampleRateHz)
        {
            CallCount++;
            Assert.AreEqual(SpeechDuplexFrameProcessor.RequiredSampleRateHz, sampleRateHz);
            for (var index = 0; index < microphoneFrame.Length; index++)
                cleanedOutputFrame.Span[index] = (short)(microphoneFrame.Span[index] - renderReferenceFrame.Span[index]);
        }
    }

    private sealed class FakeActivityDetector : ISpeechActivityDetector
    {
        private readonly SpeechActivityDetectionResult _result;
        public int CallCount { get; private set; }

        public FakeActivityDetector(SpeechActivityDetectionResult result) => _result = result;

        public SpeechActivityDetectionResult Detect(ReadOnlyMemory<short> cleanedAudioFrame, int sampleRateHz)
        {
            CallCount++;
            Assert.AreEqual(SpeechDuplexFrameProcessor.RequiredSampleRateHz, sampleRateHz);
            return _result;
        }
    }
    private sealed class ThrowOnceActivityDetector : ISpeechActivityDetector
    {
        public int CallCount { get; private set; }
        public ReadOnlyMemory<short>? LastFrame { get; private set; }

        public SpeechActivityDetectionResult Detect(ReadOnlyMemory<short> cleanedAudioFrame, int sampleRateHz)
        {
            CallCount++;
            LastFrame = cleanedAudioFrame;
            if (CallCount == 1)
                throw new InvalidOperationException("Injected VAD failure.");
            return new SpeechActivityDetectionResult(true, 0.8);
        }
    }

    private sealed class ThrowOnceEchoCanceller : ISpeechEchoCanceller
    {
        public int CallCount { get; private set; }
        public Memory<short>? LastOutput { get; private set; }

        public void Process(
            ReadOnlyMemory<short> microphoneFrame,
            ReadOnlyMemory<short> renderReferenceFrame,
            Memory<short> cleanedOutputFrame,
            int sampleRateHz)
        {
            CallCount++;
            LastOutput = cleanedOutputFrame;
            cleanedOutputFrame.Span.Fill(222);
            if (CallCount == 1)
                throw new InvalidOperationException("Injected AEC failure.");
        }
    }

}
