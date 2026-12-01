using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class SkillValidationStatusTextTests
{
    private const string GitHubStatus =
        "Archive paths validated; GitHub revision 1e19116c9d77e880c55085ab9a3081340fc500de pinned; package SHA-256 recorded; scripts not executed";

    [TestMethod]
    public void LocalPackageStatusIsTranslatedInArabic()
    {
        var text = SkillValidationStatusText.Describe(SkillValidationStatusText.LocalPackage, isArabic: true);
        StringAssert.Contains(text, "لم تُنفَّذ");
        StringAssert.Contains(text, "SHA-256");
        Assert.IsFalse(text.Contains("scripts not executed"), text);
    }

    [TestMethod]
    public void LocalPackageStatusStaysEnglishInEnglish()
    {
        Assert.AreEqual(SkillValidationStatusText.LocalPackage,
            SkillValidationStatusText.Describe(SkillValidationStatusText.LocalPackage, isArabic: false));
    }

    [TestMethod]
    public void GitHubStatusIsTranslatedInArabicAndKeepsTheRevision()
    {
        var text = SkillValidationStatusText.Describe(GitHubStatus, isArabic: true);
        StringAssert.Contains(text, "1e19116c9d77e880c55085ab9a3081340fc500de");
        StringAssert.Contains(text, "GitHub");
        Assert.IsFalse(text.Contains("scripts not executed"), text);
    }

    [TestMethod]
    public void GitHubStatusStaysEnglishInEnglish()
    {
        Assert.AreEqual(GitHubStatus, SkillValidationStatusText.Describe(GitHubStatus, isArabic: false));
    }

    [TestMethod]
    public void MetadataOnlyStatusIsTranslatedInArabic()
    {
        var text = SkillValidationStatusText.Describe(SkillValidationStatusText.MetadataOnly, isArabic: true);
        StringAssert.Contains(text, "البيانات الوصفية");
        Assert.IsFalse(text.Contains("scripts not executed"), text);
    }

    [TestMethod]
    public void MetadataOnlyStatusStaysEnglishInEnglish()
    {
        Assert.AreEqual(SkillValidationStatusText.MetadataOnly,
            SkillValidationStatusText.Describe(SkillValidationStatusText.MetadataOnly, isArabic: false));
    }

    [TestMethod]
    public void UnknownStatusFallsBackToTheStoredTextInBothLanguages()
    {
        const string unknown = "Some future validation result that this build does not know";
        Assert.AreEqual(unknown, SkillValidationStatusText.Describe(unknown, isArabic: true));
        Assert.AreEqual(unknown, SkillValidationStatusText.Describe(unknown, isArabic: false));
    }

    [TestMethod]
    public void OlderStatusWithDifferentPunctuationIsNotRewritten()
    {
        const string older = "Validated metadata; scripts not executed.";
        Assert.AreEqual(older, SkillValidationStatusText.Describe(older, isArabic: true));
        Assert.AreEqual(older, SkillValidationStatusText.Describe(older, isArabic: false));
    }

    [TestMethod]
    public void EmptyStatusStaysEmptyInBothLanguages()
    {
        Assert.AreEqual(string.Empty, SkillValidationStatusText.Describe(null, isArabic: true));
        Assert.AreEqual(string.Empty, SkillValidationStatusText.Describe(null, isArabic: false));
        Assert.AreEqual(string.Empty, SkillValidationStatusText.Describe(string.Empty, isArabic: true));
        Assert.AreEqual(string.Empty, SkillValidationStatusText.Describe("   ", isArabic: false));
    }
}
