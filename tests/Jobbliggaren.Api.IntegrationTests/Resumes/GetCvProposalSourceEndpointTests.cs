using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// #2369: which import the match setup offers proposals from. Every state is produced through the endpoints
// a user reaches (import, discard, delete), against real Postgres, so the projection of the two jsonb
// columns and the Resumes subquery are both translated here.
[Collection("Api")]
public class GetCvProposalSourceEndpointTests(ApiFactory factory)
{
    private const string Route = "/api/v1/resumes/parsed/proposal-source";

    private readonly ApiFactory _factory = factory;

    private async Task<HttpClient> NewAuthedClientAsync(CancellationToken ct)
    {
        var client = _factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"source-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
        return client;
    }

    private static async Task<JsonElement> ImportAsync(
        HttpClient client, byte[] bytes, string contentType, string fileName, CancellationToken ct)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        using var form = new MultipartFormDataContent { { part, "file", fileName } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        return await import.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    /// <summary>A CV the import saves at once, with occupation and skill proposals.</summary>
    private static async Task<(string ParsedResumeId, string ResumeId)> ImportSavedCvAsync(
        HttpClient client, CancellationToken ct)
    {
        var body = await ImportAsync(
            client, CvDocxFixtures.ConfidentSwedishDeveloperCv(), CvDocxFixtures.ContentType, "sparat.docx", ct);
        body.GetProperty("outcome").GetString().ShouldBe("Promoted");
        return (body.GetProperty("parsedResumeId").GetString()!, body.GetProperty("resumeId").GetString()!);
    }

    /// <summary>A file without readable text: it waits for review and proposes nothing.</summary>
    private static async Task<string> ImportUnreadableCvAsync(HttpClient client, CancellationToken ct)
    {
        byte[] pdf = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];
        var body = await ImportAsync(client, pdf, "application/pdf", "olasligt.pdf", ct);
        body.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        return body.GetProperty("parsedResumeId").GetString()!;
    }

    private static async Task<JsonElement> GetSourceAsync(HttpClient client, CancellationToken ct)
    {
        var response = await client.GetAsync(Route, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    [Fact]
    public async Task Without_auth_returns_401()
    {
        var response = await _factory.CreateClient().GetAsync(Route, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_an_import_returns_200_null()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await NewAuthedClientAsync(ct);

        (await GetSourceAsync(client, ct)).ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_saved_cv_is_the_source_and_both_kinds_of_proposal_are_announced()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await NewAuthedClientAsync(ct);
        var (parsedResumeId, _) = await ImportSavedCvAsync(client, ct);

        var source = await GetSourceAsync(client, ct);

        source.GetProperty("parsedResumeId").GetString().ShouldBe(parsedResumeId);
        source.GetProperty("sourceFileName").GetString().ShouldBe("sparat.docx");
        source.GetProperty("isSaved").GetBoolean().ShouldBeTrue();
        source.GetProperty("hasOccupationProposals").GetBoolean().ShouldBeTrue();
        source.GetProperty("hasSkillProposals").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task An_import_waiting_for_review_is_the_source_and_announces_no_proposal_it_lacks()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await NewAuthedClientAsync(ct);
        var parsedResumeId = await ImportUnreadableCvAsync(client, ct);

        var source = await GetSourceAsync(client, ct);

        source.GetProperty("parsedResumeId").GetString().ShouldBe(parsedResumeId);
        source.GetProperty("isSaved").GetBoolean().ShouldBeFalse();
        source.GetProperty("hasOccupationProposals").GetBoolean().ShouldBeFalse();
        source.GetProperty("hasSkillProposals").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_latest_upload_wins_and_a_discarded_one_gives_way_to_the_one_before()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await NewAuthedClientAsync(ct);
        var (saved, _) = await ImportSavedCvAsync(client, ct);
        var later = await ImportUnreadableCvAsync(client, ct);

        (await GetSourceAsync(client, ct)).GetProperty("parsedResumeId").GetString().ShouldBe(later);

        var discard = await client.PostAsync($"/api/v1/resumes/parsed/{later}/discard", content: null, ct);
        discard.IsSuccessStatusCode.ShouldBeTrue();

        (await GetSourceAsync(client, ct)).GetProperty("parsedResumeId").GetString().ShouldBe(saved);
    }

    [Fact]
    public async Task A_deleted_cv_is_no_longer_a_source()
    {
        // The promoted import row outlives the CV until the retention sweep.
        var ct = TestContext.Current.CancellationToken;
        var client = await NewAuthedClientAsync(ct);
        var (_, resumeId) = await ImportSavedCvAsync(client, ct);

        var delete = await client.DeleteAsync($"/api/v1/resumes/{resumeId}", ct);
        delete.IsSuccessStatusCode.ShouldBeTrue();

        (await GetSourceAsync(client, ct)).ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Another_users_import_is_never_the_source()
    {
        var ct = TestContext.Current.CancellationToken;
        await ImportSavedCvAsync(await NewAuthedClientAsync(ct), ct);
        var other = await NewAuthedClientAsync(ct);

        (await GetSourceAsync(other, ct)).ValueKind.ShouldBe(JsonValueKind.Null);
    }
}
