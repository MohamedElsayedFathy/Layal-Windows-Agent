using System;
using System.IO;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenCvSharp;

namespace Layal.Tests;

[TestClass]
public sealed class LocalFrameMotionAnalyzerTests
{
    [TestMethod]
    public void AnalyzeRejectsEmptyOversizedAndUndecodableFrames()
    {
        Assert.ThrowsExactly<ArgumentException>(() =>
            LocalFrameMotionAnalyzer.Analyze(Array.Empty<byte>(), [1, 2, 3]));
        Assert.ThrowsExactly<InvalidDataException>(() =>
            LocalFrameMotionAnalyzer.Analyze(
                new byte[LocalFrameMotionAnalyzer.MaximumEncodedImageBytes + 1], [1, 2, 3]));
        Assert.ThrowsExactly<InvalidDataException>(() =>
            LocalFrameMotionAnalyzer.Analyze([1, 2, 3], [1, 2, 3]));
    }

    [TestMethod]
    public void AnalyzeRejectsOversizedPngDimensionsBeforeImageDecode()
    {
        var encoded = new byte[24];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(encoded, 0);
        System.Text.Encoding.ASCII.GetBytes("IHDR").CopyTo(encoded, 12);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
            encoded.AsSpan(16, 4), 100_000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(
            encoded.AsSpan(20, 4), 100_000);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            LocalFrameMotionAnalyzer.Analyze(encoded, encoded));
    }

    [TestMethod]
    public void AnalyzeRejectsUnknownImageHeadersBeforeNativeDecode()
    {
        var unsupported = new byte[] { 1, 2, 3, 4, 5 };
        Assert.ThrowsExactly<InvalidDataException>(() =>
            LocalFrameMotionAnalyzer.Analyze(unsupported, unsupported));
    }

    [TestMethod]
    public void AnalyzeRejectsFramesWithDifferentDimensions()
    {
        using var first = new Mat(80, 100, MatType.CV_8UC3, Scalar.Black);
        using var second = new Mat(81, 100, MatType.CV_8UC3, Scalar.Black);
        Cv2.ImEncode(".png", first, out var previous);
        Cv2.ImEncode(".png", second, out var current);

        Assert.ThrowsExactly<InvalidDataException>(() =>
            LocalFrameMotionAnalyzer.Analyze(previous, current));
    }

    [TestMethod]
    public void IdenticalFramesReportNoMotion()
    {
        using var image = new Mat(100, 160, MatType.CV_8UC3, new Scalar(32, 32, 32));
        Cv2.Rectangle(image, new Rect(20, 20, 40, 30), Scalar.White, -1);
        Cv2.ImEncode(".png", image, out var encoded);

        var report = LocalFrameMotionAnalyzer.Analyze(encoded, encoded);

        Assert.AreEqual(160, report.ImageWidth);
        Assert.AreEqual(100, report.ImageHeight);
        Assert.AreEqual(0d, report.ChangedPixelPercent, 0.001d);
        Assert.AreEqual(0, report.MotionRegions.Count);
    }

    [TestMethod]
    public void MovedRectangleCreatesBoundedChangedRegions()
    {
        using var previousImage = new Mat(120, 180, MatType.CV_8UC3, Scalar.Black);
        using var currentImage = new Mat(120, 180, MatType.CV_8UC3, Scalar.Black);
        Cv2.Rectangle(previousImage, new Rect(20, 30, 45, 40), Scalar.White, -1);
        Cv2.Rectangle(currentImage, new Rect(75, 30, 45, 40), Scalar.White, -1);
        Cv2.ImEncode(".png", previousImage, out var previous);
        Cv2.ImEncode(".png", currentImage, out var current);

        var report = LocalFrameMotionAnalyzer.Analyze(previous, current);

        Assert.IsTrue(report.ChangedPixelPercent > 0d && report.ChangedPixelPercent <= 100d);
        Assert.IsTrue(report.MotionRegions.Count > 0);
        Assert.IsTrue(report.MotionRegions.Count <= 8);
        foreach (var region in report.MotionRegions)
        {
            Assert.IsTrue(region.LeftPercent >= 0d && region.LeftPercent <= 100d);
            Assert.IsTrue(region.TopPercent >= 0d && region.TopPercent <= 100d);
            Assert.IsTrue(region.WidthPercent > 0d && region.WidthPercent <= 100d);
            Assert.IsTrue(region.HeightPercent > 0d && region.HeightPercent <= 100d);
            Assert.IsTrue(region.BoundingAreaPercent > 0d && region.BoundingAreaPercent <= 100d);
        }
    }

    [TestMethod]
    public void AnalysisDownscalesLargeFramesAndKeepsOriginalDimensions()
    {
        using var previousImage = new Mat(1200, 1600, MatType.CV_8UC3, Scalar.Black);
        using var currentImage = new Mat(1200, 1600, MatType.CV_8UC3, Scalar.Black);
        Cv2.Rectangle(previousImage, new Rect(100, 100, 100, 100), Scalar.White, -1);
        Cv2.Rectangle(currentImage, new Rect(500, 500, 100, 100), Scalar.White, -1);
        Cv2.ImEncode(".png", previousImage, out var previous);
        Cv2.ImEncode(".png", currentImage, out var current);

        var report = LocalFrameMotionAnalyzer.Analyze(previous, current);

        Assert.AreEqual(1600, report.ImageWidth);
        Assert.AreEqual(1200, report.ImageHeight);
        Assert.IsTrue(report.ChangedPixelPercent > 0d);
    }
}
