using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2345 (senior-cto-advisor 2026-11-29: Q4, C2, C4, R1, R4, C-1 and C-2; ADR 0195): an inline
// heading with no blank line above it, and a colon heading inside a job or an education, are read by
// the dated entries that follow them. Every fixture is synthetic.
public class InlineHeadingTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private const string JobOne = "Testledare — Kund Ett AB 2020 – 2023";
    private const string JobTwo = "Testare — Kund Två AB 2017 – 2020";

    private static HeadingReading Detect(params string[] lines) => CvHeadingDetector.Detect(lines, Lexicon);

    private static readonly string[] Contact = ["Testa Testsson", "testa.testsson@example.com", ""];

    private static string Cv(params string[] lines) => string.Join('\n', Contact.Concat(lines));

    // ── D4(b): an inline Experience or Education heading with no blank line above it ────────

    [Fact]
    public void Detect_InlineExperienceHeadingWithNoBlankLineAbove_IsAHeadingOverTwoEntries()
    {
        var reading = Detect("Testa Testsson", "Erfaren testledare.", "Erfarenhet: " + JobOne, "Ledde testarbetet.", JobTwo);

        var heading = reading.Headings.ShouldHaveSingleItem();
        heading.Line.ShouldBe(2);
        heading.Kind.ShouldBe(ParsedSectionKind.Experience);
        heading.Heading.ShouldBe("Erfarenhet");
        heading.InlineContent.ShouldBe(JobOne);
    }

    [Fact]
    public void Detect_InlineEducationHeadingWithNoBlankLineAbove_IsAHeadingOverTwoEntries() =>
        Detect("Testa Testsson", "Utbildning: Civilingenjör — Exempeluniversitetet 2012 – 2017",
                "Gymnasieexamen — Exempelgymnasiet 2009 – 2012")
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Education);

    [Fact]
    public void Detect_InlineExperienceHeadingOverOneEntry_IsNoHeading_AcceptedAndKnown() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, "Ledde testarbetet.").Headings.ShouldBeEmpty();

    [Theory]
    [InlineData("Kompetenser: C#, SQL")]
    [InlineData("Språk: svenska, engelska")]
    [InlineData("Profil: Erfaren testledare")]
    public void Detect_InlineListOrProfileHeadingOverTwoEntries_IsNoHeadingWithNoBlankLineAbove(string line) =>
        Detect("Testa Testsson", line, JobOne, JobTwo).Headings.ShouldBeEmpty();

    // C4: the detector reads no place, so an entry anchored only by one is not counted.
    [Fact]
    public void Detect_InlineHeadingWhoseEntriesAnchorOnlyThroughAPlace_IsNoHeading_AcceptedAndKnown() =>
        Detect("Testa Testsson", "Erfarenhet: Testare", "Exempel AB, Göteborg", "2020 – 2023",
                "Utvecklare", "Fiktiva AB, Malmö", "2017 – 2020")
            .Headings.ShouldBeEmpty();

    // C2: the count passes no name, so a header line holding it can count toward the two entries.
    [Fact]
    public void Detect_HeaderLineHoldingThePersonsNameCountsTowardTheTwoEntries_AcceptedAndKnown() =>
        Detect("Testa Testsson", "Erfarenhet: Testledare — Kund Ett AB", "2020 – 2023", "Testa Testsson — Kund Två AB", "2017 – 2020")
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);

    // C-1: a block ends where a heading would register if the candidate were one.
    [Fact]
    public void Detect_InlineExperienceHeadingOverOneEntryAboveAnInlineEducationHeading_ReadsNeither() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, "Utbildning: Civilingenjör — Exempeluniversitetet 2012 – 2017")
            .Headings.ShouldBeEmpty();

    [Fact]
    public void Detect_InlineExperienceHeadingOverTwoEntriesAboveAnInlineEducationHeading_ReadsBoth() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, JobTwo, "Utbildning: Civilingenjör — Exempeluniversitetet 2012 – 2017")
            .Headings.Select(h => (h.Line, h.Kind))
            .ShouldBe([(1, ParsedSectionKind.Experience), (3, ParsedSectionKind.Education)]);

    [Fact]
    public void Detect_InlineExperienceHeadingWhoseSecondEntryFollowsAWholeLineHeading_IsNoHeading() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, "Kompetenser", JobTwo)
            .Headings.Select(h => h.Kind).ShouldBe([ParsedSectionKind.Skills]);

    [Fact]
    public void Detect_InlineExperienceHeadingWhoseSecondEntryFollowsAnInlineHeadingAtABoundary_IsNoHeading() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, "", "Kompetenser: C#, SQL", JobTwo)
            .Headings.Select(h => h.Kind).ShouldBe([ParsedSectionKind.Skills]);

    // The block also ends at a colon heading that registers because its first line starts an entry.
    [Fact]
    public void Detect_InlineExperienceHeadingWhoseSecondEntryFollowsAColonHeadingThatStartsIt_IsNoHeading() =>
        Detect("Testa Testsson", "Erfarenhet: " + JobOne, "Uppdrag:", JobTwo)
            .Headings.Select(h => h.Heading).ShouldBe(["Uppdrag"]);

    [Fact]
    public void Detect_InlineExperienceHeadingAtABoundaryOverOneEntry_IsAHeadingAsBefore() =>
        Detect("Testa Testsson", "", "Erfarenhet: " + JobOne)
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);

    [Fact]
    public void Segment_InlineHeadingsWithNoBlankLineAbove_ReadTwoJobsAndAnEducation()
    {
        var content = _sut.Segment(string.Join('\n',
            "Testa Testsson", "testa.testsson@example.com", "Erfaren testledare med fokus på kvalitet.",
            "Erfarenhet: " + JobOne, "Ledde testarbetet.", JobTwo, "Skrev testfall.",
            "Utbildning: Civilingenjör — Exempeluniversitetet 2012 – 2017")).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        (content.Preamble ?? string.Empty).ShouldNotContain("Erfarenhet:");
    }

    // ── R1: a colon heading inside a job ─────────────────────────────────────────────────────

    [Fact]
    public void Detect_ColonLabelInsideAJobAboveTheNextJob_IsALabelUpToThatJob()
    {
        var reading = Detect("Erfarenhet", JobOne, "Uppdrag:", "- Testade en påhittad bokningstjänst.", JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 4)]);
    }

    // T2c: the label used to start a section of its own that took the jobs below it.
    [Fact]
    public void Segment_ColonLabelInsideAJob_StaysInTheJobAndTheJobBelowStaysExperience()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Uppdrag:", "- Testade en påhittad bokningstjänst.", JobTwo, "Skrev testfall.")).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Uppdrag:\n- Testade en påhittad bokningstjänst.");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_ColonLabelRunBetweenBlankLineSeparatedJobs_ContinuesTheJobAbove()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", "", JobOne, "", "Uppdrag:", "Kund A, Kund B", "", JobTwo)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Uppdrag:\nKund A, Kund B");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Detect_StackedColonLabels_AreOneScope() =>
        Detect("Erfarenhet", JobOne, "Uppdrag:", "Kurser:", "- Testade en påhittad tjänst.", JobTwo)
            .Labels.ShouldBe([new DetectedLabel(2, 5)]);

    [Fact]
    public void Detect_ColonHeadingWhoseFirstLineStartsAJob_IsAHeading() =>
        Detect("Erfarenhet", JobOne, "Uppdrag:", JobTwo)
            .Headings.Select(h => h.Heading).ShouldBe(["Erfarenhet", "Uppdrag"]);

    [Fact]
    public void Detect_ColonHeadingWhoseFirstLineAfterABlankLineStartsAJob_IsAHeading() =>
        Detect("Erfarenhet", JobOne, "Uppdrag:", "", JobTwo)
            .Headings.Select(h => h.Heading).ShouldBe(["Erfarenhet", "Uppdrag"]);

    [Fact]
    public void Detect_RepeatedColonHeadingOfTheSameKindInsideAJob_IsAHeading() =>
        Detect("Erfarenhet", JobOne, "Erfarenhet:", "- Testade en påhittad tjänst.", JobTwo)
            .Headings.Select(h => h.Line).ShouldBe([0, 2]);

    [Fact]
    public void Detect_ColonHeadingDirectlyAboveARepeatedHeadingOfTheSameKind_ReadsAsBefore() =>
        Detect("Erfarenhet", JobOne, "Uppdrag:", "Erfarenhet:", JobTwo)
            .Headings.Select(h => h.Heading).ShouldBe(["Erfarenhet", "Uppdrag", "Erfarenhet"]);

    [Fact]
    public void Detect_ClosingColonHeadingWithNoJobBelow_IsAHeading() =>
        Detect("Erfarenhet", JobOne, "Ledde testarbetet.", "Referenser:", "Lämnas på begäran.")
            .Headings.Select(h => h.Heading).ShouldBe(["Erfarenhet", "Referenser"]);

    [Fact]
    public void Detect_HeadingWithoutAColonInsideAJob_StillEndsTheSection_AcceptedAndKnown()
    {
        var reading = Detect("Erfarenhet", JobOne, "UPPDRAG", "- Testade en påhittad tjänst.", JobTwo);

        reading.Headings.Select(h => h.Heading).ShouldBe(["Erfarenhet", "UPPDRAG"]);
        reading.Labels.ShouldBeEmpty();
    }

    // N7: R1 reads only the other entry kind inline, so an inline list heading at a boundary still ends the section.
    [Fact]
    public void Detect_InlineListHeadingAtABoundaryInsideAJob_StillEndsTheSection_AcceptedAndKnown() =>
        Detect("Erfarenhet", JobOne, "", "Kompetenser: C#, SQL", JobTwo)
            .Headings.Select(h => h.Kind).ShouldBe([ParsedSectionKind.Experience, ParsedSectionKind.Skills]);

    [Fact]
    public void Detect_ColonHeadingWhoseFirstLineIsAnIntroAboveJobs_FoldsIntoTheSection_AcceptedAndKnown() =>
        Detect("Erfarenhet", JobOne, "Projekt:", "Ett urval av mina projekt.", JobTwo)
            .Headings.ShouldHaveSingleItem().Heading.ShouldBe("Erfarenhet");

    // R1 reads only inside Experience and Education: elsewhere a colon heading reads as before.
    [Fact]
    public void Detect_ColonHeadingInsideAListSectionAboveAJob_IsAHeadingAsBefore() =>
        Detect("Kompetenser", "C#, SQL", "Projekt:", "Ett urval av mina projekt.", JobTwo)
            .Headings.Select(h => h.Heading).ShouldBe(["Kompetenser", "Projekt"]);

    // C-2 (a): a label with no entry above it in its occurrence is lead.
    [Fact]
    public void Segment_ColonLabelAboveTheFirstJob_IsRoutedUnderTheSectionsHeading()
    {
        var content = _sut.Segment(Cv("Erfarenhet", "Uppdrag:", "- Testade en påhittad tjänst.", JobOne, JobTwo)).Content;

        content.Experience.Count.ShouldBe(2);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Erfarenhet");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Uppdrag:", "- Testade en påhittad tjänst."]);
    }

    // An education has no description, so a label's lines under Utbildning are routed (M2).
    [Fact]
    public void Segment_ColonLabelInsideAnEducation_IsRoutedUnderTheEducationHeading()
    {
        var content = _sut.Segment(Cv(
            "Utbildning", "", "Civilingenjör — Exempeluniversitetet 2012 – 2017", "",
            "Kurser:", "Databaser, Nätverk", "", "Gymnasieexamen — Exempelgymnasiet 2009 – 2012")).Content;

        content.Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet"]);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Utbildning");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Kurser:", "Databaser, Nätverk"]);
    }

    // ── R4: an inline heading of the other entry kind ────────────────────────────────────────

    [Fact]
    public void Detect_InlineEducationHeadingInsideExperienceWhoseLineStartsAnEntry_IsTheEducationHeading() =>
        Detect("Erfarenhet", JobOne, "Utbildning: Civilingenjör - Exempeluniversitetet", "2012 – 2017")
            .Headings.Select(h => h.Kind).ShouldBe([ParsedSectionKind.Experience, ParsedSectionKind.Education]);

    [Fact]
    public void Detect_InlineEducationHeadingInsideExperienceAboveLaterJobs_IsALabel()
    {
        var reading = Detect("Erfarenhet", JobOne, "Utbildning: intern kurs.", JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Detect_InlineEducationHeadingInsideExperienceWithNoEntryBelow_ReadsAsBefore() =>
        Detect("Erfarenhet", JobOne, "Utbildning: civilingenjör inom data.", "Trivs i team.")
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);

    [Fact]
    public void Detect_InlineLabelWhoseRemainderEndsInADateRange_IsAHeading_AcceptedAndKnown() =>
        Detect("Erfarenhet", JobOne, "Utbildning: Intern kurs — Exempelakademin 2019 – 2020", JobTwo)
            .Headings.Select(h => h.Kind).ShouldBe([ParsedSectionKind.Experience, ParsedSectionKind.Education]);

    // Outside Experience and Education, D4(b) decides, so a profile line opening with the word stays.
    [Fact]
    public void Detect_InlineEducationWordInAProfileOverNoEntry_IsNoHeading() =>
        Detect("Profil", "Utbildning: civilingenjör inom data.", "Trivs i team.")
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Profile);
}
