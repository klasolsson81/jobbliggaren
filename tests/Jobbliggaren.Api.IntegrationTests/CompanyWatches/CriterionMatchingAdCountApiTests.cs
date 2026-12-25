using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.CompanyWatches;

/// <summary>
/// #1656 (b) — end-to-end on the wired API: a smart watch's PERSONAL ad count, and the view it links
/// to.
///
/// <para>
/// <b>The oracle is that the number and its destination are the SAME set.</b> Klas's condition is
/// that the count is "klickbart till exakt de annonserna", and this surface has shipped the opposite
/// twice (#1407, #1471): a count computed one way beside a link that lands on another. So the
/// assertions tie <c>/ad-count</c>'s <c>matching.count</c> to <c>/ads?onlyMatching=true</c>'s
/// <c>totalCount</c> AND to the identity of the ads that come back — cardinality alone would pass
/// for two different sets of the same size.
/// </para>
///
/// <para>
/// Testcontainers-only, and not incidentally: the grade rides STORED generated shadow columns and
/// <c>GradeRankExpression</c>'s SQL, the register join is raw SQL over a table that is not on
/// <c>IAppDbContext</c>, and the ad order is Postgres's. InMemory hides all three.
/// </para>
///
/// <para>
/// The <c>[Collection("Api")]</c> Postgres is SHARED and never reset, so this class owns its own SNI
/// leaf (62900, distinct from <see cref="CompanyWatchCriteriaEndpointsTests"/>'s 62100) and clears
/// only that slice, plus a Guid-suffixed occupation group per test.
/// </para>
/// </summary>
[Collection("Api")]
public class CriterionMatchingAdCountApiTests(ApiFactory factory)
{
    private const string Endpoint = "/api/v1/me/company-watch-criteria";
    private const string PrefsEndpoint = "/api/v1/me/match-preferences";

    // This class's own slice of the shared register. 62900 is a real SNI leaf and is NOT the one the
    // sibling endpoint suite seeds, so neither class's slice-delete can empty the other's fixture.
    private const string SniOwn = "62900";
    private const string KommunGoteborg = "1480";

    private readonly HttpClient _client = factory.CreateClient();
    private readonly ApiFactory _factory = factory;

    [Fact]
    public async Task Count_equals_the_set_the_matching_view_paginates()
    {
        var ct = TestContext.Current.CancellationToken;
        var group = NewGroup();
        var region = NewRegion();
        var orgNr = NewOrgNr();

        await SeedRegisterAsync(orgNr, ct);
        // Three ads that grade >= Good for the profile below, and two the same employer posted that
        // carry no occupation group at all (rank 0). A count over the criterion's ADS would say 5.
        await SeedAdsAsync(orgNr, matching: 3, unmatched: 2, group, region, ct);

        await AuthenticateAsync(ct);
        await SetPreferencesAsync(group, region, ct);
        var id = await CreateCriterionAsync(ct);

        // #1681 part 2 — the criterion's company set is resolved OUT of the request path, so
        // the ad numbers below exist only after a materialisation run. Without this the endpoint
        // honestly answers "inte räknad än", which is the correct behaviour and not the one
        // under test here.
        await MaterialiseAsync(ct);

        var count = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ad-count", ct);

        // The criterion HAS five active ads; three of them match. Both numbers arrive together, and
        // reading one where the other is meant is the mistake the separate members exist to prevent.
        count.GetProperty("ads").GetProperty("magnitude").GetInt32().ShouldBe(5);
        count.GetProperty("matching").GetProperty("count").GetInt32().ShouldBe(3);
        count.GetProperty("matching").GetProperty("tooBroad").GetBoolean().ShouldBeFalse();

        var filtered = await _client.GetFromJsonAsync<JsonElement>(
            $"{Endpoint}/{id}/ads?onlyMatching=true", ct);

        // The destination's total is the SAME number the detail page rendered.
        filtered.GetProperty("ads").GetProperty("totalCount").GetInt32().ShouldBe(3);
        filtered.GetProperty("matching").GetProperty("count").GetInt32().ShouldBe(3);

        // ...and the same ADS, not merely the same many. A set of three unmatched ads would satisfy
        // every cardinality assertion above.
        var titles = filtered.GetProperty("ads").GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("title").GetString())
            .ToList();
        titles.Count.ShouldBe(3);
        titles.ShouldAllBe(t => t!.StartsWith("Matchande", StringComparison.Ordinal));

        // The unfiltered view still shows all five, so the filter is a real narrowing rather than a
        // fixture that only ever had three ads (test-writer V5 — a baseline the null case shares).
        var all = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ads", ct);
        all.GetProperty("ads").GetProperty("totalCount").GetInt32().ShouldBe(5);
        all.GetProperty("matching").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Count_is_null_without_a_stated_occupation_and_the_filter_stays_inert()
    {
        var ct = TestContext.Current.CancellationToken;
        var orgNr = NewOrgNr();

        await SeedRegisterAsync(orgNr, ct);
        await SeedAdsAsync(orgNr, matching: 0, unmatched: 4, NewGroup(), NewRegion(), ct);

        // Authenticated but with NO preferences set: matching is undefined for this user.
        await AuthenticateAsync(ct);
        var id = await CreateCriterionAsync(ct);

        // #1681 part 2 — the criterion's company set is resolved OUT of the request path, so
        // the ad numbers below exist only after a materialisation run. Without this the endpoint
        // honestly answers "inte räknad än", which is the correct behaviour and not the one
        // under test here.
        await MaterialiseAsync(ct);

        var count = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ad-count", ct);

        // Present and null on the wire (JsonValueKind.Null), never absent and never 0. A 0 would
        // tell a user with no stated occupation that nothing matches them.
        count.GetProperty("matching").GetProperty("count").ValueKind.ShouldBe(JsonValueKind.Null);
        count.GetProperty("matching").GetProperty("tooBroad").GetBoolean().ShouldBeFalse();

        var filtered = await _client.GetFromJsonAsync<JsonElement>(
            $"{Endpoint}/{id}/ads?onlyMatching=true", ct);

        // INERT, not empty: all four ads are delivered. An empty list here would assert that none of
        // them matches, which is exactly what an unassessable profile cannot establish.
        filtered.GetProperty("ads").GetProperty("totalCount").GetInt32().ShouldBe(4);
        filtered.GetProperty("matching").GetProperty("count").ValueKind
            .ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Count_is_zero_when_the_profile_matches_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var orgNr = NewOrgNr();

        await SeedRegisterAsync(orgNr, ct);
        await SeedAdsAsync(orgNr, matching: 0, unmatched: 3, NewGroup(), NewRegion(), ct);

        await AuthenticateAsync(ct);
        // A profile stating an occupation NO seeded ad carries.
        await SetPreferencesAsync(NewGroup(), NewRegion(), ct);
        var id = await CreateCriterionAsync(ct);

        // #1681 part 2 — the criterion's company set is resolved OUT of the request path, so
        // the ad numbers below exist only after a materialisation run. Without this the endpoint
        // honestly answers "inte räknad än", which is the correct behaviour and not the one
        // under test here.
        await MaterialiseAsync(ct);

        var count = await _client.GetFromJsonAsync<JsonElement>($"{Endpoint}/{id}/ad-count", ct);

        // The criterion HAS three active ads; none of them match. Without this line a fixture that
        // stopped joining would read identically -- "no matching ads" and "no ads" are the same 0.
        count.GetProperty("ads").GetProperty("magnitude").GetInt32().ShouldBe(3);

        // A real 0, and it is a DIFFERENT wire shape from the not-assessed arm above. Collapsing the
        // two is the whole hazard: one means "nothing matches you", the other "we did not measure".
        count.GetProperty("matching").GetProperty("count").GetInt32().ShouldBe(0);
        count.GetProperty("matching").GetProperty("tooBroad").GetBoolean().ShouldBeFalse();

        var filtered = await _client.GetFromJsonAsync<JsonElement>(
            $"{Endpoint}/{id}/ads?onlyMatching=true", ct);
        filtered.GetProperty("ads").GetProperty("totalCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Another_users_criterion_is_404_on_both_ad_routes()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedRegisterAsync(NewOrgNr(), ct);
        await AuthenticateAsync(ct);
        var theirId = await CreateCriterionAsync(ct);

        // The owner reaches it, so the 404s below are the cross-user gate and not a route that
        // answers 404 for everybody.
        (await _client.GetAsync($"{Endpoint}/{theirId}/ad-count", ct)).StatusCode
            .ShouldBe(HttpStatusCode.OK);

        var other = _factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        other.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        // Unknown and cross-user are the same answer on both routes, so neither is an existence
        // oracle -- and the matching send must not turn a 404 into a 200 with a null count.
        (await other.GetAsync($"{Endpoint}/{theirId}/ad-count", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
        (await other.GetAsync($"{Endpoint}/{theirId}/ads?onlyMatching=true", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_deleted_criterion_is_404_on_both_ad_routes()
    {
        // #1656 (b) moved the magnitude to the FIRST send on both routes, so the deleted-criterion
        // path now runs through a different send than it used to. The property is unchanged and is
        // asserted rather than assumed: whichever send sees the criterion gone answers null, and the
        // route 404s. (The mid-request race — deleted BETWEEN two sends — cannot be provoked over
        // HTTP; it is the same null-to-404 mapping, taken by the later send.)
        var ct = TestContext.Current.CancellationToken;
        var orgNr = NewOrgNr();

        await SeedRegisterAsync(orgNr, ct);
        await AuthenticateAsync(ct);
        var id = await CreateCriterionAsync(ct);

        // Alive first, so the 404s below are the deletion and not a fixture that never worked.
        (await _client.GetAsync($"{Endpoint}/{id}/ad-count", ct)).StatusCode
            .ShouldBe(HttpStatusCode.OK);

        (await _client.DeleteAsync($"{Endpoint}/{id}", ct)).IsSuccessStatusCode.ShouldBeTrue();

        (await _client.GetAsync($"{Endpoint}/{id}/ad-count", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
        (await _client.GetAsync($"{Endpoint}/{id}/ads?onlyMatching=true", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
        (await _client.GetAsync($"{Endpoint}/{id}/ads", ct)).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public void The_resolver_lives_exactly_one_request()
    {
        // The memo is a CORRECTNESS mechanism, not a cache, and a one-word registration change kills
        // it without failing any outcome assertion. Transient gives every handler its own resolver --
        // two measurements at two instants again, which is the divergence the type exists to close.
        // Singleton lets a memo keyed on criterion id outlive the user whose profile it was built
        // for. Asserted behaviourally so both mutations die, not by reading the descriptor back.
        using var first = _factory.Services.CreateScope();
        var a = first.ServiceProvider.GetRequiredService<CriterionMatchingAdSetResolver>();
        var b = first.ServiceProvider.GetRequiredService<CriterionMatchingAdSetResolver>();
        a.ShouldBeSameAs(b);

        using var second = _factory.Services.CreateScope();
        second.ServiceProvider.GetRequiredService<CriterionMatchingAdSetResolver>()
            .ShouldNotBeSameAs(a);
    }

    // ── Fixture ────────────────────────────────────────────────────────────────────────────────

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
    }

    /// <summary>occupation + region so a matching ad grades Good.</summary>
    private async Task SetPreferencesAsync(string group, string region, CancellationToken ct)
    {
        var response = await _client.PatchAsJsonAsync(
            PrefsEndpoint,
            new UpdateMatchPreferencesCommand(
                Occupations: new(new[] { group }, []),
                Skills: new(Array.Empty<string>()),
                Locations: new(new[] { region }, [], false),
                EmploymentTypes: new(Array.Empty<string>()),
                Experience: new(null)),
            ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private async Task<string> CreateCriterionAsync(CancellationToken ct)
    {
        var response = await _client.PostAsJsonAsync(Endpoint, new
        {
            criteria = new { sniCodes = new[] { SniOwn }, municipalityCodes = new[] { KommunGoteborg } },
            label = (string?)null,
        }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        return json.GetProperty("id").GetString()!;
    }

    private async Task SeedRegisterAsync(string orgNr, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Own this class's slice of the shared table. Stale rows from a previous run would join to
        // stale ads and inflate every count here.
        await db.Database.ExecuteSqlRawAsync(
            $"DELETE FROM company_register WHERE sni_codes && ARRAY['{SniOwn}']::text[];", ct);

        await new ScbCompanyRegisterStore(db).UpsertBatchAsync(
            [
                new ScbCompanyRegisterEntry
                {
                    OrganizationNumber = orgNr,
                    Name = "Matchande AB",
                    SeatMunicipalityCode = KommunGoteborg,
                    SeatMunicipalityName = "Göteborg",
                    SniCodes = [SniOwn],
                    HasAdvertisingBlock = false,
                    ScbStatusRaw = "1",
                    Status = CompanyRegisterStatus.Active,
                },
            ],
            new DateTimeOffset(2026, 9, 5, 10, 0, 0, TimeSpan.Zero), ct);
    }

    /// <summary>
    /// Seeds Active ads through the production ingest entry point (<c>JobAd.Import</c>). The org.nr
    /// and the grade facets are parsed OUT of the payload by <c>TestFacets.FromPayload</c>, whose
    /// paths are pinned against the real ACL elsewhere — so the seeded state is one <c>src/</c>
    /// produces rather than a hand-set shape (CLAUDE.md §5 <c>Tests:</c>).
    /// </summary>
    private async Task SeedAdsAsync(
        string orgNr, int matching, int unmatched, string group, string region, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM job_ads WHERE organization_number = {0};", [orgNr], ct);

        var published = new DateTimeOffset(2026, 9, 5, 10, 0, 0, TimeSpan.Zero);
        var offset = 0;

        void Add(string title, string? payloadGrade)
        {
            var externalId = $"m1656-{Guid.NewGuid():N}";
            var rawPayload =
                $"{{\"id\":\"{externalId}\","
                + $"\"employer\":{{\"name\":\"Matchande AB\",\"organization_number\":\"{orgNr}\"}}"
                + (payloadGrade ?? string.Empty)
                + "}";

            var import = JobAd.Import(
                title: title,
                company: Company.Create("Matchande AB").Value,
                description: "beskrivning",
                url: $"https://example.com/jobs/{externalId}",
                external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                rawPayload: rawPayload,
                facets: TestFacets.FromPayload(rawPayload),
                publishedAt: published.AddDays(-offset),
                // Relative to the host's own clock: the reads drop an ad whose last application day has passed (#2279).
                expiresAt: DateTimeOffset.UtcNow.AddDays(14),
                clock: new FixedClock(published.AddDays(-offset)),
                declaredContacts: [],
                applicationUrl: null, extractTerms: TestKeywordExtraction.None);
            import.IsSuccess.ShouldBeTrue($"seed: JobAd.Import måste lyckas ({import.Error?.Code})");
            db.JobAds.Add(import.Value);
            offset++;
        }

        var graded =
            $",\"occupation_group\":{{\"concept_id\":\"{group}\"}}"
            + $",\"workplace_address\":{{\"region_concept_id\":\"{region}\"}}";

        for (var i = 0; i < matching; i++)
            Add($"Matchande annons {i}", graded);

        // No occupation group at all → rank 0 → never >= Good, whatever the profile says.
        for (var i = 0; i < unmatched; i++)
            Add($"Otaggad annons {i}", payloadGrade: null);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// #1681 part 2 (ADR 0139) — runs the PRODUCTION materialisation job, which is what resolves a
    /// criterion's predicate to a company set. Since part 2 the ad-side reads answer from that set
    /// rather than from a live register join, so a criterion nobody has materialised honestly reports
    /// "not materialised" — not a zero, and not the old live number.
    ///
    /// <para>
    /// It is the real <c>ICompanyWatchCriterionMaterialiser</c> out of the Api's own graph (the
    /// Infrastructure DI both hosts share registers it), never a hand-written member row: the member
    /// and state tables have exactly one writer in <c>src/</c> and these assertions rest on what IT
    /// produces (CLAUDE.md §5 <c>Tests:</c>).
    /// </para>
    ///
    /// <para>
    /// The job materialises every criterion in the shared Api database, not only this test's. That is
    /// harmless — each test asserts against its own org.nr slice — and it is also what production
    /// does, since the run is a nightly sweep rather than a per-criterion call.
    /// </para>
    /// </summary>
    private async Task MaterialiseAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var materialiser = scope.ServiceProvider
            .GetRequiredService<ICompanyWatchCriterionMaterialiser>();
        await materialiser.MaterialiseAsync(ct);
    }

    // #1681 part 2 — the lower bound is 2_0000000, not 1_0000000, and that is a CORRECTNESS fix
    // rather than tidying. The third digit is what OrganizationNumber.IsPersonnummerShaped()
    // reads, and CompanyWatchCriterionMemberFilter drops every candidate it calls
    // personnummer-shaped before a member row is written. With the old range roughly one org.nr
    // in eight came out "551…", was silently excluded from the member set, and the test read a
    // zero it could not distinguish from a real one — a flake that fires on ~12% of runs.
    private static string NewOrgNr() => $"55{Random.Shared.Next(20000000, 99999999)}";
    private static string NewGroup() => $"grp-c1656-{Guid.NewGuid():N}"[..24];
    private static string NewRegion() => $"reg-c1656-{Guid.NewGuid():N}"[..24];

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }
}
