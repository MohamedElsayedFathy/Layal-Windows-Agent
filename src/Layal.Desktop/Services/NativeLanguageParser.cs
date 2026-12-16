using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Layal.Services;

public enum NativeIntent
{
    Unknown, Greeting, Identity, Capabilities, CurrentTime, CurrentDate, SystemInfo,
    WorkspaceInfo, ListWorkspaceFiles, ReadTextFile, CreateTextFile, SearchWeb,
    OpenUrl, LaunchProgram, BuildProject, TestProject, SaveMemory, TeachAlias,
    NavigateBrowser, ReadBrowserPage, ListOpenWindows, InspectWindowControls, ActivateWindow,
    ClickUiControl, FillUiText, SetUiCheckbox, ClickBrowser, FillBrowser, DownloadBrowser, UploadBrowser,
    ListAppApiConnections, CallAppApi, ListMcpTools, CallMcpTool,
    ReplaceTextInFile, FactCheckClaim
}

public sealed record NativeCommand(
    NativeIntent Intent,
    string OriginalText,
    string? Path = null,
    string? Content = null,
    string? Query = null,
    string? Directory = null,
    string? Url = null,
    string? ProgramId = null,
    string? Title = null,
    bool WasLearnedAlias = false,
    string? Selector = null,
    string? WindowTitle = null,
    string? ControlType = null,
    string? AutomationId = null,
    string? Text = null,
    bool? Checked = null,
    string? ConnectionName = null,
    string? Method = null,
    string? QueryJson = null,
    string? BodyJson = null,
    string? McpArgumentsJson = null,
    string? OldText = null);

/// <summary>Bilingual deterministic intent parser. It executes no text as code and never calls a model.</summary>
public sealed class NativeLanguageParser
{
    private static readonly Regex CreateFilePattern = new(
        @"^\s*(?:[اأإآ]نشئ(?:ي)?|اعمل(?:ي)?|اكتب(?:ي)?|create|make)(?:لي|\s+لي)?\s+(?:ملف|file)\s+(?<path>[^\s]+)\s+(?:بمحتوى|محتواه|واكتب\s+فيه|with\s+content)\s+(?<content>.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ReadFilePattern = new(
        @"^\s*(?:اقرا|اقرأ|اقرئي|read)(?:لي|\s+لي)?\s+(?:(?:الملف|ملف|file)\s+)?(?<path>[^\s]+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ReplaceTextPattern = new(
        @"^\s*replace\s+text\s+in\s+file\s+""(?<path>[^""]{1,512})""\s+old-text:\s*""(?<old>[^""]{1,6000})""\s+new-text:\s*""(?<new>[^""]{0,6000})""\s*$|^\s*(?:استبدل(?:ي)?|بدللي|بدل\s+لي)\s+نص\s+في\s+الملف\s+""(?<path>[^""]{1,512})""\s+من\s+""(?<old>[^""]{1,6000})""\s+إلى\s+""(?<new>[^""]{0,6000})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FactCheckClaimPattern = new(
        @"^\s*fact[- ]check\s+claim:\s*(?<claim>.+?)\s*$|^\s*(?:تحقق(?:ي)?|تحققلي|فحصلي)\s+من\s+صحة\s+الادعاء\s*[:：]\s*(?<claim>.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SearchPattern = new(
        @"^\s*(?:ابحث|ابحثي)\s+(?:عن|على)\s+(?<query>.+?)\s*$|^\s*(?:دور|دوري|دورلي|دور\s+لي)\s+(?:عن|على)\s+(?<query>.+?)\s*$|^\s*(?:search\s+for|look\s+for|find)\s+(?<query>.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OpenUrlPattern = new(
        @"^\s*(?:افتح|افتحي|افتحلي|افتح\s+لي|open(?:\s+for\s+me)?)\s+(?<url>https?://[^\s]+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ListFilesPattern = new(
        @"^\s*(?:(?:اعرض|اعرضي)(?:\s+لي)?|اعرضلي|وريني|ورينيلي|هاتلي|قائمة|قائمه)\s+(?:الملفات|ملفات)(?:\s+(?:المتاحة|الموجودة))?(?:(?:\s+(?:في|داخل|بداخل)\s+(?<directory>[A-Za-z0-9_.\\/-]+))|\s+في\s+مساحة\s+العمل)?\s*[.!؟?،,]?\s*$|^\s*(?:show|list)\s+(?:me\s+)?(?:the\s+)?(?:available\s+)?files(?:\s+(?:under|in)\s+(?<directory>[A-Za-z0-9_.\\/-]+))?\s*[.!؟?،,]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BuildPattern = new(
        @"^\s*(?:ابني(?:لي)?|ابني\s+لي|build(?:\s+for)?)\s+(?<path>[^\s]+\.(?:sln|csproj))\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TestPattern = new(
        @"^\s*(?:اختبر(?:ي)?(?:لي)?|اختبر\s+لي|شغل(?:ي)?\s+الاختبارات(?:\s+على)?|شغل(?:ي)?\s+اختبارات(?:\s+على)?|run\s+tests(?:\s+for)?|test)\s+(?<path>[^\s]+\.(?:sln|csproj))\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SaveMemoryPattern = new(
        @"^\s*(?:احفظ(?:ي|لي)?|احفظ\s+لي|سجل(?:ي|لي)?|سجل\s+لي)\s+(?:في\s+)?(?:الذاكره|الذاكرة|memory)\s+(?<title>[^:：]{2,80})[:：]\s*(?<content>.+?)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex BrowserNavigatePattern = new(
        @"^\s*(?:(?:افتح|افتحي)\s+(?:في\s+)?|افتحلي\s+(?:في\s+)?)\s*(?:متصفح\s+ليال|متصفح\s+لايال|Edge)\s+(?<url>https?://[^\s]+)\s*$|^\s*navigate\s+(?:Layal\s+)?Edge\s+to\s+(?<url>https?://[^\s]+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BrowserReadPagePattern = new(
        @"^\s*(?:اقرأ|اقرا|اقرئي|اقرالي|اقرألي)\s+(?:الصفحة\s+(?:الحالية|المفتوحة))\s+في\s+(?:متصفح\s+ليال|متصفح\s+لايال|Edge)\s*$|^\s*read\s+(?:the\s+)?(?:current|open)\s+page\s+in\s+(?:Layal\s+)?Edge\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ListOpenWindowsPattern = new(
        @"^\s*(?:اعرض|اعرضي|قائمة)\s+(?:النوافذ\s+المفتوحة|النوافذ)\s*$|^\s*وريني\s+(?:النوافذ\s+المفتوحة|النوافذ)\s*$|^\s*(?:list|show)\s+open\s+windows\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex InspectWindowControlsPattern = new(
        @"^\s*(?:inspect\s+window|افحص(?:ي)?\s+(?:عناصر\s+)?النافذة|افحصلي\s+(?:عناصر\s+)?النافذة)\s+[""'](?<window>[^""']{1,256})[""']\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ActivateWindowPattern = new(
        @"^\s*(?:activate\s+window|فع(?:ّ)?ل(?:ي)?\s+النافذة|فعّللي\s+النافذة|فعللي\s+النافذة)\s+[""'](?<window>[^""']{1,256})[""']\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ClickUiControlPattern = new(
        @"^\s*(?:click\s+UI\s+control\s+type|اضغط(?:ي)?\s+عنصر\s+UI\s+من\s+نوع|اضغطلي\s+عنصر\s+UI\s+من\s+نوع)\s+(?<type>Button|Hyperlink|MenuItem|SplitButton)\s+(?:id|بمعرف)\s+""(?<id>[^""]{1,128})""\s+(?:in\s+window|في\s+نافذة)\s+""(?<window>[^""]{1,256})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FillUiTextPattern = new(
        @"^\s*(?:fill\s+UI\s+field|املأ(?:ي)?\s+حقل\s+UI|املالي\s+حقل\s+UI)\s+(?:id|بمعرف)\s+""(?<id>[^""]{1,128})""\s+(?:in\s+window|في\s+نافذة)\s+""(?<window>[^""]{1,256})""\s+(?:with\s+text:|بالنص:)\s*(?<text>.+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SetUiCheckboxPattern = new(
        @"^\s*(?:set\s+UI\s+checkbox|اضبط(?:ي)?\s+مربع\s+UI|اضبطلي\s+مربع\s+UI)\s+(?:id|بمعرف)\s+""(?<id>[^""]{1,128})""\s+(?:in\s+window|في\s+نافذة)\s+""(?<window>[^""]{1,256})""\s+(?:to|إلى)\s+(?<state>checked|unchecked|محدد|غير\s+محدد)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ClickBrowserPattern = new(
        @"^\s*(?:click\s+browser\s+selector|اضغط(?:ي)?\s+عنصر\s+المتصفح\s+بمحدد|اضغطلي\s+عنصر\s+المتصفح\s+بمحدد)\s+""(?<selector>[^""]{1,512})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FillBrowserPattern = new(
        @"^\s*(?:fill\s+browser\s+selector|املأ(?:ي)?\s+حقل\s+المتصفح\s+بمحدد|اكتبلي\s+في\s+حقل\s+المتصفح\s+بمحدد)\s+""(?<selector>[^""]{1,512})""\s+(?:with\s+text:|بالنص:)\s*(?<text>.+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex DownloadBrowserPattern = new(
        @"^\s*(?:download\s+browser\s+file\s+from\s+selector|نزّل(?:ي)?\s+ملف\s+المتصفح\s+بمحدد|نزلي\s+ملف\s+المتصفح\s+بمحدد)\s+""(?<selector>[^""]{1,512})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UploadBrowserPattern = new(
        @"^\s*(?:upload\s+workspace\s+file|ارفع(?:ي)?\s+ملف\s+مساحة\s+العمل|ارفعلي\s+ملف\s+مساحة\s+العمل)\s+""(?<path>[^""]{1,512})""\s+(?:through\s+browser\s+selector|من\s+خلال\s+محدد\s+المتصفح)\s+""(?<selector>[^""]{1,512})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ListAppApiConnectionsPattern = new(
        @"^\s*(?:list\s+app\s+API\s+connections|اعرض(?:ي)?\s+اتصالات\s+API|وريني\s+اتصالات\s+API)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CallAppApiPrefixPattern = new(
        @"^\s*(?:call|send)\s+API\s+""(?<connection>[^""]{1,100})""\s+(?<method>GET|POST|PUT|PATCH|DELETE)\s+""(?<path>[^""]{1,512})""(?<options>.*)$|^\s*(?:ابعتلي|نفذلي|شغللي)\s+طلب\s+API\s+""(?<connection>[^""]{1,100})""\s+(?<method>GET|POST|PUT|PATCH|DELETE)\s+""(?<path>[^""]{1,512})""(?<options>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ListMcpToolsPattern = new(
        @"^\s*(?:list\s+MCP\s+tools\s+in|اعرض(?:ي)?\s+أدوات\s+MCP\s+في|وريني\s+أدوات\s+MCP\s+في)\s+""(?<server>[^""]{2,80})""\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CallMcpToolPattern = new(
        @"^\s*(?:call|run)\s+MCP\s+tool\s+""(?<server>[^""]{2,80})""\s+""(?<tool>[^""]{1,128})""\s+args-json:\s*(?<arguments>\{.*\})\s*$|^\s*(?:نفذ(?:ي)?|شغللي)\s+أداة\s+MCP\s+""(?<server>[^""]{2,80})""\s+""(?<tool>[^""]{1,128})""\s+args-json:\s*(?<arguments>\{.*\})\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly NativeLearningService _learning;

    public NativeLanguageParser(NativeLearningService learning) =>
        _learning = learning ?? throw new ArgumentNullException(nameof(learning));

    public NativeCommand Parse(string input, bool allowLearnedAliases = true)
    {
        var original = (input ?? string.Empty).Trim();
        if (original.Length == 0)
            return new NativeCommand(NativeIntent.Unknown, original);

        if (allowLearnedAliases && _learning.TryResolveAlias(original, out var learnedCommand))
        {
            var resolved = Parse(learnedCommand, allowLearnedAliases: false);
            if (resolved.Intent != NativeIntent.Unknown && resolved.Intent != NativeIntent.TeachAlias)
                return resolved with { OriginalText = original, WasLearnedAlias = true };
        }

        var normalized = NativeTextNormalizer.Normalize(original);
        if (normalized.Length == 0)
            return new NativeCommand(NativeIntent.Unknown, original);

        // Strict, fully anchored commands run first. Loose "contains" intents (time, date, system info,
        // alias teaching...) must not hijack them, e.g. "احفظ في الذاكرة: الساعة كام" is a memory save.

        var browserNavigate = BrowserNavigatePattern.Match(original);
        if (browserNavigate.Success)
            return new NativeCommand(NativeIntent.NavigateBrowser, original,
                Url: TrimTrailingPunctuation(browserNavigate.Groups["url"].Value));

        if (BrowserReadPagePattern.IsMatch(original))
            return new NativeCommand(NativeIntent.ReadBrowserPage, original);

        if (ListOpenWindowsPattern.IsMatch(original))
            return new NativeCommand(NativeIntent.ListOpenWindows, original);

        var inspectWindow = InspectWindowControlsPattern.Match(original);
        if (inspectWindow.Success)
            return new NativeCommand(NativeIntent.InspectWindowControls, original,
                WindowTitle: inspectWindow.Groups["window"].Value.Trim());

        var activateWindow = ActivateWindowPattern.Match(original);
        if (activateWindow.Success)
            return new NativeCommand(NativeIntent.ActivateWindow, original,
                WindowTitle: activateWindow.Groups["window"].Value.Trim());

        var clickUi = ClickUiControlPattern.Match(original);
        if (clickUi.Success)
        {
            var controlType = clickUi.Groups["type"].Value.ToLowerInvariant() switch
            {
                "button" => "Button",
                "hyperlink" => "Hyperlink",
                "menuitem" => "MenuItem",
                "splitbutton" => "SplitButton",
                _ => string.Empty
            };
            if (controlType.Length == 0)
                return new NativeCommand(NativeIntent.Unknown, original);
            return new NativeCommand(NativeIntent.ClickUiControl, original,
                WindowTitle: clickUi.Groups["window"].Value.Trim(),
                ControlType: controlType,
                AutomationId: clickUi.Groups["id"].Value.Trim());
        }

        var fillUi = FillUiTextPattern.Match(original);
        if (fillUi.Success)
            return new NativeCommand(NativeIntent.FillUiText, original,
                WindowTitle: fillUi.Groups["window"].Value.Trim(),
                AutomationId: fillUi.Groups["id"].Value.Trim(),
                Text: fillUi.Groups["text"].Value);

        var setCheckbox = SetUiCheckboxPattern.Match(original);
        if (setCheckbox.Success)
        {
            var state = setCheckbox.Groups["state"].Value;
            var checkedValue = state.Equals("checked", StringComparison.OrdinalIgnoreCase) ||
                               state.Equals("محدد", StringComparison.OrdinalIgnoreCase);
            return new NativeCommand(NativeIntent.SetUiCheckbox, original,
                WindowTitle: setCheckbox.Groups["window"].Value.Trim(),
                AutomationId: setCheckbox.Groups["id"].Value.Trim(),
                Checked: checkedValue);
        }

        var clickBrowser = ClickBrowserPattern.Match(original);
        if (clickBrowser.Success)
            return new NativeCommand(NativeIntent.ClickBrowser, original,
                Selector: clickBrowser.Groups["selector"].Value.Trim());

        var fillBrowser = FillBrowserPattern.Match(original);
        if (fillBrowser.Success)
            return new NativeCommand(NativeIntent.FillBrowser, original,
                Selector: fillBrowser.Groups["selector"].Value.Trim(),
                Text: fillBrowser.Groups["text"].Value);

        var downloadBrowser = DownloadBrowserPattern.Match(original);
        if (downloadBrowser.Success)
            return new NativeCommand(NativeIntent.DownloadBrowser, original,
                Selector: downloadBrowser.Groups["selector"].Value.Trim());

        var uploadBrowser = UploadBrowserPattern.Match(original);
        if (uploadBrowser.Success)
            return new NativeCommand(NativeIntent.UploadBrowser, original,
                Path: uploadBrowser.Groups["path"].Value.Trim(),
                Selector: uploadBrowser.Groups["selector"].Value.Trim());

        if (ListAppApiConnectionsPattern.IsMatch(original))
            return new NativeCommand(NativeIntent.ListAppApiConnections, original, Query: string.Empty);

        var listMcp = ListMcpToolsPattern.Match(original);
        if (listMcp.Success)
            return new NativeCommand(NativeIntent.ListMcpTools, original,
                ConnectionName: listMcp.Groups["server"].Value.Trim());

        var mcpCall = CallMcpToolPattern.Match(original);
        if (mcpCall.Success)
        {
            var mcpArguments = mcpCall.Groups["arguments"].Value.Trim();
            if (Encoding.UTF8.GetByteCount(mcpArguments) > 64 * 1024)
                return new NativeCommand(NativeIntent.Unknown, original);
            try
            {
                using var document = JsonDocument.Parse(mcpArguments);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return new NativeCommand(NativeIntent.Unknown, original);
            }
            catch (JsonException)
            {
                return new NativeCommand(NativeIntent.Unknown, original);
            }

            return new NativeCommand(NativeIntent.CallMcpTool, original,
                ConnectionName: mcpCall.Groups["server"].Value.Trim(),
                Title: mcpCall.Groups["tool"].Value.Trim(),
                McpArgumentsJson: mcpArguments);
        }

        var apiCall = CallAppApiPrefixPattern.Match(original);
        if (apiCall.Success &&
            TryParseApiJsonOptions(
                apiCall.Groups["options"].Value,
                out var queryJson,
                out var bodyJson))
        {
            var method = apiCall.Groups["method"].Value.ToUpperInvariant();
            if (method is "GET" or "DELETE" && bodyJson.Length > 0)
                return new NativeCommand(NativeIntent.Unknown, original);

            return new NativeCommand(NativeIntent.CallAppApi, original,
                ConnectionName: apiCall.Groups["connection"].Value.Trim(),
                Method: method,
                Path: apiCall.Groups["path"].Value.Trim(),
                QueryJson: queryJson,
                BodyJson: bodyJson);
        }

        var openUrl = OpenUrlPattern.Match(original);
        if (openUrl.Success)
            return new NativeCommand(NativeIntent.OpenUrl, original, Url: TrimTrailingPunctuation(openUrl.Groups["url"].Value));

        var replaceText = ReplaceTextPattern.Match(original);
        if (replaceText.Success)
        {
            var oldText = replaceText.Groups["old"].Value;
            var newText = replaceText.Groups["new"].Value;
            if (oldText.Length == 0)
                return new NativeCommand(NativeIntent.Unknown, original);
            return new NativeCommand(
                NativeIntent.ReplaceTextInFile,
                original,
                Path: replaceText.Groups["path"].Value.Trim(),
                Content: newText,
                OldText: oldText);
        }

        var factCheck = FactCheckClaimPattern.Match(original);
        if (factCheck.Success)
        {
            var claim = factCheck.Groups["claim"].Value.Trim();
            if (claim.Length is >= 8 and <= 350)
                return new NativeCommand(NativeIntent.FactCheckClaim, original, Query: claim);
            return new NativeCommand(NativeIntent.Unknown, original);
        }

        var createFile = CreateFilePattern.Match(original);
        if (createFile.Success)
            return new NativeCommand(NativeIntent.CreateTextFile, original,
                Path: createFile.Groups["path"].Value.Trim(),
                Content: createFile.Groups["content"].Value.Trim());

        var readFile = ReadFilePattern.Match(original);
        if (readFile.Success)
        {
            var path = readFile.Groups["path"].Value.Trim();
            var targetDescriptor = TrimTrailingPunctuation(path);
            // Do not treat a generic file noun as an explicit filename (e.g. "read me a file").
            // A real target must be supplied; otherwise the spoken request is rejected.
            if (new[] { "ملف", "الملف", "ملفات", "الملفات", "file", "files" }
                .Contains(targetDescriptor, StringComparer.OrdinalIgnoreCase))
                return new NativeCommand(NativeIntent.Unknown, original);

            return new NativeCommand(NativeIntent.ReadTextFile, original, Path: path);
        }

        var search = SearchPattern.Match(original);
        if (search.Success)
            return new NativeCommand(NativeIntent.SearchWeb, original, Query: search.Groups["query"].Value.Trim());

        var build = BuildPattern.Match(original);
        if (build.Success)
            return new NativeCommand(NativeIntent.BuildProject, original, Path: build.Groups["path"].Value.Trim());

        var test = TestPattern.Match(original);
        if (test.Success)
            return new NativeCommand(NativeIntent.TestProject, original, Path: test.Groups["path"].Value.Trim());

        var saveMemory = SaveMemoryPattern.Match(original);
        if (saveMemory.Success)
            return new NativeCommand(NativeIntent.SaveMemory, original,
                Title: saveMemory.Groups["title"].Value.Trim(),
                Content: saveMemory.Groups["content"].Value.Trim());

        var listFiles = ListFilesPattern.Match(original);
        if (listFiles.Success)
        {
            var directory = listFiles.Groups["directory"].Success
                ? listFiles.Groups["directory"].Value.Trim()
                : string.Empty;
            return new NativeCommand(NativeIntent.ListWorkspaceFiles, original, Directory: directory);
        }

        if (ContainsAny(normalized, "لما اقول", "عندما اقول", "when i say"))
            return new NativeCommand(NativeIntent.TeachAlias, original);
        if (IsGreeting(normalized))
            return new NativeCommand(NativeIntent.Greeting, original);
        if (ContainsAny(normalized, "مين انتي", "من انتي", "عرفيني بنفسك", "who are you", "introduce yourself"))
            return new NativeCommand(NativeIntent.Identity, original);
        if (new[]
            {
                "تقدري تعملي ايه", "ايه قدراتك", "ما هي قدراتك", "ماذا تستطيعين",
                "help", "what can you do"
            }.Contains(normalized, StringComparer.Ordinal))
            return new NativeCommand(NativeIntent.Capabilities, original);
        if (ContainsAny(normalized, "الساعه كام", "الوقت كام", "كام الساعه", "الوقت الحالي", "current time", "what time is it", "time now"))
            return new NativeCommand(NativeIntent.CurrentTime, original);
        if (ContainsAny(normalized, "تاريخ النهارده", "تاريخ اليوم", "النهارده كام", "ما تاريخ اليوم", "today date", "what is the date", "date today"))
            return new NativeCommand(NativeIntent.CurrentDate, original);
        if (ContainsAny(normalized, "معلومات النظام", "مواصفات الجهاز", "معلومات الجهاز", "system info", "device info", "system information"))
            return new NativeCommand(NativeIntent.SystemInfo, original);
        if (ContainsAny(normalized, "مساحه العمل", "مجلد العمل", "workspace info", "workspace details"))
            return new NativeCommand(NativeIntent.WorkspaceInfo, original);

        var programId = ResolveProgram(normalized);
        if (programId is not null)
            return new NativeCommand(NativeIntent.LaunchProgram, original, ProgramId: programId);

        return new NativeCommand(NativeIntent.Unknown, original);
    }

    private static string? ResolveProgram(string normalized) =>
        normalized switch
        {
            "افتحي الحاسبه" or "افتح الحاسبه" or "افتحلي الحاسبه" or "افتح لي الحاسبه" or "افتحي الاله الحاسبه" or "افتح الاله الحاسبه" or
                "شغلي الحاسبه" or "شغل الحاسبه" or "شغللي الحاسبه" or "open calculator" or "launch calculator" or "start calculator"
                => "calculator",
            "افتحي المفكره" or "افتح المفكره" or "افتحلي المفكره" or "افتح لي المفكره" or "شغلي المفكره" or "شغل المفكره" or "شغللي المفكره" or
                "open notepad" or "launch notepad" or "start notepad"
                => "notepad",
            "افتحي الرسام" or "افتح الرسام" or "افتحلي الرسام" or "افتح لي الرسام" or "شغلي الرسام" or "شغل الرسام" or "شغللي الرسام" or
                "open paint" or "launch paint" or "start paint"
                => "paint",
            "افتحي مستكشف الملفات" or "افتح مستكشف الملفات" or "افتحلي مستكشف الملفات" or "افتح لي مستكشف الملفات" or
                "open file explorer" or "launch file explorer" or "start file explorer"
                => "file_explorer",
            "افتحي مدير المهام" or "افتح مدير المهام" or "افتحلي مدير المهام" or "افتح لي مدير المهام" or
                "open task manager" or "launch task manager" or "start task manager"
                => "task_manager",
            _ => null
        };

    private static bool IsGreeting(string normalized)
    {
        var greetings = new[]
        {
            "اهلا", "اهلين", "مرحبا", "السلام عليكم", "السلام عليكم ورحمة الله",
            "السلام عليكم ورحمة الله وبركاته", "سلام عليكم", "وعليكم السلام",
            "صباح الخير", "صباح النور", "مساء الخير", "مساء النور",
            "hello", "hi", "hey"
        };
        // Match only a complete greeting. A greeting followed by a real request must
        // continue through intent parsing instead of being swallowed as a salutation.
        return greetings.Any(greeting =>
            string.Equals(
                NativeTextNormalizer.Normalize(greeting),
                normalized,
                StringComparison.Ordinal));
    }

    private static bool ContainsAny(string source, params string[] values) =>
        values.Any(value => source.Contains(value, StringComparison.Ordinal));


    private static bool TryParseApiJsonOptions(
        string options,
        out string queryJson,
        out string bodyJson)
    {
        queryJson = string.Empty;
        bodyJson = string.Empty;
        if (options.Length > 32_768)
            return false;

        var position = 0;
        var bodySeen = false;
        while (position < options.Length)
        {
            while (position < options.Length && char.IsWhiteSpace(options[position]))
                position++;
            if (position == options.Length)
                return true;

            var isQuery = options.AsSpan(position).StartsWith("query-json:", StringComparison.OrdinalIgnoreCase);
            var isBody = options.AsSpan(position).StartsWith("body-json:", StringComparison.OrdinalIgnoreCase);
            if (!isQuery && !isBody)
                return false;
            if ((isQuery && (queryJson.Length > 0 || bodySeen)) ||
                (isBody && bodyJson.Length > 0))
                return false;

            position += isQuery ? "query-json:".Length : "body-json:".Length;
            while (position < options.Length && char.IsWhiteSpace(options[position]))
                position++;
            if (!TryReadJsonObject(options, ref position, out var json))
                return false;

            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return false;
            }
            catch (JsonException)
            {
                return false;
            }

            if (isQuery)
                queryJson = json;
            else
            {
                bodyJson = json;
                bodySeen = true;
            }
        }

        return true;
    }

    private static bool TryReadJsonObject(string source, ref int position, out string json)
    {
        json = string.Empty;
        if (position >= source.Length || source[position] != '{')
            return false;

        var start = position;
        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var index = position; index < source.Length; index++)
        {
            var character = source[index];
            if (inString)
            {
                if (escaped)
                    escaped = false;
                else if (character == '\\')
                    escaped = true;
                else if (character == '"')
                    inString = false;
                continue;
            }

            if (character == '"')
                inString = true;
            else if (character == '{')
                depth++;
            else if (character == '}')
            {
                depth--;
                if (depth < 0)
                    return false;
                if (depth == 0)
                {
                    position = index + 1;
                    json = source[start..position];
                    return true;
                }
            }
        }

        return false;
    }

    private static string TrimTrailingPunctuation(string value) =>
        value.TrimEnd('.', ',', ';', ')', ']', '}', '،', '؛');
}
