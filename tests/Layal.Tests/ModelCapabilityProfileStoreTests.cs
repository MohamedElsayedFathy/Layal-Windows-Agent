using System;
using System.IO;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class ModelCapabilityProfileStoreTests
{
    private static readonly DateTimeOffset VerifiedAt =
        new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void PersistsProfilesAcrossStoreInstancesUsingProtectedStorage()
    {
        using var temp = new TestTempDirectory();
        var path = Path.Combine(temp.Path, "model-capabilities.dpapi");
        var profile = Profile("local-chat", ModelCapability.TextChat | ModelCapability.StreamingText);

        new ModelCapabilityProfileStore(path).Upsert(profile);
        var loaded = new ModelCapabilityProfileStore(path).GetAll();

        Assert.AreEqual(1, loaded.Count);
        Assert.AreEqual(profile, loaded[0]);
        Assert.IsTrue(File.Exists(path));
    }

    [TestMethod]
    public void UpsertReplacesTheSameProfileIdWithoutCreatingCaseVariantDuplicates()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));
        store.Upsert(Profile("Local-Chat", ModelCapability.TextChat));

        var updated = Profile("local-chat", ModelCapability.TextChat | ModelCapability.StreamingText);
        store.Upsert(updated);

        var profiles = store.GetAll();
        Assert.AreEqual(1, profiles.Count);
        Assert.AreEqual(ModelCapability.TextChat | ModelCapability.StreamingText, profiles[0].Capabilities);
    }

    [TestMethod]
    public void RouterCanSelectFromPersistedProfilesOnlyWithExplicitPreference()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));
        store.Upsert(Profile("local-chat", ModelCapability.TextChat));

        var decision = ModelCapabilityRouter.Select(
            store,
            new ModelRouteRequest(ModelTask.TextChat, PreferredProfileId: "local-chat", RequireLocal: true));

        Assert.IsTrue(decision.IsRoutable);
        Assert.AreEqual("local-chat", decision.SelectedProfile!.ProfileId);
    }

    [TestMethod]
    public void NormalizesProfileIdentityAndEvidenceBeforePersisting()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));
        var profile = Profile(" local-chat ", ModelCapability.TextChat) with
        {
            ProviderName = " Ollama local ",
            ModelId = " qwen3:8b ",
            VerificationEvidence = " verification-run:2026-12-17/profile "
        };

        store.Upsert(profile);

        var profiles = store.GetAll();
        Assert.AreEqual(1, profiles.Count);
        var loaded = profiles[0];
        Assert.AreEqual("local-chat", loaded.ProfileId);
        Assert.AreEqual("Ollama local", loaded.ProviderName);
        Assert.AreEqual("qwen3:8b", loaded.ModelId);
        Assert.AreEqual("verification-run:2026-12-17/profile", loaded.VerificationEvidence);
    }

    [TestMethod]
    public void RemoveUsesCaseInsensitiveStableProfileIdentity()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));
        store.Upsert(Profile("local-chat", ModelCapability.TextChat));

        Assert.IsTrue(store.Remove("LOCAL-CHAT"));
        Assert.IsFalse(store.Remove("local-chat"));
        Assert.AreEqual(0, store.GetAll().Count);
    }

    [TestMethod]
    public void RejectsMissingOrUnboundedEvidenceAndUnknownCapabilityFlags()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));

        Assert.ThrowsExactly<ArgumentException>(() =>
            store.Upsert(Profile("missing-evidence", ModelCapability.TextChat) with { VerificationEvidence = "" }));
        Assert.ThrowsExactly<ArgumentException>(() =>
            store.Upsert(Profile("unknown-capability", (ModelCapability)128)));
        Assert.ThrowsExactly<ArgumentException>(() =>
            store.Upsert(Profile("control-evidence", ModelCapability.TextChat) with { VerificationEvidence = "probe\nsecret" }));
        Assert.AreEqual(0, store.GetAll().Count);
    }

    [TestMethod]
    public void RejectsMoreThanTheConfiguredMaximumWithoutWritingTheExtraProfile()
    {
        using var temp = new TestTempDirectory();
        var store = new ModelCapabilityProfileStore(Path.Combine(temp.Path, "profiles.dpapi"));
        for (var index = 0; index < ModelCapabilityProfileStore.MaximumProfiles; index++)
            store.Upsert(Profile($"profile-{index:000}", ModelCapability.TextChat));

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            store.Upsert(Profile("overflow-profile", ModelCapability.TextChat)));
        Assert.AreEqual(ModelCapabilityProfileStore.MaximumProfiles, store.GetAll().Count);
    }

    private static ModelCapabilityProfile Profile(string id, ModelCapability capabilities) =>
        new(id, "Ollama local", "qwen3:8b", true, true, capabilities,
            VerifiedAt, "verification-run:2026-12-17/model-profile");
}
