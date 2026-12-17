using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Layal.Services;

/// <summary>
/// Persists explicitly verified model capability profiles in a DPAPI-protected local store.
/// It stores evidence references and model identity only; provider secrets and raw probe payloads
/// must remain in their dedicated stores and must never be copied into this registry.
/// </summary>
public sealed class ModelCapabilityProfileStore
{
    public const int MaximumProfiles = 100;
    private const int MaximumEvidenceCharacters = 512;
    private const ModelCapability AllowedCapabilities =
        ModelCapability.TextChat |
        ModelCapability.StreamingText |
        ModelCapability.ToolCalling |
        ModelCapability.ImageInput |
        ModelCapability.RealtimeAudio |
        ModelCapability.StructuredJson;

    private readonly ProtectedJsonStore<List<ModelCapabilityProfile>> _store;
    private readonly object _sync = new();

    public ModelCapabilityProfileStore(string protectedStorePath)
    {
        _store = new ProtectedJsonStore<List<ModelCapabilityProfile>>(protectedStorePath);
    }

    public IReadOnlyList<ModelCapabilityProfile> GetAll()
    {
        lock (_sync)
        {
            var profiles = LoadValidated();
            return profiles
                .OrderBy(profile => profile.ProviderName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(profile => profile.ModelId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(profile => profile.ProfileId, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public void Upsert(ModelCapabilityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile = NormalizeProfile(profile);
        ValidateProfile(profile);
        lock (_sync)
        {
            var profiles = LoadValidated();
            var index = profiles.FindIndex(item =>
                string.Equals(item.ProfileId, profile.ProfileId, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                profiles[index] = profile;
            }
            else
            {
                if (profiles.Count >= MaximumProfiles)
                    throw new InvalidOperationException($"The model capability registry is limited to {MaximumProfiles} profiles.");
                profiles.Add(profile);
            }

            _store.Save(profiles);
        }
    }

    public bool Remove(string profileId)
    {
        profileId = ValidateText(profileId, nameof(profileId), 160);
        lock (_sync)
        {
            var profiles = LoadValidated();
            var removed = profiles.RemoveAll(item =>
                string.Equals(item.ProfileId, profileId, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
                _store.Save(profiles);
            return removed;
        }
    }

    private List<ModelCapabilityProfile> LoadValidated()
    {
        var profiles = _store.Load(new List<ModelCapabilityProfile>());
        if (profiles.Count > MaximumProfiles)
            throw new InvalidDataException($"The protected model capability registry exceeds {MaximumProfiles} profiles.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            ValidateProfile(profile);
            if (!seen.Add(profile.ProfileId))
                throw new InvalidDataException("The protected model capability registry contains duplicate profile IDs.");
        }
        return profiles;
    }

    private static ModelCapabilityProfile NormalizeProfile(ModelCapabilityProfile profile) =>
        profile with
        {
            ProfileId = ValidateText(profile.ProfileId, nameof(profile.ProfileId), 160),
            ProviderName = ValidateText(profile.ProviderName, nameof(profile.ProviderName), 120),
            ModelId = ValidateText(profile.ModelId, nameof(profile.ModelId), 200),
            VerificationEvidence = profile.VerificationEvidence?.Trim() ?? string.Empty
        };

    private static void ValidateProfile(ModelCapabilityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _ = ValidateText(profile.ProfileId, nameof(profile.ProfileId), 160);
        _ = ValidateText(profile.ProviderName, nameof(profile.ProviderName), 120);
        _ = ValidateText(profile.ModelId, nameof(profile.ModelId), 200);
        if (string.IsNullOrWhiteSpace(profile.VerificationEvidence) ||
            profile.VerificationEvidence.Length > MaximumEvidenceCharacters ||
            profile.VerificationEvidence.Any(char.IsControl))
            throw new ArgumentException(
                $"Verification evidence must be a non-empty, printable reference of at most {MaximumEvidenceCharacters} characters.",
                nameof(profile));
        if (profile.VerifiedAtUtc == default)
            throw new ArgumentException("A profile must include the timestamp of its capability verification.", nameof(profile));
        if ((profile.Capabilities & ~AllowedCapabilities) != 0)
            throw new ArgumentException("A profile contains unknown model capability flags.", nameof(profile));
    }

    private static string ValidateText(string? value, string parameterName, int maximum)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (normalized.Length is < 1 || normalized.Length > maximum || normalized.Any(char.IsControl))
            throw new ArgumentException($"The value must contain 1 to {maximum} printable characters.", parameterName);
        return normalized;
    }
}
