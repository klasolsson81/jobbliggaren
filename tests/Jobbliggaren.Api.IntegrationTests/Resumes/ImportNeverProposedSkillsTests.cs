using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// #2365, K3 (A): a skill concept that can reveal a special category is never proposed from a CV.
// Through the real composition: the import endpoint, the real extractor, segmenter and resolver, the
// committed never-proposed artefact, the stored skill_proposals column and the read the guide calls.
// Every CV here is invented.
[Collection("Api")]
public class ImportNeverProposedSkillsTests(ApiFactory factory)
{
    private const string Politik = "43Qr_j5v_RHo";
    private const string FackligOrganisation = "AVfY_mxB_iyd";
    private const string CSharp = "rPUY_2rX_2yN";

    private readonly ApiFactory _factory = factory;

    [Fact]
    public async Task A_filtered_concept_listed_under_the_skills_heading_is_neither_stored_nor_offered()
    {
        var ct = TestContext.Current.CancellationToken;
        var docx = CvDocxFixtures.BuildDocx(
            "Anna Andersson",
            "anna.andersson@example.com",
            "Kompetenser",
            "C#, SQL, politik",
            "Facklig organisation");

        var (stored, offered) = await ImportAndReadSkillProposalsAsync(docx, ct);

        stored.ShouldContain(CSharp);
        stored.ShouldNotContain(Politik);
        stored.ShouldNotContain(FackligOrganisation);
        offered.ShouldContain("C#");
        offered.ShouldContain("SQL");
        offered.ShouldNotContain("politik");
        offered.ShouldNotContain("Facklig organisation");
    }

    // security-auditor's control D (2026-12-06): under the last degree, after a blank line, an inline
    // skills heading, and under it an interests line that the segmenter keeps as Skills items.
    [Fact]
    public async Task An_interests_line_under_an_inline_skills_heading_stores_and_offers_no_filtered_concept()
    {
        var ct = TestContext.Current.CancellationToken;
        var docx = CvDocxFixtures.BuildDocx(
            Line("Anna Andersson"),
            Line("anna.andersson@example.com"),
            Line("Utbildning"),
            Line("Systemutvecklare .NET, Exempelskolan, 2016-2018"),
            Line(" "),
            Line("Kompetenser: C#, SQL"),
            Line("Intressen: politik, schack"));

        var (stored, offered) = await ImportAndReadSkillProposalsAsync(docx, ct);

        stored.ShouldContain(CSharp);
        stored.ShouldNotContain(Politik);
        offered.ShouldContain("C#");
        offered.ShouldContain("SQL");
        offered.ShouldNotContain("politik");
    }

    private static Paragraph Line(string text) =>
        new(new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve }));

    private async Task<(string Stored, string[] Offered)> ImportAndReadSkillProposalsAsync(
        byte[] docx, CancellationToken ct)
    {
        var client = _factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"never-proposed-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        var part = new ByteArrayContent(docx);
        part.Headers.ContentType = new MediaTypeHeaderValue(CvDocxFixtures.ContentType);
        using var form = new MultipartFormDataContent { { part, "file", "cv.docx" } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        var id = (await import.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("parsedResumeId").GetGuid();

        var response = await client.GetAsync($"/api/v1/resumes/parsed/{id}/skills", ct);
        response.IsSuccessStatusCode.ShouldBeTrue();
        var offered = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
            .Select(item => item.GetProperty("label").GetString()!)
            .ToArray();

        return (await ReadStoredSkillProposalsAsync(id, ct), offered);
    }

    private async Task<string> ReadStoredSkillProposalsAsync(Guid parsedResumeId, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT skill_proposals::text FROM parsed_resumes WHERE id = @id";
        command.Parameters.AddWithValue("id", parsedResumeId);
        var raw = await command.ExecuteScalarAsync(ct);
        await connection.CloseAsync();
        return raw.ShouldBeOfType<string>();
    }
}
