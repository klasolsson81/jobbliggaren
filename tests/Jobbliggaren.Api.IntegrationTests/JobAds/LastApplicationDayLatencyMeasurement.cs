using System.Data.Common;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2279 — what /jobb's last-application-day condition costs, on a corpus the size of production's (256 194 ads, 47 086 of
/// them Active, every one with a last day and 4 000 of those past it). Each view is timed in pairs, one call with the
/// condition and one without it, so both sides meet the same machine and the same cache. The side without it is the
/// same port over a context that takes the condition out of the statement, which is the statement /jobb sent before.
/// </summary>
/// <remarks>
/// OBSERVE-ONLY (ADR 0045, class (a): p95 300 ms): the times are a developer machine's. On request only:
/// <c>--filter-class "*LastApplicationDayLatencyMeasurement" --explicit only --show-live-output on</c>.
/// </remarks>
[Collection("JobAdBrowsePlan")]
[Trait("Category", "SmokeTest")]
public partial class LastApplicationDayLatencyMeasurement(JobAdBrowsePlanFixture fixture, ITestOutputHelper output)
{
    private const int AnyStatus = 256_194;
    private const int Active = 47_086;
    private const int PastTheirLastDay = 4_000;
    private const int Pairs = 60;

    [Fact(Explicit = true)]
    public async Task TheSearch_WithAndWithoutTheLastDay()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.Services.CreateAsyncScope();
        var seeding = Stopwatch.StartNew();
        await SeedAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), ct);
        output.WriteLine($"Seeded {AnyStatus} ads in {seeding.Elapsed.TotalSeconds:F0} s.");

        var remover = new LastDayRemover();
        await using var withDb = Context(scope);
        await using var withoutDb = Context(scope, remover);
        var with = Search(scope, withDb);
        var without = Search(scope, withoutDb);

        (await without.CountAsync(Filter(), ct)).ShouldBe(Active, "premise: the removed condition gives the old total");
        (await with.CountAsync(Filter(), ct)).ShouldBe(Active - PastTheirLastDay);

        foreach (var (label, call) in new (string, Func<JobAdSearchQuery, Task>)[]
                 {
                     ("count, no filter", s => s.CountAsync(Filter(), ct).AsTask()),
                     ("page and count, no filter", s => Page(s, Filter())),
                     ("page and count, closing first", s => Page(s, Filter(), JobAdSortBy.ExpiresAtAsc)),
                     ("page and count, one yrkesgrupp", s => Page(s, Filter(group: "grp_7"))),
                     ("page and count, one kommun", s => Page(s, Filter(municipality: "mun_7"))),
                     ("page and count, \"lärare\"", s => Page(s, Filter(q: "lärare"))),
                     ("page and count, \"-lärare\"", s => Page(s, Filter(q: "-lärare"))),
                     ("page and count, a word in every ad", s => Page(s, Filter(q: "kollega"))),
                     ("facet counts, yrkesgrupp", s => s.FacetCountsAsync(Filter(), FacetDimension.OccupationGroup, ct).AsTask()),
                     ("facet counts, kommun", s => s.FacetCountsAsync(Filter(), FacetDimension.Municipality, ct).AsTask()),
                 })
        {
            var removedBefore = remover.Removed;
            var (old, current) = await MeasurePairsAsync(() => call(without), () => call(with), ct);
            (remover.Removed - removedBefore).ShouldBeGreaterThanOrEqualTo(Pairs, $"premise: '{label}' was timed without the condition");
            output.WriteLine($"{label,-38} before p50 {old.P50,6:F1} p95 {old.P95,6:F1} ms   "
                + $"after p50 {current.P50,6:F1} p95 {current.P95,6:F1} ms");
        }

        await without.CountAsync(Filter(), ct);
        foreach (var (label, statement) in new[] { ("before", remover.Without), ("after", remover.With) })
        {
            output.WriteLine($"The count with no filter, {label}:");
            foreach (var line in await LatencyMeasurementTools.ExplainAsync(withDb, statement.ShouldNotBeNull(), ct))
                output.WriteLine("  " + line);
        }

        async Task Page(JobAdSearchQuery search, JobAdFilterCriteria filter, JobAdSortBy sort = JobAdSortBy.PublishedAtDesc) =>
            (await search.SearchAsync(new JobAdSearchCriteria(filter, sort, Page: 1, PageSize: 20), ct)).Items.ShouldNotBeEmpty();
    }

    private static async Task<((double P50, double P95) Before, (double P50, double P95) After)> MeasurePairsAsync(
        Func<Task> before, Func<Task> after, CancellationToken ct)
    {
        for (var i = 0; i < 5; i++)
        {
            await before();
            await after();
        }

        List<double> beforeMs = [], afterMs = [];
        for (var i = 0; i < Pairs; i++)
        {
            ct.ThrowIfCancellationRequested();
            // The side that goes first alternates, so neither always meets the cache the other left.
            if (i % 2 == 0)
            {
                beforeMs.Add(await TimeAsync(before));
                afterMs.Add(await TimeAsync(after));
            }
            else
            {
                afterMs.Add(await TimeAsync(after));
                beforeMs.Add(await TimeAsync(before));
            }
        }

        return (Percentiles(beforeMs), Percentiles(afterMs));
    }

    private static async Task<double> TimeAsync(Func<Task> call)
    {
        var sw = Stopwatch.StartNew();
        await call();
        return sw.Elapsed.TotalMilliseconds;
    }

    private static (double P50, double P95) Percentiles(List<double> samples)
    {
        samples.Sort();
        return (LatencyMeasurementTools.Percentile(samples, 0.50), LatencyMeasurementTools.Percentile(samples, 0.95));
    }

    private static JobAdSearchQuery Search(AsyncServiceScope scope, AppDbContext db) =>
        new(db, new JobAdSearchTextResolver(
            new Jobbliggaren.Application.JobAds.Internal.SearchQueryParser(),
            Substitute.For<IOccupationSynonymExpander>(),
            new TaxonomyReadModel(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>()),
            scope.ServiceProvider.GetRequiredService<IOccupationNameLineageProvider>(),
            db,
            scope.ServiceProvider.GetRequiredService<Jobbliggaren.Application.JobAds.Junior.IJuniorFieldCatalog>(),
            scope.ServiceProvider.GetRequiredService<Jobbliggaren.Domain.Common.IDateTimeProvider>()));

    private static AppDbContext Context(AsyncServiceScope scope, params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString())
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning))
            .AddInterceptors(interceptors)
            .Options);

    private static JobAdFilterCriteria Filter(string? group = null, string? municipality = null, string? q = null) =>
        new(
            OccupationGroup: group is null ? [] : [group], OccupationName: [],
            Municipality: municipality is null ? [] : [municipality], Region: [], EmploymentType: [], WorktimeExtent: [],
            Employer: [], Remote: false, JuniorIt: false, Q: q);

    // Groups and kommuner are drawn unevenly and a description of about 1 kB gives the heap its width, as in
    // CatalogueFilterLatencyMeasurement. Every ad ends at 23:59:59, as production's active ads do.
    private static async Task SeedAsync(AppDbContext db, CancellationToken ct)
    {
        db.Database.SetCommandTimeout(600);
        await db.Database.ExecuteSqlRawAsync("TRUNCATE job_ads CASCADE;", ct);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO job_ads
              (id, title, description, url, published_at, created_at, expires_at, status, source, company_name, remote,
               occupation_group_concept_id, municipality_concept_id, external_source, external_id)
            SELECT gen_random_uuid(), CASE WHEN i % 20 = 0 THEN 'Lärare ' ELSE 'Annons ' END || i,
              repeat('Vi söker en ny kollega. ', 44), 'https://example.com/jobb/' || i,
              now() - ((i * 7919::bigint % {0}) || ' minutes')::interval, now(),
              date_trunc('day', now()) + interval '1 day' - interval '1 second'
                + ((CASE WHEN i % {0} < {2} THEN -1 ELSE 1 + i % 60 END) || ' days')::interval,
              CASE WHEN i % {0} < {1} THEN 'Active' ELSE 'Archived' END, 'Platsbanken', 'Arbetsgivare ' || (i % 9973), false,
              'grp_' || floor(power(random(), 2) * 400)::int, 'mun_' || floor(power(random(), 3) * 290)::int,
              'Platsbanken', 'day-' || i
            FROM generate_series(1, {0}) AS i;
            """,
            [AnyStatus, Active, PastTheirLastDay], ct);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) job_ads;", ct);
    }

    /// <summary>Takes the last-day condition, and its parameter, out of every statement the context sends.</summary>
    private sealed partial class LastDayRemover : DbCommandInterceptor
    {
        public int Removed { get; private set; }

        /// <summary>The last statement as EF sent it, and as it went to the database.</summary>
        public CapturedCommand? With { get; private set; }

        public CapturedCommand? Without { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            var match = LastDay().Match(command.CommandText);
            if (match.Success)
            {
                With = Capture(command);
                command.CommandText = command.CommandText.Remove(match.Index, match.Length);
                command.Parameters.Remove(command.Parameters.Cast<DbParameter>()
                    .Single(p => p.ParameterName.TrimStart('@') == match.Groups["now"].Value));
                Without = Capture(command);
                Removed++;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private static CapturedCommand Capture(DbCommand command) =>
            new(command.CommandText, [.. command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone())]);

        [GeneratedRegex(@" AND \((\w+)\.expires_at IS NULL OR \1\.expires_at >= @(?<now>\w+)\)")]
        private static partial Regex LastDay();
    }
}
