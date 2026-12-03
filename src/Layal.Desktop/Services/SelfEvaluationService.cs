using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.Services;

public sealed record SelfEvaluationProposal(
    string Intent,
    int SampleCount,
    int VerifiedCount,
    int UnverifiedCount,
    double VerifiedSuccessRate,
    string Priority,
    string Recommendation,
    bool RequiresHumanApproval);

public sealed record SelfEvaluationReport(
    DateTimeOffset GeneratedAtUtc,
    int TotalExperienceCount,
    int EvaluatedIntentCount,
    IReadOnlyList<SelfEvaluationProposal> Proposals)
{
    public bool HasSufficientEvidence => TotalExperienceCount >= SelfEvaluationService.MinimumTotalSamples;
}

/// <summary>
/// Produces evidence-based, local improvement proposals from bounded native-agent outcome metadata.
/// It never reads conversation text, changes permissions, edits source, or trains model weights.
/// </summary>
public static class SelfEvaluationService
{
    public const int MinimumTotalSamples = 5;
    public const int DefaultMinimumSamplesPerIntent = 3;
    public const int MaximumInputExperiences = 500;
    public const int MaximumProposals = 20;

    public static SelfEvaluationReport Evaluate(
        IEnumerable<NativeExperience> experiences,
        int minimumSamplesPerIntent = DefaultMinimumSamplesPerIntent,
        double underperformanceThreshold = 0.60)
    {
        ArgumentNullException.ThrowIfNull(experiences);
        if (minimumSamplesPerIntent is < 2 or > 50)
            throw new ArgumentOutOfRangeException(nameof(minimumSamplesPerIntent));
        if (!double.IsFinite(underperformanceThreshold) ||
            underperformanceThreshold is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(underperformanceThreshold));

        var source = experiences
            .Where(item => item is not null)
            .Take(MaximumInputExperiences)
            .ToArray();

        var groups = source
            .Select(item => new
            {
                Item = item,
                Intent = NormalizeIntent(item.Intent)
            })
            .Where(item => item.Intent.Length > 0)
            .GroupBy(item => item.Intent, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var proposals = new List<SelfEvaluationProposal>();
        if (source.Length < MinimumTotalSamples)
        {
            return new SelfEvaluationReport(
                DateTimeOffset.UtcNow,
                source.Length,
                groups.Length,
                Array.Empty<SelfEvaluationProposal>());
        }

        foreach (var group in groups)
        {
            var items = group.Select(item => item.Item).ToArray();
            if (items.Length < minimumSamplesPerIntent)
                continue;

            var verified = items.Count(item => item.Verified);
            var unverified = items.Length - verified;
            var rate = verified / (double)items.Length;
            if (rate >= underperformanceThreshold && unverified < 2)
                continue;

            var critical = rate < 0.30 || unverified >= 5;
            proposals.Add(new SelfEvaluationProposal(
                group.Key,
                items.Length,
                verified,
                unverified,
                Math.Round(rate, 3, MidpointRounding.AwayFromZero),
                critical ? "High" : "Review",
                BuildRecommendation(group.Key),
                RequiresHumanApproval: true));
        }

        var ordered = proposals
            .OrderByDescending(item => item.Priority == "High")
            .ThenBy(item => item.VerifiedSuccessRate)
            .ThenByDescending(item => item.SampleCount)
            .ThenBy(item => item.Intent, StringComparer.OrdinalIgnoreCase)
            .Take(MaximumProposals)
            .ToArray();

        return new SelfEvaluationReport(
            DateTimeOffset.UtcNow,
            source.Length,
            groups.Length,
            ordered);
    }

    private static string NormalizeIntent(string? intent)
    {
        if (string.IsNullOrWhiteSpace(intent))
            return string.Empty;

        var normalized = string.Join(
            ' ',
            intent.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 100 ? normalized : normalized[..100];
    }

    private static string BuildRecommendation(string intent) =>
        $"Review the native rule for '{intent}', add a regression test for the observed outcome, " +
        "and verify preconditions, per-action approval, cancellation, and post-action evidence. " +
        "Do not broaden tool permissions automatically.";
}
