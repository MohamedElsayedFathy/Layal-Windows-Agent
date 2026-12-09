using Layal.Desktop.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class CameraFrameAnalysisPolicyTests
{
    [TestMethod]
    public void ManualFrameAnalysisRequiresLocalVisionAReadyFrameAndNoPrivacyBlock()
    {
        Assert.IsTrue(CameraFrameAnalysisPolicy.CanAnalyzeManually(
            localVisionAvailable: true,
            captureReady: true,
            hasFrame: true,
            privacyShieldEnabled: false,
            appExiting: false,
            windowClosing: false));

        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(false, true, true, false, false, false));
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(true, false, true, false, false, false));
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(true, true, false, false, false, false));
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(true, true, true, true, false, false));
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(true, true, true, false, true, false));
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanAnalyzeManually(true, true, true, false, false, true));
    }

    [TestMethod]
    public void PeriodicObservationRequiresItsOwnExplicitConsent()
    {
        Assert.IsFalse(CameraFrameAnalysisPolicy.CanObserveAutomatically(
            true, true, true, false, false, false, explicitUserConsent: false));

        Assert.IsTrue(CameraFrameAnalysisPolicy.CanObserveAutomatically(
            true, true, true, false, false, false, explicitUserConsent: true));

        Assert.IsFalse(CameraFrameAnalysisPolicy.CanObserveAutomatically(
            true, true, true, true, false, false, explicitUserConsent: true));
    }
}
