using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556, ADR 0193: a job whose employer stands first and is known to no vocabulary is read employer first where the second
/// name is a known role. Every line is invented. In the rows a slash stands between two lines and a double slash for a blank
/// line; a job is written "title | employer | period | description".
/// </summary>
public class UnknownEmployerFirstTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private string Jobs(string body, string heading = "Arbetslivserfarenhet") => string.Join(" ## ", _sut.Segment(
        heading + "\n" + body.Replace(" // ", "\n\n", StringComparison.Ordinal).Replace(" / ", "\n", StringComparison.Ordinal))
        .Content.Experience.Select(job => string.Join(" | ",
            new[] { job.Title, job.Organization, job.Period, job.Description }
                .Select(field => field?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-"))));

    [Theory]
    [InlineData("Exempel Cars / Testledare / 2017 – 2020")]
    [InlineData("Exempel Cars 2017 – 2020 / Testledare")]
    [InlineData("Exempel Cars / Testledare 2017 – 2020")]
    [InlineData("2017 – 2020 / Exempel Cars - Testledare")]
    [InlineData("Exempel Cars - Testledare / 2017 – 2020")]
    [InlineData("Exempel Cars, Testledare 2017 – 2020")]
    [InlineData("Exempel Cars | Testledare / 2017 – 2020")]
    public void Segment_AKnownRoleAfterAnEmployerNoVocabularyKnows_IsTheTitle(string header) =>
        Jobs($"{header} / Testade system.").ShouldBe("Testledare | Exempel Cars | 2017 – 2020 | Testade system.");

    [Theory]
    [InlineData("Exempel Cars, Göteborg / Testledare / 2017 – 2020")]
    [InlineData("Exempel Cars, Göteborg 2017 – 2020 / Testledare")]
    [InlineData("Exempel Cars, Göteborg / Testledare 2017 – 2020")]
    [InlineData("2017 – 2020 / Exempel Cars, Göteborg / Testledare")]
    public void Segment_AKnownRoleUnderAnEmployerAndItsTown_IsTheTitle(string header) =>
        Jobs($"{header} / Testade system.").ShouldBe("Testledare | Exempel Cars, Göteborg | 2017 – 2020 | Testade system.");

    [Theory]
    [InlineData("Exempel Cars - Vikarierande testledare / 2017 – 2020", "Vikarierande testledare | Exempel Cars | 2017 – 2020 | -")]
    [InlineData("Exempel Cars - Testledare 2019", "Testledare | Exempel Cars | 2019 | -")]
    [InlineData("Snickarna i Exempelby / Testledare / 2017 – 2020", "Testledare | Snickarna i Exempelby | 2017 – 2020 | -")]
    [InlineData("Exempel Cars, Göteborg 2019 / Testledare / Testade system.", "Testledare | Exempel Cars, Göteborg | 2019 | Testade system.")]
    [InlineData("Säljarehuset / Säljare / 2017 – 2020", "Säljare | Säljarehuset | 2017 – 2020 | -")]
    [InlineData("Nordtolk / Testledare / 2017 – 2020", "Testledare | Nordtolk | 2017 – 2020 | -")]
    [InlineData("Kommunen / Undersköterska / 2017 – 2020", "Undersköterska | Kommunen | 2017 – 2020 | -")]
    [InlineData("• Exempel Cars - Testledare / 2017 – 2020", "Testledare | Exempel Cars | 2017 – 2020 | -")]
    [InlineData("Exempel Vård i Fokus AB - Undersköterska / 2017 – 2020", "Undersköterska | Exempel Vård i Fokus AB | 2017 – 2020 | -")]
    [InlineData("Exempel Cars / Testledare / 2017 – 2020 // Nordprov / Dataövningsansvarig / 2014 – 2017",
        "Testledare | Exempel Cars | 2017 – 2020 | - ## Nordprov | Dataövningsansvarig | 2014 – 2017 | -")]
    public void Segment_ANameInAnotherForm_IsReadTheSameWay(string body, string jobs) => Jobs(body).ShouldBe(jobs);

    // The first name is a title, or the lines do not say that it is not. Each is read as it was written.
    [Theory]
    [InlineData("Testledare - Exempel Cars / 2017 – 2020", "Testledare | Exempel Cars | 2017 – 2020 | -")]
    [InlineData("Testledare - Säljare / 2017 – 2020", "Testledare | Säljare | 2017 – 2020 | -")]
    [InlineData("Teamledare i kassan - Säljare / 2017 – 2020", "Teamledare i kassan | Säljare | 2017 – 2020 | -")]
    [InlineData("Testarbetsledare - Säljare / 2017 – 2020", "Testarbetsledare | Säljare | 2017 – 2020 | -")]
    [InlineData("Dataövningsansvarig på Göteborg / Säljare / 2017 – 2020", "Dataövningsansvarig | Göteborg | 2017 – 2020 | Säljare")]
    [InlineData("Ansvarig hos Säljare / 2017 – 2020", "Ansvarig | Säljare | 2017 – 2020 | -")]
    [InlineData("Ledde testarbetet. / Säljare / 2017 – 2020", "Ledde testarbetet. | Säljare | 2017 – 2020 | -")]
    [InlineData("Dataövningsansvarig / Säljare / Exempel Cars / 2017 – 2020", "Dataövningsansvarig | Säljare | 2017 – 2020 | Exempel Cars")]
    [InlineData("Dataövningsansvarig - Säljare / Exempel Cars / 2017 – 2020", "Dataövningsansvarig | Säljare | 2017 – 2020 | Exempel Cars")]
    [InlineData("Dataövningsansvarig, Säljare / Exempel Cars 2017 – 2020", "Dataövningsansvarig | Säljare | 2017 – 2020 | Exempel Cars 2017 – 2020")]
    [InlineData("Exempel Cars, Kontoret / Testledare / 2017 – 2020", "Exempel Cars | Kontoret | 2017 – 2020 | Testledare")]
    [InlineData("Exempel Cars, Göteborg / Testledare / Nordprov / 2017 – 2020", "Exempel Cars | Göteborg | 2017 – 2020 | Testledare / Nordprov")]
    public void Segment_AFirstNameThatMayBeTheTitle_StaysTheTitle(string body, string jobs) => Jobs(body).ShouldBe(jobs);

    // A list item is no line of a stacked header.
    [Theory]
    [InlineData("• Exempel Cars / Testledare / 2017 – 2020", "Exempel Cars | Testledare | 2017 – 2020 | -")]
    [InlineData("• Säljarehuset 2017 – 2020 / Säljare", "Säljarehuset | Säljare | 2017 – 2020 | -")]
    [InlineData("• Exempel Cars, Göteborg / Testledare / 2017 – 2020", "Exempel Cars | Göteborg | 2017 – 2020 | Testledare")]
    public void Segment_AnEmployerWrittenAsAListItemAboveItsRole_ReadsAsBefore(string body, string jobs) => Jobs(body).ShouldBe(jobs);

    // A section writes its jobs in one order.
    [Theory]
    [InlineData("Montör - Exempel Cars / 2020 – 2023", "Montör | Exempel Cars | 2020 – 2023 | -")]
    [InlineData("Montör / Exempel AB / 2020 – 2023", "Montör | Exempel AB | 2020 – 2023 | -")]
    public void Segment_ASecondRoleInASectionThatWritesTheRoleFirst_StaysSecond(string other, string job)
    {
        const string body = "Dataövningsansvarig - Säljare / 2017 – 2020", asWritten = "Dataövningsansvarig | Säljare | 2017 – 2020 | -";

        Jobs($"{other} // {body}").ShouldBe($"{job} ## {asWritten}");
        Jobs($"{body} // {other}").ShouldBe($"{asWritten} ## {job}");
    }

    [Fact]
    public void Segment_ASectionThatWritesAKnownEmployerFirst_DoesNotSpeakAgainstIt() =>
        Jobs("Exempel AB - Montör / 2020 – 2023 // Exempel Cars - Testledare / 2017 – 2020")
            .ShouldBe("Montör | Exempel AB | 2020 – 2023 | - ## Testledare | Exempel Cars | 2017 – 2020 | -");

    // The reading with a dot is compared with the one without it, and the order of another job must not tell them apart.
    [Fact]
    public void Segment_AJobWithAMiddleDotBesideAnUnknownEmployer_KeepsItsEmployer() =>
        Jobs("Montör · Exempel AB / 2020 – 2023 // Exempel Cars - Testledare / 2017 – 2020")
            .ShouldBe("Montör | Exempel AB | 2020 – 2023 | - ## Exempel Cars | Testledare | 2017 – 2020 | -");

    // A Word list item under the header is the job's text and no line of its header (#2465).
    [Fact]
    public void Segment_AWordListItemUnderATitleAndATown_StaysTheText()
    {
        const string text = "Arbetslivserfarenhet\nDataövningsansvarig, Göteborg 2017 – 2020\nSäljare\nBudget\nDataövningsansvarig, Exempel AB 2014 – 2017";
        CvLineProvenance[] lines =
            [.. text.Split('\n').Select((_, row) => new CvLineProvenance(null, null, null, IsListItem: row is 2 or 3))];

        var job = _sut.Segment(text, CvTextProvenance.For(text, lines)).Content.Experience[0];

        (job.Title, job.Organization, job.Description).ShouldBe(("Dataövningsansvarig", "Göteborg", "Säljare\nBudget"));
    }

    // A form of employment or a level names no employer, so the header is read as it was written.
    [Fact]
    public void Segment_EveryFormOfEmploymentBeforeAKnownRole_StaysInFront()
    {
        CvParsingLexiconFixture.Load().EmploymentForms.ShouldNotBeEmpty();
        foreach (var form in CvParsingLexiconFixture.Load().EmploymentForms.Select(word => char.ToUpperInvariant(word[0]) + word[1..]))
            Jobs($"{form} - Säljare / 2017 – 2020").ShouldBe($"{form} | Säljare | 2017 – 2020 | -");
    }

    [Theory]
    [InlineData("Praktikant / Säljare / 2017 – 2020 / Testade system.", "Praktikant | Säljare | 2017 – 2020 | Testade system.")]
    [InlineData("SOMMARJOBB, Säljare 2017 – 2020", "SOMMARJOBB | Säljare | 2017 – 2020 | -")]
    [InlineData("Praktikant/trainee - Säljare / 2017 – 2020", "Praktikant/trainee | Säljare | 2017 – 2020 | -")]
    [InlineData("Vikarie: sommaren - Säljare / 2017 – 2020", "Vikarie: sommaren | Säljare | 2017 – 2020 | -")]
    [InlineData("Trainee inom test - Säljare / 2017 – 2020", "Trainee inom test | Säljare | 2017 – 2020 | -")]
    [InlineData("Praktikant, Göteborg / Säljare / 2017 – 2020", "Praktikant | Göteborg | 2017 – 2020 | Säljare")]
    [InlineData("Praktikant - Säljare / 2017 – 2020 // Exempel Cars - Testledare / 2014 – 2017",
        "Praktikant | Säljare | 2017 – 2020 | - ## Testledare | Exempel Cars | 2014 – 2017 | -")]
    public void Segment_AFormOfEmploymentInFrontOfARole_IsNoEmployer(string body, string jobs) => Jobs(body).ShouldBe(jobs);

    // A longer word that holds one, and a word left out of the list because companies open with it.
    [Theory]
    [InlineData("Praktikantverket")]
    [InlineData("Extra Exempel")]
    [InlineData("Exempel Praktik")]
    public void Segment_AnEmployerWhoseNameIsNearAFormOfEmployment_IsTheEmployer(string employer) =>
        Jobs($"{employer} - Testledare / 2017 – 2020").ShouldBe($"Testledare | {employer} | 2017 – 2020 | -");

    // Accepted and known (ADR 0193): with no employer written, nothing tells a title no vocabulary knows from an employer.
    [Theory]
    [InlineData("Dataövningsansvarig - Säljare / 2017 – 2020", "Säljare | Dataövningsansvarig | 2017 – 2020 | -")]
    [InlineData("Ansvarig för test / Säljare / 2017 – 2020", "Säljare | Ansvarig för test | 2017 – 2020 | -")]
    public void Segment_AnUnknownTitleAndASecondRoleWithNoEmployer_ReadsTheKnownRoleAsTheTitle_AcceptedAndKnown(string body, string job) =>
        Jobs(body).ShouldBe(job);

    // Accepted and known: read as before.
    [Theory]
    [InlineData("Exempel Cars / Testledare / Göteborg / 2017 – 2020", "Exempel Cars | Testledare | 2017 – 2020 | Göteborg")]
    [InlineData("Exempel Cars / Dataövningsansvarig / 2017 – 2020", "Exempel Cars | Dataövningsansvarig | 2017 – 2020 | -")]
    [InlineData("Målare Exempelsson / Testledare / 2017 – 2020", "Målare Exempelsson | Testledare | 2017 – 2020 | -")]
    [InlineData("Exempel Cars / Testledare 2019", "Exempel Cars | Testledare 2019 | - | -")]
    [InlineData("Ledde testarbetet. / Exempel Cars / Testledare / 2017 – 2020", "Ledde testarbetet. | Exempel Cars | 2017 – 2020 | Testledare")]
    [InlineData("Montör - Exempel Bygg / 2020 – 2023 // Exempel Cars - Testledare / 2017 – 2020",
        "Montör | Exempel Bygg | 2020 – 2023 | - ## Exempel Cars | Testledare | 2017 – 2020 | -")]
    public void Segment_AnEmployerFirstThatIsNotRead_AcceptedAndKnown(string body, string jobs) => Jobs(body).ShouldBe(jobs);

    [Fact]
    public void Segment_AnEducation_IsReadAsBefore()
    {
        var education = _sut.Segment("Utbildning\nExempelskolan - Civilingenjör\n2017 – 2020").Content.Education.ShouldHaveSingleItem();

        (education.Degree, education.Institution).ShouldBe(("Exempelskolan", "Civilingenjör"));
    }

    [Fact]
    public void Segment_NamesNoVocabularyCanRead_DoNotThrow()
    {
        string[] odd = ["\ud83d ord", "ord \ufffe", "-", "Testledare", "Exempel Cars", "Exempel Cars, Göteborg", "2017 – 2020", new string('a', 5000), ""];
        foreach (var first in odd)
            foreach (var second in odd)
                foreach (var third in odd)
                    Should.NotThrow(() => _sut.Segment($"Arbetslivserfarenhet\n{first} - {second}\n{third}\n{first}\n{second}\n2017 – 2020"));
    }
}
