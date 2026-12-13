using System.IO;
using Layal.Services;
using Layal.SpeechLanguage;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SpokenCommandRoutingTests
{
    [TestMethod]
    public void EgyptianMsaAndEnglishFileListCommandsRouteToTheNativeTaskExecutor()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var egyptian = SpokenCommandRoutingPolicy.Evaluate(
            "وريني الملفات الموجودة في مساحة العمل",
            engine,
            parser);
        var msa = SpokenCommandRoutingPolicy.Evaluate(
            "اعرض لي الملفات المتاحة",
            engine,
            parser);
        var english = SpokenCommandRoutingPolicy.Evaluate(
            "Show me the available files",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, egyptian.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, egyptian.Command?.Intent);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, msa.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, msa.Command?.Intent);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, english.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, english.Command?.Intent);
    }

    [TestMethod]
    public void EgyptianSearchAndNaturalEnglishSearchRouteOnlyAfterStrictParsing()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var egyptian = SpokenCommandRoutingPolicy.Evaluate(
            "دورلي على تقرير الميزانية",
            engine,
            parser);
        var english = SpokenCommandRoutingPolicy.Evaluate(
            "Look for the latest project report",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, egyptian.Kind);
        Assert.AreEqual(NativeIntent.SearchWeb, egyptian.Command?.Intent);
        Assert.AreEqual("تقرير الميزانية", egyptian.Command?.Query);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, english.Kind);
        Assert.AreEqual(NativeIntent.SearchWeb, english.Command?.Intent);
        Assert.AreEqual("the latest project report", english.Command?.Query);
    }

    [TestMethod]
    public void SpokenUrlOpeningRequiresAnExplicitUrl()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var explicitUrl = SpokenCommandRoutingPolicy.Evaluate(
            "افتحلي https://example.com/page",
            engine,
            parser);
        var ambiguousTarget = SpokenCommandRoutingPolicy.Evaluate(
            "افتحلي الإعدادات",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, explicitUrl.Kind);
        Assert.AreEqual(NativeIntent.OpenUrl, explicitUrl.Command?.Intent);
        Assert.AreEqual("https://example.com/page", explicitUrl.Command?.Url);
        Assert.AreEqual(SpokenCommandRouteKind.UnsupportedCommand, ambiguousTarget.Kind);
        Assert.IsNull(ambiguousTarget.Command);
    }

    [TestMethod]
    public void AmbiguousCommandIsNotRewrittenOrSentToTheLocalPlanner()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var decision = SpokenCommandRoutingPolicy.Evaluate(
            "افتحلي الإعدادات",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.UnsupportedCommand, decision.Kind);
        Assert.AreEqual(DialogueIntent.Command, decision.Analysis.Intent);
        Assert.IsNull(decision.Command);
    }

    [TestMethod]
    public void CommandPhraseInsideAnOrdinaryQuestionDoesNotInterruptConversation()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var decision = SpokenCommandRoutingPolicy.Evaluate(
            "ما معنى عبارة show me؟",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.Conversation, decision.Kind);
    }

    [TestMethod]
    public void StopListeningEndsOnlyTheVoiceSessionAndOrdinaryGreetingsRemainConversation()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var english = SpokenCommandRoutingPolicy.Evaluate("stop listening", engine, parser);
        var arabic = SpokenCommandRoutingPolicy.Evaluate("أوقف الاستماع", engine, parser);
        var greeting = SpokenCommandRoutingPolicy.Evaluate("إزيك؟ عامل إيه؟", engine, parser);

        Assert.AreEqual(SpokenCommandRouteKind.EndVoiceSession, english.Kind);
        Assert.AreEqual(SpokenCommandRouteKind.EndVoiceSession, arabic.Kind);
        Assert.AreEqual(SpokenCommandRouteKind.Conversation, greeting.Kind);
    }

    private static NativeLanguageParser CreateParser(string root) =>
        new(new NativeLearningService(Path.Combine(root, "native-learning.dpapi")));

    private static void EnsureWindowsDpapi()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("NativeLearningService uses Windows DPAPI.");
    }
}
