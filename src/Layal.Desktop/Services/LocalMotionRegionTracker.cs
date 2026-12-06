using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.Services;

/// <summary>
/// Normalized geometric motion region with coordinates in the inclusive 0..1 range.
/// This is not an object label or an identity.
/// </summary>
public sealed record MotionRegionBox(double Left, double Top, double Width, double Height);

/// <summary>
/// Ephemeral track identity assigned only within one tracker instance/session.
/// </summary>
public sealed record TrackedMotionRegion(
    long TrackId,
    MotionRegionBox Region,
    int ConsecutiveFrames,
    int MissedFrames);

/// <summary>
/// Associates geometric motion regions between consecutive analyzed frames.
/// It tracks regions only, not semantic objects or people. IDs are local to this
/// instance, disappear after bounded missed frames, and are never persisted.
/// </summary>
public sealed class LocalMotionRegionTracker
{
    public const int MaximumRegionsPerFrame = 8;
    public const int MaximumMissedFrames = 2;
    private const double MinimumIntersectionOverUnion = 0.10d;
    private const double MaximumNormalizedCenterDistance = 0.10d;

    private readonly Dictionary<long, TrackState> _tracks = [];
    private long _nextTrackId = 1;
    private long _frameNumber;

    public IReadOnlyList<TrackedMotionRegion> Update(IReadOnlyList<MotionRegionBox> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        if (regions.Count > MaximumRegionsPerFrame)
            throw new ArgumentOutOfRangeException(nameof(regions),
                $"At most {MaximumRegionsPerFrame} motion regions can be tracked per frame.");

        foreach (var region in regions)
            ValidateRegion(region);

        _frameNumber++;
        var candidates = (
            from track in _tracks.Values
            from regionIndex in Enumerable.Range(0, regions.Count)
            let overlap = IntersectionOverUnion(track.Region, regions[regionIndex])
            let distance = CenterDistance(track.Region, regions[regionIndex])
            where overlap >= MinimumIntersectionOverUnion ||
                  distance <= MaximumNormalizedCenterDistance
            orderby overlap descending, distance ascending, track.TrackId ascending, regionIndex ascending
            select new Match(track.TrackId, regionIndex, overlap, distance)
        ).ToArray();

        var assignedTracks = new HashSet<long>();
        var assignedRegions = new HashSet<int>();

        foreach (var candidate in candidates)
        {
            if (!assignedTracks.Add(candidate.TrackId))
                continue;
            if (!assignedRegions.Add(candidate.RegionIndex))
            {
                assignedTracks.Remove(candidate.TrackId);
                continue;
            }

            var state = _tracks[candidate.TrackId];
            state.Region = regions[candidate.RegionIndex];
            state.ConsecutiveFrames++;
            state.MissedFrames = 0;
            state.LastSeenFrame = _frameNumber;
        }

        foreach (var track in _tracks.Values.ToArray())
        {
            if (assignedTracks.Contains(track.TrackId))
                continue;

            track.MissedFrames++;
            track.ConsecutiveFrames = 0;
            if (track.MissedFrames > MaximumMissedFrames)
                _tracks.Remove(track.TrackId);
        }

        for (var index = 0; index < regions.Count; index++)
        {
            if (assignedRegions.Contains(index))
                continue;

            var id = _nextTrackId++;
            _tracks.Add(id, new TrackState(id, regions[index], _frameNumber));
            assignedTracks.Add(id);
        }

        return _tracks.Values
            .Where(track => track.LastSeenFrame == _frameNumber)
            .OrderBy(track => track.TrackId)
            .Select(track => new TrackedMotionRegion(
                track.TrackId,
                track.Region,
                track.ConsecutiveFrames,
                track.MissedFrames))
            .ToArray();
    }

    public void Reset()
    {
        _tracks.Clear();
        _nextTrackId = 1;
        _frameNumber = 0;
    }

    private static void ValidateRegion(MotionRegionBox? region)
    {
        if (region is null ||
            !double.IsFinite(region.Left) ||
            !double.IsFinite(region.Top) ||
            !double.IsFinite(region.Width) ||
            !double.IsFinite(region.Height) ||
            region.Left < 0d ||
            region.Top < 0d ||
            region.Width <= 0d ||
            region.Height <= 0d ||
            region.Left + region.Width > 1.000001d ||
            region.Top + region.Height > 1.000001d)
        {
            throw new ArgumentException("Motion regions must be finite normalized boxes inside 0..1.", nameof(region));
        }
    }

    private static double IntersectionOverUnion(MotionRegionBox left, MotionRegionBox right)
    {
        var x1 = Math.Max(left.Left, right.Left);
        var y1 = Math.Max(left.Top, right.Top);
        var x2 = Math.Min(left.Left + left.Width, right.Left + right.Width);
        var y2 = Math.Min(left.Top + left.Height, right.Top + right.Height);
        var intersection = Math.Max(0d, x2 - x1) * Math.Max(0d, y2 - y1);
        if (intersection <= 0d)
            return 0d;
        var union = (left.Width * left.Height) + (right.Width * right.Height) - intersection;
        return union <= 0d ? 0d : intersection / union;
    }

    private static double CenterDistance(MotionRegionBox left, MotionRegionBox right)
    {
        var dx = (left.Left + left.Width / 2d) - (right.Left + right.Width / 2d);
        var dy = (left.Top + left.Height / 2d) - (right.Top + right.Height / 2d);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private sealed class TrackState(long trackId, MotionRegionBox region, long frameNumber)
    {
        public long TrackId { get; } = trackId;
        public MotionRegionBox Region { get; set; } = region;
        public int ConsecutiveFrames { get; set; } = 1;
        public int MissedFrames { get; set; }
        public long LastSeenFrame { get; set; } = frameNumber;
    }

    private sealed record Match(long TrackId, int RegionIndex, double IoU, double Distance);
}
