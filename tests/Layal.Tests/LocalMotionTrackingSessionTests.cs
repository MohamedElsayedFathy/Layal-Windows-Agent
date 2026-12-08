using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OpenCvSharp;

namespace Layal.Tests;

[TestClass]
public sealed class LocalMotionTrackingSessionTests
{
    [TestMethod]
    public void FirstFrameEstablishesBaselineWithoutReportingMotion()
    {
        using var image = new Mat(100, 160, MatType.CV_8UC3, Scalar.Black);
        Cv2.ImEncode(".jpg", image, out var encoded);
        using var session = new LocalMotionTrackingSession();

        var report = session.ProcessFrame(encoded);

        Assert.IsNull(report);
        Assert.IsTrue(session.HasBaseline);
    }

    [TestMethod]
    public void ConsecutiveFramesProduceOnlyBoundedGeometricRegions()
    {
        using var first = new Mat(120, 180, MatType.CV_8UC3, Scalar.Black);
        using var second = new Mat(120, 180, MatType.CV_8UC3, Scalar.Black);
        Cv2.Rectangle(first, new Rect(15, 30, 45, 40), Scalar.White, -1);
        Cv2.Rectangle(second, new Rect(70, 30, 45, 40), Scalar.White, -1);
        Cv2.ImEncode(".jpg", first, out var previous);
        Cv2.ImEncode(".jpg", second, out var current);
        using var session = new LocalMotionTrackingSession();

        Assert.IsNull(session.ProcessFrame(previous));
        var report = session.ProcessFrame(current);

        Assert.IsNotNull(report);
        Assert.AreEqual(180, report.ImageWidth);
        Assert.AreEqual(120, report.ImageHeight);
        Assert.IsTrue(report.ChangedPixelPercent > 0d);
        Assert.IsTrue(report.Regions.Count <= LocalMotionRegionTracker.MaximumRegionsPerFrame);
        foreach (var region in report.Regions)
        {
            Assert.IsTrue(region.Region.Left >= 0d && region.Region.Left <= 1d);
            Assert.IsTrue(region.Region.Top >= 0d && region.Region.Top <= 1d);
            Assert.IsTrue(region.Region.Width > 0d && region.Region.Width <= 1d);
            Assert.IsTrue(region.Region.Height > 0d && region.Region.Height <= 1d);
        }
    }

    [TestMethod]
    public void ResetClearsTheBaselineAndTrackingSession()
    {
        using var image = new Mat(80, 100, MatType.CV_8UC3, Scalar.Black);
        Cv2.ImEncode(".jpg", image, out var encoded);
        using var session = new LocalMotionTrackingSession();

        session.ProcessFrame(encoded);
        Assert.IsTrue(session.HasBaseline);

        session.Reset();

        Assert.IsFalse(session.HasBaseline);
        Assert.IsNull(session.ProcessFrame(encoded));
    }

    [TestMethod]
    public void RejectsEmptyAndOversizedFrames()
    {
        using var session = new LocalMotionTrackingSession();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.ProcessFrame(Array.Empty<byte>()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            session.ProcessFrame(new byte[LocalFrameMotionAnalyzer.MaximumEncodedImageBytes + 1]));
    }

    [TestMethod]
    public void CancellationIsCheckedBeforeAFrameCanReplaceTheBaseline()
    {
        using var image = new Mat(80, 100, MatType.CV_8UC3, Scalar.Black);
        Cv2.ImEncode(".jpg", image, out var encoded);
        using var session = new LocalMotionTrackingSession();
        session.ProcessFrame(encoded);
        using var cancellation = new System.Threading.CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            session.ProcessFrame(encoded, cancellation.Token));
        Assert.IsTrue(session.HasBaseline);
    }

    [TestMethod]
    public void MotionResultPolicyPublishesOnlyForTheSameActiveConsentedSource()
    {
        var source = new object();

        Assert.IsTrue(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, source, captureReady: true, trackingEnabled: true,
            isClosing: false, privacyAllowed: true));
        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, new object(), captureReady: true, trackingEnabled: true,
            isClosing: false, privacyAllowed: true));
    }

    [TestMethod]
    public void MotionResultPolicyRejectsResultsAfterCapturePrivacyOrSessionStops()
    {
        var source = new object();

        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            null, source, captureReady: true, trackingEnabled: true,
            isClosing: false, privacyAllowed: true));
        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, source, captureReady: false, trackingEnabled: true,
            isClosing: false, privacyAllowed: true));
        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, source, captureReady: true, trackingEnabled: false,
            isClosing: false, privacyAllowed: true));
        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, source, captureReady: true, trackingEnabled: true,
            isClosing: true, privacyAllowed: true));
        Assert.IsFalse(LocalMotionTrackingResultPolicy.ShouldPublish(
            source, source, captureReady: true, trackingEnabled: true,
            isClosing: false, privacyAllowed: false));
    }

    [TestMethod]
    public void DisposeClearsSessionAndRejectsFurtherFrames()
    {
        using var image = new Mat(80, 100, MatType.CV_8UC3, Scalar.Black);
        Cv2.ImEncode(".jpg", image, out var encoded);
        var session = new LocalMotionTrackingSession();
        session.ProcessFrame(encoded);

        session.Dispose();

        Assert.IsFalse(session.HasBaseline);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.ProcessFrame(encoded));
    }
}
