using System;
using System.IO;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativeCognitiveCoreTests
{
    [TestMethod]
    [DataRow("الساعة كام دلوقتي", NativeIntent.CurrentTime)]
    [DataRow("معلومات النظام", NativeIntent.SystemInfo)]
    [DataRow("اعرض الملفات", NativeIntent.ListWorkspaceFiles)]
    [DataRow("افتحي الحاسبة", NativeIntent.LaunchProgram)]
    [DataRow("ابحثي عن حالة الطقس", NativeIntent.SearchWeb)]
    [DataRow("create file notes.txt with content Hello Layal", NativeIntent.CreateTextFile)]
    [DataRow("read file notes.txt", NativeIntent.ReadTextFile)]
    [DataRow("build Layal.sln", NativeIntent.BuildProject)]
    [DataRow("test Layal.sln", NativeIntent.TestProject)]
    public void ParserMapsSupportedPhrasesToNativeIntents(string phrase, NativeIntent expected)
    {
        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi"));
        var parser = new NativeLanguageParser(learning);

        var command = parser.Parse(phrase);

        Assert.AreEqual(expected, command.Intent, command.ToString());
    }

    [TestMethod]
    [DataRow("السلام عليكم", NativeIntent.Greeting)]
    [DataRow("السلام عليكم ورحمة الله وبركاته", NativeIntent.Greeting)]
    [DataRow("وعليكم السلام", NativeIntent.Greeting)]
    [DataRow("صباح النور", NativeIntent.Greeting)]
    public void ParserRecognizesCommonArabicGreetingVariants(string phrase, NativeIntent expected)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(expected, parser.Parse(phrase).Intent, phrase);
    }

    [TestMethod]
    public void ParserDoesNotInventAnIntentForUnsupportedLanguage()
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(NativeIntent.Unknown, parser.Parse("Please autonomously refactor my entire codebase").Intent);
    }

    [TestMethod]
    [DataRow("help", NativeIntent.Capabilities)]
    [DataRow("what can you do", NativeIntent.Capabilities)]
    [DataRow("ايه قدراتك", NativeIntent.Capabilities)]
    public void ParserRecognizesExactCapabilityPrompts(string phrase, NativeIntent expected)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(expected, parser.Parse(phrase).Intent);
    }

    [TestMethod]
    [DataRow("Can you help me write a resume?")]
    [DataRow("hello can you help me write a resume?")]
    [DataRow("Hello, please explain this error")]
    [DataRow("اهلا ممكن تساعدني اكتب سيرة ذاتية")]
    public void ParserDoesNotSwallowCompoundHelpRequestsAsGreetingOrCapabilities(string phrase)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(NativeIntent.Unknown, parser.Parse(phrase).Intent, phrase);
    }

    [TestMethod]
    [DataRow("لا تفتحي المفكرة")]
    [DataRow("من فضلك لا تفتحي المفكرة")]
    [DataRow("don't open notepad")]
    [DataRow("I don't want to start paint")]
    [DataRow("The word notepad appears in this sentence")]
    [DataRow("Could you tell me how to open calculator?")]
    [DataRow("please open https://example.com")]
    [DataRow("don't open https://example.com")]
    [DataRow("don't list files")]
    [DataRow("show me how to list files")]
    public void ParserDoesNotTreatNegatedOrDescriptiveTextAsAnAction(string phrase)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(NativeIntent.Unknown, parser.Parse(phrase).Intent, phrase);
    }

    [TestMethod]
    [DataRow("open notepad", "notepad")]
    [DataRow("launch calculator", "calculator")]
    [DataRow("start paint", "paint")]
    [DataRow("open file explorer", "file_explorer")]
    [DataRow("launch task manager", "task_manager")]
    [DataRow("افتحي المفكرة", "notepad")]
    [DataRow("افتحي الحاسبة", "calculator")]
    public void ParserRecognizesOnlyExplicitAllowListedLaunchCommands(string phrase, string expectedProgram)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        var command = parser.Parse(phrase);

        Assert.AreEqual(NativeIntent.LaunchProgram, command.Intent);
        Assert.AreEqual(expectedProgram, command.ProgramId);
    }

    [TestMethod]
    public void ParserRequiresAnExplicitOpenVerbForUrls()
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(NativeIntent.OpenUrl, parser.Parse("open https://example.com").Intent);
        Assert.AreEqual(NativeIntent.Unknown, parser.Parse("Please consider https://example.com as a reference.").Intent);
        Assert.AreEqual(NativeIntent.Unknown, parser.Parse("do not open https://example.com").Intent);
    }

    [TestMethod]
    public void ConversationRespondsWithoutNeedingAProviderOrModel()
    {
        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi"));
        var parser = new NativeLanguageParser(learning);
        var memory = new MemoryService(Path.Combine(temp.Path, "memory.dpapi"));
        var engine = new NativeConversationEngine(parser, learning, memory);

        var greeting = engine.Respond("السلام عليكم", "ar");
        var capabilities = engine.Respond("ايه قدراتك؟", "ar");
        var time = engine.Respond("الساعة كام", "ar");

        StringAssert.Contains(greeting, "نواتي المحلية");
        StringAssert.Contains(capabilities, "النواة المحلية الحالية");
        Assert.IsFalse(string.IsNullOrWhiteSpace(time));
    }

    [TestMethod]
    public void DocumentSummaryIsExplicitlyExtractiveAndKeepsKeySentences()
    {
        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi"));
        var engine = new NativeConversationEngine(
            new NativeLanguageParser(learning),
            learning,
            new MemoryService(Path.Combine(temp.Path, "memory.dpapi")));
        const string document = "Layal keeps local encrypted memory for user approved notes. The memory can be searched without sending it to a provider. The application stores task outcomes locally and verifies file writes before reporting completion.";

        var response = engine.Respond("لخص المستند", "ar", document, "native.txt");

        StringAssert.Contains(response, "ملخص استخراجي محلي");
        StringAssert.Contains(response, "local encrypted memory");
        StringAssert.Contains(response, "ليس تلخيصًا توليديًا");
    }

    [TestMethod]
    public void UserTaughtAliasIsPersistedAndResolved()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native learning store is protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var path = Path.Combine(temp.Path, "native-learning.dpapi");
        var learning = new NativeLearningService(path);

        Assert.IsTrue(learning.TryTeachFromUtterance(
            "لما أقول الوقت اعملي الساعة كام",
            out var message));
        StringAssert.Contains(message, "تم حفظ الاختصار المحلي");

        var reloaded = new NativeLearningService(path);
        Assert.IsTrue(reloaded.TryResolveAlias("الوقت", out var command));
        Assert.AreEqual("الساعة كام", command);
        Assert.AreEqual(NativeIntent.CurrentTime, new NativeLanguageParser(reloaded).Parse("الوقت").Intent);
    }
    [TestMethod]
    public void EnglishConversationAcknowledgesUserTaughtAliasInEnglish()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native learning store is protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var learning = new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi"));
        var engine = new NativeConversationEngine(
            new NativeLanguageParser(learning),
            learning,
            new MemoryService(Path.Combine(temp.Path, "memory.dpapi")));

        var response = engine.Respond("When I say \"time\", do what time is it", "en");

        StringAssert.Contains(response, "Saved the local shortcut");
        Assert.IsFalse(response.Contains("تم حفظ الاختصار المحلي", StringComparison.Ordinal));
    }

    [TestMethod]
    public void PrivateChatDoesNotPersistAliasesOrReadPersonalMemory()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native stores are protected with Windows DPAPI.");

        using var temp = new TestTempDirectory();
        var learningPath = Path.Combine(temp.Path, "native-learning.dpapi");
        var learning = new NativeLearningService(learningPath);
        var memory = new MemoryService(Path.Combine(temp.Path, "memory.dpapi"));
        memory.Save("zebrafish-secret-title", "zebrafish-secret-content");
        var engine = new NativeConversationEngine(new NativeLanguageParser(learning), learning, memory);

        var taught = engine.Respond("When I say \"privateword\", do what time is it", "en", privateChat: true);
        var recalled = engine.Respond("tell me about zebrafish-secret-title", "en", privateChat: true);

        Assert.IsFalse(taught.Contains("Saved the local shortcut", StringComparison.Ordinal));
        Assert.IsFalse(new NativeLearningService(learningPath).TryResolveAlias("privateword", out _));
        Assert.IsFalse(recalled.Contains("zebrafish-secret", StringComparison.Ordinal));

        var normal = engine.Respond("tell me about zebrafish-secret-title", "en");
        StringAssert.Contains(normal, "zebrafish-secret-title");
    }


    [TestMethod]
    [DataRow("navigate Layal Edge to https://example.com", NativeIntent.NavigateBrowser)]
    [DataRow("اقرأ الصفحة الحالية في متصفح ليال", NativeIntent.ReadBrowserPage)]
    [DataRow("list open windows", NativeIntent.ListOpenWindows)]
    [DataRow(@"inspect window ""Untitled - Notepad""", NativeIntent.InspectWindowControls)]
    [DataRow(@"activate window ""Untitled - Notepad""", NativeIntent.ActivateWindow)]
    [DataRow(@"فعّل النافذة ""المفكرة""", NativeIntent.ActivateWindow)]
    [DataRow(@"click UI control type Button id ""SaveButton"" in window ""Untitled - Notepad""", NativeIntent.ClickUiControl)]
    [DataRow(@"fill UI field id ""NameInput"" in window ""Settings"" with text: Layal", NativeIntent.FillUiText)]
    [DataRow(@"set UI checkbox id ""EnableBox"" in window ""Settings"" to checked", NativeIntent.SetUiCheckbox)]
    [DataRow(@"click browser selector ""main a.download""", NativeIntent.ClickBrowser)]
    [DataRow(@"fill browser selector ""input[name=q]"" with text: Layal", NativeIntent.FillBrowser)]
    [DataRow(@"download browser file from selector ""a.export""", NativeIntent.DownloadBrowser)]
    [DataRow(@"upload workspace file ""Documents/report.pdf"" through browser selector ""input[type=file]""", NativeIntent.UploadBrowser)]
    [DataRow("list app API connections", NativeIntent.ListAppApiConnections)]
    [DataRow(@"call API ""Test connection"" GET ""/health""", NativeIntent.CallAppApi)]
    [DataRow(@"list MCP tools in ""Local Server""", NativeIntent.ListMcpTools)]
    [DataRow(@"call MCP tool ""Local Server"" ""echo"" args-json: {""message"":""hello""}", NativeIntent.CallMcpTool)]
    [DataRow(@"نفذ أداة MCP ""خادم محلي"" ""echo"" args-json: {""message"":""أهلا""}", NativeIntent.CallMcpTool)]
    public void ParserMapsExplicitBrowserWindowsAndApiCommandsToBoundedNativeIntents(string phrase, NativeIntent expected)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        var command = parser.Parse(phrase);

        Assert.AreEqual(expected, command.Intent, command.ToString());
    }

    [TestMethod]
    public void ParserPreservesExactArgumentsForApprovedExternalActions()
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        var fill = parser.Parse(@"fill UI field id ""NameInput"" in window ""Settings"" with text: exact value");
        Assert.AreEqual("NameInput", fill.AutomationId);
        Assert.AreEqual("Settings", fill.WindowTitle);
        Assert.AreEqual("exact value", fill.Text);

        var api = parser.Parse(@"call API ""Test connection"" POST ""/records"" query-json: {""page"":1} body-json: {""name"":""Layal""}");
        Assert.AreEqual("Test connection", api.ConnectionName);
        Assert.AreEqual("POST", api.Method);
        Assert.AreEqual("/records", api.Path);
        Assert.AreEqual(@"{""page"":1}", api.QueryJson);
        Assert.AreEqual(@"{""name"":""Layal""}", api.BodyJson);

        var mcpList = parser.Parse(@"list MCP tools in ""Local Server""");
        Assert.AreEqual("Local Server", mcpList.ConnectionName);

        var mcpCall = parser.Parse(@"call MCP tool ""Local Server"" ""echo"" args-json: {""message"":""hello""}");
        Assert.AreEqual("Local Server", mcpCall.ConnectionName);
        Assert.AreEqual("echo", mcpCall.Title);
        Assert.AreEqual(@"{""message"":""hello""}", mcpCall.McpArgumentsJson);

        var checkbox = parser.Parse(@"set UI checkbox id ""EnableBox"" in window ""Settings"" to unchecked");
        Assert.IsTrue(checkbox.Checked.HasValue);
        Assert.IsFalse(checkbox.Checked.GetValueOrDefault());
    }

    [TestMethod]
    [DataRow(@"click UI control type Process id ""123"" in window ""Settings""")]
    [DataRow(@"click browser selector ""button.submit""; upload file")]
    [DataRow(@"upload workspace file ""Documents/report.pdf"" through browser selector")]
    [DataRow(@"call API ""Test connection"" EXEC ""/health""")]
    [DataRow(@"call MCP tool ""Local Server"" ""echo"" args-json: [""not an object""]")]
    [DataRow(@"call MCP tool ""Local Server"" ""echo"" args-json: {""message"":""hello""} extra")]
    [DataRow("click UI control type Button in every window")]
    public void ParserRejectsMalformedOrUnsupportedExternalActionCommands(string phrase)
    {
        using var temp = new TestTempDirectory();
        var parser = new NativeLanguageParser(
            new NativeLearningService(Path.Combine(temp.Path, "native-learning.dpapi")));

        Assert.AreEqual(NativeIntent.Unknown, parser.Parse(phrase).Intent, phrase);
    }


}
