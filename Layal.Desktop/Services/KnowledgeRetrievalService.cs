using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Layal.Models;

namespace Layal.Services;

public sealed record KnowledgeSearchResult(
    string NoteId,
    string Title,
    string Category,
    DateTimeOffset UpdatedAt,
    double Score,
    string Excerpt);

public sealed record KnowledgeRetrievalResult(
    IReadOnlyList<KnowledgeSearchResult> Results,
    string Context,
    bool WasTruncated);

/// <summary>
/// Bounded, local lexical retrieval over saved memory notes. This is not vector search,
/// embedding inference, a fact checker, or a guarantee that a note is current or correct.
/// </summary>
public static class KnowledgeRetrievalService
{
    public const int MaximumQueryCharacters = 2_000;
    public const int MaximumNotesToInspect = 100;
    public const int MaximumResults = 8;
    public const int MaximumContextCharacters = 12_000;
    private const int MaximumExcerptCharacters = 1_200;
    private const double K1 = 1.2;
    private const double B = 0.75;

    private static readonly Regex TokenPattern = new(@"[\p{L}\p{M}\p{N}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "with", "from", "that", "this", "are", "was", "were", "you",
        "your", "من", "في", "على", "الى", "عن", "مع", "ده", "دي", "هو", "هي", "كان",
        "كانت", "يكون", "اللي", "و", "او", "ثم", "ما", "لا"
    };

    public static KnowledgeRetrievalResult Retrieve(
        IReadOnlyList<MemoryNote> notes,
        string query,
        int maximumResults = 5,
        int maximumContextCharacters = 6_000)
    {
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length is < 1 or > MaximumQueryCharacters)
            throw new ArgumentOutOfRangeException(nameof(query));
        if (maximumResults is < 1 or > MaximumResults)
            throw new ArgumentOutOfRangeException(nameof(maximumResults));
        if (maximumContextCharacters is < 1 or > MaximumContextCharacters)
            throw new ArgumentOutOfRangeException(nameof(maximumContextCharacters));

        var queryTerms = Tokenize(query).Distinct(StringComparer.Ordinal).Take(64).ToArray();
        if (queryTerms.Length == 0)
            return new KnowledgeRetrievalResult(Array.Empty<KnowledgeSearchResult>(), string.Empty, false);

        var corpus = notes
            .Where(note => note is not null && !note.IsArchived)
            .Take(MaximumNotesToInspect)
            .Select(note => new IndexedNote(note, Tokenize((note.Title ?? string.Empty) + " " + (note.Content ?? string.Empty))))
            .Where(item => item.Terms.Count > 0)
            .ToArray();
        if (corpus.Length == 0)
            return new KnowledgeRetrievalResult(Array.Empty<KnowledgeSearchResult>(), string.Empty, false);

        var documentFrequency = queryTerms.ToDictionary(
            term => term,
            term => corpus.Count(item => item.Terms.ContainsKey(term)),
            StringComparer.Ordinal);
        var averageLength = Math.Max(1.0, corpus.Average(item => item.TermCount));
        var ranked = new List<KnowledgeSearchResult>();

        foreach (var item in corpus)
        {
            var score = 0.0;
            var titleTerms = Tokenize(item.Note.Title);
            foreach (var term in queryTerms)
            {
                if (!item.Terms.TryGetValue(term, out var frequency))
                    continue;

                var df = documentFrequency[term];
                if (df == 0)
                    continue;
                var idf = Math.Log(1.0 + (corpus.Length - df + 0.5) / (df + 0.5));
                var denominator = frequency + K1 * (1.0 - B + B * item.TermCount / averageLength);
                score += idf * frequency * (K1 + 1.0) / denominator;
                if (titleTerms.Contains(term, StringComparer.Ordinal))
                    score += idf * 0.75;
            }

            if (score <= 0)
                continue;

            var excerpt = (item.Note.Content ?? string.Empty).Trim();
            if (excerpt.Length > MaximumExcerptCharacters)
                excerpt = excerpt[..MaximumExcerptCharacters] + "…[excerpt truncated]";
            ranked.Add(new KnowledgeSearchResult(
                item.Note.Id,
                Truncate(item.Note.Title, 120),
                Truncate(item.Note.Category, 60),
                item.Note.UpdatedAt,
                Math.Round(score, 5, MidpointRounding.AwayFromZero),
                excerpt));
        }

        var results = ranked
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.NoteId, StringComparer.Ordinal)
            .Take(maximumResults)
            .ToArray();
        var context = BuildContext(results, maximumContextCharacters, out var truncated);
        return new KnowledgeRetrievalResult(results, context, truncated);
    }

    private static string BuildContext(
        IReadOnlyList<KnowledgeSearchResult> results,
        int maximumCharacters,
        out bool wasTruncated)
    {
        var builder = new StringBuilder();
        wasTruncated = false;
        foreach (var item in results)
        {
            var entry = $"[Saved note: {item.Title}; category: {item.Category}; updated: {item.UpdatedAt:O}]\n{item.Excerpt}\n\n";
            if (builder.Length + entry.Length <= maximumCharacters)
            {
                builder.Append(entry);
                continue;
            }

            var remaining = maximumCharacters - builder.Length;
            if (remaining > 80)
            {
                builder.Append(entry[..Math.Min(entry.Length, remaining - 1)]);
                builder.Append('…');
            }
            wasTruncated = true;
            break;
        }
        return builder.ToString().Trim();
    }

    private static List<string> Tokenize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new List<string>();
        var normalized = NormalizeArabic(value).ToLowerInvariant();
        return TokenPattern.Matches(normalized)
            .Select(match => match.Value)
            .Where(token => token.Length > 1 && !StopWords.Contains(token))
            .ToList();
    }

    private static string NormalizeArabic(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Normalize(NormalizationForm.FormKC))
        {
            builder.Append(character switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                'ة' => 'ه',
                _ => character
            });
        }
        return builder.ToString();
    }

    private static string Truncate(string? value, int maximum) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty :
        value.Length <= maximum ? value : value[..maximum] + "…";

    private sealed class IndexedNote
    {
        public MemoryNote Note { get; }
        public int TermCount { get; }
        public Dictionary<string, int> Terms { get; }

        public IndexedNote(MemoryNote note, List<string> tokens)
        {
            Note = note;
            TermCount = Math.Max(1, tokens.Count);
            Terms = tokens
                .GroupBy(term => term, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        }
    }
}
