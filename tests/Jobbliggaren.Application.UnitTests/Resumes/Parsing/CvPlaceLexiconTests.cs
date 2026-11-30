using System.Text;
using Jobbliggaren.Infrastructure.CompanyRegister.Reference;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2343 (senior-cto-advisor D7): the CV import's place vocabulary, SCB's kommuner and its 2025
/// tätorter, and the one place question every contact call site asks.
/// </summary>
public class CvPlaceLexiconTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static readonly EntryVocabulary Vocabulary =
        new(CvParsingLexiconFixture.Load(), CvParsingLexiconFixture.Places());

    [Theory]
    [InlineData("Åkersberga")]
    [InlineData("Bunkeflostrand")]
    [InlineData("Hjärup")]
    [InlineData("Mölnlycke")]
    [InlineData("Öjersjö")]
    [InlineData("Göteborg")]
    [InlineData("Solna")]
    [InlineData(" Åkersberga ")]
    public void TheShippedVocabulary_HoldsKommunerAndTätorter_AsWholeFragments(string place) =>
        CvParsingLexiconFixture.Places().Contains(place, CvLineShapes.CaseOf(place)).ShouldBeTrue();

    // A substring and an unsplit SCB name are no place, and since #2347 (senior-cto-advisor 2026-11-29,
    // R2) neither is a name in lower case or cased otherwise than SCB writes it.
    [Theory]
    [InlineData("Åkersbergavägen")]
    [InlineData("Mölnlycke och Öjersjö")]
    [InlineData("")]
    [InlineData("åkersberga")]
    [InlineData("ÅkersBerga")]
    [InlineData("åKERSBERGA")]
    [InlineData("vi")]
    [InlineData("se")]
    public void Contains_ASubstringAnUnsplitSCBNameOrAnotherCasing_IsNotAPlace(string candidate) =>
        CvParsingLexiconFixture.Places().Contains(candidate, CvLineShapes.CaseOf(candidate)).ShouldBeFalse();

    // #2347 (C-3 (c)): a name in capitals is a place only on a line whose letters are all capitals.
    // Capitals inside mixed text mark an abbreviation. Accepted and known: a lone short key in
    // capitals ("SE", from SCB's "Hillsta och Se") is a place.
    [Theory]
    [InlineData("ÅKERSBERGA", "ÅKERSBERGA", true)]
    [InlineData("GÖTEBORG", "TESTA TESTSSON | 070-000 00 00 | GÖTEBORG", true)]
    [InlineData("SE", "SE", true)]
    [InlineData("GÖTEBORG", "Testa Testsson | testa@example.com | GÖTEBORG", false)]
    [InlineData("SE", "Göteborg, SE", false)]
    public void Contains_ANameInCapitals_IsAPlaceOnlyOnALineWrittenInCapitals(
        string fragment, string line, bool expected) =>
        CvParsingLexiconFixture.Places().Contains(fragment, CvLineShapes.CaseOf(line)).ShouldBe(expected);

    [Fact]
    public void TheShippedVocabulary_NamesItsTwoSources()
    {
        var places = CvParsingLexiconFixture.Places();

        places.TatortVersion.ShouldBe("2025.v1");
        places.KommunVersion.ShouldBe(CriterionReferenceLoader.LoadKommuner().Version);
    }

    [Fact]
    public void EverySCBKommun_IsAPlace()
    {
        var places = CvParsingLexiconFixture.Places();

        CriterionReferenceLoader.LoadKommuner().Kommuner
            .SelectMany(kommun => PlaceNames.Keys(kommun.Name))
            .ShouldAllBe(name => places.Contains(name, CvLineShapes.CaseOf(name))
                && places.Contains(name.ToUpperInvariant(), LetterCase.Capitals));
    }

    [Theory]
    [InlineData("  Alby ", new[] { "Alby" })]
    [InlineData("Kungsängen (preliminär beteckning)", new[] { "Kungsängen" })]
    [InlineData("Bredsand (2015, 2020: Sundsvall)", new[] { "Bredsand" })]
    [InlineData("Mölnlycke och Öjersjö", new[] { "Mölnlycke", "Öjersjö" })]
    [InlineData("Ekskogen, Älgeby och Långsjötorp", new[] { "Ekskogen", "Älgeby", "Långsjötorp" })]
    [InlineData("Ed och ed", new[] { "Ed" })]
    public void PlaceNames_NormaliseAnSCBNameIntoItsPlaces(string scbName, string[] expected) =>
        PlaceNames.Keys(scbName).ShouldBe(expected);

    [Theory]
    [InlineData("""{"tatorter":[{"code":"0114TB101","name":"A","kommunCode":"0114"}]}""", "tatortVersion")]
    [InlineData("""{"tatortVersion":"1","tatorter":[]}""", "inga tätorter")]
    [InlineData("""{"tatortVersion":"1","tatorter":[{"code":"0114XX101","name":"A","kommunCode":"0114"}]}""", "felformad")]
    [InlineData("""{"tatortVersion":"1","tatorter":[{"code":"9999TB101","name":"A","kommunCode":"9999"}]}""", "kommunkod")]
    [InlineData("""{"tatortVersion":"1","tatorter":[{"code":"0114TB101","name":"A","kommunCode":"0115"}]}""", "kommunkod")]
    [InlineData("""{"tatortVersion":"1","tatorter":[{"code":"0114TB101","name":"A","kommunCode":"0114"},{"code":"0114TB101","name":"B","kommunCode":"0114"}]}""", "två gånger")]
    [InlineData("""{"tatortVersion":"1","tatorter":[{"code":"0114TB101","name":"  ","kommunCode":"0114"}]}""", "saknar namn")]
    public void TheLoader_RefusesAMalformedAsset(string json, string expectedReason)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        Should.Throw<InvalidOperationException>(() =>
                CvPlaceLexiconLoader.LoadFrom(CriterionReferenceLoader.LoadKommuner(), stream))
            .Message.ShouldContain(expectedReason);
    }

    [Theory]
    [InlineData("Testa Testsson | testa@example.com | 070-000 00 00 | Åkersberga", "Åkersberga")]
    [InlineData("Testa Testsson | testa@example.com | LinkedIn: testa-testsson | Åkersberga", "Åkersberga")]
    [InlineData("Bunkeflostrand", "Bunkeflostrand")]
    [InlineData("• Hjärup", "Hjärup")]
    public void ATätortInTheContactBlock_IsTheLocation_AndNotLeftAsResidue(string contactLine, string expected)
    {
        var cv = string.Join('\n', "Testa Testsson", "testa@example.com", contactLine, "", "Profil", "Testare.");

        var content = _sut.Segment(cv).Content;

        content.Contact.Location.ShouldBe(expected);
        (content.Preamble ?? string.Empty).ShouldNotContain(expected);
    }

    [Fact]
    public void AnEmployersTätortInAnExperienceEntry_NeverBecomesTheLocation()
    {
        var cv = string.Join('\n',
            "Testa Testsson", "testa@example.com", "",
            "Erfarenhet", "Testare — Exempelbolaget AB, Åkersberga", "2021 – 2024", "Testade betalflöden.");

        _sut.Segment(cv).Content.Contact.Location.ShouldBeNull();
    }

    // #2347: the entry-boundary reader asks the same place question, so the case rule reaches rules B
    // and C. A word in lower case after the comma names no place ("Exempel AB, se", "Utvecklare, vi").
    [Theory]
    [InlineData("Exempel AB, Göteborg", true)]
    [InlineData("EXEMPEL AB, GÖTEBORG", true)]
    [InlineData("Exempel AB, göteborg", false)]
    [InlineData("Exempel AB, GÖTEBORG", false)]
    [InlineData("Exempel AB, se", false)]
    public void IsEmployerLine_ReadsItsPlaceByTheCaseRule(string line, bool expected) =>
        Vocabulary.IsEmployerLine(line).ShouldBe(expected);

    [Theory]
    [InlineData("Utvecklare, Göteborg", true)]
    [InlineData("UTVECKLARE, GÖTEBORG", true)]
    [InlineData("Utvecklare, göteborg", false)]
    [InlineData("Utvecklare, GÖTEBORG", false)]
    [InlineData("Utvecklare, vi", false)]
    public void IsCommaPlaceLine_ReadsItsPlaceByTheCaseRule(string line, bool expected) =>
        Vocabulary.IsCommaPlaceLine(line).ShouldBe(expected);
}
