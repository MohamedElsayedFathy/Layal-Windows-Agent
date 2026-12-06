using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Layal.Services;

namespace Layal.Tests;

[TestClass]
public sealed class NativePlanProposalParserTests
{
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
            "open file\\u202Etxt",
            "open\\u2066file",
            "open\\u200Bfile",
            "open\\uFEFFfile"
        };

        foreach (var command in unsafeCommands)
        {
            var response = "{\\\"commands\\\":[" +
                System.Text.Json.JsonSerializer.Serialize(command) + "]}";
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                NativePlanProposalParser.ParseCommands(response));
        }

        var arabicCommand = "اقرأ\\u200Cالنص وميّز\\u200Dالكلمات";
        var arabicResponse = "{\\\"commands\\\":[" +
            System.Text.Json.JsonSerializer.Serialize(arabicCommand) + "]}";
        var parsed = NativePlanProposalParser.ParseCommands(arabicResponse);
        Assert.AreEqual(arabicCommand, parsed[0]);
    }

}
