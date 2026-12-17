using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.Services;

[Flags]
public enum ModelCapability
{
    None = 0,
    TextChat = 1,
    StreamingText = 2,
    ToolCalling = 4,
    ImageInput = 8,
    RealtimeAudio = 16,
    StructuredJson = 32
}

public enum ModelTask
{
    TextChat,
    StreamingText,
    ToolExecution,
    ImageAnalysis,
    RealtimeVoice,
    StructuredJson
}

public sealed record ModelCapabilityProfile(
    string ProfileId,
    string ProviderName,
    string ModelId,
    bool IsLocal,
    bool IsEnabled,
    ModelCapability Capabilities,
    DateTimeOffset VerifiedAtUtc,
    string VerificationEvidence);

public sealed record ModelRouteRequest(
    ModelTask Task,
    string? PreferredProfileId = null,
    bool RequireLocal = false,
    bool AllowFallback = false);

public sealed record ModelRouteDecision(
    ModelCapabilityProfile? SelectedProfile,
    IReadOnlyList<string> RejectedProfiles,
    string Reason)
{
    public bool IsRoutable => SelectedProfile is not null;
}

/// <summary>
/// Routes only from explicitly verified capability declarations. It never infers capabilities
/// from a model family/name, never silently switches providers, and can enforce local-only work.
/// </summary>
public static class ModelCapabilityRouter
{
    public static readonly TimeSpan MaximumEvidenceAge = TimeSpan.FromDays(30);
    private static readonly IReadOnlyDictionary<ModelTask, ModelCapability> RequiredCapabilities =
        new Dictionary<ModelTask, ModelCapability>
        {
            [ModelTask.TextChat] = ModelCapability.TextChat,
            [ModelTask.StreamingText] = ModelCapability.TextChat | ModelCapability.StreamingText,
            [ModelTask.ToolExecution] = ModelCapability.TextChat | ModelCapability.ToolCalling,
            [ModelTask.ImageAnalysis] = ModelCapability.TextChat | ModelCapability.ImageInput,
            [ModelTask.RealtimeVoice] = ModelCapability.RealtimeAudio,
            [ModelTask.StructuredJson] = ModelCapability.TextChat | ModelCapability.StructuredJson
        };

    public static ModelCapability RequiredFor(ModelTask task) =>
        RequiredCapabilities.TryGetValue(task, out var value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(task));

    /// <summary>
    /// Routes directly from the persisted, DPAPI-protected registry. The caller still supplies
    /// an explicit task and preferred profile/fallback policy; registry presence never implies
    /// that a capability has been verified or that fallback is authorized.
    /// </summary>
    public static ModelRouteDecision Select(
        ModelCapabilityProfileStore profileStore,
        ModelRouteRequest request,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(profileStore);
        return Select(profileStore.GetAll(), request, now);
    }

    public static ModelRouteDecision Select(
        IEnumerable<ModelCapabilityProfile> profiles,
        ModelRouteRequest request,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(request);
        if (request.PreferredProfileId?.Length > 160)
            throw new ArgumentException("Preferred profile IDs are limited to 160 characters.", nameof(request));

        var currentTime = now ?? DateTimeOffset.UtcNow;
        var required = RequiredFor(request.Task);
        var source = profiles.Take(100).ToArray();
        var rejected = new List<string>();
        var eligible = new List<ModelCapabilityProfile>();

        foreach (var profile in source)
        {
            if (profile is null)
                continue;

            var reason = GetRejectionReason(profile, required, request.RequireLocal, currentTime);
            if (reason is not null)
                rejected.Add(Truncate(profile.ProfileId, 100) + ": " + reason);
            else
                eligible.Add(profile);
        }

        if (!string.IsNullOrWhiteSpace(request.PreferredProfileId))
        {
            var preferred = eligible.FirstOrDefault(item =>
                string.Equals(item.ProfileId, request.PreferredProfileId, StringComparison.Ordinal));
            if (preferred is not null)
                return new ModelRouteDecision(preferred, rejected, "The exact preferred profile has fresh evidence for every required capability.");

            if (!request.AllowFallback)
                return new ModelRouteDecision(
                    null,
                    rejected,
                    "The exact preferred profile is not verified for this task. Silent fallback is disabled.");
        }

        if (!request.AllowFallback && string.IsNullOrWhiteSpace(request.PreferredProfileId))
            return new ModelRouteDecision(
                null,
                rejected,
                "No explicit preferred profile was supplied and automatic fallback is disabled.");

        // RequireLocal has already filtered remote profiles above. For unrestricted
        // tasks, prefer the freshest verified evidence rather than silently favoring local
        // profiles when the caller did not request a local route.
        var selected = eligible
            .OrderByDescending(item => item.VerifiedAtUtc)
            .ThenBy(item => item.ProviderName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        return selected is null
            ? new ModelRouteDecision(null, rejected, "No enabled profile has fresh, explicit evidence for the requested capabilities.")
            : new ModelRouteDecision(selected, rejected, "Selected the highest-priority eligible profile using explicit capability evidence.");
    }

    private static string? GetRejectionReason(
        ModelCapabilityProfile profile,
        ModelCapability required,
        bool requireLocal,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(profile.ProfileId) || profile.ProfileId.Length > 160)
            return "invalid profile ID";
        if (string.IsNullOrWhiteSpace(profile.ProviderName) || profile.ProviderName.Length > 120)
            return "invalid provider name";
        if (string.IsNullOrWhiteSpace(profile.ModelId) || profile.ModelId.Length > 200)
            return "invalid model ID";
        if (!profile.IsEnabled)
            return "profile is disabled";
        if (requireLocal && !profile.IsLocal)
            return "task requires a local profile";
        if (string.IsNullOrWhiteSpace(profile.VerificationEvidence) || profile.VerificationEvidence.Length < 8)
            return "capability evidence is missing";
        if (profile.VerifiedAtUtc > now.AddMinutes(5))
            return "verification timestamp is in the future";
        if (now - profile.VerifiedAtUtc > MaximumEvidenceAge)
            return "capability evidence is stale";
        if ((profile.Capabilities & required) != required)
            return $"missing required capability flags: {required & ~profile.Capabilities}";
        return null;
    }

    private static string Truncate(string? value, int maximum) =>
        string.IsNullOrWhiteSpace(value) ? "unknown" :
        value.Length <= maximum ? value : value[..maximum] + "…";
}
