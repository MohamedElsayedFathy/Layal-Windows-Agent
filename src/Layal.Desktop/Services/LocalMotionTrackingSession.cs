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
    private long _generation;
    private bool _processing;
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

        byte[] previousFrame;
        long generation;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_processing)
                throw new InvalidOperationException("A camera frame is already being analyzed in this tracking session.");

            if (_previousFrame is null)
            {
                _previousFrame = currentEncodedImage.ToArray();
                return null;
            }

            _processing = true;
            generation = _generation;
            previousFrame = _previousFrame.ToArray();
        }

        try
        {
            // Expensive image processing runs outside the session lock. Reset/Dispose can
            // cancel the session and clear the saved frame without blocking the UI thread.
            var analysis = LocalFrameMotionAnalyzer.Analyze(previousFrame, currentEncodedImage);
            cancellationToken.ThrowIfCancellationRequested();

            var normalizedRegions = analysis.MotionRegions
                .Select(region => new MotionRegionBox(
                    region.LeftPercent / 100d,
                    region.TopPercent / 100d,
                    region.WidthPercent / 100d,
                    region.HeightPercent / 100d))
                .ToArray();

            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                if (_generation != generation)
                    throw new OperationCanceledException("The motion tracking session was reset while a frame was being analyzed.");

                var tracked = _tracker.Update(normalizedRegions);
                var nextBaseline = currentEncodedImage.ToArray();
                if (_previousFrame is not null)
                    Array.Clear(_previousFrame, 0, _previousFrame.Length);
                _previousFrame = nextBaseline;

                return new LocalMotionTrackingReport(
                    analysis.ImageWidth,
                    analysis.ImageHeight,
                    analysis.ChangedPixelPercent,
                    tracked);
            }
        }
        finally
        {
            Array.Clear(previousFrame, 0, previousFrame.Length);
            lock (_sync)
                _processing = false;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _generation++;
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
            _generation++;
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
