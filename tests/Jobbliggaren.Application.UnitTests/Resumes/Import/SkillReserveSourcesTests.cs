using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2365, ADR 0210: which lines of a parsed CV the skill reserve may read. An allow-list, so what this
// class pins is as much what is refused. Every value is invented.
public class SkillReserveSourcesTests
{
    private static readonly CvParsingLexiconProvider Lexicon = CvParsingLexiconFixture.Port();

    // Every key of the lexicon's freeSections block, judged. A key added there is in neither column, and
    // fails here until security-auditor's ruling on it (L3-2, L3-3) is written into this table.
    private static readonly Dictionary<string, bool> Judged = new(StringComparer.Ordinal)
    {
        ["projekt"] = true,
        ["uppdrag"] = true,
        ["kurser"] = true,
        ["certifikat"] = true,
        ["legitimation"] = true,
        ["korkort"] = true,
        ["referenser"] = false,
        ["intressen"] = false,
        ["ideellt"] = false,
        ["ovrigt"] = false,
        ["utmarkelser"] = false,
        ["publikationer"] = false,
    };

    [Fact]
    public void EveryFreeSectionOfTheLexicon_IsJudged_AndHandledAsJudged()
    {
        Lexicon.FreeSectionIds.Order(StringComparer.Ordinal).ShouldBe(Judged.Keys.Order(StringComparer.Ordinal));

        foreach (var (synonym, sectionId) in CvParsingLexiconFixture.ShippedPairs())
        {
            var content = WithSection(synonym.ToUpperInvariant(), new ParsedSectionEntry("Titelrad", ["Radtext"]));

            SkillReserveSources.Of(content, Lexicon)
                .ShouldBe(Judged[sectionId] ? ["Titelrad", "Radtext"] : [], synonym);
        }
    }

    // A typed heading heads a free section when the segmenter routes lines out of the typed one.
    [Theory]
    [InlineData("Kompetenser")]
    [InlineData("Språk")]
    [InlineData("Utbildning")]
    [InlineData("Profil")]
    [InlineData("Kontakt")]
    [InlineData("Fritid och föreningsliv")]
    [InlineData("Projekt i kyrkan")]
    [InlineData("")]
    public void ASectionWhoseHeadingHasNoKey_IsRefused(string heading) =>
        SkillReserveSources.Of(WithSection(heading, new ParsedSectionEntry(null, ["Radtext"])), Lexicon).ShouldBeEmpty();

    [Fact]
    public void OfTheTypedSections_OnlyTheTitleTheDescriptionAndTheDegreeAreRead()
    {
        var content = new ParsedResumeContent(
            new ParsedContact("Kontaktnamn", "kontakt@example.com", "070-123 45 67", "Kontaktort"),
            profile: "Profiltext",
            experience:
            [
                new ParsedExperience("Jobbtitel", "Arbetsgivare", "2020 - 2024", "Råtext jobb", "Rad ett\nRad två"),
                new ParsedExperience(null, "Arbetsgivare två", "2018 - 2020", "Råtext jobb två"),
            ],
            education: [new ParsedEducation("Lärosäte", "Examen", "2013 - 2018", "Råtext utbildning",
                Description: "Detaljrad utbildning")],
            skills: ["Deklarerad"],
            languages: ["Språkrad"],
            preamble: "Inledning");

        SkillReserveSources.Of(content, Lexicon).ShouldBe(["Jobbtitel", "Rad ett", "Rad två", "Examen"]);
    }

    // The segmenter reads a free heading only as a line of its own without a mark. These lines stay in the
    // field above them, and what follows them belongs to a refused section.
    [Theory]
    [InlineData("Intressen: schack")]
    [InlineData("• Intressen: schack")]
    [InlineData("- Förtroendeuppdrag: kassör")]
    [InlineData("● INTRESSEN")]
    [InlineData("Intressen/Hobby")]
    [InlineData("Intressen (urval)")]
    [InlineData("Intressen – schack, musik")]
    [InlineData("Referenser: lämnas på begäran")]
    public void AFieldIsReadNoFurtherThanALineThatOpensARefusedSection(string line)
    {
        var job = new ParsedResumeContent(
            ParsedContact.Empty,
            experience:
            [
                new ParsedExperience("Första", null, null, "", $"Före\n{line}\nEfter"),
                new ParsedExperience("Andra", null, null, "", "Nästa jobb"),
            ]);
        var section = WithSection(
            "Projekt", new ParsedSectionEntry(null, ["Före", line]), new ParsedSectionEntry(null, ["Efter"]));

        SkillReserveSources.Of(job, Lexicon).ShouldBe(["Första", "Före", "Andra", "Nästa jobb"]);
        SkillReserveSources.Of(section, Lexicon).ShouldBe(["Före"]);
    }

    [Theory]
    [InlineData("Projekt: ny lagerlösning")]
    [InlineData("Ansvar för intressen och referenser")]
    [InlineData("Projekt/uppdrag")]
    [InlineData("Intressentdialog (kommun)")]
    [InlineData("Kompetenser: Java")]
    [InlineData("2021")]
    [InlineData("")]
    public void AnyOtherLine_IsReadAndSoIsTheNext(string line) =>
        SkillReserveSources.Of(WithSection("Projekt", new ParsedSectionEntry(null, [line, "Efter"])), Lexicon)
            .ShouldBe([line, "Efter"]);

    private static ParsedResumeContent WithSection(string heading, params ParsedSectionEntry[] entries) =>
        new(ParsedContact.Empty, sections: [new ParsedSection(heading, entries)]);
}
