using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Layal.Services;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SpeechLanguageEngineTests
{
    private SpeechLanguageEngine _engine = null!;

    [TestInitialize]
    public void Initialize() => _engine = SpeechLanguageEngine.CreateDefault();

    [TestMethod]
    public void DetectsEgyptianArabicFromColloquialMarkers()
    {
        var analysis = _engine.Analyze("إزيك؟ عامل إيه النهارده؟");
        Assert.AreEqual(SpeechLanguageKind.EgyptianArabic, analysis.Language.PrimaryLanguage);
        Assert.AreEqual(DialogueIntent.Greeting, analysis.Intent);
    }

    [TestMethod]
    public void DetectsStandardArabicWithoutEgyptianMarkers()
    {
        var analysis = _engine.Analyze("كيف حالك؟ أحتاج إلى معرفة التفاصيل.");
        Assert.AreEqual(SpeechLanguageKind.ArabicStandard, analysis.Language.PrimaryLanguage);
        Assert.AreEqual(DialogueIntent.Question, analysis.Intent);
    }

    [TestMethod]
    public void ArabicUnspecifiedDoesNotRenumberExistingPublicLanguageKinds()
    {
        Assert.AreEqual(0, (int)SpeechLanguageKind.Unknown);
        Assert.AreEqual(1, (int)SpeechLanguageKind.ArabicStandard);
        Assert.AreEqual(2, (int)SpeechLanguageKind.EgyptianArabic);
        Assert.AreEqual(3, (int)SpeechLanguageKind.English);
        Assert.AreEqual(4, (int)SpeechLanguageKind.Mixed);
        Assert.AreEqual(5, (int)SpeechLanguageKind.ArabicUnspecified);
    }

    [TestMethod]
    public void LeavesArabicUnspecifiedWhenDialectEvidenceIsWeakOrAbsent()
    {
        var generic = _engine.Analyze("تمام، شكرًا لك.");
        Assert.AreEqual(SpeechLanguageKind.ArabicUnspecified, generic.Language.PrimaryLanguage);
        Assert.AreEqual("العربية — اللهجة غير محددة", generic.GetLanguageLabel(arabic: true));
    }

    [TestMethod]
    public void UsesExplicitEgyptianFormsAndDistinctMarkersAsDialectEvidence()
    {
        Assert.AreEqual(
            SpeechLanguageKind.EgyptianArabic,
            _engine.Analyze("ازيك").Language.PrimaryLanguage);
        Assert.AreEqual(
            SpeechLanguageKind.EgyptianArabic,
            _engine.Analyze("عاوز أروح دلوقتي").Language.PrimaryLanguage);

        var evidence = _engine.Reference.DetectArabicDialect("عاوز أروح دلوقتي");
        Assert.AreEqual(SpeechLanguageKind.EgyptianArabic, evidence.Dialect);
        Assert.IsTrue(evidence.EgyptianWeight >= 3);
        Assert.IsTrue(evidence.EgyptianMarkers.Count >= 3);
    }

    [TestMethod]
    public void RecognizesFormalArabicLexicalAndTimeMarkers()
    {
        Assert.AreEqual(
            SpeechLanguageKind.ArabicStandard,
            _engine.Analyze("أريد هذا الآن").Language.PrimaryLanguage);
    }

    [TestMethod]
    public void MixedTextKeepsAnUndeterminedArabicSegmentSeparateFromEnglish()
    {
        var analysis = _engine.Analyze("تمام hello");
        Assert.AreEqual(SpeechLanguageKind.Mixed, analysis.Language.PrimaryLanguage);
        Assert.IsTrue(analysis.Language.Segments.Any(segment =>
            segment.Language == SpeechLanguageKind.ArabicUnspecified));
        Assert.IsTrue(analysis.Language.Segments.Any(segment =>
            segment.Language == SpeechLanguageKind.English));
    }

    [TestMethod]
    public void EveryConfiguredArabicDialectMarkerHasABoundedWeight()
    {
        var markers = _engine.Reference.Entries
            .Where(entry => entry.IsDialectMarker)
            .ToArray();

        Assert.IsTrue(markers.Length >= 100);
        Assert.IsTrue(markers.All(entry =>
            entry.DialectEvidenceWeight is >= 1 and <= 3));
        Assert.IsTrue(markers.Any(entry => entry.Dialect == "egyptian"));
        Assert.IsTrue(markers.Any(entry => entry.Dialect == "msa"));
    }

    [TestMethod]
    public void DetectsStandardArabicFromMultipleFormalMarkers()
    {
        var analysis = _engine.Analyze("كيف حالك؟ أحتاج إلى معرفة التفاصيل.");
        Assert.AreEqual(SpeechLanguageKind.ArabicStandard, analysis.Language.PrimaryLanguage);
        var evidence = _engine.Reference.DetectArabicDialect(analysis.NormalizedText);
        Assert.IsTrue(evidence.StandardArabicWeight >= 3);
        Assert.IsTrue(evidence.StandardArabicWeight - evidence.EgyptianWeight >= 2);
    }

    [TestMethod]
    public void DetectsEnglishAndMixedArabicEnglish()
    {
        Assert.AreEqual(SpeechLanguageKind.English, _engine.Analyze("Hello, how are you?").Language.PrimaryLanguage);

        var mixed = _engine.Analyze("إزيك how are you؟");
        Assert.AreEqual(SpeechLanguageKind.Mixed, mixed.Language.PrimaryLanguage);
        Assert.IsTrue(mixed.Language.Segments.Any(segment => segment.Language == SpeechLanguageKind.EgyptianArabic));
        Assert.IsTrue(mixed.Language.Segments.Any(segment => segment.Language == SpeechLanguageKind.English));
    }

    [TestMethod]
    public void TranscriptNormalizationPreservesVisibleWordsAndPunctuation()
    {
        var normalized = SpeechTextNormalizer.NormalizeTranscript("\u200F  إزيك؟   how   are you! \u2069");
        Assert.AreEqual("إزيك؟ how are you!", normalized);
        Assert.AreEqual(string.Empty, SpeechTextNormalizer.NormalizeTranscript(" \t\r\n "));
    }

    [TestMethod]
    public void LookupNormalizationDoesNotReplaceDisplayedTranscript()
    {
        const string transcript = "إِنْتَ عايز إيه؟";
        var analysis = _engine.Analyze(transcript);
        Assert.AreEqual(transcript, analysis.NormalizedText);
        Assert.IsTrue(_engine.Reference.Find("انت عايز ايه").Count > 0);
    }

    [TestMethod]
    public void ReferenceContainsThreeLanguageLexiconAndTopics()
    {
        Assert.IsTrue(_engine.Reference.Find("معلش", SpeechLanguageKind.EgyptianArabic).Any());
        Assert.IsTrue(_engine.Reference.Find("من فضلك", SpeechLanguageKind.ArabicStandard).Any());
        Assert.IsTrue(_engine.Reference.Find("thank you", SpeechLanguageKind.English).Any());
        Assert.IsTrue(_engine.Reference.Entries.Count >= 200);
        Assert.IsTrue(_engine.Reference.Topics.Count >= 20);
    }

    [TestMethod]
    public void ReferenceCoverageIncludesLexiconGrammarDialogueAndVerbs()
    {
        var coverage = _engine.Reference.GetCoverage();
        Assert.AreEqual("2.6.0", coverage.ReferenceVersion);
        Assert.IsTrue(coverage.LexicalEntries >= 450);
        Assert.IsTrue(coverage.ConversationTopics >= 52);
        Assert.IsTrue(coverage.GrammarRules >= 98);
        Assert.IsTrue(coverage.DialoguePatterns >= 150);
        Assert.IsTrue(coverage.VerbParadigms >= 63);
    }

    [TestMethod]
    public void Reference25AddsEverydayDomainsAcrossAllThreeLanguageStyles()
    {
        foreach (var id in new[] { "healthcare", "banking-payments", "public-services",
            "safety-emergency", "environment", "career-development", "housing-rentals",
            "social-media", "cooking-kitchen" })
        {
            var topic = _engine.Reference.GetTopic(id);
            Assert.IsNotNull(topic, $"Missing topic {id}");
            Assert.IsTrue(topic!.PromptsArabicFusha.Count >= 2);
            Assert.IsTrue(topic.PromptsEgyptian.Count >= 2);
            Assert.IsTrue(topic.PromptsEnglish.Count >= 2);
        }

        Assert.IsTrue(_engine.Reference.Find("عايز أحجز كشف", SpeechLanguageKind.EgyptianArabic).Any());
        Assert.IsTrue(_engine.Reference.Find("موعد طبي", SpeechLanguageKind.ArabicStandard).Any());
        Assert.IsTrue(_engine.Reference.Find("medical appointment", SpeechLanguageKind.English).Any());
        Assert.IsTrue(_engine.Reference.Find("تحويل مصرفي", SpeechLanguageKind.ArabicStandard).Any());
        Assert.IsTrue(_engine.Reference.Find("job interview", SpeechLanguageKind.English).Any());
        Assert.IsTrue(_engine.Reference.DialoguePatterns.Any(p => p.Id == "ref25-dialogue-healthcare-eg"));
        Assert.IsTrue(_engine.Reference.FindGrammar("Could you", SpeechLanguageKind.English)
            .Any(rule => rule.Id == "ref25-en-polite-modal-requests"));
        Assert.IsTrue(_engine.Reference.FindVerbParadigms("هحجز", SpeechLanguageKind.EgyptianArabic)
            .Any(verb => verb.Id == "ref25-eg-book"));
    }

    [TestMethod]
    public void Reference25HasUniqueIdsAndCompleteTopicLinks()
    {
        Assert.AreEqual(_engine.Reference.Entries.Count,
            _engine.Reference.Entries.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(_engine.Reference.Topics.Count,
            _engine.Reference.Topics.Select(topic => topic.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var entry in _engine.Reference.Entries)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.MeaningArabic), entry.Id);
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.MeaningEnglish), entry.Id);
            Assert.IsTrue(entry.Topics.Count > 0, entry.Id);
            Assert.IsTrue(entry.Topics.All(id => _engine.Reference.GetTopic(id) is not null), entry.Id);
        }
    }


    [TestMethod]
    public void Reference25TopicPromptsMatchTheirDeclaredLanguageStyles()
    {
        var topicIds = new[]
        {
            "healthcare", "banking-payments", "public-services", "safety-emergency",
            "environment", "career-development", "housing-rentals", "social-media", "cooking-kitchen"
        };

        foreach (var topicId in topicIds)
        {
            var topic = _engine.Reference.GetTopic(topicId);
            Assert.IsNotNull(topic, topicId);
            Assert.IsTrue(topic!.PromptsArabicFusha.All(prompt =>
                prompt.Any(character => character is >= '\u0600' and <= '\u06FF')),
                $"MSA prompts for {topicId} must contain Arabic text.");
            Assert.IsTrue(topic.PromptsEgyptian.All(prompt =>
                prompt.Any(character => character is >= '\u0600' and <= '\u06FF')),
                $"Egyptian prompts for {topicId} must contain Arabic text.");
            Assert.IsTrue(topic.PromptsEnglish.All(prompt =>
                prompt.Any(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z')),
                $"English prompts for {topicId} must contain English text.");
        }
    }

    [TestMethod]
    public void TopicReferenceSupportsAllThreeLanguageStyles()
    {
        var topic = _engine.Reference.GetTopic("technology");
        Assert.IsNotNull(topic);
        Assert.IsTrue(topic!.PromptsArabicFusha.Count > 0);
        Assert.IsTrue(topic.PromptsEgyptian.Count > 0);
        Assert.IsTrue(topic.PromptsEnglish.Count > 0);
    }

    [TestMethod]
    public void GrammarLookupFindsFushaEgyptianAndEnglishRules()
    {
        Assert.IsTrue(_engine.Reference.FindGrammar("الجملة الاسمية", SpeechLanguageKind.ArabicStandard)
            .Any(rule => rule.Id == "msa-nominal-sentence"));
        Assert.IsTrue(_engine.Reference.FindGrammar("النفي بما ش", SpeechLanguageKind.EgyptianArabic)
            .Any(rule => rule.Id == "eg-negation-ma-sh"));
        Assert.IsTrue(_engine.Reference.FindGrammar("subject verb object", SpeechLanguageKind.English)
            .Any(rule => rule.Id == "en-word-order"));
    }

    [TestMethod]
    public void VerbLookupSupportsLemmaAndInflectedForms()
    {
        Assert.IsTrue(_engine.Reference.FindVerbParadigms("كتب", SpeechLanguageKind.ArabicStandard)
            .Any(verb => verb.Id == "msa-write"));
        Assert.IsTrue(_engine.Reference.FindVerbParadigms("بشوف", SpeechLanguageKind.EgyptianArabic)
            .Any(verb => verb.Id == "eg-see"));
        Assert.IsTrue(_engine.Reference.FindVerbParadigms("went", SpeechLanguageKind.English)
            .Any(verb => verb.Id == "en-go"));
    }

    [TestMethod]
    public void DialoguePatternsClassifyRequestAndAgreementWithoutExecutingAnything()
    {
        var request = _engine.Analyze("لو سمحت ابعتلي الملف.");
        Assert.AreEqual(DialogueIntent.Request, request.Intent);
        Assert.IsTrue(request.MatchingDialoguePatterns.Any(pattern => pattern.Intent == "Request"));

        var agreement = _engine.Analyze("أتفق معك في هذه النقطة.");
        Assert.AreEqual(DialogueIntent.Agreement, agreement.Intent);
    }

    [TestMethod]
    public void EnglishPhrasebookClassifiesGratitude()
    {
        var analysis = _engine.Analyze("Thank you for your help.");
        Assert.AreEqual(DialogueIntent.Gratitude, analysis.Intent);
        Assert.IsTrue(analysis.MatchingDialoguePatterns.Any(pattern => pattern.Intent == "Gratitude"));
    }

    [TestMethod]
    public void AnalysisExposesRelatedGrammarAndDialogueKnowledge()
    {
        var analysis = _engine.Analyze("I prefer the first option because it is simpler.");
        Assert.IsTrue(analysis.MatchingGrammarRules.Count > 0 || analysis.MatchingDialoguePatterns.Count > 0);
    }

    [TestMethod]
    public void ReferenceResponderAnswersDefinitionTopicGrammarVerbAndPhraseRequests()
    {
        var responder = new SpeechLanguageReferenceResponder(_engine);

        Assert.IsTrue(responder.TryRespond("يعني ايه معلش", true, out var definition));
        StringAssert.Contains(definition, "معلش");

        Assert.IsTrue(responder.TryRespond("عايز موضوع نتكلم عنه", true, out var topic));
        StringAssert.Contains(topic, "موضوعات");

        Assert.IsTrue(responder.TryRespond("اشرح قاعدة الجملة الاسمية", true, out var grammar));
        StringAssert.Contains(grammar, "الجملة الاسمية");

        Assert.IsTrue(responder.TryRespond("صرف الفعل كتب", true, out var verb));
        StringAssert.Contains(verb, "كتب");

        Assert.IsTrue(responder.TryRespond("ازاي اقول شكرا", true, out var phrase));
        StringAssert.Contains(phrase, "تعبيرات مناسبة");
    }

    [TestMethod]
    public void DialogueSessionKeepsBoundedInMemoryContext()
    {
        var session = new DialogueSession(_engine);
        for (var index = 0; index < DialogueSession.MaximumTurns + 5; index++)
            session.AddUserTurn("إزيك، خلينا نتكلم عن التكنولوجيا.");

        Assert.AreEqual(DialogueSession.MaximumTurns, session.Turns.Count);
        Assert.IsNotNull(session.CurrentTopicId);
        session.Clear();
        Assert.AreEqual(0, session.Turns.Count);
        Assert.IsNull(session.CurrentTopicId);
    }

    [TestMethod]
    public void DialogueSessionKeepsBoundedInMemoryContextAndOnlyUserSelectsTopic()
    {
        var session = new DialogueSession(_engine);
        session.AddUserTurn("خلينا نتكلم عن التكنولوجيا.");
        var selectedTopic = session.CurrentTopicId;
        Assert.IsNotNull(selectedTopic);

        session.AddAssistantTurn("التكنولوجيا موضوع مهم في التكنولوجيا.");
        Assert.AreEqual(selectedTopic, session.CurrentTopicId);

        for (var index = 0; index < DialogueSession.MaximumTurns + 5; index++)
            session.AddUserTurn("إزيك، خلينا نتكلم عن التكنولوجيا.");

        Assert.AreEqual(DialogueSession.MaximumTurns, session.Turns.Count);
        session.Clear();
        Assert.AreEqual(0, session.Turns.Count);
        Assert.IsNull(session.CurrentTopicId);
    }

    [TestMethod]
    public void DialogueSessionDoesNotReplaceSelectedTopicForArabicOrEnglishFollowUps()
    {
        var session = new DialogueSession(_engine);
        session.AddUserTurn("خلينا نتكلم عن التكنولوجيا.");
        var selectedTopic = session.CurrentTopicId;
        Assert.IsNotNull(selectedTopic);

        session.AddUserTurn("احكيلي أكتر");
        Assert.AreEqual(selectedTopic, session.CurrentTopicId,
            "Arabic follow-up wording must keep the topic selected earlier.");

        session.AddUserTurn("tell me more");
        Assert.AreEqual(selectedTopic, session.CurrentTopicId,
            "English follow-up wording must keep the topic selected earlier.");

        var explicitNewTopic = _engine.Analyze("خلينا نتكلم عن السفر والرحلات.").MatchingTopics
            .FirstOrDefault()?.Id;
        Assert.IsFalse(string.IsNullOrWhiteSpace(explicitNewTopic));
        session.AddUserTurn("خلينا نتكلم عن السفر والرحلات.");
        Assert.AreEqual(explicitNewTopic, session.CurrentTopicId,
            "An explicit new topic must replace the previous topic.");
        Assert.AreNotEqual(selectedTopic, session.CurrentTopicId);
    }

    [TestMethod]
    public void ReferenceResponderUsesPreviousTopicForExplicitFollowUpOnly()
    {
        var responder = new SpeechLanguageReferenceResponder(_engine);
        var session = new DialogueSession(_engine);
        session.AddUserTurn("خلينا نتكلم عن التكنولوجيا.");

        Assert.IsTrue(responder.TryRespond("احكيلي أكتر", true, session, out var followUp));
        StringAssert.Contains(followUp, "التكنولوجيا");

        Assert.IsFalse(responder.TryRespond("تمام", true, null, out _));
    }

    [TestMethod]
    public void NativeConversationEngineScopesTopicContinuityPerConversationAndSupportsReset()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("Native conversation persistence dependencies use Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var engine = new NativeConversationEngine(
            new NativeLanguageParser(learning),
            learning,
            new MemoryService(Path.Combine(temp.Path, "memory.dpapi")));

        _ = engine.Respond(
            "خلينا نتكلم عن التكنولوجيا.",
            "ar",
            conversationId: "conversation-a");
        var sameConversation = engine.Respond(
            "احكيلي أكتر",
            "ar",
            conversationId: "conversation-a");
        var otherConversation = engine.Respond(
            "احكيلي أكتر",
            "ar",
            conversationId: "conversation-b");

        StringAssert.Contains(sameConversation, "التكنولوجيا والتطبيقات");
        Assert.AreNotEqual(sameConversation, otherConversation,
            "A follow-up in a different conversation must not inherit the previous topic.");

        engine.ResetConversationContext("conversation-a");
        var afterReset = engine.Respond(
            "احكيلي أكتر",
            "ar",
            conversationId: "conversation-a");
        Assert.AreNotEqual(sameConversation, afterReset,
            "Resetting a conversation must discard its in-memory topic context.");
    }

    [TestMethod]
    public void NativeConversationEngineDoesNotCreateTopicContextForIncognitoOrDocuments()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("Native conversation persistence dependencies use Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var engine = new NativeConversationEngine(
            new NativeLanguageParser(learning),
            learning,
            new MemoryService(Path.Combine(temp.Path, "memory.dpapi")));

        _ = engine.Respond(
            "خلينا نتكلم عن التكنولوجيا.",
            "ar",
            privateChat: true,
            conversationId: "private-conversation");
        var privateFollowUp = engine.Respond(
            "احكيلي أكتر",
            "ar",
            privateChat: true,
            conversationId: "private-conversation");

        _ = engine.Respond(
            "لخص المستند",
            "ar",
            documentText: "هذا مستند تجريبي عن التكنولوجيا.",
            documentName: "sample",
            conversationId: "document-conversation");
        var documentFollowUp = engine.Respond(
            "احكيلي أكتر",
            "ar",
            conversationId: "document-conversation");

        Assert.IsFalse(privateFollowUp.Contains("التكنولوجيا", StringComparison.Ordinal),
            "Incognito turns must not create a retained topic context.");
        Assert.IsFalse(documentFollowUp.Contains("التكنولوجيا", StringComparison.Ordinal),
            "Document turns must not create a retained topic context.");
    }

    [TestMethod]
    public async Task RuntimeUsesInjectedProvidersForRecognitionAndSynthesis()
    {
        var provider = new FakeSpeechProvider("إزيك");
        var runtime = new SpeechLanguageRuntime(_engine, provider, provider);
        var audio = CreateWaveAudio();

        var recognition = await runtime.RecognizeAsync(audio);
        Assert.AreEqual("إزيك", recognition.Text);
        Assert.AreEqual(SpeechLanguageKind.EgyptianArabic, recognition.Analysis.Language.PrimaryLanguage);

        var options = new SpeechSynthesisOptions("output-1", "gentle");
        await runtime.SpeakAsync("Hello", options);
        Assert.AreEqual("Hello", provider.LastSpokenText);
        Assert.AreEqual("output-1", provider.LastOptions!.OutputDeviceId);
        Assert.AreEqual("gentle", provider.LastOptions.DeliveryStyleId);
    }

    [TestMethod]
    public async Task RuntimeRejectsEmptyAudioBeforeCallingProvider()
    {
        var provider = new FakeSpeechProvider("hello");
        var runtime = new SpeechLanguageRuntime(_engine, provider, provider);
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => runtime.RecognizeAsync(new byte[44]));
        Assert.IsFalse(provider.RecognitionWasCalled);
    }

    [TestMethod]
    public async Task RuntimeRejectsMalformedWaveBeforeCallingProvider()
    {
        var provider = new FakeSpeechProvider("hello");
        var runtime = new SpeechLanguageRuntime(_engine, provider, provider);
        var malformed = new byte[128];
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => runtime.RecognizeAsync(malformed));
        Assert.IsFalse(provider.RecognitionWasCalled);
    }

    [TestMethod]
    public void TextAnalysisDoesNotRequireSpeechProviders()
    {
        var runtime = new SpeechLanguageRuntime(_engine);
        Assert.AreEqual(SpeechLanguageKind.English, runtime.AnalyzeText("Hello").Language.PrimaryLanguage);
        Assert.ThrowsExactly<NotSupportedException>(() => runtime.SpeakAsync("Hello"));
    }

    private static byte[] CreateWaveAudio()
    {
        var bytes = new byte[46];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        BitConverter.GetBytes((uint)(bytes.Length - 8)).CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes("WAVE").CopyTo(bytes, 8);
        Encoding.ASCII.GetBytes("fmt ").CopyTo(bytes, 12);
        BitConverter.GetBytes(16u).CopyTo(bytes, 16);
        BitConverter.GetBytes((ushort)1).CopyTo(bytes, 20);
        BitConverter.GetBytes((ushort)1).CopyTo(bytes, 22);
        BitConverter.GetBytes(16_000u).CopyTo(bytes, 24);
        BitConverter.GetBytes(32_000u).CopyTo(bytes, 28);
        BitConverter.GetBytes((ushort)2).CopyTo(bytes, 32);
        BitConverter.GetBytes((ushort)16).CopyTo(bytes, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(bytes, 36);
        BitConverter.GetBytes(2u).CopyTo(bytes, 40);
        bytes[44] = 0;
        bytes[45] = 0;
        return bytes;
    }

    private sealed class FakeSpeechProvider : ISpeechRecognitionProvider, ISpeechSynthesisProvider
    {
        private readonly string _recognizedText;

        public FakeSpeechProvider(string recognizedText) => _recognizedText = recognizedText;
        public bool RecognitionWasCalled { get; private set; }
        public string? LastSpokenText { get; private set; }
        public SpeechSynthesisOptions? LastOptions { get; private set; }

        public Task<string> RecognizeAsync(ReadOnlyMemory<byte> waveAudio, CancellationToken cancellationToken)
        {
            RecognitionWasCalled = true;
            return Task.FromResult(_recognizedText);
        }

        public Task SynthesizeAndPlayAsync(
            string text,
            SpeechSynthesisOptions options,
            CancellationToken cancellationToken)
        {
            LastSpokenText = text;
            LastOptions = options;
            return Task.CompletedTask;
        }
    }

    [TestMethod]
    public void Reference22CoversAccessibilityPrivacyAndAutomationInThreeLanguages()
    {
        Assert.IsNotNull(_engine.Reference.GetTopic("accessibility"));
        Assert.IsNotNull(_engine.Reference.GetTopic("digital-privacy"));
        Assert.IsNotNull(_engine.Reference.GetTopic("automation"));

        Assert.IsTrue(_engine.Reference.Find("وريني", SpeechLanguageKind.EgyptianArabic)
            .Any(entry => entry.Id == "eg-show-me"));
        Assert.IsTrue(_engine.Reference.Find("قارئ الشاشة", SpeechLanguageKind.ArabicStandard)
            .Any(entry => entry.Id == "msa-screen-reader"));
        Assert.IsTrue(_engine.Reference.Find("screen reader", SpeechLanguageKind.English)
            .Any(entry => entry.Id == "en-screen-reader"));
        Assert.IsTrue(_engine.Reference.Find("موافقة صريحة", SpeechLanguageKind.ArabicStandard)
            .Any(entry => entry.Id == "msa-explicit-consent"));
        Assert.IsTrue(_engine.Reference.Find("explicit consent", SpeechLanguageKind.English)
            .Any(entry => entry.Id == "en-explicit-consent"));
    }

    [TestMethod]
    public void Reference22IncludesClarificationAndPurposeBoundPermissionDialogues()
    {
        Assert.IsTrue(_engine.Reference.FindDialoguePatterns(
                "ممكن توضحلي تقصد إيه؟",
                DialogueIntent.Clarification,
                SpeechLanguageKind.EgyptianArabic)
            .Any(pattern => pattern.Id == "clarification-eg"));

        Assert.IsTrue(_engine.Reference.FindDialoguePatterns(
                "هل توافق على حفظ نسخة احتياطية؟",
                DialogueIntent.Permission,
                SpeechLanguageKind.ArabicStandard)
            .Any(pattern => pattern.Id == "permission-msa"));

        Assert.IsTrue(_engine.Reference.FindDialoguePatterns(
                "Do you approve this action?",
                DialogueIntent.Permission,
                SpeechLanguageKind.English)
            .Any(pattern => pattern.Id == "permission-en"));
    }

    [TestMethod]
    public void Reference22IncludesActionGrammarAndVerificationVerbs()
    {
        Assert.IsTrue(_engine.Reference.FindGrammar(
                "ما تبعتش الملف قبل الموافقة",
                SpeechLanguageKind.EgyptianArabic)
            .Any(rule => rule.Id == "eg-negative-command"));

        Assert.IsTrue(_engine.Reference.FindGrammar(
                "يرجى مراجعة الملف",
                SpeechLanguageKind.ArabicStandard)
            .Any(rule => rule.Id == "msa-polite-request"));

        Assert.IsTrue(_engine.Reference.FindVerbParadigms(
                "استعاد",
                SpeechLanguageKind.ArabicStandard)
            .Any(verb => verb.Id == "msa-restore"));
    }


    [TestMethod]
    public void Reference23IncludesBalancedEverydayTermsAndConversationPatterns()
    {
        Assert.IsTrue(_engine.Reference.Find("استبدال", SpeechLanguageKind.ArabicStandard)
            .Any(entry => entry.Id == "msa-exchange"));
        Assert.IsTrue(_engine.Reference.Find("قلبي ارتاح", SpeechLanguageKind.EgyptianArabic)
            .Any(entry => entry.Id == "eg-relieved"));
        Assert.IsTrue(_engine.Reference.Find("receipt", SpeechLanguageKind.English)
            .Any(entry => entry.Id == "en-receipt"));
        Assert.IsNotNull(_engine.Reference.GetTopic("customer-service"));
        Assert.IsNotNull(_engine.Reference.GetTopic("restaurants"));
        Assert.IsNotNull(_engine.Reference.GetTopic("appointments"));
        Assert.IsNotNull(_engine.Reference.GetTopic("emotions"));
        Assert.IsTrue(_engine.Reference.FindGrammar("I was waiting when the shop called", SpeechLanguageKind.English)
            .Any(rule => rule.Id == "en-past-continuous"));
        Assert.IsTrue(_engine.Reference.FindDialoguePatterns("Could I exchange this item?", DialogueIntent.Request, SpeechLanguageKind.English)
            .Any(pattern => pattern.Id == "customer-return-en"));
        Assert.IsTrue(_engine.Reference.FindVerbParadigms("يحجز", SpeechLanguageKind.EgyptianArabic)
            .Any(verb => verb.Id == "eg-book"));
    }

    [TestMethod]
    public void Reference23HasUniqueIdsAndEveryLexicalTopicIsDefined()
    {
        var reference = _engine.Reference;
        var entries = reference.Entries;
        var topicIds = reference.Topics.Select(topic => topic.Id).ToArray();
        Assert.AreEqual(entries.Count, entries.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(entries.SelectMany(entry => entry.Topics)
            .All(topicId => topicIds.Contains(topicId, StringComparer.Ordinal)));
        Assert.IsTrue(reference.Topics.All(topic =>
            topic.PromptsArabicFusha.Count > 0 &&
            topic.PromptsEgyptian.Count > 0 &&
            topic.PromptsEnglish.Count > 0));
        Assert.AreEqual(reference.GrammarRules.Count,
            reference.GrammarRules.Select(rule => rule.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(reference.DialoguePatterns.Count,
            reference.DialoguePatterns.Select(pattern => pattern.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(reference.VerbParadigms.Count,
            reference.VerbParadigms.Select(verb => verb.Id).Distinct(StringComparer.Ordinal).Count());
        var coverage = reference.GetCoverage();
        Assert.AreEqual(98, coverage.GrammarRules);
        Assert.AreEqual(150, coverage.DialoguePatterns);
        Assert.AreEqual(63, coverage.VerbParadigms);
    }


    [TestMethod]
    public void Reference26AddsVoiceRepairAndSpokenTaskControlAcrossThreeLanguageStyles()
    {
        var reference = _engine.Reference;
        foreach (var id in new[] { "voice-interaction", "spoken-task-control" })
        {
            var topic = reference.GetTopic(id);
            Assert.IsNotNull(topic, $"Missing topic {id}");
            Assert.IsTrue(topic!.PromptsArabicFusha.Count >= 2);
            Assert.IsTrue(topic.PromptsEgyptian.Count >= 2);
            Assert.IsTrue(topic.PromptsEnglish.Count >= 2);
        }

        var egyptian = _engine.Analyze("وريني الملفات الموجودة في مساحة العمل");
        Assert.AreEqual(DialogueIntent.Command, egyptian.Intent);
        Assert.IsTrue(egyptian.MatchingDialoguePatterns.Any(pattern => pattern.Id == "sp26-command-eg"));

        var msa = _engine.Analyze("اعرض لي الملفات المتاحة");
        Assert.AreEqual(DialogueIntent.Command, msa.Intent);
        Assert.IsTrue(msa.MatchingDialoguePatterns.Any(pattern => pattern.Id == "sp26-command-msa"));

        var english = _engine.Analyze("Show me the available files");
        Assert.AreEqual(DialogueIntent.Command, english.Intent);
        Assert.IsTrue(english.MatchingDialoguePatterns.Any(pattern => pattern.Id == "sp26-command-en"));

        Assert.IsTrue(reference.Find("عيد الكلام", SpeechLanguageKind.EgyptianArabic)
            .Any(entry => entry.Id == "eg-sp26-repeat"));
        Assert.IsTrue(reference.Find("stop listening", SpeechLanguageKind.English)
            .Any(entry => entry.Id == "en-sp26-stop-listening"));
        Assert.IsTrue(reference.FindGrammar("ممكن توريني الملفات", SpeechLanguageKind.EgyptianArabic)
            .Any(rule => rule.Id == "sp26-eg-polite-voice-imperative"));
        Assert.IsTrue(reference.FindVerbParadigms("افتح", SpeechLanguageKind.EgyptianArabic)
            .Any(verb => verb.Id == "sp26-eg-open"));
    }

    [TestMethod]
    public void Reference24AddsWorkTechnologySafetyAndPracticalTopicsAcrossLanguages()
    {
        var reference = _engine.Reference;
        Assert.AreEqual("2.6.0", reference.ReferenceVersion);
        Assert.AreEqual(452, reference.Entries.Count);
        Assert.AreEqual(52, reference.Topics.Count);
        Assert.AreEqual(98, reference.GrammarRules.Count);
        Assert.AreEqual(150, reference.DialoguePatterns.Count);
        Assert.AreEqual(63, reference.VerbParadigms.Count);

        Assert.IsNotNull(reference.GetTopic("office-meetings"));
        Assert.IsNotNull(reference.GetTopic("software-development"));
        Assert.IsNotNull(reference.GetTopic("cyber-safety"));
        Assert.IsNotNull(reference.GetTopic("financial-planning"));
        Assert.IsNotNull(reference.GetTopic("home-maintenance"));
        Assert.IsNotNull(reference.GetTopic("creative-work"));

        Assert.IsTrue(reference.Find("ميعاد التسليم", SpeechLanguageKind.EgyptianArabic).Any(entry => entry.Id == "eg-deadline"));
        Assert.IsTrue(reference.Find("الموعد النهائي", SpeechLanguageKind.ArabicStandard).Any(entry => entry.Id == "msa-deadline"));
        Assert.IsTrue(reference.Find("software bug", SpeechLanguageKind.English).Any(entry => entry.Id == "en-software-bug"));
        Assert.IsTrue(reference.Find("personal data", SpeechLanguageKind.English).Any(entry => entry.Id == "en-personal-data"));
    }

    [TestMethod]
    public void Reference24AddsMultilingualMeetingTroubleshootingAndConsentDialogue()
    {
        var reference = _engine.Reference;
        Assert.IsTrue(reference.FindDialoguePatterns("وصلنا لفين في الشغل", DialogueIntent.GeneralConversation, SpeechLanguageKind.EgyptianArabic).Any(pattern => pattern.Id == "meeting-update-eg"));
        Assert.IsTrue(reference.FindDialoguePatterns("توجد مشكلة تقنية", DialogueIntent.Request, SpeechLanguageKind.ArabicStandard).Any(pattern => pattern.Id == "troubleshoot-msa"));
        Assert.IsTrue(reference.FindDialoguePatterns("May I save this copy locally?", DialogueIntent.Permission, SpeechLanguageKind.English).Any(pattern => pattern.Id == "privacy-consent-en"));
        Assert.IsTrue(reference.FindGrammar("معلش أقاطعك لحظة", SpeechLanguageKind.EgyptianArabic).Any(rule => rule.Id == "eg-polite-interruption"));
        Assert.IsTrue(reference.FindGrammar("Could you tell me when the meeting starts", SpeechLanguageKind.English).Any(rule => rule.Id == "en-indirect-questions"));
        Assert.IsTrue(reference.FindVerbParadigms("تابع", SpeechLanguageKind.EgyptianArabic).Any(verb => verb.Id == "eg-follow-up-verb"));
    }

}
