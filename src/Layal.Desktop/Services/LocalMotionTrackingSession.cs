using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Layal.Services;

public sealed record LocalMotionTrackingReport(
    int ImageWidth,
    int ImageHeight,
    double ChangedPixelPercent,
    IReadOnlyList<TrackedMotionRegion> Regions);

/// <summary>
/// Compares consecutive caller-supplied image frames and associates changed geometric regions.
/// The previous frame and region IDs exist only in this instance and are cleared by Reset/Dispose.
/// No camera, file system, network, object labels, or person identity is used here.
/// </summary>
public sealed class LocalMotionTrackingSession : IDisposable
{
    private readonly object _sync = new();
    private readonly LocalMotionRegionTracker _tracker = new();
    private byte[]? _previousFrame;
    private bool _disposed;

    public bool HasBaseline
    {
        get { lock (_sync) return _previousFrame is not null; }
    }

    /// <summary>
    /// Returns null for the first frame, which only establishes a local baseline.
    /// Later calls return geometric changes relative to the immediately previous frame.
    /// </summary>
    public LocalMotionTrackingReport? ProcessFrame(byte[] currentEncodedImage) =>
        ProcessFrame(currentEncodedImage, CancellationToken.None);

    public LocalMotionTrackingReport? ProcessFrame(
        byte[] currentEncodedImage,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentEncodedImage);
        if (currentEncodedImage.Length == 0 ||
            currentEncodedImage.Length > LocalFrameMotionAnalyzer.MaximumEncodedImageBytes)
            throw new ArgumentOutOfRangeException(nameof(currentEncodedImage));

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_previousFrame is null)
            {
                _previousFrame = currentEncodedImage.ToArray();
                return null;
            }

            var analysis = LocalFrameMotionAnalyzer.Analyze(_previousFrame, currentEncodedImage);
            var normalizedRegions = analysis.MotionRegions
                .Select(region => new MotionRegionBox(
                    region.LeftPercent / 100d,
                    region.TopPercent / 100d,
                    region.WidthPercent / 100d,
                    region.HeightPercent / 100d))
                .ToArray();
            var tracked = _tracker.Update(normalizedRegions);

            var nextBaseline = currentEncodedImage.ToArray();
            Array.Clear(_previousFrame, 0, _previousFrame.Length);
            _previousFrame = nextBaseline;

            return new LocalMotionTrackingReport(
                analysis.ImageWidth,
                analysis.ImageHeight,
                analysis.ChangedPixelPercent,
                tracked);
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            if (_previousFrame is not null)
            {
                Array.Clear(_previousFrame, 0, _previousFrame.Length);
                _previousFrame = null;
            }
            _tracker.Reset();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            if (_previousFrame is not null)
            {
                Array.Clear(_previousFrame, 0, _previousFrame.Length);
                _previousFrame = null;
            }
            _tracker.Reset();
            _disposed = true;
        }
    }
}
