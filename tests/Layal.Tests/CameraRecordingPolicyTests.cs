using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class CameraRecordingPolicyTests
{
    [TestMethod]
    public void RecordingRequiresAnAvailableCameraFrameAndExplicitUserConsent()
    {
        Assert.IsTrue(CameraRecordingPolicy.CanStart(true, true, true, false, false, false));
        Assert.IsFalse(CameraRecordingPolicy.CanStart(true, true, false, false, false, false));
        Assert.IsFalse(CameraRecordingPolicy.CanStart(false, true, true, false, false, false));
        Assert.IsFalse(CameraRecordingPolicy.CanStart(true, false, true, false, false, false));
    }

    [TestMethod]
    public void RecordingCannotStartAcrossPrivacyOrLifecycleBoundaries()
    {
        Assert.IsFalse(CameraRecordingPolicy.CanStart(true, true, true, true, false, false));
        Assert.IsFalse(CameraRecordingPolicy.CanStart(true, true, true, false, true, false));
        Assert.IsFalse(CameraRecordingPolicy.CanStart(true, true, true, false, false, true));
    }

    [TestMethod]
    public void RecordingStopsAtPrivacyShutdownWindowCloseOrConfiguredBounds()
    {
        Assert.IsTrue(CameraRecordingPolicy.ShouldStop(true, false, false, TimeSpan.Zero, 0));
        Assert.IsTrue(CameraRecordingPolicy.ShouldStop(false, true, false, TimeSpan.Zero, 0));
        Assert.IsTrue(CameraRecordingPolicy.ShouldStop(false, false, true, TimeSpan.Zero, 0));
        Assert.IsTrue(CameraRecordingPolicy.ShouldStop(false, false, false, CameraRecordingPolicy.MaximumRecordingDuration, 0));
        Assert.IsTrue(CameraRecordingPolicy.ShouldStop(false, false, false, TimeSpan.Zero, CameraRecordingPolicy.MaximumRecordingBytes));
        Assert.IsFalse(CameraRecordingPolicy.ShouldStop(false, false, false, TimeSpan.FromMinutes(1), 1024));
    }
}
