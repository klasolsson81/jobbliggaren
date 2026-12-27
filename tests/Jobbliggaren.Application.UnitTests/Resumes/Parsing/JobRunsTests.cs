using System.Text;
using System.Text.Json;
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
    public void Segment_ATitleOrAHeaderThatEndsInAFullStop_IsReadAsBefore(string body) => ShouldReadAsBefore(body);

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

    // A title that ends in a full stop, with the role held there on a line below the employer, is taken for a sentence.
    // So is an employer above a role and a client: it was read as the title before.
    [Theory]
    [InlineData("Ansvarig för test och kvalitet. / Prov AB / Testledare")]
    [InlineData("Exempels kommun. / Testledare / Prov AB")]
    public void Segment_AnUnknownTitleOrAnEmployerWithAFullStopAboveAKnownRoleAndEmployer_IsTakenOff_AcceptedAndKnown(string lines) =>
        Jobs($"{lines} / 2017 – 2020").ShouldBe("Testledare | Prov AB | 2017 – 2020 | -");

    [Fact]
    public void Segment_LinesNoVocabularyCanRead_DoNotThrow()
    {
        string[] odd = ["\ud83d ord.", "ord \ufffe.", ". .", "- a b.", "a b.", "2017 – 2020", "Prov AB", "Testledare", "\ud83d", ""];
        foreach (var first in odd)
            foreach (var second in odd)
                foreach (var third in odd)
                    foreach (var fourth in odd)
                        Should.NotThrow(() => _sut.Segment($"Arbetslivserfarenhet\n{first}\n{second}\n{third}\n{fourth}"));
    }

    // A semicolon ends no sentence, so with it the lines are read as they were before the rule.
    private void ShouldReadAsBefore(string body)
    {
        var lines = body.Split(" / ").Select(line => line.EndsWith('.') && line.Contains(' ') ? line[..^1] + ";" : line);
        var before = JsonSerializer.Serialize(Read(string.Join(" / ", lines))).Replace(';', '.');
        JsonSerializer.Serialize(Read(body)).ShouldBe(before);
    }
}
