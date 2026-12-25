using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// ADR 0079 STEG 3 — HTTP wiring + fail-closed IDOR for the skill-proposals read
// (GET /api/v1/resumes/parsed/{id}/skills). The artifact is imported through the real
// import endpoint, so this is the real-Postgres oracle proving the value-converter
// PROJECTION of the skill_proposals jsonb translates and returns a JSON array — WITHOUT
// materialising the aggregate (so the CV-PII shadows are never decrypted; the query is not
// IRequiresFieldEncryptionKey, yet the read succeeds = it never touched the DEK pipeline).
// EXACT mirror of GetParsedResumeOccupationsEndpointTests.
[Collection("Api")]
public class GetParsedResumeSkillsEndpointTests(ApiFactory factory)
{
    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];

    private static async Task<HttpClient> NewAuthedClientAsync(ApiFactory f, CancellationToken ct)
    {
        var client = f.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            f, email: $"skill-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
        return client;
    }

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"skill-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
    }

    private static MultipartFormDataContent PdfForm()
    {
        var part = new ByteArrayContent(PdfBytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return new MultipartFormDataContent { { part, "file", "cv.pdf" } };
    }

    private static async Task<(string ParsedResumeId, string Outcome)> ImportDocxAsync(
        HttpClient client, byte[] docx, CancellationToken ct)
    {
        var part = new ByteArrayContent(docx);
        part.Headers.ContentType = new MediaTypeHeaderValue(CvDocxFixtures.ContentType);
        using var form = new MultipartFormDataContent { { part, "file", "cv.docx" } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        var body = await import.Content.ReadFromJsonAsync<JsonElement>(ct);
        return (body.GetProperty("parsedResumeId").GetString()!,
                body.GetProperty("outcome").GetString()!);
    }

    private static async Task<string> ImportAsync(HttpClient client, CancellationToken ct)
    {
        using var form = PdfForm();
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        return (await import.Content.ReadFromJsonAsync<JsonElement>(ct))
            .GetProperty("parsedResumeId").GetString()!;
    }

    [Fact]
    public async Task GET_skills_without_auth_returns_401()
    {
        var ct = TestContext.Current.CancellationToken;
        var response = await _client.GetAsync($"/api/v1/resumes/parsed/{Guid.NewGuid()}/skills", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GET_skills_unknown_id_returns_404()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var response = await _client.GetAsync($"/api/v1/resumes/parsed/{Guid.NewGuid()}/skills", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Import_then_GET_skills_returns_200_with_a_json_array()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var id = await ImportAsync(_client, ct);

        var get = await _client.GetAsync($"/api/v1/resumes/parsed/{id}/skills", ct);

        // 200 (not 500) proves the jsonb projection translated against real PG without
        // materialising the aggregate (which, with no warmed DEK, would have thrown on the
        // CV-PII shadows). The minimal PDF has no parseable skills, so the resolver yields an
        // empty array — the wiring + projection are what this asserts.
        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await get.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.ValueKind.ShouldBe(JsonValueKind.Array);
    }

    // Mirrors GetParsedResumeOccupationsEndpointTests. This read matters more than its twin:
    // it is the ONLY skill-suggest source there is — no latest_role-style fallback was ever
    // built — so while a promoted parse read as 404 the wizard's skill step had nothing at all
    // to offer on the ordinary upload path.
    [Fact]
    public async Task Auto_promoted_import_then_GET_skills_returns_200_with_the_resolved_array()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var (id, outcome) = await ImportDocxAsync(
            _client, CvDocxFixtures.ConfidentSwedishDeveloperCv(), ct);
        outcome.ShouldBe("Promoted");

        var get = await _client.GetAsync($"/api/v1/resumes/parsed/{id}/skills", ct);

        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await get.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.ValueKind.ShouldBe(JsonValueKind.Array);
        json.GetArrayLength().ShouldBeGreaterThan(0);
    }

    // #2368, ADR 0213: the measurement of the issue, through the real import. Each of the eight terms is the only
    // content of one line under the skills heading. Seven are proposed. Entity Framework is refused, because the
    // only concept is one generation of the product.
    [Fact]
    public async Task Import_of_a_cv_that_lists_the_eight_terms_of_2368_proposes_seven_of_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocx(
            "Anna Andersson",
            "anna.andersson@example.com",
            "070-123 45 67",
            "Stockholm",
            "Profil",
            "Systemutvecklare med flera års erfarenhet av webbtjänster.",
            "Arbetslivserfarenhet",
            "Systemutvecklare, Acme AB, 2021-2024",
            "Byggde och förvaltade webbtjänster.",
            "Utbildning",
            "Systemutvecklare, NBI Handelsakademin, 2016-2018",
            "Kompetenser",
            ".NET",
            "React",
            "Azure",
            "Kubernetes",
            "Excel",
            "Agile",
            "Entity Framework",
            "Truckkort");

        var (id, _) = await ImportDocxAsync(_client, docx, ct);
        var get = await _client.GetAsync($"/api/v1/resumes/parsed/{id}/skills", ct);

        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        var proposals = (await get.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
            .Select(p => $"{p.GetProperty("conceptId").GetString()} {p.GetProperty("label").GetString()}")
            .Order(StringComparer.Ordinal)
            .ToList();
        proposals.ShouldBe(
        [
            "5wab_aFK_gdL MS Excel",
            "HKgZ_SWa_vn8 Windows Azure, molnplattform",
            "TMVb_DnH_etF Agila arbetsmetoder",
            "jbl-dotnet .NET",
            "jbl-kubernetes Kubernetes",
            "jbl-truckkort Truckkort",
            "rWph_YD6_Pgj React",
        ]);
    }

    // The same words in the skill search, and a stored id of our own read back as its label.
    [Fact]
    public async Task The_skill_search_and_the_label_lookup_know_the_additions()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var search = await _client.GetAsync("/api/v1/job-ads/taxonomy/skills/search?q=kubern", ct);
        var labels = await _client.GetAsync(
            "/api/v1/job-ads/taxonomy/skills/labels?ids=jbl-dotnet&ids=rWph_YD6_Pgj&ids=jbl-finns-inte", ct);

        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await search.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
            .Select(o => $"{o.GetProperty("canonicalConceptId").GetString()} {o.GetProperty("label").GetString()}")
            .ShouldBe(["jbl-kubernetes Kubernetes"]);
        labels.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await labels.Content.ReadFromJsonAsync<JsonElement>(ct)).EnumerateArray()
            .Select(o => $"{o.GetProperty("canonicalConceptId").GetString()} {o.GetProperty("label").GetString()}")
            .Order(StringComparer.Ordinal)
            .ShouldBe(["jbl-dotnet .NET", "rWph_YD6_Pgj React"]);
    }

    [Fact]
    public async Task GET_skills_for_a_discarded_parse_returns_404()
    {
        // The other side of the status allow-list, on real Postgres: IgnoreQueryFilters must not
        // hand back an import the user rejected. Discarded is produced by the discard endpoint,
        // the same actor the CV hub invokes.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var id = await ImportAsync(_client, ct);

        var discard = await _client.PostAsync($"/api/v1/resumes/parsed/{id}/discard", content: null, ct);
        discard.IsSuccessStatusCode.ShouldBeTrue();

        var get = await _client.GetAsync($"/api/v1/resumes/parsed/{id}/skills", ct);

        get.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GET_skills_belonging_to_other_user_returns_404()
    {
        var ct = TestContext.Current.CancellationToken;

        var clientA = await NewAuthedClientAsync(_factory, ct);
        var idA = await ImportAsync(clientA, ct);

        var clientB = await NewAuthedClientAsync(_factory, ct);
        var getB = await clientB.GetAsync($"/api/v1/resumes/parsed/{idA}/skills", ct);

        getB.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
