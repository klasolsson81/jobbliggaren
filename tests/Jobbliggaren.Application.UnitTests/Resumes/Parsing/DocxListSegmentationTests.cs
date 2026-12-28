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
            runs, kind, null, new EntryVocabulary(CvParsingLexiconFixture.Load(), CvParsingLexiconFixture.Places()));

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

    // The entry's names are read with its period moved (ADR 0193), so the period is that entry's and the list its text.
    [Theory]
    [InlineData("Testledare, Exempel AB (2020-2023)", "2020-2023")]
    [InlineData("Testledare, Exempel AB (2020 - 2023)", "2020 - 2023")]
    [InlineData("Testledare, Exempel AB (2020 - nu)", "2020 - nu")]
    [InlineData("Testledare, Exempel AB|(2020 - 2023)", "2020 - 2023")]
    [InlineData("Testledare|Exempel AB|(2020 - 2023)", "2020 - 2023")]
    [InlineData("Testledare, Exempel AB (2023)", "2023")]
    [InlineData("2020 - 2023 Testledare, Exempel AB", "2020 - 2023")]
    [InlineData("(2020 - 2023)|Testledare, Exempel AB", "2020 - 2023")]
    [InlineData("*Testledare, Exempel AB (2020 - 2023)", "2020 - 2023")]
    [InlineData("Testledare (2020 - 2023), Exempel AB", "2020 - 2023")]
    public void ExtractAndSegment_AListUnderAJobWithItsPeriodMoved_IsThatJobsText(string header, string period) =>
        Jobs($"{header}||*Testade betalflöden|*Byggde testmiljö||Säljare, Prov AB|2015 - 2018").ShouldBe(
        [
            ("Testledare", "Exempel AB", period, "Testade betalflöden\nByggde testmiljö"),
            ("Säljare", "Prov AB", "2015 - 2018", null),
        ]);

    // The sentence is the section's text (JobRuns), so the job has its names and the list is its text.
    [Fact]
    public void ExtractAndSegment_AListUnderAJobBelowASentence_IsThatJobsText() =>
        Shown(Read("Arbetslivserfarenhet", "Ledde testarbetet.|Testledare|Prov AB|2017 – 2020||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden")).ShouldBe(
            "[Testledare | Prov AB | 2017 – 2020 | Testade betalflöden / Byggde testmiljö / Arbetade nära kunden] {Ledde testarbetet.}");

    // No other period that dates no line says that much, and the list is left as it was.
    [Theory]
    [InlineData("Testledare, Exempel AB 2023", "Exempel AB", "2023")]
    [InlineData("Testledare, Exempel AB|Sommaren 2019", "Exempel AB", null, "Sommaren 2019")]
    [InlineData("Testledare, Exempel AB|2020 till 2023", "Exempel AB", null)]
    [InlineData("Testledare, Exempel AB|HT15 - VT16", "Exempel AB", null, "HT15 - VT16")]
    public void ExtractAndSegment_AListUnderAJobWithItsPeriodInAnotherForm_IsLeftAsItWas(string header, string employer, string? period, string? text = null) =>
        Jobs($"{header}||*Testade betalflöden|*Byggde testmiljö").ShouldBe(
            [("Testledare", employer, period, text), ("Testade betalflöden", "Byggde testmiljö", null, null)]);

    // The jobs below still have their periods first: the list under the first job says nothing about where theirs stand.
    [Fact]
    public void ExtractAndSegment_AListUnderAJobWithItsPeriodMoved_LeavesTheJobsBelowWithTheirPeriodsFirst() =>
        Jobs("Testledare, Exempel AB (2020 - 2023)||*Testade betalflöden|*Byggde testmiljö||2015 - 2018|Säljare, Provhuset||*Sålde kläder|*Skötte kassan|2010 - 2012|Kock, Nordkrogen").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", "Testade betalflöden\nByggde testmiljö"),
            ("Säljare", "Provhuset", "2015 - 2018", "Sålde kläder\nSkötte kassan"),
            ("Kock", "Nordkrogen", "2010 - 2012", null),
        ]);

    // The header is an item of its own there and leaves the education, which has no names to be saved with.
    [Fact]
    public void ExtractAndSegment_AListUnderAnEducationWhoseHeaderIsAnItemBelowThePeriod_IsLeftAsItWas() =>
        ShouldReadAsWithoutTheList(
            "a marked header", "Utbildning", "(2020-2023)|• Civilekonom, Exempelskolan||*Kurs i handel|*Kurs i juridik",
            "[- | - | 2020-2023 | -] [Kurs i handel | Kurs i juridik | - | -] {• Civilekonom, Exempelskolan}");

    // The items over a line and a period are the next job, also under a job with its period moved or with a task list of its own.
    [Theory]
    [InlineData("(2023) Testledare|Provhuset", "Provhuset", "2023", null)]
    [InlineData("Testledare, Exempel AB 2020 - 2023||*Testade betalflöden|Arbetade nära kunden", "Exempel AB", "2020 - 2023", "Testade betalflöden\nArbetade nära kunden")]
    public void ExtractAndSegment_ItemsOverALineAndAPeriod_AreTheNextJob(string job, string employer, string period, string? text) =>
        Jobs($"{job}||*Kock|*Nordkrogen|Heltid, Distans|2012 - 2015").ShouldBe(
            [("Testledare", employer, period, text), ("Kock", "Nordkrogen", "2012 - 2015", "Heltid, Distans")]);

    [Fact]
    public void ExtractAndSegment_AListUnderAnEducationWithItsPeriodInBrackets_IsKeptUnderTheUsersHeading()
    {
        var content = Read("Utbildning", "Civilekonom, Exempelskolan (2012-2015)||*Kurs i handel|*Kurs i juridik");

        content.Education.ShouldHaveSingleItem().Period.ShouldBe("2012-2015");
        content.Sections.ShouldHaveSingleItem().Entries.SelectMany(entry => entry.Lines).ShouldBe(["Kurs i handel", "Kurs i juridik"]);
    }

    // The first line speaks of a period and is no header. The jobs below it still have their periods first.
    [Theory]
    [InlineData("*Mer än tio år inom handel, varav 2015 - 2020 i Norden")]
    [InlineData("*Sommarjobb 2016 och 2017 på olika lager")]
    public void ExtractAndSegment_AnOpeningItemWithAPeriodInIt_LeavesTheJobsBelowWithTheirPeriodsFirst(string opening) =>
        Jobs($"{opening}||2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset")[1..].ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", "Testade betalflöden\nByggde testmiljö"),
            ("Säljare", "Provhuset", "2017 - 2020", null),
        ]);

    // A header as a list item with a year is no plain line, so the section still opens with a period.
    [Fact]
    public void ExtractAndSegment_AHeaderAsAnItemWithAYear_LeavesTheJobsBelowWithTheirPeriodsFirst() =>
        Jobs("*Kock, Betakrogen (2023)||2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|2017 - 2020|Säljare, Provhuset")[1..].ShouldBe(
            [("Testledare", "Exempel AB", "2020 - 2023", "Testade betalflöden"), ("Säljare", "Provhuset", "2017 - 2020", null)]);

    // The tasks above the header belong to the job before, and are not asked for this one's names.
    [Fact]
    public void ExtractAndSegment_AListWithALineUnderAJobBelowTasksInSmallLetters_IsThatJobsText() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*testade flöden|*byggde testmiljö|Säljare, Prov AB|2018 - 2020||*Sålde skor|*Körde truck|Heltid").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", "testade flöden\nbyggde testmiljö"),
            ("Säljare", "Prov AB", "2018 - 2020", "Sålde skor\nKörde truck\nHeltid"),
        ]);

    // A label or a sentence, a detail of any form.
    [Theory]
    [InlineData("*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden varje dag")]
    [InlineData("*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden varje dag.")]
    [InlineData("*Testade betalflöden|*Byggde testmiljö|Verktyg: Azure, Jira")]
    [InlineData("*Testade betalflöden|*Byggde testmiljö|C#, .NET, Azure")]
    [InlineData("*Testade betalflöden|Arbetade nära kunden varje dag|*Kassa")]
    [InlineData("*Byggde testmiljö|*Köpte varor|Heltid")]
    [InlineData("*Köpte varor|*Skötte kassan|Heltid")]
    [InlineData("*Sökte kunder|*Skötte kassan|Heltid")]
    [InlineData("*Skötte kassan|*Ledde ett team|Heltid")]
    [InlineData("*Ledde ett team|*Följde upp avvikelser|Heltid")]
    [InlineData("*Följde upp avvikelser|*Rörde om i grytan|Heltid")]
    [InlineData("*Drövde ut frågor|*Vävde mattor|Heltid")]
    [InlineData("*Körde truck|*Byggde testmiljö|Allt i nära samarbete med kunden.")]
    [InlineData("Arbetsuppgifter:|*Kassa|*Lager|Allt i nära samarbete med kunden.")]
    public void ExtractAndSegment_AListWithALineThatIsNoItem_IsTheTextOfTheJobAbove(string text) =>
        Jobs($"Testledare, Exempel AB|2020 - 2023||{text}||Säljare, Prov AB|2015 - 2018").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", text.Replace("*", "", StringComparison.Ordinal).Replace('|', '\n')),
            ("Säljare", "Prov AB", "2015 - 2018", null),
        ]);

    // Sentences alone are the job's text without the rule, and the list below them is still the job's (ADR 0192 D19 rule 1).
    [Theory]
    [InlineData("*Skötte kassan|*Packade varor", "Säljare, Provhuset", "Provhuset")]
    [InlineData("*Kassa|*Lager", null, null)]
    [InlineData("*Skötte kassan|*Packade varor", "Säljare, Prov AB", "Prov AB")]
    public void ExtractAndSegment_AListBelowAListOfSentences_IsTheTextOfTheJobAbove(string list, string? header, string? employer)
    {
        const string sentences = "*Testade betalflöden.|*Byggde testmiljö.|Arbetade nära kunden.";
        var text = $"{sentences}|{list}".Replace("*", "", StringComparison.Ordinal).Replace('|', '\n');

        Jobs($"Testledare, Exempel AB|2020 - 2023||{sentences}||{list}" + (header is null ? "" : $"|{header}|2015 - 2018")).ShouldBe(
            [("Testledare", "Exempel AB", "2020 - 2023", text), .. header is null ? [] : new (string?, string?, string?, string?)[] { ("Säljare", employer, "2015 - 2018", null) }]);
    }

    // Under an undated job a list can be the next undated job, though the one above has both its names.
    [Fact]
    public void ExtractAndSegment_AListWithALineUnderAnUndatedJobWithBothNames_StaysAJob() =>
        Jobs("Säljare, Provhuset||*Sålde skor|*Körde truck|Heltid").ShouldBe(
            [("Säljare", "Provhuset", null, null), ("Sålde skor", "Körde truck", null, "Heltid")]);

    // The CV would be held back: a name of the job above is longer than one that can be saved.
    [Fact]
    public void ExtractAndSegment_AListWithALineUnderAJobThatCannotBeSaved_StaysAJob()
    {
        const string sentence = "Under min tid på företaget arbetade jag med test av betalflöden åt flera kunder, med ansvar för planering, genomförande och uppföljning av testerna, och jag samarbetade varje vecka med utvecklare, kravställare och förvaltning i tre olika team.";

        Jobs($"2020 - 2023|Exempel AB - {sentence}||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden").ShouldBe(
        [
            (sentence, "Exempel AB", "2020 - 2023", null),
            ("Testade betalflöden", "Byggde testmiljö", null, "Arbetade nära kunden"),
        ]);
    }

    // The first item is a job on one line by its form.
    [Theory]
    [InlineData("Blandade uppdrag - egen firma", "Blandade uppdrag", "egen firma")]
    [InlineData("Blandade uppdrag, egen firma", "Blandade uppdrag", "egen firma")]
    [InlineData("Blandade uppdrag hos familjer", "Blandade uppdrag", "familjer")]
    [InlineData("Testade kort, swish och kontanter", "Testade kort", "swish och kontanter")]
    public void ExtractAndSegment_AListWithALineWhoseFirstItemHoldsTwoFields_StaysAJob(string item, string title, string employer) =>
        Jobs($"Testledare, Exempel AB|2020 - 2023||*{item}|*Lagade mat|Heltid").ShouldBe(
            [("Testledare", "Exempel AB", "2020 - 2023", null), (title, employer, null, "Lagade mat\nHeltid")]);

    // ADR 0193 can read a section with a middle dot twice, and one in a detail is enough for the rule not to be asked.
    [Fact]
    public void ExtractAndSegment_AListWithALineThatHoldsAMiddleDot_IsLeftAsItWas() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Verktyg: Excel · SAP").ShouldBe(
            [("Testledare", "Exempel AB", "2020 - 2023", null), ("Testade betalflöden", "Byggde testmiljö", null, "Verktyg: Excel · SAP")]);

    // The CV's own name is Anna Andersson. Without it the employer would open the entry, and the role above it be left out.
    [Fact]
    public void ExtractAndSegment_AListWithALineUnderAnEmployerWithTheCvsOwnName_IsThatJobsText() =>
        Jobs("Konsultuppdrag:|Anna Andersson AB, Göteborg|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden").ShouldBe(
            [("Konsultuppdrag:", "Anna Andersson AB, Göteborg", "2020 - 2023", "Testade betalflöden\nByggde testmiljö\nArbetade nära kunden")]);

    // A list over a line is left between two readings of a job, so the list below it is asked as on its own.
    [Fact]
    public void ExtractAndSegment_AnUndatedJobAsItemsBelowAListWithALine_StaysAJob() =>
        Jobs("Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden||*Säljare|*Provhuset").ShouldBe(
        [
            ("Testledare", "Exempel AB", "2020 - 2023", "Testade betalflöden\nByggde testmiljö\nArbetade nära kunden"),
            ("Säljare", "Provhuset", null, null),
        ]);

    // #2574: such a section is read twice, with the dot and with a dash for it, and a job there keeps its names only when
    // the list is read the same way both times. The list is read as it was before Word's marks were known.
    [Theory]
    [InlineData("a year on the header", "Arbetslivserfarenhet", "Montör · Exempel AB 2023||*Monterade kablar|*Testade anläggningar||Testledare · Nordprov AB|2018 - 2022",
        "[Montör | Exempel AB | 2023 | -] [Monterade kablar | Testade anläggningar | - | -] [Testledare | Nordprov AB | 2018 - 2022 | -]")]
    [InlineData("a year on the header over one item", "Arbetslivserfarenhet", "Montör · Exempel AB 2023||*Monterade kablar",
        "[Montör | Exempel AB | 2023 | -] [Monterade kablar | - | - | -]")]
    [InlineData("a year on an education's header", "Utbildning", "Kandidatexamen · Exempeluniversitetet 2018||*Kurs i handel|*Kurs i juridik",
        "[Kandidatexamen | Exempeluniversitetet | 2018 | -] [Kurs i handel | Kurs i juridik | - | -]")]
    [InlineData("a dot below the list", "Arbetslivserfarenhet", "Montör · Exempel AB|2020 - 2023||*Monterade kablar|*Testade anläggningar|Verktyg: Excel · SAP",
        "[Montör | Exempel AB | 2020 - 2023 | -] [Monterade kablar | Testade anläggningar | - | Verktyg: Excel · SAP]")]
    [InlineData("a customer below the list", "Arbetslivserfarenhet", "Montör · Exempel AB|2020 - 2023||*Monterade kablar|*Testade anläggningar|Arbetade åt Provhuset",
        "[Montör | Exempel AB | 2020 - 2023 | -] [Monterade kablar | Testade anläggningar | - | Arbetade åt Provhuset]")]
    [InlineData("a year below the list", "Arbetslivserfarenhet", "Montör · Exempel AB|2020 - 2023||*Monterade kablar|*Testade anläggningar|Under 2021 byttes systemet",
        "[Montör | Exempel AB | 2020 - 2023 | -] [Monterade kablar | Testade anläggningar | - | Under 2021 byttes systemet]")]
    public void ExtractAndSegment_AWordListInASectionWithADottedHeader_LeavesTheHeaderRead(
        string shape, string heading, string body, string expected) =>
        ShouldReadAsWithoutTheList(shape, heading, body, expected);

    [Fact]
    public void ExtractAndSegment_AWordListUnderADottedHeaderWithAPeriod_IsItsTextBesideOneWithAYear() =>
        Jobs("Montör · Exempel AB 2020 – 2023||*Testade betalflöden|*Byggde testmiljö||Receptionist · Beta AB 2019||*Bokade möten|*Svarade i telefon")
            .Take(2).ShouldBe(
            [
                ("Montör", "Exempel AB", "2020 – 2023", "Testade betalflöden\nByggde testmiljö"),
                ("Receptionist", "Beta AB", "2019", null),
            ]);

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

    // The fields of each entry, and in braces the lines kept under the user's heading. Where the vocabularies or the form
    // of the lines show what an item is, a Word list reads as the same lines without one. That is not always a complete
    // reading: a period no pattern reads is in no period field in either.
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
    [InlineData("a summer job as items", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde|*Betahuset|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | - | Sommaren 2019]")]
    [InlineData("a summer job as items with its town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Butiksbiträde|*Betahuset|*Malmö|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | - | Malmö / Sommaren 2019]")]
    [InlineData("an undated job as items over a sentence", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|Jag sålde skor.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Jag sålde skor.]")]
    [InlineData("an undated job of two words as items over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Vikarierande säljare|*Provhuset|Jag sålde skor",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Vikarierande säljare | Provhuset | - | Jag sålde skor]")]
    [InlineData("an undated employer of two words over its role and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Röda Korset|*Ideell volontär|Jag sålde skor",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Röda Korset | Ideell volontär | - | Jag sålde skor]")]
    [InlineData("an undated role as an item over its employer and its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Vikarierande säljare|Provhuset|*Sålde skor|*Skötte kassan",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Vikarierande säljare | Provhuset | - | Sålde skor / Skötte kassan]")]
    [InlineData("an undated role with a colon over its employer and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare:|*Provhuset|Sålde skor",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare: | Provhuset | - | Sålde skor]")]
    [InlineData("a role and its employer in small letters over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Personlig assistent|*egen firma|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Personlig assistent | egen firma | - | Jag trivdes]")]
    [InlineData("a role over a task and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Volontär i kaféet|*Sålde lotter|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Volontär i kaféet | Sålde lotter | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kyrkoherde i vikariat|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kyrkoherde i vikariat | Provhuset | - | Jag trivdes]")]
    [InlineData("a role in English over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Trade marketing manager|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Trade marketing manager | Provhuset | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line, Fogde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Fogde i vikariat|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Fogde i vikariat | Provhuset | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line, Herde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Herde i vikariat|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Herde i vikariat | Provhuset | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line, Garde manger", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Garde manger|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Garde manger | Provhuset | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line, Arcade manager", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Arcade manager|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arcade manager | Provhuset | - | Jag trivdes]")]
    [InlineData("a role that ends as a verb does over a line, Upgrade manager", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Upgrade manager|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Upgrade manager | Provhuset | - | Jag trivdes]")]
    [InlineData("an undated job under an undated one with a course and its terms", "Arbetslivserfarenhet", "Testledare, Exempel AB|Kurs HT15 - VT16||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | Kurs HT15 - VT16] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with two years in a detail", "Arbetslivserfarenhet", "Testledare, Exempel AB|Projekt 2019 och 2020||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | Projekt 2019 och 2020] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with a period far below its header", "Arbetslivserfarenhet", "Testledare, Exempel AB|Arbetade med test|Arbetade med drift|Arbetade med stöd|Sommaren 2019||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | Arbetade med test / Arbetade med drift / Arbetade med stöd / Sommaren 2019] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated education below a course with its year", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Uppsats om handel 2015||*Gymnasieexamen|*Provgymnasiet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Uppsats om handel | - | 2015 | -] [Gymnasieexamen | Provgymnasiet | - | -]")]
    [InlineData("a role as one item over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Personlig assistent|hos privat arbetsgivare",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Personlig assistent | hos privat arbetsgivare | - | -]")]
    [InlineData("an undated education as items over a line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Tekniskt basår|*Provskolans vuxenutbildning|Läste ekonomi",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Tekniskt basår | Provskolans vuxenutbildning | - | Läste ekonomi]")]
    [InlineData("an undated job under an undated one with a year in its text", "Arbetslivserfarenhet", "Testledare, Exempel AB|Kurs i Office 2016||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | Kurs i Office 2016] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with a period in a sentence", "Arbetslivserfarenhet", "Testledare, Exempel AB|Ledde 2019 - 2020 ett team.||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | 2019 - 2020 | Ledde 2019 - 2020 ett team.] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with a term on its fifth line", "Arbetslivserfarenhet", "Testledare|Exempel AB|Göteborg|Heltid|Projekt HT15 - VT16||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | Göteborg / Heltid / Projekt HT15 - VT16] [Säljare | Provhuset | - | -]")]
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
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | 2015 - 2018 | Malmö / Heltid]")]
    [InlineData("a summer job as items with the summer on the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*Sommaren 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Heltid / Sommaren 2019]")]
    [InlineData("an education as items with short terms", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*HT09 - VT12",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | HT09 - VT12]")]
    [InlineData("an education as items with terms and years in one word", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|*HT2009 - VT2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | HT2009 - VT2012]")]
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
    [InlineData("a role and its employer over a client with a full stop", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Uppdrag, Provkommunen.|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Uppdrag, Provkommunen.]")]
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
    [InlineData("a role under its employer and town, with the next role above its own employer", "Arbetslivserfarenhet", "Exempel AB, Göteborg 2020 - 2023|*Testledare|*Testare|Prov AB, Malmö|2017 - 2020|*Skrev testfall.",
        "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | -] [Testare | Prov AB, Malmö | 2017 - 2020 | Skrev testfall.]")]
    [InlineData("the same with sentences between the roles", "Arbetslivserfarenhet", "Exempel AB, Göteborg 2020 - 2023|*Testledare|*Ledde testarbetet.|*Byggde testmiljö.|*Testare|Prov AB, Malmö|2017 - 2020|*Skrev testfall.",
        "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | Ledde testarbetet. / Byggde testmiljö.] [Testare | Prov AB, Malmö | 2017 - 2020 | Skrev testfall.]")]
    [InlineData("a role and its employer over the scope, a dash and the town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid - Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid - Göteborg]")]
    [InlineData("a role and its employer over two labelled lines", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Omfattning: Heltid|Avdelning: Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Omfattning: Heltid / Avdelning: Nord]")]
    [InlineData("a role and its employer over a scope and a labelled unit", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid|Avdelning: Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid / Avdelning: Nord]")]
    [InlineData("a role and its employer over a labelled scope and a unit", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Omfattning: Heltid|Avdelning Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Omfattning: Heltid / Avdelning Nord]")]
    [InlineData("a degree and its school over a programme and the points", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Samhällsprogrammet|240 hp, heltid|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Samhällsprogrammet / 240 hp, heltid]")]
    [InlineData("a sentence over the education's label, all of them items", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Examensarbete om testautomation.|*Kurser:|*Statistik|*Juridik||Gymnasieexamen, Provgymnasiet|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | Examensarbete om testautomation. / Kurser: / Statistik / Juridik] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | -]")]
    [InlineData("a degree and its school over the period and the points, the period first", "Utbildning", "2012 - 2015|Civilekonom, Exempelskolan||*Gymnasieexamen|*Provgymnasiet|2009 - 2012|240 hp, heltid",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | 240 hp, heltid]")]
    [InlineData("a role and its employer over the period and a detail, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Butiksbiträde|*Betahuset|2017 - 2020|Kassa, lager och kundservice",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | 2017 - 2020 | Kassa, lager och kundservice]")]
    [InlineData("a role and its employer over the period and a sentence, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Butiksbiträde|*Betahuset|2017 - 2020|Ansvarade för test på Provkontoret.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | Betahuset | 2017 - 2020 | Ansvarade för test på Provkontoret.]")]
    [InlineData("a role over the period and its employer, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testare|2017 - 2020|Prov AB, Göteborg",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | - | 2017 - 2020 | Prov AB, Göteborg]")]
    [InlineData("a job as items with its period in a month and a short year, in words", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*jan 15 till mars 18",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | jan 15 till mars 18]")]
    [InlineData("a job as items with its period in a season and a short year with a space", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Hösten 09",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Hösten 09]")]
    [InlineData("a job as items with its period in figures alone", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*06/15 - 08/18",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | 06/15 - 08/18]")]
    [InlineData("a job as items with its period in two short years", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*15-18",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | 15-18]")]
    [InlineData("a job as items with two years on the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*2015 till 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Heltid]")]
    [InlineData("a degree with a full stop over an institute no list knows", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Kandidatexamen i ekonomi.|*Provinstitutet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Kandidatexamen i ekonomi. | Provinstitutet | - | -]")]
    [InlineData("a job as items with its year on the fourth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Slutade 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Slutade 2019]")]
    [InlineData("a job as items with a slash period on the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*2015/01 - nu",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Malmö / Heltid]")]
    [InlineData("a job as items with its period inside the fifth line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Malmö|*Heltid|*Anställd 2015 - nu på Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | 2015 - nu | Malmö / Heltid / Anställd 2015 - nu på Provhuset]")]
    [InlineData("a role and its employer over a labelled team and a scope", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning: Väst|Heltid|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning: Väst / Heltid]")]
    [InlineData("an undated header with a dash and a full stop, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare - Provhuset.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset. | - | Kassa / Lager]")]
    [InlineData("an undated header with an at sign and a full stop, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare @ Provhuset.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset. | - | Kassa / Lager]")]
    [InlineData("a role that ends as a verb does over a line, Kronofogde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kronofogde i vikariat|*Provhuset|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kronofogde i vikariat | Provhuset | - | Jag trivdes]")]
    [InlineData("the same over a task, Garde manger", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Garde manger|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Garde manger | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Arcade manager", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Arcade manager|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arcade manager | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Kronofogde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kronofogde i vikariat|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kronofogde i vikariat | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Fogde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Fogde i vikariat|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Fogde i vikariat | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Kyrkoherde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kyrkoherde i vikariat|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kyrkoherde i vikariat | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Herde i vikariat", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Herde i vikariat|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Herde i vikariat | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Trade marketing manager", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Trade marketing manager|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Trade marketing manager | Arbetade i två år | - | -]")]
    [InlineData("a label over a job without a role, over a list", "Arbetslivserfarenhet", "Konsultuppdrag:|Exempel AB, Göteborg|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden",
        "[- | Exempel AB, Göteborg | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Arbetade nära kunden] {Konsultuppdrag:}")]
    [InlineData("a role with a comma over its employer and town, over a list", "Arbetslivserfarenhet", "Testledare,|Exempel AB, Göteborg|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden",
        "[- | Exempel AB, Göteborg | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Arbetade nära kunden] {Testledare,}")]
    [InlineData("a labelled role over its employer and town, over a list", "Arbetslivserfarenhet", "Titel: Testledare|Exempel AB, Göteborg|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden",
        "[- | Exempel AB, Göteborg | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Arbetade nära kunden] {Titel: Testledare}")]
    [InlineData("a sentence over a job without a role, over a list", "Arbetslivserfarenhet", "Jag arbetade som konsult.|Exempel AB, Göteborg|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden",
        "[- | Exempel AB, Göteborg | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Arbetade nära kunden] {Jag arbetade som konsult.}")]
    [InlineData("a sentence over a job without an employer, over a list", "Arbetslivserfarenhet", "Jag arbetade som konsult.|Frilansfotograf, Göteborg|2020 - 2023||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Frilansfotograf | Göteborg | 2020 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden] {Jag arbetade som konsult.}")]
    [InlineData("an undated header with a full stop and an employer in small letters, over tasks and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma.|*Lagade mat|*Planerade inköp|Heltid",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma. | - | Lagade mat / Planerade inköp / Heltid]")]
    [InlineData("an undated role and its place with a colon, over tasks and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Extrajobb i butik:|*Lagade mat|*Planerade inköp|Heltid",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Extrajobb i butik: | Lagade mat | - | Planerade inköp / Heltid]")]
    [InlineData("the same over a task, Upgrade manager", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Upgrade manager|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Upgrade manager | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, avantgarde in one word", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Avantgarde teater|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Avantgarde teater | Arbetade i två år | - | -]")]
    [InlineData("the same over a task, Façade engineer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Façade engineer|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Façade engineer | Arbetade i två år | - | -]")]
    [InlineData("an employer that opens as a verb does, over a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Förenade bostäder AB|Arbetade i receptionen",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arbetade i receptionen | Förenade bostäder AB | - | -]")]
    [InlineData("a label over tasks and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Arbetsuppgifter:|*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden varje dag||Säljare, Prov AB|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arbetsuppgifter: | Testade betalflöden | - | Byggde testmiljö / Arbetade nära kunden varje dag] [Säljare | Prov AB | 2015 - 2018 | -]")]
    [InlineData("the same over a task, Facade engineer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Facade engineer|Arbetade i två år",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Facade engineer | Arbetade i två år | - | -]")]
    [InlineData("a role that opens as a verb and its employer over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Blandade uppdrag|*Provbemanning|Lager och kassa",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Blandade uppdrag | Provbemanning | - | Lager och kassa]")]
    [InlineData("a trade name over its employer and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Fairtrade ambassadör|*Provbutiken|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Fairtrade ambassadör | Provbutiken | - | Jag trivdes]")]
    [InlineData("a role with a number over its employer and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Fjärde maskinist|*Provrederiet|Jag trivdes",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Fjärde maskinist | Provrederiet | - | Jag trivdes]")]
    [InlineData("a work place as one item over its employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Jobbade i butik|Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Jobbade i butik | Provhuset | - | -]")]
    [InlineData("a work place as an item over its employer and a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Jobbade i butik|*Provhuset|Heltid",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Jobbade i butik | Provhuset | - | Heltid]")]
    [InlineData("a role after its verb over its employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Arbetade som vårdbiträde|Exempels kommun",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arbetade som vårdbiträde | Exempels kommun | - | -]")]
    [InlineData("a role after its verb over its employer and a sentence", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Jobbade som kock|Provkrogen|Ansvarade för varmköket.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Jobbade som kock | Provkrogen | - | Ansvarade för varmköket.]")]
    [InlineData("a role after its verb over a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Arbetade som vårdbiträde|Hjälpte brukare i hemmet",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Arbetade som vårdbiträde | Hjälpte brukare i hemmet | - | -]")]
    [InlineData("two tasks over an employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Exempels kommun",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Exempels kommun]")]
    [InlineData("an employer and its role in small letters over a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Skövde kommun, undersköterska|Arbetade i hemtjänsten",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [undersköterska | Skövde kommun | - | Arbetade i hemtjänsten]")]
    [InlineData("an employer over its role", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Skövde kommun|Vårdbiträde",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Vårdbiträde | Skövde kommun | - | -]")]
    [InlineData("an employer named after its town over a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Skövde bostäder|Arbetade i receptionen",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Skövde bostäder | Arbetade i receptionen | - | -]")]
    [InlineData("a sentence over a task for an organisation", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Jobbade i flera projekt.|*Byggde system åt Prov AB|*Testade betalflöden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Jobbade i flera projekt. | Byggde system åt Prov AB | - | Testade betalflöden]")]
    [InlineData("what a student did, over a line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Studerade ekonomi|*Testade modeller|Distans",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Studerade ekonomi | Testade modeller | - | Distans]")]
    [InlineData("a job without an employer over its tasks and a line", "Arbetslivserfarenhet", "Frilansfotograf|2018 - 2023||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Frilansfotograf | - | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden]")]
    [InlineData("a job with its scope for an employer, over its tasks and a line", "Arbetslivserfarenhet", "Frilansfotograf, heltid|2018 - 2023||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Frilansfotograf | heltid | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden]")]
    [InlineData("a job with a town for its employer, over its tasks and a line", "Arbetslivserfarenhet", "Frilansfotograf, Göteborg|2018 - 2023||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Frilansfotograf | Göteborg | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden]")]
    [InlineData("a job over its period and employer, over its tasks and a line", "Arbetslivserfarenhet", "Testledare|2018 - 2023|Exempel AB||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Testledare | - | 2018 - 2023 | Exempel AB] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden]")]
    [InlineData("tasks over a line that is no item, under a period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB (2020 - 2023)||*Testade betalflöden|*Byggde testmiljö|Arbetade nära kunden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Arbetade nära kunden]")]
    [InlineData("an undated job over a line, under a period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB (2020 - 2023)||*Blandade uppdrag|*Tilde design|Heltid",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Blandade uppdrag | Tilde design | - | Heltid]")]
    [InlineData("a job without an employer over its tasks, Frilansfotograf (2018–2023)", "Arbetslivserfarenhet", "Frilansfotograf (2018–2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf | - | 2018–2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("a job without an employer over its tasks, Frilansfotograf (2018 - 2023)", "Arbetslivserfarenhet", "Frilansfotograf (2018 - 2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf (2018 | 2023) | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("a job without an employer over its tasks, Frilansfotograf (HT15 - VT18)", "Arbetslivserfarenhet", "Frilansfotograf (HT15 - VT18)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf (HT15 | VT18) | - | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("a job without an employer over its tasks, Frilansfotograf over (2018–2023)", "Arbetslivserfarenhet", "Frilansfotograf|(2018–2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf | (2018–2023) | 2018–2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("a job without an employer over its tasks, 2018–2023 Frilansfotograf", "Arbetslivserfarenhet", "2018–2023 Frilansfotograf||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf | - | 2018–2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("undated jobs under a line that speaks of them, Extrajobb 2018–2020 i olika butiker", "Arbetslivserfarenhet", "Extrajobb 2018–2020 i olika butiker||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[Extrajobb 2018–2020 i olika butiker | - | 2018–2020 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]")]
    [InlineData("undated jobs under a line that speaks of them, Extrajobb sommaren 2019", "Arbetslivserfarenhet", "Extrajobb sommaren 2019||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[Extrajobb sommaren | - | 2019 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]")]
    [InlineData("undated jobs under a period with its scope", "Arbetslivserfarenhet", "2020 - 2023 (Heltid)||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[- | - | 2020 - 2023 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]")]
    [InlineData("undated jobs under a period between two months", "Arbetslivserfarenhet", "Sept - Dec 2019||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[Sept | Dec | 2019 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]")]
    [InlineData("undated jobs under a period with a capital", "Arbetslivserfarenhet", "Sept-Dec 2019||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[Sept-Dec | - | 2019 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]")]
    [InlineData("a job with a town for its employer over its tasks", "Arbetslivserfarenhet", "Frilansfotograf, Göteborg (2018 - 2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf, Göteborg (2018 | 2023) | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("a job with its scope for an employer over its tasks", "Arbetslivserfarenhet", "Frilansfotograf, heltid (2018 - 2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Frilansfotograf, heltid (2018 | 2023) | 2018 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("an undated job under a period with its scope in the brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB (2020 - 2023, heltid)||*Säljare|*Provhuset",
        "[Testledare, Exempel AB (2020 | 2023, heltid) | 2020 - 2023 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a bare year first", "Arbetslivserfarenhet", "2023 Testledare, Exempel AB||*Säljare|*Provhuset",
        "[2023 Testledare | Exempel AB | 2023 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a period between the role and its workplace", "Arbetslivserfarenhet", "Testledare (2020 - 2023) på Exempel AB||*Säljare|*Provhuset",
        "[Testledare (2020 | 2023) på Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a line above the header", "Arbetslivserfarenhet", "Uppdrag hos kund|Testledare, Exempel AB (2020 - 2023)||*Säljare|*Provhuset",
        "[Uppdrag | kund | 2020 - 2023 | Testledare, Exempel AB (2020 - 2023)] [Säljare | Provhuset | - | -]")]
    [InlineData("a role over its town and period over its tasks", "Arbetslivserfarenhet", "Testledare|Göteborg (2020 - 2023)||*Fotograferade bröllop|*Redigerade bilder",
        "[Testledare | Göteborg (2020 - 2023) | 2020 - 2023 | -] [Fotograferade bröllop | Redigerade bilder | - | -]")]
    [InlineData("undated jobs under a year and a line that speaks of them", "Arbetslivserfarenhet", "Extrajobb, olika butiker 2019||*Säljare|*Provhuset",
        "[Extrajobb | olika butiker | 2019 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a role over its period and scope", "Arbetslivserfarenhet", "Frilansfotograf|2020 - 2023, heltid||*Säljare|*Provhuset",
        "[Frilansfotograf | 2020 - 2023, heltid | 2020 - 2023 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("the next job's role and employer on two lines below a list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Säljare|Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Säljare / Provhuset]")]
    [InlineData("undated jobs under a season for a role", "Arbetslivserfarenhet", "Sommaren, Provhuset 2019||*Säljare|*Betahuset",
        "[Sommaren | Provhuset | 2019 | -] [Säljare | Betahuset | - | -]")]
    [InlineData("an undated job under one below a sentence with a period in it", "Arbetslivserfarenhet", "Under 2015 - 2020 arbetade jag i Norden.|Testledare, Exempel AB||*Säljare|*Provhuset",
        "[Under 2015 | 2020 arbetade jag i Norden. | 2015 - 2020 | Testledare, Exempel AB] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a role over a line with a period and a comma", "Arbetslivserfarenhet", "Testledare|Exempel AB 2019 - 2020,||*Säljare|*Provhuset",
        "[Testledare | - | 2019 - 2020 | Exempel AB 2019 - 2020,] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a role over a period between two months", "Arbetslivserfarenhet", "Testledare|Sept-Dec 2019||*Säljare|*Provhuset",
        "[Testledare | Sept-Dec 2019 | - | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under a role over a line with a period in it", "Arbetslivserfarenhet", "Testledare|Ledde 2019 - 2020 ett team||*Säljare|*Provhuset",
        "[Testledare | Ledde 2019 - 2020 ett team | 2019 - 2020 | -] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail Ledde 2019 - 2020 ett team i Malmö", "Arbetslivserfarenhet", "Testledare, Exempel AB|Ledde 2019 - 2020 ett team i Malmö||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | 2019 - 2020 | Ledde 2019 - 2020 ett team i Malmö] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail 2019 - 2020 ledde jag ett team", "Arbetslivserfarenhet", "Testledare, Exempel AB|2019 - 2020 ledde jag ett team||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | 2019 - 2020 | 2019 - 2020 ledde jag ett team] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail Tog emot 1500-2000 kunder per dag", "Arbetslivserfarenhet", "Testledare, Exempel AB|Tog emot 1500-2000 kunder per dag||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | 1500-2000 | Tog emot 1500-2000 kunder per dag] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail 031-123 45 67", "Arbetslivserfarenhet", "Testledare, Exempel AB|031-123 45 67||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | 031-123 45 67] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail kurs HT15 - VT16", "Arbetslivserfarenhet", "Testledare, Exempel AB|kurs HT15 - VT16||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | kurs HT15 - VT16] [Säljare | Provhuset | - | -]")]
    [InlineData("an undated job under an undated one with the detail budget 2019 och 2020", "Arbetslivserfarenhet", "Testledare, Exempel AB|budget 2019 och 2020||*Säljare|*Provhuset",
        "[Testledare | Exempel AB | - | budget 2019 och 2020] [Säljare | Provhuset | - | -]")]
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
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2012 - 2014 | 2010 - 2012 Säljare, Provbutiken]")]
    [InlineData("an assignment inside a job whose own period is not read", "Arbetslivserfarenhet", "Testledare|Exempelbutiken|Sommaren 2020|*Testade betalflöden|*Byggde testmiljö|Testledning, Provkunden 2021 - 2022",
        "[Testledare | Exempelbutiken | 2021 - 2022 | Sommaren 2020 / Testade betalflöden / Byggde testmiljö / Testledning, Provkunden 2021 - 2022]")]
    [InlineData("a school and its period under a degree and its subject", "Utbildning", "Kandidatexamen, ekonomi|*Exempelskolan 2012 - 2015",
        "[Kandidatexamen | ekonomi | 2012 - 2015 | Exempelskolan 2012 - 2015]")]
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
    [InlineData("a job as items with its period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Prov AB (2015 - 2018)",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Prov AB (2015 - 2018) | 2015 - 2018 | -]")]
    [InlineData("a job with its period and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma 2015-2018:|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma 2015-2018: | 2015-2018 | Lagade mat / Planerade inköp]")]
    [InlineData("a job with its terms and a colon, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma HT09 - VT12:|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma HT09 - VT12: | - | Lagade mat / Planerade inköp]")]
    [InlineData("a role and its scope over the employer and its team", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Heltid|Prov AB|Avdelning Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Heltid | 2017 - 2020 | Prov AB / Avdelning Nord]")]
    [InlineData("a role under its employer and town, over a task that ends in no mark and the next employer", "Arbetslivserfarenhet", "Exempel AB, Göteborg 2020 - 2023|*Testledare|*Ledde testarbetet.|*Byggde testmiljö|Prov AB, Malmö|2017 - 2020|*Skrev testfall.",
        "[Testledare | Exempel AB, Göteborg | 2020 - 2023 | Ledde testarbetet.] [Byggde testmiljö | Prov AB, Malmö | 2017 - 2020 | Skrev testfall.]")]
    [InlineData("an undated header with a colon and an employer no list knows, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset: | Kassa | - | Lager]")]
    [InlineData("an undated header with a full stop and an employer the lists know, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare hos Prov AB.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare hos Prov AB. | Kassa | - | Lager]")]
    [InlineData("an undated header that ends in a comma, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset,|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset, | Kassa | - | Lager]")]
    [InlineData("a job whose header ends in an abbreviation, over its employer", "Arbetslivserfarenhet", "Inköpare, kök m.m. 2020 - 2023|*Provhuset|*Köpte in varor|*Skötte lagret|Säljare, Betahuset 2015 - 2018",
        "[Inköpare, kök m.m. | Provhuset | 2020 - 2023 | Köpte in varor / Skötte lagret / Säljare, Betahuset 2015 - 2018]")]
    [InlineData("a header that ends in a year, over its period", "Arbetslivserfarenhet", "Testledare, Exempelbutiken|2012 - 2015|*Testade betalflöden|*Byggde testmiljö|Säljare, Betahuset 2010|2006 - 2009",
        "[Testledare | Exempelbutiken | 2012 - 2015 | Testade betalflöden / Byggde testmiljö / Säljare, Betahuset 2010]")]
    [InlineData("a header with a colon under its period, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset:|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2017 - 2020 | Säljare, Provhuset: / Kassa / Lager]")]
    [InlineData("a leave with a full stop under its period, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Föräldraledig, heltid.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2017 - 2020 | Föräldraledig, heltid.]")]
    [InlineData("a sentence under its period, the period first", "Utbildning", "2012 - 2015|Civilekonom, Exempelskolan||*Kurs i handel|2009 - 2012|Läste på halvfart.",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Kurs i handel | - | 2009 - 2012 | Läste på halvfart.]")]
    [InlineData("a sentence over an organisation", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Ledde möten.|*Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Ledde möten. | Prov AB | - | -]")]
    [InlineData("a sentence over an item, below an education", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||Läste även på halvfart.|*Kurser i statistik",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Läste även på halvfart. | Kurser i statistik | - | -]")]
    [InlineData("a header with its year and a full stop, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare hos Provhuset 2019.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare hos Provhuset 2019. | Kassa | 2019 | Lager]")]
    [InlineData("a leave with its period above a header over two lines", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa|*Lager|Föräldraledig 2019 - 2020|Säljare|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kassa | Lager | 2019 - 2020 | Föräldraledig 2019 - 2020 / Säljare]")]
    [InlineData("an employer over its role, below a list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa|*Lager|Prov AB|Säljare|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kassa | Lager | 2015 - 2018 | Prov AB / Säljare]")]
    [InlineData("a header that ends in a year, under its period, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2017 - 2020 | Säljare, Provhuset 2018]")]
    [InlineData("a header that ends in a year, under its period and directly below a list", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare, Provhuset 2018]")]
    [InlineData("an education that ends in a year, under its period, the period first", "Utbildning", "2012 - 2015|Civilekonom, Exempelskolan|*Kurs i handel|*Kurs i juridik|2009 - 2012|Kandidatexamen, Provskolan 2013",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] {Kurs i handel / Kurs i juridik / 2009 - 2012 / Kandidatexamen, Provskolan 2013}")]
    [InlineData("a header under its period with a period of its own", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset 2018 - 2019",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare, Provhuset 2018 - 2019]")]
    [InlineData("a school over a role that ends in a year", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Exempeluniversitetet|Lärare 2016|2012 - 2015",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2012 - 2015 | Exempeluniversitetet / Lärare 2016]")]
    [InlineData("a role over its employer that ends in a year", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Testare|Prov AB 2016|2012 - 2015",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2012 - 2015 | Testare / Prov AB 2016]")]
    [InlineData("a list under an assignment and its client with a colon", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Uppdrag hos Provmyndigheten:|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Uppdrag hos Provmyndigheten: | Testade betalflöden | - | Byggde testmiljö]")]
    [InlineData("a list under a sentence that ends in a known employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Ledde testarbetet på Exempel AB.|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Ledde testarbetet på Exempel AB. | Testade betalflöden | - | Byggde testmiljö]")]
    [InlineData("a list with a tools line under a label, above another job", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|Arbetsuppgifter:|*Testade betalflöden|*Byggde testmiljö|*Java, Azure|Säljare, Provhuset|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Arbetsuppgifter: / Testade betalflöden / Byggde testmiljö / Java, Azure / Säljare, Provhuset]")]
    [InlineData("a list with a tools line under a sentence, above another job", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|Ledde testarbetet för tre team.|*Testade betalflöden|*Byggde testmiljö|*Excel, Word|Säljare, Provhuset|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Ledde testarbetet för tre team. / Testade betalflöden / Byggde testmiljö / Excel, Word / Säljare, Provhuset]")]
    [InlineData("a list above a period over an employer and its town", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Prov AB, Göteborg",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Prov AB, Göteborg]")]
    [InlineData("one task under a label, above the next period", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|Arbetsuppgifter:|*Testade betalflöden|2017 - 2020|Säljare, Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | Arbetsuppgifter: / Testade betalflöden / Säljare, Provhuset]")]
    [InlineData("tasks over a sentence, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Byggde testmiljö|*Skrev testfall|Allt i nära samarbete med kunden.",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Byggde testmiljö | Skrev testfall | - | Allt i nära samarbete med kunden.]")]
    [InlineData("tasks of one word over a line that is no item", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa|*Lager|Arbetade nära kunden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kassa | Lager | - | Arbetade nära kunden]")]
    [InlineData("a task over an undated role and its employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|Säljare|Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Säljare | - | Provhuset]")]
    [InlineData("a role over its tasks", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Testade betalflöden | - | Byggde testmiljö]")]
    [InlineData("a task over a role and its employer on one line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|Säljare hos Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Säljare hos Prov AB | - | -]")]
    [InlineData("an undated job under a sentence with a dash and a year, read as a job", "Arbetslivserfarenhet", "Har arbetat i handel - Mest i Malmö sedan 2019.|Testledare, Exempel AB||*Säljare|*Provhuset",
        "[Har arbetat i handel | Mest i Malmö sedan 2019. | 2019 | Testledare, Exempel AB] [Säljare | Provhuset | - | -]")]
    [InlineData("tasks over a line of tools", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Java, Azure",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | - | Java, Azure]")]
    [InlineData("tasks that open with a noun over a line that is no item", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Ansvar för kassan|*Planering av inköp|Arbetade nära kunden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Ansvar för kassan | Planering av inköp | - | Arbetade nära kunden]")]
    [InlineData("courses over a line that is no item", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Kurs i handel|*Kurs i juridik|Läste på distans",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Kurs i handel | Kurs i juridik | - | Läste på distans]")]
    [InlineData("a list under a sentence with a dash and a capital letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Ansvar för drift - Azure och nätverk.|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Ansvar för drift | Azure och nätverk. | - | Testade betalflöden / Byggde testmiljö]")]
    [InlineData("a header under its period with a period of its own and words in brackets", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset 2018 - 2019 (vikariat)",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2017 - 2020 | Säljare, Provhuset 2018 - 2019 (vikariat)]")]
    [InlineData("the same directly below a list", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB|*Testade betalflöden|*Byggde testmiljö|2017 - 2020|Säljare, Provhuset 2018 - 2019 (vikariat)",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare, Provhuset 2018 - 2019 (vikariat)]")]
    [InlineData("an education under its period with a period of its own and words in brackets", "Utbildning", "2012 - 2015|Civilekonom, Exempelskolan||*Kurs i handel|*Kurs i juridik|2009 - 2012|Kandidatexamen, Provskolan 2010 - 2011 (distans)",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Kurs i handel | Kurs i juridik | 2009 - 2012 | -] {Kandidatexamen, Provskolan 2010 - 2011 (distans)}")]
    [InlineData("a task with a year as the fifth item, over an employer with its town and period", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|*Skrev testfall|*Ledde möten|*Bytte system 2019|Prov AB, Göteborg 2015 - 2018|Säljare",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2015 - 2018 | Skrev testfall / Ledde möten / Bytte system 2019 / Prov AB, Göteborg 2015 - 2018 / Säljare]")]
    [InlineData("a task with a year as the fifth item, over the period and an employer", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testade betalflöden|*Byggde testmiljö|*Skrev testfall|*Ledde möten|*Bytte system 2019|2017 - 2020|Prov AB, Göteborg",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2017 - 2020 | Skrev testfall / Ledde möten / Bytte system 2019 / Prov AB, Göteborg]")]
    [InlineData("a school with its unit and period over a role that ends in a year", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Exempeluniversitetet, Juridiska institutionen 2012 - 2015|Lärare 2016",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2012 - 2015 | Exempeluniversitetet, Juridiska institutionen 2012 - 2015 / Lärare 2016]")]
    [InlineData("a school with its unit and period over a degree that ends in a year", "Utbildning", "Civilekonom, Exempelskolan|2016 - 2019||*Kurs i handel|*Kurs i juridik|Exempeluniversitetet, Juridiska institutionen 2012 - 2015|Kandidatexamen 2016",
        "[Civilekonom | Exempelskolan | 2016 - 2019 | -] [Kurs i handel | Kurs i juridik | 2012 - 2015 | Exempeluniversitetet, Juridiska institutionen 2012 - 2015] {Kandidatexamen 2016}")]
    [InlineData("a school with its unit and period over a role with a period of its own", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Exempeluniversitetet, Juridiska institutionen 2012 - 2015|Lärare 2016 - 2017",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2012 - 2015 | Exempeluniversitetet, Juridiska institutionen 2012 - 2015 / Lärare 2016 - 2017]")]
    [InlineData("the rest of an item on a line of its own", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Sålde skor|åt stora kunder",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Sålde skor | åt stora kunder | - | -]")]
    [InlineData("a verb with an ending the rule does not know over a line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Skrev testfall|*Testade betalflöden|Arbetade nära kunden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Skrev testfall | Testade betalflöden | - | Arbetade nära kunden]")]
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
    [InlineData("a task over the next period, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Kassa|2017 - 2020|Säljare, Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | Kassa] [Säljare | Provhuset | 2017 - 2020 | -]")]
    [InlineData("a role over its employer and unit, below a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa|*Testare|Göteborgs kommun, Avdelning Nord|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Kassa] [Testare | Göteborgs kommun, Avdelning Nord | 2017 - 2020 | -]")]
    [InlineData("a list above an employer that opens with a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Kassa|*Lager|Kock - egen firma AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | Kassa / Lager] [Kock | egen firma AB | 2017 - 2020 | -]")]
    [InlineData("a role over its employer with the period at its end, below a list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Testare|Prov AB 2012 - 2015",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö] [Testare | Prov AB 2012 - 2015 | 2012 - 2015 | -]")]
    [InlineData("a long line with a colon inside and no last mark, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Arbetade i ett team som ansvarade för bolagets interna plattformar och byggde lösningar i följande system: Azure, Kubernetes och Docker|*Testade betalflöden|*Byggde testmiljö",
        "[Testledare | Exempel AB | 2020 - 2023 | Arbetade i ett team som ansvarade för bolagets interna plattformar och byggde lösningar i följande system: Azure, Kubernetes och Docker / Testade betalflöden / Byggde testmiljö]")]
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
    [InlineData("worse", "a role and its employer over the scope and the place of work", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid, Distans|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid, Distans]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Heltid | Distans | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree and its school over the programme and its track on one line", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Samhällsprogrammet, Ekonomi|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Samhällsprogrammet, Ekonomi]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Samhällsprogrammet | Ekonomi | 2009 - 2012 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "a role and its scope above their team over the employer", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Heltid|Team Väst|Prov AB|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Heltid | 2017 - 2020 | Team Väst / Prov AB]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Heltid] [Team Väst | Prov AB | 2017 - 2020 | -]")]
    [InlineData("worse", "a numbered heading no list knows, set apart", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Tidigare anställningar||Testare, Prov AB|2017 - 2020",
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
    [InlineData("worse", "an undated role over its employer, and no list knows it", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset]")]
    [InlineData("worse", "an undated degree over its school, and no list knows it", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | - | -]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "an undated role alone", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Volontärarbete",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Volontärarbete | - | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Volontärarbete]")]
    [InlineData("worse", "an undated role with a workplace no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Volontär i Röda Korset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Volontär i Röda Korset | - | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Volontär i Röda Korset]")]
    [InlineData("worse", "an undated role with a colon over an employer no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Butiksbiträde:|*Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde: | Provhuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Butiksbiträde: / Provhuset]")]
    [InlineData("worse", "an undated header with a full stop and an employer no list knows, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare, Provhuset.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, Provhuset. | Kassa | - | Lager]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare, Provhuset. / Kassa / Lager]")]
    [InlineData("worse", "a job as items with its period in words no pattern knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*från 09 till 12",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | från 09 till 12]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Provhuset / från 09 till 12]")]
    [InlineData("worse", "a role and its employer over a unit, and a scope with its town", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|Heltid, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / Heltid, Göteborg]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Avdelning Nord | Heltid, Göteborg | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree and its school over a programme, and a form with its town", "Utbildning", "Civilekonom, Exempelskolan|2012 - 2015||*Gymnasieexamen|*Provgymnasiet|Samhällsprogrammet|Distans, Göteborg|2009 - 2012",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | Provgymnasiet | 2009 - 2012 | Samhällsprogrammet / Distans, Göteborg]",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Samhällsprogrammet | Distans, Göteborg | 2009 - 2012 | -] {Gymnasieexamen / Provgymnasiet}")]
    [InlineData("worse", "a role and its employer over a unit and a scope with a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|heltid|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / heltid]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Avdelning Nord | heltid | 2017 - 2020 | -]")]
    [InlineData("worse", "a role and its employer over a scope, a unit and a town on one line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Heltid, Avdelning Nord, Göteborg|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Heltid, Avdelning Nord, Göteborg]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Heltid | Avdelning Nord, Göteborg | 2017 - 2020 | -]")]
    [InlineData("worse", "a role and its employer over the period and a town abroad, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Testare|*Provhuset|2017 - 2020|Oslo, Norge",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Oslo, Norge]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Oslo | Norge | 2017 - 2020 | -]")]
    [InlineData("worse", "a degree over its period, a school and a town no list knows, the period first", "Utbildning", "2012 - 2015|Civilekonom, Exempelskolan||*Gymnasieexamen|2009 - 2012|Provgymnasiet, Kista",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Gymnasieexamen | - | 2009 - 2012 | -] {Provgymnasiet, Kista}",
        "[Civilekonom | Exempelskolan | 2012 - 2015 | -] [Provgymnasiet | Kista | 2009 - 2012 | -] {Gymnasieexamen}")]
    [InlineData("worse", "an undated header with a colon and an employer with a small letter, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma:|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma: | - | Lagade mat / Planerade inköp]",
        "[Testledare | Exempel AB | 2020 - 2023 | Kock - egen firma: / Lagade mat / Planerade inköp]")]
    [InlineData("worse", "an undated role with a comma over an employer no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Säljare,|*Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare, | Provhuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare, / Provhuset]")]
    [InlineData("worse", "an undated role of two words with a full stop over an employer no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Vikarierande säljare.|*Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Vikarierande säljare. | Provhuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Vikarierande säljare. / Provhuset]")]
    [InlineData("worse", "a job as items with a short period open to today", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*06/15 - nu",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | 06/15 - nu]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Provhuset / 06/15 - nu]")]
    [InlineData("worse", "a job as items with a season in its indefinite form", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Provhuset|*Sommar 15",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | Sommar 15]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Provhuset / Sommar 15]")]
    [InlineData("equal", "a role below a list, over its employer with a team", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden|*Byggde testmiljö|*Säljare|Prov AB, Team Öst|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare / Prov AB, Team Öst]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare] [Team Öst | Prov AB | 2015 - 2018 | -]")]
    [InlineData("equal", "the same with an employer no list knows", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023|*Testade betalflöden|*Byggde testmiljö|*Säljare|Provhuset, Team Öst|2015 - 2018",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare / Provhuset, Team Öst]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testade betalflöden / Byggde testmiljö / Säljare] [Provhuset | Team Öst | 2015 - 2018 | -]")]
    [InlineData("worse", "an undated header with a full stop and an employer with a small letter, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Kock - egen firma.|*Lagade mat|*Planerade inköp",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Kock | egen firma. | - | Lagade mat / Planerade inköp]",
        "[Testledare | Exempel AB | 2020 - 2023 | Kock - egen firma. / Lagade mat / Planerade inköp]")]
    [InlineData("worse", "an undated header with a full stop and an employer that opens with a digit, over its list", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||Butiksbiträde - 24-Provbutiken.|*Kassa|*Lager",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Butiksbiträde | 24-Provbutiken. | - | Kassa / Lager]",
        "[Testledare | Exempel AB | 2020 - 2023 | Butiksbiträde - 24-Provbutiken. / Kassa / Lager]")]
    [InlineData("worse", "a role over its period, an employer and a town no list knows, the period first", "Arbetslivserfarenhet", "2020 - 2023|Testledare, Exempel AB||*Säljare|2017 - 2020|Provhuset, Kista",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | - | 2017 - 2020 | Provhuset, Kista]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare] [Provhuset | Kista | 2017 - 2020 | -]")]
    [InlineData("worse", "a role and its employer over a unit and a scope of two words with a small letter", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset|Avdelning Nord|halva veckan|2017 - 2020",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | 2017 - 2020 | Avdelning Nord / halva veckan]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset] [Avdelning Nord | halva veckan | 2017 - 2020 | -]")]
    [InlineData("better", "a list over a line under a job without an employer that already took the tasks above it", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testade betalflöden|*Byggde testmiljö|Frilansfotograf|2018 - 2020||*Fotograferade bröllop|*Redigerade bilder|Arbetade nära kunden",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2018 - 2020 | Frilansfotograf] [Fotograferade bröllop | Redigerade bilder | - | Arbetade nära kunden]",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testade betalflöden | Byggde testmiljö | 2018 - 2020 | Frilansfotograf / Fotograferade bröllop / Redigerade bilder / Arbetade nära kunden]")]
    [InlineData("worse", "two undated jobs as items, each after a blank line", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Testare|*Provhuset||*Säljare|*Betahuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Testare | Provhuset | - | -] [Säljare | Betahuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Testare / Provhuset / Säljare / Betahuset]")]
    [InlineData("worse", "an undated role over its scope and an employer that is known", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Säljare|*Heltid|*Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Heltid | - | Prov AB]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Heltid / Prov AB]")]
    [InlineData("worse", "a role that ends as a verb does, over a task", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Fairtrade ambassadör|Arbetade i butik",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Fairtrade ambassadör | Arbetade i butik | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Fairtrade ambassadör / Arbetade i butik]")]
    [InlineData("worse", "the same with its employer as the third item", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Blandade uppdrag|*Sålde kläder|*Prov AB|Heltid",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Blandade uppdrag | Sålde kläder | - | Prov AB / Heltid]",
        "[Testledare | Exempel AB | 2020 - 2023 | Blandade uppdrag / Sålde kläder / Prov AB / Heltid]")]
    [InlineData("worse", "the same with its employer as a plain line below three items", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Blandade uppdrag|*Sålde kläder|*Lagade mat|Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Blandade uppdrag | Sålde kläder | - | Lagade mat / Provhuset]",
        "[Testledare | Exempel AB | 2020 - 2023 | Blandade uppdrag / Sålde kläder / Lagade mat / Provhuset]")]
    [InlineData("worse", "the same with its employer below a plain task line that ends in a full stop", "Arbetslivserfarenhet", "Testledare, Exempel AB|2020 - 2023||*Blandade uppdrag|Sålde kläder.|Provhuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Blandade uppdrag | - | - | Sålde kläder. / Provhuset]",
        "[Testledare | Exempel AB | 2020 - 2023 | Blandade uppdrag / Sålde kläder. / Provhuset]")]
    [InlineData("worse", "an employer the vocabulary knows as the third item, under a period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB|(2020 - 2023)||*Säljare|*Heltid|*Prov AB",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Heltid | - | Prov AB]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Heltid / Prov AB]")]
    [InlineData("worse", "an undated job under a sentence for a header, over a period in brackets", "Arbetslivserfarenhet", "Ledde testarbetet.|Testledare|Prov AB|(2017 – 2020)||*Säljare|*Provhuset",
        "[Ledde testarbetet. | Testledare | 2017 – 2020 | Prov AB] [Säljare | Provhuset | - | -]",
        "[Ledde testarbetet. | Testledare | 2017 – 2020 | Prov AB / Säljare / Provhuset]")]
    [InlineData("worse", "undated jobs after a blank line each, under a period in brackets", "Arbetslivserfarenhet", "Testledare, Exempel AB|(2020 - 2023)||*Säljare|*Provhuset||*Kassör|*Betahuset",
        "[Testledare | Exempel AB | 2020 - 2023 | -] [Säljare | Provhuset | - | -] [Kassör | Betahuset | - | -]",
        "[Testledare | Exempel AB | 2020 - 2023 | Säljare / Provhuset / Kassör / Betahuset]")]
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
