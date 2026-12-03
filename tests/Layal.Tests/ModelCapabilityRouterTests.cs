using System;
using System.Linq;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class ModelCapabilityRouterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void ToolExecutionRequiresExplicitToolCallingEvidence()
    {
        var chatOnly = Profile("chat-only", ModelCapability.TextChat);
        var decision = ModelCapabilityRouter.Select(
            new[] { chatOnly },
            new ModelRouteRequest(ModelTask.ToolExecution, "chat-only"),
            Now);

        Assert.IsFalse(decision.IsRoutable);
        StringAssert.Contains(decision.Reason, "fallback is disabled");
        Assert.IsTrue(decision.RejectedProfiles.Single().Contains("ToolCalling", StringComparison.Ordinal));
    }

    [TestMethod]
    public void PreferredProfileIsUsedOnlyWhenItHasAllFreshCapabilities()
    {
        var preferred = Profile("preferred", ModelCapability.TextChat | ModelCapability.ToolCalling);
        var other = Profile("other", ModelCapability.TextChat | ModelCapability.ToolCalling, isLocal: false);
        var decision = ModelCapabilityRouter.Select(
            new[] { other, preferred },
            new ModelRouteRequest(ModelTask.ToolExecution, "preferred"),
            Now);

        Assert.AreEqual("preferred", decision.SelectedProfile?.ProfileId);
    }

    [TestMethod]
    public void NoSilentFallbackOccursWhenPreferredProfileCannotHandleTask()
    {
        var profiles = new[]
        {
            Profile("preferred", ModelCapability.TextChat),
            Profile("alternative", ModelCapability.TextChat | ModelCapability.ImageInput)
        };
        var decision = ModelCapabilityRouter.Select(
            profiles,
            new ModelRouteRequest(ModelTask.ImageAnalysis, "preferred"),
            Now);

        Assert.IsFalse(decision.IsRoutable);
        StringAssert.Contains(decision.Reason, "fallback is disabled");
    }

    [TestMethod]
    public void ExplicitFallbackMayChooseOnlyCapabilityVerifiedAlternatives()
    {
        var profiles = new[]
        {
            Profile("bad", ModelCapability.TextChat),
            Profile("good", ModelCapability.TextChat | ModelCapability.ImageInput, isLocal: false)
        };
        var decision = ModelCapabilityRouter.Select(
            profiles,
            new ModelRouteRequest(ModelTask.ImageAnalysis, "missing", AllowFallback: true),
            Now);

        Assert.AreEqual("good", decision.SelectedProfile?.ProfileId);
    }

    [TestMethod]
    public void UnrestrictedRoutingPrefersFreshestEvidenceInsteadOfImplicitLocalPreference()
    {
        var olderLocal = Profile("older-local", ModelCapability.TextChat) with
        {
            VerifiedAtUtc = Now - TimeSpan.FromDays(10)
        };
        var newerRemote = Profile("newer-remote", ModelCapability.TextChat, isLocal: false) with
        {
            VerifiedAtUtc = Now - TimeSpan.FromDays(1)
        };

        var decision = ModelCapabilityRouter.Select(
            new[] { olderLocal, newerRemote },
            new ModelRouteRequest(ModelTask.TextChat, AllowFallback: true),
            Now);

        Assert.AreEqual("newer-remote", decision.SelectedProfile?.ProfileId);
    }

    [TestMethod]
    public void LocalOnlyTaskRejectsRemoteProfilesEvenWhenTheirCapabilitiesMatch()
    {
        var remote = Profile("remote", ModelCapability.TextChat | ModelCapability.ImageInput, isLocal: false);
        var decision = ModelCapabilityRouter.Select(
            new[] { remote },
            new ModelRouteRequest(ModelTask.ImageAnalysis, RequireLocal: true, AllowFallback: true),
            Now);

        Assert.IsFalse(decision.IsRoutable);
        StringAssert.Contains(decision.RejectedProfiles.Single(), "requires a local profile");
    }

    [TestMethod]
    public void StaleOrMissingEvidenceNeverGrantsCapabilities()
    {
        var stale = Profile("stale", ModelCapability.TextChat | ModelCapability.StreamingText) with
        {
            VerifiedAtUtc = Now - TimeSpan.FromDays(31)
        };
        var missing = Profile("missing", ModelCapability.TextChat | ModelCapability.StreamingText) with
        {
            VerificationEvidence = string.Empty
        };
        var decision = ModelCapabilityRouter.Select(
            new[] { stale, missing },
            new ModelRouteRequest(ModelTask.StreamingText, AllowFallback: true),
            Now);

        Assert.IsFalse(decision.IsRoutable);
        Assert.AreEqual(2, decision.RejectedProfiles.Count);
    }

    [TestMethod]
    public void RealtimeVoiceAndStructuredOutputHaveSeparateCapabilityRequirements()
    {
        Assert.AreEqual(ModelCapability.RealtimeAudio,
            ModelCapabilityRouter.RequiredFor(ModelTask.RealtimeVoice));
        Assert.AreEqual(ModelCapability.TextChat | ModelCapability.StructuredJson,
            ModelCapabilityRouter.RequiredFor(ModelTask.StructuredJson));
    }

    private static ModelCapabilityProfile Profile(
        string id,
        ModelCapability capabilities,
        bool isLocal = true) =>
        new(id, isLocal ? "Ollama local" : "Remote provider",
            "model-explicit-id", isLocal, true, capabilities,
            Now, "manual test run with recorded request/response evidence");
}
