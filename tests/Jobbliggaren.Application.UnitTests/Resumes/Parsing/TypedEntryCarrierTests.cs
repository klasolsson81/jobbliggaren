using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2357 (senior-cto-advisor 2026-12-01, R1-R3): every typed entry carries the verbatim heading of the
// occurrence it was read under, and how many entries that occurrence's free section already held when
// the entry was reached. Read from text through the real segmenter, never from hand-built entries.
// Every fixture is synthetic.
public class TypedEntryCarrierTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static readonly string[] EntryOne = ["Testledare — Kund Ett AB", "2020 – 2023"];
    private static readonly string[] EntryTwo = ["Testare — Kund Två AB", "2017 – 2020"];

    private ParsedResumeContent Segment(params string[] lines) =>
        _sut.Segment(string.Join('\n', ["Testa Testsson", "testa@example.com", "", .. lines])).Content;

    // ── The heading ─────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_EachExperience_CarriesItsOwnOccurrencesHeading(bool blanks)
    {
        string[] lines = blanks
            ? ["Arbetslivserfarenhet", "", .. EntryOne, "", "Anställningar", "", .. EntryTwo]
            : ["Arbetslivserfarenhet", .. EntryOne, "Anställningar", .. EntryTwo];

        var content = Segment(lines);

        content.Experience.Select(e => e.SectionHeading).ShouldBe(["Arbetslivserfarenhet", "Anställningar"]);
    }

    [Fact]
    public void Segment_EachEducation_CarriesItsOccurrencesHeading()
    {
        var content = Segment("Utbildning", "Civilingenjör — Exempeluniversitetet", "2012 – 2017",
            "", "Gymnasieexamen — Exempelgymnasiet", "2009 – 2012");

        content.Education.Select(e => e.SectionHeading).ShouldBe(["Utbildning", "Utbildning"]);
    }

    [Fact]
    public void Segment_TheHeading_IsCarriedInTheCasingTheUserWrote()
    {
        var content = Segment(["ARBETSLIVSERFARENHET", .. EntryOne, "", "UTBILDNING",
            "Civilingenjör — Exempeluniversitetet", "2012 – 2017"]);

        content.Experience.ShouldHaveSingleItem().SectionHeading.ShouldBe("ARBETSLIVSERFARENHET");
        content.Education.ShouldHaveSingleItem().SectionHeading.ShouldBe("UTBILDNING");
    }

    [Fact]
    public void Segment_AnInlineHeading_CarriesTheHeadingWithoutItsColonOrItsInlineContent()
    {
        // ADR 0195 D2: an inline heading over two entries; its inline content is the first entry.
        var content = _sut.Segment(string.Join('\n', "Testa Testsson", "Erfaren testledare.",
            "Erfarenhet: Testledare — Kund Ett AB 2020 – 2023", "Ledde testarbetet.",
            "Testare — Kund Två AB 2017 – 2020")).Content;

        content.Experience.Select(e => e.SectionHeading).ShouldBe(["Erfarenhet", "Erfarenhet"]);
    }

    [Fact]
    public void Segment_AKindReadAsBeforeTheTypedReading_StillCarriesItsHeading()
    {
        // R3's fallback (ReadPerRun): an Experience written only in prose reads one entry per run.
        var content = Segment("Arbetslivserfarenhet", "", "Jag har arbetat med många saker.", "",
            "Mest inom test och kvalitet.");

        content.Experience.Count.ShouldBe(2);
        content.Experience.ShouldAllBe(e => e.SectionHeading == "Arbetslivserfarenhet");
    }

    [Fact]
    public void Segment_NoEntryTheCurrentWriterProduces_CarriesANullHeading()
    {
        // The writer-side pin for the null arm (senior-cto-advisor R2): only an artifact written before
        // this field existed has no heading. One CV over every entry shape these tests read.
        var content = Segment(["Arbetslivserfarenhet", "", "Jag har arbetat i många år.", "", .. EntryOne,
            "", "Frilansare", "", "Anställningar", "", .. EntryTwo, "", "Utbildning", "",
            "Civilingenjör — Exempeluniversitetet", "2012 – 2017", "", "Kurs: Databaser 7,5 hp",
            "Fördjupning i relationsdatabaser."]);

        content.Experience.ShouldNotBeEmpty();
        content.Education.ShouldNotBeEmpty();
        content.Experience.ShouldAllBe(e => e.SectionHeading != null);
        content.Education.ShouldAllBe(e => e.SectionHeading != null);
    }

    // ── The position ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Segment_ExperiencesUnderARoutedLead_SayTheLeadStandsBeforeThem()
    {
        var content = Segment(["Arbetslivserfarenhet", "", "Uppdragen nedan är ett urval.", "", .. EntryOne,
            "", .. EntryTwo]);

        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem();
        content.Experience.Select(e => e.RoutedEntriesBefore).ShouldBe([1, 1]);
    }

    [Fact]
    public void Segment_AnEducationWithLinesAttachedAboveAndBelow_StandsBetweenThem()
    {
        // The middle education has a line above its anchor (rule 3) and a paragraph below it (rule 4);
        // both are routed into the occurrence's section, and the entry's own place is between them.
        var content = Segment("Utbildning", "",
            "Civilingenjör — Exempeluniversitetet", "2012 – 2017", "",
            "Utbytesår vid ett partneruniversitet.", "Magisterexamen — Exempelhögskolan", "2017 – 2018", "",
            "Examensarbete om testautomation.", "",
            "Gymnasieexamen — Exempelgymnasiet", "2009 – 2012");

        content.Education.Select(e => e.Institution)
            .ShouldBe(["Exempeluniversitetet", "Exempelhögskolan", "Exempelgymnasiet"]);
        content.Sections.ShouldHaveSingleItem().Entries.Select(e => string.Join("|", e.Lines))
            .ShouldBe(["Utbytesår vid ett partneruniversitet.", "Examensarbete om testautomation."]);
        content.Education.Select(e => e.RoutedEntriesBefore).ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void Segment_AnOccurrenceWithNothingRouted_SaysNothingStandsBeforeItsEntries()
    {
        var content = Segment(["Arbetslivserfarenhet", "", .. EntryOne, "", .. EntryTwo]);

        content.Sections.ShouldBeEmpty();
        content.Experience.ShouldAllBe(e => e.RoutedEntriesBefore == 0);
    }
}
