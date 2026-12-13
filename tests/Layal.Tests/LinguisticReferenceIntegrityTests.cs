using System.Collections.Generic;
using System.Linq;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class LinguisticReferenceIntegrityTests
{
    [TestMethod]
    public void EmbeddedReferencePassesFullIntegrityValidation()
    {
        var reference = LinguisticReference.LoadDefault();

        var errors = LinguisticReferenceIntegrityValidator.Validate(
            reference.ReferenceVersion,
            reference.CoverageNote,
            reference.Entries,
            reference.Topics,
            reference.GrammarRules,
            reference.DialoguePatterns,
            reference.VerbParadigms);

        Assert.AreEqual(0, errors.Count, string.Join(System.Environment.NewLine, errors));
    }

    [TestMethod]
    public void EgyptianSpokenCommandReferenceIncludesCurrentTaskAliases()
    {
        var reference = LinguisticReference.LoadDefault();
        Assert.AreEqual("2.6.1", reference.ReferenceVersion);

        var command = reference.DialoguePatterns.Single(pattern => pattern.Id == "sp26-command-eg");
        foreach (var trigger in new[]
        {
            "هاتلي", "تحققلي", "فحصلي", "بدللي", "احفظلي", "سجللي",
            "اضغطلي", "املالي", "اضبطلي", "اكتبلي", "نزلي", "ارفعلي",
            "ابعتلي", "نفذلي"
        })
        {
            Assert.IsTrue(command.Triggers.Contains(trigger), $"Missing spoken trigger: {trigger}");
        }

        Assert.IsTrue(command.Utterances.Any(value => value.Contains("احفظلي", System.StringComparison.Ordinal)));
        Assert.IsTrue(command.Utterances.Any(value => value.Contains("بدللي", System.StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ValidatorRejectsDuplicateIdsAndBrokenTopicLinks()
    {
        var topic = CreateTopic("conversation");
        var entry = CreateEntry("hello", new[] { "missing-topic" });

        var errors = LinguisticReferenceIntegrityValidator.Validate(
            "test",
            "integrity test",
            new[] { entry, CreateEntry("hello", new[] { "conversation" }) },
            new[] { topic, CreateTopic("conversation") },
            new[] { CreateGrammarRule() },
            new[] { CreateDialoguePattern() },
            new[] { CreateVerbParadigm() });

        Assert.IsTrue(errors.Any(error => error.Contains("duplicate id 'hello'")));
        Assert.IsTrue(errors.Any(error => error.Contains("duplicate id 'conversation'")));
        Assert.IsTrue(errors.Any(error => error.Contains("missing topic 'missing-topic'")));
    }

    [TestMethod]
    public void ValidatorRejectsMissingLocaleCoverageAndIncompleteDialogueRecords()
    {
        var pattern = CreateDialoguePattern("Unknown");

        var topic = CreateTopic("conversation");
        topic.PromptsEgyptian.Clear();

        var errors = LinguisticReferenceIntegrityValidator.Validate(
            "test",
            "integrity test",
            new[] { CreateEntry("hello", new[] { "conversation" }) },
            new[] { topic },
            new[] { CreateGrammarRule() },
            new[] { pattern },
            new[] { CreateVerbParadigm() });

        Assert.IsTrue(errors.Any(error => error.Contains("Egyptian prompts")));
        Assert.IsTrue(errors.Any(error => error.Contains("unsupported intent")));
    }

    private static LinguisticEntry CreateEntry(string id, IEnumerable<string> topics) => new()
    {
        Id = id,
        Term = "hello",
        Language = "en",
        Dialect = "general",
        MeaningArabic = "تحية",
        MeaningEnglish = "A greeting",
        Examples = new List<string> { "Hello." },
        Topics = topics.ToList()
    };

    private static ConversationTopic CreateTopic(string id) => new()
    {
        Id = id,
        NameArabic = "محادثة",
        NameEnglish = "Conversation",
        DescriptionArabic = "موضوع محادثة",
        DescriptionEnglish = "A conversation topic",
        PromptsArabicFusha = new List<string> { "كيف تفضل بدء الحديث؟" },
        PromptsEgyptian = new List<string> { "تحب نبدأ الكلام إزاي؟" },
        PromptsEnglish = new List<string> { "How would you like to start?" }
    };

    private static GrammarRule CreateGrammarRule() => new()
    {
        Id = "grammar",
        Category = "syntax",
        Language = "en",
        Dialect = "general",
        TitleArabic = "قاعدة",
        TitleEnglish = "Rule",
        ExplanationArabic = "شرح عربي",
        ExplanationEnglish = "English explanation",
        Examples = new List<string> { "I am ready." }
    };

    private static DialoguePattern CreateDialoguePattern(string intent = "Greeting") => new()
    {
        Id = "dialogue",
        Intent = intent,
        Language = "en",
        Dialect = "general",
        SituationArabic = "التحية",
        SituationEnglish = "Greeting",
        Triggers = new List<string> { "hello" },
        Utterances = new List<string> { "Hello." },
        Replies = new List<string> { "Hi." }
    };

    private static VerbParadigm CreateVerbParadigm() => new()
    {
        Id = "verb",
        Lemma = "go",
        Language = "en",
        Dialect = "general",
        MeaningArabic = "يذهب",
        MeaningEnglish = "Move to a place",
        Past = "went"
    };
}
