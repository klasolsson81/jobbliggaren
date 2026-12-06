using System.Text;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2365 PR 2 (ADR 0195 D9, senior-cto-advisor 2026-12-06): the word a list heading may carry in a
// trailing parenthesis ("Kompetenser (urval)") is vocabulary, so it is lexicon data. The parenthesis
// leaves the parsed CV with the heading line, so a word enters the list only when it describes the
// list and never an item.
public class CvHeadingQualifierTests
{
    private static MemoryStream Json(string headingQualifiers) => new(Encoding.UTF8.GetBytes(
        $$"""
        { "version": 9,
          "headings": { "skills": ["kompetenser"] },
          "languageHints": { "sv": ["och"] },
          "freeSections": { "projekt": ["projekt"] },
          "headingQualifiers": {{headingQualifiers}} }
        """));

    // The exact membership, so a word is added here with the form that was measured for it.
    [Fact]
    public void ShippedLexicon_ListsExactlyOneQualifier() =>
        CvParsingLexiconFixture.Load().HeadingQualifiers.ShouldBe(["urval"]);

    [Theory]
    [InlineData("urval", true)]
    [InlineData("Urval", true)]
    [InlineData("URVAL", true)]
    [InlineData("engelska", false)]
    [InlineData("urvalet", false)]
    [InlineData("", false)]
    public void IsHeadingQualifier_ReadsAListedWordInAnyCasing(string word, bool expected) =>
        CvParsingLexiconFixture.Load().IsHeadingQualifier(word).ShouldBe(expected);

    [Theory]
    [InlineData("""["i urval"]""", "can never match")]
    [InlineData("""["(urval)"]""", "can never match")]
    [InlineData("""["urval)"]""", "can never match")]
    [InlineData("""["urval", " Urval "]""", "listed twice")]
    public void Load_RefusesAQualifierThatCouldNeverMatch(string headingQualifiers, string reason) =>
        Should.Throw<InvalidOperationException>(() => CvParsingLexiconLoader.LoadFrom(Json(headingQualifiers)))
            .Message.ShouldContain(reason);

    [Fact]
    public void Load_SkipsAVisiblyEmptyQualifier_AndReadsTheRest() =>
        CvParsingLexiconLoader.LoadFrom(Json("""["", "  ", "Urval"]""")).HeadingQualifiers.ShouldBe(["urval"]);

    [Fact]
    public void Load_ReadsNoQualifier_WhenTheBlockIsAbsent()
    {
        var lexicon = CvParsingLexiconLoader.LoadFrom(new MemoryStream(Encoding.UTF8.GetBytes(
            """
            { "version": 9,
              "headings": { "skills": ["kompetenser"] },
              "languageHints": { "sv": ["och"] },
              "freeSections": { "projekt": ["projekt"] } }
            """)));

        lexicon.HeadingQualifiers.ShouldBeEmpty();
        lexicon.IsHeadingQualifier("urval").ShouldBeFalse();
    }
}
