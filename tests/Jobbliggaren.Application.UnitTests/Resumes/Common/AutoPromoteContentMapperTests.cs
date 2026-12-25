using Jobbliggaren.Application.Resumes;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Queries;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Common;

// CV-pivot PR 5a — the bound verbatim projection (CTO-bind 2026-07-17 §1), pinned row by
// row so a single mapping regression fails a single named test. The mapper is a PURE
// projection: no filtering, no synthesis (ADR 0071/CLAUDE.md §5) — the
// buildability gate downstream owns rejection.
public class AutoPromoteContentMapperTests
{
    // The description the segmenter stores for an entry (#2353): EntryDescription.Lines of its block.
    private static ParsedExperience Described(ParsedExperience entry) =>
        entry with { Description = EntryDescription.Text(entry.RawText, entry.Title, entry.Organization) };

    // The mapper's output through the aggregate's own validation, as CreateFromParsed runs it.
    private static (ResumeContent Content, Result<Resume> Created) Promote(ParsedResumeContent parse)
    {
        var content = ResumeContentMapper.ToDomain(AutoPromoteContentMapper.ToContentDto(parse));
        return (content, Resume.CreateFromParsed(
            JobSeekerId.New(), "CV", content, ParsedResumeId.New(), ResumeLanguage.Sv, FakeDateTimeProvider.Default));
    }

    private static ParsedResumeContent FullParse() => new(
        new ParsedContact("Fil Namnsson", "fil@example.com", "070-1234567", "Stockholm"),
        profile: "Erfaren backend-utvecklare.",
        experience:
        [
            Described(new ParsedExperience("Backend-utvecklare", "Beta AB", "2019–2022",
                "Backend-utvecklare, Beta AB\n2019–2022\nByggde betaltjänster.")),
        ],
        education: [new ParsedEducation("KTH", "Civilingenjör", "2013–2018", "raw edu")],
        skills: ["C#", "PostgreSQL"],
        languages: ["Svenska", "Engelska"],
        sections: [new ParsedSection("Projekt", [new ParsedSectionEntry("Kassasystem", ["Byggde kassasystem."])])]);

    // ── PersonalInfo ─────────────────────────────────────────────────────

    [Fact]
    public void ToContentDto_CarriesNoFullName_NeverTheParsedContactName()
    {
        var dto = AutoPromoteContentMapper.ToContentDto(FullParse());

        dto.PersonalInfo.FullName.ShouldBeNull();
    }

    [Fact]
    public void ToContentDto_ContactFieldsCarryOneToOne()
    {
        var dto = AutoPromoteContentMapper.ToContentDto(FullParse());

        dto.PersonalInfo.Email.ShouldBe("fil@example.com");
        dto.PersonalInfo.Phone.ShouldBe("070-1234567");
        dto.PersonalInfo.Location.ShouldBe("Stockholm");
    }

    // ── Summary ──────────────────────────────────────────────────────────

    [Fact]
    public void ToContentDto_SummaryIsTheParsedProfile()
    {
        AutoPromoteContentMapper.ToContentDto(FullParse())
            .Summary.ShouldBe("Erfaren backend-utvecklare.");

        AutoPromoteContentMapper.ToContentDto(
                new ParsedResumeContent(ParsedContact.Empty))
            .Summary.ShouldBeNull(); // no profile → honest null, never invented
    }

    // ── Preamble ─────────────────────────────────────────────────────────

    /// <summary>
    /// #1060 — the IDENTITY projection, and this row is load-bearing in a way the others are
    /// not: `Preamble: null` here compiles, promotes cleanly, passes every gate and every other
    /// test in this file, and silently throws away the whole of the text the gate retirement
    /// exists to save. It was measured to survive before this test was written.
    /// </summary>
    [Fact]
    public void ToContentDto_PreambleCarriesVerbatim_NeverDropped()
    {
        const string preamble = "Erfaren backend-utvecklare med tio år i betalbranschen.";

        AutoPromoteContentMapper.ToContentDto(
                FullParse() with { Preamble = preamble })
            .Preamble.ShouldBe(preamble);
    }

    /// <summary>
    /// And the two mappings that would MINT rather than carry: → Summary claims the text IS the
    /// user's profile (ADR 0109 §1's one absolute prohibition), → Section needs a heading she
    /// never wrote and would render it into a document she sends to employers. The preamble
    /// travels under its own name or not at all.
    /// </summary>
    [Fact]
    public void ToContentDto_PreambleIsNeverFoldedIntoSummaryOrASection()
    {
        const string preamble = "Erfaren backend-utvecklare med tio år i betalbranschen.";

        // A parse with a preamble and NO profile — the exact shape that tempts the fold.
        var dto = AutoPromoteContentMapper.ToContentDto(
            new ParsedResumeContent(ParsedContact.Empty) with { Preamble = preamble });

        dto.Summary.ShouldBeNull();
        (dto.Sections ?? []).ShouldBeEmpty();
        dto.Preamble.ShouldBe(preamble);
    }

    [Fact]
    public void ToContentDto_NoPreamble_MapsToNull_NeverEmptyString()
    {
        // Null means "no region above the first heading" and drives the affordance's ABSENCE;
        // collapsing it to "" would render an empty quote box on every imported CV.
        AutoPromoteContentMapper.ToContentDto(FullParse())
            .Preamble.ShouldBeNull();
    }

    // ── Experience ───────────────────────────────────────────────────────

    [Fact]
    public void ToContentDto_ExperienceMapsOrganizationToCompany_TitleToRole()
    {
        var exp = AutoPromoteContentMapper.ToContentDto(FullParse())
            .Experiences.ShouldHaveSingleItem();

        exp.Company.ShouldBe("Beta AB");
        exp.Role.ShouldBe("Backend-utvecklare");
    }

    [Fact]
    public void ToContentDto_ExperienceDatesAreNull_PeriodRidesRawPeriodVerbatim()
    {
        var exp = AutoPromoteContentMapper.ToContentDto(FullParse())
            .Experiences.ShouldHaveSingleItem();

        exp.StartDate.ShouldBeNull();  // the parse holds no structured dates — honest absence
        exp.EndDate.ShouldBeNull();
        exp.RawPeriod.ShouldBe("2019–2022");
    }

    /// <summary>#2353 (senior-cto-advisor D11): the segmenter's description promotes verbatim. RawText,
    /// the whole entry block with its header lines, is never the canonical description (render
    /// duplication + TextIsDescriptionOnly review corruption; CTO-bind §1).</summary>
    [Fact]
    public void ToContentDto_ExperienceDescription_IsTheSegmentersDescription_NeverTheBlock()
    {
        var exp = AutoPromoteContentMapper.ToContentDto(FullParse())
            .Experiences.ShouldHaveSingleItem();

        exp.Description.ShouldBe("Byggde betaltjänster.");
    }

    /// <summary>A description never moves an entry from Promoted to Blocked; one at the cap promotes
    /// whole.</summary>
    [Theory]
    [InlineData(Experience.DescriptionMaxLength, true)]
    [InlineData(Experience.DescriptionMaxLength + 1, false)]
    public void ToContentDto_DescriptionAtAndOverTheCap(int length, bool promoted)
    {
        var line = "B" + new string('x', length - 1);
        var parse = FullParse() with
        {
            Experience = [Described(new ParsedExperience("Utvecklare", "Beta AB", "2019–2022",
                "Utvecklare — Beta AB\n2019–2022\n" + line))],
        };

        var exp = AutoPromoteContentMapper.ToContentDto(parse).Experiences.ShouldHaveSingleItem();

        exp.Description.ShouldBe(promoted ? line : null);
    }

    // ── Addendum 6 (senior-cto-advisor 2026-11-30): an over-cap description keeps the leading lines
    //    that fit. The lengths are literal numbers, so a change to the Domain's cap turns these red too.

    private static string? ProjectDescription(params string[] lines)
    {
        var parse = FullParse() with
        {
            Experience = [Described(new ParsedExperience("Utvecklare", "Beta AB", "2019–2022",
                "Utvecklare — Beta AB\n2019–2022\n" + string.Join('\n', lines)))],
        };

        return AutoPromoteContentMapper.ToContentDto(parse).Experiences.ShouldHaveSingleItem().Description;
    }

    private static string Line(char letter, int length) => letter + new string('x', length - 2) + ".";

    [Fact]
    public void ToContentDto_DescriptionOfExactly2000Characters_IsKeptWhole()
    {
        string[] lines = [Line('A', 1_000), Line('B', 999)];

        ProjectDescription(lines).ShouldBe(string.Join('\n', lines));
    }

    [Fact]
    public void ToContentDto_DescriptionOf2001Characters_KeepsItsLeadingLineThatFits()
    {
        var first = Line('A', 1_000);

        ProjectDescription(first, Line('B', 1_000)).ShouldBe(first);
    }

    [Fact]
    public void ToContentDto_DescriptionOverTheCap_StopsAtTheFirstLineThatDoesNotFit()
    {
        var first = Line('A', 1_500);

        ProjectDescription(first, Line('B', 600), Line('C', 100)).ShouldBe(first);
    }

    [Fact]
    public void ToContentDto_DescriptionOverTheCap_KeepsEveryLeadingLineThatFits()
    {
        string[] lines = [Line('A', 800), Line('B', 800), Line('C', 600)];

        ProjectDescription(lines).ShouldBe(lines[0] + "\n" + lines[1]);
    }

    [Fact]
    public void ToContentDto_DescriptionWhoseFirstLineIsExactly2000Characters_KeepsThatLine()
    {
        var first = Line('A', 2_000);

        ProjectDescription(first, Line('B', 10)).ShouldBe(first);
    }

    [Fact]
    public void ToContentDto_DescriptionWhoseFirstLineIsOver2000Characters_IsNone() =>
        ProjectDescription(Line('A', 2_001), Line('B', 10)).ShouldBeNull();

    [Fact]
    public void ToContentDto_ShortenedDescription_PassesTheAggregatesValidation()
    {
        var parse = FullParse() with
        {
            Experience = [Described(new ParsedExperience("Utvecklare", "Beta AB", "2019–2022",
                "Utvecklare — Beta AB\n2019–2022\n" + Line('A', 1_999) + "\n" + Line('B', 600)))],
        };

        var (content, created) = Promote(parse);

        created.IsSuccess.ShouldBeTrue();
        content.Experiences.ShouldHaveSingleItem().Description.ShouldBe(Line('A', 1_999));
    }

    [Fact]
    public void ToContentDto_AnEntryWithNoDescriptionLines_PromotesWithNone()
    {
        var parse = FullParse() with
        {
            Experience = [Described(new ParsedExperience("Utvecklare", "Beta AB", "2019–2022",
                "Utvecklare — Beta AB\n2019–2022"))],
        };

        AutoPromoteContentMapper.ToContentDto(parse).Experiences.ShouldHaveSingleItem().Description.ShouldBeNull();
    }

    /// <summary>Pure projection: no truncation (an over-cap period reaches the gate
    /// verbatim) and no filtering (a field-less entry projects empty, the gate rejects).</summary>
    [Fact]
    public void ToContentDto_NeverTruncatesPeriod_NeverDropsEntries()
    {
        var overlong = new string('x', 101);
        var parse = new ParsedResumeContent(
            ParsedContact.Empty,
            experience:
            [
                new ParsedExperience("Utvecklare", "Beta AB", overlong, "raw"),
                new ParsedExperience("Utvecklare", null, null, "raw two"),
                new ParsedExperience(null, null, null, "raw three"),
            ]);

        var dto = AutoPromoteContentMapper.ToContentDto(parse);

        dto.Experiences.Count.ShouldBe(3);
        dto.Experiences[0].RawPeriod.ShouldBe(overlong); // verbatim, 101 chars intact
        dto.Experiences[1].Company.ShouldBe(string.Empty); // absent org → honest empty
        dto.Experiences[1].RawPeriod.ShouldBeNull();
        dto.Experiences[2].Role.ShouldBe(string.Empty);
    }

    // ── Education ────────────────────────────────────────────────────────

    /// <summary>The never-drops/never-truncates guarantee witnessed PER collection block
    /// (test-writer gate): the education block is its own `.Select()` — an accidental
    /// `.Where()`/`.Take()`/truncation edit there would slip past the experience pins.</summary>
    [Fact]
    public void ToContentDto_NeverDropsEducations_NorTruncatesPeriods_NorReorders()
    {
        var overlong = new string('y', 101);
        var parse = new ParsedResumeContent(
            ParsedContact.Empty,
            education:
            [
                new ParsedEducation("KTH", "Civilingenjör", overlong, "raw1"),
                new ParsedEducation("Chalmers", null, "2010–2013", "raw2"),
                new ParsedEducation(null, "Master", null, "raw3"),
            ]);

        var dto = AutoPromoteContentMapper.ToContentDto(parse);

        dto.Educations.Count.ShouldBe(3);
        dto.Educations[0].Institution.ShouldBe("KTH");
        dto.Educations[0].RawPeriod.ShouldBe(overlong); // verbatim, 101 chars intact
        dto.Educations[1].Institution.ShouldBe("Chalmers");
        dto.Educations[1].Degree.ShouldBe(string.Empty); // null → honest empty
        dto.Educations[2].Institution.ShouldBe(string.Empty);
        dto.Educations[2].RawPeriod.ShouldBeNull();
    }

    [Fact]
    public void ToContentDto_EducationMapsInstitutionDegree_NullDates_RawPeriod()
    {
        var edu = AutoPromoteContentMapper.ToContentDto(FullParse())
            .Educations.ShouldHaveSingleItem();

        edu.Institution.ShouldBe("KTH");
        edu.Degree.ShouldBe("Civilingenjör");
        edu.StartDate.ShouldBeNull();
        edu.EndDate.ShouldBeNull();
        edu.RawPeriod.ShouldBe("2013–2018");
    }

    // ── Skills / Languages / SkillGroups ─────────────────────────────────

    [Fact]
    public void ToContentDto_SkillsCarryNamesWithNullYears()
    {
        var dto = AutoPromoteContentMapper.ToContentDto(FullParse());

        dto.Skills.Select(s => s.Name).ShouldBe(["C#", "PostgreSQL"]);
        dto.Skills.ShouldAllBe(s => s.YearsExperience == null); // the parse knows no years
    }

    /// <summary>An imported language's level is unknown, not "basic" — every language maps
    /// to NotStated; the user states a real level later (ADR 0074 OQ3 honesty).</summary>
    [Fact]
    public void ToContentDto_LanguagesMapToNotStated()
    {
        var dto = AutoPromoteContentMapper.ToContentDto(FullParse());

        dto.Languages.ShouldNotBeNull();
        dto.Languages.Select(l => l.Name).ShouldBe(["Svenska", "Engelska"]);
        dto.Languages.ShouldAllBe(l => l.Proficiency == LanguageProficiency.NotStated.Name);
    }

    [Fact]
    public void ToContentDto_SkillGroupsAreEmpty_TheParseHasNoGroupingConcept()
    {
        AutoPromoteContentMapper.ToContentDto(FullParse())
            .SkillGroups.ShouldNotBeNull().ShouldBeEmpty();
    }

    // ── Sections ─────────────────────────────────────────────────────────

    [Fact]
    public void ToContentDto_FreeSectionsMapOneToOne_HeadingAndEntriesVerbatim()
    {
        var dto = AutoPromoteContentMapper.ToContentDto(FullParse());

        var section = dto.Sections.ShouldNotBeNull().ShouldHaveSingleItem();
        section.Heading.ShouldBe("Projekt");
        var entry = section.Entries.ShouldNotBeNull().ShouldHaveSingleItem();
        entry.Title.ShouldBe("Kassasystem");
        entry.Lines.ShouldBe(["Byggde kassasystem."]);
    }

    /// <summary>Multi-section, multi-entry, multi-line order preservation — the sections
    /// block is its own projection and needs its own never-drops witness (test-writer gate).</summary>
    [Fact]
    public void ToContentDto_NeverDropsSections_NorEntries_PreservingOrder()
    {
        var parse = new ParsedResumeContent(
            ParsedContact.Empty,
            sections:
            [
                new ParsedSection("Projekt",
                [
                    new ParsedSectionEntry("Kassasystem", ["Rad 1.", "Rad 2."]),
                    new ParsedSectionEntry("Bokningsmotor", ["Rad A."]),
                ]),
                new ParsedSection("Referenser",
                    [new ParsedSectionEntry(null, ["Lämnas på begäran."])]),
            ]);

        var dto = AutoPromoteContentMapper.ToContentDto(parse);

        dto.Sections.ShouldNotBeNull();
        dto.Sections.Count.ShouldBe(2);
        dto.Sections.Select(s => s.Heading).ShouldBe(["Projekt", "Referenser"]);
        var first = dto.Sections[0].Entries.ShouldNotBeNull();
        first.Count.ShouldBe(2);
        first.Select(e => e.Title).ShouldBe(["Kassasystem", "Bokningsmotor"]);
        first[0].Lines.ShouldBe(["Rad 1.", "Rad 2."]); // multi-line order intact
    }

    [Fact]
    public void ToContentDto_TitleLessSectionEntryCarriesItsLines()
    {
        var parse = new ParsedResumeContent(
            ParsedContact.Empty,
            sections: [new ParsedSection("Referenser", [new ParsedSectionEntry(null, ["Lämnas på begäran."])])]);

        var entry = AutoPromoteContentMapper.ToContentDto(parse)
            .Sections.ShouldNotBeNull().ShouldHaveSingleItem()
            .Entries.ShouldNotBeNull().ShouldHaveSingleItem();

        entry.Title.ShouldBeNull(); // the parser found no title and the mapper invents none
        entry.Lines.ShouldBe(["Lämnas på begäran."]);
    }

    // ── #2348: an over-cap section entry is re-partitioned, never truncated ──────────
    //
    // The lengths are literal numbers on purpose: a change to the Domain's caps turns these red
    // as well as the Domain's own tests.

    private static IReadOnlyList<SectionEntryDto> Project(ParsedSectionEntry entry) =>
        AutoPromoteContentMapper.ToContentDto(new ParsedResumeContent(
                ParsedContact.Empty, sections: [new ParsedSection("Projekt", [entry])]))
            .Sections.ShouldNotBeNull().ShouldHaveSingleItem().Entries.ShouldNotBeNull();

    [Fact]
    public void ToContentDto_SectionEntryLinesOfExactly2000_StayOneEntry()
    {
        var entries = Project(new ParsedSectionEntry("Kassasystem", [new string('a', 1_000), new string('b', 1_000)]));

        entries.ShouldHaveSingleItem().Title.ShouldBe("Kassasystem");
    }

    [Fact]
    public void ToContentDto_SectionEntryLinesOf2001_SplitAtTheLineBoundaryIntoTwo()
    {
        var a = new string('a', 1_000);
        var b = new string('b', 1_001);

        var entries = Project(new ParsedSectionEntry("Kassasystem", [a, b]));

        entries.Count.ShouldBe(2);
        entries[0].Title.ShouldBe("Kassasystem");
        entries[0].Lines.ShouldBe([a]);
        entries[1].Title.ShouldBeNull();
        entries[1].Lines.ShouldBe([b]);
    }

    [Fact]
    public void ToContentDto_SectionEntryLinesOverTheCap_SplitGreedilyInOrder()
    {
        var lines = Enumerable.Range(0, 5).Select(i => new string((char)('a' + i), 600)).ToArray();

        var entries = Project(new ParsedSectionEntry(null, lines));

        entries.Select(e => e.Lines!.Count).ShouldBe([3, 2]);
        entries.SelectMany(e => e.Lines!).ShouldBe(lines);
    }

    [Fact]
    public void ToContentDto_SectionEntryTitleOf200_StaysTheTitle()
    {
        var title = new string('t', 200);

        Project(new ParsedSectionEntry(title, ["Byggde en tjänst."])).ShouldHaveSingleItem().Title.ShouldBe(title);
    }

    [Fact]
    public void ToContentDto_SectionEntryTitleOf201_BecomesTheFirstLineWithNoTitle()
    {
        var title = new string('t', 201);

        var entry = Project(new ParsedSectionEntry(title, ["Byggde en tjänst."])).ShouldHaveSingleItem();

        entry.Title.ShouldBeNull();
        entry.Lines.ShouldBe([title, "Byggde en tjänst."]);
    }

    [Fact]
    public void ToContentDto_SingleSectionLineOver2000_StaysWholeInAnEntryOfItsOwn()
    {
        var big = new string('b', 2_001);

        var entries = Project(new ParsedSectionEntry("Kassasystem", ["Kort rad.", big, "Sista raden."]));

        entries.Select(e => string.Join("|", e.Lines!)).ShouldBe(["Kort rad.", big, "Sista raden."]);
        entries[0].Title.ShouldBe("Kassasystem");
    }

    [Fact]
    public void ToContentDto_RepartitionedSections_PassTheAggregatesValidation()
    {
        var parse = new ParsedResumeContent(
            new ParsedContact(null, "fil@example.com", null, null),
            sections: [new ParsedSection("Projekt", [
                new ParsedSectionEntry(new string('t', 250), Enumerable.Range(0, 9).Select(i => new string('x', 500)).ToArray()),
            ])]);

        var (_, created) = Promote(parse);

        created.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void ToContentDto_SingleSectionLineOver2000_IsRefusedByTheAggregate()
    {
        var parse = new ParsedResumeContent(
            new ParsedContact(null, "fil@example.com", null, null),
            sections: [new ParsedSection("Projekt", [new ParsedSectionEntry(null, [new string('b', 2_001)])])]);

        var (_, created) = Promote(parse);

        created.IsFailure.ShouldBeTrue();
        created.Error.Code.ShouldBe("Resume.SectionEntryTooLong");
    }

    // ── One entry, one projection (#2357) ───────────────────────────────

    // The per-entry projections are the ones ToContentDto applies to every entry, so a caller that
    // asks the Domain about one entry asks about the entry the aggregate will see. Over the cap on
    // purpose: the Description policy is part of what "the same entry" means.
    [Fact]
    public void ToExperienceDto_IsTheEntryToContentDtoProjects()
    {
        var entry = new ParsedExperience("Testledare", "Exempelbolaget AB", "2020 – 2023", "raw",
            string.Join('\n', Enumerable.Range(0, 3).Select(i => new string((char)('a' + i), 900))));
        var parse = new ParsedResumeContent(new ParsedContact(null, null, null, null), experience: [entry]);

        AutoPromoteContentMapper.ToExperienceDto(entry)
            .ShouldBe(AutoPromoteContentMapper.ToContentDto(parse).Experiences.ShouldHaveSingleItem());
    }

    [Fact]
    public void ToEducationDto_IsTheEntryToContentDtoProjects()
    {
        var entry = new ParsedEducation(null, "Kurs: Databaser 7,5 hp", "2019", "raw");
        var parse = new ParsedResumeContent(new ParsedContact(null, null, null, null), education: [entry]);

        AutoPromoteContentMapper.ToEducationDto(entry)
            .ShouldBe(AutoPromoteContentMapper.ToContentDto(parse).Educations.ShouldHaveSingleItem());
    }
}
