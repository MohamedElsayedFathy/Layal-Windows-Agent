using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Layal.Services;

namespace Layal.Tests;

[TestClass]
public sealed class NativePlanProposalParserTests
{
    [TestMethod]
    public void ParsesExplicitDependencyGraphForBoundedCommandText()
    {
        const string json = "{\"commands\":[" +
            "{\"id\":\"read\",\"command\":\"read file plan.txt\",\"dependsOn\":[\"create\"]}," +
            "{\"id\":\"create\",\"command\":\"create file plan.txt with content Plan output\",\"dependsOn\":[]}" +
            "]}";

        var plan = NativePlanProposalParser.ParsePlan(json);

        Assert.AreEqual(2, plan.Commands.Count);
        Assert.AreEqual("read", plan.Commands[0].Id);
        CollectionAssert.AreEqual(new[] { "create" }, plan.Commands[0].DependsOn.ToArray());
        Assert.AreEqual("create", plan.Commands[1].Id);
        Assert.AreEqual(2, NativePlanDependencyGraph.Order(
            plan.Commands.Select(command => new NativePlanDependencyNode<NativePlanProposalCommand>(
                command.Id, command, command.DependsOn)).ToArray()).Count);
    }

    [TestMethod]
    public void RejectsMissingCyclicDuplicateAndUnsafePlanDependencies()
    {
        var invalidPlans = new[]
        {
            "{\"commands\":[{\"id\":\"a\",\"command\":\"list files\",\"dependsOn\":[\"missing\"]}]}",
            "{\"commands\":[{\"id\":\"a\",\"command\":\"list files\",\"dependsOn\":[\"b\"]},{\"id\":\"b\",\"command\":\"read file x.txt\",\"dependsOn\":[\"a\"]}]}",
            "{\"commands\":[{\"id\":\"same\",\"command\":\"list files\",\"dependsOn\":[]},{\"id\":\"same\",\"command\":\"read file x.txt\",\"dependsOn\":[]}]}",
            "{\"commands\":[{\"id\":\"bad.id\",\"command\":\"list files\",\"dependsOn\":[]}]}"
        };

        foreach (var json in invalidPlans)
            Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanProposalParser.ParsePlan(json));
    }

    [TestMethod]
    public void ParsesOneToSixCommandTextValuesFromStrictJson()
    {
        var commands = NativePlanProposalParser.ParseCommands(
            "{\"commands\":[\"list files\",\"read file notes.txt\"]}");

        Assert.AreEqual(2, commands.Count);
        Assert.AreEqual("list files", commands[0]);
        Assert.AreEqual("read file notes.txt", commands[1]);
    }

    [TestMethod]
    public void RejectsMarkdownAndTrailingExplanation()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "\x60\x60\x60json\n{\"commands\":[\"list files\"]}\n\x60\x60\x60"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"list files\"]} Here is the plan."));
    }

    [TestMethod]
    public void RejectsExtraPropertiesAndWrongRootShape()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"list files\"],\"tool\":\"delete\"}"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands("[\"list files\"]"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands("{\"commands\":\"list files\"}"));
    }

    [TestMethod]
    public void RejectsEmptyOversizedDuplicateAndControlCharacterCommands()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands("{\"commands\":[]}"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"list files\",\"list files\"]}"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"list files\\nread file notes.txt\"]}"));

        var oversizedCommand = new string('x', NativePlanProposalParser.MaximumCommandCharacters + 1);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"" + oversizedCommand + "\"]}"));
    }

    [TestMethod]
    public void RejectsMoreThanSixCommandsAndOversizedJson()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                "{\"commands\":[\"a\",\"b\",\"c\",\"d\",\"e\",\"f\",\"g\"]}"));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanProposalParser.ParseCommands(
                new string(' ', NativePlanProposalParser.MaximumResponseBytes + 1)));
    }
    [TestMethod]
    public void RejectsInvisibleFormattingControlsButPreservesArabicJoiningCharacters()
    {
        var unsafeCommands = new[]
        {
            "open file\u202Etxt",
            "open\u2066file",
            "open\u200Bfile",
            "open\uFEFFfile"
        };

        foreach (var command in unsafeCommands)
        {
            var response = System.Text.Json.JsonSerializer.Serialize(
                new { commands = new[] { command } });
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                NativePlanProposalParser.ParseCommands(response));
        }

        var arabicCommand = "اقرأ\u200Cالنص وميّز\u200Dالكلمات";
        var arabicResponse = System.Text.Json.JsonSerializer.Serialize(
            new { commands = new[] { arabicCommand } });
        var parsed = NativePlanProposalParser.ParseCommands(arabicResponse);
        Assert.AreEqual(arabicCommand, parsed[0]);
    }

}
