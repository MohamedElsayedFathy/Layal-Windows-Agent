using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.SpeechLanguage;

/// <summary>
/// Validates the complete multilingual reference document before the loader can normalize
/// or de-duplicate its records. Invalid IDs and broken cross-references must not disappear
/// silently during materialization.
/// </summary>
public static class LinguisticReferenceIntegrityValidator
{
    public static IReadOnlyList<string> Validate(
        string? referenceVersion,
        string? coverageNote,
        IEnumerable<LinguisticEntry>? entries,
        IEnumerable<ConversationTopic>? topics,
        IEnumerable<GrammarRule>? grammarRules,
        IEnumerable<DialoguePattern>? dialoguePatterns,
        IEnumerable<VerbParadigm>? verbParadigms)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(referenceVersion))
            errors.Add("referenceVersion is required.");
        if (string.IsNullOrWhiteSpace(coverageNote))
            errors.Add("coverageNote is required.");

        var entryItems = entries?.ToArray() ?? Array.Empty<LinguisticEntry>();
        var topicItems = topics?.ToArray() ?? Array.Empty<ConversationTopic>();
        var grammarItems = grammarRules?.ToArray() ?? Array.Empty<GrammarRule>();
        var dialogueItems = dialoguePatterns?.ToArray() ?? Array.Empty<DialoguePattern>();
        var verbItems = verbParadigms?.ToArray() ?? Array.Empty<VerbParadigm>();

        CollectIds(entryItems, "entries", item => item.Id, errors);
        var topicIds = CollectIds(topicItems, "topics", item => item.Id, errors);
        CollectIds(grammarItems, "grammarRules", item => item?.Id, errors);
        CollectIds(dialogueItems, "dialoguePatterns", item => item?.Id, errors);
        CollectIds(verbItems, "verbParadigms", item => item?.Id, errors);

        foreach (var entry in entryItems)
        {
            if (entry is null) continue;
            Require(entry.Id, "entry id", errors);
            Require(entry.Term, $"entry '{entry.Id}' term", errors);
            Require(entry.MeaningArabic, $"entry '{entry.Id}' Arabic meaning", errors);
            Require(entry.MeaningEnglish, $"entry '{entry.Id}' English meaning", errors);
            ValidateLocale(entry.Language, entry.Dialect, $"entry '{entry.Id}'", errors);

            if (entry.Examples is null || entry.Examples.Count == 0 ||
                entry.Examples.Any(string.IsNullOrWhiteSpace))
                errors.Add($"entry '{entry.Id}' must contain at least one non-empty example.");

            if (entry.Topics is null || entry.Topics.Count == 0)
            {
                errors.Add($"entry '{entry.Id}' must link to at least one topic.");
                continue;
            }

            var linkedTopics = new HashSet<string>(StringComparer.Ordinal);
            foreach (var topicId in entry.Topics)
            {
                if (string.IsNullOrWhiteSpace(topicId))
                {
                    errors.Add($"entry '{entry.Id}' contains an empty topic link.");
                    continue;
                }
                if (!linkedTopics.Add(topicId))
                    errors.Add($"entry '{entry.Id}' contains duplicate topic link '{topicId}'.");
                if (!topicIds.Contains(topicId))
                    errors.Add($"entry '{entry.Id}' links to missing topic '{topicId}'.");
            }
        }

        foreach (var topic in topicItems)
        {
            if (topic is null) continue;
            Require(topic.Id, "topic id", errors);
            Require(topic.NameArabic, $"topic '{topic.Id}' Arabic name", errors);
            Require(topic.NameEnglish, $"topic '{topic.Id}' English name", errors);
            Require(topic.DescriptionArabic, $"topic '{topic.Id}' Arabic description", errors);
            Require(topic.DescriptionEnglish, $"topic '{topic.Id}' English description", errors);
            RequireValues(topic.PromptsArabicFusha, $"topic '{topic.Id}' MSA prompts", errors);
            RequireValues(topic.PromptsEgyptian, $"topic '{topic.Id}' Egyptian prompts", errors);
            RequireValues(topic.PromptsEnglish, $"topic '{topic.Id}' English prompts", errors);
        }

        foreach (var rule in grammarItems)
        {
            if (rule is null) continue;
            Require(rule.Id, "grammar rule id", errors);
            Require(rule.Category, $"grammar rule '{rule.Id}' category", errors);
            Require(rule.TitleArabic, $"grammar rule '{rule.Id}' Arabic title", errors);
            Require(rule.TitleEnglish, $"grammar rule '{rule.Id}' English title", errors);
            Require(rule.ExplanationArabic, $"grammar rule '{rule.Id}' Arabic explanation", errors);
            Require(rule.ExplanationEnglish, $"grammar rule '{rule.Id}' English explanation", errors);
            ValidateLocale(rule.Language, rule.Dialect, $"grammar rule '{rule.Id}'", errors);
            RequireValues(rule.Examples, $"grammar rule '{rule.Id}' examples", errors);
        }

        foreach (var pattern in dialogueItems)
        {
            if (pattern is null) continue;
            Require(pattern.Id, "dialogue pattern id", errors);
            Require(pattern.SituationArabic, $"dialogue pattern '{pattern.Id}' Arabic situation", errors);
            Require(pattern.SituationEnglish, $"dialogue pattern '{pattern.Id}' English situation", errors);
            ValidateLocale(pattern.Language, pattern.Dialect, $"dialogue pattern '{pattern.Id}'", errors);
            if (!Enum.TryParse<DialogueIntent>(pattern.Intent, ignoreCase: true, out var intent) ||
                !Enum.IsDefined(intent) || intent == DialogueIntent.Unknown)
                errors.Add($"dialogue pattern '{pattern.Id}' has an unsupported intent '{pattern.Intent}'.");
            RequireValues(pattern.Triggers, $"dialogue pattern '{pattern.Id}' triggers", errors);
            RequireValues(pattern.Utterances, $"dialogue pattern '{pattern.Id}' utterances", errors);
            RequireValues(pattern.Replies, $"dialogue pattern '{pattern.Id}' replies", errors);
        }

        foreach (var verb in verbItems)
        {
            if (verb is null) continue;
            Require(verb.Id, "verb paradigm id", errors);
            Require(verb.Lemma, $"verb paradigm '{verb.Id}' lemma", errors);
            Require(verb.MeaningArabic, $"verb paradigm '{verb.Id}' Arabic meaning", errors);
            Require(verb.MeaningEnglish, $"verb paradigm '{verb.Id}' English meaning", errors);
            ValidateLocale(verb.Language, verb.Dialect, $"verb paradigm '{verb.Id}'", errors);
            if (new[] { verb.Past, verb.Present, verb.Future, verb.Imperative, verb.VerbalNoun }
                .All(string.IsNullOrWhiteSpace))
                errors.Add($"verb paradigm '{verb.Id}' must contain at least one verb form.");
        }

        return errors;
    }

    private static HashSet<string> CollectIds<T>(
        IReadOnlyList<T> items,
        string collectionName,
        Func<T, string?> getId,
        ICollection<string> errors)
        where T : class
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is null)
            {
                errors.Add($"{collectionName} cannot contain null records.");
                continue;
            }

            var id = getId(item);
            if (string.IsNullOrWhiteSpace(id))
            {
                errors.Add($"{collectionName} contains a record with an empty id.");
                continue;
            }
            if (!ids.Add(id))
                errors.Add($"{collectionName} contains duplicate id '{id}'.");
        }
        return ids;
    }

    private static void ValidateLocale(
        string? language,
        string? dialect,
        string description,
        ICollection<string> errors)
    {
        var valid = (string.Equals(language, "ar", StringComparison.Ordinal) &&
                     (string.Equals(dialect, "egyptian", StringComparison.Ordinal) ||
                      string.Equals(dialect, "msa", StringComparison.Ordinal))) ||
                    (string.Equals(language, "en", StringComparison.Ordinal) &&
                     string.Equals(dialect, "general", StringComparison.Ordinal));
        if (!valid)
            errors.Add($"{description} has an unsupported language/dialect pair '{language}/{dialect}'.");
    }

    private static void Require(string? value, string description, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
            errors.Add($"{description} is required.");
    }

    private static void RequireValues(
        IReadOnlyCollection<string>? values,
        string description,
        ICollection<string> errors)
    {
        if (values is null || values.Count == 0 || values.Any(string.IsNullOrWhiteSpace))
            errors.Add($"{description} must contain non-empty values.");
    }
}
