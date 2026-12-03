using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class AdaptivePerformanceBudgetTests
{
    [TestMethod]
    public void NormalProcessLoadKeepsFullCameraCadence()
    {
        var budget = AdaptivePerformancePolicy.Evaluate(PerformanceLoadLevel.Normal);

        Assert.AreEqual(TimeSpan.FromMilliseconds(120), budget.CameraPreviewInterval);
        Assert.AreEqual(TimeSpan.FromSeconds(10), budget.CameraObservationInterval);
    }

    [TestMethod]
    public void ElevatedAndConstrainedBudgetsReducePreviewAndAnalysisWork()
    {
        var elevated = AdaptivePerformancePolicy.Evaluate(PerformanceLoadLevel.Elevated);
        var constrained = AdaptivePerformancePolicy.Evaluate(PerformanceLoadLevel.Constrained);

        Assert.AreEqual(TimeSpan.FromMilliseconds(200), elevated.CameraPreviewInterval);
        Assert.AreEqual(TimeSpan.FromSeconds(15), elevated.CameraObservationInterval);
        Assert.AreEqual(TimeSpan.FromMilliseconds(400), constrained.CameraPreviewInterval);
        Assert.AreEqual(TimeSpan.FromSeconds(30), constrained.CameraObservationInterval);
        Assert.IsTrue(constrained.CameraPreviewInterval > elevated.CameraPreviewInterval);
        Assert.IsTrue(constrained.CameraObservationInterval > elevated.CameraObservationInterval);
    }

    [TestMethod]
    public void LoadClassificationUsesOnlyTheSuppliedLayalProcessMeasurement()
    {
        Assert.AreEqual(PerformanceLoadLevel.Normal, AdaptivePerformancePolicy.Classify(Sample(25, 400 * MiB)));
        Assert.AreEqual(PerformanceLoadLevel.Elevated, AdaptivePerformancePolicy.Classify(Sample(60, 200 * MiB)));
        Assert.AreEqual(PerformanceLoadLevel.Elevated, AdaptivePerformancePolicy.Classify(Sample(15, 1024 * MiB)));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, AdaptivePerformancePolicy.Classify(Sample(85, 200 * MiB)));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, AdaptivePerformancePolicy.Classify(Sample(10, 2L * 1024 * MiB)));
    }

    [TestMethod]
    public void TwoConsecutiveOverloadSamplesThrottleCameraWork()
    {
        var controller = new PerformanceBudgetController();

        var first = controller.Observe(Sample(90, 512 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Normal, first.LoadLevel,
            "A single short spike must not immediately change the camera cadence.");

        var second = controller.Observe(Sample(90, 512 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, second.LoadLevel);
        Assert.AreEqual(TimeSpan.FromMilliseconds(400), second.CameraPreviewInterval);
    }

    [TestMethod]
    public void ThreeHealthySamplesAreRequiredBeforeRestoringNormalCadence()
    {
        var controller = new PerformanceBudgetController();
        controller.Observe(Sample(90, 512 * MiB));
        controller.Observe(Sample(90, 512 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Current.LoadLevel);

        var first = controller.Observe(Sample(10, 300 * MiB));
        var second = controller.Observe(Sample(10, 300 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, first.LoadLevel);
        Assert.AreEqual(PerformanceLoadLevel.Constrained, second.LoadLevel);

        var third = controller.Observe(Sample(10, 300 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Elevated, third.LoadLevel,
            "Recovery must lower the budget by one level, even when telemetry is already normal.");

        controller.Observe(Sample(10, 300 * MiB));
        controller.Observe(Sample(10, 300 * MiB));
        var sixth = controller.Observe(Sample(10, 300 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Normal, sixth.LoadLevel);
    }

    [TestMethod]
    public void ControllerCanRecoverOneLevelAtATimeAndReset()
    {
        var controller = new PerformanceBudgetController();
        controller.Observe(Sample(90, 3L * 1024 * MiB));
        controller.Observe(Sample(90, 3L * 1024 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Current.LoadLevel);

        controller.Observe(Sample(70, 512 * MiB));
        controller.Observe(Sample(70, 512 * MiB));
        controller.Observe(Sample(70, 512 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Elevated, controller.Current.LoadLevel);

        controller.Reset();
        Assert.AreEqual(PerformanceLoadLevel.Normal, controller.Current.LoadLevel);
    }

    [TestMethod]
    public void InvalidMeasurementsImmediatelyThrottleCameraAndRequireHealthyRecoverySamples()
    {
        var controller = new PerformanceBudgetController();
        var invalidCpu = Sample(double.NaN, 512 * MiB);
        var invalidMemory = Sample(10, -1);

        Assert.AreEqual(PerformanceLoadLevel.Constrained, AdaptivePerformancePolicy.Classify(invalidCpu));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Observe(invalidCpu).LoadLevel,
            "Untrusted CPU telemetry must immediately select the constrained cadence.");

        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Observe(Sample(10, 300 * MiB)).LoadLevel);
        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Observe(Sample(10, 300 * MiB)).LoadLevel);
        Assert.AreEqual(PerformanceLoadLevel.Elevated, controller.Observe(Sample(10, 300 * MiB)).LoadLevel,
            "Three consecutive healthy samples recover one level from invalid telemetry.");
        controller.Observe(Sample(10, 300 * MiB));
        controller.Observe(Sample(10, 300 * MiB));
        Assert.AreEqual(PerformanceLoadLevel.Normal, controller.Observe(Sample(10, 300 * MiB)).LoadLevel);

        Assert.AreEqual(PerformanceLoadLevel.Constrained, AdaptivePerformancePolicy.Classify(invalidMemory));
        Assert.AreEqual(PerformanceLoadLevel.Constrained, controller.Observe(invalidMemory).LoadLevel,
            "Invalid memory telemetry must immediately fail to the constrained cadence.");

        Assert.AreEqual(PerformanceLoadLevel.Constrained,
            controller.Observe(Sample(101, 300 * MiB)).LoadLevel,
            "CPU percentages outside the valid range must also fail closed.");
    }

    [TestMethod]
    public void TelemetryFailureImmediatelySelectsConstrainedBudget()
    {
        var controller = new PerformanceBudgetController();

        var budget = controller.FailClosed();

        Assert.AreEqual(PerformanceLoadLevel.Constrained, budget.LoadLevel);
        Assert.AreEqual(TimeSpan.FromMilliseconds(400), budget.CameraPreviewInterval);
        Assert.AreEqual(TimeSpan.FromSeconds(30), budget.CameraObservationInterval);
    }

    private const long MiB = 1024L * 1024;

    private static PerformanceMeasurement Sample(double cpuPercent, long privateBytes) =>
        new(
            DateTimeOffset.UtcNow,
            TimeSpan.FromMilliseconds(150),
            cpuPercent,
            Math.Max(1, privateBytes / 2),
            privateBytes,
            32 * MiB,
            24,
            0,
            0,
            0);
}
