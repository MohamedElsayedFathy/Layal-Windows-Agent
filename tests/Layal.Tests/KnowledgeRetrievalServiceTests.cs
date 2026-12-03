using System;
using System.Collections.Generic;
using System.Linq;
using Layal.Models;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class KnowledgeRetrievalServiceTests
{
    [TestMethod]
    public void ExactRelevantNoteRanksAboveUnrelatedNotes()
    {
        var notes = new[]
        {
            Note("1", "Holiday ideas", "Museums, beaches and places for a summer holiday."),
            Note("2", "Layal project build", "The Layal Windows build failed because a project reference was missing."),
            Note("3", "Meal plan", "Rice, lentils and vegetables for the week.")
        };

        var result = KnowledgeRetrievalService.Retrieve(notes, "Layal Windows build project reference");

        Assert.AreEqual("2", result.Results.First().NoteId);
        StringAssert.Contains(result.Context, "Layal Windows build");
    }

    [TestMethod]
    public void ArabicNormalizationMatchesCommonAlefAndYehVariants()
    {
        var notes = new[]
        {
            Note("1", "إعداد الذكاء الاصطناعي", "آلية إعداد النموذج المحلي والذاكرة.")
        };

        var result = KnowledgeRetrievalService.Retrieve(notes, "اعداد الذاكره والنموذج المحلي");

        Assert.AreEqual("1", result.Results.Single().NoteId);
    }

    [TestMethod]
    public void ArchivedNotesAreNeverReturned()
    {
        var archived = Note("1", "Private plan", "Layal local model architecture");
        archived.IsArchived = true;
        var result = KnowledgeRetrievalService.Retrieve(new[] { archived }, "local model architecture");

        Assert.AreEqual(0, result.Results.Count);
        Assert.AreEqual(string.Empty, result.Context);
    }

    [TestMethod]
    public void ResultCountAndContextLengthAreBounded()
    {
        var notes = Enumerable.Range(0, 50)
            .Select(index => Note(index.ToString(), "Project architecture", new string('a', 300) + " Layal local model architecture"))
            .ToArray();
        var result = KnowledgeRetrievalService.Retrieve(
            notes, "Layal local model architecture",
            maximumResults: 4, maximumContextCharacters: 500);

        Assert.IsTrue(result.Results.Count <= 4);
        Assert.IsTrue(result.Context.Length <= 500);
        Assert.IsTrue(result.WasTruncated);
    }

    [TestMethod]
    public void EmptyResultsAndInvalidLimitsAreHandledExplicitly()
    {
        var result = KnowledgeRetrievalService.Retrieve(new List<MemoryNote>(), "anything");
        Assert.AreEqual(0, result.Results.Count);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            KnowledgeRetrievalService.Retrieve(Array.Empty<MemoryNote>(), "x", maximumResults: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            KnowledgeRetrievalService.Retrieve(Array.Empty<MemoryNote>(), "x", maximumContextCharacters: 20_000));
    }

    private static MemoryNote Note(string id, string title, string content) => new()
    {
        Id = id, Title = title, Content = content, Category = "General",
        UpdatedAt = DateTimeOffset.UtcNow
    };
}
