using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class LocalMotionRegionTrackerTests
{
    [TestMethod]
    public void KeepsTrackIdWhenARegionMovesSlightlyAcrossFrames()
    {
        var tracker = new LocalMotionRegionTracker();
        var first = tracker.Update([new MotionRegionBox(0.10, 0.10, 0.20, 0.20)]);
        var second = tracker.Update([new MotionRegionBox(0.12, 0.11, 0.20, 0.20)]);

        Assert.AreEqual(1L, first[0].TrackId);
        Assert.AreEqual(first[0].TrackId, second[0].TrackId);
        Assert.AreEqual(2, second[0].ConsecutiveFrames);
        Assert.AreEqual(0, second[0].MissedFrames);
    }

    [TestMethod]
    public void AssignsIndependentIdsToSeparateRegions()
    {
        var tracker = new LocalMotionRegionTracker();
        var result = tracker.Update([
            new MotionRegionBox(0.05, 0.05, 0.10, 0.10),
            new MotionRegionBox(0.75, 0.75, 0.10, 0.10)
        ]);

        Assert.AreEqual(2, result.Count);
        Assert.AreNotEqual(result[0].TrackId, result[1].TrackId);
    }

    [TestMethod]
    public void RetainsTrackAcrossTwoMissedFramesThenExpiresIt()
    {
        var tracker = new LocalMotionRegionTracker();
        var first = tracker.Update([new MotionRegionBox(0.10, 0.10, 0.20, 0.20)])[0];
        Assert.AreEqual(0, tracker.Update(Array.Empty<MotionRegionBox>()).Count);
        Assert.AreEqual(0, tracker.Update(Array.Empty<MotionRegionBox>()).Count);
        Assert.AreEqual(0, tracker.Update(Array.Empty<MotionRegionBox>()).Count);

        var afterExpiry = tracker.Update([
            new MotionRegionBox(0.10, 0.10, 0.20, 0.20)
        ])[0];

        Assert.AreNotEqual(first.TrackId, afterExpiry.TrackId);
        Assert.AreEqual(1, afterExpiry.ConsecutiveFrames);
    }

    [TestMethod]
    public void ResetClearsTracksAndRestartsSessionLocalIds()
    {
        var tracker = new LocalMotionRegionTracker();
        tracker.Update([new MotionRegionBox(0.1, 0.1, 0.2, 0.2)]);
        tracker.Reset();
        var next = tracker.Update([new MotionRegionBox(0.1, 0.1, 0.2, 0.2)]);
        Assert.AreEqual(1L, next[0].TrackId);
    }

    [TestMethod]
    public void RejectsInvalidAndExcessiveRegions()
    {
        var tracker = new LocalMotionRegionTracker();
        Assert.ThrowsExactly<ArgumentException>(() =>
            tracker.Update([new MotionRegionBox(double.NaN, 0, 0.1, 0.1)]));
        Assert.ThrowsExactly<ArgumentException>(() =>
            tracker.Update([new MotionRegionBox(0.9, 0, 0.2, 0.1)]));
        var tooMany = new MotionRegionBox[LocalMotionRegionTracker.MaximumRegionsPerFrame + 1];
        for (var i = 0; i < tooMany.Length; i++)
            tooMany[i] = new MotionRegionBox(0.01 * i, 0.1, 0.005, 0.005);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tracker.Update(tooMany));
    }

    [TestMethod]
    public void NewTrackGetsNewIdAfterPreviousRegionDisappears()
    {
        var tracker = new LocalMotionRegionTracker();
        var first = tracker.Update([new MotionRegionBox(0.05, 0.05, 0.1, 0.1)])[0];
        var second = tracker.Update([new MotionRegionBox(0.7, 0.7, 0.1, 0.1)])[0];
        Assert.AreNotEqual(first.TrackId, second.TrackId);
    }
}
