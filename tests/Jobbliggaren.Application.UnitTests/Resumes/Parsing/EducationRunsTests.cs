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
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012", "• Samhällskunskap")]
    [InlineData("• Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009/10 - 2011/12", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• HT09 - VT12", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2011", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2011 (distans)", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• augusti 2009 - juni 2012", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• juni 2011", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• (2009 - 2012)", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012 (distans)", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• Matematik, Fysik", "• 2009 - 2012", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• Period: 2009 - 2012", "• Samhällskunskap")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012", "• Samhällskunskap, examen 2012")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• 2009 - 2012", "• Samhällskunskap, Examen 2012")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• Utbytesår 2013 - 2014")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap", "• HT13 utbytestermin")]
    [InlineData("Provgymnasiet, Kista", "• 2012 - 2015", "• Gymnasieexamen, Provskolan")]
    [InlineData("Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen", "• 2009 - 2012", "• Grundskola")]
    [InlineData("• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet", "• 2009 - 2012", "• Grundskola, Provskolan")]
    [InlineData("• Civilekonom, Exempelskolan", "• 2012 - 2015", "• Gymnasieexamen, Provgymnasiet", "• 2009 - 2012", "• Betyg i alla ämnen")]
    [InlineData("Civilekonom, Exempel Utbildning AB", "• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan, Exempelby", "• 2012 - 2015")]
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

    // The same with a blank line above a period further down.
    [Theory]
    [InlineData("• Naturvetenskap", "", "• 2009 - 2012", "• Samhällskunskap")]
    [InlineData("• Naturvetenskap", "", "• HT09 - VT12", "• Samhällskunskap")]
    [InlineData("• Naturvetenskap", "", "2009 - 2012", "• Samhällskunskap")]
    [InlineData("• Naturvetenskap", "", "• Teknik", "", "• 2009 - 2012", "• Samhällskunskap")]
    [InlineData("• Naturvetenskap", "", "Läste på halvfart.", "", "• 2009 - 2012", "• Samhällskunskap")]
    public void Segment_PeriodItemAboveARunThatOpensWithAPeriod_IsKeptUnderTheHeading(params string[] below)
    {
        var content = _sut.Segment(string.Join('\n', ["Utbildning", "", "Provgymnasiet, Kista", "• 2012 - 2015", .. below])).Content;

        Fields(content)[0].ShouldBe("Provgymnasiet|Kista|");
        Kept(content)[0].ShouldStartWith("• 2012 - 2015|• Naturvetenskap");
    }

    [Fact]
    public void Segment_EducationsOverAPeriodItemWithBlankLinesBetween_KeepTheirPeriods() =>
        Fields(Read(["Civilekonom, Exempelskolan", "• 2012 - 2015", "• Uppsats om handel"], ["Gymnasieexamen, Provgymnasiet", "• 2009 - 2012"], ["Grundskola, Provskolan 2000 - 2009", "Betyg i alla ämnen"]))
            .ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", "Gymnasieexamen|Provgymnasiet|2009 - 2012", "Grundskola|Provskolan|2000 - 2009"]);

    // The lines end in a period, so the periods stand below.
    [Theory]
    [InlineData("• Gymnasieexamen", "• 2009 - 2012")]
    [InlineData("• Gymnasieexamen", "• 2009/10 - 2011/12")]
    [InlineData("• Gymnasieexamen", "• HT09 - VT12")]
    [InlineData("• Gymnasieexamen", "• 2009 - 2012", "• Grundskola, Provskolan 2000 - 2009")]
    [InlineData("• Gymnasieexamen, Provgymnasiet 2009 - 2012")]
    public void Segment_PeriodItemUnderAnEducationWithAnotherDateBelow_IsItsPeriod(params string[] below) =>
        Fields(Read(["Civilekonom, Exempelskolan", "• 2012 - 2015", .. below]))[0].ShouldBe("Civilekonom|Exempelskolan|2012 - 2015");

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
    [InlineData("• Kurser i Excel, Word and PowerPoint")]
    [InlineData("• Kurser i Excel, Word/PowerPoint")]
    [InlineData("• Kurser i Excel, Word, PowerPoint")]
    [InlineData("• LIA, Exempel AB")]
    [InlineData("• LIA, Exempel AB, Göteborg")]
    [InlineData("• Kurs, Exempel Utbildning AB")]
    public void Segment_ItemOverItsPeriodThatNamesNoSchool_IsKeptWithItUnderTheHeading(string item)
    {
        var content = Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", item, "• 2009 - 2010"]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015"]);
        Kept(content).ShouldBe([$"{item}|• 2009 - 2010"]);
    }

    // "Exempel AB" as a placement among educations that have their periods on their own lines.
    [Fact]
    public void Segment_PlacementOverItsPeriodAmongDatedEducations_IsKeptWithItUnderTheHeading()
    {
        var content = Read([
            "• Systemutvecklare, Exempelskolan, 2020 - 2022", "• LIA, Exempel AB", "• 2021 - 2022", "• Gymnasieexamen, Provgymnasiet, 2016 - 2019"]);

        Fields(content).ShouldBe(["Systemutvecklare|Exempelskolan|2020 - 2022", "Gymnasieexamen|Provgymnasiet|2016 - 2019"]);
        Kept(content).ShouldBe(["• LIA, Exempel AB|• 2021 - 2022"]);
    }

    [Theory]
    [InlineData("Högskolan för scen och musik")]
    [InlineData("Exempeluniversitetet, Campus Syd")]
    [InlineData("Exempelskolan, Göteborg")]
    [InlineData("Exempelskolan, distans")]
    public void Segment_ItemOverItsPeriodWithASchoolOfSeveralWords_IsAnEducation(string school) =>
        Fields(Read(["• Civilekonom, Exempelskolan", "• 2012 - 2015", $"• Kandidatexamen, {school}", "• 2009 - 2012"]))
            .ShouldBe(["Civilekonom|Exempelskolan|2012 - 2015", $"Kandidatexamen|{school}|2009 - 2012"]);

    // ADR 0194, known limits: a post, a placement and two subjects have the form of a degree and its school. With the
    // period on the same line they were read so before.
    [Theory]
    [InlineData("Ordförande", "Studentkåren")]
    [InlineData("LIA", "Exempelkliniken")]
    [InlineData("Kurser i Excel", "Word")]
    public void Segment_ItemOverItsPeriodThatNamesAPostAPlacementOrTwoSubjects_IsReadAsAnEducation(string first, string second)
    {
        const string above = "• Systemutvecklare, Exempelskolan, 2020 - 2022";
        const string below = "• Gymnasieexamen, Provgymnasiet, 2016 - 2019";
        string[] read = ["Systemutvecklare|Exempelskolan|2020 - 2022", $"{first}|{second}|2021 - 2022", "Gymnasieexamen|Provgymnasiet|2016 - 2019"];

        Fields(Read([above, $"• {first}, {second}", "• 2021 - 2022", below])).ShouldBe(read);
        Fields(Read([above, $"• {first}, {second} 2021 - 2022", below])).ShouldBe(read);
    }

    // ADR 0194, a known limit: no vocabulary knows a school by the ending "-skolan".
    [Fact]
    public void Segment_PeriodItemUnderASchoolNoListKnowsThatHoldsTheWordAnd_IsKeptUnderTheHeading()
    {
        var content = Read(["Ekonom, Exempelskolan för handel och ekonomi", "• 2012 - 2015"]);

        Fields(content).ShouldBe(["Ekonom|Exempelskolan för handel och ekonomi|"]);
        Kept(content).ShouldBe(["• 2012 - 2015"]);
    }

    // ADR 0194, a known limit: the lines are those of an education with its period and a detail, and the period can be the
    // programme's below it.
    [Fact]
    public void Segment_OnePeriodItemUnderASchoolAndATownNoListKnows_GoesToTheSchool()
    {
        var content = Read(["Provgymnasiet, Kista", "• 2012 - 2015", "• Naturvetenskap"]);

        Fields(content).ShouldBe(["Provgymnasiet|Kista|2012 - 2015"]);
        Kept(content).ShouldBe(["• Naturvetenskap"]);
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

    // The periods may stand above in a list that opens with a dated education too.
    [Fact]
    public void Segment_ListWithADatedEducationOverPeriodsThatMayStandAbove_TakesNone()
    {
        var content = Read([
            "• Civilekonom, Exempelskolan 2015 - 2018", "• Gymnasieexamen, Provgymnasiet", "• 2009 - 2012", "• Grundskola, Provskolan"]);

        Fields(content).ShouldBe(["Civilekonom|Exempelskolan|2015 - 2018"]);
        Kept(content).ShouldBe(["• Gymnasieexamen, Provgymnasiet|• 2009 - 2012|• Grundskola, Provskolan"]);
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
