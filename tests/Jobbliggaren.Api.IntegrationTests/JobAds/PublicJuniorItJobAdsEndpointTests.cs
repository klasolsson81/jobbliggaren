using System.Net;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Jobs.ClassifyJuniorJobAds;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// The open junior IT list <c>GET /api/v1/public/job-ads/junior</c> (ADR 0186, ADR 0187) on the real host, anonymously:
/// the real rules, the real classification sweep, the real taxonomy and the shared database. Other classes' rows live in that database, so the exact set and order
/// are asserted on a database of their own in <c>JuniorItJobAdQueryReadTests</c>.
/// </summary>
[Collection("Api")]
public sealed class PublicJuniorItJobAdsEndpointTests(ApiFactory factory)
{
    private const string Route = "/api/v1/public/job-ads/junior";
    private const string DataIt = "DJh5_yyF_hEM";
    private const string Olofstrom = "1gEC_kvM_TXK";
    private const string BlekingeLan = "DQZd_uYs_oKb";

    private const string OtherDataIt = "hmaC_cfi_UKg";
    private const string NotDataIt = "2kLc_pto_DpV";
    private const string VanligAnstallning = "PFZr_Syz_cUq";
    private const string Heltid = "6YE1_gAC_R2G";

    // ADR 0166, Amendment 2026-10-11: Personliga assistenter, Elevassistenter, Behandlingsassistenter och socialpedagoger m.fl.
    private const string PersonalAssistants = "sq3e_WVv_Fjd";
    private const string StudentAssistants = "XW9L_tA9_WaX";
    private const string TreatmentAssistants = "BWwk_fYX_S5B";

    // Shaped like a concept id, and in no taxonomy snapshot.
    private const string NoSuchConcept = "Zz00_zzz_zzz";

    // A value no taxonomy, row or message holds, so finding it in a log record can only mean the request put it there.
    private const string Marker = "Qm2297_markor_x";

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = DateTimeOffset.UtcNow };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("PublishedAtDesc")]
    [InlineData("ExpiresAtAsc")]
    public async Task A_page_is_three_keys_rows_options_and_the_floors_outcome_of_seven_member_rows_and_is_not_stored(string sortBy)
    {
        var ad = await ImportJuniorAsync();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?municipality={Olofstrom}&sortBy={sortBy}&page=1", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["rows", "options", "floorHolds"], ignoreOrder: true);
        // The kind, never the value: the shared database's size is not this class's to know.
        body.RootElement.GetProperty("floorHolds").ValueKind.ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);

        var rows = body.RootElement.GetProperty("rows");
        rows.EnumerateObject().Select(p => p.Name)
            .ShouldBe(["items", "totalCount", "page", "pageSize", "totalPages"], ignoreOrder: true);
        rows.GetProperty("pageSize").GetInt32().ShouldBe(PublicJuniorItJobAdLimits.PageSize);
        var items = rows.GetProperty("items").EnumerateArray().ToList();
        items.ShouldNotBeEmpty();
        foreach (var item in items)
        {
            item.EnumerateObject().Select(p => p.Name).ShouldBe(
                ["id", "title", "companyName", "municipalityName", "regionName", "publishedAt", "expiresAt"],
                ignoreOrder: true,
                "seven values and nothing else: no description, no link to Arbetsförmedlingen, no concept id");
        }
        var row = items.Single(i => i.GetProperty("id").GetString() == ad.ToString("D"));
        row.GetProperty("municipalityName").GetString().ShouldBe("Olofström");
        row.GetProperty("regionName").GetString().ShouldBe("Blekinge län");

        var options = body.RootElement.GetProperty("options");
        options.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["municipalities", "regions", "occupationGroups", "employmentTypes", "worktimeExtents", "remote"], ignoreOrder: true);
        options.GetProperty("remote").ValueKind.ShouldBe(JsonValueKind.Number);
        foreach (var axis in options.EnumerateObject().Where(p => p.Name != "remote"))
        {
            foreach (var option in axis.Value.EnumerateArray())
                option.EnumerateObject().Select(p => p.Name).ShouldBe(["conceptId", "name", "count"], ignoreOrder: true);
        }

        var olofstrom = options.GetProperty("municipalities").EnumerateArray()
            .Single(p => p.GetProperty("conceptId").GetString() == Olofstrom);
        olofstrom.GetProperty("name").GetString().ShouldBe("Olofström");
        olofstrom.GetProperty("count").GetInt32().ShouldBe(items.Count);
    }

    // test-writer, #2297: each parameter binds to its own axis. A swap of two axes answers 404, since no axis's value is
    // known on another's, and a dropped parameter lets an ad without the value through.
    [Theory]
    [InlineData("municipality", Olofstrom)]
    [InlineData("region", BlekingeLan)]
    [InlineData("occupationGroup", DataIt)]
    [InlineData("employmentType", VanligAnstallning)]
    [InlineData("worktimeExtent", Heltid)]
    public async Task Each_axis_answers_200_with_an_ad_that_carries_its_value_and_without_one_that_does_not(
        string axis, string value)
    {
        var carries = await ImportJuniorAsync(employmentType: VanligAnstallning, worktimeExtent: Heltid);
        var lacks = await ImportJuniorAsync(
            occupationGroup: axis == "occupationGroup" ? OtherDataIt : DataIt,
            municipality: axis is "municipality" or "region" ? null : Olofstrom,
            region: axis is "municipality" or "region" ? null : BlekingeLan,
            employmentType: axis == "employmentType" ? null : VanligAnstallning,
            worktimeExtent: axis == "worktimeExtent" ? null : Heltid);
        using var client = factory.CreateClient();

        var ids = await IdsOnEveryPageAsync(client, $"{axis}={value}");

        ids.ShouldContain(carries);
        ids.ShouldNotContain(lacks);
    }

    [Fact]
    public async Task Distans_answers_200_with_a_remote_ad_and_without_one_that_is_not()
    {
        var remote = await ImportJuniorAsync(remote: true);
        var onSite = await ImportJuniorAsync();
        using var client = factory.CreateClient();

        var ids = await IdsOnEveryPageAsync(client, "remote=true");

        ids.ShouldContain(remote);
        ids.ShouldNotContain(onSite);
    }

    [Fact]
    public async Task A_kommun_without_a_listed_junior_ad_is_an_empty_first_page_that_offers_it_at_zero()
    {
        using var client = factory.CreateClient();
        var kommun = await KommunWithoutAListedJuniorAdAsync(client);

        var response = await client.GetAsync($"{Route}?municipality={kommun}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var rows = body.RootElement.GetProperty("rows");
        rows.GetProperty("items").GetArrayLength().ShouldBe(0);
        rows.GetProperty("totalCount").GetInt32().ShouldBe(0);
        rows.GetProperty("page").GetInt32().ShouldBe(1);
        body.RootElement.GetProperty("options").GetProperty("municipalities").EnumerateArray()
            .Single(o => o.GetProperty("conceptId").GetString() == kommun)
            .GetProperty("count").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task A_page_past_the_last_is_a_404_and_is_not_stored()
    {
        using var client = factory.CreateClient();
        var kommun = await KommunWithoutAListedJuniorAdAsync(client);

        var response = await client.GetAsync($"{Route}?municipality={kommun}&page=2", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    // The validator's road, then the binder's.
    [Theory]
    [InlineData("?sortBy=Relevance")]
    [InlineData("?sortBy=PublishedAtAsc")]
    [InlineData("?sortBy=ExpiresAtDesc")]
    [InlineData("?sortBy=bogus")]
    [InlineData("?municipality=G%C3%B6teborg")]
    [InlineData("?municipality=x%27%20OR%20%271%27%3D%271")]
    [InlineData("?municipality=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("?page=0")]
    [InlineData("?page=101")]
    [InlineData("?page=abc")]
    public async Task A_value_the_list_refuses_is_a_400_and_is_not_stored(string query)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}{query}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    // A key sent twice binds as one comma-joined value, which no axis, distans or page admits.
    [Theory]
    [InlineData("municipality", Olofstrom)]
    [InlineData("region", BlekingeLan)]
    [InlineData("occupationGroup", DataIt)]
    [InlineData("employmentType", VanligAnstallning)]
    [InlineData("worktimeExtent", Heltid)]
    [InlineData("remote", "true")]
    [InlineData("page", "1")]
    public async Task An_axis_distans_or_the_page_sent_twice_is_a_400_and_is_not_stored(string key, string value)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?{key}={value}&{key}={value}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    // The taxonomy's road, before any SQL: a value the grammar admits and the taxonomy does not know on that axis. The
    // occupation groups outside the enabled Data/IT field include the four religious offices and the three groups of ADR
    // 0166's Amendment 2026-10-11 (Art. 9), which the list never reads.
    [Theory]
    [InlineData("municipality", NoSuchConcept)]
    [InlineData("municipality", "AvNB-uwa-6n6")]
    [InlineData("municipality", BlekingeLan)]
    [InlineData("region", NoSuchConcept)]
    [InlineData("region", Olofstrom)]
    [InlineData("occupationGroup", NoSuchConcept)]
    [InlineData("occupationGroup", NotDataIt)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Priests)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Pastors)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.Deacons)]
    [InlineData("occupationGroup", ReligiousOccupationGroups.LeadersOfReligiousCommunities)]
    [InlineData("occupationGroup", PersonalAssistants)]
    [InlineData("occupationGroup", StudentAssistants)]
    [InlineData("occupationGroup", TreatmentAssistants)]
    [InlineData("employmentType", NoSuchConcept)]
    [InlineData("employmentType", Heltid)]
    [InlineData("worktimeExtent", NoSuchConcept)]
    [InlineData("worktimeExtent", VanligAnstallning)]
    public async Task A_value_the_taxonomy_does_not_know_on_its_axis_is_a_404_that_names_nothing_and_is_not_stored(
        string axis, string value)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}?{axis}={value}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(value);
    }

    // A chosen value can name an occupation group, and a group can name a faith or a health condition, so what a visitor
    // chose reaches no log record on the 404 or the 400 road, nor any body.
    [Fact]
    public async Task A_chosen_value_reaches_no_log_record_on_the_404_and_the_400_roads()
    {
        var logs = new CapturingLoggerProvider();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoggerProvider>(logs)));
        using var client = host.CreateClient();
        string[] axes = ["municipality", "region", "occupationGroup", "employmentType", "worktimeExtent"];

        foreach (var axis in axes)
        {
            using var unknown = await client.GetAsync($"{Route}?{axis}={Marker}", Ct);
            using var malformed = await client.GetAsync($"{Route}?{axis}={Marker}.", Ct);
            using var twice = await client.GetAsync($"{Route}?{axis}={Marker}&{axis}={Marker}", Ct);

            unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound, axis);
            malformed.StatusCode.ShouldBe(HttpStatusCode.BadRequest, axis);
            twice.StatusCode.ShouldBe(HttpStatusCode.BadRequest, axis);
            foreach (var response in new[] { unknown, malformed, twice })
                (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(Marker, Case.Insensitive);
        }

        var records = logs.Logs.ToList();
        records.ShouldContain(
            log => log.AllText.Contains(nameof(GetPublicJuniorItJobAdsQuery), StringComparison.Ordinal),
            "the pipeline must have logged the query type, or the absence below proves nothing");
        records.Where(log => log.AllText.Contains(Marker, StringComparison.OrdinalIgnoreCase))
            .Select(log => $"{log.Category}: {log.Message}")
            .ShouldBeEmpty();
    }

    // A kommun the taxonomy names that no listed junior ad in the shared database carries, read off the list's own options.
    private async Task<string> KommunWithoutAListedJuniorAdAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Route, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var offered = body.RootElement.GetProperty("options").GetProperty("municipalities").EnumerateArray()
            .Select(o => o.GetProperty("conceptId").GetString())
            .ToHashSet(StringComparer.Ordinal);
        var tree = await factory.Services.GetRequiredService<ITaxonomyReadModel>().GetTreeAsync(Ct);
        return tree.Regions.SelectMany(r => r.Municipalities).Select(m => m.ConceptId)
            .Order(StringComparer.Ordinal)
            .First(id => !offered.Contains(id));
    }

    // Every row of the view, page by page: the shared database holds other classes' rows, so the first page proves nothing.
    private static async Task<IReadOnlyList<Guid>> IdsOnEveryPageAsync(HttpClient client, string query)
    {
        var ids = new List<Guid>();
        for (var page = 1; ; page++)
        {
            using var response = await client.GetAsync($"{Route}?{query}&page={page}", Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, query);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            var rows = body.RootElement.GetProperty("rows");
            ids.AddRange(rows.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            if (page >= rows.GetProperty("totalPages").GetInt32()) return ids;
        }
    }

    private async Task<Guid> ImportJuniorAsync(
        string? occupationGroup = DataIt,
        string? municipality = Olofstrom,
        string? region = BlekingeLan,
        string? employmentType = null,
        string? worktimeExtent = null,
        bool remote = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = TestIds.ExternalId();
        var jobAd = JobAd.Import(
            title: "Junior utvecklare",
            company: Company.Create("Exempelbolaget AB").Value,
            description: "Vi söker en junior utvecklare till vårt team.",
            url: $"https://arbetsformedlingen.se/platsbanken/annonser/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: $"{{\"id\":\"{externalId}\"}}",
            facets: TestFacets.From(
                occupationGroup: occupationGroup,
                municipality: municipality,
                region: region,
                employmentType: employmentType,
                worktimeExtent: worktimeExtent,
                remote: remote),
            declaredContacts: [],
            publishedAt: _clock.UtcNow.AddMinutes(-5),
            expiresAt: _clock.UtcNow.AddDays(14),
            clock: _clock,
            applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(Ct);

        // The Worker's sweep classifies it, as its two-minute tick would (ADR 0187).
        await scope.ServiceProvider.GetRequiredService<ClassifyJuniorJobAdsJob>().RunAsync(Ct);
        return jobAd.Id.Value;
    }
}
