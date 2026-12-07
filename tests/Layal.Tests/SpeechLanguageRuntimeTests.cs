using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SpeechLanguageRuntimeTests
{
    [TestMethod]
    public async Task RecognizeAsyncAcceptsPcm16Mono16KhzWave()
    {
        var provider = new StubRecognitionProvider("hello Layal");
        var runtime = new SpeechLanguageRuntime(SpeechLanguageEngine.CreateDefault(), provider);

        var result = await runtime.RecognizeAsync(CreateWave());

        Assert.IsTrue(provider.WasCalled);
        Assert.AreEqual("hello Layal", result.NormalizedText);
        Assert.AreEqual(SpeechLanguageKind.English, result.Analysis.Language.PrimaryLanguage);
    }

    [DataTestMethod]
    [DataRow((ushort)3, (ushort)1, 16000u, (ushort)16, "IEEE float is not PCM")]
    [DataRow((ushort)1, (ushort)2, 16000u, (ushort)16, "stereo is not accepted")]
    [DataRow((ushort)1, (ushort)1, 8000u, (ushort)16, "8 kHz is not accepted")]
    [DataRow((ushort)1, (ushort)1, 48000u, (ushort)16, "48 kHz is not accepted")]
    [DataRow((ushort)1, (ushort)1, 16000u, (ushort)8, "8-bit PCM is not accepted")]
    [DataRow((ushort)1, (ushort)1, 16000u, (ushort)24, "24-bit PCM is not accepted")]
    public async Task RecognizeAsyncRejectsUnsupportedAudioFormats(
        ushort format,
        ushort channels,
        uint sampleRate,
        ushort bitsPerSample,
        string reason)
    {
        var provider = new StubRecognitionProvider("must not be called");
        var runtime = new SpeechLanguageRuntime(SpeechLanguageEngine.CreateDefault(), provider);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => runtime.RecognizeAsync(CreateWave(format, channels, sampleRate, bitsPerSample)));

        Assert.IsFalse(provider.WasCalled, reason);
    }

    [TestMethod]
    public async Task RecognizeAsyncRejectsTruncatedAndInconsistentRiffChunks()
    {
        var provider = new StubRecognitionProvider("must not be called");
        var runtime = new SpeechLanguageRuntime(SpeechLanguageEngine.CreateDefault(), provider);
        var truncated = CreateWave();
        Array.Resize(ref truncated, truncated.Length - 5);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => runtime.RecognizeAsync(truncated));
        Assert.IsFalse(provider.WasCalled);

        var malformed = CreateWave();
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(40, 4), uint.MaxValue);
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => runtime.RecognizeAsync(malformed));
        Assert.IsFalse(provider.WasCalled);
    }

    [TestMethod]
    public async Task RecognizeAsyncRejectsWaveWithoutAudioSamples()
    {
        var provider = new StubRecognitionProvider("must not be called");
        var runtime = new SpeechLanguageRuntime(SpeechLanguageEngine.CreateDefault(), provider);

        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            () => runtime.RecognizeAsync(CreateWave(dataBytes: 0)));
        Assert.IsFalse(provider.WasCalled);
    }

    private static byte[] CreateWave(
        ushort format = 1,
        ushort channels = 1,
        uint sampleRate = 16000,
        ushort bitsPerSample = 16,
        int dataBytes = 320)
    {
        var bytesPerSample = Math.Max(1, bitsPerSample / 8);
        var blockAlign = checked((ushort)(channels * bytesPerSample));
        var byteRate = checked(sampleRate * blockAlign);
        var paddedDataBytes = dataBytes + (dataBytes & 1);
        var riffSize = 4 + 8 + 16 + 8 + paddedDataBytes;
        var wave = new byte[8 + riffSize];

        WriteFourCc(wave, 0, "RIFF");
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4, 4), (uint)riffSize);
        WriteFourCc(wave, 8, "WAVE");
        WriteFourCc(wave, 12, "fmt ");
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20, 2), format);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22, 2), channels);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(24, 4), sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28, 4), byteRate);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32, 2), blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34, 2), bitsPerSample);
        WriteFourCc(wave, 36, "data");
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(40, 4), (uint)dataBytes);
        return wave;
    }

    private static void WriteFourCc(byte[] target, int offset, string value) =>
        System.Text.Encoding.ASCII.GetBytes(value).CopyTo(target, offset);

    private sealed class StubRecognitionProvider(string transcript) : ISpeechRecognitionProvider
    {
        public bool WasCalled { get; private set; }

        public Task<string> RecognizeAsync(ReadOnlyMemory<byte> waveAudio, CancellationToken cancellationToken)
        {
            WasCalled = true;
            return Task.FromResult(transcript);
        }
    }
}
