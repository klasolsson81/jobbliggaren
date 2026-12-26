using System.Text;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2420, #2574: the shipped lexicon's v10 to v12 words that decide which side of a header is which, and the
/// loader's refusals for a word that could never match.
/// </summary>
public class CvHeaderOrderWordsTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();

    [Theory]
    [InlineData("Montör vid Exempel AB", true)]
    [InlineData("MONTÖR VID EXEMPEL AB", true)]
    [InlineData("Lärare i Exempels kommun", true)]
    [InlineData("Exempel AB", false)]
    // The first and the last word join nothing.
    [InlineData("Exempel ek. för", false)]
    [InlineData("I Exempel AB", false)]
    public void JoinsARoleToAWorkplace_ReadsAPrepositionBetweenTwoWords(string field, bool expected) =>
        Lexicon.JoinsARoleToAWorkplace(field).ShouldBe(expected);

    [Theory]
    [InlineData("Area Manager SE", true)]
    [InlineData("Exempel AB", false)]
    [InlineData("", false)]
    public void EndsInARegionCode_ReadsTheLastWord(string field, bool expected) =>
        Lexicon.EndsInARegionCode(field).ShouldBe(expected);

    [Theory]
    [InlineData("Socialförvaltningen", true)]
    [InlineData("Avdelning Nord", true)]
    [InlineData("AVDELNING NORD", true)]
    [InlineData("Barn- och utbildningsförvaltningen", true)]
    [InlineData("Tekniska förvaltningen", true)]
    [InlineData("Institutionen för datavetenskap", true)]
    [InlineData("Chef för ekonomiavdelningen", false)]
    [InlineData("Avdelningschef", false)]
    [InlineData("Enhetschef Nord", false)]
    [InlineData("Montör", false)]
    [InlineData("", false)]
    public void IsOrganisationUnit_ReadsTheFirstWord_AndTheLastWhereNoPrepositionStandsBeforeIt(string field, bool expected) =>
        Lexicon.IsOrganisationUnit(field).ShouldBe(expected);

    [Theory]
    [InlineData("Exempels universitet", true)]
    [InlineData("Exempels tekniska högskola", true)]
    [InlineData("EXEMPELS UNIVERSITET", true)]
    [InlineData("Example University", true)]
    [InlineData("Exempeluniversitetet", true)]
    [InlineData("Högskolan i Exempelstad", true)]
    [InlineData("Handelshögskolan vid Exempels universitet", true)]
    [InlineData("Lärarexamen vid Exempels universitet", false)]
    [InlineData("Kandidatexamen Exempels universitet", false)]
    [InlineData("BSc Example University", false)]
    [InlineData("Universitet", false)]
    [InlineData("Högskola", false)]
    [InlineData("Tekniskt gymnasium", false)]
    [InlineData("Exempelgymnasiet", false)]
    [InlineData("Grundskolan", false)]
    [InlineData("", false)]
    public void IsSchool_ReadsAUniversityOrHogskolaByItsName(string item, bool expected) =>
        Lexicon.IsSchool(item).ShouldBe(expected);

    [Theory]
    [InlineData("Kandidatexamen", true)]
    [InlineData("Kandidatexamen i historia", true)]
    [InlineData("Naturvetenskapligt program", true)]
    [InlineData("Ekonomi", false)]
    [InlineData("Programmering 1", false)]
    [InlineData("Kandidatexamen 180 hp", false)]
    [InlineData("Kandidatexamen juni", false)]
    [InlineData("Kandidatexamen Sommaren", false)]
    [InlineData("Utbildning på heltid", false)]
    [InlineData("Kandidatexamen (heltid)", false)]
    [InlineData("", false)]
    public void IsDegree_ReadsAWordThatNamesStudies_AndNothingBesideTheDegree(string field, bool expected) =>
        Lexicon.IsDegree(field).ShouldBe(expected);

    [Fact]
    public void ShippedSchoolForms_AreNoOrganisationForms() =>
        Lexicon.IsOrganisation("Exempels universitet").ShouldBeFalse();

    [Fact]
    public void ShippedHeaderOrderWords_LoadEveryAuthoredWord()
    {
        Lexicon.WorkplacePrepositions.Count.ShouldBe(15);
        Lexicon.RegionCodeForms.Count.ShouldBe(3);
        Lexicon.UnitEndings.Count.ShouldBe(14);
        Lexicon.SchoolSuffixes.Count.ShouldBe(5);
        Lexicon.SchoolEndings.Count.ShouldBe(2);
        Lexicon.StudyEndings.Count.ShouldBe(13);
        Lexicon.TermWords.Count.ShouldBe(34);
    }

    [Theory]
    [InlineData("""{ "workplacePrepositions": ["in på"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["Vid"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["-"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["vid", " vid "] }""", "listed twice")]
    // No listed organisation form, so no organisation ends in it.
    [InlineData("""{ "regionCodeForms": ["DK"] }""", "can never match")]
    [InlineData("""{ "unitEndings": ["a|b"] }""", "can never match")]
    public void Load_RefusesAWordThatCouldNeverMatch(string headerOrder, string reason) =>
        Should.Throw<InvalidOperationException>(() => LoadWith(headerOrder)).Message.ShouldContain(reason);

    [Fact]
    public void Load_ReadsNone_WhenTheBlockIsAbsentOrAWordIsEmpty()
    {
        LoadWith("null").WorkplacePrepositions.ShouldBeEmpty();
        LoadWith("""{ "unitEndings": ["", "enheten"] }""").UnitEndings.ShouldBe(["enheten"]);
    }

    private static CvParsingLexiconData LoadWith(string headerOrder) =>
        CvParsingLexiconLoader.LoadFrom(new MemoryStream(Encoding.UTF8.GetBytes(
            $$"""
            { "version": 10,
              "headings": { "experience": ["erfarenhet"] },
              "languageHints": { "sv": ["och"] },
              "freeSections": { "projekt": ["projekt"] },
              "organisationForms": { "suffixes": ["AB", "SE"] },
              "headerOrder": {{headerOrder}} }
            """)));
}
