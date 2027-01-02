using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: a sentence that ends in a full stop above a job's header is that job's text or the section's, and never its title,
/// where the vocabularies know the job's role and its employer. Every line is invented. In the rows a slash stands between
/// two lines and a double slash for a blank line; a job is written "title | employer | period | description".
/// </summary>
public class JobRunsTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private ParsedResumeContent Read(string body) => _sut.Segment(
        "Arbetslivserfarenhet\n" + body.Replace(" // ", "\n\n", StringComparison.Ordinal).Replace(" / ", "\n", StringComparison.Ordinal))
        .Content;

    private string Jobs(string body) => string.Join(" ## ", Read(body).Experience.Select(job => string.Join(" | ",
        new[] { job.Title, job.Organization, job.Period, job.Description }
            .Select(field => field?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-"))));

    private string Kept(string body) => string.Join(" ## ", Read(body).Sections
        .SelectMany(section => section.Entries).Select(entry => string.Join(" / ", new[] { entry.Title }.Concat(entry.Lines)
            .Where(line => !string.IsNullOrEmpty(line)))));

    private const string Job = "Testledare | Prov AB | 2017 – 2020 | Testade system.";

    [Theory]
    [InlineData("Ledde testarbetet.", "Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet.", "Prov AB / Testledare / 2017 – 2020")]
    [InlineData("Ledde testarbetet.", "2017 – 2020 / Testledare - Prov AB")]
    [InlineData("Ledde testarbetet.", "2017 – 2020 / Testledare, Prov AB")]
    [InlineData("Ledde testarbetet. / Skrev rapporter varje vecka.", "Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Arbetade på lagret, i kassan och hos kunder.", "Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Vad har jag gjort?", "Testledare / Prov AB / 2017 – 2020")]
    public void Segment_ASentenceAboveTheFirstJob_IsTheSectionsText(string sentences, string header)
    {
        var body = $"{sentences} / {header} / Testade system.";

        Jobs(body).ShouldBe(Job);
        Kept(body).ShouldBe(sentences);
    }

    [Theory]
    [InlineData("Testledare / Exempels kommun", "Testledare", "Exempels kommun")]
    [InlineData("Prov AB, Göteborg / Testledare", "Testledare", "Prov AB, Göteborg")]
    [InlineData("Vikarierande testledare / Prov AB", "Vikarierande testledare", "Prov AB")]
    public void Segment_ASentenceAboveAJob_LeavesTheTwoNamesAsWritten(string names, string title, string employer) =>
        Jobs($"Ledde testarbetet. / {names} / 2017 – 2020").ShouldBe($"{title} | {employer} | 2017 – 2020 | -");

    [Theory]
    [InlineData("2017 - nu")]
    [InlineData("2017 – pågående")]
    [InlineData("jan 2017 – dec 2020")]
    [InlineData("Januari 2017 - December 2020")]
    [InlineData("01/2017 – 12/2020")]
    [InlineData("2017-01 – 2020-12")]
    [InlineData("  2017–2020  ")]
    public void Segment_ASentenceAboveAJob_LeavesAPeriodThatIsStoredWhole(string period)
    {
        Jobs($"Ledde testarbetet. / Testledare / Prov AB / {period}").ShouldBe($"Testledare | Prov AB | {period.Trim()} | -");
        Jobs($"Ledde testarbetet. / {period} / Testledare - Prov AB").ShouldBe($"Testledare | Prov AB | {period.Trim()} | -");
    }

    [Fact]
    public void Segment_AYearInTheTextOfAJobBelowASentence_IsNoSecondPeriod() =>
        Jobs("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Testade system sedan 2018.")
            .ShouldBe("Testledare | Prov AB | 2017 – 2020 | Testade system sedan 2018.");

    [Fact]
    public void Segment_ASentenceAboveALaterJob_IsThatJobsText() =>
        Jobs("Butiksbiträde / Butik Exempel AB / 2020 – 2023 // Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Testade system.")
            .ShouldBe("Butiksbiträde | Butik Exempel AB | 2020 – 2023 | - ## "
                + "Testledare | Prov AB | 2017 – 2020 | Ledde testarbetet. / Testade system.");

    [Fact]
    public void Segment_ASentenceAboveJobsWithoutBlankLines_LeavesEveryJob() =>
        Jobs("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / 2014 – 2017")
            .ShouldBe("Testledare | Prov AB | 2017 – 2020 | - ## Butiksbiträde | Butik Exempel AB | 2014 – 2017 | -");

    // The first line is the job's own. Each row is read as it is with a line that ends no sentence there.
    [Theory]
    [InlineData("Personlig assistent. / Prov AB / Stockholm / 2017 – 2020")]
    [InlineData("Personlig assistent. / Stockholm / Prov AB / 2017 – 2020")]
    [InlineData("Ansvarig för test och kvalitet. / Prov AB / Stockholm / 2017 – 2020")]
    [InlineData("Ansvarig för test och kvalitet. / Prov AB / Hemtjänsten / 2017 – 2020")]
    [InlineData("Ansvarig för test och kvalitet. / Hemtjänsten / Prov AB / 2017 – 2020")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Nordprov, Malmö")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Testade system, Prov AB")]
    [InlineData("Personlig assistent. / Prov AB / Testledare / 2017 – 2020")]
    [InlineData("Högskolan i Exempelstad. / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Testledare - Exempelskolan. / 2017 – 2020 / Butiksbiträde - Butik Exempel AB / 2014 – 2017 / Tog betalt.")]
    [InlineData("Testledare, Exempelskolan. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / Tog betalt.")]
    [InlineData("Testledare - Exempelskolan. / Butiksbiträde / Butik Exempel AB / 2014 – 2017")]
    [InlineData("Testledare · Exempelskolan i norr. / Butiksbiträde / Butik Exempel AB / 2014 – 2017")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / 2014 – 2017")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / 2014 – 2017 / Testade system, Prov AB")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / Stockholm / 2014 – 2017")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / (2014 – 2017)")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / Sommaren 2014")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB 2014 – 2017 / Tog betalt.")]
    [InlineData("Föräldraledig med yngsta barnet. / 2019 – 2020 / Testledare, Prov AB 2017 – 2020 / Testade system.")]
    [InlineData("Testledare vid Exempelskolan. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / Tog betalt.")]
    [InlineData("Testledare vid Exempelskolan. / Butiksbiträde / Butik Exempel AB / 2017 – 2020")]
    [InlineData("Butiksbiträde, kassa m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Butiksbiträde, kassa m.m. / Customer support / Prov AB / 2017 – 2020")]
    [InlineData("Personlig assistent. / Hjälpte kunder i vardagen. / Prov AB / Testledare / 2017 – 2020")]
    [InlineData("Avsynare, betongvaror. / Prov AB / Testledare / 2017 – 2020")]
    public void Segment_ATitleOrAHeaderThatEndsInAFullStop_IsReadAsBefore(string body) => ShouldReadAsBefore(body);

    // The last one is a sentence, and accepted: nothing in the line tells it from a title that opens with the role.
    [Theory]
    [InlineData("Butiksbiträde m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Testledare med personalansvar. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Testledare och kassör m.m. / Prov AB / Säljare / 2017 – 2020")]
    [InlineData("Säljare/kassör m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Vikarierande butiksbiträde m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("SQE Supplier Quality Engineer, test m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("SQE Supplier Quality Engineer m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Säkerhetsrådgivare för transport av farligt gods m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("2019 Chief Information Security Officer. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Bitr. rektor m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Förare i växlingstjänst m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Avsynare, betongvaror m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Avsynare, betongvaror, m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Butiksbiträde, kund\ufffetjänst m.m. / Prov AB / Customer support / 2017 – 2020")]
    [InlineData("Testledare med tio års erfarenhet. / Testledare / Prov AB / 2017 – 2020")]
    public void Segment_ALineThatOpensWithAnOccupationAndEndsInAFullStop_IsReadAsBefore(string body) => ShouldReadAsBefore(body);

    // The job would lose the period or the words in brackets, which no field holds.
    [Theory]
    [InlineData("Butiksbiträde - Butik Exempel AB / 2020 – 2023 // Ledde testarbetet. / 2017/08 – 2020/06 / Testledare - Prov AB")]
    [InlineData("Butiksbiträde - Butik Exempel AB / 2020 – 2023 // Ledde testarbetet. / 2017 – 2020 (vikariat) / Testledare - Prov AB")]
    [InlineData("Ledde testarbetet. / Skrev rapporter varje vecka. / Testledare / Prov AB / 2017/08 – 2020/06")]
    [InlineData("Ledde testarbetet. / Skrev rapporter varje vecka. / Testledare / Prov AB / 2017 – 2020 (vikariat)")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / 2014 – 2017 (vikariat)")]
    public void Segment_ASentenceAboveAJobWhosePeriodIsNotKeptWhole_IsReadAsBefore(string body) => ShouldReadAsBefore(body);

    // The names JobRuns finds are not the ones the field reader gives the job, which has its employer right today.
    [Theory]
    [InlineData("Prov AB - Göteborg / Testledare / 2017 – 2020")]
    [InlineData("Prov AB – Göteborg / Testledare / 2017 – 2020")]
    [InlineData("Prov AB | Göteborg / Testledare / 2017 – 2020")]
    [InlineData("Exempels kommun / Chef fastighetsförvaltning / 2017 – 2020")]
    [InlineData("2017 – 2020 / Prov AB | Göteborg - Testledare")]
    public void Segment_ASentenceAboveAJobWhoseNamesTheFieldReaderSplitsInAnotherWay_IsReadAsBefore(string job) =>
        ShouldReadAsBefore($"Ledde testarbetet. / {job}");

    // The next job may stay in the text of the one above it, without its period. The CV may be held back today, and then no
    // job is lost.
    [Theory]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / 2014 – 2017")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / 2014 till 2017")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / 2014 – 2017 / Lagerarbetare / 2011 – 2014")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / 2014 – 2017 // Lagerarbetare / Testlagret AB / 2011 – 2014")]
    [InlineData("2017 – 2020 / Testledare - Prov AB / Testade system / 2014 – 2017 / Butiksbiträde - Butik Exempel AB / Tog betalt")]
    [InlineData("2017 – 2020 / Testledare - Prov AB / Göteborg / 2014 – 2017 / Butiksbiträde - Butik Exempel AB / Göteborg")]
    [InlineData("2017 – 2020 / Testledare - Prov AB / Testade system. / 2014 – 2017 / Butiksbiträde - Butik Exempel AB / Tog betalt / 2011 – 2014 / Lagerarbetare - Testlagret AB")]
    public void Segment_ASentenceAboveJobsThatAreNotAllCutApart_IsReadAsBefore(string jobs) =>
        ShouldReadAsBefore($"Ledde testarbetet. / {jobs}");

    [Fact]
    public void Segment_ASentenceAbovePeriodsWhoseJobsAreAllCutApart_LeavesEveryJob() =>
        Jobs("Ledde testarbetet. / 2017 – 2020 / Testledare - Prov AB / Testade system. / 2014 – 2017 / Butiksbiträde - Butik Exempel AB")
            .ShouldBe(Job + " ## Butiksbiträde | Butik Exempel AB | 2014 – 2017 | -");

    // A middle dot anywhere in the job section leaves it as it is, unless the dots of the whole CV are left. The first two CVs would lose the dotted job or be held
    // back, because the dots of the whole CV are read or left together.
    [Theory]
    [InlineData("Ledde testarbetet. / Säljare / Prov AB / 2017 – 2020 // Testledare · Exempel AB / 2014 – 2017")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Montör / Nordprov · Göteborg / 2014 – 2017 // "
        + "Utbildning // Kandidatexamen · Exempels universitet / 2010 – 2013")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Excel · SAP")]
    [InlineData("Testledare · Exempel AB / 2020 – 2023 // Montör / Nordprov · Göteborg / 2018 – 2020 // "
        + "Dataövningsansvarig · Exempelskolan. / Butiksbiträde / Butik Exempel AB / 2014 – 2017")]
    public void Segment_ASentenceAboveAJobInASectionWithAMiddleDot_IsReadAsBefore(string body) => ShouldReadAsBefore(body);

    // The dot in the second job's employer cannot be read, so the dots of the whole CV are left.
    [Fact]
    public void Segment_ASentenceAboveAJobInACvWhoseMiddleDotsAreAllLeft_IsThatJobsText() =>
        Jobs("Testledare · Exempel AB / 2020 – 2023 // Montör / Nordprov · Göteborg / 2018 – 2020 // "
            + "Ledde testarbetet. / Butiksbiträde / Butik Exempel AB / 2014 – 2017")
            .ShouldEndWith("Montör | Nordprov · Göteborg | 2018 – 2020 | - ## "
                + "Butiksbiträde | Butik Exempel AB | 2014 – 2017 | Ledde testarbetet.");

    // This sentence names an organisation, so its reading before the rule is written out.
    [Fact]
    public void Segment_ASentenceThatNamesAnEmployerInASectionWithAMiddleDot_LeavesTheDottedJob() =>
        Jobs("Grundade och drev Prov AB. / Säljare / Prov AB / 2017 – 2020 // Testledare · Exempel AB / 2014 – 2017")
            .ShouldBe("Grundade och drev Prov AB. | Säljare | 2017 – 2020 | Prov AB ## Testledare | Exempel AB | 2014 – 2017 | -");

    [Fact]
    public void Segment_AMiddleDotUnderEducation_LeavesTheRuleForTheJobs() =>
        Jobs("Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020 / Testade system. // "
            + "Utbildning // Kandidatexamen · Exempels universitet / 2010 – 2013").ShouldBe(Job);

    // Accepted and known (ADR 0193): only two forms are read, the role and the employer on a line each directly above a
    // range, and a range directly above both on one line. These are read as they were.
    [Theory]
    [InlineData("Ledde testarbetet. / Testledare. / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB. / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB / Göteborg / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Testledare 2017 – 2020 / Prov AB")]
    [InlineData("Ledde testarbetet. / Testledare / 2017 – 2020 / Prov AB")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Testledare / Prov AB")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB / 2017")]
    [InlineData("Ledde testarbetet. / Testledare / Prov AB")]
    [InlineData("- Ledde testarbetet. / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet – från krav till leverans. / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Ledde test | rapporter. / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Montör, Heltid. / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet, skrev rapporter. / 2017 – 2020 / Testledare - Prov AB")]
    [InlineData("Arbetade på lagret. / 2017 – 2020 / Testledare - Prov AB")]
    [InlineData("Skötte kassan hos kunder. / 2017 – 2020 / Testledare - Prov AB")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Testledare - Prov AB.")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Testledare - Prov AB / Ledde 10-15 personer.")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Testledare - Prov AB / Testade system sedan 2018.")]
    public void Segment_ASentenceAboveAJobInAnotherForm_IsReadAsBefore_AcceptedAndKnown(string body) => ShouldReadAsBefore(body);

    [Fact]
    public void Segment_AFormOfEmploymentAfterACommaAboveAPeriod_IsReadAsTheEmployer_AcceptedAndKnown() =>
        Jobs("Montör, Heltid / 2017 – 2020").ShouldBe("Montör | Heltid | 2017 – 2020 | -");

    // Accepted and known (ADR 0193): the first job is won, and a later one that is written in another form is read as it
    // is without the sentence.
    [Theory]
    [InlineData("Prov AB / Testledare / 2017 – 2020 / Testade system / Butiksbiträde / 2014 – 2017",
        "Testledare | Prov AB | 2017 – 2020 | - ## Butiksbiträde | Testade system | 2014 – 2017 | -")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / Stockholm / 2014 – 2017",
        "Testledare | Prov AB | 2017 – 2020 | Butiksbiträde ## Butik Exempel AB | Stockholm | 2014 – 2017 | -")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Testade system / Föräldraledig / 2014 – 2017",
        "Testledare | Prov AB | 2017 – 2020 | - ## Testade system | Föräldraledig | 2014 – 2017 | -")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde, Butik Exempel AB 2014 – 2017 / Tog betalt.",
        "Testledare | Prov AB | 2017 – 2020 | Butiksbiträde, Butik Exempel AB 2014 – 2017 / Tog betalt.")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / (2014 – 2017)",
        "Testledare | Prov AB | 2017 – 2020 | Butiksbiträde, Butik Exempel AB / (2014 – 2017)")]
    [InlineData("Testledare / Prov AB / 2017 – 2020 / Butiksbiträde / Butik Exempel AB / Sommaren 2014",
        "Testledare | Prov AB | 2017 – 2020 | Butiksbiträde / Butik Exempel AB / Sommaren 2014")]
    public void Segment_ASentenceAboveJobsInTwoForms_ReadsTheLaterOneAsWithoutTheSentence_AcceptedAndKnown(string jobs, string read)
    {
        Jobs($"Ledde testarbetet. / {jobs}").ShouldBe(read);
        Jobs(jobs).ShouldBe(read);
    }

    // Accepted and known (ADR 0193): a list with a loose line under a job whose employer opens in lower case is an entry of
    // its own without the sentence (#2465), and so it is with it.
    [Fact]
    public void Segment_AWordListUnderAnEmployerInLowerCaseBelowASentence_IsReadAsWithoutTheSentence_AcceptedAndKnown()
    {
        const string rest = "Säljare / eProv AB / 2015 – 2018 // *Testade betalflöden / *Byggde testmiljö / Arbetade nära kunden";

        WordJobs($"Ledde testarbetet. / {rest}").ShouldBe(WordJobs(rest));
        WordJobs(rest).ShouldContain("Testade betalflöden | Byggde testmiljö");
    }

    // Accepted and known (ADR 0193): the sentence stands where the title should, or the CV is held back, as before.
    [Theory]
    [InlineData("Ledde testarbetet i två projekt / Testledare / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Skrev rapporter varje vecka / Testledare / Prov AB / 2017 – 2020")]
    public void Segment_ASentenceWithNoFullStop_IsNotTakenOff_AcceptedAndKnown(string body) =>
        Jobs(body).ShouldNotContain("Testledare | Prov AB");

    [Theory]
    [InlineData("Ledde testarbetet. / Testledare / Exempel Cars / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Exempel Cars / Testledare / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Nordprov, Malmö / Testledare / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Dataövningsansvarig / Prov AB / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / Prov AB / Dataövningsansvarig / 2017 – 2020")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Butiksbiträde, kassa m.m., Prov AB")]
    [InlineData("Ledde testarbetet. / 2017 – 2020 / Testledare - Prov AB / 2014 – 2017 / Butiksbiträde - Butik Exempel AB")]
    public void Segment_ASentenceAboveARoleOrAnEmployerNoVocabularyKnows_IsReadAsBefore_AcceptedAndKnown(string body) =>
        ShouldReadAsBefore(body);

    // A title that ends in a full stop is taken for a sentence above a known role and a known employer, in both orders and
    // below a period. A unit that the occupation list holds is a known role. So is an employer above a role and a client: it
    // was read as the title before.
    [Theory]
    [InlineData("Ansvarig för test och kvalitet. / Prov AB / Testledare / 2017 – 2020", "Testledare | Prov AB")]
    [InlineData("Ansvarig för test och kvalitet. / Testledare / Prov AB / 2017 – 2020", "Testledare | Prov AB")]
    [InlineData("Ansvarig för test och kvalitet. / Prov AB / IT-support / 2017 – 2020", "IT-support | Prov AB")]
    [InlineData("Ansvarig för test och kvalitet. / Boendestöd / Exempels kommun / 2017 – 2020", "Boendestöd | Exempels kommun")]
    [InlineData("Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB", "Butiksbiträde | Butik Exempel AB")]
    [InlineData("Exempels kommun. / Testledare / Prov AB / 2017 – 2020", "Testledare | Prov AB")]
    [InlineData("Exempels universitet. / Testledare / Prov AB / 2017 – 2020", "Testledare | Prov AB")]
    public void Segment_AnUnknownTitleOrAnEmployerWithAFullStopAboveAKnownRoleAndEmployer_IsTakenOff_AcceptedAndKnown(
        string body, string names) => Jobs(body).ShouldBe($"{names} | 2017 – 2020 | -");

    // Accepted and known (ADR 0193): the second job has no title and a text too long to keep as a line of its own, so it
    // holds the CV back. So it does without the sentence.
    [Fact]
    public void Segment_ALaterJobWithNoRoleAndAVeryLongParagraph_IsCutFromTheFirst_AcceptedAndKnown()
    {
        var paragraph = string.Join(' ', Enumerable.Repeat("Tog betalt och fyllde på varor", 70));
        var jobs = $"Testledare / Prov AB / 2017 – 2020 / Testade system. / Butik Exempel AB, Malmö / 2014 – 2017 / {paragraph}";

        Jobs($"Ledde testarbetet. / {jobs}").ShouldBe($"{Job} ## - | Butik Exempel AB, Malmö | 2014 – 2017 | {paragraph}");
        Jobs(jobs).ShouldBe(Jobs($"Ledde testarbetet. / {jobs}"));
    }

    // Accepted and known (ADR 0193): the period was that of the line above it, and "Nuvarande" and "Sommaren 14" are no dates
    // the rule sees.
    [Theory]
    [InlineData("Tog betalt.")]
    [InlineData("Nuvarande")]
    [InlineData("Sommaren 14")]
    public void Segment_ATitleWithAFullStopAboveItsPeriodAndAJob_GivesThePeriodToThatJob_AcceptedAndKnown(string last) =>
        Jobs($"Ansvarig för test och kvalitet. / 2017 – 2020 / Butiksbiträde, Butik Exempel AB / {last}")
            .ShouldBe($"Butiksbiträde | Butik Exempel AB | 2017 – 2020 | {last}");

    // Accepted and known (ADR 0193): every job has a second role in its header, which is then the title of each.
    [Fact]
    public void Segment_ATitleWithAFullStopAboveJobsWithASecondRole_GivesEveryJobThatRole_AcceptedAndKnown() =>
        Jobs("Ledde testarbetet. / Ansvarig för test och kvalitet. / Prov AB / Säljare / 2017 – 2020 / "
            + "Butiksbiträde / Butik Exempel AB / Säljare / 2014 – 2017")
            .ShouldBe("Säljare | Prov AB | 2017 – 2020 | Butiksbiträde ## Säljare | Butik Exempel AB | 2014 – 2017 | -");

    [Fact]
    public void Segment_LinesNoVocabularyCanRead_DoNotThrow()
    {
        string[] odd = ["\ud83d ord.", "ord \ufffe.", ". .", "- a b.", "a b.", "2017 – 2020", "Prov AB", "Testledare",
            "Testledare, Prov AB 2017 – 2020", "\ud83d", ""];
        foreach (var first in odd)
            foreach (var second in odd)
                foreach (var third in odd)
                    foreach (var fourth in odd)
                        Should.NotThrow(() => _sut.Segment($"Arbetslivserfarenhet\n{first}\n{second}\n{third}\n{fourth}"));
    }

    // The jobs of a body where a star marks an item of a Word list.
    private string WordJobs(string body)
    {
        string[] lines = ["Arbetslivserfarenhet", .. body.Replace(" // ", " /  / ", StringComparison.Ordinal).Split(" / ")];
        var text = string.Join('\n', lines.Select(line => line.TrimStart('*')));
        var marks = CvTextProvenance.For(text, [.. lines.Select(line => new CvLineProvenance(null, null, null, line.StartsWith('*')))]);
        return string.Join(" ## ", _sut.Segment(text, marks).Content.Experience.Select(job => $"{job.Title} | {job.Organization}"));
    }

    // A semicolon ends no sentence, so with it the lines are read as they were before the rule. That does not hold for a line
    // that names an organisation and ends in a full stop: with a semicolon the organisation is no longer recognised as such.
    private void ShouldReadAsBefore(string body)
    {
        var lines = body.Split(" / ").Select(line => line.EndsWith('.') && line.Contains(' ') ? line[..^1] + ";" : line);
        var before = JsonSerializer.Serialize(Read(string.Join(" / ", lines))).Replace(';', '.');
        JsonSerializer.Serialize(Read(body)).ShouldBe(before);
    }
}
