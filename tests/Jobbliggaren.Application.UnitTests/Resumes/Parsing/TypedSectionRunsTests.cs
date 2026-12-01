using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2347 (senior-cto-advisor 2026-11-29): a run of an Experience or Education section with no entry
// evidence is prose. Above the first entry it is routed verbatim under the section's
// own heading. Every fixture is synthetic.
public class TypedSectionRunsTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static readonly EntryVocabulary Vocabulary =
        new(CvParsingLexiconFixture.Load(), CvParsingLexiconFixture.Places());

    private const string Experience = "Arbetslivserfarenhet";

    private static readonly string[] EntryOne = ["Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet."];
    private static readonly string[] EntryTwo = ["Testare — Kund Två AB", "2017 – 2020", "Skrev testfall."];

    private static string Cv(bool blanks, string heading, params string[][] runs)
    {
        var lines = new List<string> { heading };
        foreach (var run in runs)
        {
            if (blanks)
                lines.Add(string.Empty);
            lines.AddRange(run);
        }

        return string.Join('\n', lines);
    }

    private static List<CvLine> Lines(params string[] texts) =>
        [.. texts.Select(text => new CvLine(text, CvLineProvenance.Unmeasured))];

    private static AutoPromoteGateVerdict Gate(string cv, ResumeSegmentationResult result)
    {
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, cv, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default);
    }

    // ── The prose predicates ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Jag testade betalflöden.")]
    [InlineData("Vad gör vi nu?")]
    [InlineData("Det gick bra!")]
    [InlineData("Ansvar för drift:")]
    [InlineData("Testade och byggde;")]
    [InlineData("Bland annat,")]
    public void EntryBoundaries_LineEndingInASentenceOrClauseMark_IsProse(string line) =>
        EntryBoundaries.IsProseLine(line).ShouldBeTrue();

    [Theory]
    [InlineData("Frilansare.")]
    [InlineData("Klart!")]
    [InlineData("Varför?")]
    public void EntryBoundaries_SingleWordEndingInASentenceMark_IsNoProse(string line) =>
        EntryBoundaries.IsProseLine(line).ShouldBeFalse();

    [Theory]
    [InlineData("Ansvar:")]
    [InlineData("Arbetsuppgifter;")]
    [InlineData("Bland,")]
    public void EntryBoundaries_SingleWordEndingInAClauseMark_IsProse(string line) =>
        EntryBoundaries.IsProseLine(line).ShouldBeTrue();

    [Theory]
    [InlineData("• Testade betalflöden")]
    [InlineData("- Segling")]
    public void EntryBoundaries_MarkerLedLine_IsProse(string line) =>
        EntryBoundaries.IsProseLine(line).ShouldBeTrue();

    [Fact]
    public void EntryBoundaries_LineOverTheHeaderCap_IsProse()
    {
        EntryBoundaries.IsProseLine(new string('a', 121)).ShouldBeTrue();
        EntryBoundaries.IsProseLine(new string('a', 120)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Testledare — Kund Ett AB")]
    [InlineData("2020 – 2023")]
    [InlineData("Kurs: Databaser 7,5 hp")]
    [InlineData("Frilansare")]
    public void EntryBoundaries_HeaderShapedLine_IsNoProse(string line) =>
        EntryBoundaries.IsProseLine(line).ShouldBeFalse();

    [Fact]
    public void EntryBoundaries_RunWithAnyNonProseLine_IsNoProseRun()
    {
        EntryBoundaries.IsProseRun(Lines("Testade betalflöden.", "Frilansande fotograf")).ShouldBeFalse();
        EntryBoundaries.IsProseRun(Lines("Testade betalflöden.", "Byggde tjänster.")).ShouldBeTrue();
    }

    // C-4 (senior-cto-advisor 2026-11-29): a clause line that introduces bullets is prose, so the run is.
    [Fact]
    public void EntryBoundaries_ClauseLineAboveBullets_IsAProseRun() =>
        EntryBoundaries.IsProseRun(Lines("Ansvar:", "• Testade betalflöden.", "• Ledde testarbetet.")).ShouldBeTrue();

    [Fact]
    public void EntryBoundaries_RunWhoseProseLineIsDated_IsNoProseRun() =>
        EntryBoundaries.IsProseRun(Lines("• Uppdrag 2014 – 2024")).ShouldBeFalse();

    [Fact]
    public void EntryBoundaries_SplitWithOneAnchorBelowALead_ReturnsTheLeadAndOneEntry()
    {
        var split = EntryBoundaries.Split(
            Lines("Jag har arbetat som konsult i tio år.", "Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet."),
            excludedName: null, Vocabulary);

        split.ShouldNotBeNull();
        split.Lead.Select(l => l.Text).ShouldBe(["Jag har arbetat som konsult i tio år."]);
        split.Entries.ShouldHaveSingleItem().Select(l => l.Text)
            .ShouldBe(["Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet."]);
    }

    // #2249: a line that ends in a clause mark is never a header line, so below a first entry it starts no
    // entry of its own.
    [Theory]
    [InlineData("Testare,")]
    [InlineData("Testare;")]
    public void EntryBoundaries_LineEndingInAClauseMarkAboveAnOrganisationLineAndItsDates_StartsNoEntry(string role) =>
        EntryBoundaries.Split(
                Lines("Testledare", "Kund Ett AB", "2020 – 2023", "Ledde testarbetet.", role, "Kund Två AB", "2017 – 2020"),
                excludedName: null, Vocabulary)
            .ShouldNotBeNull().Entries.ShouldHaveSingleItem();

    [Fact]
    public void EntryBoundaries_SplitWithADatedLineAboveItsOnlyAnchor_ReturnsNull() =>
        EntryBoundaries.Split(
                Lines("Sommarjobb på Exempelbolaget.", "2014", "Testledare — Kund Ett AB", "2020 – 2023"),
                excludedName: null, Vocabulary)
            .ShouldBeNull();

    [Fact]
    public void EntryBoundaries_FirstEntryStart_CountsTheLinesAboveTheFirstAnchor()
    {
        EntryBoundaries.FirstEntryStart(
                Lines("Uppdrag via Konsultbolaget Alfa AB", "Testare — Kund Två AB", "2017 – 2020"), null, Vocabulary)
            .ShouldBe(1);
        EntryBoundaries.FirstEntryStart(Lines("Frilansare", "Fotograferade bröllop."), null, Vocabulary).ShouldBeNull();
    }

    // ── Prose above the first entry is routed ──────────────────────────────────────

    // #2347's own shape: the intro run used to become a company-less entry that held back the CV.
    [Fact]
    public void Segment_OneLineIntroRunAboveBlankSeparatedEntries_IsRoutedVerbatimUnderTheHeading()
    {
        var content = _sut.Segment(Cv(true, Experience, ["Jag har arbetat som konsult i tio år."], EntryOne, EntryTwo)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Sections.ShouldHaveSingleItem().Heading.ShouldBe(Experience);
        content.Sections[0].Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Jag har arbetat som konsult i tio år."]);
        content.Sections[0].Entries[0].Title.ShouldBeNull();
    }

    // Klas's acceptance for #2347: the issue's synthetic text saves, with the intro kept verbatim.
    [Fact]
    public void AutoPromoteGate_IssueFixtureWithAnIntroAboveBlankSeparatedEntries_IsPromotableWithTheIntroVerbatim()
    {
        var cv = string.Join('\n',
            "Testa Testsson", "testa.testsson@example.com", "070-000 00 00", "",
            Experience, "",
            "Jag har arbetat som konsult i tio år.", "",
            "Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet.", "",
            "Testare — Kund Två AB", "2017 – 2020", "",
            "Utbildning", "Civilingenjör — Exempeluniversitetet", "2012 – 2017");
        var result = _sut.Segment(cv);

        var verdict = Gate(cv, result);

        verdict.ShouldBeOfType<AutoPromoteGateVerdict.Promotable>();
        var routed = result.Content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe(Experience);
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Jag har arbetat som konsult i tio år."]);
    }

    [Fact]
    public void Segment_TwoLineIntroRun_IsOneRoutedEntryWithBothLines()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Jag har arbetat som konsult i tio år.", "Uppdragen nedan är ett urval."], EntryOne)).Content;

        content.Experience.ShouldHaveSingleItem().Organization.ShouldBe("Kund Ett AB");
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Jag har arbetat som konsult i tio år.", "Uppdragen nedan är ett urval."]);
    }

    // A sentence carrying a header separator used to be split into a fabricated role and employer.
    [Theory]
    [InlineData("Jag har arbetat som konsult på Exempelbolaget i tio år.")]
    [InlineData("Jag har arbetat som konsult, främst inom test.")]
    public void Segment_IntroSentenceCarryingASeparator_IsRoutedAndNeverSplitIntoFields(string intro)
    {
        var content = _sut.Segment(Cv(true, Experience, [intro], EntryOne)).Content;

        content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Testledare");
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe([intro]);
    }

    [Fact]
    public void Segment_TwoProseRunsBeforeTheFirstEntry_AreTwoTitleLessRoutedEntries()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Jag har arbetat som konsult i tio år."], ["Uppdragen nedan är ett urval."], EntryOne)).Content;

        content.Sections.ShouldHaveSingleItem().Entries.Select(e => string.Join("|", e.Lines))
            .ShouldBe(["Jag har arbetat som konsult i tio år.", "Uppdragen nedan är ett urval."]);
        content.Sections[0].Entries.ShouldAllBe(e => e.Title == null);
    }

    // T5: blank lines between the entries, but none between the intro and the first header.
    [Fact]
    public void Segment_IntroDirectlyAboveTheFirstHeaderInRunOne_IsRoutedAndTheEntryKeepsItsFields()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Jag har arbetat som konsult i tio år.", .. EntryOne], EntryTwo)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Jag har arbetat som konsult i tio år."]);
    }

    // T5′: a body without blank lines and one dated entry. The intro used to become its job title.
    [Fact]
    public void Segment_BlankLineFreeIntroAboveASingleEntry_IsRoutedAndTheEntryKeepsItsFields()
    {
        var content = _sut.Segment(Cv(false, Experience, ["Jag har arbetat som konsult i tio år."], EntryOne)).Content;

        var experience = content.Experience.ShouldHaveSingleItem();
        experience.Title.ShouldBe("Testledare");
        experience.Organization.ShouldBe("Kund Ett AB");
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Jag har arbetat som konsult i tio år."]);
    }

    [Fact]
    public void Segment_MultiWordTitleEndingInAFullStopAboveEntries_IsRouted_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(true, Experience, ["Frilansande fotograf."], EntryOne)).Content;

        content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Testledare");
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Frilansande fotograf."]);
    }

    [Fact]
    public void Segment_ProseRunsBeyondTheEntryCap_AreRoutedUpToTheCap()
    {
        var prose = Enumerable.Range(0, 105).Select(i => new[] { $"Mening nummer {i} om mina uppdrag." }).ToArray();

        var content = _sut.Segment(Cv(true, Experience, [.. prose, EntryOne])).Content;

        content.Experience.ShouldHaveSingleItem();
        content.Sections.ShouldHaveSingleItem().Entries.Count.ShouldBe(100);
    }

    // ── Prose below an entry continues it ──────────────────────────────────────────

    [Fact]
    public void Segment_ParagraphAfterItsHeaderBlock_IsThatEntrysDescriptionInDocumentOrder()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Testledare — Kund Ett AB", "2020 – 2023"], ["Ledde testarbetet för en påhittad e-tjänst."],
            ["Testare — Kund Två AB", "2017 – 2020"])).Content;

        content.Experience.Count.ShouldBe(2);
        var first = content.Experience[0];
        first.Description.ShouldBe("Ledde testarbetet för en påhittad e-tjänst.");
        first.RawText.ShouldBe("Testledare — Kund Ett AB\n2020 – 2023\nLedde testarbetet för en påhittad e-tjänst.");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_BulletParagraphAfterItsHeaderBlock_IsThatEntrysDescription()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Testledare — Kund Ett AB", "2020 – 2023"], ["• Testade betalflöden.", "• Ledde testarbetet."],
            EntryTwo)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience[0].Description.ShouldBe("• Testade betalflöden.\n• Ledde testarbetet.");
    }

    [Fact]
    public void Segment_ClauseLineAboveBulletsAfterAnEntry_IsThatEntrysDescription()
    {
        var content = _sut.Segment(Cv(true, Experience,
            EntryOne, ["Ansvar:", "• Testade betalflöden.", "• Ledde testarbetet."], EntryTwo)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience[0].Description.ShouldBe("Ledde testarbetet.\nAnsvar:\n• Testade betalflöden.\n• Ledde testarbetet.");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_TwoProseRunsAfterAnEntry_AreAppendedInDocumentOrder()
    {
        var content = _sut.Segment(Cv(true, Experience,
            EntryOne, ["Byggde en testmiljö."], ["Mentor för två testare."], EntryTwo)).Content;

        content.Experience[0].Description.ShouldBe("Ledde testarbetet.\nByggde en testmiljö.\nMentor för två testare.");
        content.Experience[0].RawText.ShouldEndWith("Ledde testarbetet.\nByggde en testmiljö.\nMentor för två testare.");
    }

    // Rule 3: the lines above a later run's anchor stay with that run's own entry, never as its fields.
    [Fact]
    public void Segment_LinesAboveALaterRunsAnchor_AreThatEntrysDescriptionInDocumentOrder()
    {
        var content = _sut.Segment(Cv(true, Experience,
            EntryOne, ["Uppdrag via Konsultbolaget Alfa AB", "Testare — Kund Två AB", "2017 – 2020", "Skrev testfall."])).Content;

        var second = content.Experience[1];
        second.Title.ShouldBe("Testare");
        second.Organization.ShouldBe("Kund Två AB");
        second.Description.ShouldBe("Uppdrag via Konsultbolaget Alfa AB\nSkrev testfall.");
        second.RawText.ShouldBe("Uppdrag via Konsultbolaget Alfa AB\nTestare — Kund Två AB\n2017 – 2020\nSkrev testfall.");
    }

    // ── Education: attached lines are routed, an education has no description ──────

    [Fact]
    public void Segment_EducationIntroRun_IsRoutedUnderItsHeading()
    {
        var content = _sut.Segment(Cv(true, "Utbildning",
            ["Jag har studerat både teknik och ekonomi."],
            ["Civilingenjör — Exempeluniversitetet", "2012 – 2017"])).Content;

        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        content.Sections.ShouldHaveSingleItem().Heading.ShouldBe("Utbildning");
        content.Sections[0].Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Jag har studerat både teknik och ekonomi."]);
    }

    [Fact]
    public void Segment_EducationParagraphAndLinesAboveALaterAnchor_AreRoutedInDocumentOrder()
    {
        var content = _sut.Segment(Cv(true, "Utbildning",
            ["Civilingenjör — Exempeluniversitetet", "2012 – 2017"],
            ["Examensarbete om testautomation."],
            ["Utbytesår vid ett partneruniversitet.", "Gymnasieexamen — Exempelgymnasiet", "2009 – 2012"])).Content;

        content.Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet"]);
        content.Education[0].RawText.ShouldBe("Civilingenjör — Exempeluniversitetet\n2012 – 2017");
        content.Sections.ShouldHaveSingleItem().Entries.Select(e => string.Join("|", e.Lines))
            .ShouldBe(["Examensarbete om testautomation.", "Utbytesår vid ett partneruniversitet."]);
    }

    // ── A typed section is never emptied by routing (R3) ───────────────────────────

    [Fact]
    public void Segment_TypedSectionOfOnlyProseRuns_ReadsAsBefore()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Jag har arbetat med många saker."], ["Mest inom test och kvalitet."])).Content;

        content.Experience.Select(e => e.Title)
            .ShouldBe(["Jag har arbetat med många saker.", "Mest inom test och kvalitet."]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_TypedSectionWhoseOnlyRunIsProse_ReadsAsBefore()
    {
        var content = _sut.Segment(Cv(false, Experience, ["Jag har arbetat med många saker.", "Mest inom test."])).Content;

        content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Jag har arbetat med många saker.");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void AutoPromoteGate_SingleWordJobEndingInAFullStop_StaysAnEntryAndIsBlocked()
    {
        var cv = Cv(false, Experience, ["Frilansare."]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Frilansare.");
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // ── What reads as before ───────────────────────────────────────────────────────

    [Fact]
    public void Segment_UndatedRoleAndOrganisationRun_ReadsAsBefore()
    {
        var content = _sut.Segment(Cv(true, Experience, ["Volontär — Fiktiva Hjälpföreningen"], EntryOne)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Volontär", "Testledare"]);
        content.Experience.Select(e => e.Organization).ShouldBe(["Fiktiva Hjälpföreningen", "Kund Ett AB"]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_UndatedRoleOverEmployerLineOverSentence_ReadsAsBefore()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Systemutvecklare", "Acme AB, Göteborg", "Byggde integrationer."], EntryOne)).Content;

        content.Experience[0].Title.ShouldBe("Systemutvecklare");
        content.Experience[0].Organization.ShouldBe("Acme AB, Göteborg");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void AutoPromoteGate_LoneRoleLine_StaysAnEntryAndIsBlocked()
    {
        var cv = Cv(false, Experience, ["Frilansare"]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Frilansare");
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Segment_UnpunctuatedIntroRun_StaysAnEntry_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(true, Experience, ["Konsultuppdrag via Konsultbolaget Alfa"], EntryOne)).Content;

        content.Experience[0].Title.ShouldBe("Konsultuppdrag via Konsultbolaget Alfa");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_IntroEndingInADateRange_StaysAnEntry_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(true, Experience, ["Konsult i tio år, 2014 – 2024"], EntryOne)).Content;

        content.Experience[0].Period.ShouldBe("2014 – 2024");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_IntroDirectlyAboveAnUndatedEntry_StaysOneEntry_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Jag har arbetat som konsult i tio år.", "Frilansande fotograf", "Fotograferade bröllop."], EntryOne)).Content;

        content.Experience[0].Title.ShouldBe("Jag har arbetat som konsult i tio år.");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_IntroAboveATwoLineHeaderPastItsSecondLineWithoutAForm_StaysFused_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(false, Experience,
            ["Jag har arbetat som konsult.", "Testledare", "Kund Ett", "2020 – 2023", "Ledde testarbetet."], EntryTwo)).Content;

        content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Jag har arbetat som konsult.");
        content.Sections.ShouldBeEmpty();
    }

    // ── An over-long routed or free entry no longer holds back the CV (#2348) ───────

    // The lead #2344's code-reviewer measured: 2 383 characters above two dated entries.
    [Fact]
    public void AutoPromoteGate_LeadOf2383CharactersAboveDatedEntries_IsPromotable()
    {
        string[] lead = [.. Enumerable.Range(0, 19).Select(i => new string((char)('a' + i), 118) + "."), new string('z', 121) + "."];
        lead.Sum(l => l.Length).ShouldBe(2_383);
        var cv = Cv(false, Experience, [.. lead, .. EntryOne], EntryTwo);
        var result = _sut.Segment(cv);

        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Promotable>();
        result.Content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe(lead);
    }

    [Fact]
    public void AutoPromoteGate_FreeSectionTitleOf250Characters_IsPromotable()
    {
        var cv = string.Join('\n', "testa.testsson@example.com", "", "Projekt", "", new string('p', 250), "Byggde en tjänst.");

        Gate(cv, _sut.Segment(cv)).ShouldBeOfType<AutoPromoteGateVerdict.Promotable>();
    }

    // Addendum 6 (senior-cto-advisor 2026-11-30): a paragraph attached below a job whose own description
    // fits no longer takes that description out of the saved CV; the job keeps its own lines.
    [Fact]
    public void AutoPromoteGate_ParagraphPushingAJobsDescriptionOverTheCap_IsPromotableWithTheJobsOwnLines()
    {
        var own = "Ledde testarbetet för en påhittad bokningstjänst " + new string('a', 1_404) + ".";
        var paragraph = "Uppdraget fortsatte med " + new string('b', 650) + ".";
        var cv = string.Join('\n', "Testa Testsson", "testa.testsson@example.com", "", Experience, "",
            "Testledare — Kund Ett AB", "2020 – 2023", own, "", paragraph, "", "Testare — Kund Två AB", "2017 – 2020");
        var result = _sut.Segment(cv);

        result.Content.Experience[0].Description.ShouldBe(own + "\n" + paragraph);
        AutoPromoteContentMapper.ToContentDto(result.Content).Experiences![0].Description.ShouldBe(own);
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Promotable>();
    }

    // ── A sentence below a role is never its employer (L3b) ────────────────────────

    [Fact]
    public void Segment_RoleOverAProseLine_ReadsNoOrganisation()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Frilansande fotograf", "Fotograferade bröllop och evenemang."], EntryOne)).Content;

        var experience = content.Experience[0];
        experience.Title.ShouldBe("Frilansande fotograf");
        experience.Organization.ShouldBeNull();
        experience.Description.ShouldBe("Fotograferade bröllop och evenemang.");
    }

    [Fact]
    public void AutoPromoteGate_RoleOverAProseLine_IsBlockedOnTheMissingEmployer()
    {
        var cv = Cv(false, Experience, ["Frilansande fotograf", "Fotograferade bröllop och evenemang."]);
        var result = _sut.Segment(cv);

        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // C-5 (senior-cto-advisor 2026-11-29): the education twin, the segmenter test's own "Kurs:" fixture.
    // The segmenter still reads no school. Since #2357 the save keeps the course word for word under
    // the user's own "Utbildning" instead of holding the CV back, because another education remains.
    [Fact]
    public void AutoPromoteGate_CourseLineOverADetailSentence_KeepsItWordForWordUnderItsHeading()
    {
        var cv = string.Join('\n', "Anna Andersson", "", "Utbildning", "Civilingenjör — KTH", "2016 - 2021", "",
            "Kurs: Databaser 7,5 hp", "Fördjupning i relationsdatabaser.");
        var result = _sut.Segment(cv);

        result.Content.Education[1].Institution.ShouldBeNull();
        var saved = Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
        saved.Educations.ShouldHaveSingleItem().Institution.ShouldBe("KTH");
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Utbildning");
        section.Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Kurs: Databaser 7,5 hp", "Fördjupning i relationsdatabaser."]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Segment_RoleOverAnOrganisationLineEndingInAFullStop_KeepsIt(bool dated)
    {
        string[] run = dated ? ["Konsult", "Acme Inc.", "2020 – 2023"] : ["Konsult", "Acme Inc."];

        var content = _sut.Segment(Cv(true, Experience, run, EntryOne)).Content;

        content.Experience[0].Title.ShouldBe("Konsult");
        content.Experience[0].Organization.ShouldBe("Acme Inc.");
    }

    // Accepted and known (senior-cto-advisor 2026-11-30, addendum 2): a line that ends in a full stop and
    // names no organisation form cannot be told from a sentence, so above the dates it is no employer.
    // Since #2357 the save keeps that job word for word under the user's own heading, because another
    // job remains, instead of holding the CV back.
    [Fact]
    public void Segment_RoleOverAProseLineOverADateOnlyLine_ReadsNoOrganisation_AcceptedAndKnown()
    {
        var cv = Cv(true, Experience, ["Målare", "Bröderna Exempels Måleri.", "2020 – 2023"], EntryOne);
        var result = _sut.Segment(cv);

        var experience = result.Content.Experience[0];
        experience.Title.ShouldBe("Målare");
        experience.Organization.ShouldBeNull();
        experience.Description.ShouldBe("Bröderna Exempels Måleri.");
        var saved = Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
        saved.Experiences.ShouldHaveSingleItem().Company.ShouldBe("Kund Ett AB");
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe(Experience);
        section.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Målare", "Bröderna Exempels Måleri.", "2020 – 2023"]);
    }

    // A line written as a header keeps the employer slot without any form or date to vouch for it.
    [Fact]
    public void Segment_RoleOverAHeaderShapedLineNamingNoOrganisationForm_KeepsItAsTheEmployer()
    {
        var content = _sut.Segment(Cv(true, Experience,
            ["Lagerarbetare", "Fiktiva Lagret", "Plockade order."], EntryOne)).Content;

        content.Experience[0].Title.ShouldBe("Lagerarbetare");
        content.Experience[0].Organization.ShouldBe("Fiktiva Lagret");
    }

    // ── Two occurrences of one kind (test-writer round 1, M4 and m2) ────────────────

    // T3, T14: the first occurrence is prose only. R3 is per kind, so the prose is routed under its
    // occurrence's heading and the kind keeps the second occurrence's jobs.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_ProseOnlyOccurrenceBesideAnOccurrenceWithJobs_IsRoutedUnderItsOwnHeading(bool blanks)
    {
        string[] lines = blanks
            ? ["Arbetslivserfarenhet", "", "Jag har arbetat i många år.", "", "Anställningar", "",
               "Testledare — Kund Ett AB", "2020 – 2023", "", "Testare — Kund Två AB", "2017 – 2020"]
            : ["Arbetslivserfarenhet", "Jag har arbetat i många år.", "Anställningar",
               "Testledare — Kund Ett AB", "2020 – 2023", "Testare — Kund Två AB", "2017 – 2020"];

        var content = _sut.Segment(string.Join('\n', lines)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Arbetslivserfarenhet");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Jag har arbetat i många år."]);
    }

    // T4: the lead of the second occurrence is routed under the second occurrence's own heading.
    [Fact]
    public void Segment_LeadOfALaterOccurrence_IsRoutedUnderThatOccurrencesHeading()
    {
        var content = _sut.Segment(string.Join('\n',
            "Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023",
            "Anställningar", "Jag har varit anställd på två konsultbolag.", "Testare — Kund Två AB", "2017 – 2020")).Content;

        content.Experience.Count.ShouldBe(2);
        content.Sections.ShouldHaveSingleItem().Heading.ShouldBe("Anställningar");
    }

    // T15: a routed lead is not gated by MaxSections (30), as ADR 0193's amendment D3 states.
    [Fact]
    public void Segment_RoutedLeadBesideThirtyFreeSections_IsStillSaved()
    {
        var lines = new List<string> { "Arbetslivserfarenhet", "Jag har arbetat som konsult i tio år.", "Testledare — Kund Ett AB", "2020 – 2023" };
        for (var i = 0; i < 30; i++)
            lines.AddRange(["", "Projekt", $"Projekt nummer {i}."]);

        var content = _sut.Segment(string.Join('\n', lines)).Content;

        content.Sections.Count.ShouldBe(31);
        content.Sections.ShouldContain(s => s.Heading == "Arbetslivserfarenhet");
    }

    // T21: R3 holds for Education too: an Utbildning written only in prose reads as before #2347.
    [Fact]
    public void Segment_EducationOfOnlyProseRuns_ReadsAsBefore()
    {
        var content = _sut.Segment(string.Join("\n",
            "Utbildning", "", "Jag har läst mycket på egen hand.", "", "Mest kurser på nätet.")).Content;

        content.Education.Count.ShouldBe(2);
        content.Sections.ShouldBeEmpty();
    }

    // ── A sentence is never split into fields (Decision 3, senior-cto-advisor 2026-11-30, form (b)) ──

    // test-writer round 1, M3: a section holding only a sentence was split at "på" or a comma into a
    // fabricated role and employer, or degree and school, and saved.
    [Theory]
    [InlineData("Jag har arbetat som konsult på Exempelbolaget i tio år.")]
    [InlineData("Jag har arbetat som konsult på Exempelbolaget i tio år, främst inom test.")]
    public void AutoPromoteGate_ExperienceOfOnlyASentence_KeepsItWholeAndIsBlockedOnTheMissingEmployer(string sentence)
    {
        var cv = Cv(false, Experience, [sentence]);
        var result = _sut.Segment(cv);

        var experience = result.Content.Experience.ShouldHaveSingleItem();
        experience.Title.ShouldBe(sentence);
        experience.Organization.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void AutoPromoteGate_EducationOfOnlyASentence_KeepsItWholeAndIsBlockedOnTheMissingInstitution()
    {
        var cv = Cv(false, "Utbildning", ["Jag har läst mycket på egen hand."]);
        var result = _sut.Segment(cv);

        var education = result.Content.Education.ShouldHaveSingleItem();
        education.Degree.ShouldBe("Jag har läst mycket på egen hand.");
        education.Institution.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.EducationInstitutionRequired");
    }

    // Accepted and known: a header that ends in a full stop and joins its parts with "på", "hos", "at"
    // or a comma is held back, also when its dates follow on the same line.
    [Theory]
    [InlineData("Utvecklare på Exempel AB.", "2020 – 2023")]
    [InlineData("Utvecklare på Exempel AB. 2020 – 2023", null)]
    public void AutoPromoteGate_HeaderEndingInAFullStopJoinedByAProseSeparator_IsBlocked_AcceptedAndKnown(
        string header, string? period)
    {
        var cv = Cv(false, Experience, period is null ? [header] : [header, period]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Organization.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void Segment_HeaderEndingInAFullStopJoinedByADash_StillReadsItsFields()
    {
        var experience = _sut.Segment(Cv(false, Experience, ["Testledare — Kund Ett AB.", "2020 – 2023"]))
            .Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Testledare");
        experience.Organization.ShouldBe("Kund Ett AB.");
    }

    // Accepted and known: a line with no closing mark still splits on a separator that joins prose,
    // whatever its list mark or its length.
    [Theory]
    [InlineData("Jag har arbetat som konsult på Exempelbolaget i tio år")]
    [InlineData("• Jag har arbetat som konsult på Exempelbolaget i tio år")]
    public void Segment_SentenceWithNoClosingMark_StillSplitsIntoFields_AcceptedAndKnown(string line)
    {
        var experience = _sut.Segment(Cv(false, Experience, [line])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Jag har arbetat som konsult");
        experience.Organization.ShouldBe("Exempelbolaget i tio år");
    }

    [Fact]
    public void Segment_SentenceOverTheHeaderCapWithNoClosingMark_StillSplitsIntoFields_AcceptedAndKnown()
    {
        var tail = "Exempelbolaget i tio år och har under hela den tiden lett testarbetet i projekt för kunder i hela landet";
        var line = "Jag har arbetat som konsult på " + tail;
        line.Length.ShouldBeGreaterThan(120);

        var experience = _sut.Segment(Cv(false, Experience, [line])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBe("Jag har arbetat som konsult");
        experience.Organization.ShouldBe(tail);
    }

    // ── An entry written as a bullet point (addendum to Routing, round 1) ─────────

    // P4: the list mark is not saved. The second bullet is no anchor, because a list item is never a
    // header, so it fuses into the first education, and an education keeps no description: it is in
    // the raw text alone (#2358).
    [Fact]
    public void Segment_BulletedEducationLinesWithCommas_ReadTheFirstWithoutItsMark_AndKeepTheSecondInItsRawText()
    {
        var content = _sut.Segment(Cv(false, "Utbildning",
            ["• Kandidatexamen i datavetenskap, Exempeluniversitetet, 2015 – 2018",
                "• Gymnasieexamen, Exempelgymnasiet, 2012 – 2015"])).Content;

        var education = content.Education.ShouldHaveSingleItem();
        education.Degree.ShouldBe("Kandidatexamen i datavetenskap");
        education.Institution.ShouldBe("Exempeluniversitetet");
        education.Period.ShouldBe("2015 – 2018");
        education.RawText.ShouldEndWith("• Gymnasieexamen, Exempelgymnasiet, 2012 – 2015");
    }

    // P5: with blank lines each bullet is its own education.
    [Fact]
    public void Segment_BulletedEducationsWithBlankLines_ReadEachWithoutItsMark()
    {
        var content = _sut.Segment(Cv(true, "Utbildning",
            ["• Kandidatexamen i datavetenskap, Exempeluniversitetet", "2015 – 2018"],
            ["• Gymnasieexamen, Exempelgymnasiet", "2012 – 2015"])).Content;

        content.Education.Select(e => (e.Degree, e.Institution)).ShouldBe(
            [("Kandidatexamen i datavetenskap", "Exempeluniversitetet"), ("Gymnasieexamen", "Exempelgymnasiet")]);
    }

    // P6: the second bullet is no header either, so it is a line of the first job's description.
    [Fact]
    public void Segment_BulletedJobLinesJoinedByPå_ReadTheFirstWithoutItsMark_AndDescribeItWithTheSecond()
    {
        var content = _sut.Segment(Cv(false, Experience,
            ["• Testledare på Kund Ett AB, 2020 – 2023", "• Testare på Kund Två AB, 2017 – 2020"])).Content;

        var experience = content.Experience.ShouldHaveSingleItem();
        experience.Title.ShouldBe("Testledare");
        experience.Organization.ShouldBe("Kund Ett AB");
        experience.Description.ShouldBe("• Testare på Kund Två AB, 2017 – 2020");
    }

    // P7
    [Fact]
    public void Segment_DashBulletedEducationLines_ReadTheFirstWithoutItsMark_AndKeepTheSecondInItsRawText()
    {
        var content = _sut.Segment(Cv(false, "Utbildning",
            ["- Kandidatexamen, Exempeluniversitetet 2015 – 2018", "- Gymnasieexamen, Exempelgymnasiet 2012 – 2015"])).Content;

        var education = content.Education.ShouldHaveSingleItem();
        education.Degree.ShouldBe("Kandidatexamen");
        education.Institution.ShouldBe("Exempeluniversitetet");
        education.RawText.ShouldEndWith("- Gymnasieexamen, Exempelgymnasiet 2012 – 2015");
    }

    // An employer line written as a bullet beside its period is read through its form and its place, and
    // the employer is saved without the bullet.
    [Fact]
    public void Segment_EmployerLineWrittenAsABulletBesideItsPeriod_ReadsTheEmployerWithoutItsMark()
    {
        var experience = _sut.Segment(Cv(false, Experience, ["• Exempel AB, Göteborg", "2020 – 2023"]))
            .Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBeNull();
        experience.Organization.ShouldBe("Exempel AB, Göteborg");
    }

    // P8, through to the saved CV: the title is saved without the bullet.
    [Fact]
    public void ToContentDto_BulletedJobHeaderJoinedByADash_SavesTheTitleWithoutTheBullet()
    {
        var content = _sut.Segment(Cv(false, Experience, ["• Testledare — Kund Ett AB, 2020 – 2023"])).Content;

        var saved = AutoPromoteContentMapper.ToContentDto(content).Experiences.ShouldNotBeNull().ShouldHaveSingleItem();
        saved.Role.ShouldBe("Testledare");
        saved.Company.ShouldBe("Kund Ett AB");
    }

    // ── What may be an entry's organisation line (addendum to Routing, round 1) ────

    // The vocabularies alone never admit a list item: a bullet naming a company is no employer line.
    [Fact]
    public void AutoPromoteGate_DatedRoleOverABulletNamingACompany_ReadsNoEmployerAndIsBlocked()
    {
        var cv = Cv(false, Experience, ["Projektledare 2019 – 2021", "• Ansvarade för leveranser till Exempel AB"]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Organization.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // The three-line reading asks the same: a bullet naming a company is no employer line above its dates.
    [Fact]
    public void AutoPromoteGate_RoleOverABulletNamingACompanyOverItsDates_ReadsNoEmployerAndIsBlocked()
    {
        var cv = Cv(false, Experience, ["Projektledare", "• Ansvarade för leveranser till Exempel AB", "2019 – 2021"]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Organization.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // Nor a line over the header cap, even with no closing mark.
    [Fact]
    public void AutoPromoteGate_RoleOverALineOverTheHeaderCapNamingACompany_ReadsNoEmployerAndIsBlocked()
    {
        const string line =
            "Ansvarade för leveranser, inköp och avtal med underleverantörer i hela Norden under flera år för kunder hos Exempel Logistik AB";
        line.Length.ShouldBeGreaterThan(120);
        var cv = Cv(false, Experience, ["Projektledare", line, "2019 – 2021"]);
        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldHaveSingleItem().Organization.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    // Addendum 2 to Routing, round 1 (senior-cto-advisor 2026-11-30): a sentence above the dates is no
    // employer or school, so its date below no longer admits it.
    [Fact]
    public void AutoPromoteGate_RoleOverASentenceOverItsDates_ReadsNoEmployerAndIsBlocked()
    {
        var cv = Cv(false, Experience, ["Frilansare", "Byggde webbplatser åt småföretag.", "2019 – 2021"]);
        var result = _sut.Segment(cv);

        var experience = result.Content.Experience.ShouldHaveSingleItem();
        experience.Organization.ShouldBeNull();
        experience.Description.ShouldBe("Byggde webbplatser åt småföretag.");
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.ExperienceCompanyRequired");
    }

    [Fact]
    public void AutoPromoteGate_DegreeOverASentenceOverItsDates_ReadsNoSchoolAndIsBlocked()
    {
        var cv = Cv(false, "Utbildning", ["Kandidatexamen i datavetenskap", "Läste mest på distans.", "2015 – 2018"]);
        var result = _sut.Segment(cv);

        result.Content.Education.ShouldHaveSingleItem().Institution.ShouldBeNull();
        Gate(cv, result).ShouldBeOfType<AutoPromoteGateVerdict.Blocked>().DomainErrorCode
            .ShouldBe("Resume.EducationInstitutionRequired");
    }

    // ── Free sections keep their own rule ──────────────────────────────────────────

    [Fact]
    public void Segment_FreeSectionRunsWithAProseRun_KeepOneEntryPerRun()
    {
        var content = _sut.Segment(Cv(true, "Projekt",
            ["Kassasystem", "Byggde ett kassasystem."], ["En kort beskrivning av projekten."])).Content;

        var section = content.Sections.ShouldHaveSingleItem();
        section.Entries.Select(e => e.Title).ShouldBe(["Kassasystem", null]);
        section.Entries[1].Lines.ShouldBe(["En kort beskrivning av projekten."]);
    }

    [Fact]
    public void Segment_FreeSectionIntroAboveOneDatedEntry_IsAnEntryOfItsOwnVerbatim()
    {
        var content = _sut.Segment(Cv(false, "Ideellt engagemang",
            ["Jag har varit aktiv i föreningslivet.", "Ledare — Exempelföreningen", "2018 – 2020", "Ledde träningar."])).Content;

        var section = content.Sections.ShouldHaveSingleItem();
        section.Entries.Count.ShouldBe(2);
        section.Entries[0].Lines.ShouldBe(["Jag har varit aktiv i föreningslivet."]);
        section.Entries[1].Title.ShouldBe("Ledare — Exempelföreningen");
    }
}
