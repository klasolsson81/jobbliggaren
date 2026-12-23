using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Api.Hosting;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Listing;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// The public catalogue's pages <c>GET /api/v1/public/job-ads/catalogue</c> (ADR 0176) on the real host, anonymously.
/// The timer is taken out of the host so the test drives the sampler itself; the clock is the host's own. The shared
/// database holds other classes' rows, so an ad is looked up on the page the snapshot puts it on, and the exact set and
/// order are asserted on a database of their own in <c>PublicJobAdCatalogueReadTests</c>.
/// </summary>
[Collection("Api")]
public sealed class PublicJobAdCatalogueEndpointTests(ApiFactory factory)
{
    private const string Route = "/api/v1/public/job-ads/catalogue";
    private static readonly Regex LowerCaseGuid = new("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = DateTimeOffset.UtcNow };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> WithoutTheTimer(IListedJobAdSnapshotReader? reader = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(d => d.ServiceType == typeof(IHostedService)
                && d.ImplementationType == typeof(ListedJobAdSnapshotService)));
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(_clock);
            if (reader is not null)
            {
                services.RemoveAll<IListedJobAdSnapshotReader>();
                services.AddSingleton(reader);
            }
        }));

    [Fact]
    public async Task Before_any_read_a_page_is_a_503_with_Retry_After_and_no_store()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();

        var response = await client.GetAsync($"{Route}?page=1", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(60));
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task After_a_read_a_page_is_the_rows_and_the_options_and_holds_only_listed_ads()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();
        var listed = await ImportAsync(host);
        var archived = await ImportAsync(host, ad => ad.Archive(_clock));
        var erased = await ImportAsync(host, ad => ad.Erase(_clock));
        var neverImported = await CreateManualAsync(host);
        await SampleAsync(host);

        var order = Snapshot(host).CatalogueOrder;
        order.ShouldNotContain(archived);
        order.ShouldNotContain(erased);
        order.ShouldNotContain(neverImported);
        var response = await client.GetAsync($"{Route}?page={PageOf(host, listed)}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["rows", "options"], ignoreOrder: true);
        var paged = body.RootElement.GetProperty("rows");
        paged.EnumerateObject().Select(p => p.Name)
            .ShouldBe(["items", "totalCount", "page", "pageSize", "totalPages"], ignoreOrder: true);
        paged.GetProperty("pageSize").GetInt32().ShouldBe(PublicJobAdCatalogueLimits.PageSize);
        var rows = paged.GetProperty("items").EnumerateArray().ToList();
        rows.ShouldNotBeEmpty();
        foreach (var row in rows)
        {
            row.EnumerateObject().Select(p => p.Name).ShouldBe(
                ["id", "title", "companyName", "municipalityName", "regionName", "publishedAt", "expiresAt"], ignoreOrder: true,
                "seven values and nothing else: no description, no link to Arbetsförmedlingen");
            LowerCaseGuid.IsMatch(row.GetProperty("id").GetString()!).ShouldBeTrue();
        }
        rows.Select(r => r.GetProperty("id").GetString()).ShouldContain(listed.ToString("D"));
    }

    [Fact]
    public async Task An_ad_erased_after_the_read_is_absent_from_its_page_at_once()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();
        var ad = await ImportAsync(host);
        await SampleAsync(host);
        var page = PageOf(host, ad);

        await EraseAsync(host, ad);
        var response = await client.GetAsync($"{Route}?page={page}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("rows").GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetString())
            .ShouldNotContain(ad.ToString("D"));
    }

    [Fact]
    public async Task A_page_past_the_last_is_a_404_and_no_store()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();
        await SampleAsync(host);
        var lastPage = Math.Max(1, (Snapshot(host).Count + PublicJobAdCatalogueLimits.PageSize - 1) / PublicJobAdCatalogueLimits.PageSize);

        var response = await client.GetAsync($"{Route}?page={lastPage + 1}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task A_snapshot_older_than_its_bound_is_a_503()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();
        await SampleAsync(host);
        _clock.UtcNow += ListedJobAdSnapshotLimits.MaxAge + TimeSpan.FromSeconds(1);

        var response = await client.GetAsync($"{Route}?page=1", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_empty_corpus_answers_page_one_with_exactly_this_body_and_has_no_page_two()
    {
        // A measured zero: a read that found no listed ad publishes an empty snapshot (ADR 0174 D1).
        await using var host = WithoutTheTimer(new FixedReader(ListedJobAdSnapshot.Create(_clock.UtcNow, [])));
        using var client = host.CreateClient();

        var one = await client.GetAsync($"{Route}?page=1", Ct);
        var two = await client.GetAsync($"{Route}?page=2", Ct);

        one.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await one.Content.ReadAsStringAsync(Ct))
            .ShouldBe("""{"rows":{"items":[],"totalCount":0,"page":1,"pageSize":20,"totalPages":0},"options":{"municipalities":[],"regions":[],"occupationGroups":[],"employmentTypes":[],"worktimeExtents":[],"remote":0}}""");
        two.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // The ids are the taxonomy's own, as the importer stores them.
    private const string Heltid = "6YE1_gAC_R2G";
    private const string Deltid = "947z_JGS_Uk2";
    private const string VanligAnstallning = "PFZr_Syz_cUq";
    private const string PersonalAssistants = "sq3e_WVv_Fjd";
    private const string StudentAssistants = "XW9L_tA9_WaX";
    private const string TreatmentAssistants = "BWwk_fYX_S5B";

    [Fact]
    public async Task A_filtered_page_counts_its_own_list_and_every_option_under_the_other_axes()
    {
        ListedJobAdRow Row(int minutesAgo, string worktime, string employment, bool remote = false) => new(
            Guid.NewGuid(), _clock.UtcNow.AddMinutes(-minutesAgo), Remote: remote,
            EmploymentTypeConceptId: employment, WorktimeExtentConceptId: worktime);
        await using var host = WithoutTheTimer(new FixedReader(ListedJobAdSnapshot.Create(
            _clock.UtcNow,
            [Row(1, Heltid, VanligAnstallning), Row(2, Heltid, VanligAnstallning, remote: true), Row(3, Deltid, VanligAnstallning)])));
        using var client = host.CreateClient();

        var response = await client.GetAsync($"{Route}?page=1&worktimeExtent={Heltid}&remote=true", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        body.RootElement.GetProperty("rows").GetProperty("totalCount").GetInt32().ShouldBe(1);
        var options = body.RootElement.GetProperty("options");
        options.GetProperty("remote").GetInt32().ShouldBe(1);
        options.GetProperty("worktimeExtents").EnumerateArray()
            .Select(o => (o.GetProperty("conceptId").GetString(), o.GetProperty("count").GetInt32()))
            .ShouldBe([(Heltid, 1)]);
        options.GetProperty("employmentTypes").EnumerateArray()
            .Select(o => (o.GetProperty("conceptId").GetString(), o.GetProperty("count").GetInt32()))
            .ShouldBe([(VanligAnstallning, 1)]);
    }

    [Fact]
    public async Task The_order_by_last_day_answers_the_soonest_first_with_the_day_on_the_row()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();
        var soon = await ImportAsync(host, expiresAt: _clock.UtcNow.AddMinutes(1));
        await SampleAsync(host);

        var response = await client.GetAsync($"{Route}?page=1&sortBy=ExpiresAtAsc", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var days = body.RootElement.GetProperty("rows").GetProperty("items").EnumerateArray()
            .Select(r => (Id: r.GetProperty("id").GetGuid(), Day: r.GetProperty("expiresAt")))
            .Select(r => (r.Id, Day: r.Day.ValueKind == JsonValueKind.Null ? DateTimeOffset.MaxValue : r.Day.GetDateTimeOffset()))
            .ToList();
        days.Select(d => d.Id).ShouldContain(soon);
        days.Select(d => d.Day).ShouldBeInOrder();
    }

    [Theory]
    [InlineData("Relevance")]
    [InlineData("ExpiresAtDesc")]
    [InlineData("nope")]
    public Task An_order_the_list_does_not_offer_is_a_400_and_no_store(string sortBy) =>
        IsA400WithNoStoreAsync($"?page=1&sortBy={sortBy}");

    [Theory]
    [InlineData("municipality", "zzzz_zzz_zzz")]
    [InlineData("region", "zzzz_zzz_zzz")]
    [InlineData("occupationGroup", "zzzz_zzz_zzz")]
    [InlineData("occupationGroup", PersonalAssistants)]
    [InlineData("occupationGroup", StudentAssistants)]
    [InlineData("occupationGroup", TreatmentAssistants)]
    [InlineData("employmentType", Heltid)]
    [InlineData("worktimeExtent", VanligAnstallning)]
    public async Task A_value_the_list_does_not_offer_is_a_404_that_names_nothing_and_is_not_stored(string axis, string value)
    {
        await using var host = WithoutTheTimer(new FixedReader(ListedJobAdSnapshot.Create(_clock.UtcNow, [])));
        using var client = host.CreateClient();

        var response = await client.GetAsync($"{Route}?page=1&{axis}={value}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(value);
    }

    // The three axis roads that end without a page: an unknown value, a malformed one and a repeated key.
    [Fact]
    public async Task A_chosen_value_reaches_no_log_record_and_no_body()
    {
        const string marker = "mark_2394_xyz";
        var logs = new CapturingLoggerProvider();
        await using var host = WithoutTheTimer(new FixedReader(ListedJobAdSnapshot.Create(_clock.UtcNow, [])));
        await using var logged = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoggerProvider>(logs)));
        using var client = logged.CreateClient();

        foreach (var axis in new[] { "municipality", "region", "occupationGroup", "employmentType", "worktimeExtent" })
        {
            using var unknown = await client.GetAsync($"{Route}?page=1&{axis}={marker}", Ct);
            using var malformed = await client.GetAsync($"{Route}?page=1&{axis}={marker}.", Ct);
            using var twice = await client.GetAsync($"{Route}?page=1&{axis}={marker}&{axis}={marker}", Ct);

            unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound, axis);
            malformed.StatusCode.ShouldBe(HttpStatusCode.BadRequest, axis);
            twice.StatusCode.ShouldBe(HttpStatusCode.BadRequest, axis);
            foreach (var response in new[] { unknown, malformed, twice })
                (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(marker, Case.Insensitive);
        }

        var records = logs.Logs.ToList();
        records.ShouldContain(
            log => log.AllText.Contains("GetPublicJobAdCatalogueQuery", StringComparison.Ordinal),
            "the pipeline must have logged the query type, or the absence below proves nothing");
        records.Where(log => log.AllText.Contains(marker, StringComparison.OrdinalIgnoreCase)).ShouldBeEmpty();
    }

    // The validator's road: a page outside 1..MaxPage.
    [Theory]
    [InlineData(0)]
    [InlineData(PublicJobAdCatalogueLimits.MaxPage + 1)]
    public Task A_page_outside_the_cap_is_a_400_and_no_store(int page) => IsA400WithNoStoreAsync($"?page={page}");

    // The binder's road: no page, or one that does not parse.
    [Theory]
    [InlineData("?page=abc")]
    [InlineData("")]
    public Task A_page_that_does_not_parse_is_a_400_and_no_store(string query) => IsA400WithNoStoreAsync(query);

    private async Task IsA400WithNoStoreAsync(string query)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Route}{query}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
    }

    private static ListedJobAdSnapshot Snapshot(WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<IListedJobAdSnapshotReader>().Current.ShouldNotBeNull();

    private static int PageOf(WebApplicationFactory<Program> host, Guid id)
    {
        var index = Snapshot(host).CatalogueOrder.ToList().IndexOf(id);
        index.ShouldBeGreaterThanOrEqualTo(0, "the ad is listed, so the snapshot holds it");
        return index / PublicJobAdCatalogueLimits.PageSize + 1;
    }

    private static Task SampleAsync(WebApplicationFactory<Program> host) =>
        host.Services.GetRequiredService<IListedJobAdSnapshotSampler>().SampleAsync(Ct);

    private async Task<Guid> ImportAsync(
        WebApplicationFactory<Program> host, Func<JobAd, Result>? then = null, DateTimeOffset? expiresAt = null)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = TestIds.ExternalId();
        var jobAd = JobAd.Import(
            title: "Backend-utvecklare",
            company: Company.Create("Exempelbolaget AB").Value,
            description: "Vi söker en backend-utvecklare till vårt team.",
            url: $"https://arbetsformedlingen.se/platsbanken/annonser/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: $"{{\"id\":\"{externalId}\"}}",
            facets: TestFacets.None,
            declaredContacts: [],
            publishedAt: _clock.UtcNow.AddDays(-3),
            expiresAt: expiresAt,
            clock: _clock,
            applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(Ct);

        // A lifecycle change goes through the aggregate's own transition, never a column write (#843).
        if (then is not null)
        {
            then(jobAd).IsSuccess.ShouldBeTrue();
            await db.SaveChangesAsync(Ct);
        }

        return jobAd.Id.Value;
    }

    /// <summary>Erases an ad the way <c>EraseRecruiterAdsCommand</c> does: loaded, erased through the aggregate, saved.</summary>
    private async Task EraseAsync(WebApplicationFactory<Program> host, Guid id)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ad = await db.JobAds.FindAsync([new JobAdId(id)], Ct);
        ad.ShouldNotBeNull().Erase(_clock).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>What <c>POST /api/v1/job-ads</c> stores: <c>Source = Platsbanken</c>, and no import provenance.</summary>
    private async Task<Guid> CreateManualAsync(WebApplicationFactory<Program> host)
    {
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jobAd = JobAd.Create(
            title: "Backend-utvecklare",
            company: Company.Create("Exempelbolaget AB").Value,
            description: "Vi söker en backend-utvecklare till vårt team.",
            url: "https://example.com/annons",
            source: JobSource.Platsbanken,
            publishedAt: _clock.UtcNow.AddDays(-3),
            expiresAt: null,
            clock: _clock).Value;
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(Ct);
        return jobAd.Id.Value;
    }

    private sealed class FixedReader(ListedJobAdSnapshot snapshot) : IListedJobAdSnapshotReader
    {
        public ListedJobAdSnapshot? Current { get; } = snapshot;
    }
}
