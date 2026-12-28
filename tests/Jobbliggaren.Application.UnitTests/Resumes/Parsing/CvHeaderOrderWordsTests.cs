using System.Text;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2420, #2574: the shipped lexicon's v10 to v13 words that decide which side of a header is which, and the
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

    // The town stands for the place vocabulary, which the segmenter's own tests read.
    private static bool IsPlace(string text) => text is "Göteborg" or "Upplands Väsby";

    [Theory]
    [InlineData("Kandidatexamen", true)]
    [InlineData("Filosofie kandidatexamen", true)]
    [InlineData("Naturvetenskapligt program", true)]
    [InlineData("Kandidatexamen i historia", true)]
    [InlineData("Bachelor of Science", true)]
    [InlineData("Ekonomi", false)]
    [InlineData("Programmering 1", false)]
    [InlineData("Kandidatexamen 180 hp", false)]
    [InlineData("Kandidatexamen VT", false)]
    [InlineData("Kandidatexamen juni", false)]
    [InlineData("Kandidatexamen maj/juni", false)]
    [InlineData("Kandidatexamen hösttermin", false)]
    [InlineData("Kandidatexamen klar", false)]
    [InlineData("Kandidatexamen (heltid)", false)]
    [InlineData("Kandidatexamen Upplands Väsby", false)]
    [InlineData("Kandidatexamen i juni", false)]
    [InlineData("Kandidatexamen i Göteborg", false)]
    [InlineData("Kandidatexamen i historia VT", false)]
    [InlineData("Utbildning på heltid", false)]
    [InlineData("", false)]
    public void IsDegreeName_IsTheDegreeAndNothingMore(string field, bool expected) =>
        Lexicon.IsDegreeName(field, IsPlace, besideAYear: false).ShouldBe(expected);

    [Fact]
    public void IsDegreeName_BesideAYear_TakesNoSubject()
    {
        Lexicon.IsDegreeName("Examen i höst", IsPlace, besideAYear: true).ShouldBeFalse();
        Lexicon.IsDegreeName("Kandidatexamen", IsPlace, besideAYear: true).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Exempeluniversitetet", true)]
    [InlineData("Exempels universitet", true)]
    [InlineData("Handelshögskolan vid Exempels universitet", true)]
    [InlineData("Högskolan i Göteborg", true)]
    [InlineData("Högskolan Göteborg", true)]
    [InlineData("Exempeluniversitetet juni", false)]
    [InlineData("Exempeluniversitetet 06/", false)]
    [InlineData("Exempeluniversitetet 180 hp", false)]
    [InlineData("Exempeluniversitetet VT", false)]
    [InlineData("Exempeluniversitetet (Heltid)", false)]
    [InlineData("180 hp Exempels universitet", false)]
    [InlineData("Exempelgymnasiet", false)]
    [InlineData("", false)]
    public void IsSchoolName_IsTheSchoolAndNothingMore(string field, bool expected) =>
        Lexicon.IsSchoolName(field, IsPlace).ShouldBe(expected);

    [Theory]
    [InlineData("Exempel AB", true)]
    [InlineData("Exempel AB (publ)", true)]
    [InlineData("AB Exempel", true)]
    [InlineData("Region Skåne", true)]
    [InlineData("Västra Götalandsregionen", true)]
    [InlineData("AB Exempel sommaren", false)]
    [InlineData("Region Skåne sommaren", false)]
    [InlineData("Region Skåne juni-augusti", false)]
    [InlineData("Exempel AB (Heltid)", false)]
    [InlineData("AB", false)]
    [InlineData("", false)]
    public void IsOrganisationName_IsTheNameAndNothingMore(string field, bool expected) =>
        Lexicon.IsOrganisationName(field).ShouldBe(expected);

    [Fact]
    public void ShippedSchoolForms_AreNoOrganisationForms() =>
        Lexicon.IsOrganisation("Exempels universitet").ShouldBeFalse();

    [Fact]
    public void ShippedHeaderOrderWords_LoadEveryAuthoredWord()
    {
        Lexicon.WorkplacePrepositions.Count.ShouldBe(15);
        Lexicon.RegionCodeForms.Count.ShouldBe(3);
        Lexicon.UnitEndings.Count.ShouldBe(14);
        Lexicon.EmploymentForms.Count.ShouldBe(44);
        Lexicon.SchoolSuffixes.Count.ShouldBe(5);
        Lexicon.SchoolEndings.Count.ShouldBe(2);
        Lexicon.StudyEndings.Count.ShouldBe(13);
        Lexicon.SubjectPrepositions.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("""{ "workplacePrepositions": ["in på"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["Vid"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["-"] }""", "can never match")]
    [InlineData("""{ "workplacePrepositions": ["vid", " vid "] }""", "listed twice")]
    // No listed organisation form, so no organisation ends in it.
    [InlineData("""{ "regionCodeForms": ["DK"] }""", "can never match")]
    [InlineData("""{ "unitEndings": ["a|b"] }""", "can never match")]
    [InlineData("""{ "employmentForms": ["extra jobb"] }""", "can never match")]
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
