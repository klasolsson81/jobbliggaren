using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Shouldly;
using UglyToad.PdfPig;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// #2365: what an imported PDF proposes, through the real composition: the import endpoint, the
// real extractor and segmenter, the real skill resolver and occupation deriver over the seeded
// taxonomy, and the two proposal reads the guide calls.
[Collection("Api")]
public class ImportProposalsFromPdfTests(ApiFactory factory)
{
    private readonly ApiFactory _factory = factory;

    private static readonly string[] ExpectedSkills =
    [
        "C#",
        "Docker, container-plattform",
        "Git, versionshanteringssystem",
        "PostgreSQL",
        "SQL",
        "Scrum, systemutvecklingsmetod",
        "TypeScript",
    ];

    private static readonly string[] ExpectedOccupations =
    [
        "Lager- och terminalpersonal",
        "Mjukvaru- och systemutvecklare m.fl.",
    ];

    [Fact]
    public async Task A_pdf_with_its_headings_in_place_proposes_the_skills_and_occupations_it_lists()
    {
        var ct = TestContext.Current.CancellationToken;

        var (skills, occupations) = await ImportAndReadProposalsAsync(
            CvPdfFixtures.HeadingsInPlace(CvPdfFixtures.DeveloperThenWarehouseCv), ct);

        skills.ShouldBe(ExpectedSkills);
        occupations.ShouldBe(ExpectedOccupations);
    }

    [Fact]
    public async Task A_one_column_pdf_whose_headings_are_emitted_after_the_body_proposes_the_same()
    {
        var ct = TestContext.Current.CancellationToken;
        var pdf = CvPdfFixtures.HeadingsEmittedAfterBody(CvPdfFixtures.DeveloperThenWarehouseCv);

        var (skills, occupations) = await ImportAndReadProposalsAsync(pdf, ct);

        skills.ShouldBe(ExpectedSkills);
        occupations.ShouldBe(ExpectedOccupations);
    }

    // #2365 PR 2: the skills headings lexicon v9 adds, and a skills heading written with a decoration
    // (ADR 0195 D9). The same CV, so the same proposals.
    [Theory]
    [InlineData("IT-KUNSKAPER")]
    [InlineData("Programmeringsspråk")]
    [InlineData("KOMPETENSER / SKILLS")]
    [InlineData("Kompetenser (urval)")]
    [InlineData("3. Kompetenser")]
    [InlineData("K O M P E T E N S E R")]
    [InlineData("• KOMPETENSER")]
    public async Task A_pdf_whose_skills_heading_is_written_another_way_proposes_the_same(string heading)
    {
        var ct = TestContext.Current.CancellationToken;
        var pdf = CvPdfFixtures.HeadingsInPlace(CvPdfFixtures.WithSkillsHeading(heading), alsoHeading: heading);

        var (skills, occupations) = await ImportAndReadProposalsAsync(pdf, ct);

        skills.ShouldBe(ExpectedSkills);
        occupations.ShouldBe(ExpectedOccupations);
    }

    // #2365 PR 2 (ADR 0195 D8): the skills on the line of their heading, directly below the education.
    [Fact]
    public async Task A_pdf_with_its_skills_on_the_line_of_their_heading_below_the_education_proposes_the_same()
    {
        var ct = TestContext.Current.CancellationToken;
        var pdf = CvPdfFixtures.HeadingsInPlace(CvPdfFixtures.SkillsOnTheLineOfTheirHeading);

        var (skills, occupations) = await ImportAndReadProposalsAsync(pdf, ct);

        skills.ShouldBe(ExpectedSkills);
        occupations.ShouldBe(ExpectedOccupations);
    }

    // #2365 PR 3 (ADR 0210): no skills section is read, so the reserve reads the jobs and the education. Neither
    // the address nor the languages of the CV are among the proposals.
    [Fact]
    public async Task A_pdf_with_an_unlisted_skills_heading_after_the_last_job_proposes_the_skills_below_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var pdf = CvPdfFixtures.HeadingsInPlace(
            CvPdfFixtures.WithoutASkillsSection(
                "TEKNIKER", "C#", "PostgreSQL", "TypeScript", "SQL", "Git", "Docker", "Scrum"),
            alsoHeading: "TEKNIKER");

        var (skills, occupations) = await ImportAndReadProposalsAsync(pdf, ct);

        // "AV-teknik" comes from the heading's own word, which stands among the lines as any other item does.
        skills.ShouldBe(["AV-teknik", .. ExpectedSkills, "datateknik"]);
        occupations.ShouldBe(ExpectedOccupations);
    }

    [Theory]
    [InlineData("Arbetade med PostgreSQL, TypeScript, Git, Docker och Scrum.")]
    [InlineData("Jag bygger gärna i TypeScript mot PostgreSQL. Teamet kör Scrum och vi driftsätter med Git och Docker.")]
    public async Task A_pdf_without_a_skills_section_proposes_the_skills_its_job_text_names(string sentence)
    {
        var ct = TestContext.Current.CancellationToken;
        var pdf = CvPdfFixtures.HeadingsInPlace(CvPdfFixtures.WithoutASkillsSection(sentence));

        var (skills, occupations) = await ImportAndReadProposalsAsync(pdf, ct);

        skills.ShouldBe(
        [
            "Docker, container-plattform", "Git, versionshanteringssystem", "PostgreSQL",
            "Scrum, systemutvecklingsmetod", "TypeScript", "datateknik",
        ]);
        occupations.ShouldBe(ExpectedOccupations);
    }

    // The fixture is what the test above says it is: each heading stands above the line it heads,
    // and enters the content stream after it.
    [Fact]
    public void The_emitted_after_body_fixture_puts_each_heading_above_its_body_and_after_it_in_the_stream()
    {
        var pdf = CvPdfFixtures.HeadingsEmittedAfterBody(CvPdfFixtures.DeveloperThenWarehouseCv);

        using var document = PdfDocument.Open(pdf);

        // The page's letters come in content-stream order, which a word extractor would re-sort. A
        // letter may hold more than one character, so a position in the text is mapped to its letter.
        var letters = document.GetPage(1).Letters;
        var stream = string.Concat(letters.Select(l => l.Value));
        var letterAt = letters.SelectMany((letter, index) => Enumerable.Repeat(index, letter.Value.Length)).ToList();

        int StreamIndex(string text) => stream.IndexOf(text, StringComparison.Ordinal);
        double Baseline(string text) => letters[letterAt[StreamIndex(text)]].StartBaseLine.Y;

        StreamIndex("PostgreSQL").ShouldBeGreaterThanOrEqualTo(0);
        StreamIndex("KOMPETENSER").ShouldBeGreaterThan(StreamIndex("PostgreSQL"));
        Baseline("KOMPETENSER").ShouldBeGreaterThan(Baseline("PostgreSQL"));
        StreamIndex("Lagerarbetare").ShouldBeGreaterThanOrEqualTo(0);
        StreamIndex("ARBETSLIVSERFARENHET").ShouldBeGreaterThan(StreamIndex("Lagerarbetare"));
        Baseline("ARBETSLIVSERFARENHET").ShouldBeGreaterThan(Baseline("Lagerarbetare"));
    }

    private async Task<(string[] Skills, string[] Occupations)> ImportAndReadProposalsAsync(
        byte[] pdf, CancellationToken ct)
    {
        var client = _factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"pdf-proposals-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        var part = new ByteArrayContent(pdf);
        part.Headers.ContentType = new MediaTypeHeaderValue(CvPdfFixtures.ContentType);
        using var form = new MultipartFormDataContent { { part, "file", "cv.pdf" } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        var id = (await import.Content.ReadFromJsonAsync<JsonElement>(ct))
            .GetProperty("parsedResumeId").GetString()!;

        var skills = await ReadLabelsAsync(client, $"/api/v1/resumes/parsed/{id}/skills", ct);
        var occupations = await ReadLabelsAsync(client, $"/api/v1/resumes/parsed/{id}/occupations", ct);
        return (skills, occupations);
    }

    private static async Task<string[]> ReadLabelsAsync(HttpClient client, string url, CancellationToken ct)
    {
        var response = await client.GetAsync(url, ct);
        response.IsSuccessStatusCode.ShouldBeTrue();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return [.. json.EnumerateArray()
            .Select(item => item.GetProperty("label").GetString()!)
            .Order(StringComparer.Ordinal)];
    }
}
