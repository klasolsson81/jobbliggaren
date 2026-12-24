using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Listing;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2394 — the public catalogue filters its snapshot in memory, while <c>/jobb</c> and <c>/junior</c> filter in SQL. This
/// holds the two equal on Postgres: for every combination of the six axes, in both orders (#2513), the same ads in the same order, the same count
/// and the same count behind every option. A rule changed in <c>JobAdSearchComposition</c> and not in
/// <c>ListedJobAdFilterIndex</c>, or the other way round, turns it red.
/// </summary>
/// <remarks>
/// The ads come through <c>JobAd.Import</c> and the snapshot from the real sampler. The seed is every combination of a
/// value, another value and none on each axis that can be told apart, with one ad each.
/// </remarks>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class CatalogueFilterParityTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Inside the snapshot's age bound, and the last instant of one group of the seeded ads.</summary>
    private static readonly DateTimeOffset Later = Now.AddMinutes(6);

    private static readonly (string? Kommun, string? Lan)[] Places =
        [("mun_a", "reg_a"), ("mun_b", "reg_a"), ("mun_c", "reg_b"), (null, "reg_b"), (null, null)];

    private static readonly string?[] Kommuner = [null, "mun_a", "mun_none"];
    private static readonly string?[] Lan = [null, "reg_a", "reg_b"];
    private static readonly bool[] OffAndOn = [false, true];
    private static readonly string[] SeededGroups = ["grp_a", "grp_b"];
    private static readonly string?[] SeededEmploymentTypes = ["emp_a", "emp_b", null];
    private static readonly string?[] SeededWorktimeExtents = ["wt_a", null];

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = Now };
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = default!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync();
        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await postgres.DropDatabaseAsync(_connectionString);
    }

    [Fact]
    public async Task EveryCombinationOfTheAxes_AdmitsAndCountsWhatTheSharedCompositionDoes()
    {
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await SeedAsync(db);
        var sampler = new ListedJobAdSnapshotSampler(
            _provider.GetRequiredService<IServiceScopeFactory>(), _clock, NullLogger<ListedJobAdSnapshotSampler>.Instance);
        await sampler.SampleAsync(Ct);
        var snapshot = sampler.Current.ShouldNotBeNull();
        var narrowed = 0;

        foreach (var filter in Filters())
        {
            // Once at the read's instant and once when some ads have ended since, in each order.
            foreach (var (sortBy, now) in new[]
                     {
                         (JobAdSortBy.PublishedAtDesc, Now), (JobAdSortBy.ExpiresAtAsc, Now),
                         (JobAdSortBy.PublishedAtDesc, Later), (JobAdSortBy.ExpiresAtAsc, Later),
                     })
            {
                var view = $"{filter} {sortBy} {now:HH:mm}";
                var expected = await CatalogueFilterInSql.SelectAsync(db, filter, sortBy, now, skip: 1, take: 7, Ct);

                var actual = snapshot.Select(filter, sortBy, now, skip: 1, take: 7);

                actual.Count.ShouldBe(expected.Count, view);
                actual.Ids.ShouldBe(expected.Ids, view);
                Sorted(actual.Options).ShouldBe(Sorted(expected.Options), view);
                if (actual.Count > 0 && actual.Count < snapshot.Count)
                    narrowed++;
            }
        }

        snapshot.Select(PublicJobAdFilter.None, JobAdSortBy.ExpiresAtAsc, Later, 0, 1).Count
            .ShouldBeInRange(1, snapshot.Count - 1, "some ads, and not all, have ended by then");
        narrowed.ShouldBeGreaterThan(200, "most combinations narrow the list without emptying it, or this compares nothing");
    }

    private static IEnumerable<PublicJobAdFilter> Filters() =>
        from municipality in Kommuner
        from region in Lan
        from remote in OffAndOn
        from occupationGroup in OneOrNone("grp_a")
        from employmentType in OneOrNone("emp_a")
        from worktimeExtent in OneOrNone("wt_a")
        select new PublicJobAdFilter(municipality, region, remote, occupationGroup, employmentType, worktimeExtent);

    private static string?[] OneOrNone(string value) => [null, value];

    private async Task SeedAsync(AppDbContext db)
    {
        var minutes = 0;
        db.JobAds.AddRange(
            from place in Places
            from remote in OffAndOn
            from occupationGroup in SeededGroups
            from employmentType in SeededEmploymentTypes
            from worktimeExtent in SeededWorktimeExtents
            select Imported(
                new JobAdFacets(
                    occupationNameConceptId: null,
                    occupationGroupConceptId: occupationGroup,
                    municipalityConceptId: place.Kommun,
                    regionConceptId: place.Lan,
                    employmentTypeConceptId: employmentType,
                    worktimeExtentConceptId: worktimeExtent,
                    organizationNumber: null,
                    remote: remote),
                Now.AddMinutes(-++minutes),
                // Shared last instants and ads without one, out of step with the publication dates.
                minutes % 4 == 0 ? null : Now.AddMinutes(minutes % 7 * 3)));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
    }

    private JobAd Imported(JobAdFacets facets, DateTimeOffset publishedAt, DateTimeOffset? expiresAt)
    {
        var externalId = TestIds.ExternalId();
        return JobAd.Import(
            title: "Utvecklare",
            company: Company.Create("Klarna").Value,
            description: "Vi söker en utvecklare.",
            url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: $"{{\"id\":\"{externalId}\"}}",
            facets: facets,
            declaredContacts: [],
            publishedAt: publishedAt,
            expiresAt: expiresAt,
            clock: _clock,
            applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
    }

    private static List<string> Sorted(PublicJobAdOptionCounts counts) =>
    [
        .. Lines("kommun", counts.Municipalities),
        .. Lines("lan", counts.Regions),
        $"distans={counts.Remote}",
        .. Lines("yrkesgrupp", counts.OccupationGroups),
        .. Lines("anstallningsform", counts.EmploymentTypes),
        .. Lines("omfattning", counts.WorktimeExtents),
    ];

    private static IEnumerable<string> Lines(string axis, IReadOnlyList<PublicJobAdOptionCount> counts) =>
        counts.Select(c => $"{axis}:{c.ConceptId}={c.Count}").Order(StringComparer.Ordinal);
}
