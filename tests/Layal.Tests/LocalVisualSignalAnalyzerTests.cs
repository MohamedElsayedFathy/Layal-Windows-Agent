using System;
using System.IO;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenCvSharp;

namespace Layal.Tests;

[TestClass]
public sealed class LocalVisualSignalAnalyzerTests
{
    [TestMethod]
    public void AnalyzeRejectsEmptyOversizedAndUndecodableImages()
    {
        Assert.ThrowsException<ArgumentException>(() => LocalVisualSignalAnalyzer.Analyze(Array.Empty<byte>()));
        Assert.ThrowsException<InvalidDataException>(() =>
            LocalVisualSignalAnalyzer.Analyze(new byte[LocalVisualSignalAnalyzer.MaximumEncodedImageBytes + 1]));
        Assert.ThrowsExactly<InvalidDataException>(() => LocalVisualSignalAnalyzer.Analyze([1, 2, 3, 4]));
    }

    [TestMethod]
    public void AnalyzeMeasuresImageStructureWithoutSemanticObjectLabels()
    {
        using var image = new Mat(160, 220, MatType.CV_8UC3, new Scalar(0, 0, 0));
        Cv2.Rectangle(image, new Rect(55, 35, 105, 90), new Scalar(255, 255, 255), -1);
        Cv2.Line(image, new Point(8, 145), new Point(210, 12), new Scalar(150, 150, 150), 3);
        Cv2.ImEncode(".png", image, out var encoded);

        var report = LocalVisualSignalAnalyzer.Analyze(encoded);

        Assert.AreEqual(220, report.ImageWidth);
        Assert.AreEqual(160, report.ImageHeight);
        Assert.IsTrue(report.MeanBrightnessPercent > 0d && report.MeanBrightnessPercent < 100d);
        Assert.IsTrue(report.LuminanceContrastPercent > 0d);
        Assert.IsTrue(report.LaplacianVariance >= 0d);
        Assert.IsTrue(report.EdgeDensityPercent > 0d && report.EdgeDensityPercent <= 100d);
        Assert.IsTrue(report.ContrastRegions.Count > 0);
        foreach (var region in report.ContrastRegions)
        {
            Assert.IsTrue(region.LeftPercent >= 0d && region.LeftPercent <= 100d);
            Assert.IsTrue(region.TopPercent >= 0d && region.TopPercent <= 100d);
            Assert.IsTrue(region.WidthPercent > 0d && region.WidthPercent <= 100d);
            Assert.IsTrue(region.HeightPercent > 0d && region.HeightPercent <= 100d);
            Assert.IsTrue(region.BoundingAreaPercent > 0d && region.BoundingAreaPercent < 95d);
        }
    }

    [TestMethod]
    public void UniformImageHasNoStrongEdgesOrContrastRegions()
    {
        using var image = new Mat(96, 128, MatType.CV_8UC3, new Scalar(128, 128, 128));
        Cv2.ImEncode(".png", image, out var encoded);

        var report = LocalVisualSignalAnalyzer.Analyze(encoded);

        Assert.AreEqual(0d, report.LuminanceContrastPercent, 0.01d);
        Assert.AreEqual(0d, report.EdgeDensityPercent, 0.01d);
        Assert.AreEqual(0, report.ContrastRegions.Count);
    }

    [TestMethod]
    public void AnalysisDownscalesLargeImagesAndKeepsOriginalDimensions()
    {
        using var image = new Mat(1200, 1600, MatType.CV_8UC3, Scalar.Black);
        Cv2.Rectangle(image, new Rect(400, 300, 600, 500), Scalar.White, -1);
        Cv2.ImEncode(".png", image, out var encoded);

        var report = LocalVisualSignalAnalyzer.Analyze(encoded);

        Assert.AreEqual(1600, report.ImageWidth);
        Assert.AreEqual(1200, report.ImageHeight);
        Assert.IsTrue(report.EdgeDensityPercent >= 0d);
    }
}
