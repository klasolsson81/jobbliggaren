using System.Diagnostics;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Listing;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NpgsqlTypes;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2394 — the public catalogue under its filters, on a corpus the size of the box's (counts only, 2026-12-23): 256 194 ads
/// of any status, 47 086 of them listed, with the box's shares of distans, employment type and worktime extent. It times
/// the handler on the snapshot's filter, and beside it the same views as <c>/junior</c>'s port would run them
/// (<see cref="CatalogueFilterInSql"/>), for ADR 0064's rule (d) and ADR 0190's Measurements.
/// </summary>
/// <remarks>
/// OBSERVE-ONLY (ADR 0045): the times are a developer machine's. It takes two minutes, so it runs on request only:
/// <c>--filter-class "*CatalogueFilterLatencyMeasurement" --explicit only --show-live-output on</c>.
/// </remarks>
[Collection("JobAdBrowsePlan")]
[Trait("Category", "SmokeTest")]
public class CatalogueFilterLatencyMeasurement(JobAdBrowsePlanFixture fixture, ITestOutputHelper output)
{
    private const int AnyStatus = 256_194;
    private const int Listed = 47_086;

    [Fact(Explicit = true)]
    public async Task TheCatalogue_UnderItsFilters_AgainstTheSameViewsInSql()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeding = Stopwatch.StartNew();
        var taxonomy = await SeedAsync(db, ct);
        output.WriteLine($"Seeded {AnyStatus} ads in {seeding.Elapsed.TotalSeconds:F0} s.");

        var clock = new MutableFakeDateTimeProvider { UtcNow = DateTimeOffset.UtcNow };
        var sampler = new ListedJobAdSnapshotSampler(
            fixture.Services.GetRequiredService<IServiceScopeFactory>(), clock,
            NullLogger<ListedJobAdSnapshotSampler>.Instance);
        await sampler.SampleAsync(ct);
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var tick = Stopwatch.StartNew();
        await sampler.SampleAsync(ct);
        tick.Stop();
        output.WriteLine($"one read of the listed set: {tick.Elapsed.TotalMilliseconds:F0} ms; the process holds "
            + $"{before / 1024 / 1024} MB with one snapshot of {sampler.Current!.Count} ads");

        var handler = new GetPublicJobAdCatalogueQueryHandler(sampler, db, taxonomy, clock);
        var whole = (await handler.Handle(new GetPublicJobAdCatalogueQuery(PublicJobAdFilter.None, JobAdSortBy.PublishedAtDesc, 1), ct))
            .ShouldBeOfType<PublicJobAdCataloguePage.Available>();
        var none = PublicJobAdFilter.None;
        var kommun = none with { Municipality = Widest(whole.Options.Municipalities) };
        var lan = none with { Region = Widest(whole.Options.Regions) };
        var group = none with { OccupationGroup = Widest(whole.Options.OccupationGroups) };
        var employment = none with { EmploymentType = Widest(whole.Options.EmploymentTypes) };
        var worktime = none with { WorktimeExtent = Widest(whole.Options.WorktimeExtents) };
        var every = new PublicJobAdFilter(
            kommun.Municipality, lan.Region, Remote: true, group.OccupationGroup, employment.EmploymentType, worktime.WorktimeExtent);

        const JobAdSortBy newest = JobAdSortBy.PublishedAtDesc;
        const JobAdSortBy byLastDay = JobAdSortBy.ExpiresAtAsc;
        foreach (var (label, filter, sortBy, inSql) in new (string, PublicJobAdFilter, JobAdSortBy, bool)[]
                 {
                     ("no axis", none, newest, true), ("kommun", kommun, newest, true), ("län", lan, newest, false),
                     ("distans", none with { Remote = true }, newest, false), ("yrkesgrupp", group, newest, false),
                     ("anställningsform", employment, newest, true), ("omfattning", worktime, newest, false), ("every axis", every, newest, true),
                     ("no axis, by last day", none, byLastDay, true), ("anställningsform, by last day", employment, byLastDay, true),
                 })
        {
            var query = new GetPublicJobAdCatalogueQuery(filter, sortBy, 1);
            var total = (await handler.Handle(query, ct)).ShouldBeOfType<PublicJobAdCataloguePage.Available>().Rows.TotalCount;
            total.ShouldBeGreaterThan(0, $"the view '{label}' finds ads");
            var (p50, p95) = await JuniorLatencyCorpus.MeasureAsync(() => handler.Handle(query, ct).AsTask(), ct);
            var (memoryP50, memoryP95) = await JuniorLatencyCorpus.MeasureAsync(
                () => Task.FromResult(sampler.Current!.Select(filter, sortBy, clock.UtcNow, 0, PublicJobAdCatalogueLimits.PageSize)), ct);
            output.WriteLine($"{label + $" ({total} ads)",-32} handler p50 {p50,6:F1} p95 {p95,6:F1} ms, of which the "
                + $"snapshot's filter p50 {memoryP50,5:F2} p95 {memoryP95,5:F2} ms");
            if (inSql)
                await TimeInSqlAsync(db, label, filter, sortBy, clock.UtcNow, ct);
        }
    }

    private async Task TimeInSqlAsync(
        AppDbContext db, string label, PublicJobAdFilter filter, JobAdSortBy sortBy, DateTimeOffset now, CancellationToken ct)
    {
        const int calls = 10;
        var samples = new List<double>(calls);
        await CatalogueFilterInSql.SelectAsync(db, filter, sortBy, now, 0, PublicJobAdCatalogueLimits.PageSize, ct);
        for (var i = 0; i < calls; i++)
        {
            var sw = Stopwatch.StartNew();
            await CatalogueFilterInSql.SelectAsync(db, filter, sortBy, now, 0, PublicJobAdCatalogueLimits.PageSize, ct);
            samples.Add(sw.Elapsed.TotalMilliseconds);
        }

        samples.Sort();
        output.WriteLine($"{"  the same view in SQL, " + label,-44} median {samples[calls / 2],6:F0} max {samples[^1],6:F0} ms");
    }

    private static string Widest(IReadOnlyList<PublicJobAdOptionDto> options) =>
        options.OrderByDescending(o => o.Count).ThenBy(o => o.ConceptId, StringComparer.Ordinal).First().ConceptId;

    // Kommuner and groups are drawn unevenly, as the box's are; a description of about 1 kB gives the heap its width,
    // the same words in each, since no view here searches the text.
    private async Task<TaxonomyReadModel> SeedAsync(AppDbContext db, CancellationToken ct)
    {
        var scopes = fixture.Services.GetRequiredService<IServiceScopeFactory>();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Test");
        await new TaxonomySnapshotSeeder(scopes, environment, NullLogger<TaxonomySnapshotSeeder>.Instance).StartAsync(ct);
        var taxonomy = new TaxonomyReadModel(scopes);
        TaxonomyTreeDto tree = await taxonomy.GetTreeAsync(ct);
        var places = tree.Regions.SelectMany(r => r.Municipalities.Select(m => (Region: r.ConceptId, m.ConceptId))).ToList();
        var groups = tree.OccupationFields.SelectMany(f => f.OccupationGroups).Select(g => g.ConceptId).ToArray();

        db.Database.SetCommandTimeout(600);
        await db.Database.ExecuteSqlRawAsync("TRUNCATE job_ads CASCADE;", ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO job_ads
              (id, title, description, url, published_at, created_at, expires_at, status, source, company_name, remote,
               occupation_group_concept_id, region_concept_id, municipality_concept_id, external_source, external_id,
               employment_type_concept_id, worktime_extent_concept_id)
            SELECT gen_random_uuid(), 'Annons ' || i, repeat('Vi söker en ny kollega. ', 44), 'https://example.com/jobb/' || i,
              now() - ((i * 7919::bigint % {0}) || ' minutes')::interval, now(), date_trunc('day', now()) + ((2 + i % 60) || ' days')::interval,
              CASE WHEN i % {0} < {1} THEN 'Active' ELSE 'Archived' END, 'Platsbanken', 'Arbetsgivare ' || (i % 9973), r1 < 0.0151,
              ({2})[1 + floor(power(r2, 2) * cardinality({2}))::int],
              CASE WHEN r3 < 0.0182 THEN NULL ELSE ({3})[p] END,
              CASE WHEN r3 < 0.0182 THEN NULL ELSE ({4})[p] END,
              'Platsbanken', 'cat-' || i,
              CASE WHEN r4 < 0.647 THEN 'PFZr_Syz_cUq' WHEN r4 < 0.818 THEN 'kpPX_CNN_gDU' WHEN r4 < 0.925 THEN '1paU_aCR_nGn'
                   WHEN r4 < 0.959 THEN 'sTu5_NBQ_udq' ELSE 'Jh8f_q9J_pbJ' END,
              CASE WHEN r5 < 0.780 THEN '6YE1_gAC_R2G' WHEN r5 < 0.912 THEN '947z_JGS_Uk2' END
            FROM (SELECT i, random() r1, random() r2, random() r3, random() r4, random() r5,
                         1 + floor(power(random(), 3) * cardinality({3}))::int AS p
                  FROM generate_series(1, {0}) AS i) AS s;
            """,
            [
                AnyStatus, Listed,
                new Npgsql.NpgsqlParameter { Value = groups, NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text },
                new Npgsql.NpgsqlParameter { Value = places.Select(p => p.Region).ToArray(), NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text },
                new Npgsql.NpgsqlParameter { Value = places.Select(p => p.ConceptId).ToArray(), NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text },
            ],
            ct);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) job_ads;", ct);
        return taxonomy;
    }
}
