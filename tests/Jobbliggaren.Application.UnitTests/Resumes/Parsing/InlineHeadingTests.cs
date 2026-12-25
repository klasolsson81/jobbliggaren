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

    // Decision 4 (senior-cto-advisor 2026-11-30, code-reviewer Minor 4): #2249's one-layout limit, which a
    // label now reaches. Split reads later anchors in the first entry's layout, so a job in another header
    // layout fuses into the description above. Its period line is not saved in that description, and it
    // stays in the entry's raw text.
    [Fact]
    public void Segment_LabelUpToAJobInAnotherHeaderLayout_FusesTheJobIntoTheJobAbove_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Ledde testarbetet.", "Uppdrag:", "- Testade en påhittad tjänst.",
            "Systemutvecklare — Acme AB", "2017 – 2020")).Content;

        var job = content.Experience.ShouldHaveSingleItem();
        job.Organization.ShouldBe("Kund Ett AB");
        job.Description.ShouldBe("Ledde testarbetet.\nUppdrag:\n- Testade en påhittad tjänst.\nSystemutvecklare — Acme AB");
        job.RawText.ShouldEndWith("Systemutvecklare — Acme AB\n2017 – 2020");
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

    // Decision 6 (senior-cto-advisor 2026-11-30, dotnet-architect round 1): the detector reads the label's
    // entry with no name, the segmenter refuses a header holding the name, and the label's lines used to
    // become that job's title and employer.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_LabelAboveAJobWhoseHeaderHoldsTheName_IsNeverThatJobsFields(bool jobAbove)
    {
        string[] label = ["Uppdrag:", "Kund Ett", "Konsult — Anna Andersson Konsult AB", "2020 – 2023"];
        string[] body = jobAbove ? ["Erfarenhet", "", "Testledare — Kund Två AB", "2017 – 2020", "", .. label] : ["Erfarenhet", .. label];

        var content = _sut.Segment(string.Join('\n', ["Anna Andersson", "anna.andersson@example.com", "", .. body])).Content;

        var job = content.Experience[^1];
        job.Title.ShouldBe("Konsult");
        job.Organization.ShouldBe("Anna Andersson Konsult AB");
        if (jobAbove)
        {
            content.Experience.Count.ShouldBe(2);
            job.Description.ShouldBe("Uppdrag:\nKund Ett");
            content.Sections.ShouldBeEmpty();
        }
        else
        {
            content.Experience.ShouldHaveSingleItem();
            content.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Uppdrag:", "Kund Ett"]);
        }
    }

    // test-writer m4(ii): across generated CVs that carry the person's name in the preamble and in an
    // entry's header line, no line in a label's scope becomes a title, an employer, a degree or a school.
    // Every role, employer and line below a label is used once per CV, so a field that equals a value
    // read from a scope line was read from that line.
    [Fact]
    public void Segment_GeneratedCvsWithTheNameInAHeaderLine_ReadNoFieldFromALabelsScope()
    {
        var random = new Random(2345);
        var labels = 0;
        for (var cv = 0; cv < 600; cv++)
        {
            var lines = GeneratedCv(random);
            var reading = Detect(lines);
            labels += reading.Labels.Count;
            string[] scope = [.. reading.Labels.SelectMany(l => lines[l.Line..l.EndLine]).Select(l => l.Trim()).Where(l => l.Length > 0)];
            string[] fromScope = [.. scope.SelectMany(FieldsReadFrom)];

            var content = _sut.Segment(string.Join('\n', lines)).Content;
            string?[] fields =
            [
                .. content.Experience.SelectMany(e => new[] { e.Title, e.Organization }),
                .. content.Education.SelectMany(e => new[] { e.Degree, e.Institution }),
            ];

            foreach (var field in fields.OfType<string>())
                fromScope.ShouldNotContain(field, string.Join(" | ", lines));
        }

        labels.ShouldBeGreaterThan(120, "the generator produced too few labels");
    }

    private static readonly string[] GeneratedRoles =
        ["Testledare", "Testare", "Utvecklare", "Konsult", "Projektledare", "Analytiker", "Arkitekt", "Handläggare"];

    private static readonly string[] GeneratedEmployers =
        ["Kund Ett AB", "Kund Två AB", "Exempel AB", "Fiktiva AB", "Påhittade AB", "Testbolaget AB", "Anna Andersson Konsult AB", "Exempelkonsult AB"];

    private static readonly string[] GeneratedLabels = ["Uppdrag:", "Kurser:", "Projekt:", "Referenser:"];

    private static readonly string[] GeneratedLabelLines =
        ["Kund Alfa", "Kund Beta", "Internt projekt Gamma", "- Testade en påhittad tjänst.", "Ett urval av uppdragen.", "Kund Delta, Kund Epsilon", "Kund Zeta", "Kund Eta"];

    private static readonly string[] GeneratedPeriods = ["2020 – 2023", "2017 – 2020", "2015 – 2017", "2012 – 2015"];

    private static string[] GeneratedCv(Random random)
    {
        var roles = new Queue<string>(GeneratedRoles.OrderBy(_ => random.Next()));
        var employers = new Queue<string>(GeneratedEmployers.OrderBy(_ => random.Next()));
        var labelLines = new Queue<string>(GeneratedLabelLines.OrderBy(_ => random.Next()));
        var blanks = random.Next(2) == 0;
        List<string> lines = ["Anna Andersson", "anna.andersson@example.com", "", random.Next(2) == 0 ? "Erfarenhet" : "Utbildning"];

        var entries = random.Next(1, 5);
        for (var entry = 0; entry < entries; entry++)
        {
            if (random.Next(2) == 0)
            {
                if (blanks)
                    lines.Add(string.Empty);
                lines.AddRange(GeneratedLabels.OrderBy(_ => random.Next()).Take(random.Next(1, 3)));
                for (var line = random.Next(0, 3); line > 0 && labelLines.Count > 0; line--)
                    lines.Add(labelLines.Dequeue());
            }

            if (blanks && random.Next(4) > 0)
                lines.Add(string.Empty);

            var (role, employer, period) = (roles.Dequeue(), employers.Dequeue(), GeneratedPeriods[entry]);
            lines.AddRange(random.Next(4) switch
            {
                0 => [$"{role} — {employer}", period],
                1 => [$"{role} — {employer} {period}"],
                2 => [role, employer, period],
                _ => [period, $"{role} — {employer}"],
            });
        }

        return [.. lines];
    }

    private static IEnumerable<string> FieldsReadFrom(string line)
    {
        foreach (var form in new[] { line, CvLineShapes.WithoutLeadMarker(line) })
        {
            foreach (var value in HeaderFieldsReadFrom(form))
            {
                yield return value;
                yield return CvLineShapes.WithoutLeadMarker(value);
            }

            if (CvLineShapes.TryReadEntryFields(form, out var title, out var organization, out _))
            {
                yield return title;
                yield return organization;
                yield return CvLineShapes.WithoutLeadMarker(title);
                yield return CvLineShapes.WithoutLeadMarker(organization);
            }
        }
    }

    private static IEnumerable<string> HeaderFieldsReadFrom(string line)
    {
        yield return line;
        yield return DatePatterns.StripTrailingDate(line).Trim();
        if (CvLineShapes.TryReadHeaderFields(line, out var title, out var organization, out _))
        {
            yield return title;
            yield return organization;
        }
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

    // ── Decision 1 (senior-cto-advisor 2026-11-30): the other entry kind's whole-line heading ────

    // code-reviewer's probes A–C: an intro under "Utbildning:" made the heading a label, and the degrees
    // were saved as jobs (mirrored, the jobs as degrees).
    [Fact]
    public void Detect_ColonEducationHeadingAboveAnIntroInsideExperience_IsTheEducationHeading()
    {
        var reading = Detect("Erfarenhet", JobOne, "Ledde testarbetet.", "Utbildning:", "Mina utbildningar i urval.",
            "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Gymnasieexamen — Exempelgymnasiet 2009 – 2012");

        reading.Headings.Select(h => (h.Line, h.Kind))
            .ShouldBe([(0, ParsedSectionKind.Experience), (3, ParsedSectionKind.Education)]);
        reading.Labels.ShouldBeEmpty();
    }

    [Fact]
    public void Detect_ColonExperienceHeadingAboveAnIntroInsideEducation_IsTheExperienceHeading() =>
        Detect("Utbildning", "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Erfarenhet:",
                "Jag har arbetat som konsult i tio år.", JobOne, JobTwo)
            .Headings.Select(h => (h.Line, h.Kind))
            .ShouldBe([(0, ParsedSectionKind.Education), (2, ParsedSectionKind.Experience)]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Segment_ColonEducationHeadingAboveAnIntroAfterTheJobs_ReadsTheDegreesAsEducation(bool blanks)
    {
        string[] lines = blanks
            ? ["Erfarenhet", "", "Testledare — Kund Ett AB", "2020 – 2023", "", "Utbildning:", "", "Mina utbildningar i urval.", "",
                "Civilingenjör — Exempeluniversitetet", "2012 – 2017", "", "Gymnasieexamen — Exempelgymnasiet", "2009 – 2012"]
            : ["Erfarenhet", JobOne, "Ledde testarbetet.", "Utbildning:", "Mina utbildningar i urval.",
                "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Gymnasieexamen — Exempelgymnasiet 2009 – 2012"];

        var content = _sut.Segment(Cv(lines)).Content;

        content.Experience.ShouldHaveSingleItem().Organization.ShouldBe("Kund Ett AB");
        content.Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet"]);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Utbildning");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Mina utbildningar i urval."]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Segment_ColonExperienceHeadingAboveAnIntroAfterTheDegrees_ReadsTheJobsAsExperience(bool blanks)
    {
        string[] lines = blanks
            ? ["Utbildning", "", "Civilingenjör — Exempeluniversitetet", "2012 – 2017", "", "Erfarenhet:", "",
                "Jag har arbetat som konsult i tio år.", "", "Testledare — Kund Ett AB", "2020 – 2023", "",
                "Testare — Kund Två AB", "2017 – 2020"]
            : ["Utbildning", "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Erfarenhet:",
                "Jag har arbetat som konsult i tio år.", JobOne, JobTwo];

        var content = _sut.Segment(Cv(lines)).Content;

        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        var routed = content.Sections.ShouldHaveSingleItem();
        routed.Heading.ShouldBe("Erfarenhet");
        routed.Entries.ShouldHaveSingleItem().Lines.ShouldBe(["Jag har arbetat som konsult i tio år."]);
    }

    // Decision 1: written on a line of its own as a label inside a job, "Utbildning:" starts the
    // education section, as before this PR, so the job below it is read as a degree.
    [Fact]
    public void Segment_ColonEducationHeadingWrittenAsALabelInsideAJob_StartsTheEducationSection_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Utbildning:", "Intern kurs i testledning.", JobTwo)).Content;

        content.Experience.ShouldHaveSingleItem().Organization.ShouldBe("Kund Ett AB");
        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Kund Två AB");
    }

    // Decision 1: a list heading written with a colon over an intro inside a job stays a label of that job.
    [Fact]
    public void Segment_ColonSkillsHeadingOverAnIntroInsideAJob_FoldsIntoTheJob_AcceptedAndKnown()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Kompetenser:", "Testautomatisering och testledning.", JobTwo)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Kompetenser:\nTestautomatisering och testledning.");
        content.Skills.ShouldBeEmpty();
    }

    // ── Decision 5 (senior-cto-advisor 2026-11-30): an inline heading of the section's own kind ──

    // test-writer m1: the second job used to be a line in the first job's description.
    [Fact]
    public void Detect_InlineHeadingOfTheSameKindWhoseRemainderStartsAnEntry_IsAHeading() =>
        Detect("Erfarenhet", JobOne, "Ledde testarbetet.", "Erfarenhet: " + JobTwo, "Konsult — Kund Tre AB 2015 – 2017")
            .Headings.Select(h => h.Line).ShouldBe([0, 3]);

    [Fact]
    public void Segment_InlineHeadingOfTheSameKindWhoseRemainderStartsAnEntry_ReadsEveryJob()
    {
        var content = _sut.Segment(Cv(
            "Erfarenhet", JobOne, "Ledde testarbetet.", "Erfarenhet: " + JobTwo, "Konsult — Kund Tre AB 2015 – 2017")).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB", "Kund Tre AB"]);
        content.Experience[0].Description.ShouldBe("Ledde testarbetet.");
    }

    [Fact]
    public void Detect_InlineHeadingOfTheSameKindAboveALaterEntry_IsALabel()
    {
        var reading = Detect("Erfarenhet", JobOne, "Erfarenhet: 5 år inom test.", JobTwo);

        reading.Headings.ShouldHaveSingleItem().Line.ShouldBe(0);
        reading.Labels.ShouldBe([new DetectedLabel(2, 3)]);
    }

    [Fact]
    public void Segment_InlineHeadingOfTheSameKindAboveALaterEntry_StaysInTheJobAbove()
    {
        var content = _sut.Segment(Cv("Erfarenhet", JobOne, "Erfarenhet: 5 år inom test.", JobTwo)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Erfarenhet: 5 år inom test.");
    }

    [Fact]
    public void Detect_InlineLabelOfTheSameKindWhoseRemainderEndsInADateRange_IsAHeading_AcceptedAndKnown() =>
        Detect("Erfarenhet", JobOne, "Erfarenhet: Intern kurs — Exempelakademin 2019 – 2020", JobTwo)
            .Headings.Select(h => h.Line).ShouldBe([0, 2]);

    // Addendum to Routing, round 1 (senior-cto-advisor 2026-11-30, form (A)): an inline heading of the
    // same kind written again ends the block that the first one's two-entry count reads (ADR 0195 D4), so
    // a first heading over one job is D2's single entry, with or without a blank line above the second.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Segment_InlineHeadingOverOneJobWrittenAgain_LeavesThatJobInTheTextAbove_AcceptedAndKnown(bool blankAbove)
    {
        string[] lines =
        [
            "Testa Testsson", "Erfaren testledare.", "Erfarenhet: " + JobOne, .. blankAbove ? new[] { "" } : [],
            "Erfarenhet: " + JobTwo, "Konsult — Kund Tre AB 2015 – 2017",
        ];

        var content = _sut.Segment(string.Join('\n', lines)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Två AB", "Kund Tre AB"]);
        (content.Preamble ?? string.Empty).ShouldContain("Erfarenhet: " + JobOne);
    }

    [Fact]
    public void Segment_InlineHeadingOverOneDescribedJobWrittenAgain_LeavesThatJobAndItsLineInTheTextAbove_AcceptedAndKnown()
    {
        var content = _sut.Segment(string.Join('\n', "Testa Testsson", "Erfarenhet: " + JobOne, "Ledde testarbetet.",
            "Erfarenhet: " + JobTwo, "Skrev testfall.", "Konsult — Kund Tre AB 2015 – 2017")).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Två AB", "Kund Tre AB"]);
        (content.Preamble ?? string.Empty).ShouldContain("Erfarenhet: " + JobOne + "\nLedde testarbetet.");
    }

    // test-writer's re-check of round 1, N1: Decision 5 read where D4(b)'s two-entry count would not
    // confirm it, over the last job of the list, and inside Utbildning.
    private static readonly string[] LastJobUnderARepeatedInlineHeading =
    [
        "Testa Testsson", "testa.testsson@example.com", "", "Erfarenhet",
        "Testledare — Kund Ett AB 2020 – 2023", "Ledde testarbetet.", "Erfarenhet: Testare — Kund Två AB 2017 – 2020",
    ];

    private static readonly string[] LastDegreeUnderARepeatedInlineHeading =
    [
        "Testa Testsson", "testa.testsson@example.com", "", "Utbildning",
        "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Utbildning: Gymnasieexamen — Exempelgymnasiet 2009 – 2012",
    ];

    private static readonly string[] TwoDegreesUnderARepeatedInlineHeading =
    [
        "Testa Testsson", "testa.testsson@example.com", "", "Utbildning",
        "Civilingenjör — Exempeluniversitetet 2012 – 2017", "Utbildning: Gymnasieexamen — Exempelgymnasiet 2009 – 2012",
        "Grundskola — Exempelskolan 2000 – 2009",
    ];

    [Fact]
    public void Detect_InlineHeadingOfTheSameKindOverTheLastJob_IsAHeading() =>
        Detect(LastJobUnderARepeatedInlineHeading).Headings.Select(h => h.Line).ShouldBe([3, 6]);

    [Fact]
    public void Segment_InlineHeadingOfTheSameKindOverTheLastJob_ReadsBothJobs()
    {
        var content = _sut.Segment(string.Join('\n', LastJobUnderARepeatedInlineHeading)).Content;

        content.Experience.Select(e => e.Organization).ShouldBe(["Kund Ett AB", "Kund Två AB"]);
        content.Experience[0].Description.ShouldBe("Ledde testarbetet.");
    }

    [Fact]
    public void Segment_InlineHeadingOfTheSameKindOverTheLastDegree_ReadsBothDegrees() =>
        _sut.Segment(string.Join('\n', LastDegreeUnderARepeatedInlineHeading)).Content
            .Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet"]);

    [Fact]
    public void Segment_InlineHeadingOfTheSameKindOverTwoDegrees_ReadsEveryDegree() =>
        _sut.Segment(string.Join('\n', TwoDegreesUnderARepeatedInlineHeading)).Content
            .Education.Select(e => e.Institution).ShouldBe(["Exempeluniversitetet", "Exempelgymnasiet", "Exempelskolan"]);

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

    // ── #2365 PR 2, L1 (lexicon v9) ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Tekniker")]
    [InlineData("Verktyg")]
    [InlineData("Tools")]
    [InlineData("Technologies")]
    [InlineData("Tech stack")]
    public void Detect_FieldLabelWordLeftOutOfLexiconV9_IsNoHeading(string word) =>
        Detect("Erfarenhet", JobOne, word, "C#, SQL", JobTwo)
            .Headings.ShouldHaveSingleItem().Kind.ShouldBe(ParsedSectionKind.Experience);

    // The colon heading after the jobs (ADR 0195, Accepted and known): its block now ends at a
    // heading v9 lists, so the entry below that heading no longer makes it a label of the last job.
    [Fact]
    public void Detect_ColonSkillsHeadingAboveASkillsHeadingAddedInLexiconV9_IsAHeading()
    {
        var reading = Detect(
            "Erfarenhet", JobOne, "Kompetenser:", "C#", "Övriga kunskaper", "Truckkort A — Exempelskolan 2019 – 2020");

        reading.Headings.Select(h => (h.Line, h.Kind)).ShouldBe(
        [
            (0, ParsedSectionKind.Experience), (2, ParsedSectionKind.Skills), (4, ParsedSectionKind.Skills),
        ]);
        reading.Labels.ShouldBeEmpty();
    }
}
