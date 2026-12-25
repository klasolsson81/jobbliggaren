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

    [Fact]
    public void ExtractAndSegment_AWordListItemWithAComma_IsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Byggde testmiljö, med hög kvalitet")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Byggde testmiljö, med hög kvalitet")]);

    [Theory]
    [InlineData("Ansvar:|*Budget|*Personal")]
    [InlineData("Ledde testarbetet för tre team.|*Byggde testmiljö|*Skrev testfall")]
    [InlineData("*Byggde testmiljö|*Skrev testfall|Allt i nära samarbete med kunden.")]
    public void ExtractAndSegment_AWordListWithItsLabelOrSentence_IsThatJobsText(string text) =>
        Jobs($"Testledare, Exempel AB|2020 - 2023||{text}||Testare, Prov AB|2017 - 2020").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", text.Replace("*", string.Empty, StringComparison.Ordinal).Replace('|', '\n')),
            ("Testare", "Prov AB", "2017 - 2020", null),
        ]);

    [Fact]
    public void ExtractAndSegment_AWordListUnderARoleWithoutAnEmployer_GivesItNoEmployer() =>
        Jobs("Testledare 2020 - 2023|*Budget|Testare, Prov AB|2017 - 2020")[0]
            .Organization.ShouldBeNull();

    [Fact]
    public void ExtractAndSegment_AWordListAboveASingleLastLine_IsTheTextOfTheJobAbove() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Budget|*Personal|Testare")[0]
            .ShouldBe(("Testledare", "Exempel AB", "2020 - 2023", "Budget\nPersonal"));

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

    [Fact]
    public void ExtractAndSegment_AWordListUnderAnUndatedJob_IsThatJobsText() =>
        Jobs("Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö||Testare, Prov AB||*Skrev testfall|*Ledde ett team")
            .ShouldBe([.. TwoJobs.Select(job => (job.Item1, job.Item2, (string?)null, job.Item4))]);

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
    [InlineData("an undated job above a dated one", "*Testledare|*Exempel AB||Testare, Prov AB|2017 - 2020", "Testledare;Testare")]
    [InlineData("a list of a period alone above an undated job", "*2020 - 2023||*Testare|*Prov AB", ";Testare")]
    [InlineData("an undated job over a sentence", "*Testare|*Prov AB|Jag testade system åt kunder.||Testledare, Exempel AB|2020 - 2023", "Testare;Testledare")]
    [InlineData("a dated header as an item", "*Testledare, Exempel AB 2020 - 2023||*Testare, Prov AB 2017 - 2020", "Testledare;Testare")]
    public void ExtractAndSegment_AWordListItemThatIsAJob_StaysOne(string shape, string body, string titles)
    {
        shape.ShouldNotBeEmpty();
        Jobs(body).Select(job => job.Title ?? string.Empty).ShouldBe(titles.Split(';'));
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
    public void ExtractAndSegment_EducationsWrittenAsAWordList_KeepTheirPeriods(string shape, string body, string town = "")
    {
        shape.ShouldNotBeEmpty();
        var content = Read("Utbildning", body);

        content.Education.Select(education => (education.Degree, education.Institution, education.Period)).ShouldBe(
            [("Civilekonom", "Exempelskolan" + town, "2012 - 2015"), ("Gymnasieexamen", "Provgymnasiet" + town, "2009 - 2012")]);
        content.Sections.ShouldBeEmpty();
    }

    // An education alone in the section, with the marks in the text, as a PDF gives them.
    [Theory]
    [InlineData("• Civilekonom, Exempelskolan|• 2012 - 2015")]
    [InlineData("Civilekonom, Exempelskolan|• 2012 - 2015")]
    public void ExtractAndSegment_AnEducationAndItsPeriodWithMarksInTheText_KeepsThePeriod(string body)
    {
        var content = Read("Utbildning", body);

        content.Education.ShouldHaveSingleItem().Period.ShouldBe("2012 - 2015");
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public void ExtractAndSegment_APeriodBelowTheNextEducationWithMarksInTheText_IsNotTheFirstOnes() =>
        Read("Utbildning", "• Civilekonom, Exempelskolan|• Gymnasieexamen|• 2009 - 2012").Education[0].Period.ShouldBeNull();

    // #2358: an education asks for a list item in five places. A mark that Word draws answers as one in the text does.
    [Theory]
    [InlineData("a dated item under an undated education", "Civilekonom, Exempelskolan|*Kurs i juridik 2014 - 2015|*Kurs i handel")]
    [InlineData("an item that reads as an education", "Civilekonom, Exempelskolan|*Truckutbildning, Provskolan|*Kurs i handel")]
    [InlineData("a school as the first item", "Civilekonom|*Exempelskolan, Göteborg|*Kurs i handel")]
    [InlineData("sentences set apart", "Civilekonom, Exempelskolan|2012 - 2015||*Examensarbete om test.|*Kurser i statistik.")]
    [InlineData("a sentence and items set apart", "Civilekonom, Exempelskolan|2012 - 2015||Läste även på halvfart.|*Kurser i statistik.")]
    [InlineData("sentences above a header", "*Läste på halvfart.|Civilekonom|Exempelskolan|2012 - 2015")]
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

    // Known limit, ADR 0192: an undated job written as two items has the form of two duties.
    [Fact]
    public void ExtractAndSegment_AnUndatedJobAsTwoItemsUnderADatedJob_IsReadAsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testare|*Prov AB")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Testare\nProv AB")]);

    // Known limit, ADR 0192: an undated role as one item has the form of a duty.
    [Fact]
    public void ExtractAndSegment_AnUndatedRoleAsOneItemUnderADatedJob_IsReadAsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Volontär i Röda Korset")
            .ShouldBe([("Testledare", "Exempel AB", "2020 - 2023", "Volontär i Röda Korset")]);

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
