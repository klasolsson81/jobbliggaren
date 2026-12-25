using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.CompanyWatches;

/// <summary>
/// #560 PR-3 — end-to-end over <c>/api/v1/me/company-watch-criteria</c>: the CRUD round-trip, the
/// composed browse (page + magnitude), the reference tree's cache contract, the preview count, and
/// the IDOR posture (foreign id ≡ unknown id ≡ 404). Register rows are seeded through the
/// production upsert path so the <c>text[]</c> predicate is exercised as production writes it.
/// </summary>
[Collection("Api")]
public class CompanyWatchCriteriaEndpointsTests(ApiFactory factory)
{
    private const string Endpoint = "/api/v1/me/company-watch-criteria";

    // Unique per test class run — the Api collection shares one Postgres, so register rows are
    // namespaced by SNI code to avoid cross-test contamination (the shared-DB seed lesson).
    private const string SniIt = "62100";
    private const string KommunStockholm = "0180";

    private static readonly string[] SniItArray = [SniIt];
    private static readonly string[] KommunStockholmArray = [KommunStockholm];

    // Well-formed five digits, not in SNI 2025 — the existence-validator's target.
    private static readonly string[] UnknownSniArray = ["99998"];

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
    }

    private async Task<string> CreateAsync(CancellationToken ct, string? label = null)
    {
        var response = await _client.PostAsJsonAsync(Endpoint, new
        {
            criteria = new { sniCodes = SniItArray, municipalityCodes = KommunStockholmArray },
            label,
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return json.GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task Endpoints_without_auth_return_401()
    {
        var ct = TestContext.Current.CancellationToken;

        (await _client.GetAsync(Endpoint, ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"{Endpoint}/reference", ct)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
        (await _client.PostAsJsonAsync(Endpoint, new { }, ct)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"{Endpoint}/{Guid.NewGuid()}/companies", ct)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
        (await _client.GetAsync($"{Endpoint}/occupation-divisions?q=systemutvecklare", ct)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_list_patch_delete_roundtrip()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var id = await CreateAsync(ct, label: "IT i Stockholm");

        // List carries the raw codes + label (display labels are FE-derived, Fork G6).
        var list = await _client.GetFromJsonAsync<JsonElement>(Endpoint, ct);
        var item = list.EnumerateArray().Single(c => c.GetProperty("id").GetString() == id);
        item.GetProperty("label").GetString().ShouldBe("IT i Stockholm");
        item.GetProperty("sniCodes").EnumerateArray().Single().GetString().ShouldBe(SniIt);
        item.GetProperty("municipalityCodes").EnumerateArray().Single().GetString()
            .ShouldBe(KommunStockholm);

        // PATCH: present Label renames; absent Criteria untouched.
        var patch = await _client.PatchAsJsonAsync(
            $"{Endpoint}/{id}", new { label = "Nya namnet" }, ct);
        patch.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var renamed = await _client.GetFromJsonAsync<JsonElement>(Endpoint, ct);
        renamed.EnumerateArray().Single(c => c.GetProperty("id").GetString() == id)
            .GetProperty("label").GetString().ShouldBe("Nya namnet");

        // DELETE is HARD (C-D8/G1): 204, then a repeat delete is 404 — the row is GONE.
        (await _client.DeleteAsync($"{Endpoint}/{id}", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);
        (await _client.DeleteAsync($"{Endpoint}/{id}", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);

        // ...and physically gone. There is no filter left to read past: the demolition this comment
        // once anticipated has happened (C-D8/G1), so an ordinary read IS the whole-table read.
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.CompanyWatchCriteria
            .AnyAsync(c => c.Id == new Domain.CompanyWatches.CompanyWatchCriterionId(Guid.Parse(id)), ct))
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Create_with_unknown_sni_code_returns_400_naming_the_code()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var response = await _client.PostAsJsonAsync(Endpoint, new
        {
            criteria = new
            {
                sniCodes = UnknownSniArray,
                municipalityCodes = KommunStockholmArray,
            },
        }, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(ct)).ShouldContain("99998");
    }

    [Fact]
    public async Task Browse_own_criterion_returns_the_page_AND_the_magnitude()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct,
            ("5560000012", "Acme AB"),
            ("5560000020", "Beta AB"),
            ("5560000038", "Gamma AB"));

        var id = await CreateAsync(ct);

        var response = await _client.GetAsync($"{Endpoint}/{id}/companies?page=1&pageSize=2", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // The composed response: the PAGE (pagination quantities) and the MAGNITUDE (the honest
        // "N företag" number) arrive as separate members — the FE can never conflate them.
        var companies = body.GetProperty("companies");
        companies.GetProperty("items").GetArrayLength().ShouldBe(2);
        companies.GetProperty("totalCount").GetInt32().ShouldBe(3);

        var magnitude = body.GetProperty("magnitude");
        magnitude.GetProperty("magnitude").GetInt32().ShouldBe(3);
        magnitude.GetProperty("saturated").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Browse_foreign_criterion_is_the_identical_404()
    {
        var ct = TestContext.Current.CancellationToken;

        // User A creates a criterion...
        await AuthenticateAsync(ct);
        var theirId = await CreateAsync(ct);

        // ...user B probes it, plus an id that exists for nobody.
        var clientB = _factory.CreateClient();
        var sessionB = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionB);

        var foreign = await clientB.GetAsync($"{Endpoint}/{theirId}/companies", ct);
        var unknown = await clientB.GetAsync($"{Endpoint}/{Guid.NewGuid()}/companies", ct);

        // IDOR posture (C-D10/ADR 0031): both are 404 — never 403, never distinguishable.
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reference_returns_the_tree_with_ETag_and_304_on_IfNoneMatch()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var first = await _client.GetAsync($"{Endpoint}/reference", ct);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        first.Headers.ETag.ShouldNotBeNull();
        first.Headers.CacheControl!.ToString().ShouldContain("private");

        var tree = await first.Content.ReadFromJsonAsync<JsonElement>(ct);
        tree.GetProperty("sni").GetArrayLength().ShouldBe(22);
        tree.GetProperty("lan").GetArrayLength().ShouldBe(21);
        tree.GetProperty("sniVersion").GetString().ShouldNotBeNullOrWhiteSpace();

        var request = new HttpRequestMessage(HttpMethod.Get, $"{Endpoint}/reference");
        request.Headers.IfNoneMatch.Add(
            new System.Net.Http.Headers.EntityTagHeaderValue(first.Headers.ETag!.Tag, isWeak: true));
        var second = await _client.SendAsync(request, ct);
        second.StatusCode.ShouldBe(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task PreviewCount_counts_an_unsaved_criterion_and_400s_a_missing_axis()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct, ("5560000046", "Delta AB"));

        var ok = await _client.PostAsJsonAsync($"{Endpoint}/preview-count", new
        {
            criteria = new { sniCodes = SniItArray, municipalityCodes = KommunStockholmArray },
        }, ct);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ok.Content.ReadFromJsonAsync<JsonElement>(ct))
            .GetProperty("magnitude").GetInt32().ShouldBeGreaterThanOrEqualTo(1);

        var missingAxis = await _client.PostAsJsonAsync($"{Endpoint}/preview-count", new
        {
            criteria = new { sniCodes = SniItArray, municipalityCodes = Array.Empty<string>() },
        }, ct);
        missingAxis.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Patch_blank_label_clears_it_and_an_absent_label_is_left_untouched()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var id = await CreateAsync(ct, label: "IT i Stockholm");

        // Present-but-BLANK label ("" — exactly what the FE sends from an emptied field) CLEARS it.
        // The three-state contract's clear-branch is proven ONLY at the wire here: the handler unit
        // test constructs the command directly, so nothing else proves that JSON "" binds to a
        // PRESENT-blank (→ clear) rather than an ABSENT (→ untouched) Label.
        var cleared = await _client.PatchAsJsonAsync($"{Endpoint}/{id}", new { label = "" }, ct);
        cleared.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        LabelOf(await _client.GetFromJsonAsync<JsonElement>(Endpoint, ct), id).ShouldBeNull();

        // A PATCH that OMITS label (only criteria present) leaves the now-null label untouched — the
        // absent-vs-blank distinction must survive JSON binding, or "no change" silently becomes
        // "clear" (and vice versa). Criteria unchanged in value; the assertion is about the label.
        var criteriaOnly = await _client.PatchAsJsonAsync(
            $"{Endpoint}/{id}",
            new { criteria = new { sniCodes = SniItArray, municipalityCodes = KommunStockholmArray } },
            ct);
        criteriaOnly.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        LabelOf(await _client.GetFromJsonAsync<JsonElement>(Endpoint, ct), id).ShouldBeNull();
    }

    [Fact]
    public async Task Reference_serves_the_full_tree_when_the_IfNoneMatch_ETag_is_stale()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        // The counterfactual the happy-path 304 test cannot supply: the 304 fast-path must fire ONLY
        // on an EXACT ETag match. A stale/wrong ETag (the shape a picker cached before the dataset
        // version changed) must get the FULL 200 body — a loose or inverted comparison would answer
        // "not modified" for data that IS different, and the picker would render a stale tree.
        var request = new HttpRequestMessage(HttpMethod.Get, $"{Endpoint}/reference");
        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue("\"stale-and-wrong\"", isWeak: true));
        var response = await _client.SendAsync(request, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(ct))
            .GetProperty("sni").GetArrayLength().ShouldBe(22);
    }

    // Reads a criterion's label from the list response, tolerant of both null-serialized and
    // null-ignored JSON configs (a cleared label may arrive as `label: null` or be omitted entirely).
    private static string? LabelOf(JsonElement list, string id)
    {
        var item = list.EnumerateArray().Single(c => c.GetProperty("id").GetString() == id);
        return item.TryGetProperty("label", out var label) && label.ValueKind != JsonValueKind.Null
            ? label.GetString()
            : null;
    }

    [Fact]
    public async Task Ad_browse_own_criterion_returns_the_page_AND_the_magnitude()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct,
            ("5560000012", "Acme AB"),
            ("5560000020", "Beta AB"));

        // Three Active ads at Acme, one at Beta, and one at an employer this criterion does NOT
        // match — the last is what makes the join's WHERE observable rather than assumed.
        await SeedAdsAsync(ct,
            ("5560000012", 3, JobAdStatus.Active),
            ("5560000020", 1, JobAdStatus.Active),
            ("5569999999", 4, JobAdStatus.Active));

        var id = await CreateAsync(ct);

        // #1681 part 2 (ADR 0139) — the criterion's company set is resolved OUT of the request
        // path, so the ad page and the magnitude below exist only after a materialisation run.
        // Without it the endpoint honestly answers "inte räknad än" — the correct behaviour, and
        // the one CompanyWatchBrowseQueryPlanTests pins; it is simply not what this test is about.
        await MaterialiseAsync(ct);

        var response = await _client.GetAsync($"{Endpoint}/{id}/ads?page=1&pageSize=2", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // Same composed shape as /companies: the PAGE (pagination quantities) and the MAGNITUDE (the
        // honest "N aktiva annonser") arrive as separate members, so the FE cannot conflate them.
        var ads = body.GetProperty("ads");
        ads.GetProperty("items").GetArrayLength().ShouldBe(2);
        ads.GetProperty("totalCount").GetInt32().ShouldBe(4);

        var magnitude = body.GetProperty("magnitude");
        magnitude.GetProperty("magnitude").GetInt32().ShouldBe(4);
        magnitude.GetProperty("saturated").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Ad_browse_excludes_archived_ads_and_unmatched_employers()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct, ("5560000012", "Acme AB"));

        // Two Active ads and two Archived ones at the SAME matched employer, plus ads at an employer
        // outside the criterion. Only the two Active ones at Acme may be counted.
        await SeedAdsAsync(ct,
            ("5560000012", 2, JobAdStatus.Active),
            ("5560000012", 2, JobAdStatus.Archived),
            ("5569999999", 5, JobAdStatus.Active));

        var id = await CreateAsync(ct);

        // #1681 part 2 (ADR 0139) — the criterion's company set is resolved OUT of the request
        // path, so the ad page and the magnitude below exist only after a materialisation run.
        // Without it the endpoint honestly answers "inte räknad än" — the correct behaviour, and
        // the one CompanyWatchBrowseQueryPlanTests pins; it is simply not what this test is about.
        await MaterialiseAsync(ct);

        // #1656 (b) — /ad-count composes two questions now. `ads` is this assertion's; `matching`
        // has its own oracle in CriterionMatchingAdCountApiTests.
        var count = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ad-count", ct);
        count.GetProperty("ads").GetProperty("magnitude").GetInt32().ShouldBe(2);

        var body = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ads", ct);
        var items = body.GetProperty("ads").GetProperty("items");
        items.GetArrayLength().ShouldBe(2);
        foreach (var item in items.EnumerateArray())
            item.GetProperty("status").GetString().ShouldBe(JobAdStatus.Active.Value);
    }

    [Fact]
    public async Task Ad_browse_orders_newest_first_across_the_wire()
    {
        // The port publishes published_at DESC and the handler re-states it; this is the only test
        // that sees the order the FE actually receives, through both.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct, ("5560000012", "Acme AB"));
        await SeedAdsAsync(ct, ("5560000012", 5, JobAdStatus.Active));

        var id = await CreateAsync(ct);

        // #1681 part 2 (ADR 0139) — the criterion's company set is resolved OUT of the request
        // path, so the ad page and the magnitude below exist only after a materialisation run.
        // Without it the endpoint honestly answers "inte räknad än" — the correct behaviour, and
        // the one CompanyWatchBrowseQueryPlanTests pins; it is simply not what this test is about.
        await MaterialiseAsync(ct);

        var body = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ads", ct);
        var published = body.GetProperty("ads").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("publishedAt").GetDateTimeOffset())
            .ToList();

        published.Count.ShouldBe(5);
        published.ShouldBe(published.OrderByDescending(p => p).ToList());
    }

    [Fact]
    public async Task Ad_endpoints_for_a_foreign_criterion_are_the_identical_404()
    {
        var ct = TestContext.Current.CancellationToken;

        await AuthenticateAsync(ct);
        var theirId = await CreateAsync(ct);

        var clientB = _factory.CreateClient();
        var sessionB = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionB);

        var foreignAds = await clientB.GetAsync($"{Endpoint}/{theirId}/ads", ct);
        var unknownAds = await clientB.GetAsync($"{Endpoint}/{Guid.NewGuid()}/ads", ct);
        var foreignCount = await clientB.GetAsync($"{Endpoint}/{theirId}/ad-count", ct);
        var unknownCount = await clientB.GetAsync($"{Endpoint}/{Guid.NewGuid()}/ad-count", ct);

        // IDOR posture (C-D10/ADR 0031): 404 on both surfaces, for both causes, never 403 and never
        // distinguishable — otherwise the ad routes would become the existence oracle /companies is
        // careful not to be.
        foreignAds.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknownAds.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreignCount.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknownCount.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("page=101")]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=0")]
    public async Task Ad_browse_rejects_transport_bounds_with_400_never_500(string query)
    {
        // The validator's bounds and the port's count cap are one knowledge piece: rejecting the
        // out-of-range page is what makes "TotalPages never exceeds MaxPage" true rather than
        // hopeful. And the failure MODE matters as much as the rejection — CompanyBrowseCriteria's
        // constructor throws ArgumentOutOfRangeException, so a missing validator rule is not a
        // permissive 200 but a 500. Only the pageSize bound could actually produce one before this
        // test existed (test-writer §3).
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var id = await CreateAsync(ct);

        var response = await _client.GetAsync($"{Endpoint}/{id}/ads?{query}", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// #1682 — the occupation block's read at the wire, and the one seam no other test crosses: the
    /// profile is keyed on <c>job_ads.occupation_group_concept_id</c> as the ACL writes it, the occupation
    /// search answers with group ids out of the taxonomy, and the feature
    /// is alive only while those are one keyspace. A drift there is SILENT — every word answers "too
    /// few ads" at zero, an honest refusal over a dead feature, green suite — so the ads here carry the
    /// deriver test's own golden id (<see cref="MjukvaraGroup"/>, provenance in
    /// <c>OccupationCodeDeriverIntegrationTests</c>) and the assertion runs through the real search,
    /// the real builder out of the Api's own graph, and the real endpoint. The 400 and the cache
    /// header are proven only here: the handler unit test constructs the query directly.
    /// </summary>
    [Fact]
    public async Task OccupationDivisions_answers_from_the_profile_the_job_built_over_the_ads_the_ACL_keyed_and_400s_below_the_floor()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        await SeedRegisterAsync(ct, ("5560000062", "Kodhuset AB"));
        await SeedRegisterRowAsync("5560000078", "Bemanningshuset AB", "78200", ct);
        // 21 = the derived floor (100 / 5 + 1): one fewer and the answer is a refusal, not a profile.
        // Split 20 / 1: the single ad under huvudgrupp 78 is 4.76 %, under the 5 % cut, so the
        // below-threshold residual on the wire is a real number produced end-to-end, never a zero.
        await SeedOccupationAdsAsync(MjukvaraGroup, ct, ("5560000062", 20), ("5560000078", 1));
        await BuildProfileAsync(ct);

        var ok = await _client.GetAsync($"{Endpoint}/occupation-divisions?q=systemutvecklare", ct);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        ok.Headers.CacheControl!.ToString().ShouldContain("private");
        ok.Headers.CacheControl!.ToString().ShouldContain("no-store");

        var body = await ok.Content.ReadFromJsonAsync<JsonElement>(ct);
        body.GetProperty("word").GetString().ShouldBe("systemutvecklare");
        var mjukvara = body.GetProperty("occupations").EnumerateArray()
            .Single(o => o.GetProperty("occupationGroupConceptId").GetString() == MjukvaraGroup);
        mjukvara.GetProperty("state").GetString().ShouldBe("profiled");
        mjukvara.GetProperty("totalAds").GetInt32().ShouldBe(21);
        var division = mjukvara.GetProperty("divisions").EnumerateArray().ShouldHaveSingleItem();
        division.GetProperty("code").GetString().ShouldBe("62");
        division.GetProperty("adCount").GetInt32().ShouldBe(20);
        division.GetProperty("sharePercent").GetInt32().ShouldBe(95, "20/21 = 95.24 %");
        mjukvara.GetProperty("belowThresholdAdCount").GetInt32().ShouldBe(1, "the 78 ad: 1/21 = 4.76 %, under the cut");
        mjukvara.GetProperty("belowThresholdSharePercent").GetInt32().ShouldBe(5);
        mjukvara.GetProperty("withoutDivisionAdCount").GetInt32().ShouldBe(0);
        mjukvara.GetProperty("matchedNames").EnumerateArray().Select(n => n.GetString())
            .ShouldBe(["Systemutvecklare/Programmerare"]);

        // #2209 — the common words the CV deriver's spread gate drops. Each group is listed once.
        foreach (var (word, atLeast) in new[] { ("projektledare", 14), ("ingenjör", 30), ("chef", 47) })
        {
            var broad = await _client.GetFromJsonAsync<JsonElement>(
                $"{Endpoint}/occupation-divisions?q={Uri.EscapeDataString(word)}", ct);
            var groups = broad.GetProperty("occupations").EnumerateArray()
                .Select(o => o.GetProperty("occupationGroupConceptId").GetString()).ToList();
            groups.Count.ShouldBeGreaterThanOrEqualTo(atLeast, word);
            groups.ShouldBeUnique();
            (broad.GetProperty("hitsNotShown").GetInt32() > 0).ShouldBe(word == "chef", word);
        }

        (await _client.GetAsync($"{Endpoint}/occupation-divisions?q=a", ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await _client.GetAsync($"{Endpoint}/occupation-divisions", ct)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest, "a missing q binds to the empty word, which the validator refuses");
    }

    /// <summary>The deriver test's golden ssyk-4 id for "Mjukvaru- och systemutvecklare m.fl.".</summary>
    private const string MjukvaraGroup = "DJh5_yyF_hEM";

    /// <summary>
    /// Active ads under one occupation group, split across employers, through <c>JobAd.Import</c> with
    /// the group in the payload the way the ACL reads it out (<c>TestFacets.FromPayload</c>). Owns the
    /// group's slice of the shared table first: the profile counts every ad under the id, so a row
    /// left by another class's run would inflate the denominator these assertions rest on.
    /// </summary>
    private async Task SeedOccupationAdsAsync(
        string occupationGroupConceptId, CancellationToken ct, params (string OrgNr, int Count)[] employers)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM job_ads WHERE occupation_group_concept_id = {0};", [occupationGroupConceptId], ct);

        var published = new DateTimeOffset(2026, 9, 12, 10, 0, 0, TimeSpan.Zero);
        var offset = 0;
        foreach (var (orgNr, count) in employers)
        {
            for (var i = 0; i < count; i++)
            {
                var externalId = $"ext-{Guid.NewGuid():N}";
                var payload =
                    $"{{\"id\":\"{externalId}\",\"employer\":{{\"organization_number\":\"{orgNr}\"}},"
                    + $"\"occupation_group\":{{\"concept_id\":\"{occupationGroupConceptId}\"}}}}";
                var import = JobAd.Import(
                    title: $"Systemutvecklare {offset}",
                    company: Company.Create($"Bolag {orgNr}").Value,
                    description: "beskrivning",
                    url: $"https://example.com/jobs/{externalId}",
                    external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                    rawPayload: payload,
                    facets: TestFacets.FromPayload(payload),
                    publishedAt: published.AddHours(-offset),
                    // Relative to the host's own clock: the reads drop an ad whose last application day has passed (#2279).
                    expiresAt: DateTimeOffset.UtcNow.AddDays(14),
                    clock: new FixedClock(published.AddHours(-offset)),
                    declaredContacts: [],
                    applicationUrl: null, extractTerms: TestKeywordExtraction.None);
                import.IsSuccess.ShouldBeTrue($"seed: JobAd.Import måste lyckas ({import.Error?.Code})");
                db.JobAds.Add(import.Value);
                offset++;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>One Active register row with its own primary SNI code, through the production upsert.</summary>
    private async Task SeedRegisterRowAsync(string orgNr, string name, string sni, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = new ScbCompanyRegisterEntry
        {
            OrganizationNumber = orgNr,
            Name = name,
            SeatMunicipalityCode = KommunStockholm,
            SeatMunicipalityName = "Stockholm",
            SniCodes = [sni],
            HasAdvertisingBlock = false,
            ScbStatusRaw = "1",
            Status = CompanyRegisterStatus.Active,
        };
        await new ScbCompanyRegisterStore(db).UpsertBatchAsync(
            [entry], new DateTimeOffset(2026, 7, 16, 10, 0, 0, TimeSpan.Zero), ct);
    }

    /// <summary>The PRODUCTION builder out of the Api's own graph — the profile has exactly one writer.</summary>
    private async Task BuildProfileAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider
            .GetRequiredService<IOccupationDivisionProfileBuilder>()
            .BuildAsync(ct);
        result.RowsWritten.ShouldBeGreaterThan(0, "the builder is enabled by default in the Api graph too");
    }

    /// <summary>
    /// Seeds Active/Archived <c>job_ads</c> for given employers through the production ingest entry
    /// point (<c>JobAd.Import</c>, then the archive transition) — so the rows these assertions rest on
    /// are ones <c>src/</c> produces (CLAUDE.md §5 <c>Tests:</c>). Like
    /// <see cref="SeedRegisterAsync"/> it first clears its own slice of the shared table, because the
    /// Api collection shares one Postgres and a previous run's ads would inflate the counts.
    /// </summary>
    private async Task SeedAdsAsync(
        CancellationToken ct, params (string OrgNr, int Count, JobAdStatus Status)[] rows)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var orgNrs = rows.Select(r => r.OrgNr).Distinct().ToArray();
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM job_ads WHERE organization_number = ANY({0});", [orgNrs], ct);

        var published = new DateTimeOffset(2026, 9, 4, 10, 0, 0, TimeSpan.Zero);
        var offset = 0;

        foreach (var (orgNr, count, status) in rows)
        {
            for (var i = 0; i < count; i++)
            {
                var externalId = $"ext-{Guid.NewGuid():N}";
                // The org.nr reaches the column the way production's ACL puts it there: parsed OUT
                // of the payload, not handed in as a separate argument beside it.
                var payload = $"{{\"id\":\"{externalId}\",\"employer\":{{\"organization_number\":\"{orgNr}\"}}}}";
                var import = JobAd.Import(
                    title: $"Roll {offset}",
                    company: Company.Create("Seedad AB").Value,
                    description: "beskrivning",
                    url: $"https://example.com/jobs/{externalId}",
                    external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                    rawPayload: payload,
                    facets: TestFacets.FromPayload(payload),
                    publishedAt: published.AddDays(-offset),
                    // Relative to the host's own clock: the reads drop an ad whose last application day has passed (#2279).
                    expiresAt: DateTimeOffset.UtcNow.AddDays(14),
                    clock: new FixedClock(published.AddDays(-offset)),
                    declaredContacts: [],
                    applicationUrl: null, extractTerms: TestKeywordExtraction.None);
                import.IsSuccess.ShouldBeTrue($"seed: JobAd.Import måste lyckas ({import.Error?.Code})");

                if (status == JobAdStatus.Archived)
                {
                    var archived = import.Value.Archive(new FixedClock(published));
                    archived.IsSuccess.ShouldBeTrue(
                        $"seed: JobAd.Archive måste lyckas ({archived.Error?.Code})");
                }

                db.JobAds.Add(import.Value);
                offset++;
            }
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// #1681 part 2 (ADR 0139) — runs the PRODUCTION materialisation job. The ad-side reads answer
    /// from the member set it writes rather than from a live register join, so a criterion nobody has
    /// materialised reports "not materialised": an empty page and an absent magnitude, never a zero
    /// and never the old live number.
    ///
    /// <para>
    /// The real <c>ICompanyWatchCriterionMaterialiser</c> out of the Api's own graph, never a
    /// hand-written member row — the two derived tables have exactly one writer in <c>src/</c>, and
    /// these assertions rest on what IT produces (CLAUDE.md §5 <c>Tests:</c>).
    /// </para>
    /// </summary>
    private async Task MaterialiseAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var materialiser = scope.ServiceProvider
            .GetRequiredService<ICompanyWatchCriterionMaterialiser>();
        await materialiser.MaterialiseAsync(ct);
    }

    /// <summary>Test clock — the house form in this project (parity the Applications suites).</summary>
    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>
    /// Seeds Active register companies matching the test criterion, through the production upsert
    /// path. The Api collection shares one Postgres — rows accumulate, so tests assert against
    /// their OWN org.nrs (and the magnitude/count assertions seed all rows they count).
    /// </summary>
    private async Task SeedRegisterAsync(CancellationToken ct, params (string OrgNr, string Name)[] rows)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Own the predicate's slice of the shared table: these tests count rows matching
        // (SniIt ∧ KommunStockholm), so stale rows from a previous run would inflate the counts.
        await db.Database.ExecuteSqlRawAsync(
            $"DELETE FROM company_register WHERE sni_codes && ARRAY['{SniIt}']::text[];", ct);

        var entries = rows.Select(r => new ScbCompanyRegisterEntry
        {
            OrganizationNumber = r.OrgNr,
            Name = r.Name,
            SeatMunicipalityCode = KommunStockholm,
            SeatMunicipalityName = "Stockholm",
            SniCodes = [SniIt],
            HasAdvertisingBlock = false,
            ScbStatusRaw = "1",
            Status = CompanyRegisterStatus.Active,
        }).ToList();

        await new ScbCompanyRegisterStore(db).UpsertBatchAsync(
            entries, new DateTimeOffset(2026, 7, 16, 10, 0, 0, TimeSpan.Zero), ct);
    }
}
