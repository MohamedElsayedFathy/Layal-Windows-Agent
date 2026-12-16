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
        var egyptianAlias = SpokenCommandRoutingPolicy.Evaluate(
            "هاتلي الملفات",
            engine,
            parser);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, egyptian.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, egyptian.Command?.Intent);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, msa.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, msa.Command?.Intent);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, english.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, english.Command?.Intent);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, egyptianAlias.Kind);
        Assert.AreEqual(NativeIntent.ListWorkspaceFiles, egyptianAlias.Command?.Intent);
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

    [TestMethod]
    public void EgyptianMsaAndEnglishWorkspaceAndProjectCommandsRouteToNativeTasks()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var cases = new[]
        {
            (Transcript: "اقرالي ملف README.md", Intent: NativeIntent.ReadTextFile, Path: "README.md"),
            (Transcript: "اقرأ الملف README.md", Intent: NativeIntent.ReadTextFile, Path: "README.md"),
            (Transcript: "read file README.md", Intent: NativeIntent.ReadTextFile, Path: "README.md"),
            (Transcript: "اعمليلي ملف notes.txt بمحتوى مرحبا", Intent: NativeIntent.CreateTextFile, Path: "notes.txt"),
            (Transcript: "أنشئ لي ملف summary.txt بمحتوى التقرير", Intent: NativeIntent.CreateTextFile, Path: "summary.txt"),
            (Transcript: "create file todo.txt with content Review the tests", Intent: NativeIntent.CreateTextFile, Path: "todo.txt"),
            (Transcript: "ابنيلي Layal.sln", Intent: NativeIntent.BuildProject, Path: "Layal.sln"),
            (Transcript: "build Layal.sln", Intent: NativeIntent.BuildProject, Path: "Layal.sln"),
            (Transcript: "شغل الاختبارات على Layal.sln", Intent: NativeIntent.TestProject, Path: "Layal.sln"),
            (Transcript: "run tests for Layal.sln", Intent: NativeIntent.TestProject, Path: "Layal.sln")
        };

        foreach (var item in cases)
        {
            var decision = SpokenCommandRoutingPolicy.Evaluate(item.Transcript, engine, parser);
            Assert.AreEqual(
                SpokenCommandRouteKind.ExecuteNativeTask,
                decision.Kind,
                $"Transcript was not routed: {item.Transcript}");
            Assert.AreEqual(item.Intent, decision.Command?.Intent, item.Transcript);
            Assert.AreEqual(item.Path, decision.Command?.Path, item.Transcript);
        }
    }

    [TestMethod]
    public void ColloquialOpenCommandsRemainLimitedToTheBuiltInProgramAllowList()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var notepad = SpokenCommandRoutingPolicy.Evaluate("افتحلي المفكرة", engine, parser);
        var calculator = SpokenCommandRoutingPolicy.Evaluate("start calculator", engine, parser);
        var unknownProgram = SpokenCommandRoutingPolicy.Evaluate("افتحلي برنامج المحاسبة", engine, parser);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, notepad.Kind);
        Assert.AreEqual(NativeIntent.LaunchProgram, notepad.Command?.Intent);
        Assert.AreEqual("notepad", notepad.Command?.ProgramId);

        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, calculator.Kind);
        Assert.AreEqual(NativeIntent.LaunchProgram, calculator.Command?.Intent);
        Assert.AreEqual("calculator", calculator.Command?.ProgramId);

        Assert.AreNotEqual(SpokenCommandRouteKind.ExecuteNativeTask, unknownProgram.Kind);
        Assert.IsNull(unknownProgram.Command);
    }

    [TestMethod]
    public void IncompleteOrUnsupportedSpokenCommandFormsFailClosed()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var incomplete = new[]
        {
            "اقرالي",
            "اقرالي ملف",
            "اقرالي الملف",
            "اقرالي ملف.",
            "اعمليلي ملف notes.txt",
            "ابنيلي المشروع",
            "شغللي برنامج المحاسبة",
            "أنشئ لي ملف"
        };

        Assert.AreEqual(NativeIntent.Unknown, parser.Parse("read file").Intent);
        foreach (var transcript in incomplete)
        {
            var decision = SpokenCommandRoutingPolicy.Evaluate(transcript, engine, parser);
            Assert.AreEqual(
                SpokenCommandRouteKind.UnsupportedCommand,
                decision.Kind,
                $"Incomplete or unsupported command was not rejected: {transcript}");
            Assert.IsNull(decision.Command, transcript);
        }
    }

    [TestMethod]
    public void EgyptianColloquialBrowserWindowsAndIntegrationCommandsKeepExplicitTargets()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var cases = new[]
        {
            ("افتحلي في متصفح ليال https://example.com", NativeIntent.NavigateBrowser),
            ("اقرالي الصفحة الحالية في متصفح ليال", NativeIntent.ReadBrowserPage),
            ("وريني النوافذ المفتوحة", NativeIntent.ListOpenWindows),
            ("افحصلي النافذة \"Layal\"", NativeIntent.InspectWindowControls),
            ("فعّللي النافذة \"Calculator\"", NativeIntent.ActivateWindow),
            ("اضغطلي عنصر UI من نوع Button بمعرف \"save\" في نافذة \"Layal\"", NativeIntent.ClickUiControl),
            ("املالي حقل UI بمعرف \"name\" في نافذة \"Layal\" بالنص: Mohamed", NativeIntent.FillUiText),
            ("اضبطلي مربع UI بمعرف \"enabled\" في نافذة \"Layal\" إلى checked", NativeIntent.SetUiCheckbox),
            ("اضغطلي عنصر المتصفح بمحدد \"#continue\"", NativeIntent.ClickBrowser),
            ("اكتبلي في حقل المتصفح بمحدد \"#query\" بالنص: hello", NativeIntent.FillBrowser),
            ("نزلي ملف المتصفح بمحدد \"a.download\"", NativeIntent.DownloadBrowser),
            ("ارفعلي ملف مساحة العمل \"report.pdf\" من خلال محدد المتصفح \"input[type=file]\"", NativeIntent.UploadBrowser),
            ("وريني اتصالات API", NativeIntent.ListAppApiConnections),
            ("وريني أدوات MCP في \"local-tools\"", NativeIntent.ListMcpTools)
        };

        foreach (var (transcript, expectedIntent) in cases)
        {
            var decision = SpokenCommandRoutingPolicy.Evaluate(transcript, engine, parser);
            Assert.AreEqual(
                SpokenCommandRouteKind.ExecuteNativeTask,
                decision.Kind,
                $"Egyptian command did not route: {transcript}");
            Assert.AreEqual(expectedIntent, decision.Command?.Intent, transcript);
        }

        var restCall = SpokenCommandRoutingPolicy.Evaluate(
            "ابعتلي طلب API \"test-api\" GET \"/health\" query-json: {\"page\":1}",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, restCall.Kind);
        Assert.AreEqual(NativeIntent.CallAppApi, restCall.Command?.Intent);
        Assert.AreEqual("test-api", restCall.Command?.ConnectionName);
        Assert.AreEqual("GET", restCall.Command?.Method);
        Assert.AreEqual("/health", restCall.Command?.Path);
        Assert.AreEqual("{\"page\":1}", restCall.Command?.QueryJson);

        var mcpCall = SpokenCommandRoutingPolicy.Evaluate(
            "شغللي أداة MCP \"local-tools\" \"get_status\" args-json: {\"verbose\":true}",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, mcpCall.Kind);
        Assert.AreEqual(NativeIntent.CallMcpTool, mcpCall.Command?.Intent);
        Assert.AreEqual("local-tools", mcpCall.Command?.ConnectionName);
        Assert.AreEqual("get_status", mcpCall.Command?.Title);
        Assert.AreEqual("{\"verbose\":true}", mcpCall.Command?.McpArgumentsJson);

        var incomplete = SpokenCommandRoutingPolicy.Evaluate(
            "وريني أدوات MCP",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.UnsupportedCommand, incomplete.Kind);
        Assert.IsNull(incomplete.Command);
    }

    [TestMethod]
    public void EgyptianColloquialMemoryEditAndFactCheckCommandsKeepExplicitText()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var factCheck = SpokenCommandRoutingPolicy.Evaluate(
            "تحققلي من صحة الادعاء: عمر البطارية يتضاعف عند تشغيل وضع توفير الطاقة",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, factCheck.Kind);
        Assert.AreEqual(NativeIntent.FactCheckClaim, factCheck.Command?.Intent);
        Assert.AreEqual("عمر البطارية يتضاعف عند تشغيل وضع توفير الطاقة", factCheck.Command?.Query);

        var replace = SpokenCommandRoutingPolicy.Evaluate(
            "بدللي نص في الملف \"notes.txt\" من \"قديم\" إلى \"جديد\"",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, replace.Kind);
        Assert.AreEqual(NativeIntent.ReplaceTextInFile, replace.Command?.Intent);
        Assert.AreEqual("notes.txt", replace.Command?.Path);
        Assert.AreEqual("قديم", replace.Command?.OldText);
        Assert.AreEqual("جديد", replace.Command?.Content);

        var saveMemory = SpokenCommandRoutingPolicy.Evaluate(
            "احفظلي في الذاكرة تفضيل الصوت: استخدم الرد المختصر عند طلب الوقت",
            engine,
            parser);
        Assert.AreEqual(SpokenCommandRouteKind.ExecuteNativeTask, saveMemory.Kind);
        Assert.AreEqual(NativeIntent.SaveMemory, saveMemory.Command?.Intent);
        Assert.AreEqual("تفضيل الصوت", saveMemory.Command?.Title);
        Assert.AreEqual("استخدم الرد المختصر عند طلب الوقت", saveMemory.Command?.Content);
    }

    [TestMethod]
    public void EgyptianApiAndMcpCommandsRejectMalformedPayloadsAndInvalidMethodOptions()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();

        var invalidApiJson = SpokenCommandRoutingPolicy.Evaluate(
            "ابعتلي طلب API \"test-api\" POST \"/submit\" body-json: {\"value\":}",
            engine,
            parser);
        var getWithBody = SpokenCommandRoutingPolicy.Evaluate(
            "ابعتلي طلب API \"test-api\" GET \"/health\" body-json: {\"value\":1}",
            engine,
            parser);
        var invalidMcpJson = SpokenCommandRoutingPolicy.Evaluate(
            "شغللي أداة MCP \"local-tools\" \"get_status\" args-json: {not-json}",
            engine,
            parser);

        foreach (var decision in new[]
        {
            invalidApiJson,
            getWithBody,
            invalidMcpJson
        })
        {
            Assert.AreEqual(SpokenCommandRouteKind.UnsupportedCommand, decision.Kind);
            Assert.IsNull(decision.Command);
        }
    }

    [TestMethod]
    public void OverLimitSpeechTranscriptFailsClosedWithoutThrowingOrRoutingACommand()
    {
        EnsureWindowsDpapi();
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path);
        var engine = SpeechLanguageEngine.CreateDefault();
        var transcript = "هاتلي الملفات " + new string('x', SpeechLanguageEngine.MaximumTranscriptCharacters);

        var decision = SpokenCommandRoutingPolicy.Evaluate(transcript, engine, parser);

        Assert.AreEqual(SpokenCommandRouteKind.UnsupportedCommand, decision.Kind);
        Assert.IsNull(decision.Command);
    }

    private static NativeLanguageParser CreateParser(string root) =>
        new(new NativeLearningService(Path.Combine(root, "native-learning.dpapi")));

    private static void EnsureWindowsDpapi()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("NativeLearningService uses Windows DPAPI.");
    }
}
