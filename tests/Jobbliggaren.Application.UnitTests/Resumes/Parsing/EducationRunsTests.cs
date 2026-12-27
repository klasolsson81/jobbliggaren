using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

// #2358: an education's detail lines are its description, and a line that itself reads as an education
// is never another's. Each case states degree, school, period and description per education, and what
// stands under the user's own heading. Every CV line is invented.
public class EducationRunsTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private static readonly string[] Civil = ["Civilingenjör", "Exempeluniversitetet", "2012 – 2017"];
    private static readonly string[] Gymnasium = ["Gymnasieexamen", "Exempelgymnasiet", "2009 – 2012"];

    private const string Thesis = "Examensarbete om testautomation.";
    private const string CivilRead = "Civilingenjör|Exempeluniversitetet|2012 – 2017";
    private const string GymnasiumRead = "Gymnasieexamen|Exempelgymnasiet|2009 – 2012";

    private ParsedResumeContent Read(params string[][] runs) =>
        _sut.Segment("Utbildning\n\n" + string.Join("\n\n", runs.Select(run => string.Join('\n', run)))).Content;

    private static string[] Fields(ParsedResumeContent content) =>
        [.. content.Education.Select(e => $"{e.Degree}|{e.Institution}|{e.Period}")];

    private static string?[] Descriptions(ParsedResumeContent content) =>
        [.. content.Education.Select(e => e.Description)];

    // The groups of lines kept under the user's own heading.
    private static string[] Kept(ParsedResumeContent content)
    {
        content.Sections.ShouldAllBe(s => s.Heading == "Utbildning");
        return [.. content.Sections.SelectMany(s => s.Entries).Select(e => string.Join("|", e.Lines))];
    }

    // ── What describes an education ────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Segment_SentenceUnderAnEducationsDate_IsItsDescription(bool blankBetweenEducations)
    {
        var content = blankBetweenEducations
            ? Read([.. Civil, Thesis], Gymnasium)
            : Read([.. Civil, Thesis, .. Gymnasium]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe([Thesis, null]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_ParagraphBelowAnEducation_IsItsDescription()
    {
        var content = Read(Civil, [Thesis], Gymnasium);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe([Thesis, null]);
        content.Education[0].RawText.ShouldBe(string.Join('\n', [.. Civil, Thesis]));
        content.Sections.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("• Inriktning mot statistik och optimering")]
    [InlineData("Inriktning mot statistik, optimering och analys")]
    [InlineData("Kurser: Databaser, Nätverk")]
    public void Segment_DetailLineUnderAnEducation_IsItsDescriptionVerbatim(string line)
    {
        var content = Read([.. Civil, line], Gymnasium);

        Descriptions(content).ShouldBe([line, null]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_LabelledCoursesBelowAnEducation_AreItsDescription()
    {
        var content = Read(
            ["Civilingenjör — Exempeluniversitetet 2012 – 2017"], ["Kurser:", "Databaser, Nätverk"],
            ["Gymnasieexamen — Exempelgymnasiet 2009 – 2012"]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe(["Kurser:\nDatabaser, Nätverk", null]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_EducationWithNoDetailLines_HasNoDescription()
    {
        var content = Read(Civil);

        Fields(content).ShouldBe([CivilRead]);
        Descriptions(content).ShouldBe([null]);
    }

    // ── The line above an education (rule 3) may belong to the one before it ───────

    [Fact]
    public void Segment_SentenceThatOpensALaterEducationsRun_IsNeithersDescription()
    {
        var content = Read(Civil, [Thesis, .. Gymnasium]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe([null, null]);
        Kept(content).ShouldBe([Thesis]);
        content.Education.Select(e => e.RoutedEntriesBefore).ShouldBe([0, 1]);
    }

    [Fact]
    public void Segment_SentenceThatOpensALaterRun_LeavesThatEducationItsOwnParagraph()
    {
        var content = Read(Civil, [Thesis, .. Gymnasium], ["Inriktning mot teknik."]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe([null, "Inriktning mot teknik."]);
        Kept(content).ShouldBe([Thesis]);
    }

    [Theory]
    [InlineData("Jag har läst teknik.")]
    [InlineData("Jag har läst teknik.", "Allt är avslutat.")]
    public void Segment_SentencesAboveAStackedHeader_AreNoDegree(params string[] sentences)
    {
        var content = Read([.. sentences, .. Civil, Thesis]);

        Fields(content).ShouldBe([CivilRead]);
        Descriptions(content).ShouldBe([Thesis]);
        Kept(content).ShouldBe([string.Join("|", sentences)]);
    }

    [Fact]
    public void Segment_AbbreviatedDegreeAboveItsSubjectAndSchool_StaysTheDegree()
    {
        // Every word ends in a full stop, so the line is a degree and no sentence.
        var content = Read(["Fil. kand.", "Historia", "Exempeluniversitetet", "2012 – 2017"]);

        content.Education.ShouldHaveSingleItem().Degree.ShouldBe("Fil. kand.");
        content.Sections.ShouldBeEmpty();
    }

    // ── A line that reads as an education is never another's description ───────────

    [Fact]
    public void Segment_ListItemBelowThatReadsAsAnEducation_IsKeptUnderTheHeading()
    {
        var content = Read(
            ["• Kandidatexamen, Exempeluniversitetet, 2015 – 2018"], ["• Gymnasieexamen, Exempelgymnasiet, 2012"]);

        Descriptions(content).ShouldBe([null]);
        content.Education[0].Degree.ShouldBe("Kandidatexamen");
        Kept(content).ShouldBe(["• Gymnasieexamen, Exempelgymnasiet, 2012"]);
    }

    [Fact]
    public void Segment_ListSetApartByABlankLine_IsKeptUnderTheHeading()
    {
        var content = Read(
            ["Gymnasieexamen — Exempelgymnasiet", "2009 – 2012"], ["• Truckkort A och B", "• HLR-utbildning"]);

        Fields(content).ShouldBe([GymnasiumRead]);
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(["• Truckkort A och B|• HLR-utbildning"]);
    }

    [Fact]
    public void Segment_UndatedDegreeAboveDatedListItems_StaysTheEducationAndKeepsThemOutOfIt()
    {
        var content = Read([
            "Civilingenjör, Exempeluniversitetet", "• Utbytesår, Exempelhögskolan Syd, 2014 – 2015",
            "• Sommarkurs, Exempelhögskolan Nord, 2013 – 2014"]);

        Fields(content).ShouldBe(["Civilingenjör|Exempeluniversitetet|"]);
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe([
            "• Utbytesår, Exempelhögskolan Syd, 2014 – 2015|• Sommarkurs, Exempelhögskolan Nord, 2013 – 2014"]);
    }

    [Fact]
    public void Segment_EducationsDatedWithASingleYearWithoutBlankLines_KeepsTheLaterOneWholeUnderTheHeading()
    {
        var content = Read([
            "Civilingenjör", "Exempeluniversitetet", "2017", Thesis, "Gymnasieexamen", "Exempelgymnasiet", "2012"]);

        content.Education.ShouldHaveSingleItem().Degree.ShouldBe("Civilingenjör");
        Descriptions(content).ShouldBe([Thesis]);
        Kept(content).ShouldBe(["Gymnasieexamen|Exempelgymnasiet|2012"]);
    }

    [Fact]
    public void Segment_ParagraphBelowADetachedEducation_FollowsItUnderTheHeading()
    {
        // The paragraph describes the listed one, not the degree above it.
        var content = Read(
            Civil, ["• Gymnasieexamen, Exempelgymnasiet, 2012"], ["Inriktning mot teknik."]);

        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(["• Gymnasieexamen, Exempelgymnasiet, 2012", "Inriktning mot teknik."]);
    }

    [Fact]
    public void Segment_ListOfSingleYearEducations_ReadsTheFirstAndKeepsTheRestUnderTheHeading()
    {
        // No line is dated by a range, so the section has no entry evidence and reads per run (R3).
        var content = Read([
            "• Kandidatexamen, Exempeluniversitetet, 2015", "• Gymnasieexamen, Exempelgymnasiet, 2012"]);

        content.Education.ShouldHaveSingleItem().Institution.ShouldBe("Exempeluniversitetet");
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(["• Gymnasieexamen, Exempelgymnasiet, 2012"]);
    }

    // ── The line under the header can be the entry's own ───────────────────────────

    [Theory]
    [InlineData("Exempeluniversitetet 2015 – 2018", "Kandidatexamen, Systemvetenskap")]
    [InlineData("Kandidatexamen 2015 – 2018", "Exempeluniversitetet, Göteborg")]
    [InlineData("Gymnasieexamen 2009 – 2012", "Exempelgymnasiet, Göteborg")]
    public void Segment_SchoolAndDegreeOnTwoLines_StayOneEducationWithItsDescription(string first, string second)
    {
        var content = Read([first, second, Thesis]);

        var education = content.Education.ShouldHaveSingleItem();
        education.RawText.ShouldBe(string.Join('\n', first, second, Thesis));
        education.Institution.ShouldNotBeNull();
        education.Description.ShouldBe(Thesis);
        content.Sections.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Kandidatexamen 2015 – 2018", "Gymnasieexamen, Exempelgymnasiet")]
    [InlineData("Kandidatexamen, Exempeluniversitetet 2015 – 2018", "Exempelhögskolan, Magisterexamen")]
    [InlineData("Kandidatexamen, Exempeluniversitetet 2015 – 2018", "Gymnasieexamen, Göteborg")]
    public void Segment_AnotherEducationUnderADatedHeader_IsKeptUnderTheHeading(string first, string second)
    {
        var content = Read([first, second]);

        Descriptions(content).ShouldBe([null]);
        content.Education[0].Degree.ShouldBe("Kandidatexamen");
        Kept(content).ShouldBe([second]);
    }

    // ── A list of dated educations ─────────────────────────────────────────────────

    [Fact]
    public void Segment_ListOfDatedEducations_ReadsEachWithItsOwnDetails()
    {
        var content = Read([
            "Jag har läst teknik.",
            "• Civilingenjör, Exempeluniversitetet, 2012 – 2017", "– Inriktning mot statistik",
            "• Gymnasieexamen, Exempelgymnasiet, 2009 – 2012"]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe(["– Inriktning mot statistik", null]);
        Kept(content).ShouldBe(["Jag har läst teknik."]);
    }

    [Fact]
    public void Segment_SentenceItemBetweenTwoListedEducations_DescribesTheFirst()
    {
        var content = Read([
            "• Civilingenjör, Exempeluniversitetet, 2012 – 2017", "• " + Thesis,
            "• Gymnasieexamen, Exempelgymnasiet, 2009 – 2012"]);

        Fields(content).ShouldBe([CivilRead, GymnasiumRead]);
        Descriptions(content).ShouldBe(["• " + Thesis, null]);
    }

    [Fact]
    public void Segment_ListItemWithAnotherMark_OpensNoEducationAndIsKeptUnderTheHeading()
    {
        var content = Read([
            "• Civilingenjör, Exempeluniversitetet, 2012 – 2017", "- Gymnasieexamen, Exempelgymnasiet, 2009 – 2012"]);

        Fields(content).ShouldBe([CivilRead]);
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(["- Gymnasieexamen, Exempelgymnasiet, 2009 – 2012"]);
    }

    [Theory]
    [InlineData("Civilingenjör")]
    [InlineData("• Civilingenjör")]
    [InlineData("Civilingenjör, 2017")]
    [InlineData("Fil. kand.")]
    public void Segment_ListUnderAnythingButASentence_IsNotSplit(string above)
    {
        var content = Read([
            above, "• Utbytesår, Exempelhögskolan Syd, 2014 – 2015",
            "• Sommarkurs, Exempelhögskolan Nord, 2013 – 2014"]);

        content.Education.ShouldHaveSingleItem().Degree.ShouldBe(above.TrimStart('•', ' ').Split(',')[0]);
    }

    [Fact]
    public void Segment_ListOfDatedItemsUnderAJob_StaysThatJobsDescription()
    {
        var content = _sut.Segment(string.Join('\n',
            "Arbetslivserfarenhet", "• Testledare, Exempel AB, 2020 – 2023", "• Testare, Prov AB, 2017 – 2020")).Content;

        content.Experience.ShouldHaveSingleItem();
    }

    // #2465: the period as a list item or a line of its own. What stands below an item can be the next education's, so
    // it is kept under the heading.
    [Theory]
    [InlineData("• Civilekonom, Exempelskolan", "• 2012 - 2015")]
    [InlineData("- Civilekonom, Exempelskolan", "- 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan", "• 2012 - 2015")]
    [InlineData("• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen")]
    [InlineData("• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen", "• 2009 - 2012")]
    [InlineData("Civilekonom, Exempelskolan", "• 2012 - 2015", "Gymnasieexamen", "Exempelgymnasiet", "• 2009 - 2012")]
    public void Segment_PeriodAsAnItemUnderItsEducation_IsItsPeriodAndNothingElse(params string[] lines)
    {
        var content = Read(lines);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015"]);
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(lines.Length > 2 ? [string.Join("|", lines[2..])] : []);
    }

    [Fact]
    public void Segment_ParagraphBelowAnEducationWithItsPeriodAsAnItem_IsItsDescription()
    {
        var content = Read(["Civilekonom, Exempelskolan", "• 2012 - 2015"], ["Inriktning mot handel."], Gymnasium);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", GymnasiumRead]);
        Descriptions(content).ShouldBe(["Inriktning mot handel.", null]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void Segment_ParagraphBelowTheItemAfterAnEducationsPeriod_IsKeptUnderTheHeading()
    {
        var content = Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen"], ["Inriktning mot handel."]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015"]);
        Descriptions(content).ShouldBe([null]);
        Kept(content).ShouldBe(["• Gymnasieexamen", "Inriktning mot handel."]);
    }

    [Theory]
    [InlineData("• 2012 - 2015", "• 2009 - 2012")]
    [InlineData("2012 - 2015", "2009 - 2012")]
    [InlineData("- 2012 - 2015", "- 2009 - 2012")]
    public void Segment_ListOfEducationsOverTheirPeriods_ReadsEach(string first, string second)
    {
        var content = Read(["• Civilekonom, Exempelskolan", first, "• Gymnasieexamen, Provgymnasiet", second]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", "Gymnasieexamen|Provgymnasiet|2009 - 2012"]);
        Descriptions(content).ShouldBe([null, null]);
        content.Sections.ShouldBeEmpty();
    }

    // The period may be the next one's, or be one of several under a school.
    [Theory]
    [InlineData("Exempeluniversitetet", "• 2012 - 2015", "• Civilekonom", "• 2009 - 2012", "• Ekonom")]
    [InlineData("• Civilekonom, Exempelskolan, 2016", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan (2015-2018)", "• 2012 - 2015")]
    [InlineData("• Civilekonom, Exempelskolan (2015-2018)", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet (2012-2015)", "• 2009 - 2012")]
    [InlineData("• Civilekonom, Exempelskolan 2016", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet 2012", "• 2009 - 2012")]
    [InlineData("Civilekonom, Exempelskolan", "• Utbytesår, Exempelhögskolan", "• 2014 - 2015")]
    [InlineData("Exempeluniversitetet, Göteborg", "• 2012 - 2015", "• Civilekonom", "• 2009 - 2012", "• Ekonom")]
    [InlineData("Exempeluniversitetet, Exempelby", "• 2012 - 2015", "• Civilekonom")]
    [InlineData("Exempel Utbildning AB, Göteborg", "• 2012 - 2015", "• Systemutvecklare")]
    [InlineData("Exempel Utbildning AB, Exempelby", "• 2012 - 2015", "• Systemutvecklare")]
    [InlineData("Exempelskolan, Göteborg", "• 2012 - 2015", "• Civilekonom")]
    [InlineData("• Exempeluniversitetet, Göteborg", "• 2012 - 2015", "• Provuniversitetet, Malmö", "• 2009 - 2012")]
    [InlineData("Civilekonom, Exempelskolan (2015)", "• 2012 - 2015")]
    [InlineData("Kurs i handel, Exempelskolan (2019)", "• 2012 - 2015", "Civilekonom, Provskolan")]
    [InlineData("2015 Civilekonom, Exempelskolan", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan 2015/2018", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan 15-18", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan 06/15", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan (HT12 - VT15)", "• 2012 - 2015")]
    [InlineData("• Civilekonom, Exempelskolan (2015)", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet (2012)", "• 2009 - 2012")]
    [InlineData("Kandidatexamen", "Exempeluniversitetet", "• 2012 - 2015")]
    [InlineData("Exempeluniversitetet", "Kandidatexamen", "• 2012 - 2015")]
    public void Segment_PeriodItemThatNeedNotBeTheEducationsAbove_IsKeptUnderTheHeading(params string[] lines)
    {
        var content = Read(lines);

        content.Education.ShouldHaveSingleItem().Period.ShouldNotBe("2012 - 2015");
        Kept(content).ShouldBe([string.Join("|", lines[(lines[1][0] == '•' ? 1 : 2)..])]);
    }

    [Fact]
    public void Segment_PeriodItemUnderTheDegreeOverItsSchoolAndTown_IsItsPeriod() =>
        Fields(Read(["Kandidatexamen", "Exempeluniversitetet, Göteborg", "• 2012 - 2015"]))
            .ShouldBe(["Kandidatexamen|Exempeluniversitetet, Göteborg|2012 - 2015"]);

    [Fact]
    public void Segment_PeriodItemUnderAnEducationWithItsPeriodAbove_IsKeptUnderTheHeading()
    {
        var content = Read(["2012 - 2015", "Civilekonom, Exempelskolan", "• 2009 - 2012", "Gymnasieexamen, Provgymnasiet"]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015"]);
        Kept(content).ShouldBe(["• 2009 - 2012|Gymnasieexamen, Provgymnasiet"]);
    }

    // What follows the comma opens with a small letter or lists things, so the item starts no education and its period stays
    // with it.
    [Theory]
    [InlineData("• Fristående kurser i ekonomi, statistik och juridik")]
    [InlineData("• Kurser i Excel, Word och PowerPoint")]
    [InlineData("• Kurser i Excel, Word samt PowerPoint")]
    [InlineData("• Kurser i Excel, Word & PowerPoint")]
    public void Segment_ItemOverItsPeriodThatNamesNoSchool_IsKeptWithItUnderTheHeading(string item)
    {
        var content = Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", item, "• 2009 - 2010"]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015"]);
        Kept(content).ShouldBe([$"{item}|• 2009 - 2010"]);
    }

    [Fact]
    public void Segment_ItemOverItsPeriodWithASchoolThatHoldsTheWordAnd_IsAnEducation() =>
        Fields(Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Kandidatexamen, Högskolan för scen och musik", "• 2009 - 2012"]))
            .ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", "Kandidatexamen|Högskolan för scen och musik|2009 - 2012"]);

    // ADR 0194, a known limit: two names with a capital letter have the form of a degree and its school.
    [Fact]
    public void Segment_ItemOverItsPeriodThatNamesTwoSubjects_IsReadAsAnEducation() =>
        Fields(Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Kurser i Excel, Word", "• 2009 - 2010"]))
            .ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", "Kurser i Excel|Word|2009 - 2010"]);

    // ADR 0194, a known limit: no vocabulary knows a school by the ending "-skolan".
    [Fact]
    public void Segment_PeriodItemUnderASchoolNoListKnowsThatHoldsTheWordAnd_IsKeptUnderTheHeading()
    {
        var content = Read(["Ekonom, Exempelskolan för handel och ekonomi", "• 2012 - 2015"]);

        Fields(content).ShouldBe(["Ekonom|Exempelskolan för handel och ekonomi|"]);
        Kept(content).ShouldBe(["• 2012 - 2015"]);
    }

    // ADR 0194, a known limit: neither the school nor the town is in a vocabulary, and the period is the first programme's.
    [Fact]
    public void Segment_PeriodItemUnderASchoolAndATownNoListKnows_GoesToTheSchool()
    {
        var content = Read(["Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012", "• Samhällskunskap"]);

        Fields(content).ShouldBe(["Provgymnasiet|Kista|2012 - 2015"]);
        Kept(content).ShouldBe(["• Naturvetenskap|• 2009 - 2012|• Samhällskunskap"]);
    }

    // #2574: the section is read a second time for the dot, and the entries get their own lines back.
    [Theory]
    [InlineData("• 2012 - 2015")]
    [InlineData(" · 2012 - 2015")]
    public void Segment_PeriodItemBesideAnEducationWithADottedHeader_IsInThePeriodAlone(string item)
    {
        var content = Read(["Kandidatexamen i historia · Exempeluniversitetet", "2015 - 2018"], ["Gymnasieexamen, Exempelgymnasiet", item]);

        Fields(content).ShouldBe(["Kandidatexamen i historia|Exempeluniversitetet|2015 - 2018", "Gymnasieexamen|Exempelgymnasiet|2012 - 2015"]);
        Descriptions(content).ShouldBe([null, null]);
        content.Sections.ShouldBeEmpty();
    }

    // ADR 0194, a known limit: read from the top the lines are a list of educations over their periods. Only the last one
    // shows that the periods may stand above.
    [Fact]
    public void Segment_ListWithPeriodsAboveWhoseFirstEducationHasNone_ReadsThePeriodsAsBelow()
    {
        var content = Read([
            "• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet", "• 2009 - 2012", "• Grundskola, Provskolan"]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", "Gymnasieexamen|Provgymnasiet|2009 - 2012"]);
        Kept(content).ShouldBe(["• Grundskola, Provskolan"]);
    }

    // ── What a saved CV holds ──────────────────────────────────────────────────────

    [Fact]
    public void AutoPromoteGate_EducationWithADescription_SavesItAndPrintsItOnce()
    {
        var cv = string.Join('\n',
            "Anna Andersson", "", "Utbildning", "", "Civilingenjör", "Exempeluniversitetet", "2012 – 2017", Thesis, "",
            "• Truckkort A och B", "", "Gymnasieexamen", "Exempelgymnasiet", "2009 – 2012");
        var result = _sut.Segment(cv);
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, cv, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        var saved = AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            .ShouldBeOfType<AutoPromoteGateVerdict.Promotable>().Resume.MasterVersion.Content;

        saved.Educations.Select(e => e.Description).ShouldBe([Thesis, null]);
        saved.Sections.ShouldHaveSingleItem().Entries.ShouldHaveSingleItem().Lines.ShouldBe(["• Truckkort A och B"]);
        var text = ResumeContentLinearizer.Linearize(saved).Text;
        text.Split(Thesis).Length.ShouldBe(2);
    }
}
