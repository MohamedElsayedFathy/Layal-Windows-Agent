using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SelfEvaluationServiceTests
{
    [TestMethod]
    public void LargerRecentExperienceWindowCanFeedTheFullSelfEvaluationBound()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("DPAPI-backed learning state is Windows-only.");

        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        for (var i = 0; i < 125; i++)
            learning.RecordExperience("intent-" + (i % 5), "Completed", verified: true);

        var fullWindow = learning.GetRecentExperiences(SelfEvaluationService.MaximumInputExperiences);
        var overLimit = learning.GetRecentExperiences(SelfEvaluationService.MaximumInputExperiences + 100);

        Assert.AreEqual(125, fullWindow.Count,
            "The learning service must expose more than its former 100-sample ceiling.");
        Assert.AreEqual(125, overLimit.Count,
            "Requested history must remain bounded by the service maximum.");
    }

    [TestMethod]
    public void ReviewWindowIsBilingualAccessibleAndReadOnly()
    {
        var report = SelfEvaluationService.Evaluate(new[]
        {
            new NativeExperience { Intent = "create_file", Verified = true },
            new NativeExperience { Intent = "create_file", Verified = true },
            new NativeExperience { Intent = "create_file", Verified = true },
            new NativeExperience { Intent = "create_file", Verified = false },
            new NativeExperience { Intent = "create_file", Verified = false },
            new NativeExperience { Intent = "create_file", Verified = false }
        });

        RunOnSta(() =>
        {
            var window = new Layal.Views.SelfEvaluationReviewWindow(report, isArabic: true);
            try
            {
                Assert.AreEqual(System.Windows.FlowDirection.RightToLeft, window.FlowDirection);
                Assert.AreEqual("مراجعة مقترحات تحسين ليال",
                    System.Windows.Automation.AutomationProperties.GetName(window));
                Assert.IsNotNull(window.Content);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try { action(); }
            catch (Exception exception) { failure = exception; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [TestMethod]
    public void EmptyOrSmallHistoryProducesNoImprovementProposal()
    {
        var report = SelfEvaluationService.Evaluate(new[]
        {
            Experience("greeting", true),
            Experience("greeting", true),
            Experience("greeting", true),
            Experience("greeting", true)
        });

        Assert.IsFalse(report.HasSufficientEvidence);
        Assert.AreEqual(0, report.Proposals.Count);
    }

    [TestMethod]
    public void RepeatedFailuresBelowTheGlobalEvidenceFloorDoNotCreateAProposal()
    {
        var report = SelfEvaluationService.Evaluate(new[]
        {
            Experience("click_ui_control", false),
            Experience("click_ui_control", false),
            Experience("click_ui_control", false)
        });

        Assert.IsFalse(report.HasSufficientEvidence);
        Assert.AreEqual(0, report.Proposals.Count);
    }

    [TestMethod]
    public void RepeatedUnverifiedIntentCreatesHumanReviewedProposal()
    {
        var report = SelfEvaluationService.Evaluate(new[]
        {
            Experience("browser_navigate", false),
            Experience("browser_navigate", false),
            Experience("browser_navigate", true),
            Experience("get_current_time", true),
            Experience("get_current_time", true)
        });

        var proposal = report.Proposals.Single();
        Assert.AreEqual("browser_navigate", proposal.Intent);
        Assert.AreEqual(3, proposal.SampleCount);
        Assert.AreEqual(1, proposal.VerifiedCount);
        Assert.AreEqual(2, proposal.UnverifiedCount);
        Assert.AreEqual("Review", proposal.Priority);
        Assert.IsTrue(proposal.RequiresHumanApproval);
        StringAssert.Contains(proposal.Recommendation, "regression test");
    }

    [TestMethod]
    public void RepeatedSevereFailuresAreRankedHighWithoutChangingAnyRule()
    {
        var experiences = Enumerable.Range(0, 5)
            .Select(_ => Experience("click_ui_control", false))
            .Concat(Enumerable.Range(0, 5).Select(_ => Experience("read_file", true)))
            .ToArray();

        var report = SelfEvaluationService.Evaluate(experiences);

        Assert.AreEqual(1, report.Proposals.Count);
        Assert.AreEqual("High", report.Proposals[0].Priority);
        Assert.AreEqual("click_ui_control", report.Proposals[0].Intent);
        Assert.IsTrue(report.Proposals[0].RequiresHumanApproval);
    }

    [TestMethod]
    public void InvalidThresholdsAndSampleCountsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            SelfEvaluationService.Evaluate(Array.Empty<NativeExperience>(), minimumSamplesPerIntent: 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            SelfEvaluationService.Evaluate(Array.Empty<NativeExperience>(), underperformanceThreshold: double.NaN));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            SelfEvaluationService.Evaluate(null!));
    }

    [TestMethod]
    public void EvaluationIsBoundedAndDoesNotExposeExperienceDetails()
    {
        var items = Enumerable.Range(0, 800)
            .Select(index => Experience(index % 2 == 0 ? "intent-a" : "intent-b", false))
            .ToArray();

        var report = SelfEvaluationService.Evaluate(items);

        Assert.AreEqual(SelfEvaluationService.MaximumInputExperiences, report.TotalExperienceCount);
        Assert.IsTrue(report.Proposals.Count <= SelfEvaluationService.MaximumProposals);
        Assert.IsFalse(report.Proposals.Any(item => item.Recommendation.Contains("private", StringComparison.OrdinalIgnoreCase)));
    }

    private static NativeExperience Experience(string intent, bool verified) => new()
    {
        Intent = intent,
        Outcome = verified ? "Completed" : "Failed",
        Verified = verified,
        RecordedAt = DateTimeOffset.UtcNow
    };
}
