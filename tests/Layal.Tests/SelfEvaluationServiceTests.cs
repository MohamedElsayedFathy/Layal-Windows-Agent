using System;
using System.Collections.Generic;
using System.Linq;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SelfEvaluationServiceTests
{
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
