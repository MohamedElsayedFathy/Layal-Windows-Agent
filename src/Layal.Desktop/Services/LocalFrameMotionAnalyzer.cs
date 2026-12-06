using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCvSharp;

namespace Layal.Services;

public sealed record VisualMotionRegion(
    double LeftPercent,
    double TopPercent,
    double WidthPercent,
    double HeightPercent,
    double BoundingAreaPercent);

public sealed record LocalFrameMotionReport(
    int ImageWidth,
    int ImageHeight,
    double ChangedPixelPercent,
    IReadOnlyList<VisualMotionRegion> MotionRegions);

/// <summary>
/// Deterministic, model-free comparison of two explicitly supplied still frames.
/// It reports changed image regions only; it does not identify objects, track identities,
/// infer activities, or capture frames from a camera.
/// </summary>
public static class LocalFrameMotionAnalyzer
{
    public const int MaximumEncodedImageBytes = 10 * 1024 * 1024;
    public const int MaximumAnalysisDimension = 640;
    private const double PixelDifferenceThreshold = 24d;
    private const double MinimumRegionBoundingAreaPercent = 0.20d;
    private const int MaximumReportedRegions = 8;

    public static LocalFrameMotionReport Analyze(byte[] previousEncodedImage, byte[] currentEncodedImage)
    {
        ValidateEncodedImage(previousEncodedImage, nameof(previousEncodedImage));
        ValidateEncodedImage(currentEncodedImage, nameof(currentEncodedImage));

        using var previousSource = Cv2.ImDecode(previousEncodedImage, ImreadModes.Color);
        using var currentSource = Cv2.ImDecode(currentEncodedImage, ImreadModes.Color);
        if (previousSource.Empty() || currentSource.Empty() ||
            previousSource.Width <= 0 || previousSource.Height <= 0 ||
            currentSource.Width <= 0 || currentSource.Height <= 0)
            throw new InvalidDataException("Both inputs must be decodable color images.");

        if (previousSource.Width != currentSource.Width ||
            previousSource.Height != currentSource.Height)
            throw new InvalidDataException("The two frames must have identical source dimensions.");

        var sourceWidth = previousSource.Width;
        var sourceHeight = previousSource.Height;
        var scale = Math.Min(1d, Math.Min(
            MaximumAnalysisDimension / (double)sourceWidth,
            MaximumAnalysisDimension / (double)sourceHeight));

        using var previous = new Mat();
        using var current = new Mat();
        if (scale < 1d)
        {
            var size = new Size(
                Math.Max(1, (int)Math.Round(sourceWidth * scale)),
                Math.Max(1, (int)Math.Round(sourceHeight * scale)));
            Cv2.Resize(previousSource, previous, size, 0, 0, InterpolationFlags.Area);
            Cv2.Resize(currentSource, current, size, 0, 0, InterpolationFlags.Area);
        }
        else
        {
            previousSource.CopyTo(previous);
            currentSource.CopyTo(current);
        }

        using var previousGray = new Mat();
        using var currentGray = new Mat();
        Cv2.CvtColor(previous, previousGray, ColorConversionCodes.BGR2GRAY);
        Cv2.CvtColor(current, currentGray, ColorConversionCodes.BGR2GRAY);

        using var difference = new Mat();
        using var changedMask = new Mat();
        Cv2.Absdiff(previousGray, currentGray, difference);
        Cv2.Threshold(
            difference,
            changedMask,
            PixelDifferenceThreshold,
            255,
            ThresholdTypes.Binary);

        var pixelCount = Math.Max(1L, (long)changedMask.Rows * changedMask.Cols);
        var changedPixels = Cv2.CountNonZero(changedMask);
        var changedPercent = ClampPercent(changedPixels * 100d / pixelCount);
        var regions = FindMotionRegions(changedMask);

        return new LocalFrameMotionReport(
            sourceWidth,
            sourceHeight,
            changedPercent,
            regions);
    }

    private static void ValidateEncodedImage(byte[] encodedImage, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(encodedImage, parameterName);
        if (encodedImage.Length == 0)
            throw new ArgumentException("A non-empty encoded image is required.", parameterName);
        if (encodedImage.Length > MaximumEncodedImageBytes)
            throw new InvalidDataException("The encoded image exceeds the local motion-analysis size limit.");
    }

    private static IReadOnlyList<VisualMotionRegion> FindMotionRegions(Mat changedMask)
    {
        Cv2.FindContours(
            changedMask,
            out Point[][] contours,
            out _,
            RetrievalModes.External,
            ContourApproximationModes.ApproxSimple);

        var pixelCount = Math.Max(1L, (long)changedMask.Rows * changedMask.Cols);
        var candidates = contours
            .Select(Cv2.BoundingRect)
            .Select(bounds => new
            {
                Bounds = bounds,
                AreaPercent = bounds.Width * (double)bounds.Height * 100d / pixelCount
            })
            .Where(candidate => candidate.AreaPercent >= MinimumRegionBoundingAreaPercent)
            .OrderByDescending(candidate => candidate.AreaPercent)
            .Take(MaximumReportedRegions)
            .ToArray();

        return candidates.Select(candidate => new VisualMotionRegion(
            ClampPercent(candidate.Bounds.X * 100d / changedMask.Cols),
            ClampPercent(candidate.Bounds.Y * 100d / changedMask.Rows),
            ClampPercent(candidate.Bounds.Width * 100d / changedMask.Cols),
            ClampPercent(candidate.Bounds.Height * 100d / changedMask.Rows),
            ClampPercent(candidate.AreaPercent))).ToArray();
    }

    private static double ClampPercent(double value) =>
        double.IsFinite(value) ? Math.Clamp(value, 0d, 100d) : 0d;
}
