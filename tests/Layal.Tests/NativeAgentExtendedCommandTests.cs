using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativeAgentExtendedCommandTests
{
    private static NativeLanguageParser CreateParser(string root, out NativeLearningService learning)
    {
        learning = new NativeLearningService(Path.Combine(root, "learning.dpapi"));
        return new NativeLanguageParser(learning);
    }

    [TestMethod]
    public void ParsesExactTextReplacementInEnglishAndArabic()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("NativeLearningService uses Windows DPAPI.");
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path, out _);

        var english = parser.Parse("replace text in file \"notes.txt\" old-text: \"old phrase\" new-text: \"new phrase\"");
        Assert.AreEqual(NativeIntent.ReplaceTextInFile, english.Intent);
        Assert.AreEqual("notes.txt", english.Path);
        Assert.AreEqual("old phrase", english.OldText);
        Assert.AreEqual("new phrase", english.Content);

        var arabic = parser.Parse("استبدل نص في الملف \"notes.txt\" من \"قديم\" إلى \"جديد\"");
        Assert.AreEqual(NativeIntent.ReplaceTextInFile, arabic.Intent);
        Assert.AreEqual("قديم", arabic.OldText);
        Assert.AreEqual("جديد", arabic.Content);
    }

    [TestMethod]
    public void ParsesFactCheckAsEvidenceCollectionRatherThanOrdinarySearch()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("NativeLearningService uses Windows DPAPI.");
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path, out _);
        const string claim = "The published report was released before the event occurred.";

        var english = parser.Parse("fact-check claim: " + claim);
        Assert.AreEqual(NativeIntent.FactCheckClaim, english.Intent);
        Assert.AreEqual(claim, english.Query);

        var arabic = parser.Parse("تحقق من صحة الادعاء: حدث الأمر قبل نشر التقرير");
        Assert.AreEqual(NativeIntent.FactCheckClaim, arabic.Intent);
        Assert.AreEqual("حدث الأمر قبل نشر التقرير", arabic.Query);
    }

    [TestMethod]
    public void RejectsEmptyOrAmbiguousReplacementSyntaxWithoutGuessing()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("NativeLearningService uses Windows DPAPI.");
        using var temp = new TestTempDirectory();
        var parser = CreateParser(temp.Path, out _);

        Assert.AreEqual(NativeIntent.Unknown,
            parser.Parse("replace text in file \"notes.txt\" old-text: \"\" new-text: \"new\"").Intent);
        Assert.AreEqual(NativeIntent.Unknown,
            parser.Parse("replace text in file notes.txt old-text: old new-text: new").Intent);
        Assert.AreEqual(NativeIntent.Unknown,
            parser.Parse("fact-check claim: short").Intent);
    }

    [TestMethod]
    public async Task ReplacementCommandRequiresApprovalAndRetainsOriginalBackup()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native learning and task stores use Windows DPAPI.");
        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        const string original = "before old phrase after";
        File.WriteAllText(Path.Combine(workspace, "notes.txt"), original, new UTF8Encoding(false));

        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var memory = new MemoryService(Path.Combine(temp.Path, "memory.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, memory),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvals = new System.Collections.Generic.List<string>();

        var task = await orchestrator.RunTaskAsync(
            "replace text in file \"notes.txt\" old-text: \"old phrase\" new-text: \"new phrase\"",
            (title, details, _) =>
            {
                approvals.Add(title + Environment.NewLine + details);
                return Task.FromResult(true);
            },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Completed", task.Status, task.Result);
        Assert.AreEqual("before new phrase after", File.ReadAllText(Path.Combine(workspace, "notes.txt")));
        Assert.AreEqual(1, approvals.Count);
        StringAssert.Contains(approvals[0], "old phrase");
        StringAssert.Contains(approvals[0], "new phrase");
        CollectionAssert.Contains(task.Artifacts.ToArray(), "notes.txt");
        var backup = Directory.GetFiles(Path.Combine(workspace, ".layal-backups"), "*.bak").Single();
        Assert.AreEqual(original, File.ReadAllText(backup, Encoding.UTF8));
        Assert.IsTrue(learning.GetRecentExperiences(1).Single().Verified);
    }

    [TestMethod]
    public async Task DeclinedReplacementLeavesOriginalAndCreatesNoBackup()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Inconclusive("The native learning and task stores use Windows DPAPI.");
        using var temp = new TestTempDirectory();
        var workspace = Path.Combine(temp.Path, "workspace");
        Directory.CreateDirectory(workspace);
        const string original = "before old phrase after";
        File.WriteAllText(Path.Combine(workspace, "notes.txt"), original, new UTF8Encoding(false));

        var learning = new NativeLearningService(Path.Combine(temp.Path, "learning.dpapi"));
        var orchestrator = new NativeAgentOrchestrator(
            new NativeLanguageParser(learning),
            learning,
            new AgentToolExecutor(workspace, new MemoryService(Path.Combine(temp.Path, "memory.dpapi"))),
            new TaskHistoryService(Path.Combine(temp.Path, "tasks.dpapi")));
        var approvalCalls = 0;

        var task = await orchestrator.RunTaskAsync(
            "replace text in file \"notes.txt\" old-text: \"old phrase\" new-text: \"new phrase\"",
            (_, _, _) => { approvalCalls++; return Task.FromResult(false); },
            _ => { },
            CancellationToken.None,
            "en");

        Assert.AreEqual("Stopped", task.Status);
        Assert.AreEqual(1, approvalCalls);
        Assert.AreEqual(original, File.ReadAllText(Path.Combine(workspace, "notes.txt")));
        Assert.IsFalse(Directory.Exists(Path.Combine(workspace, ".layal-backups")));
    }
}
