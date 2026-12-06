using System;
using System.Collections.Generic;
using System.Buffers.Binary;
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
    public const long MaximumSourcePixels = 16L * 1024L * 1024L;
    private const double PixelDifferenceThreshold = 24d;
    private const double MinimumRegionBoundingAreaPercent = 0.20d;
    private const int MaximumReportedRegions = 8;

    public static LocalFrameMotionReport Analyze(byte[] previousEncodedImage, byte[] currentEncodedImage)
    {
        ValidateEncodedImage(previousEncodedImage, nameof(previousEncodedImage));
        ValidateEncodedImage(currentEncodedImage, nameof(currentEncodedImage));
        ValidateEncodedImageDimensions(previousEncodedImage, nameof(previousEncodedImage));
        ValidateEncodedImageDimensions(currentEncodedImage, nameof(currentEncodedImage));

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

    private static void ValidateEncodedImageDimensions(byte[] encodedImage, string parameterName)
    {
        var dimensions = TryReadPngDimensions(encodedImage) ?? TryReadJpegDimensions(encodedImage);
        if (dimensions is null)
            throw new InvalidDataException("Only PNG and JPEG image frames with readable dimensions are supported.");

        var (width, height) = dimensions.Value;
        if (width <= 0 || height <= 0 ||
            (long)width * height > MaximumSourcePixels)
            throw new InvalidDataException(
                $"The encoded image dimensions exceed the {MaximumSourcePixels:N0}-pixel safety limit ({parameterName}).");
    }

    private static (int Width, int Height)? TryReadPngDimensions(byte[] encodedImage)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (encodedImage.Length < 24 || !encodedImage.AsSpan(0, 8).SequenceEqual(signature))
            return null;
        if (!encodedImage.AsSpan(12, 4).SequenceEqual("IHDR"u8))
            throw new InvalidDataException("PNG frame is missing its IHDR header.");

        var widthValue = BinaryPrimitives.ReadUInt32BigEndian(encodedImage.AsSpan(16, 4));
        var heightValue = BinaryPrimitives.ReadUInt32BigEndian(encodedImage.AsSpan(20, 4));
        if (widthValue > int.MaxValue || heightValue > int.MaxValue)
            throw new InvalidDataException("PNG frame dimensions exceed the supported integer range.");
        return ((int)widthValue, (int)heightValue);
    }

    private static (int Width, int Height)? TryReadJpegDimensions(byte[] encodedImage)
    {
        if (encodedImage.Length < 4 || encodedImage[0] != 0xFF || encodedImage[1] != 0xD8)
            return null;

        var offset = 2;
        while (offset < encodedImage.Length)
        {
            if (encodedImage[offset] != 0xFF)
            {
                offset++;
                continue;
            }

            while (offset < encodedImage.Length && encodedImage[offset] == 0xFF)
                offset++;
            if (offset >= encodedImage.Length)
                break;

            var marker = encodedImage[offset++];
            if (marker is 0xD9 or 0xDA)
                break;
            if (marker == 0x01 || marker is >= 0xD0 and <= 0xD7)
                continue;
            if (offset + 2 > encodedImage.Length)
                break;

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(encodedImage.AsSpan(offset, 2));
            if (segmentLength < 2 || offset + segmentLength > encodedImage.Length)
                throw new InvalidDataException("JPEG frame contains an invalid segment length.");

            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or
                0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or
                0xCD or 0xCE or 0xCF)
            {
                if (segmentLength < 7)
                    throw new InvalidDataException("JPEG frame contains an incomplete frame header.");
                var height = BinaryPrimitives.ReadUInt16BigEndian(encodedImage.AsSpan(offset + 3, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(encodedImage.AsSpan(offset + 5, 2));
                return (width, height);
            }

            offset += segmentLength;
        }

        throw new InvalidDataException("JPEG frame is missing a supported start-of-frame marker.");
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
