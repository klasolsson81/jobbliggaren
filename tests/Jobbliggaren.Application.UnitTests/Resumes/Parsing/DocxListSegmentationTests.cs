using System.Text.Encodings.Web;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2465, ADR 0192 D19: a Word list below a blank line is the text of the job above it, and one above a header is not
/// that header's. In a body, '*' opens a list item and an empty line is a paragraph that gives a blank line.
/// </summary>
public class DocxListSegmentationTests
{
    private static readonly JsonSerializerOptions Unescaped = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly (string?, string?, string?, string?)[] TwoJobs =
    [
        ("Testledare", "Exempel AB", "2020 - 2023", "Testade betalflöden\nByggde testmiljö"),
        ("Testare", "Prov AB", "2017 - 2020", "Skrev testfall\nLedde ett team"),
    ];

    [Theory]
    [InlineData("blank lines around each list", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö||Testare, Prov AB|2017 - 2020||*Skrev testfall|*Ledde ett team")]
    [InlineData("a blank line above each list", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Testare, Prov AB|2017 - 2020||*Skrev testfall|*Ledde ett team")]
    [InlineData("a blank line between the items", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden||*Byggde testmiljö||Testare, Prov AB|2017 - 2020||*Skrev testfall||*Ledde ett team")]
    [InlineData("headers that are list items", "*Testledare, Exempel AB|*2020 - 2023||*Testade betalflöden|*Byggde testmiljö||*Testare, Prov AB|*2017 - 2020||*Skrev testfall|*Ledde ett team")]
    [InlineData("the period first, a blank line above each list", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Testare, Prov AB||*Skrev testfall|*Ledde ett team")]
    [InlineData("no blank line", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden|*Byggde testmiljö|Testare, Prov AB|2017 - 2020|*Skrev testfall|*Ledde ett team")]
    public void ExtractAndSegment_AWordListUnderAJob_IsThatJobsText(string shape, string body)
    {
        shape.ShouldNotBeEmpty();
        Jobs(body).ShouldBe(TwoJobs);
    }

    // A PDF, a pasted text and a Word file without a list: nothing of the rule runs, whatever the section.
    [Theory]
    [InlineData(ParsedSectionKind.Experience, "Testledare, Exempel AB", "- Testade betalflöden")]
    [InlineData(ParsedSectionKind.Education, "Civilekonom, Exempelskolan", "- Kurs i handel")]
    public void Read_ASectionWithoutAWordList_IsGivenBackUntouched(ParsedSectionKind kind, string header, string item)
    {
        List<List<CvLine>> runs = [[Line(header), Line("2020 - 2023")], [Line("Innehåll:"), Line(item), Line("Budget")]];
        List<List<CvLine>> before = [.. runs.Select(run => run.ToList())];

        var read = WordListText.Read(
            runs, kind, new EntryVocabulary(CvParsingLexiconFixture.Load(), CvParsingLexiconFixture.Places()));

        read.ShouldBeSameAs(runs);
        read.ShouldBe(before);

        static CvLine Line(string text) => new(text, CvLineProvenance.Unmeasured);
    }

    [Fact]
    public void ExtractAndSegment_AWordListItemWithAComma_IsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Byggde testmiljö, med hög kvalitet")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Byggde testmiljö, med hög kvalitet")]);

    [Theory]
    [InlineData("Ansvar:|*Budget|*Personal")]
    [InlineData("Ledde testarbetet för tre team.|*Byggde testmiljö|*Skrev testfall")]
    public void ExtractAndSegment_AWordListWithItsLabelOrSentence_IsThatJobsText(string text) =>
        Jobs($"Testledare, Exempel AB|2020 - 2023||{text}||Testare, Prov AB|2017 - 2020").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", text.Replace("*", string.Empty, StringComparison.Ordinal).Replace('|', '\n')),
            ("Testare", "Prov AB", "2017 - 2020", null),
        ]);

    [Fact]
    public void ExtractAndSegment_AHeaderAsItemsAboveOneThatIsNot_KeepsItsPeriod() =>
        Jobs("*Testledare, Exempel AB|*2020 - 2023|Testare, Prov AB|2017 - 2020")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", null), ("Testare", "Prov AB", "2017 - 2020", null)]);

    [Fact]
    public void ExtractAndSegment_UndatedJobsAsItemsAboveALaterHeader_AreNotTheTextOfTheJobAbove() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testare, Prov AB|*Säljare, Beta AB|Kock, Gamma AB|2010 - 2012")[0]
            .Description.ShouldBeNull();

    [Theory]
    [InlineData("Civilekonom, Exempelskolan|2012 - 2015|*Kurs i handel|*Kurs i juridik|Gymnasieexamen, Provgymnasiet|2009 - 2012")]
    [InlineData("Civilekonom, Exempelskolan 2012 - 2015|*Kurs i handel|*Kurs i juridik|Gymnasieexamen, Provgymnasiet 2009 - 2012")]
    [InlineData("Civilekonom|Exempelskolan|2012 - 2015||*Kurs i handel|*Kurs i juridik|Gymnasieexamen|Provgymnasiet|2009 - 2012")]
    public void ExtractAndSegment_AWordListBetweenTwoEducations_LeavesTheNextOneWhole(string body) =>
        Read("Utbildning", body).Education.Select(education => (education.Degree, education.Institution, education.Period)).ShouldBe(
            [("Civilekonom", "Exempelskolan", "2012 - 2015"), ("Gymnasieexamen", "Provgymnasiet", "2009 - 2012")]);

    [Theory]
    [InlineData("undated jobs as items, a blank line between", "*Testledare, Exempel AB||*Testare, Prov AB", "Testledare;Testare")]
    [InlineData("an undated job as one item under a dated job", "Testledare, Exempel AB|2020 - 2023||*Testare, Prov AB", "Testledare;Testare")]
    [InlineData("earlier undated jobs under a dated job", "Testledare, Exempel AB|2020 - 2023||*Testare, Prov AB||*Säljare, Beta AB", "Testledare;Testare;Säljare")]
    [InlineData("a role as an item over its employer", "*Testledare|Exempel AB|2020 - 2023||*Testare|Prov AB|2017 - 2020", "Testledare;Testare")]
    [InlineData("a role as an item over its period", "*Testledare|2020 - 2023|Exempel AB, Göteborg||*Testare|2017 - 2020|Prov AB, Göteborg", "Testledare;Testare")]
    [InlineData("a role as an item over its period, below a job", "Testledare, Exempel AB|2020 - 2023||*Testare|2017 - 2020|Prov AB, Göteborg", "Testledare;Testare")]
    [InlineData("a role as an item over its period, the job above written over a place", "Testledare, Exempel AB||2020 - 2023|Göteborg, Sverige||*Testare|2017 - 2020|Prov AB, Göteborg", "Testledare;Göteborg;Testare")]
    [InlineData("a role as an item over its period, the job above under its period", "2020 - 2023|*Testledare, Exempel AB||*Testare|2017 - 2020|Prov AB, Göteborg", "Testledare;Testare")]
    [InlineData("a role as an item over its period, the role above under its period", "2020 - 2023|Testledare|Exempel AB||*Testare|2017 - 2020|Prov AB, Göteborg", ";Testare")]
    [InlineData("a role as an item over its dated employer", "Testledare, Exempel AB|2020 - 2023||*Testare|*Prov AB, 2017 - 2020", "Testledare;Testare")]
    [InlineData("undated jobs, the role over its employer", "*Testledare|*Exempel AB||*Testare|*Prov AB", "Testledare;Testare")]
    [InlineData("undated jobs, the role over its employer, below a sentence", "Jag har haft olika roller.||*Testledare|*Exempel AB||*Testare|*Prov AB", "Testledare;Testare")]
    [InlineData("an undated job, the role over its employer, below a dated job", "Testledare, Exempel AB|2020 - 2023||*Testare|*Prov AB", "Testledare;Testare")]
    [InlineData("a job with one year on its role", "Testledare, Exempel AB|2020 - 2023||*Testare 2016|*Provhuset", "Testledare;Testare")]
    [InlineData("a job with one year on its employer", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset 2016", "Testledare;Testare")]
    [InlineData("an undated job over its duties, below a dated job", "Testledare, Exempel AB|2020 - 2023||*Testare, Prov AB|*Testade betalflöden", "Testledare;Testare")]
    [InlineData("undated jobs whose employers no list knows", "Testledare, Exempelbutiken||*Testare|*Provhuset|Testade kassor.||*Säljare|*Betahuset", "Testledare;Testare;Säljare")]
    [InlineData("a role as an item over its employer and town", "Testledare, Exempel AB|2020 - 2023||*Testare|Prov AB, Göteborg|2017 - 2020", "Testledare;Testare")]
    [InlineData("roles as items over an employer and town", "*Testledare|Exempel AB, Göteborg|2020 - 2023||*Testare|Prov AB, Göteborg|2017 - 2020", "Testledare;Testare")]
    [InlineData("the same without a blank line", "*Testledare|Exempel AB, Göteborg|2020 - 2023|*Testare|Prov AB, Malmö|2017 - 2020", "Testledare;Testare")]
    [InlineData("a role as an item over an employer no list knows, and its town", "*Testledare|Exempelbutiken, Göteborg|2020 - 2023", "Testledare")]
    [InlineData("a role as an item over an employer no list knows, and its team", "*Testledare|Exempelbutiken, Team Väst|2020 - 2023", "Testledare")]
    [InlineData("a role as an item over its employer that carries the period", "Testledare, Exempel AB|2020 - 2023||*Testare|Prov AB 2017 - 2020", "Testledare;Testare")]
    [InlineData("a role as an item over its employer over the town", "Testledare, Exempel AB|2020 - 2023||*Testare|Prov AB|Göteborg|2017 - 2020", "Testledare;Testare")]
    [InlineData("a role as an item over its team over its employer", "Testledare, Exempel AB|2020 - 2023||*Testare|Team Väst|Prov AB|2017 - 2020", "Testledare;Testare")]
    [InlineData("duties and a role as items over its employer and town", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Testare|Prov AB, Göteborg|2017 - 2020", "Testledare;Testare")]
    [InlineData("an undated job above a dated one", "*Testledare|*Exempel AB||Testare, Prov AB|2017 - 2020", "Testledare;Testare")]
    [InlineData("a list of a period alone above an undated job", "*2020 - 2023||*Testare|*Prov AB", ";Testare")]
    [InlineData("an undated job over a sentence", "*Testare|*Prov AB|Jag testade system åt kunder.||Testledare, Exempel AB|2020 - 2023", "Testare;Testledare")]
    [InlineData("a dated header as an item", "*Testledare, Exempel AB 2020 - 2023||*Testare, Prov AB 2017 - 2020", "Testledare;Testare")]
    public void ExtractAndSegment_AWordListItemThatIsAJob_StaysOne(string shape, string body, string titles)
    {
        shape.ShouldNotBeEmpty();
        Jobs(body).Select(job => job.Title ?? string.Empty).ShouldBe(titles.Split(';'));
    }

    // "Team Väst, Prov AB" reads as a role and its employer, so the role above it is text of that job and not of the one before.
    [Fact]
    public void ExtractAndSegment_ARoleAsAnItemOverItsTeamAndEmployer_StaysInItsOwnJob() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testare|Team Väst, Prov AB|2017 - 2020").ShouldBe(
            [("Testledare", "Exempel AB", "2020 - 2023", null), ("Team Väst", "Prov AB", "2017 - 2020", "Testare")]);

    // The item under a period is the header of the entry that the period opens, on any line of the run.
    [Fact]
    public void ExtractAndSegment_AHeaderAsAnItemUnderALaterPeriod_StaysAJob() =>
        Jobs("2019 - 2021|*Säljare - Exempel AB|2015 - 2018|*Kock - egen firma|Lagade mat till bröllop och fester").ShouldBe(
        [
            ("Säljare", "Exempel AB", "2019 - 2021", null),
            ("Kock", "egen firma", "2015 - 2018", "Lagade mat till bröllop och fester"),
        ]);

    [Theory]
    [InlineData("*Testare 2017 - 2020|*Prov AB|Testade system åt kunder", "Prov AB")]
    [InlineData("Testare 2017 - 2020|*Provhuset|Testade system åt kunder", "Provhuset")]
    public void ExtractAndSegment_AnEmployerAsAnItemUnderItsRole_StaysTheEmployer(string body, string employer) =>
        Jobs(body).ShouldBe([("Testare", employer, "2017 - 2020", "Testade system åt kunder")]);

    [Theory]
    [InlineData("the next header on one line", "Säljare, Betahuset|2010 - 2012")]
    [InlineData("the next header on one line with its period", "Säljare, Betahuset 2010 - 2012")]
    [InlineData("the next role over its employer", "Säljare|Betahuset|2010 - 2012")]
    public void ExtractAndSegment_SeveralItemsAboveAHeaderNoListKnows_AreTheTextOfTheJobAbove(string shape, string next)
    {
        shape.ShouldNotBeEmpty();
        Jobs($"Testledare, Exempelbutiken|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|{next}").ShouldBe(
        [
            ("Testledare", "Exempelbutiken", "2020 - 2023", "Testade betalflöden\nByggde testmiljö"),
            ("Säljare", "Betahuset", "2010 - 2012", null),
        ]);
    }

    [Fact]
    public void ExtractAndSegment_AWordListUnderAnEducation_IsKeptUnderTheUsersHeading()
    {
        var content = Read("Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Examensarbete om handel|*Kurser i statistik");

        content.Education.Select(education => (education.Degree, education.Institution, education.Period))
            .ShouldBe([("Civilekonom", "Exempelskolan", "2012 - 2015")]);
        content.Sections.ShouldHaveSingleItem().Entries.SelectMany(entry => entry.Lines)
            .ShouldBe(["Examensarbete om handel", "Kurser i statistik"]);
    }

    [Fact]
    public void ExtractAndSegment_AWordListDirectlyUnderAnEducation_IsItsDescription()
    {
        var content = Read("Utbildning", "Civilekonom, Exempelskolan|2012 - 2015|*Examensarbete om handel|*Kurser i statistik");

        content.Education.ShouldHaveSingleItem().Description.ShouldBe("Examensarbete om handel\nKurser i statistik");
        content.Sections.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("the degree and the school on one line", "*Civilekonom, Exempelskolan|*2012 - 2015||*Gymnasieexamen, Provgymnasiet|*2009 - 2012")]
    [InlineData("no blank line", "*Civilekonom, Exempelskolan|*2012 - 2015|*Gymnasieexamen, Provgymnasiet|*2009 - 2012")]
    [InlineData("the degree over the school", "*Civilekonom|*Exempelskolan|*2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*2009 - 2012")]
    [InlineData("the degree over the school and its town", "*Civilekonom|*Exempelskolan, Göteborg|*2012 - 2015||*Gymnasieexamen|*Provgymnasiet, Göteborg|*2009 - 2012", ", Göteborg")]
    [InlineData("the period alone as an item", "Civilekonom, Exempelskolan|*2012 - 2015||Gymnasieexamen, Provgymnasiet|*2009 - 2012")]
    [InlineData("a dated header", "*Civilekonom, Exempelskolan 2012 - 2015|*Gymnasieexamen, Provgymnasiet 2009 - 2012")]
    [InlineData("the degree over a list of its school and period", "Civilekonom|*Exempelskolan, Göteborg|*2012 - 2015||Gymnasieexamen|*Provgymnasiet, Göteborg|*2009 - 2012", ", Göteborg")]
    [InlineData("the degree over its school as an item, over the period", "Civilekonom|*Exempelskolan, Göteborg|2012 - 2015||Gymnasieexamen|*Provgymnasiet, Göteborg|2009 - 2012", ", Göteborg")]
    public void ExtractAndSegment_EducationsWrittenAsAWordList_KeepTheirPeriods(string shape, string body, string town = "")
    {
        shape.ShouldNotBeEmpty();
        var content = Read("Utbildning", body);

        content.Education.Select(education => (education.Degree, education.Institution, education.Period)).ShouldBe(
            [("Civilekonom", "Exempelskolan" + town, "2012 - 2015"), ("Gymnasieexamen", "Provgymnasiet" + town, "2009 - 2012")]);
        content.Sections.ShouldBeEmpty();
    }

    // The school's line carries the period, so it is no field that the test above can compare.
    [Theory]
    [InlineData("Civilekonom|*Exempelskolan 2012 - 2015")]
    [InlineData("*Civilekonom|*Exempelskolan 2012 - 2015")]
    public void ExtractAndSegment_ASchoolAndItsPeriodAsAnItemUnderTheDegree_KeepsThePeriod(string body)
    {
        var content = Read("Utbildning", body);

        content.Education.ShouldHaveSingleItem().Period.ShouldBe("2012 - 2015");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void ExtractAndSegment_CoursesAsAnItemAboveThePeriod_AreTheEducationsText()
    {
        var content = Read("Utbildning", "Civilekonom, Exempelskolan|*Statistik, Juridik|2012 - 2015");

        content.Education.Select(e => (e.Degree, e.Institution, e.Period, e.Description))
            .ShouldBe([("Civilekonom", "Exempelskolan", "2012 - 2015", "Statistik, Juridik")]);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void ExtractAndSegment_ASchoolAsAnItemUnderAnUndatedDegree_IsItsSchool() =>
        Read("Utbildning", "Civilekonom|*Exempelskolan, Göteborg|*Kurs i handel").Education
            .Select(e => (e.Degree, e.Institution, e.Description))
            .ShouldBe([("Civilekonom", "Exempelskolan, Göteborg", "Kurs i handel")]);

    // Marks in the text, as a PDF gives them. The education is only what stands above the first item that can be another
    // one, and the rest is kept under the user's heading: no line is in no field, and none is in the wrong education.
    [Theory]
    [InlineData("- Civilekonom, Exempelskolan|- 2015")]
    [InlineData("Civilekonom, Exempelskolan|- 2015")]
    [InlineData("Civilekonom, Exempelskolan|- 2012/13 - 2014/15")]
    [InlineData("Civilekonom, Exempelskolan|- 2012 - 2015 (distans)")]
    [InlineData("• Civilekonom, Exempelskolan|• 2012 - 2015")]
    [InlineData("• Civilekonom, Exempelskolan|• 2012 - 2015|• Gymnasieexamen|• 2009 - 2012")]
    [InlineData("Civilekonom, Exempelskolan|• 2012 - 2015|Gymnasieexamen|Exempelgymnasiet|• 2009 - 2012")]
    [InlineData("• Civilekonom, Exempelskolan|• Exempeluniversitetet, Systemvetenskap|• 2015 - 2018")]
    [InlineData("• Civilekonom, Exempelskolan|• Exempeluniversitetet, Systemvetenskap 2015 - 2018")]
    [InlineData("• Civilekonom, Exempelskolan|• Exempeluniversitetet, Systemvetenskap, 2015 - 2018")]
    [InlineData("• Civilekonom, Exempelskolan|• Exempeluniversitetet, Systemvetenskap")]
    public void ExtractAndSegment_AnEducationAboveMarkedItems_TakesNoneOfThem(string body)
    {
        var content = Read("Utbildning", body);

        content.Education.Select(e => (e.Degree, e.Institution, e.Period, e.Description))
            .ShouldBe([("Civilekonom", "Exempelskolan", null, null)]);
        content.Sections.ShouldHaveSingleItem().Entries.SelectMany(entry => entry.Lines).ShouldBe(body.Split('|')[1..]);
    }

    [Theory]
    [InlineData("• Exempelgymnasiet, Naturvetenskap, 2012|• Exempeluniversitetet, Systemvetenskap, 2015", "2012")]
    [InlineData("• Truckkort, 2019|• Undersköterska, Malmö, 2015", "2019")]
    [InlineData("• Webbutveckling, Exempelskolan 2019 - 2021|• Exempeluniversitetet, Civilekonom", "2019 - 2021")]
    public void ExtractAndSegment_ADatedEducationAboveAMarkedOne_DoesNotTakeIt(string body, string period)
    {
        var content = Read("Utbildning", body);

        content.Education.Select(e => (e.Period, e.Description)).ShouldBe([(period, null)]);
        content.Sections.ShouldHaveSingleItem().Entries.SelectMany(entry => entry.Lines).ShouldBe([body.Split('|')[1]]);
    }

    // #2358: where an education takes the lines below a sentence, a mark that Word draws answers as one in the text does.
    [Theory]
    [InlineData("a sentence and items set apart", "Civilekonom, Exempelskolan|2012 - 2015||Läste även på halvfart.|*Kurser i statistik.")]
    [InlineData("dated educations under a sentence", "Jag har läst följande.|*Civilekonom, Exempelskolan 2012 - 2015|*Gymnasieexamen, Provgymnasiet 2009 - 2012")]
    public void ExtractAndSegment_AWordListInAnEducation_ReadsAsOneWithTheMarkInItsText(string shape, string body)
    {
        shape.ShouldNotBeEmpty();
        Json(Read("Utbildning", body)).ShouldBe(Json(Read("Utbildning", body.Replace("*", "• ", StringComparison.Ordinal))));

        static string Json(ParsedResumeContent content) =>
            JsonSerializer.Serialize(content, Unescaped).Replace("• ", string.Empty, StringComparison.Ordinal);
    }

    // The line under a period that opens an entry is its header line, which is no part of a description. Read as text
    // it would be in no field at all.
    [Theory]
    [InlineData("2012 - 2015|*Civilekonom|Exempelskolan", "Exempelskolan")]
    [InlineData("2012 - 2015|*Civilekonom|*Kurs i handel|Exempelskolan", "Kurs i handel\nExempelskolan")]
    public void ExtractAndSegment_AnItemUnderThePeriodThatOpensItsEducation_StaysAField(string body, string description) =>
        Read("Utbildning", body).Education.Select(education => (education.Institution, education.Period, education.Description))
            .ShouldBe([("Civilekonom", "2012 - 2015", description)]);

    [Fact]
    public void ExtractAndSegment_AnItemUnderThePeriodThatOpensItsJob_StaysAField() =>
        Jobs("2020 - 2023|*Testledare|Exempel AB").ShouldBe([(null, "Testledare", "2020 - 2023", "Exempel AB")]);

    // Known limit, ADR 0192: an undated job written as two items has the form of two duties when no list knows its employer.
    [Fact]
    public void ExtractAndSegment_AnUndatedJobAsTwoItemsUnderADatedJob_IsReadAsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Testare\nProvhuset")]);

    // The same limit in an education: the lines are kept under the user's heading.
    [Fact]
    public void ExtractAndSegment_AnUndatedEducationAsTwoItemsUnderADatedOne_IsKeptUnderTheUsersHeading()
    {
        var content = Read("Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet");

        content.Education.ShouldHaveSingleItem().Description.ShouldBeNull();
        content.Sections.ShouldHaveSingleItem().Entries.SelectMany(entry => entry.Lines)
            .ShouldBe(["Gymnasieexamen", "Provgymnasiet"]);
    }

    // Known limit, ADR 0192: an undated role as one item has the form of a duty.
    [Fact]
    public void ExtractAndSegment_AnUndatedRoleAsOneItemUnderADatedJob_IsReadAsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Volontär i Röda Korset")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Volontär i Röda Korset")]);

    // The fields of each entry, and in braces the lines kept under the user's heading. Where the vocabularies or the form
    // of the lines show what an item is, a Word list reads as the same lines without one.
    [Theory]
    [InlineData("an employer, a dash and its town under its role", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden|*Testare|Prov AB - Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden] [Testare | Prov AB - Göteborg | 2017 - 2020 | -]")]
    [InlineData("a role and its employer over the town and country", "Arbetslivserfarenhet", "*Testare|*Provhuset|Göteborg, Sverige|2017 - 2020",
        "[Testare | Provhuset | 2017 - 2020 | Göteborg, Sverige]")]
    [InlineData("the same with the period after the country", "Arbetslivserfarenhet", "*Testare|*Provhuset|Göteborg, Sverige 2017 - 2020",
        "[Testare | Provhuset | 2017 - 2020 | Göteborg, Sverige 2017 - 2020]")]
    [InlineData("the same below a job", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Göteborg, Sverige|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Göteborg, Sverige]")]
    [InlineData("a degree and its school over the town and country", "Utbildning", "*Gymnasieexamen|*Provgymnasiet|Göteborg, Sverige|2009 - 2012",
        "[Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Göteborg, Sverige]")]
    [InlineData("a job's duties over its town and country", "Arbetslivserfarenhet", "Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|Göteborg, Sverige|2020 - 2023",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Göteborg, Sverige]")]
    [InlineData("a role and its employer over its department and town, below a job", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / Göteborg]")]
    [InlineData("an undated job with its employer first", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Prov AB|*Testare",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Prov AB | - | -]")]
    [InlineData("an undated education with its school first", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Exempeluniversitetet|*Systemvetenskap",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Systemvetenskap | Exempeluniversitetet | - | -]")]
    [InlineData("an undated role that ends in a region's code", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Area Manager SE|*Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Area Manager SE | Prov AB | - | -]")]
    [InlineData("an undated job whose employer opens with a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare hos eget AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | eget AB | - | -]")]
    [InlineData("an undated job with an employer and a town no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset, Provstad",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset, Provstad | - | -]")]
    [InlineData("an undated education with a school and a town no list knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet, Provstad",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet, Provstad | - | -]")]
    [InlineData("a sentence over a degree and its school", "Utbildning", "*Läste på halvfart.|Civilekonom|Exempelskolan|2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] {Läste på halvfart.}")]
    [InlineData("the same below an education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Läste på halvfart.|Gymnasieexamen|Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -] {Läste på halvfart.}")]
    [InlineData("a school and a town no list knows under its degree", "Utbildning", "Civilekonom|*Exempelskolan, Exempelby",
        "[Civilekonom | Exempelskolan, Exempelby | - | -]")]
    [InlineData("a school, a dash and its town under its degree", "Utbildning", "*Civilekonom|*Exempelskolan - Göteborg",
        "[Civilekonom | Exempelskolan - Göteborg | - | -]")]
    [InlineData("a town with the period under an education", "Utbildning", "Civilekonom, Exempelskolan|*Göteborg, 2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Göteborg, 2012 - 2015]")]
    [InlineData("sentences set apart below an education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Examensarbete om test.|*Kurser i statistik.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Examensarbete om test. / Kurser i statistik.]")]
    [InlineData("a sentence set apart as an item and one that is none", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Kurser i statistik.||Läste även på halvfart.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurser i statistik. / Läste även på halvfart.]")]
    [InlineData("a job as items with a town after its period", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*2015 - 2018, Malmö",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | 2015 - 2018 | 2015 - 2018, Malmö]")]
    [InlineData("a job as items with its period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Prov AB (2015 - 2018)",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Prov AB (2015 - 2018) | 2015 - 2018 | -]")]
    [InlineData("a summer job as items", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde|*Betahuset|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | - | Sommaren 2019]")]
    [InlineData("a summer job as items with its town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde|*Betahuset|*Malmö|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | - | Malmö / Sommaren 2019]")]
    [InlineData("an undated job as items over a sentence", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|Jag sålde skor.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Jag sålde skor.]")]
    [InlineData("a job with a colon after its header, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare - Provhuset:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset: | - | Kassa / Lager]")]
    [InlineData("a role and its employer over a labelled town", "Arbetslivserfarenhet", "*Testare|*Provhuset|Ort: Göteborg, Sverige|2017 - 2020",
        "[Testare | Provhuset | 2017 - 2020 | Ort: Göteborg, Sverige]")]
    [InlineData("a role and its employer over a detail with a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde|*Betahuset|Kassa, lager och kundservice|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | 2017 - 2020 | Kassa, lager och kundservice]")]
    [InlineData("a leave inside a job", "Arbetslivserfarenhet", "Testledare, Exempelbutiken 2020 - 2023|*Testade betalflöden|*Byggde testmiljö|Föräldraledig, heltid 2021 - 2022",
        "[Testledare | Exempelbutiken | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Föräldraledig, heltid 2021 - 2022]")]
    [InlineData("a role and its employer over a city district", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|Kista, Stockholm|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | 2015 - 2018 | Kista, Stockholm]")]
    [InlineData("an education's period before the town", "Utbildning", "Civilekonom, Exempelskolan|*2012-2015, Göteborg|*Kurs i handel",
        "[Civilekonom | Exempelskolan | 2012-2015 | 2012-2015, Göteborg / Kurs i handel]")]
    [InlineData("an education's period in terms", "Utbildning", "Civilekonom, Exempelskolan|*HT 2012 - VT 2015|*Kurs i handel",
        "[Civilekonom | Exempelskolan | - | HT 2012 - VT 2015 / Kurs i handel]")]
    [InlineData("an education's period after a label", "Utbildning", "Civilekonom, Exempelskolan|*Period: 2012 - 2015|*Kurs i handel",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Period: 2012 - 2015 / Kurs i handel]")]
    [InlineData("an education's period after a town abroad", "Utbildning", "Civilekonom, Exempelskolan|*London, 2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | London, 2012 - 2015]")]
    [InlineData("an education's scope with the period", "Utbildning", "Civilekonom, Exempelskolan|*Heltid 2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Heltid 2012 - 2015]")]
    [InlineData("the year of the degree and a detail", "Utbildning", "Civilekonom, Exempelskolan|*Examen 2015|*Inriktning ekonomi",
        "[Civilekonom | Exempelskolan | - | Examen 2015 / Inriktning ekonomi]")]
    [InlineData("a placement in an undated education", "Utbildning", "Civilekonom, Exempelskolan|*Praktik på Exempel AB|*Kurs i handel",
        "[Civilekonom | Exempelskolan | - | Praktik på Exempel AB / Kurs i handel]")]
    [InlineData("two subjects under an undated education", "Utbildning", "Civilekonom, Exempelskolan|*Statistik, Juridik",
        "[Civilekonom | Exempelskolan | - | Statistik, Juridik]")]
    [InlineData("a degree and its school over the points and the pace", "Utbildning", "*Civilekonom|*Exempelskolan|240 hp, heltid|2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | 240 hp, heltid]")]
    [InlineData("a list set apart under the education's label", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Kurser:||*Statistik|*Juridik||Gymnasieexamen, Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurser: / Statistik / Juridik] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    [InlineData("a list under a label that is an item", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Kurser:|*Statistik|*Juridik||Gymnasieexamen, Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurser: / Statistik / Juridik] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    [InlineData("a role and its employer above the scope and town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid, Göteborg]")]
    [InlineData("an undated education over a sentence", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Jag läste ekonomi.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | Jag läste ekonomi.]")]
    [InlineData("an undated degree over a sentence", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|Läste ekonomi på kvällstid.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | - | - | Läste ekonomi på kvällstid.]")]
    [InlineData("a role and its employer over a town abroad", "Arbetslivserfarenhet", "*Testare|*Provhuset|Oslo, Norge|2017 - 2020",
        "[Testare | Provhuset | 2017 - 2020 | Oslo, Norge]")]
    [InlineData("a degree and its school over a town abroad", "Utbildning", "*Civilekonom|*Exempelskolan|London, UK|2012 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | London, UK]")]
    [InlineData("a course and its school under an undated education", "Utbildning", "Civilekonom, Exempelskolan|*Truckutbildning, Provskolan|*Kurs i handel",
        "[Civilekonom | Exempelskolan | - | Truckutbildning, Provskolan / Kurs i handel]")]
    [InlineData("a role under its employer and town with the period", "Arbetslivserfarenhet", "Exempel AB, Göteborg 2020 - 2023|*Testledare|*Ledde testarbetet.|*Byggde testmiljö.|Prov AB, Malmö 2017 - 2020|*Testare|*Skrev testfall.",
        "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | Ledde testarbetet. / Byggde testmiljö.] [Testare | Prov AB, Malmö | 2017 - 2020 | Skrev testfall.]")]
    [InlineData("a role under its employer and unit with the period", "Arbetslivserfarenhet", "Exempels kommun, Socialförvaltningen 2020 - 2023|*Testledare|*Testade betalflöden.|Prov AB, Malmö 2017 - 2020|*Testare|*Skrev testfall.",
        "[Testledare | Exempels kommun, Socialförvaltningen | 2020 - 2023 | Testade betalflöden.] [Testare | Prov AB, Malmö | 2017 - 2020 | Skrev testfall.]")]
    [InlineData("a degree under its school and town with the period", "Utbildning", "Exempeluniversitetet, Göteborg 2012 - 2015|*Civilekonom|*Skrev examensarbete om handel.|Gymnasieexamen, Provgymnasiet 2009 - 2012",
        "[Civilekonom | Exempeluniversitetet, Göteborg | 2012 - 2015 | Skrev examensarbete om handel.] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    [InlineData("a job as items with short years", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*aug 15 - jun 18",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | aug 15 - jun 18]")]
    [InlineData("a job as items with years and months in one number", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*201506-201806",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | 201506-201806]")]
    [InlineData("a job as items with a season and a short year", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Sommaren -19",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Sommaren -19]")]
    [InlineData("a job as items with its period on the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*(2015 - 2018)",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | 2015 - 2018 | Malmö / Heltid / (2015 - 2018)]")]
    [InlineData("a summer job as items with the summer on the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Heltid / Sommaren 2019]")]
    [InlineData("an education as items with short terms", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*HT09 - VT12",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | HT09 - VT12]")]
    [InlineData("an education as items with terms and years in one word", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*HT2009 - VT2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | HT2009 - VT2012]")]
    [InlineData("a job with its period and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma 2015-2018:|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma 2015-2018: | 2015-2018 | Lagade mat / Planerade inköp]")]
    [InlineData("an abbreviated degree over its school", "Utbildning", "Magisterexamen, Exempelskolan|2015 - 2017||Fil. kand.|*Exempeluniversitetet",
        "[Magisterexamen | Exempelskolan | 2015 - 2017 | -] [Fil. kand. | Exempeluniversitetet | - | -]")]
    [InlineData("the same below an education without a school", "Utbildning", "Magisterexamen|2015 - 2017||Fil. kand.|*Exempeluniversitetet",
        "[Magisterexamen | - | 2015 - 2017 | -] [Fil. kand. | Exempeluniversitetet | - | -]")]
    [InlineData("an abbreviated degree and its school as items", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Fil. kand.|*Provgymnasiet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Fil. kand. | Provgymnasiet | - | -]")]
    [InlineData("a degree with a full stop over its school", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Kandidatexamen i ekonomi.|*Exempeluniversitetet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Kandidatexamen i ekonomi. | Exempeluniversitetet | - | -]")]
    [InlineData("a sentence and a mark in the text, set apart", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Examensarbete om testautomation.|*- Kurs i statistik",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Examensarbete om testautomation. / - Kurs i statistik]")]
    [InlineData("an undated job on one line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare, Betahuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Betahuset | - | -]")]
    [InlineData("an undated education on one line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen, Provgymnasiet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | -]")]
    [InlineData("an undated education whose school the vocabulary knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Systemvetenskap|*Exempeluniversitetet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Systemvetenskap | Exempeluniversitetet | - | -]")]
    [InlineData("a role and its employer over a client and a team", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Kund: Team Väst, Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Kund: Team Väst, Prov AB]")]
    [InlineData("a role and its employer over the town and country, after a job with its period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden||*Testare|*Provhuset|2017 - 2020|Göteborg, Sverige",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden] [Testare | Provhuset | 2017 - 2020 | Göteborg, Sverige]")]
    [InlineData("sentences under a line that ends in a colon, below an education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Innehåll:|*Läste handel på halvfart.|*Skrev examensarbete om skog.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Innehåll: / Läste handel på halvfart. / Skrev examensarbete om skog.]")]
    [InlineData("an abbreviated degree over a school no list knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Fil. kand.|*Campus Provstad|*Kurs i handel",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Fil. kand. | Campus Provstad | - | Kurs i handel]")]
    [InlineData("a job with its terms and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma HT09 - VT12:|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma HT09 - VT12: | - | Lagade mat / Planerade inköp]")]
    [InlineData("a role and its employer over a client with a full stop", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Uppdrag, Provkommunen.|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Uppdrag, Provkommunen.]")]
    [InlineData("a role and its scope over the employer and its team", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Heltid|Prov AB|Avdelning Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Heltid | 2017 - 2020 | Prov AB / Avdelning Nord]")]
    [InlineData("a role and its employer over a team and a sentence", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|Ansvarade för kassan.|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / Ansvarade för kassan.]")]
    [InlineData("a job as items with a year alone on the fourth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Sedan maj 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Sedan maj 2019]")]
    [InlineData("a degree with a colon over a school no list knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Gymnasium:|*Provgymnasiet|*Naturvetenskapliga programmet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasium: | Provgymnasiet | - | Naturvetenskapliga programmet]")]
    [InlineData("a degree with a full stop over a school no list knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Gymnasieexamen.|*Provgymnasiet|*Naturvetenskapliga programmet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen. | Provgymnasiet | - | Naturvetenskapliga programmet]")]
    [InlineData("a role with a colon over its employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare:|*Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare: | Prov AB | - | -]")]
    [InlineData("a role with a colon over its school", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Lärare:|*Exempeluniversitetet",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Lärare: | Exempeluniversitetet | - | -]")]
    [InlineData("an abbreviated role over an employer no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Vik. adj.|*Provhuset|*Svenska",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Vik. adj. | Provhuset | - | Svenska]")]
    [InlineData("a sentence over the education's label, without a list", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Läste på halvfart.|Kurser:|Handel||Gymnasieexamen, Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Läste på halvfart. / Kurser: / Handel] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    public void ExtractAndSegment_AnItemThatIsAFieldOrASentence_ReadsAsTheLineWithoutTheList(
        string shape, string heading, string body, string expected) =>
        ShouldReadAsWithoutTheList(shape, heading, body, expected);

    // The list does not help here, and does no harm: a field is wrong with and without it. The rows show that the items
    // are left as they are, not how the CV should be read.
    [Theory]
    [InlineData("a detail that ends in a year over the period", "Utbildning", "Civilekonom, Exempelskolan|*Examensarbete om handel 2015|2012 - 2015",
        "[Civilekonom | Exempelskolan | - | Examensarbete om handel 2015] {2012 - 2015}")]
    [InlineData("an undated job above a job over two lines", "Arbetslivserfarenhet", "*Testledare|*Exempelbutiken|Säljare|Provhuset - Malmö|2015 - 2018",
        "[Testledare | Exempelbutiken | 2015 - 2018 | Säljare / Provhuset - Malmö]")]
    [InlineData("earlier jobs on one line each, the period first", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*2012 - 2014 Testare, Provhuset|*2010 - 2012 Säljare, Provbutiken",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [2012 | 2014 Testare, Provhuset | 2012 - 2014 | 2010 - 2012 Säljare, Provbutiken]")]
    [InlineData("an assignment inside a job whose own period is not read", "Arbetslivserfarenhet", "Testledare|Exempelbutiken|Sommaren 2020|*Testade betalflöden|*Byggde testmiljö|Testledning, Provkunden 2021 - 2022",
        "[Testledare | Exempelbutiken | 2021 - 2022 | Sommaren 2020 / Testade betalflöden / Byggde testmiljö / Testledning, Provkunden 2021 - 2022]")]
    [InlineData("a school and its period under a degree and its subject", "Utbildning", "Kandidatexamen, ekonomi|*Exempelskolan 2012 - 2015",
        "[Kandidatexamen | ekonomi | 2012 - 2015 | Exempelskolan 2012 - 2015]")]
    [InlineData("tasks over a sentence, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Byggde testmiljö|*Skrev testfall|Allt i nära samarbete med kunden.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Byggde testmiljö | Skrev testfall | - | Allt i nära samarbete med kunden.]")]
    [InlineData("a dated course under an undated education", "Utbildning", "Civilekonom, Exempelskolan|*Kurs i juridik 2014 - 2015|*Kurs i handel",
        "[Civilekonom | Exempelskolan | 2014 - 2015 | Kurs i juridik 2014 - 2015 / Kurs i handel]")]
    [InlineData("a job on one line with its period and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset 2015-2018:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset 2015-2018: | Kassa | 2015-2018 | Lager]")]
    [InlineData("a job with a space in its period and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare hos Provhuset, 2015 - 2018:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare hos Provhuset, 2015 | 2018: | 2015 - 2018 | Kassa / Lager]")]
    [InlineData("a job with its year and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset 2019:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset 2019: | Kassa | 2019 | Lager]")]
    [InlineData("a role under a period of its own", "Arbetslivserfarenhet", "2020 - 2023|*Testledare|*Byggde testmiljö|Säljare, Betahuset|2015 - 2018",
        "[- | Testledare | 2020 - 2023 | Byggde testmiljö / Säljare, Betahuset]")]
    [InlineData("an employer under its role and period", "Arbetslivserfarenhet", "Testare 2017 - 2020|*Provhuset|*Testade betalflöden|Säljare, Betahuset|2010 - 2012",
        "[Testare | Provhuset | 2017 - 2020 | Testade betalflöden / Säljare, Betahuset]")]
    [InlineData("a dated job as the fifth item", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|*Skrev testfall|*Ledde möten|*Säljare, Betahuset 2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2015 - 2018 | Skrev testfall / Ledde möten / Säljare, Betahuset 2015 - 2018]")]
    [InlineData("a role and its employer below a period alone", "Arbetslivserfarenhet", "2020 - 2023||*Testare|*Provhuset",
        "[- | - | 2020 - 2023 | -] [Testare | Provhuset | - | -]")]
    [InlineData("a scope after the next job's period", "Arbetslivserfarenhet", "Testledare, Exempelbutiken 2020 - 2023|*Testade betalflöden|*Byggde testmiljö|Säljare, Betahuset 2010 - 2012 (deltid)",
        "[Testledare | Exempelbutiken | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare, Betahuset 2010 - 2012 (deltid)]")]
    [InlineData("the same with the list set apart", "Arbetslivserfarenhet", "Testledare, Exempelbutiken 2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Säljare, Betahuset 2010 - 2012 (deltid)",
        "[Testledare | Exempelbutiken | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2010 - 2012 | Säljare, Betahuset 2010 - 2012 (deltid)]")]
    [InlineData("points after the next education's period", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015|*Kurs i handel|*Kurs i juridik|Gymnasieexamen, Provgymnasiet|2009 - 2012 (180 hp)",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Kurs i juridik] {Gymnasieexamen, Provgymnasiet / 2009 - 2012 (180 hp)}")]
    [InlineData("the next education's period in school years", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015|*Kurs i handel|*Kurs i juridik|Gymnasieexamen, Provgymnasiet|2009/10 - 2011/12",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Kurs i juridik] {Gymnasieexamen, Provgymnasiet / 2009/10 - 2011/12}")]
    [InlineData("the period first, with a scope after it", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|2015 - 2018 (deltid)|Säljare, Betahuset",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare, Betahuset]")]
    [InlineData("courses under a line that ends in a colon", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Innehåll:|*Kurs i handel|*Kurs i juridik",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Innehåll: | Kurs i handel | - | Kurs i juridik]")]
    [InlineData("courses under a sentence", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Läste med inriktning mot handel.|*Kurs i handel|*Kurs i juridik",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Läste med inriktning mot handel. | Kurs i handel | - | Kurs i juridik]")]
    public void ExtractAndSegment_AnItemInAMisreadEntry_ReadsAsTheLineWithoutTheListAndWrong(
        string shape, string heading, string body, string expected) =>
        ShouldReadAsWithoutTheList(shape, heading, body, expected);

    // Without the list a job is made of a task, or a task goes to the wrong job. With it, the list is the text of the
    // entry it stands under.
    [Theory]
    [InlineData("tasks with a label among them, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Teknik: Java, Azure|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | Teknik: Java, Azure / Byggde testmiljö]")]
    [InlineData("tasks above a header with the employer first", "Arbetslivserfarenhet", "Exempel AB, Testledare|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|*Skrev testfall|Prov AB, Säljare|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Skrev testfall] [Säljare | Prov AB | 2015 - 2018 | -]")]
    [InlineData("marks in the text above an employer, beside a Word list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden||- Skrev testfall|- Ledde möten|Prov AB, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / - Skrev testfall / - Ledde möten] [- | Prov AB, Göteborg | 2017 - 2020 | -]")]
    [InlineData("tasks set apart under a sentence set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Ledde testarbetet för tre team.||*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | Ledde testarbetet för tre team. / Testade betalflöden / Byggde testmiljö]")]
    [InlineData("a year in the fifth task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|*Skrev testfall|*Ledde möten|*Bytte system 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Skrev testfall / Ledde möten / Bytte system 2019]")]
    [InlineData("courses above the next education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015|*Kurs i handel|*Kurs i juridik|Gymnasieexamen, Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Kurs i juridik] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    [InlineData("tasks of one word with a full stop, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa.|*Lager.|*Inköp.",
        "[Testledare | Exempel AB | 2020 - 2023 | Kassa. / Lager. / Inköp.]")]
    [InlineData("tasks under a sentence, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Ledde testarbetet för tre team.|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | Ledde testarbetet för tre team. / Testade betalflöden / Byggde testmiljö]")]
    [InlineData("tasks under a line that ends in a colon, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Innehåll:|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | Innehåll: / Testade betalflöden / Byggde testmiljö]")]
    public void ExtractAndSegment_ATaskListBesideAnotherHeader_IsTheTextOfItsEntry(
        string shape, string heading, string body, string expected)
    {
        shape.ShouldNotBeEmpty();
        Shown(Read(heading, body)).ShouldBe(expected);
    }

    // Known limits, ADR 0192: these read in another way than the same lines without the list, which read as they did
    // before Word lists were known. The first word says whether the reading is better, equal or worse than that one.
    [Theory]
    [InlineData("worse", "a role and its team above their employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Team Väst|Prov AB, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Team Väst | Prov AB, Göteborg | 2017 - 2020 | Testare]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare] [Team Väst | Prov AB, Göteborg | 2017 - 2020 | -]")]
    [InlineData("worse", "a role and its scope above their team and employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Heltid|Team Väst, Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Team Väst | Prov AB | 2017 - 2020 | Testare / Heltid]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Heltid] [Team Väst | Prov AB | 2017 - 2020 | -]")]
    [InlineData("equal", "a duty and a role above their team and employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Testare|Team Väst, Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Team Väst | Prov AB | 2017 - 2020 | Testade betalflöden / Testare]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Testare] [Team Väst | Prov AB | 2017 - 2020 | -]")]
    [InlineData("equal", "a duty and a role above their team over the employer and town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Testare|Team Väst|Prov AB, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Team Väst | Prov AB, Göteborg | 2017 - 2020 | Testade betalflöden / Testare]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Testare] [Team Väst | Prov AB, Göteborg | 2017 - 2020 | -]")]
    [InlineData("better", "a duty and a role above their team over the employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Testare|Team Väst|Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Testare | 2017 - 2020 | Team Väst / Prov AB]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Testare] [Team Väst | Prov AB | 2017 - 2020 | -]")]
    [InlineData("worse", "a role, a blank line and its employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare||Prov AB, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | - | - | -] [- | Prov AB, Göteborg | 2017 - 2020 | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare] [- | Prov AB, Göteborg | 2017 - 2020 | -]")]
    [InlineData("worse", "a job on one line, a dash and a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kock - egen firma",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Kock - egen firma]")]
    [InlineData("worse", "an undated job with its employer first, and no list knows it", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Provhuset|*Säljare",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Provhuset | Säljare | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Provhuset / Säljare]")]
    [InlineData("better", "a duty list under a misread job", "Arbetslivserfarenhet", "*Byggde testmiljö, labb|Testare|Prov AB|2017 - 2020||*Ledde möten, team",
        "[Byggde testmiljö | labb | 2017 - 2020 | Testare / Prov AB] [Ledde möten | team | - | -]",
        "[Byggde testmiljö | labb | 2017 - 2020 | Testare / Prov AB / Ledde möten, team]")]
    [InlineData("better", "marks in the text beside a Word list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden||- Skrev testfall|- Ledde möten|Testare, Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden] [Testare | Prov AB | 2017 - 2020 | - Skrev testfall / - Ledde möten]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / - Skrev testfall / - Ledde möten] [Testare | Prov AB | 2017 - 2020 | -]")]
    [InlineData("worse", "an assignment with its own period inside a job", "Arbetslivserfarenhet", "Konsult, Exempel AB 2018 - 2023|*Ledde testarbetet|*Byggde testmiljö|Uppdrag hos Provmyndigheten 2021 - 2022|*Skrev testfall",
        "[Konsult | Exempel AB | 2018 - 2023 | Ledde testarbetet / Byggde testmiljö / Uppdrag hos Provmyndigheten 2021 - 2022 / Skrev testfall]",
        "[Konsult | Exempel AB | 2018 - 2023 | Ledde testarbetet / Byggde testmiljö] [Uppdrag | Provmyndigheten | 2021 - 2022 | Skrev testfall]")]
    [InlineData("worse", "a role and its employer over a unit and a scope", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|Heltid|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / Heltid]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Avdelning Nord | Heltid | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree and its school over a programme and a track", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Samhällsprogrammet|Inriktning ekonomi|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Samhällsprogrammet / Inriktning ekonomi]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Samhällsprogrammet | Inriktning ekonomi | 2009 - 2012 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "a job whose employer opens with a digit", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde, 24-Provbutiken",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | 24-Provbutiken | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Butiksbiträde, 24-Provbutiken]")]
    [InlineData("better", "tasks under a role without an employer", "Arbetslivserfarenhet", "Frilansfotograf|2018 - 2023||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf | - | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]",
        "[Frilansfotograf | - | 2018 - 2023 | Fotograferade bröllop / Redigerade bilder]")]
    [InlineData("worse", "an undated job below a leave", "Arbetslivserfarenhet", "Föräldraledig 2019 - 2020||*Butiksbiträde|*Betahuset",
        "[Föräldraledig | - | 2019 - 2020 | -] [Butiksbiträde | Betahuset | - | -]",
        "[Föräldraledig | - | 2019 - 2020 | Butiksbiträde / Betahuset]")]
    [InlineData("worse", "a role and its employer over a town abroad, below a job", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Oslo, Norge|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Oslo, Norge]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Oslo | Norge | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree and its school over a town abroad, below an education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|London, UK|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | London, UK]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [London | UK | 2009 - 2012 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "an undated header that ends in a comma, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset,|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset, | Kassa | - | Lager]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare, Provhuset, / Kassa / Lager]")]
    [InlineData("worse", "a role and its employer over the scope and the place of work", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid, Distans|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid, Distans]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Heltid | Distans | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree and its school over the programme and its track on one line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Samhällsprogrammet, Ekonomi|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Samhällsprogrammet, Ekonomi]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Samhällsprogrammet | Ekonomi | 2009 - 2012 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "a role and its scope above their team over the employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Heltid|Team Väst|Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Heltid | 2017 - 2020 | Team Väst / Prov AB]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Heltid] [Team Väst | Prov AB | 2017 - 2020 | -]")]
    [InlineData("equal", "a numbered heading no list knows, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Tidigare anställningar||Testare, Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Tidigare anställningar | - | - | -] [Testare | Prov AB | 2017 - 2020 | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Tidigare anställningar] [Testare | Prov AB | 2017 - 2020 | -]")]
    [InlineData("worse", "a placement inside an education", "Utbildning", "Testautomatiserare, Exempelskolan|2018 - 2020|*Kurs i Java|*Kurs i SQL|LIA, Provhuset|2019 - 2020|*Testade betalflöden",
        "[Testautomatiserare | Exempelskolan | 2018 - 2020 | Kurs i Java / Kurs i SQL] {LIA, Provhuset / 2019 - 2020 / Testade betalflöden}",
        "[Testautomatiserare | Exempelskolan | 2018 - 2020 | Kurs i Java / Kurs i SQL] [LIA | Provhuset | 2019 - 2020 | Testade betalflöden]")]
    [InlineData("worse", "a school and a town no list knows below its degree as an item", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015|*Kurs i handel|*Gymnasieexamen|Provgymnasiet, Kista|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Gymnasieexamen] {Provgymnasiet, Kista / 2009 - 2012}",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Gymnasieexamen] [Provgymnasiet | Kista | 2009 - 2012 | -]")]
    [InlineData("worse", "studies abroad inside an education", "Utbildning", "Civilekonom, Exempelskolan 2012 - 2015|*Kurs i handel|*Kurs i juridik|Utbytesstudier, London 2014 - 2015",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Kurs i juridik] {Utbytesstudier, London 2014 - 2015}",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Kurs i handel / Kurs i juridik] [Utbytesstudier | London | 2014 - 2015 | -]")]
    [InlineData("worse", "a degree and its school with the year on the fifth line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*Malmö|*Heltid|*Examen 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | Malmö / Heltid / Examen 2012]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] {Gymnasieexamen / Provgymnasiet / Malmö / Heltid / Examen 2012}")]
    public void ExtractAndSegment_AListWhoseFormDoesNotShowWhatItIs_ReadsAsPinned(
        string than, string shape, string heading, string body, string withoutTheList, string expected)
    {
        shape.ShouldNotBeEmpty();
        than.ShouldBeOneOf("better", "equal", "worse");
        Shown(Read(heading, WithoutTheList(body))).ShouldBe(withoutTheList);
        Shown(Read(heading, body)).ShouldBe(expected);
    }

    private static void ShouldReadAsWithoutTheList(string shape, string heading, string body, string expected)
    {
        shape.ShouldNotBeEmpty();
        Shown(Read(heading, WithoutTheList(body))).ShouldBe(expected);
        Shown(Read(heading, body)).ShouldBe(expected);
    }

    private static string WithoutTheList(string body) => body.Replace("*", string.Empty, StringComparison.Ordinal);

    private static string Shown(ParsedResumeContent content) => string.Join(' ',
    [
        .. content.Experience.Select(e => Entry(e.Title, e.Organization, e.Period, e.Description)),
        .. content.Education.Select(e => Entry(e.Degree, e.Institution, e.Period, e.Description)),
        .. content.Sections.Select(section =>
            "{" + string.Join(" ; ", section.Entries.Select(entry => string.Join(" / ", entry.Lines))) + "}"),
    ]);

    private static string Entry(params string?[] fields) =>
        "[" + string.Join(" | ", fields.Select(field => field?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-")) + "]";

    private static (string? Title, string? Organization, string? Period, string? Description)[] Jobs(string body) =>
        [.. Read("Arbetslivserfarenhet", body).Experience.Select(e => (e.Title, e.Organization, e.Period, e.Description))];

    private static ParsedResumeContent Read(string heading, string body)
    {
        var extraction = PdfPigOpenXmlCvTextExtractor.Extract(
            DocxStoryFixture.Build(string.Concat($"Anna Andersson|{heading}|{body}".Split('|').Select(Paragraph))),
            CvFileKind.Docx, CancellationToken.None);

        return new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvParsingLexiconFixture.Places())
            .Segment(extraction.RawText, extraction.Provenance).Content;
    }

    private static string Paragraph(string line) => line.StartsWith('*')
        ? "<w:p><w:pPr><w:pStyle w:val=\"ListParagraph\"/><w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr></w:pPr>"
            + $"<w:r><w:t>{line[1..]}</w:t></w:r></w:p>"
        : line.Length == 0 ? "<w:p><w:pPr/></w:p>" : $"<w:p><w:r><w:t>{line}</w:t></w:r></w:p>";
}
