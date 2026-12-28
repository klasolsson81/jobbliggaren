using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Shouldly;
using QuestDocument = QuestPDF.Fluent.Document;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2249 — entry boundaries recovered from each entry's own date when the text carries no blank
// line (PDF text always; a paragraph-spaced DOCX too), and repeated typed sections kept apart.
//
// The fixture mirrors the STRUCTURE of the reported CV — eleven assignments under
// "Arbetslivserfarenhet", then two employer rows under "Anställningar" that state only the
// consultancy and the employment period — with invented people, clients and employers throughout.
// The reported files are personal data and are not part of this repository.
[Xunit.Collection("QuestPdfRendering")]
public class EntryBoundariesSegmentationTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();
    static EntryBoundariesSegmentationTests() =>
        QuestPDF.Settings.License = LicenseType.Community;

    private sealed record Item(string Role, string Organization, string Period, string[] Description);

    private static readonly Item[] Assignments =
    [
        new("Testkoordinator", "Exempelbolaget Ett AB", "07/2021 – 12/2021",
            ["Skrev testfall för ett påhittat bokningssystem.",
             "Sammanställde testrapporter för en fiktiv beställare.",
             "Teknik och arbetssätt: Exempelverktyg A, Exempelverktyg B."]),
        new("Mjukvarutestare / Testkoordinator", "Exempelbolaget Två AB", "01/2021 – 06/2021",
            ["Körde regressionstester av en fiktiv e-tjänst.",
             "Automatiserade flöden i ett påhittat formulär.",
             "Teknik och arbetssätt: Exempelverktyg C, Exempelverktyg D."]),
        new("Kvalitetsingenjör", "Exempelbolaget Tre AB", "07/2020 – 12/2020",
            ["Byggde upp en teststrategi för ett påhittat projekt.",
             "Teknik och arbetssätt: Exempelverktyg E, Exempelverktyg F."]),
        new("Testkoordinator / Agil coach", "Exempelbolaget Fyra AB", "01/2020 – 06/2020",
            ["Ledde testarbetet för en påhittad webbplats,",
             "som togs i drift i maj 2020 efter systemtester.",
             "Teknik och arbetssätt: Exempelverktyg G, Exempelverktyg H."]),
        new("Testkoordinator", "Exempelbolaget Fem AB", "07/2019 – 12/2019",
            ["Granskade krav för en fiktiv informationstjänst.",
             "Teknik och arbetssätt: Exempelverktyg I, Exempelverktyg J."]),
        new("Testkoordinator / Kvalitetsingenjör", "Exempelbolaget Sex AB", "01/2019 – 06/2019",
            ["Satte upp nattliga körningar mot en påhittad söktjänst.",
             "Teknik och arbetssätt: Exempelverktyg K, Exempelverktyg L."]),
        new("Kvalitetsingenjör", "Exempelbolaget Sju AB", "07/2018 – 12/2018",
            ["Testade behörigheter i ett fiktivt ordersystem.",
             "Teknik och arbetssätt: Exempelverktyg M, Exempelverktyg N."]),
        new("Senior mjukvarutestare", "Exempelbolaget Åtta AB", "01/2018 – 06/2018",
            ["Samordnade dagliga kontroller i ett påhittat team.",
             "Deltog i releaser under 2016 och 2017 på två plattformar.",
             "Teknik och arbetssätt: Exempelverktyg O, Exempelverktyg P."]),
        new("Testkoordinator", "Exempelbolaget Nio AB", "07/2017 – 12/2017",
            ["Höll användartester för ett fiktivt spel.",
             "Teknik och arbetssätt: Exempelverktyg Q, Exempelverktyg R."]),
        new("Testkoordinator", "Exempelbolaget Tio AB", "01/2017 – 06/2017",
            ["Samlade synpunkter på en påhittad prototyp.",
             "Teknik och arbetssätt: Exempelverktyg S, Exempelverktyg T."]),
        new("Testassistent", "Exempelbolaget Elva AB", "07/2016 – 12/2016",
            ["Skrev introduktionsmaterial för fiktiva kollegor.",
             "Teknik och arbetssätt: Exempelverktyg U, Exempelverktyg V."]),
    ];

    // The employer rows clarify WHICH consultancy and WHEN; the work itself is described under the
    // assignments, so these deliberately carry a single line (or none) of their own.
    private static readonly Item[] Employments =
    [
        new("Konsult / Testkoordinator", "Exempelkonsult Alfa AB", "01/2019 – 12/2021 (heltid)",
            ["Arbetar med påhittade uppdrag inom kvalitetssäkring."]),
        new("Konsult / Agil coach", "Exempelkonsult Beta AB, Exempelstad", "07/2016 – 12/2018", []),
    ];

    private static IEnumerable<string> ItemLines(Item item) =>
        [$"{item.Role} — {item.Organization}", item.Period, .. item.Description];

    /// <summary>The CV as text. <paramref name="blankBetweenEntries"/> false is what PDF extraction and
    /// a paragraph-spaced DOCX produce: not one blank line anywhere.</summary>
    private static List<string> CvLines(bool blankBetweenEntries)
    {
        var lines = new List<string> { "Anna Andersson", "Testkoordinator", "Profil",
            "Testkoordinator med påhittad erfarenhet av test och kvalitetssäkring.", "Arbetslivserfarenhet" };

        void AddEntries(IEnumerable<Item> items)
        {
            foreach (var item in items)
            {
                if (blankBetweenEntries)
                    lines.Add(string.Empty);
                lines.AddRange(ItemLines(item));
            }

            if (blankBetweenEntries)
                lines.Add(string.Empty);
        }

        AddEntries(Assignments);
        lines.Add("Anställningar");
        AddEntries(Employments);
        lines.AddRange([
            "Utbildning", "Kandidatprogram i exempelvetenskap — Exempeluniversitetet", "2012 – 2015",
            "Certifikat", "• Exempelcertifiering I — Exempelinstitutet, 2016",
            "Språkkunskaper", "Svenska — modersmål", "Engelska — flytande"]);
        return lines;
    }

    private static Item[] Expected => [.. Assignments, .. Employments];

    private static void ShouldMatchEveryItem(IReadOnlyList<ParsedExperience> experiences)
    {
        experiences.Count.ShouldBe(Expected.Length);
        for (var i = 0; i < Expected.Length; i++)
        {
            experiences[i].Title.ShouldBe(Expected[i].Role, $"entry {i}");
            experiences[i].Organization.ShouldBe(Expected[i].Organization, $"entry {i}");
            experiences[i].Period.ShouldNotBeNull($"entry {i}");
            Expected[i].Period.ShouldStartWith(experiences[i].Period!, Case.Sensitive, $"entry {i}");
            experiences[i].RawText.ShouldBe(string.Join('\n', ItemLines(Expected[i])), $"entry {i}");
        }
    }

    // ── The reported shape ──────────────────────────────────────────────────────────

    [Fact]
    public void Segment_AssignmentsAndEmploymentsWithoutBlankLines_YieldOneEntryEach()
    {
        var result = _sut.Segment(string.Join('\n', CvLines(blankBetweenEntries: false)));

        // 11 assignments + 2 employer rows. Before #2249: ONE entry holding all thirteen.
        ShouldMatchEveryItem(result.Content.Experience);
        result.Content.Education.Count.ShouldBe(1);
        result.Content.Languages.ShouldBe(["Svenska — modersmål", "Engelska — flytande"]);
    }

    [Fact]
    public void Segment_SameCvWithBlankLines_YieldsTheSameEntries()
    {
        var result = _sut.Segment(string.Join('\n', CvLines(blankBetweenEntries: true)));

        // Before #2249: twelve — the last assignment fused with the first employer row, because the
        // repeated Experience heading was joined with a single newline.
        ShouldMatchEveryItem(result.Content.Experience);
    }

    [Fact]
    public void Segment_RepeatedExperienceHeadings_KeepTheirBoundaryWhenTheFirstBlockHasNoTrailingBlank()
    {
        const string cv =
            """
            Arbetslivserfarenhet

            Testledare — Kund Ett AB
            2020 – 2021
            Testade betalflöden.

            Anställningar

            Konsult — Konsultbolaget Alfa AB
            2019 – 2022
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[0].RawText.ShouldBe("Testledare — Kund Ett AB\n2020 – 2021\nTestade betalflöden.");
        experiences[1].Organization.ShouldBe("Konsultbolaget Alfa AB");
        experiences[1].Period.ShouldBe("2019 – 2022");
    }

    [Fact]
    public void Segment_EmployerRowsNamingOnlyTheEmployer_StayFused()
    {
        const string cv =
            """
            Anställningar
            Konsultbolaget Alfa AB
            2025 – nuvarande
            Konsultbolaget Beta AB
            2022 – 2025
            Spelbolaget Gamma AB
            2018 – 2022
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        // Accepted and known: a header naming one field is not an anchor, so the run is not cut.
        experiences.Count.ShouldBe(1);
        experiences[0].RawText.ShouldBe(string.Join('\n', cv.ReplaceLineEndings("\n").Split('\n').Skip(1)));
    }

    // ── Counter-examples from the 2026-11-01 review of PR #2250 ─────────────────────

    // M1: a date inside ONE entry's description is not a second entry — in a blank-line CV (where
    // the blank lines stay the only boundary) and in the same CV without them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_DateRowInsideADescription_OpensNoEntry(bool blankBetweenEntries)
    {
        var experiences = _sut.Segment(Cv(blankBetweenEntries, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Certifierad ISTQB Foundation", "2021", "Ansvarade för regressionstester."],
            ["Utvecklare — Beta AB", "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[0].RawText.ShouldBe(
            "Testledare — Acme AB\n2020 – 2023\nCertifierad ISTQB Foundation\n2021\nAnsvarade för regressionstester.");
        experiences[1].Organization.ShouldBe("Beta AB");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_DatedLineWithoutAnEmployerInsideADescription_OpensNoEntry(bool blankBetweenEntries)
    {
        var experiences = _sut.Segment(Cv(blankBetweenEntries, "Arbetslivserfarenhet",
            ["Konsult — Acme AB 2019 – 2024", "Projektledning för molnmigrering 2021 – 2022", "Ansvarade för releaser."],
            ["Utvecklare — Beta AB 2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[0].RawText.ShouldBe(
            "Konsult — Acme AB 2019 – 2024\nProjektledning för molnmigrering 2021 – 2022\nAnsvarade för releaser.");
        experiences[1].Organization.ShouldBe("Beta AB");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_YearRowInsideAnEducationEntry_OpensNoEntry(bool blankBetweenEntries)
    {
        var content = _sut.Segment(Cv(blankBetweenEntries, "Utbildning",
            ["Civilingenjör — Exempeluniversitetet", "2005 – 2010", "Examensarbete inom maskininlärning", "2010"],
            ["Gymnasieexamen — Exempelgymnasiet", "2002 – 2005"])).Content;

        content.Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet"]);

        // A line with a year of its own is written as an education is, so it describes no other (#2358).
        content.Education[0].Description.ShouldBeNull();
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Examensarbete inom maskininlärning", "2010"]);
    }

    // M2: a header that starts in lower case still anchors on a dash, and no later description
    // line becomes a title or an employer.
    [Fact]
    public void Segment_LowercaseInitialHeaders_KeepEveryEntryWhole()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["iOS-utvecklare — Acme AB", "2020 – 2023", "Byggde appar, ansvarade för releaser."],
            ["e-handelsansvarig — Beta AB", "2018 – 2020", "Byggde tjänster, skrev tester."],
            ["Utvecklare — Gamma AB", "2015 – 2018", "Ritade system."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["iOS-utvecklare", "e-handelsansvarig", "Utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta AB", "Gamma AB"]);
    }

    // A lower-case line split only on a comma reads as a wrapped description clause, so it never
    // heads the date row under it.
    [Fact]
    public void Segment_LowercaseCommaLineAboveADateRow_IsNoHeader()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Ledde testarbetet för två system och", "byggde appar, skrev tester", "2018 – 2019"],
            ["Utvecklare — Beta AB", "2015 – 2018", "Ritade system."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        experiences[0].RawText.ShouldEndWith("byggde appar, skrev tester\n2018 – 2019");
    }

    [Fact]
    public void Segment_SubAssignmentInsideAnEntryOfABlankLineSeparatedSection_StaysInThatEntry()
    {
        var experiences = _sut.Segment(Cv(true, "Arbetslivserfarenhet",
            ["Konsult — Acme AB", "2019 – 2024", "Uppdrag i urval.", "Projektledare, Volvo", "2021 – 2022", "Ledde migreringen."],
            ["Utvecklare — Beta AB", "2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[0].RawText.ShouldBe(
            "Konsult — Acme AB\n2019 – 2024\nUppdrag i urval.\nProjektledare, Volvo\n2021 – 2022\nLedde migreringen.");
    }

    // Accepted and known: in a section holding one blank-line-free entry, a sub-assignment that
    // names a role and an employer over a range is shaped exactly like an entry, and is cut.
    [Fact]
    public void Segment_SubAssignmentInsideTheOnlyEntryOfASection_IsCut()
    {
        var experiences = _sut.Segment(Cv(true, "Arbetslivserfarenhet",
            ["Konsult — Acme AB", "2019 – 2024", "Uppdrag i urval.", "Projektledare, Volvo", "2021 – 2022", "Ledde migreringen."]))
            .Content.Experience;

        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Volvo"]);
    }

    // A later entry written in another layout than the first is read in neither when nothing in its
    // lines says which reading holds: "Utvecklare" / "Beta Konsult, Exempelstad" over a range is a
    // two-line header and an intro over a one-line header alike, and a dated two-line header is no
    // layout at all, so no title or organization is read off it.
    [Theory]
    [InlineData("Testledare — Acme AB|2020 – 2023|Testade betalflöden.|Utvecklare|Beta Konsult, Exempelstad|2016 – 2020|Byggde tjänster.")]
    [InlineData("Testledare — Acme AB 2020 – 2023|Testade betalflöden.|Utvecklare|Beta AB, Stockholm 2016 – 2020|Byggde tjänster.")]
    public void Segment_LaterEntryInAnotherLayout_IsNotCut(string entryLines)
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet", entryLines.Split('|'))).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].Organization.ShouldBe("Acme AB");
    }

    // #2353 (senior-cto-advisor D8, rule B): "Beta AB, Stockholm" is an organisation form and a known
    // place, so it is an employer line, and the header-shaped line above it is its role. The reading
    // is unique, so the later two-line entry is cut whatever the first entry's layout.
    [Fact]
    public void Segment_LaterTwoLineEntryWithAnEmployerLine_IsCut()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden."],
            ["Utvecklare", "Beta AB, Stockholm", "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta AB, Stockholm"]);
        experiences.Select(e => e.Period).ShouldBe(["2020 – 2023", "2016 – 2020"]);
    }

    // A dated line whose text before the date ends a sentence is description, never a dated header.
    [Fact]
    public void Segment_DatedSentenceInsideADescription_OpensNoEntry()
    {
        var experiences = _sut.Segment(
            """
            Arbetslivserfarenhet
            Testledare — Acme AB 2020 – 2023
            Testade betalflöden.
            Vikarierade hos Volvo. 2019 – 2020
            Studieuppehåll, resa i Asien. 2018 – 2019
            Utvecklare — Beta AB 2016 – 2018
            Byggde tjänster.
            """).Content.Experience;

        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta AB"]);
    }

    // In a period-first run, a range whose line above is header-shaped reads as that line's date too,
    // so it is not cut.
    [Fact]
    public void Segment_PeriodFirstRunWithALaterHeaderAboveItsRange_IsNotCut()
    {
        var experiences = _sut.Segment(
            """
            Arbetslivserfarenhet
            2020 – 2023
            Testledare — Acme AB
            Testade betalflöden.
            Utvecklare — Beta AB
            2016 – 2020
            Byggde tjänster, skrev tester
            """).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].Organization.ShouldBe("Acme AB");
    }

    // A header whose second field is only a year names no employer: the anchor test and the field
    // split read the line alike, so no entry with an empty organization or institution is cut.
    [Fact]
    public void Segment_HeaderWhoseSecondFieldIsAYear_OpensNoEntry()
    {
        var content = _sut.Segment(
            """
            Arbetslivserfarenhet
            Testledare — Acme AB
            2020 – 2023
            Testade betalflöden.
            Praktikant, 2019
            2019 – 2019
            Utvecklare — Beta AB
            2016 – 2019
            Utbildning
            Civilingenjör — Exempeluniversitetet
            2005 – 2010
            Naturvetenskapsprogrammet, 2005
            2002 – 2005
            """).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta AB"]);
        content.Education.Count.ShouldBe(1);
        content.Education[0].Institution.ShouldBe("Exempeluniversitetet");
    }

    // M3: an unpunctuated line above the first header reads both as an intro and as the role of a
    // two-line header, so the run is not cut; a punctuated intro is unambiguous and is cut.
    [Fact]
    public void Segment_UnpunctuatedIntroAboveAFirstHeaderWithoutAnOrganisationForm_StaysFused()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Konsultuppdrag via Konsultbolaget Alfa"],
            ["Testledare — Kund Ett", "2020 – 2023", "Teknik: Playwright, Azure DevOps"],
            ["Utvecklare — Kund Två", "2018 – 2020", "Teknik: Java, Spring"])).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences.ShouldNotContain(e => e.Title != null && e.Title.StartsWith("Teknik", StringComparison.Ordinal));
    }

    // #2353 (senior-cto-advisor D8, rule A): a header whose second field names an organisation and
    // whose first does not is a role and its employer, so the unpunctuated line above it is no role.
    // The intro is routed, as in the punctuated twin below.
    [Fact]
    public void Segment_UnpunctuatedIntroAboveARoleAndOrganisationHeader_IsRoutedAndTheEntriesAreCut()
    {
        var content = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Konsultuppdrag via Konsultbolaget Alfa AB"],
            ["Testledare — Kund Ett AB", "2020 – 2023", "Teknik: Playwright, Azure DevOps"],
            ["Utvecklare — Kund Två AB", "2018 – 2020", "Teknik: Java, Spring"])).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Sections.Single(s => s.Heading == "Arbetslivserfarenhet").Entries
            .Single().Lines.ShouldBe(["Konsultuppdrag via Konsultbolaget Alfa AB"]);
    }

    [Fact]
    public void Segment_PunctuatedIntroAboveTheFirstHeader_IsRoutedAndTheEntriesAreCut()
    {
        var content = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Konsultuppdrag via Konsultbolaget Alfa AB."],
            ["Testledare — Kund Ett AB", "2020 – 2023", "Teknik: Playwright, Azure DevOps"],
            ["Utvecklare — Kund Två AB", "2018 – 2020", "Teknik: Java, Spring"])).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].RawText.ShouldEndWith("Teknik: Playwright, Azure DevOps");
        content.Sections.Single(s => s.Heading == "Arbetslivserfarenhet").Entries
            .Single().Lines.ShouldBe(["Konsultuppdrag via Konsultbolaget Alfa AB."]);
    }

    // M4: the intro line under the heading becomes no entry, so no company-less entry blocks the
    // whole CV at the auto-promote gate.
    [Fact]
    public void Segment_IntroLineAboveDatedHeaders_IsRoutedAndTheCvStaysPromotable()
    {
        const string cv =
            """
            Alex Example
            alex@example.com
            Experience
            See the attached portfolio for references.
            Example Role One — Example Company One AB 01/2021 - Present
            I tested a fictional booking service.
            Example Role Two — Example Company Two AB 01/2019 - 12/2020
            I ran tests for a fictional web shop.
            Example Role Three — Example Company Three AB 01/2017 - 12/2018
            Tested a fictional release on two platforms.
            """;

        var result = _sut.Segment(cv);

        result.Content.Experience.Select(e => e.Organization)
            .ShouldBe(["Example Company One AB", "Example Company Two AB", "Example Company Three AB"]);
        result.Content.Sections.Single(s => s.Heading == "Experience").Entries
            .Single().Lines.ShouldBe(["See the attached portfolio for references."]);

        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.pdf", "application/pdf", result.DetectedLanguage, result.Content, cv,
            result.Confidence, PersonnummerScanOutcome.None, [], FakeDateTimeProvider.Default).Value;
        AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>();
    }

    // m6: a running page header carrying the person's name, between a role line and its date row,
    // is never read as a header. Accepted and known: that entry stays fused with the one above.
    [Fact]
    public void Segment_RunningHeaderWithTheNameBetweenRoleAndDate_IsNeverAHeader()
    {
        const string cv =
            """
            Anna Andersson
            anna@example.com
            Arbetslivserfarenhet
            Testledare — Kund Ett AB
            2020 – 2023
            Testade betalflöden.
            Utvecklare — Kund Två AB
            Anna Andersson | CV 2026
            2016 – 2020
            Byggde tjänster.
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].Title.ShouldBe("Testledare");
    }

    // Accepted and known (#2346, re-scoped 2026-11-27): "Role" / "Employer, City" reads as a two-line
    // header and as an intro over a one-line header alike unless the vocabularies decide it.
    // "Volvo Cars" carries no
    // organisation form and Torslanda is not a tätort in SCB's 2025 data, so neither rule B nor rule C
    // reads the second, and the run stays one entry.
    [Fact]
    public void Segment_TwoLineHeaderWhoseEmployerLineCarriesACity_StaysFused()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Systemutvecklare", "Acme AB, Göteborg", "2019 – 2024", "Byggde integrationer."],
            ["Backend-utvecklare", "Volvo Cars, Torslanda", "2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].Title.ShouldBe("Systemutvecklare");
        experiences[0].Organization.ShouldBe("Acme AB, Göteborg");
    }

    // #2353 rule C: in a run whose first entry fixed the two-line layout, "Employer, known place" is
    // an organisation line even without an organisation form.
    [Fact]
    public void Segment_TwoLineRunWhoseLaterEmployerLineNamesAKnownPlace_IsCut()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Systemutvecklare", "Acme AB, Göteborg", "2019 – 2024", "Byggde integrationer."],
            ["Backend-utvecklare", "Volvo Cars, Göteborg", "2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Systemutvecklare", "Backend-utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB, Göteborg", "Volvo Cars, Göteborg"]);
    }

    // Rule C admits a comma before the place only: "Volvo Cars — Göteborg" may be a role and a city.
    [Fact]
    public void Segment_TwoLineRunWhoseLaterLowerLineDashesAPlace_StaysFused()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Systemutvecklare", "Acme AB, Göteborg", "2019 – 2024", "Byggde integrationer."],
            ["Backend-utvecklare", "Volvo Cars — Göteborg", "2015 – 2019", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(1);
    }

    // Rule D on a two-line header's upper line, at the first anchor and at a later one: a line
    // indented under the organisation line by more than a space
    // is no role, so no two-line header starts there.
    [Theory]
    [InlineData(1, 72.0, 2)]
    [InlineData(1, 90.0, 1)]
    [InlineData(5, 72.0, 2)]
    [InlineData(5, 90.0, 1)]
    public void Segment_TwoLineHeaderWhoseUpperLineCannotHeadTheRange_IsNotCut(
        int upperLine, double left, int expectedEntries)
    {
        string[] lines =
        [
            "Arbetslivserfarenhet",
            "Systemutvecklare", "Exempel Konsult", "2019 – 2024", "Byggde integrationer.",
            "Backend-utvecklare", "Exempel Data", "2015 – 2019", "Byggde tjänster.",
        ];
        var text = string.Join('\n', lines);
        var margin = new CvLineProvenance(null, 72.0, 3.0);
        var provenance = CvTextProvenance.For(text,
            [.. lines.Select((_, i) => i == upperLine ? new CvLineProvenance(null, left, 3.0) : margin)]);

        _sut.Segment(text, provenance).Content.Experience.Count.ShouldBe(expectedEntries);
    }

    // In a period-first run the line below a date is that date's header, so an employer line never
    // heads the date below it there (rule B), and each period keeps its own employer.
    [Fact]
    public void Segment_PeriodFirstRunOfEmployerLines_CutsAtEachPeriod()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["2020 – 2023", "Acme AB, Göteborg"],
            ["2016 – 2020", "Beta AB, Stockholm", "Byggde tjänster."])).Content.Experience;

        experiences.Select(e => e.Period).ShouldBe(["2020 – 2023", "2016 – 2020"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB, Göteborg", "Beta AB, Stockholm"]);
        experiences.ShouldAllBe(e => e.Title == null);
    }

    // Rule D in a period-first run: an unpunctuated description line indented under the next date is
    // no header for it, so the date starts the next entry.
    [Theory]
    [InlineData(72.0, 1)]
    [InlineData(90.0, 2)]
    public void Segment_PeriodFirstRunWhoseLineAboveADateIsIndented_IsCutAtTheDate(double left, int expectedEntries)
    {
        string[] lines =
        [
            "Arbetslivserfarenhet",
            "2020 – 2023", "Testledare — Acme AB", "Testade betalflöden",
            "2016 – 2020", "Utvecklare — Beta AB", "Byggde tjänster.",
        ];
        var text = string.Join('\n', lines);
        var margin = new CvLineProvenance(null, 72.0, 3.0);
        var provenance = CvTextProvenance.For(text,
            [.. lines.Select((_, i) => i == 3 ? new CvLineProvenance(null, left, 3.0) : margin)]);

        _sut.Segment(text, provenance).Content.Experience.Count.ShouldBe(expectedEntries);
    }

    // A bulleted line is content, never an employer line, even when it names an organisation and a place.
    [Fact]
    public void Segment_BulletNamingAnOrganisationAndAPlaceAboveADate_IsNoHeader()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "• Uppdrag hos Exempel AB, Göteborg", "2021 – 2022",
             "Testade betalflöden."])).Content.Experience;

        experiences.ShouldHaveSingleItem().Organization.ShouldBe("Acme AB");
    }

    // The field reader's "role / organisation line / period" reading holds only for that shape. A date
    // above the organisation line, a first line that names an organisation itself, or a period that is
    // not the third line keeps the reading the entry had.
    [Theory]
    [InlineData("2020 – 2023|Exempel AB|2016 – 2020|Beta AB", null, "Exempel AB")]
    [InlineData("Testare — Acme AB|Beta AB, Stockholm|2020 – 2023|Testade betalflöden.", "Testare", "Acme AB")]
    [InlineData("Utvecklare, backend|Acme AB|Byggde integrationer.|2019 – 2024", "Utvecklare", "backend")]
    public void Segment_EntryOutsideTheRoleOrganisationPeriodShape_ReadsAsBefore(
        string entryLines, string? expectedTitle, string expectedOrganization)
    {
        var experience = _sut.Segment(Cv(false, "Arbetslivserfarenhet", entryLines.Split('|'))).Content.Experience
            .ShouldHaveSingleItem();

        experience.Title.ShouldBe(expectedTitle);
        experience.Organization.ShouldBe(expectedOrganization);
    }

    // Rule A reads a role and its employer. An organisation on both sides is neither, so the
    // unpunctuated line above keeps the run fused.
    [Fact]
    public void Segment_OrganisationOnBothSidesBelowAnUnpunctuatedLine_StaysFused()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Kund Ett AB", "2020 – 2023", "Testade betalflöden"],
            ["Konsultbolaget Alfa AB — Kund Två AB", "2018 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(1);
    }

    // Accepted and known: a dated line above the first anchor is an entry the rule could not read,
    // and it is not filed as free text outside the section.
    [Fact]
    public void Segment_DatedLineAboveTheFirstAnchor_StaysFused()
    {
        var content = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Sommarjobb på Exempelbolaget.", "2014"],
            ["Testledare — Kund Ett AB", "2020 – 2023", "Testade betalflöden."],
            ["Utvecklare — Kund Två AB", "2016 – 2020", "Byggde tjänster."])).Content;

        content.Experience.Count.ShouldBe(1);
        content.Sections.ShouldNotContain(s => s.Heading == "Arbetslivserfarenhet");
    }

    private static string Cv(bool blankBetweenEntries, string heading, params string[][] entries)
    {
        var lines = new List<string> { heading };
        foreach (var entry in entries)
        {
            if (blankBetweenEntries)
                lines.Add(string.Empty);
            lines.AddRange(entry);
        }

        return string.Join('\n', lines);
    }

    // ── What must NOT become an entry ───────────────────────────────────────────────

    [Fact]
    public void Segment_YearsAndRangesInsideDescriptions_CreateNoEntry()
    {
        const string cv =
            """
            Arbetslivserfarenhet
            Testledare — Kund Ett AB
            2020 – 2023
            Webbplatsen lanserades i oktober 2024 efter tester under
            perioden 2021 – 2022
            • Pilotprojekt 2019 – 2020
            Migrerade det gamla systemet från 1998.
            Utvecklare — Kund Två AB
            2016 – 2020
            Byggde tjänster mellan 2017 och 2019.
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        // The lower-case continuation line ending in a range, the bulleted range and the bare years
        // are description; only the two authored date rows open an entry.
        experiences.Count.ShouldBe(2);
        experiences[0].Period.ShouldBe("2020 – 2023");
        experiences[0].RawText.ShouldContain("• Pilotprojekt 2019 – 2020");
        experiences[0].RawText.ShouldContain("Migrerade det gamla systemet från 1998.");
        experiences[1].Organization.ShouldBe("Kund Två AB");
    }

    [Fact]
    public void Segment_SingleDatedEntryWithoutBlankLines_IsUnchanged()
    {
        const string cv =
            """
            Arbetslivserfarenhet
            Systemutvecklare — Acme AB
            2019 – 2024
            Byggde integrationer.
            Ansvarade för releaser.
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].RawText.ShouldBe("Systemutvecklare — Acme AB\n2019 – 2024\nByggde integrationer.\nAnsvarade för releaser.");
    }

    // ── Header heights the document itself fixes ────────────────────────────────────

    [Fact]
    public void Segment_PeriodFirstEntriesWithoutBlankLines_SplitAtEachPeriod()
    {
        const string cv =
            """
            Arbetslivserfarenhet
            2019 – 2024
            Systemutvecklare — Acme AB
            Byggde integrationer.
            2015 – 2019
            Backend-utvecklare — Volvo Cars
            Byggde tjänster.
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Volvo Cars"]);
        experiences.Select(e => e.Period).ShouldBe(["2019 – 2024", "2015 – 2019"]);
    }

    [Fact]
    public void Segment_ThreeLineHeadersWithoutBlankLines_KeepRoleAndEmployerTogether()
    {
        const string cv =
            """
            Arbetslivserfarenhet
            Systemutvecklare
            Acme AB
            2019 – 2024
            Byggde integrationer.
            Backend-utvecklare
            Volvo Cars
            2015 – 2019
            Byggde tjänster.
            """;

        var experiences = _sut.Segment(cv).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Systemutvecklare", "Backend-utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Volvo Cars"]);
    }

    // ── Older English layouts: inline heading, dated header lines ───────────────────

    private const string CompactEnglishCv =
        """
        ALEX EXAMPLE
        Example tagline. Example coach for a fictional team.
        Example summary of a fictional career in software testing.
        Experience: See the attached portfolio for references.
        Example Role One Exampletown, Examplia Example Company One AB 01/2021 - Present
        I tested a fictional booking service.
        Example Role Two Exampleville, Examplia Example Company Two AB 01/2019 - 12/2020
        I ran tests for a fictional web shop during 2019-2020.
        • Automated tests for a fictional e-service, released 2019 - 2020 in two regions.
        Example Role Three Exampletown, Examplia Example Company Three AB 01/2017 - 12/2018
        Tested the 2018 release on two platforms.
        """;

    [Fact]
    public void Segment_ProfileSentenceStartingWithExperienceColon_IsNotAHeading()
    {
        const string cv =
            """
            Profil
            Erfaren testledare med fokus på kvalitet.
            Experience: over 10 years in QA and test management.
            I enjoy coaching teams and improving delivery.
            Utbildning
            Civilingenjör — Exempeluniversitetet
            2005 – 2010
            """;

        var result = _sut.Segment(cv);

        result.Content.Experience.ShouldBeEmpty();
        result.Content.Profile.ShouldNotBeNull();
        result.Content.Profile.ShouldContain("Experience: over 10 years in QA and test management.");
        result.Confidence.Sections.Single(s => s.Kind == ParsedSectionKind.Experience)
            .Level.ShouldBe(SectionConfidenceLevel.NotFound);
    }

    [Fact]
    public void Segment_DatedHeadersWithoutAnyExperienceHeading_InventNoSection()
    {
        var cv = CompactEnglishCv.Replace("Experience: See the attached", "Experience only. See the attached", StringComparison.Ordinal);

        var result = _sut.Segment(cv);

        // The structure is there, the heading is not; the engine does not invent the section.
        result.Content.Experience.ShouldBeEmpty();
    }

    // #2345 (senior-cto-advisor 2026-11-29, C3): the inline heading has three dated entries below it,
    // so it is the Experience heading, and the sentence after its colon is routed verbatim.
    [Fact]
    public void Segment_CompactEnglishCv_ReadsThreeEntriesAndRoutesTheLineAfterTheInlineHeading()
    {
        var content = _sut.Segment(CompactEnglishCv).Content;

        content.Experience.Count.ShouldBe(3);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Experience");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["See the attached portfolio for references."]);
    }

    // ── #2353: organisation identity (senior-cto-advisor D8) ─────────────────────────
    //
    // The test user's CV, rebuilt with an invented person and invented employers: three roles in
    // three layouts, as a browser prints a list with no glyph in the text layer.

    private static readonly string[] TestUserExperience =
    [
        "QA Engineer — Exempelbolaget AB",
        "2021 – 2024",
        "Automated 35 regression tests with Selenium and C#, reducing the regression cycle from two days to four hours",
        "Designed a test strategy for the payment service together with three development teams",
        "Mentored two junior testers",
        "Test Analyst",
        "Fiktiva Konsult AB, Malmö",
        "2018 – 2021",
        "Responsible for manual test cases for an insurance portal used by customers of an insurer",
        "Reported defects in Jira and followed them up with the developers until they were closed",
        "Support Technician — Exempel IT AB",
        "2016 – 2018",
        "Handled 40 support tickets a week for a municipal school network with about 1,200 users",
    ];

    private static string TestUserCv(IEnumerable<string> experience, string terminator) =>
        string.Join('\n', [
            "TESTA TESTSSON", "070-000 00 00 | testa.testsson@example.com | Åkersberga",
            "EXPERIENCE",
            .. experience.Select(l => l.Length > 40 || l.StartsWith("Mentored", StringComparison.Ordinal) ? l + terminator : l),
            "EDUCATION", "BSc Computer Science — Exempeluniversitetet", "2015 – 2018"]);

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    public void Segment_TheTestUsersThreeRoles_AreThreeEntries(string terminator)
    {
        var experiences = _sut.Segment(TestUserCv(TestUserExperience, terminator)).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["QA Engineer", "Test Analyst", "Support Technician"]);
        experiences.Select(e => e.Organization)
            .ShouldBe(["Exempelbolaget AB", "Fiktiva Konsult AB, Malmö", "Exempel IT AB"]);
        experiences.Select(e => e.Period).ShouldBe(["2021 – 2024", "2018 – 2021", "2016 – 2018"]);
        experiences[0].RawText.ShouldEndWith("Mentored two junior testers" + terminator);
    }

    // Rule A on a Swedish CV whose list items are lower-case and unpunctuated.
    [Fact]
    public void Segment_RoleAndOrganisationHeaderBelowAnUnpunctuatedItem_IsCut()
    {
        var experiences = _sut.Segment(Cv(false, "Erfarenhet",
            ["Säljare — Exempelbutiken AB", "2020 – 2024", "kassa", "kundservice", "varuplock och beställningar"],
            ["Lagerarbetare — Fiktiva Lager AB", "2018 – 2020", "Plockade order."])).Content.Experience;

        experiences.Select(e => e.Organization).ShouldBe(["Exempelbutiken AB", "Fiktiva Lager AB"]);
        experiences[0].RawText.ShouldEndWith("varuplock och beställningar");
    }

    // "Role, City" reads as it always has, and "Karlstad" does not end in the word "stad", so the
    // unpunctuated line above it keeps the run fused.
    [Fact]
    public void Segment_RoleAndCityHeaders_ReadAsBefore()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testare, Göteborg", "2020 – 2023", "Testade betalflöden."],
            ["Utvecklare, Halmstad", "2016 – 2020", "Byggde tjänster"],
            ["Supporttekniker, Karlstad", "2014 – 2016", "Svarade på ärenden."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Testare", "Utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Göteborg", "Halmstad"]);
        experiences[1].RawText.ShouldContain("Supporttekniker, Karlstad");
    }

    // A foreign organisation form over a Swedish place is an employer line too.
    [Fact]
    public void Segment_ForeignOrganisationFormAndASwedishPlace_IsAnEmployerLine()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden"],
            ["Utvecklare", "Beta Ltd, Göteborg", "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Select(e => e.Title).ShouldBe(["Testledare", "Utvecklare"]);
        experiences.Select(e => e.Organization).ShouldBe(["Acme AB", "Beta Ltd, Göteborg"]);
    }

    // Accepted and known: a place outside SCB's Swedish data is no known place, so an employer
    // there reads as it did before, with or without an organisation form.
    [Theory]
    [InlineData("Beta Ltd, Reading")]
    [InlineData("Google, Dublin")]
    public void Segment_EmployerLineNamingAPlaceOutsideSweden_StaysFused(string employerLine)
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden"],
            ["Utvecklare", employerLine, "2016 – 2020", "Byggde tjänster."])).Content.Experience;

        experiences.Count.ShouldBe(1);
        experiences[0].Organization.ShouldBe("Acme AB");
    }

    // A role line above an organisation line above the period is read whole, separator and all,
    // whether the run was split or the entry stands alone.
    [Fact]
    public void Segment_TwoLineHeaderWhoseRoleCarriesASeparator_KeepsTheRoleWhole()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Testledare — Acme AB", "2020 – 2023", "Testade betalflöden."],
            ["Test Analyst, QA", "Beta AB, Stockholm", "2016 – 2020", "Byggde tjänster."])).Content.Experience;
        var alone = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Utvecklare, backend", "Acme AB", "2019 – 2024", "Byggde integrationer."])).Content.Experience
            .ShouldHaveSingleItem();
        var commaPlace = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Utvecklare, backend", "Volvo Cars, Göteborg", "2015 – 2019", "Byggde tjänster."])).Content.Experience
            .ShouldHaveSingleItem();

        experiences[1].Title.ShouldBe("Test Analyst, QA");
        experiences[1].Organization.ShouldBe("Beta AB, Stockholm");
        alone.Title.ShouldBe("Utvecklare, backend");
        alone.Organization.ShouldBe("Acme AB");
        commaPlace.Title.ShouldBe("Utvecklare, backend");
        commaPlace.Organization.ShouldBe("Volvo Cars, Göteborg");
    }

    // Point 4 (ii): an employer line with no line above it that can be its role heads the entry
    // alone. The whole line is the organisation and no title is read.
    [Fact]
    public void Segment_EmployerLineWithNoRoleAboveIt_IsCutWithNoTitle()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["QA Engineer — Exempelbolaget AB", "2021 – 2024", "Mentored two junior testers."],
            ["Fiktiva Konsult AB, Malmö", "2018 – 2021", "Reported defects in Jira."])).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[1].Title.ShouldBeNull();
        experiences[1].Organization.ShouldBe("Fiktiva Konsult AB, Malmö");
        experiences[1].Period.ShouldBe("2018 – 2021");
    }

    // "Employer, City" / "Role" / period: the first line is the whole employer, so the line between it and
    // the period is the role (#2420).
    [Fact]
    public void Segment_EmployerLineAboveARoleLine_ReadsBothLinesWhole()
    {
        var experience = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Exempel AB, Göteborg", "Testare", "2020 – 2023", "Testade betalflöden."])).Content.Experience
            .ShouldHaveSingleItem();

        experience.Title.ShouldBe("Testare");
        experience.Organization.ShouldBe("Exempel AB, Göteborg");
        experience.Description.ShouldBe("Testade betalflöden.");
    }

    [Fact]
    public void Segment_ARoleOpeningWithTheWordRegionBesideItsPeriod_ReadsAsARoleAndACity()
    {
        var experience = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Region Manager, Stockholm", "2019 – 2024", "Ledde försäljningen."])).Content.Experience
            .ShouldHaveSingleItem();

        experience.Title.ShouldBe("Region Manager");
        experience.Organization.ShouldBe("Stockholm");
    }

    [Theory]
    [InlineData("Region Skåne, Malmö")]
    [InlineData("Västra Götalandsregionen, Göteborg")]
    public void Segment_ARegionByItsNameBesideItsPeriod_IsAnEmployerLine(string employerLine)
    {
        var experience = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            [employerLine, "2019 – 2024", "Vårdade patienter."])).Content.Experience.ShouldHaveSingleItem();

        experience.Title.ShouldBeNull();
        experience.Organization.ShouldBe(employerLine);
    }

    [Fact]
    public void Segment_FreeSectionRunWithALaterOrganisationLineAboveItsPeriod_IsCut_AndKeepsEveryLine()
    {
        string[] first = ["Ledare", "Exempelföreningen ek. för., Malmö", "2018 – 2020", "Ledde träningar."];
        string[] second = ["Kassör", "Fiktiva Klubben AB, Lund", "2015 – 2018", "Skötte kassan."];

        var section = _sut.Segment(Cv(false, "Ideellt engagemang", first, second)).Content.Sections
            .Single(s => s.Heading == "Ideellt engagemang");

        section.Entries.Select(e => (string[])[.. (e.Title is null ? [] : (string[])[e.Title]), .. e.Lines])
            .ShouldBe([first, second]);
    }

    [Fact]
    public void Segment_DepartmentFirstHeader_ReadsTheDepartmentAsTheRole_AcceptedAndKnown()
    {
        var experience = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Kundtjänst — Exempel AB", "2020 – 2023", "Svarade på frågor."])).Content.Experience
            .ShouldHaveSingleItem();

        experience.Title.ShouldBe("Kundtjänst");
        experience.Organization.ShouldBe("Exempel AB");
    }

    [Fact]
    public void Segment_DatedEmployerLines_AreCutAtEachLine()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["Exempel AB, Göteborg 2016 – 2020", "Byggde tjänster."],
            ["Beta AB, Stockholm 2012 – 2016", "Testade system."])).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences.Select(e => e.Period).ShouldBe(["2016 – 2020", "2012 – 2016"]);
    }

    [Fact]
    public void Segment_EducationHeadedByAnOrganisationLineAlone_HasNoDegree_AndIsSavedAsText()
    {
        var cv = string.Join('\n', "Anna Andersson", "anna@example.com",
            Cv(false, "Arbetslivserfarenhet", ["Testare — Acme AB", "2020 – 2023", "Testade betalflöden."]),
            Cv(false, "Utbildning", ["Exempelskolan AB, Göteborg", "2015 – 2016", "Kurser i ekonomi."]));

        var result = _sut.Segment(cv);

        var education = result.Content.Education.ShouldHaveSingleItem();
        education.Degree.ShouldBeNull();
        education.Institution.ShouldBe("Exempelskolan AB, Göteborg");
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.pdf", "application/pdf", result.DetectedLanguage, result.Content, cv,
            result.Confidence, PersonnummerScanOutcome.None, [], FakeDateTimeProvider.Default).Value;
        var saved = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;
        saved.Educations.ShouldBeEmpty();
        var section = saved.Sections.ShouldHaveSingleItem();
        section.Heading.ShouldBe("Utbildning");
        section.Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Exempelskolan AB, Göteborg", "2015 – 2016", "Kurser i ekonomi."]);
    }

    [Fact]
    public void Segment_EducationDegreeAboveAnOrganisationLine_ReadsBothLinesWhole()
    {
        var education = _sut.Segment(Cv(false, "Utbildning",
            ["Systemutvecklare .NET, distans", "Exempelakademin AB, Göteborg", "2019 – 2021"])).Content.Education
            .ShouldHaveSingleItem();

        education.Degree.ShouldBe("Systemutvecklare .NET, distans");
        education.Institution.ShouldBe("Exempelakademin AB, Göteborg");
    }

    [Fact]
    public void Segment_EducationRunWithALaterOrganisationLineAboveItsPeriod_IsCut()
    {
        var educations = _sut.Segment(Cv(false, "Utbildning",
            ["Systemutvecklare .NET", "Exempelakademin AB, Göteborg", "2019 – 2021", "Läste C# och SQL."],
            ["Ekonomiprogrammet", "Exempelgymnasiet AB, Malmö", "2014 – 2017"])).Content.Education;

        educations.Select(e => e.Degree).ShouldBe(["Systemutvecklare .NET", "Ekonomiprogrammet"]);
        educations.Select(e => e.Institution).ShouldBe(["Exempelakademin AB, Göteborg", "Exempelgymnasiet AB, Malmö"]);
    }

    // Accepted and known (senior-cto-advisor 2026-11-27, point 2): with no geometry, as in a DOCX, an
    // unmarked and unpunctuated last item directly above a role-less employer line is read as that
    // job's role. From PDF bytes the item's indent or glyph excludes it (see the bytes tests below).
    [Fact]
    public void Segment_UnmarkedLastItemAboveARolelessEmployerLine_IsReadAsItsRole()
    {
        var experiences = _sut.Segment(Cv(false, "Arbetslivserfarenhet",
            ["QA Engineer — Exempelbolaget AB", "2021 – 2024", "Mentored two junior testers"],
            ["Fiktiva Konsult AB, Malmö", "2018 – 2021", "Reported defects in Jira."])).Content.Experience;

        experiences[1].Title.ShouldBe("Mentored two junior testers");
        experiences[1].Organization.ShouldBe("Fiktiva Konsult AB, Malmö");
    }

    // Rule D from the extractor's geometry: a line joined from a wrap, or one indented under the
    // employer line by more than the employer line's own space width, cannot be its role.
    [Theory]
    [InlineData(12, 72.0, 3.0, null)]
    [InlineData(null, 90.0, 3.0, null)]
    [InlineData(null, 90.0, 20.0, null)]
    [InlineData(null, 75.0, 3.0, "Mentored two junior testers")]
    [InlineData(null, 73.0, 3.0, "Mentored two junior testers")]
    public void Segment_LineAboveARolelessEmployerLine_IsItsRoleOnlyWhenItCanHeadTheRange(
        int? firstSegmentLength, double left, double space, string? expectedTitle)
    {
        string[] lines =
        [
            "Arbetslivserfarenhet",
            "QA Engineer — Exempelbolaget AB", "2021 – 2024", "Mentored two junior testers",
            "Fiktiva Konsult AB, Malmö", "2018 – 2021", "Reported defects in Jira.",
        ];
        var text = string.Join('\n', lines);
        var margin = new CvLineProvenance(null, 72.0, 3.0);
        var provenance = CvTextProvenance.For(text,
        [
            margin, margin, margin, new CvLineProvenance(firstSegmentLength, left, space), margin, margin, margin,
        ]);

        var experiences = _sut.Segment(text, provenance).Content.Experience;

        experiences.Count.ShouldBe(2);
        experiences[1].Title.ShouldBe(expectedTitle);
        experiences[1].Organization.ShouldBe("Fiktiva Konsult AB, Malmö");
    }

    // The boundary reader asks the same place question as the contact block: a tätort that is no
    // kommun is the CV's location in the contact block and an employer's place in an entry.
    [Fact]
    public void Segment_ATätortIsAPlaceForTheContactBlockAndForAnEmployerLineAlike()
    {
        var content = _sut.Segment(string.Join('\n',
            "Testa Testsson", "testa@example.com | 070-000 00 00 | Hjärup", "",
            "Erfarenhet",
            "Testare — Exempelbolaget AB", "2020 – 2024", "Testade betalflöden",
            "Utvecklare", "Fiktiva Konsult AB, Bunkeflostrand", "2016 – 2020", "Byggde tjänster.")).Content;

        content.Contact.Location.ShouldBe("Hjärup");
        (content.Preamble ?? string.Empty).ShouldNotContain("Hjärup");
        content.Experience.Select(e => e.Organization)
            .ShouldBe(["Exempelbolaget AB", "Fiktiva Konsult AB, Bunkeflostrand"]);
    }

    // ── From real bytes, through the production extractor ─────────────────────────

    [Fact]
    public void ExtractAndSegment_MultiPagePdfWithRunningHeader_YieldsTheSameEntriesAsTheText()
    {
        var lines = CvLines(blankBetweenEntries: false);
        var bytes = QuestDocument.Create(container =>
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(11));
                page.Header().Text("Anna Andersson | CV 2026");
                page.Content().Column(col =>
                {
                    foreach (var line in lines)
                        col.Item().PaddingTop(line.Length < 30 ? 10 : 2).Text(line);
                });
            })).GeneratePdf();

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Pdf, CancellationToken.None);

        extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        var text = extraction.RawText;
        text.Split('\n').ShouldAllBe(l => l.Trim().Length > 0, "PDF text carries no blank line");
        text.Split('\n').Count(l => l.Contains("CV 2026", StringComparison.Ordinal))
            .ShouldBeGreaterThan(1, "the fixture must span pages so the running header lands mid-section");

        var experiences = _sut.Segment(text).Content.Experience;

        experiences.Count.ShouldBe(Expected.Length);
        for (var i = 0; i < Expected.Length; i++)
        {
            experiences[i].Title.ShouldBe(Expected[i].Role, $"entry {i}");
            experiences[i].Organization.ShouldBe(Expected[i].Organization, $"entry {i}");
        }
    }

    // #2353: the test user's CV as a browser prints it — list items indented, with no glyph in the
    // text layer — through the production extractor and its line geometry.
    private static readonly HashSet<string> TestUserHeaders = new(StringComparer.Ordinal)
    {
        "QA Engineer — Exempelbolaget AB", "2021 – 2024", "Test Analyst", "Fiktiva Konsult AB, Malmö",
        "2018 – 2021", "Support Technician — Exempel IT AB", "2016 – 2018",
    };

    private static byte[] RenderTestUserCv(IEnumerable<string> experience, Func<string, bool> indented) =>
        QuestDocument.Create(container =>
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(9));
                page.Content().Column(col =>
                {
                    foreach (var line in (string[])["Testa Testsson", "testa@example.com | 070-000 00 00", "Experience"])
                        col.Item().Text(line);
                    foreach (var line in experience)
                        col.Item().PaddingLeft(indented(line) ? 18 : 0).Text(line);
                    foreach (var line in (string[])["Education", "BSc Computer Science — Exempeluniversitetet", "2015 – 2018"])
                        col.Item().Text(line);
                });
            })).GeneratePdf();

    private (IReadOnlyList<ParsedExperience> Experiences, CvExtractionResult Extraction) ExtractAndSegment(byte[] bytes)
    {
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Pdf, CancellationToken.None);
        extraction.Status.ShouldBe(CvExtractionStatus.Extracted);
        return (_sut.Segment(extraction.RawText, extraction.Provenance).Content.Experience, extraction);
    }

    [Fact]
    public void ExtractAndSegment_TheTestUsersThreeRolesFromPdfBytes_AreThreeEntries()
    {
        var (experiences, _) = ExtractAndSegment(
            RenderTestUserCv(TestUserExperience, line => !TestUserHeaders.Contains(line)));

        experiences.Select(e => e.Title).ShouldBe(["QA Engineer", "Test Analyst", "Support Technician"]);
        experiences.Select(e => e.Organization)
            .ShouldBe(["Exempelbolaget AB", "Fiktiva Konsult AB, Malmö", "Exempel IT AB"]);
        experiences.Select(e => e.Period).ShouldBe(["2021 – 2024", "2018 – 2021", "2016 – 2018"]);
    }

    // #2347 (T5′) from bytes: in PDF text an intro above a single dated entry is routed under the
    // heading, and the entry keeps its own fields instead of reading the intro as its title.
    [Fact]
    public void ExtractAndSegment_IntroAboveASingleEntryFromPdfBytes_IsRoutedAndTheEntryKeepsItsFields()
    {
        var bytes = QuestDocument.Create(container =>
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(9));
                page.Content().Column(col =>
                {
                    foreach (var line in (string[])[
                        "Testa Testsson", "testa@example.com | 070-000 00 00", "Erfarenhet",
                        "Jag har arbetat som konsult i tio år.", "Testledare — Kund Ett AB", "2020 – 2023",
                        "Ledde testarbetet.", "Utbildning", "Civilingenjör — Exempeluniversitetet", "2012 – 2017"])
                    {
                        col.Item().Text(line);
                    }
                });
            })).GeneratePdf();
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Pdf, CancellationToken.None);

        var content = _sut.Segment(extraction.RawText, extraction.Provenance).Content;

        var experience = content.Experience.ShouldHaveSingleItem();
        experience.Title.ShouldBe("Testledare");
        experience.Organization.ShouldBe("Kund Ett AB");
        content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines
            .ShouldBe(["Jag har arbetat som konsult i tio år."]);
    }

    // #2345: PDF text carries no blank line, so an inline heading there always follows a line of text.
    [Fact]
    public void ExtractAndSegment_InlineSectionHeadingsFromPdfBytes_ReadTwoJobsAndAnEducation()
    {
        var bytes = QuestDocument.Create(container =>
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(9));
                page.Content().Column(col =>
                {
                    foreach (var line in (string[])[
                        "Testa Testsson", "testa@example.com | 070-000 00 00", "Erfaren testledare med fokus på kvalitet.",
                        "Erfarenhet: Testledare — Kund Ett AB 2020 – 2023", "Ledde testarbetet.",
                        "Testare — Kund Två AB 2017 – 2020", "Skrev testfall.",
                        "Utbildning: Civilingenjör — Exempeluniversitetet 2012 – 2017"])
                    {
                        col.Item().Text(line);
                    }
                });
            })).GeneratePdf();
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Pdf, CancellationToken.None);

        var content = _sut.Segment(extraction.RawText, extraction.Provenance).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
    }

    // The PDF twin of the text residual above (senior-cto-advisor 2026-11-27, point 2): the last item
    // above a role-less employer line is excluded by its indent or by its glyph, so the employer line
    // heads the entry alone, with no title (point 4 (ii)).
    [Theory]
    [InlineData(true, "Mentored two junior testers")]
    [InlineData(false, "• Mentored two junior testers")]
    public void ExtractAndSegment_IndentedOrMarkedItemAboveARolelessEmployerLine_IsNoRole(
        bool indent, string lastItem)
    {
        string[] experience =
        [
            "QA Engineer — Exempelbolaget AB", "2021 – 2024", lastItem,
            "Fiktiva Konsult AB, Malmö", "2018 – 2021", "Reported defects in Jira.",
        ];

        var (experiences, extraction) = ExtractAndSegment(RenderTestUserCv(experience, line => indent && line == lastItem));

        var lines = extraction.RawText.Split('\n');
        var item = Array.FindIndex(lines, l => l.Trim() == lastItem);
        item.ShouldBeGreaterThan(0, "the fixture's last item is one extracted line");
        extraction.Provenance[item].Measured.ShouldBeTrue("the premise: the extractor measured the item's line");
        experiences.Count.ShouldBe(2);
        experiences[1].Title.ShouldBeNull();
        experiences[1].Organization.ShouldBe("Fiktiva Konsult AB, Malmö");
        experiences[1].Period.ShouldBe("2018 – 2021");
    }

    [Fact]
    public void ExtractAndSegment_DocxWithParagraphSpacingInsteadOfEmptyParagraphs_YieldsOneEntryEach()
    {
        var bytes = BuildDocx(CvLines(blankBetweenEntries: false));

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Docx, CancellationToken.None);

        ShouldMatchEveryItem(_sut.Segment(extraction.RawText).Content.Experience);
    }

    [Fact]
    public void ExtractAndSegment_DocxWithEmptyParagraphsBetweenEntries_YieldsOneEntryEach()
    {
        var bytes = BuildDocx(CvLines(blankBetweenEntries: true));

        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Docx, CancellationToken.None);

        ShouldMatchEveryItem(_sut.Segment(extraction.RawText).Content.Experience);
    }

    [Fact]
    public void ExtractAndSegment_TwoColumnPdf_KeepsSidebarOutOfEntriesAndEntriesInOrder()
    {
        string[] sidebar =
            ["Kontakt", "anna.andersson@example.com", "070-123 45 67", "Språk", "Svenska", "Engelska"];
        var main = new List<string> { "Arbetslivserfarenhet" };
        foreach (var item in Assignments.Take(4))
            main.AddRange(ItemLines(item));

        var bytes = QuestDocument.Create(container =>
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.DefaultTextStyle(t => t.FontSize(10));
                page.Content().Row(row =>
                {
                    row.ConstantItem(140).Column(col =>
                    {
                        foreach (var line in sidebar)
                            col.Item().Text(line);
                    });
                    row.RelativeItem().PaddingLeft(12).Column(col =>
                    {
                        foreach (var line in main)
                            col.Item().Text(line);
                    });
                });
            })).GeneratePdf();

        var text = PdfPigOpenXmlCvTextExtractor.Extract(bytes, CvFileKind.Pdf, CancellationToken.None).RawText;
        var experiences = _sut.Segment(text).Content.Experience;

        experiences.Select(e => e.Organization).ShouldBe(Assignments.Take(4).Select(a => a.Organization));
        foreach (var experience in experiences)
        {
            foreach (var sidebarLine in sidebar)
                experience.RawText.ShouldNotContain(sidebarLine);
        }
    }

    private static byte[] BuildDocx(IEnumerable<string> lines)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var mainPart = document.AddMainDocumentPart();
            var paragraphs = lines.Select(text => new Paragraph(
                new ParagraphProperties(new SpacingBetweenLines { After = "160" }),
                new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve })));
            mainPart.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(paragraphs));
            mainPart.Document.Save();
        }

        return stream.ToArray();
    }
}
