using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.RecentSearches;

// ADR 0060 — RecentJobSearches capture + list/delete end-to-end mot
// Testcontainers Postgres. Since #2285 a search is stored only by
// POST /api/v1/me/recent-searches, the capture command the /jobb Server Action sends;
// a list GET stores nothing, whatever it carries.
//
// C2 (ADR 0067, CTO-dom (d) + architect F5/F6): yrkesgrupp-only- och
// kommun-only-sökningar capture:as nu (stänger C1:s LIVE-gap där guarden bara
// räknade Q/Ssyk/Region). E2b: C2-shimmet (ssykList/ssykLabels) är borttaget
// ur wire-formen — frånvaron vakthund-asserteras nedan (TryGetProperty).
[Collection("Api")]
public class RecentSearchesTests(ApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    // #2285 — how a search is stored: the capture POST, with the command's own names (`sort`, `juniorIt`).
    private async Task<JsonElement> CaptureAsync(object search, CancellationToken ct)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/me/recent-searches", search, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(factory, ct: ct);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", sessionId);
    }

    [Fact]
    public async Task GET_recent_searches_without_auth_returns_401()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/api/v1/me/recent-searches", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Storing_a_search_stores_a_recent_search_row()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        (await CaptureAsync(new { q = "backend" }, ct)).GetProperty("stored").GetBoolean().ShouldBeTrue();

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        listResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.ValueKind.ShouldBe(JsonValueKind.Array);
        items.GetArrayLength().ShouldBe(1);

        var row = items[0];
        row.GetProperty("q").GetString().ShouldBe("backend");

        // #1430 — labeln är struktur, och dess enums når wire:n som NAMN, inte ordinaler.
        // Det är hela vägen ut, och det enda stället serialiseringsformen mäts: utan
        // JsonStringEnumConverter skickar System.Text.Json heltal, och då hade en omordning
        // inuti en enum tyst bytt betydelse på ett kontrakt zod-spegeln läser vid namn.
        var label = row.GetProperty("label");
        label.GetProperty("kind").GetString().ShouldBe("Query");
        label.GetProperty("join").GetString().ShouldBe("None");

        var parts = label.GetProperty("parts");
        parts.GetArrayLength().ShouldBe(1);
        parts[0].GetProperty("kind").GetString().ShouldBe("Named");
        parts[0].GetProperty("text").GetString().ShouldBe("backend");
        parts[0].GetProperty("moreCount").GetInt32().ShouldBe(0);
    }

    // #2285 — a GET never stores a search, whatever it carries. Before the fix `commit=true` on the list
    // GET stored one, so a link opened outside the browser could store a search the user never wrote.
    [Fact]
    public async Task A_list_GET_carrying_commit_true_stores_no_search()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var searchResponse = await _client.GetAsync(
            "/api/v1/job-ads?q=backend&commit=true&page=1&pageSize=20", ct);
        searchResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await StoredSearchesAsync(ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Live_search_without_commit_flag_does_not_capture()
    {
        // E2j (ADR 0060 amend 2026-06-12): live-`router.replace` per ord
        // (commit utelämnad) får ALDRIG capturera — det var E2i:s defekt
        // (cap=20 fylldes av mellanstegsspam, data-minimerings-regression).
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var searchResponse = await _client.GetAsync(
            "/api/v1/job-ads?q=systemutvecklare&page=1&pageSize=20", ct);
        searchResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        listResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.ValueKind.ShouldBe(JsonValueKind.Array);
        items.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Storing_a_search_with_occupation_group_only_stores_a_row()
    {
        // C1:s LIVE-gap: en ?occupationGroup=-sökning utan q capture:ades
        // aldrig (guarden räknade inte dimensionen). C2 stänger gapet.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var group = $"grp{Guid.NewGuid():N}"[..16];
        await CaptureAsync(new { occupationGroup = new[] { group } }, ct);

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        listResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);

        var row = items[0];
        row.GetProperty("q").ValueKind.ShouldBe(JsonValueKind.Null);
        row.GetProperty("occupationGroupList").EnumerateArray()
            .Select(e => e.GetString())
            .ShouldContain(group);
        // E2b: C2-shimmet (ssykList/ssykLabels) borttaget ur wire-formen —
        // fälten får INTE återuppstå (FE-zod frikopplad sedan E2a).
        row.TryGetProperty("ssykList", out _).ShouldBeFalse();
        row.TryGetProperty("ssykLabels", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Storing_a_search_with_municipality_only_stores_a_row()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var municipality = $"kn{Guid.NewGuid():N}"[..16];
        await CaptureAsync(new { municipality = new[] { municipality } }, ct);

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        listResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);

        var row = items[0];
        row.GetProperty("municipalityList").EnumerateArray()
            .Select(e => e.GetString())
            .ShouldContain(municipality);
        row.TryGetProperty("ssykList", out _).ShouldBeFalse();
        // #1407: the false polarity of the distans axis must SERIALISE, not vanish.
        // Storing_a_search_with_remote_only_persists_the_remote_flag_and_surfaces_it pins
        // true; a field emitted only when true would pass that one while leaving the FE
        // schema without a value to read.
        row.GetProperty("remote").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Storing_a_search_with_employer_only_persists_org_nr_to_column_and_surfaces_it_for_replay()
    {
        // #311 PR-2b C1 (ADR 0087 D6): a stored employer search captures a RecentJobSearch AND
        // persists the org.nr into the employer_list text[] column — the ONLY DB-level proof of the
        // shadow-backing-field + migration round-trip (the ListRecentSearches unit tests use EF
        // In-Memory, which never exercises text[]). #1471: the axis ALSO reaches the wire, as
        // `employerList`, so the replay href can carry it — the same three legs the remote sibling
        // below asserts. What may reach it is a legal-entity org.nr only (ADR 0087 D8(c), masked
        // arm — EmployerAxisGate); the label never carries the value under any form.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        var userId = Guid.Parse(me.GetProperty("userId").GetString()!);
        const string orgNr = "5566010101";

        await CaptureAsync(new { employer = new[] { orgNr } }, ct);

        // The recent-search row is captured (the default-browse guard now counts employer)...
        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);
        // ...and the org.nr reaches the wire under exactly one name, the replay's.
        items[0].GetProperty("employerList").EnumerateArray()
            .Select(e => e.GetString())
            .ShouldBe([orgNr]);
        // The LABEL never carries it. Asserted on the VALUE, in the one subtree that is rendered
        // as text on three surfaces: the unit-level pin (Handle_NeverPutsTheEmployerOrgNumberInTheLabel)
        // reasons about the label's shape, this reads what System.Text.Json actually emitted.
        items[0].GetProperty("label").GetRawText().Contains(orgNr, StringComparison.Ordinal).ShouldBeFalse(
            "the recent-search label may name the employer axis but never its value — for an "
            + "enskild firma the value is the holder's personnummer (#841).");

        // The employer_list text[] column round-trips through real Postgres: read this user's row.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, ct);
        var recent = await db.RecentJobSearches.AsNoTracking()
            .Where(r => r.JobSeekerId == seeker.Id).ToListAsync(ct);
        recent.ShouldHaveSingleItem().Employer.ShouldBe([orgNr]);
    }

    [Fact]
    public async Task Storing_a_search_with_remote_only_persists_the_remote_flag_and_surfaces_it()
    {
        // #551 PR-D (ADR 0087 D6-paritet): a stored remote search captures a RecentJobSearch
        // AND persists the distans-axis into the remote bool column — the DB-level proof of the scalar-
        // column round-trip end-to-end (the ListRecentSearches unit tests use EF In-Memory).
        // #1407: the axis now ALSO reaches the wire, so the replay href can carry it. That is the whole
        // round-trip a user sees — column write, projection, wire — and it is asserted on both legs.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        var userId = Guid.Parse(me.GetProperty("userId").GetString()!);

        await CaptureAsync(new { remote = true }, ct);

        // The recent-search row is captured (the default-browse guard now counts remote)...
        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);
        // ...and remote IS on the wire, true (#1407 — the replay reproduces what the count counted).
        items[0].GetProperty("remote").GetBoolean().ShouldBeTrue();

        // The remote bool column round-trips through real Postgres: read this user's row.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, ct);
        var recent = await db.RecentJobSearches.AsNoTracking()
            .Where(r => r.JobSeekerId == seeker.Id).ToListAsync(ct);
        recent.ShouldHaveSingleItem().Remote.ShouldBeTrue();
    }

    [Fact]
    public async Task Storing_a_search_with_an_occupation_name_persists_it_and_replays_and_names_it()
    {
        // #2199 PR 2: a stored occupation-name search captures a RecentJobSearch, persists the
        // pick into occupation_name_list (the DB-level proof of the text[] column and the
        // migration; the unit tests run on EF In-Memory), and the pick reaches the wire for the
        // replay and its label. Projektledare, IT is a picker name in the seeded
        // taxonomy, so the label resolves its name through the read model.
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        var userId = Guid.Parse(me.GetProperty("userId").GetString()!);
        const string projektledareIt = "z5AM_ayf_WcL";

        await CaptureAsync(new { occupationName = new[] { projektledareIt } }, ct);

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1, "a name-only search is a real filter and is captured");
        var row = items[0];
        row.GetProperty("occupationNameList").EnumerateArray().Select(e => e.GetString())
            .ShouldBe([projektledareIt]);
        row.GetProperty("occupationGroupList").GetArrayLength().ShouldBe(0);
        row.GetProperty("label").GetProperty("parts")[0].GetProperty("text").GetString()
            .ShouldBe("Projektledare, IT");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, ct);
        var recent = await db.RecentJobSearches.AsNoTracking()
            .Where(r => r.JobSeekerId == seeker.Id).ToListAsync(ct);
        recent.ShouldHaveSingleItem().OccupationName.ShouldBe([projektledareIt]);
    }

    // #2199 PR 2b — a search that names a religious office reveals a faith (GDPR Art. 9), so it runs, the
    // list answers it may not be stored, and the capture stores nothing. The ids are JobTech's own, read through the real composition root:
    // the four groups of the policy constant, and Imam, which the lineage artefact files under Präster.
    [Theory]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Priests)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Pastors)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Deacons)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.LeadersOfReligiousCommunities)]
    [InlineData("occupationName", "5avt_87C_rXE")] // Imam
    public async Task Storing_a_search_on_a_religious_occupation_stores_nothing(
        string axis, string conceptId)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var searchResponse = await _client.GetAsync(
            $"/api/v1/job-ads?{axis}={conceptId}&page=1&pageSize=20", ct);
        searchResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await searchResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        page.GetProperty("isStorableAsRecentSearch").GetBoolean().ShouldBeFalse();

        (await CaptureAsync(new Dictionary<string, string[]> { [axis] = [conceptId] }, ct))
            .GetProperty("stored").GetBoolean().ShouldBeFalse();
        (await StoredSearchesAsync(ct)).ShouldBeEmpty();
    }

    // "Välj alla" on a field that holds religious groups puts the whole field on the axis, and a whole
    // field is stored as picked (senior-cto-advisor, 2026-10-26). The field is read from the snapshot the
    // composition root builds the guard from, so this also proves that half of the wiring.
    [Fact]
    public async Task Storing_a_search_on_a_whole_field_that_holds_religious_groups_stores_it()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var field = TaxonomySnapshotLoader.Load().OccupationFields
            .Single(f => (f.OccupationGroups ?? []).Any(g => g.ConceptId == ReligiousOccupationGroups.Priests))
            .OccupationGroups!.Select(g => g.ConceptId).ToList();

        var page = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/job-ads?{string.Join("&", field.Select(g => $"occupationGroup={g}"))}&page=1&pageSize=20",
            ct);

        page.GetProperty("isStorableAsRecentSearch").GetBoolean().ShouldBeTrue();
        (await CaptureAsync(new { occupationGroup = field }, ct)).GetProperty("stored").GetBoolean().ShouldBeTrue();
        (await StoredSearchesAsync(ct)).ShouldHaveSingleItem().OccupationGroup.Count.ShouldBe(field.Count);
    }

    // What is stored, read from the table: the list endpoint would hide a row a read mask kept.
    private async Task<List<Jobbliggaren.Domain.RecentJobSearches.RecentJobSearch>> StoredSearchesAsync(
        CancellationToken ct)
    {
        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        var userId = Guid.Parse(me.GetProperty("userId").GetString()!);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, ct);
        return await db.RecentJobSearches.AsNoTracking().Where(r => r.JobSeekerId == seeker.Id).ToListAsync(ct);
    }

    // The verdict rides on every list answer, commit or not, because the hero reads it from the live
    // preview before the user asks to save.
    [Theory]
    [InlineData("q=backend", true)]
    [InlineData("occupationGroup=" + ReligiousOccupationGroups.Priests, false)]
    [InlineData("q=19811218-9876", false)]
    [InlineData("employer=5566010101", true)]
    [InlineData("employer=8112189876", false)]
    [InlineData("sortBy=PublishedAtDesc", false)]
    public async Task The_job_ads_list_answers_whether_the_search_can_be_stored(string query, bool storable)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var page = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/job-ads?{query}&page=1&pageSize=20", ct);

        page.GetProperty("isStorableAsRecentSearch").GetBoolean().ShouldBe(storable);
    }

    [Fact]
    public async Task Storing_the_same_search_again_bumps_existing_row_no_duplicate()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        await CaptureAsync(new { q = "devops" }, ct);
        await CaptureAsync(new { q = "devops" }, ct);
        (await CaptureAsync(new { q = "devops" }, ct)).GetProperty("stored").GetBoolean().ShouldBeTrue();

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);
        items[0].GetProperty("q").GetString().ShouldBe("devops");
    }

    [Fact]
    public async Task DELETE_recent_search_removes_row()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        await CaptureAsync(new { q = "qa" }, ct);

        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        items.GetArrayLength().ShouldBe(1);
        var id = items[0].GetProperty("id").GetString()!;

        var deleteResponse = await _client.DeleteAsync($"/api/v1/me/recent-searches/{id}", ct);
        deleteResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var afterDelete = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var afterItems = await afterDelete.Content.ReadFromJsonAsync<JsonElement>(ct);
        afterItems.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task DELETE_other_users_recent_search_returns_404()
    {
        var ct = TestContext.Current.CancellationToken;

        // User A skapar en RecentJobSearch
        await AuthenticateAsync(ct);
        await CaptureAsync(new { q = "sales" }, ct);
        var listResponse = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var items = await listResponse.Content.ReadFromJsonAsync<JsonElement>(ct);
        var aId = items[0].GetProperty("id").GetString()!;

        // User B autentiserar via fresh HttpClient + cookie-jar
        var clientB = factory.CreateClient();
        var bSessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(factory, ct: ct);
        clientB.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", bSessionId);

        var crossDelete = await clientB.DeleteAsync($"/api/v1/me/recent-searches/{aId}", ct);
        // ADR 0031 — exponera inte forbidden vs notfound i öppna svaret
        crossDelete.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // User A:s rad är intakt
        var stillThere = await _client.GetAsync("/api/v1/me/recent-searches", ct);
        var stillItems = await stillThere.Content.ReadFromJsonAsync<JsonElement>(ct);
        stillItems.GetArrayLength().ShouldBe(1);
    }

    // #2285 — the capture POST: what it refuses, and whose list it writes to.
    [Fact]
    public async Task Storing_a_search_without_auth_returns_401()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.PostAsJsonAsync("/api/v1/me/recent-searches", new { q = "backend" }, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Storing_a_search_that_names_a_personnummer_answers_not_stored_and_stores_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        (await CaptureAsync(new { q = "19811218-9876" }, ct)).GetProperty("stored").GetBoolean().ShouldBeFalse();

        (await StoredSearchesAsync(ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Storing_a_search_with_a_sort_outside_the_enum_is_400_not_500()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        var response = await _client.PostAsJsonAsync(
            "/api/v1/me/recent-searches", new { q = "backend", sort = 99 }, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await StoredSearchesAsync(ct)).ShouldBeEmpty();
    }

    // #2285 (code-reviewer Blocker 1, security-auditor) — the web's own body, byte for byte the shape
    // recentSearchCaptureBody writes: every axis present, the sort BY NAME. The e2e harness answers any body
    // with 200, so this is the test its POST stub rests on.
    [Theory]
    [InlineData("Relevance", "Relevance")]
    [InlineData("MatchDesc", "PublishedAtDesc")]
    [InlineData("PublishedAtDesc", "PublishedAtDesc")]
    public async Task Storing_the_webs_own_body_with_the_sort_by_name_stores_it(string sort, string storedSort)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var body =
            "{\"q\":\"backend\",\"occupationGroup\":[],\"occupationName\":[],\"region\":[],\"municipality\":[],"
            + "\"employmentType\":[],\"worktimeExtent\":[],\"employer\":[],\"remote\":false,\"juniorIt\":false,"
            + $"\"sort\":\"{sort}\"}}";

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await _client.PostAsync("/api/v1/me/recent-searches", content, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("stored").GetBoolean().ShouldBeTrue();
        (await StoredSearchesAsync(ct)).ShouldHaveSingleItem().SortBy.ToString().ShouldBe(storedSort);
    }

    // security-auditor, #2285 plan read: the body carries no identity. A body that names another user's id still
    // stores for the caller, whose id comes from the session.
    [Fact]
    public async Task Storing_a_search_whose_body_names_another_user_stores_it_for_the_caller()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        await CaptureAsync(new { q = "backend", userId = Guid.NewGuid(), jobSeekerId = Guid.NewGuid() }, ct);

        (await StoredSearchesAsync(ct)).ShouldHaveSingleItem().Q.ShouldBe("backend");
    }
}
