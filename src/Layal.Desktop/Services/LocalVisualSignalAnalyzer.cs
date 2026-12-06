using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCvSharp;

namespace Layal.Services;

public sealed record VisualContrastRegion(
    double LeftPercent, double TopPercent, double WidthPercent,
    double HeightPercent, double BoundingAreaPercent);

public sealed record LocalVisualSignalReport(
    int ImageWidth, int ImageHeight, double MeanBrightnessPercent,
    double LuminanceContrastPercent, double LaplacianVariance,
    double EdgeDensityPercent, IReadOnlyList<VisualContrastRegion> ContrastRegions);

/// <summary>
/// Deterministic, model-free OpenCV measurements for one in-memory still.
/// Regions are contrast geometry, not object labels or person recognition.
/// This type performs no file, network, camera, microphone, model, or logging I/O.
/// </summary>
public static class LocalVisualSignalAnalyzer
{
    public const int MaximumEncodedImageBytes = 10 * 1024 * 1024;
    public const int MaximumAnalysisDimension = 640;
    private const double MinimumRegionBoundingAreaPercent = 0.75;
    private const int MaximumReportedRegions = 6;
    private const double DuplicateIntersectionOverUnion = 0.80;

    public static LocalVisualSignalReport Analyze(byte[] encodedImage)
    {
        ArgumentNullException.ThrowIfNull(encodedImage);
        if (encodedImage.Length == 0)
            throw new ArgumentException("A non-empty encoded image is required.", nameof(encodedImage));
        if (encodedImage.Length > MaximumEncodedImageBytes)
            throw new InvalidDataException("The encoded image exceeds the local analysis size limit.");

        using var source = Cv2.ImDecode(encodedImage, ImreadModes.Color);
        if (source.Empty() || source.Width <= 0 || source.Height <= 0)
            throw new InvalidDataException("The supplied data is not a decodable color image.");

        var sourceWidth = source.Width;
        var sourceHeight = source.Height;
        var scale = Math.Min(1d, Math.Min(
            MaximumAnalysisDimension / (double)sourceWidth,
            MaximumAnalysisDimension / (double)sourceHeight));

        using var working = new Mat();
        if (scale < 1d)
        {
            var size = new Size(
                Math.Max(1, (int)Math.Round(sourceWidth * scale)),
                Math.Max(1, (int)Math.Round(sourceHeight * scale)));
            Cv2.Resize(source, working, size, 0, 0, InterpolationFlags.Area);
        }
        else
        {
            source.CopyTo(working);
        }

        using var gray = new Mat();
        Cv2.CvtColor(working, gray, ColorConversionCodes.BGR2GRAY);
        Cv2.MeanStdDev(gray, out var mean, out var deviation);

        using var laplacian = new Mat();
        Cv2.Laplacian(gray, laplacian, MatType.CV_64F, 3);
        Cv2.MeanStdDev(laplacian, out _, out var laplacianDeviation);

        using var edges = new Mat();
        Cv2.Canny(gray, edges, 50, 150);
        var pixels = Math.Max(1L, (long)gray.Rows * gray.Cols);
        var edgeDensity = Cv2.CountNonZero(edges) * 100d / pixels;

        var regions = FindContrastRegions(gray, mean.Val0);
        var laplacianVariance = laplacianDeviation.Val0 * laplacianDeviation.Val0;

        return new LocalVisualSignalReport(
            sourceWidth,
            sourceHeight,
            ClampPercent(mean.Val0 * 100d / 255d),
            ClampPercent(deviation.Val0 * 100d / 127.5d),
            IsFiniteNonNegative(laplacianVariance) ? laplacianVariance : 0d,
            ClampPercent(edgeDensity),
            regions);
    }

    private static IReadOnlyList<VisualContrastRegion> FindContrastRegions(Mat gray, double threshold)
    {
        var candidates = new List<(Rect Bounds, double AreaPercent)>();
        using var brighter = new Mat();
        using var darker = new Mat();
        Cv2.Threshold(gray, brighter, threshold, 255, ThresholdTypes.Binary);
        Cv2.Threshold(gray, darker, threshold, 255, ThresholdTypes.BinaryInv);

        AddContours(brighter, gray.Cols, gray.Rows, candidates);
        AddContours(darker, gray.Cols, gray.Rows, candidates);

        var unique = new List<(Rect Bounds, double AreaPercent)>();
        foreach (var candidate in candidates.OrderByDescending(item => item.AreaPercent))
        {
            if (unique.Any(existing =>
                IntersectionOverUnion(existing.Bounds, candidate.Bounds) >= DuplicateIntersectionOverUnion))
                continue;

            unique.Add(candidate);
            if (unique.Count >= MaximumReportedRegions)
                break;
        }

        return unique.Select(item => new VisualContrastRegion(
            ClampPercent(item.Bounds.X * 100d / gray.Cols),
            ClampPercent(item.Bounds.Y * 100d / gray.Rows),
            ClampPercent(item.Bounds.Width * 100d / gray.Cols),
            ClampPercent(item.Bounds.Height * 100d / gray.Rows),
            ClampPercent(item.AreaPercent))).ToArray();
    }

    private static void AddContours(
        Mat mask, int width, int height, ICollection<(Rect Bounds, double AreaPercent)> results)
    {
        using var contourInput = mask.Clone();
        Cv2.FindContours(contourInput, out Point[][] contours, out _,
            RetrievalModes.External, ContourApproximationModes.ApproxSimple);

        var total = Math.Max(1d, (double)width * height);
        var minimum = total * MinimumRegionBoundingAreaPercent / 100d;
        foreach (var contour in contours)
        {
            var bounds = Cv2.BoundingRect(contour);
            if (bounds.Width <= 1 || bounds.Height <= 1)
                continue;

            var area = (double)bounds.Width * bounds.Height;
            var percent = area * 100d / total;
            if (area < minimum || percent >= 95d)
                continue;

            results.Add((bounds, percent));
        }
    }

    private static double IntersectionOverUnion(Rect left, Rect right)
    {
        var x1 = Math.Max(left.X, right.X);
        var y1 = Math.Max(left.Y, right.Y);
        var x2 = Math.Min(left.X + left.Width, right.X + right.Width);
        var y2 = Math.Min(left.Y + left.Height, right.Y + right.Height);
        var intersection = Math.Max(0, x2 - x1) * Math.Max(0, y2 - y1);
        var union = (double)left.Width * left.Height + (double)right.Width * right.Height - intersection;
        return union <= 0d ? 0d : intersection / union;
    }

    private static double ClampPercent(double value) =>
        IsFiniteNonNegative(value) ? Math.Clamp(value, 0d, 100d) : 0d;

    private static bool IsFiniteNonNegative(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0d;
}
