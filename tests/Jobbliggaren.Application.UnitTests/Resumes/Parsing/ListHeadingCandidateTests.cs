using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2365 PR 2 (ADR 0195 D8, senior-cto-advisor 2026-12-06): inside Experience and Education, an inline
// Skills or Languages heading with no blank line above it and a decorated one are read by what follows
// them. Every fixture is synthetic.
public class ListHeadingCandidateTests
{
    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private const string JobOne = "Testledare — Kund Ett AB 2020 – 2023";
    private const string JobTwo = "Testare — Kund Två AB 2017 – 2020";
    private const string Degree = "Civilingenjör — Exempeluniversitetet 2012 – 2017";

    private const ParsedSectionKind Experience = ParsedSectionKind.Experience;
    private const ParsedSectionKind Education = ParsedSectionKind.Education;
    private const ParsedSectionKind Skills = ParsedSectionKind.Skills;
    private const ParsedSectionKind Languages = ParsedSectionKind.Languages;

    private static readonly string[] Contact = ["Testa Testsson", "testa.testsson@example.com", ""];

    private static HeadingReading Detect(params string[] lines) => CvHeadingDetector.Detect(lines, Lexicon);

    private static (int Line, ParsedSectionKind? Kind)[] Headings(params string[] lines) =>
        [.. Detect(lines).Headings.Select(h => (h.Line, h.Kind))];

    private static string Cv(params string[] lines) => string.Join('\n', Contact.Concat(lines));

    // ── Row 3: no dated line in the block, so the candidate is the heading ──────────────────

    [Fact]
    public void Detect_InlineSkillsHeadingAfterTheLastJob_IsAHeading()
    {
        var reading = Detect(
            "Erfarenhet", JobOne, "Skrev testfall.", JobTwo, "Ledde testarbetet.", "Kompetenser: C#, SQL, Git", "Utbildning", Degree);

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (5, Skills), (6, Education)]);
        reading.Headings[1].InlineContent.ShouldBe("C#, SQL, Git");
        reading.Labels.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_InlineSkillsHeadingAfterTheLastJob_ReadsTheSkillsAndBothJobs()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Skrev testfall.", JobTwo, "Ledde testarbetet.", "Kompetenser: C#, SQL, Git", "Utbildning", Degree)).Content;

        content.Skills.ShouldBe(["C#", "SQL", "Git"]);
        content.Experience.Select(e => e.Description).ShouldBe(["Skrev testfall.", "Ledde testarbetet."]);
        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
    }

    [Fact]
    public void Segment_InlineSkillsHeadingAfterTheLastDegree_ReadsTheSkills()
    {
        var result = _sut.Segment(Cv("Erfarenhet", JobOne, JobTwo, "Utbildning", Degree, "Kompetenser: C#, SQL, Git"));

        result.Content.Skills.ShouldBe(["C#", "SQL", "Git"]);
        result.Content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        result.Confidence.Sections.Single(s => s.Kind == Skills).Level.ShouldBe(SectionConfidenceLevel.Confident);
    }

    [Fact]
    public void Segment_InlineSkillsHeadingWithOneItemPerLineBelowIt_ReadsEveryItem() =>
        _sut.Segment(Cv("Erfarenhet", JobOne, "Kompetenser: C#", "SQL", "Git")).Content.Skills.ShouldBe(["C#", "SQL", "Git"]);

    [Fact]
    public void Segment_InlineLanguagesHeadingAfterTheLastDegree_ReadsTheLanguages() =>
        _sut.Segment(Cv("Erfarenhet", JobOne, "Utbildning", Degree, "Språk: Svenska, Engelska"))
            .Content.Languages.ShouldBe(["Svenska", "Engelska"]);

    // The heading above is an inline one at a boundary, and its own line is the dated line row 1 reads.
    [Fact]
    public void Detect_InlineSkillsHeadingUnderAnInlineExperienceHeading_IsAHeading() =>
        Headings("Erfarenhet: " + JobOne, "Kompetenser: C#, SQL").ShouldBe([(0, Experience), (1, Skills)]);

    // The same off the document's first line: the range starts at the opener and not at a line above it.
    [Fact]
    public void Detect_ListCandidateUnderAnInlineOpenerAtABoundary_IsReadFromTheOpenersOwnLine()
    {
        string[] undated = ["Profil", "Certifierad testare 2019 – 2020", "", "Erfarenhet: se nedan", "Kompetenser: C#, SQL", JobOne];
        string[] dated = ["Profil", "Certifierad testare 2019 – 2020", "", "Erfarenhet: " + JobOne, "Kompetenser: C#, SQL"];

        Headings(undated).ShouldBe([(0, ParsedSectionKind.Profile), (3, Experience)]);
        Detect(undated).Labels.ShouldBeEmpty();
        Headings(dated).ShouldBe([(0, ParsedSectionKind.Profile), (3, Experience), (4, Skills)]);
    }

    // ── Row 4: an entry starts further down, so the candidate is a label of the entry it sits in ──

    [Fact]
    public void Detect_InlineSkillsHeadingAboveALaterJob_IsALabel()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Theory]
    [InlineData("Använde dem dagligen.")]
    [InlineData("")]
    public void Detect_InlineSkillsHeadingWithALineBetweenItAndTheNextJob_IsALabelUpToThatJob(string between)
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#, SQL", between, JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 4)]);
    }

    [Fact]
    public void Segment_InlineSkillsLabelAboveALaterJob_StaysInTheJobAbove()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo, "Skrev testfall.")).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Kompetenser: C#, SQL");
        content.Skills.ShouldBeEmpty();
    }

    // ── Rows 1, 2 and 5: content, as before ─────────────────────────────────────────────────

    // Row 1: no dated line stands between the heading above and the candidate.
    [Theory]
    [InlineData("Kompetenser: C#, SQL")]
    [InlineData("Språk: flytande svenska och engelska")]
    [InlineData("● KOMPETENSER")]
    public void Detect_ListCandidateDirectlyUnderTheSectionsHeading_IsContent(string line)
    {
        var reading = Detect("Erfarenhet", line, JobOne, JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBeEmpty();
    }

    // Row 2 (dotnet-architect V2): a candidate whose own line is dated is no heading and no label.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Detect_InlineSkillsHeadingWhoseRemainderIsADatedEntry_IsContent(bool jobBelow)
    {
        string[] lines = ["Erfarenhet", JobOne, "Kompetenser: " + JobTwo];
        if (jobBelow)
            lines = [.. lines, "Utvecklare — Kund Tre AB 2014 – 2017"];

        var reading = Detect(lines);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBeEmpty();
    }

    // Row 5: the block holds a dated line and no entry is read in it.
    [Theory]
    [InlineData("Kompetenser: C#, SQL")]
    [InlineData("● KOMPETENSER")]
    public void Detect_ListCandidateAboveADatedLineThatStartsNoEntry_IsContent(string line)
    {
        var reading = Detect("Erfarenhet", JobOne, line, "2019 – 2020");

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBeEmpty();
    }

    // Row 4 reads its block from the line below the candidate, never from the candidate's remainder.
    [Fact]
    public void Detect_InlineSkillsHeadingWhoseRemainderIsAnUndatedHeaderOverAPeriod_IsContent()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: Testare — Kund Två AB", "2017 – 2020", "Ledde testarbetet");

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBeEmpty();
    }

    // ── Row 3's guards (senior-cto-advisor 2026-12-06, point 2) ─────────────────────────────

    // A sentence in the block is a description, not a list.
    [Fact]
    public void Detect_InlineSkillsHeadingOnTheLastJobWithASentenceBelowIt_IsContent()
    {
        var reading = Detect(
            "Erfarenhet", JobOne, JobTwo, "Kompetenser: C#, .NET", "Ledde teamets testarbete.", "Byggde en testrigg",
            "Utbildning", Degree);

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (6, Education)]);
        reading.Labels.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_InlineLanguagesHeadingWhoseRemainderIsASentence_StaysInTheLastJob()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, JobTwo, "Språk: arbetade på svenska och engelska mot kunder.", "Utbildning", Degree)).Content;

        content.Languages.ShouldBeEmpty();
        content.Experience[1].Description.ShouldBe("Språk: arbetade på svenska och engelska mot kunder.");
    }

    // The same label above an earlier job: the CV writes the field per job.
    [Fact]
    public void Detect_InlineSkillsHeadingRepeatedUnderEachJob_IsNoHeadingUnderTheLastJob()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo, "Kompetenser: Selenium");

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Segment_InlineSkillsHeadingRepeatedUnderEachJob_StaysInEachJob()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo, "Kompetenser: Selenium")).Content;

        content.Experience.Select(e => e.Description).ShouldBe(["Kompetenser: C#, SQL", "Kompetenser: Selenium"]);
        content.Skills.ShouldBeEmpty();
    }

    // A colon label or a decorated list line between the jobs starts no section, so it does not hide
    // the same field under the job above.
    [Theory]
    [InlineData("Kompetenser: C#", "Projekt:", "Ett urval av mina projekt.", "Kompetenser: Selenium", 5)]
    [InlineData("Kompetenser: C#", "● SPRÅK", "Svenska", "Kompetenser: Selenium", 5)]
    [InlineData("3. Kompetenser", "Projekt:", "Ett urval av mina projekt.", "3. Kompetenser", 5)]
    public void Detect_ListCandidateRepeatedUnderEachJobWithALabelBetweenTheJobs_IsNoHeadingUnderTheLastJob(
        string underJobOne, string label, string below, string underJobTwo, int labelEnd)
    {
        var reading = Detect("Erfarenhet", JobOne, underJobOne, label, below, JobTwo, underJobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, labelEnd)]);
    }

    [Theory]
    [InlineData("Kurser:", "Ett urval av mina kurser.")]
    [InlineData("● SPRÅK", "Svenska")]
    public void Detect_ListCandidateRepeatedUnderEachDegreeWithALabelBetweenTheDegrees_IsNoHeadingUnderTheLastDegree(
        string label, string below) =>
        Detect("Utbildning", Degree, "Kompetenser: C#", label, below, "Kandidatexamen — Exempelhögskolan 2009 – 2012", "Kompetenser: SQL")
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(Education);

    [Fact]
    public void Segment_InlineSkillsHeadingRepeatedUnderJobsWithAColonLabelBetweenThem_StaysInEachJob()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo, "Uppdrag:", "Byggde en testrigg",
            "Utvecklare — Kund Tre AB 2014 – 2017", "Kompetenser: Selenium", "Utbildning", Degree)).Content;

        content.Experience.Select(e => e.Description).ShouldBe(
            ["Kompetenser: C#, SQL", "Uppdrag:\nByggde en testrigg", "Kompetenser: Selenium"]);
        content.Skills.ShouldBeEmpty();
        content.Education.ShouldHaveSingleItem();
    }

    // The same field written as a whole-line heading with a colon under the job above.
    [Theory]
    [InlineData("Kompetenser:", "C#", "Kompetenser: Selenium")]
    [InlineData("Språk:", "Engelska", "Språk: Tyska")]
    [InlineData("Kompetenser:", "C#", "3. Kompetenser")]
    public void Detect_ListCandidateUnderTheLastJobWithItsHeadingOnAColonLineUnderTheJobAbove_IsNoHeading(
        string colonLine, string item, string underJobTwo)
    {
        var reading = Detect("Erfarenhet", JobOne, colonLine, item, JobTwo, underJobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 4)]);
    }

    [Fact]
    public void Segment_SkillsHeadingOnAColonLineUnderOneJobAndInlineUnderTheNext_StaysInEachJob()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Kompetenser:", "C#", JobTwo, "Kompetenser: Selenium")).Content;

        content.Experience.Select(e => e.Description).ShouldBe(["Kompetenser:\nC#", "Kompetenser: Selenium"]);
        content.Skills.ShouldBeEmpty();
    }

    [Fact]
    public void Detect_InlineSkillsHeadingBelowALanguagesHeadingOnAColonLine_IsAHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Språk:", "Engelska", JobTwo, "Kompetenser: Selenium");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (5, Skills)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 4)]);
    }

    // A whole-line heading without a colon registers and is not counted.
    [Fact]
    public void Detect_InlineSkillsHeadingAfterTheLastJobOfACvThatOpensWithAPlainSkillsHeading_IsAHeading()
    {
        var reading = Detect("Kompetenser", "C#", "Erfarenhet: " + JobOne, JobTwo, "Kompetenser: Selenium");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Skills), (2, Experience), (4, Skills)]);
    }

    [Fact]
    public void Detect_DecoratedSkillsHeadingRepeatedUnderEachJob_IsNoHeadingUnderTheLastJob()
    {
        var reading = Detect("Erfarenhet", JobOne, "3. Kompetenser", "C#, SQL", JobTwo, "3. Kompetenser", "Selenium");

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
    }

    [Fact]
    public void Detect_InlineLanguagesHeadingRepeatedUnderEachJob_IsNoHeadingUnderTheLastJob()
    {
        var reading = Detect("Erfarenhet", JobOne, "Språk: Engelska", JobTwo, "Språk: Tyska");

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    // A label of the other list kind above is no evidence about this one.
    [Fact]
    public void Detect_InlineLanguagesHeadingBelowAnInlineSkillsLabel_IsAHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#", JobTwo, "Språk: Engelska");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (4, Languages)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Detect_InlineSkillsHeadingBelowAnInlineLanguagesLabel_IsAHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Språk: Engelska", JobTwo, "Kompetenser: Selenium");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (4, Skills)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Detect_InlineSkillsHeadingAfterTheEducationOfACvWithTheLabelUnderAJob_IsAHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#, SQL", JobTwo, "Utbildning", Degree, "Kompetenser: C#, SQL, Git");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (4, Education), (6, Skills)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Detect_InlineSkillsHeadingUnderAnInlineEducationHeadingOfACvWithTheLabelUnderAJob_IsAHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Kompetenser: C#", JobTwo, "", "Utbildning: " + Degree, "Kompetenser: C#, SQL");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (5, Education), (6, Skills)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Detect_InlineSkillsHeadingUnderAnInlineExperienceHeadingOfACvWithTheLabelUnderADegree_IsAHeading()
    {
        var reading = Detect(
            "Utbildning", Degree, "Kompetenser: C#", "Kandidatexamen — Exempelhögskolan 2009 – 2012", "",
            "Erfarenhet: " + JobOne, "Kompetenser: C#, SQL");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Education), (5, Experience), (6, Skills)]);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    // ── A decorated heading inside Experience and Education ─────────────────────────────────

    [Theory]
    [InlineData("● KOMPETENSER")]
    [InlineData("● KOMPETENSER:")]
    [InlineData("3. Kompetenser")]
    [InlineData("Kompetenser (urval)")]
    [InlineData("K O M P E T E N S E R")]
    [InlineData("KOMPETENSER / SKILLS")]
    public void Detect_DecoratedSkillsHeadingAfterTheLastJob_IsAHeading(string line)
    {
        var reading = Detect("Erfarenhet", JobOne, JobTwo, line, "C#", "SQL");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe([(0, Experience), (3, Skills)]);
        reading.Headings[1].Matched.ShouldBe("kompetenser");
        reading.Labels.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("● KOMPETENSER")]
    [InlineData("● KOMPETENSER:")]
    public void Detect_DecoratedSkillsHeadingDirectlyAboveAJob_IsALabel(string line)
    {
        var reading = Detect("Erfarenhet", JobOne, line, JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Segment_DecoratedSkillsHeadingAfterTheLastDegree_ReadsTheSkills()
    {
        var result = _sut.Segment(Cv("Erfarenhet", JobOne, "Utbildning", Degree, "● KOMPETENSER", "C#", "SQL"));

        result.Content.Skills.ShouldBe(["C#", "SQL"]);
        result.Content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
    }

    // ── Unchanged (senior-cto-advisor 2026-11-30, "PR 2 — what must not change") ────────────

    // D1's prose gate outside Experience and Education. The line below the heading is dated, so the
    // candidate's rows would read a heading, and only the section it stands in keeps it content.
    [Theory]
    [InlineData("Profil")]
    [InlineData("Intressen")]
    public void Detect_InlineSkillsHeadingWithNoBlankLineAboveOutsideTheEntryKinds_IsNoHeading(string heading) =>
        Detect("Erfarenhet", JobOne, "", heading, "Tillsvidare 2019 – 2020", "Kompetenser: C#, SQL")
            .Headings.Select(h => h.Line).ShouldBe([0, 3]);

    // #815: a free heading is read as a whole line only.
    [Fact]
    public void Detect_InlineFreeHeadingAfterTheLastJob_IsNoHeading() =>
        Detect("Erfarenhet", JobOne, "Projekt: A, B").Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);

    // An existing synonym's reading: the whole-line colon heading is read by D3, whatever its block holds.
    [Fact]
    public void Detect_WholeLineColonSkillsHeadingOnTheLastJobWithASentenceBelowIt_IsAHeadingAsBefore() =>
        Headings("Erfarenhet", JobOne, JobTwo, "Kompetenser:", "C#, .NET", "Ledde teamets testarbete.", "Byggde en testrigg",
                "Utbildning", Degree)
            .ShouldBe([(0, Experience), (3, Skills), (7, Education)]);

    // A list candidate that is no heading ends no block, so a colon label reads as it does without
    // the candidate, above it and below it. "Kompetensx" is the same line with no heading word.
    [Theory]
    [InlineData("Kompetenser: C#, SQL")]
    [InlineData("Kompetensx: C#, SQL")]
    public void Detect_ColonLabelAboveAListCandidate_ReadsAsWithoutIt(string line)
    {
        var reading = Detect("Erfarenhet", JobOne, "Uppdrag:", line, JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(2, 4)]);
    }

    [Theory]
    [InlineData("Kompetenser: C#, SQL", 2)]
    [InlineData("Kompetensx: C#, SQL", 3)]
    public void Detect_ColonLabelBelowAListCandidateThatIsALabel_EndsWhereItDoesWithoutIt(string line, int labelStart)
    {
        var reading = Detect("Erfarenhet", JobOne, line, "Uppdrag:", "- Testade en påhittad bokningstjänst.", JobTwo);

        reading.Headings.ShouldHaveSingleItem().Kind.ShouldBe(Experience);
        reading.Labels.ShouldBe([new DetectedLabel(labelStart, 5)]);
    }

    // ── Accepted and known (ADR 0195), each with the reading measured on 2026-12-06 ─────────

    // D1's gate: once the first line has opened its section, the next inline line stands outside
    // Experience and Education and is content, as it is under a plain "Kompetenser" heading.
    [Fact]
    public void Segment_ConsecutiveInlineListLinesAfterTheLastDegree_ReadTheFirstAsTheHeading_AcceptedAndKnown()
    {
        var skillsFirst = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Utbildning", Degree, "Kompetenser: C#, SQL", "Språk: Svenska, Engelska", "Körkort: B")).Content;
        var languagesFirst = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Utbildning", Degree, "Språk: Svenska, Engelska", "Kompetenser: C#, SQL", "Körkort: B")).Content;

        skillsFirst.Skills.ShouldBe(["C#", "SQL", "Språk: Svenska", "Engelska", "Körkort: B"]);
        skillsFirst.Languages.ShouldBeEmpty();
        languagesFirst.Languages.ShouldBe(["Svenska", "Engelska", "Kompetenser: C#", "SQL", "Körkort: B"]);
        languagesFirst.Skills.ShouldBeEmpty();
    }

    // Row 3's only evidence of an entry is a dated line. With its sentence mark the same block stays
    // in the job (row 3's guard).
    [Fact]
    public void Segment_UndatedAssignmentBelowAnInlineSkillsHeading_BecomesSkillItems_AcceptedAndKnown()
    {
        var withoutAMark = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Kompetenser: C#, SQL", "Konsultuppdrag — Kund Tre AB", "Byggde en testrigg")).Content;
        var withAMark = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Kompetenser: C#, SQL", "Konsultuppdrag — Kund Tre AB", "Byggde en testrigg.")).Content;

        withoutAMark.Skills.ShouldBe(["C#", "SQL", "Konsultuppdrag — Kund Tre AB", "Byggde en testrigg"]);
        withoutAMark.Experience.ShouldHaveSingleItem().Description.ShouldBeNullOrEmpty();
        withAMark.Skills.ShouldBeEmpty();
        withAMark.Experience.ShouldHaveSingleItem().Description
            .ShouldBe("Kompetenser: C#, SQL\nKonsultuppdrag — Kund Tre AB\nByggde en testrigg.");
    }

    // A Skills section after the jobs whose block holds a sentence stays in the last job, as before.
    [Fact]
    public void Segment_InlineSkillsSectionAfterTheJobsWithASentenceInItsBlock_StaysInTheLastJob_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, JobTwo, "Kompetenser: C#, SQL", "Git", "Jag trivs i team.", "Utbildning", Degree)).Content;

        content.Skills.ShouldBeEmpty();
        content.Experience[1].Description.ShouldBe("Kompetenser: C#, SQL\nGit\nJag trivs i team.");
        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
    }

    // A decorated heading and its list in a run of their own between two jobs are a label of the job
    // above. Before #2365 the run was saved as a job titled "KOMPETENSER" at "C#, SQL".
    [Fact]
    public void Segment_DecoratedSkillsHeadingAndItsListBetweenTwoJobs_StayInTheJobAbove_AcceptedAndKnown()
    {
        string[] lines = ["Erfarenhet", JobOne, "", "● KOMPETENSER", "C#, SQL", "", JobTwo];

        Detect(lines).Labels.ShouldBe([new DetectedLabel(3, 6)]);
        var content = _sut.Segment(Cv(lines)).Content;
        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience[0].Description.ShouldBe("● KOMPETENSER\nC#, SQL");
        content.Skills.ShouldBeEmpty();
    }

    // "Språk" is a Languages heading wherever it stands on a line of its own, so the skills below it
    // are read as languages. Lexicon v9 does not change it.
    [Fact]
    public void Segment_SkillsHeadingWithTheSubHeadingSprak_ReadsTheSkillsAsLanguages_AcceptedAndKnown()
    {
        var result = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Utbildning", Degree, "KOMPETENSER", "Språk", "C#, TypeScript, SQL", "Ramverk", ".NET, React",
            "Verktyg", "Git, Docker"));

        result.Content.Skills.ShouldBeEmpty();
        result.Content.Languages.ShouldBe(["C#", "TypeScript", "SQL", "Ramverk", ".NET", "React", "Verktyg", "Git", "Docker"]);
        result.Confidence.Sections.Single(s => s.Kind == Skills).Level.ShouldBe(SectionConfidenceLevel.Degraded);
    }

    // A heading word on a line of its own inside a job ends Experience, as every whole-line synonym
    // does. It is the cost the field-label words are left out of the lexicon for.
    [Theory]
    [InlineData("Kompetenser")]
    [InlineData("Datorkunskaper")]
    public void Segment_SkillsHeadingOnItsOwnLineInsideAJob_EndsExperience_AcceptedAndKnown(string heading)
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, heading, "Excel, Word", JobTwo)).Content;

        content.Experience.ShouldHaveSingleItem().Title.ShouldBe("Testledare");
        content.Skills.ShouldBe(["Excel", "Word", JobTwo]);
    }

    [Theory]
    [InlineData("Tech stack", "Tech stack\nC#, SQL")]
    [InlineData("Verktyg", "Verktyg\nC#, SQL")]
    public void Segment_FieldLabelWordOnItsOwnLineInsideAJob_StaysInTheJob(string label, string description)
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, label, "C#, SQL", JobTwo)).Content;

        content.Experience.Select(e => e.Title).ShouldBe(["Testledare", "Testare"]);
        content.Experience[0].Description.ShouldBe(description);
        content.Skills.ShouldBeEmpty();
    }

    // Row 1 is read from the line forms: the nearest whole-line or at-boundary heading above. Here
    // the section's real opener is the inline line 2, so the candidate is a label where the opener
    // alone would leave it content. The saved CV is the same either way.
    [Fact]
    public void Segment_ListCandidateUnderAnInlineOpenerWithADatedLineAboveIt_IsALabel_AndSavesTheSameCv_AcceptedAndKnown()
    {
        string[] lines = ["Profil", "Certifierad testare 2019 – 2020", "Erfarenhet: se nedan", "Kompetenser: C#, SQL", JobOne, JobTwo];
        string[] neutral = [.. lines.Select(l => l.Replace("Kompetenser:", "Kompetensx:", StringComparison.Ordinal))];

        Detect(lines).Labels.ShouldBe([new DetectedLabel(3, 4)]);
        Detect(neutral).Labels.ShouldBeEmpty();
        Headings(lines).ShouldBe(Headings(neutral));

        var content = _sut.Segment(Cv(lines)).Content;
        var without = _sut.Segment(Cv(neutral)).Content;
        content.Experience.Select(e => (e.Title, e.Organization, e.Period, e.Description))
            .ShouldBe(without.Experience.Select(e => (e.Title, e.Organization, e.Period, e.Description)));
        content.Skills.ShouldBe(without.Skills);
    }

    // One answer for the segmenter and the order analyzer: both read the detector's headings.
    [Fact]
    public void Segment_ReadsTheSectionsTheDetectorReads()
    {
        string[] lines = ["Erfarenhet", JobOne, JobTwo, "Kompetenser: C#, SQL", "Utbildning", Degree, "● SPRÅK", "Svenska"];

        Headings(lines).ShouldBe([(0, Experience), (3, Skills), (4, Education), (6, Languages)]);
        var content = _sut.Segment(Cv(lines)).Content;
        content.Skills.ShouldBe(["C#", "SQL"]);
        content.Languages.ShouldBe(["Svenska"]);
    }
}
