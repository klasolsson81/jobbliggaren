using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.Time;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Insights;

/// <summary>
/// The job market figures counted on real Postgres (#2485, ADR 0212), with the real taxonomy snapshot. Its own database per
/// test, because the exact counts are the assertion. Every ad is imported through <c>JobAd.Import</c>, created as
/// <c>POST /api/v1/job-ads</c> stores it, archived through <c>Archive()</c> and erased through <c>Erase()</c>.
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class JobMarketPublicationReadTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    // A Thursday. The newest complete week is 2026-W51, 14 to 20 December.
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 5, 0, 0, TimeSpan.Zero);

    // Monday 14 December 2026, 00:00 in Sweden.
    private static readonly DateTimeOffset NewestWeek = new(2026, 12, 13, 23, 0, 0, TimeSpan.Zero);

    private const string StockholmsLan = "CifL_Rzy_Mku";
    private const string VastraGotalandsLan = "zdoY_6u5_Krt";
    private const string GroupA = "DJh5_yyF_hEM";
    private const string GroupB = "hmaC_cfi_UKg";
    private const string GroupC = "2kLc_pto_DpV";

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = Now };
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = default!;
    private int _externalIds;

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

        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Test");
        await new TaxonomySnapshotSeeder(
                _provider.GetRequiredService<IServiceScopeFactory>(), environment, NullLogger<TaxonomySnapshotSeeder>.Instance)
            .StartAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await postgres.DropDatabaseAsync(_connectionString);
    }

    [Fact]
    public async Task Sample_AWeekRunsBetweenSwedishMidnights_AndTheRunningWeekIsLeftOut()
    {
        await AddAsync(Ads(11, NewestWeek.AddSeconds(-1)));
        await AddAsync(Ads(12, NewestWeek));
        await AddAsync(Ads(13, NewestWeek.AddDays(7).AddSeconds(-1)));
        await AddAsync(Ads(14, NewestWeek.AddDays(7)));

        var insights = (await PublishAsync()).Insights;

        insights.ComputedAt.ShouldBe(Now.UtcDateTime);
        insights.National.Weekly[^2].NewAds.Value.ShouldBe(11);
        insights.National.Weekly[^1].NewAds.Value.ShouldBe(25);
        insights.National.Period.NewAds.Value.ShouldBe(36);
    }

    [Fact]
    public async Task Sample_SplitsTheAdsByLanGroupAndRemote_AndNamesAMissingLan()
    {
        await AddAsync(Ads(20, NewestWeek, StockholmsLan, GroupA));
        await AddAsync(Ads(15, NewestWeek, StockholmsLan, GroupB, remote: true));
        await AddAsync(Ads(12, NewestWeek, VastraGotalandsLan, GroupA));
        await AddAsync(Ads(11, NewestWeek, lan: null, GroupA));

        var insights = (await PublishAsync()).Insights;

        insights.Regions.Count.ShouldBe(21);
        insights.National.Weekly[^1].NewAds.Value.ShouldBe(58);
        insights.National.Weekly[^1].RemoteAds.Value.ShouldBe(15);
        insights.National.TopOccupationGroups.Select(g => (g.ConceptId, g.NewAds)).ShouldBe([(GroupA, 43), (GroupB, 15)]);
        var stockholm = insights.Regions.Single(r => r.ConceptId == StockholmsLan);
        stockholm.Period.Value.ShouldBe(35);
        stockholm.TopOccupationGroups.Select(g => (g.ConceptId, g.NewAds)).ShouldBe([(GroupA, 20), (GroupB, 15)]);
        insights.UnspecifiedRegion.Period.Value.ShouldBe(11);
    }

    [Fact]
    public async Task Sample_AnAdSomeoneWroteByHand_IsNeverCounted()
    {
        await AddAsync(Ads(20, NewestWeek));
        await AddAsync([.. Enumerable.Range(0, 15).Select(i => JobAd.Create(
            "Systemutvecklare", Company.Create("Exempelbolaget AB").Value, "Text som någon skrev själv.",
            $"https://example.com/jobb/{i}", JobSource.Platsbanken, NewestWeek, null, _clock).Value)]);

        (await PublishAsync()).Insights.National.Period.NewAds.Value.ShouldBe(20);
    }

    [Fact]
    public async Task Publication_IsTheSameToTheByte_AfterAdsAreArchivedAndErased()
    {
        var ads = await AddAMixedMarketAsync();
        var before = await PublishAsync();

        // Every third ad ends and every third is erased, and so is the whole of one small cell.
        await ChangeAsync(ads.Where((_, i) => i % 3 == 0), ad => ad.Archive(_clock).IsSuccess.ShouldBeTrue());
        await ChangeAsync(
            ads.Where((ad, i) => i % 3 == 1 || (i % 3 == 2 && ad.OccupationGroupConceptId == GroupC)),
            ad => ad.Erase(_clock).IsSuccess.ShouldBeTrue());
        var after = await PublishAsync();

        after.ShouldNotBeSameAs(before);
        JsonSerializer.Serialize(after).ShouldBe(JsonSerializer.Serialize(before));
        before.Insights.National.Period.NewAds.State.ShouldBe(CellState.Exact);
    }

    [Fact]
    public async Task Sample_CountsOnceADay_AndAnOldPublicationIsNotServed()
    {
        await AddAsync(Ads(20, NewestWeek));
        var sampler = Sampler();
        await sampler.SampleAsync(Ct);
        var first = sampler.Current.ShouldNotBeNull();

        _clock.UtcNow = new DateTimeOffset(2026, 12, 25, 4, 9, 0, TimeSpan.Zero);
        await sampler.SampleAsync(Ct);
        sampler.Current.ShouldBeSameAs(first, "the next daily count is a minute away");

        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        await sampler.SampleAsync(Ct);
        var second = sampler.Current.ShouldNotBeNull();
        second.ShouldNotBeSameAs(first);

        _clock.UtcNow += JobMarketPublicationLimits.MaxAge;
        sampler.Current.ShouldBeSameAs(second);
        _clock.UtcNow = _clock.UtcNow.AddSeconds(1);
        sampler.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Sample_ANewSwedishMonday_IsCountedAtOnce()
    {
        await AddAsync(Ads(20, NewestWeek));
        await AddAsync(Ads(13, NewestWeek.AddDays(7)));
        var sampler = Sampler();
        _clock.UtcNow = NewestWeek.AddDays(14).AddSeconds(-1);
        await sampler.SampleAsync(Ct);
        sampler.Current.ShouldNotBeNull().Insights.Weeks[^1].IsoWeek.ShouldBe(51);

        _clock.UtcNow = NewestWeek.AddDays(14);
        await sampler.SampleAsync(Ct);

        var insights = sampler.Current.ShouldNotBeNull().Insights;
        insights.Weeks[^1].IsoWeek.ShouldBe(52);
        insights.National.Weekly[^1].NewAds.Value.ShouldBe(13);
    }

    [Fact]
    public async Task Current_AStampAheadOfTheClock_IsServedOnlyWithinTheTolerance_AndIsCountedAgain()
    {
        await AddAsync(Ads(20, NewestWeek));
        var sampler = Sampler();
        await sampler.SampleAsync(Ct);
        var ahead = sampler.Current.ShouldNotBeNull();

        _clock.UtcNow = Now - JobMarketPublicationLimits.FutureTolerance;
        sampler.Current.ShouldBeSameAs(ahead);
        _clock.UtcNow = _clock.UtcNow.AddSeconds(-1);
        sampler.Current.ShouldBeNull();

        await sampler.SampleAsync(Ct);
        sampler.Current.ShouldNotBeNull().Insights.ComputedAt.ShouldBe(_clock.UtcNow.UtcDateTime);
    }

    [Fact]
    public async Task Sample_ACountThatFails_KeepsThePublicationThatWasThere()
    {
        await AddAsync(Ads(20, NewestWeek));
        var sampler = Sampler();
        await sampler.SampleAsync(Ct);
        var good = sampler.Current.ShouldNotBeNull();
        _clock.UtcNow = Now.AddDays(1);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => sampler.SampleAsync(cancelled.Token));

        sampler.Current.ShouldBeSameAs(good);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task TheRunbooksQuery_CountsWhatIsPublished(int weeksAfterThePeriod)
    {
        await AddAMixedMarketAsync();
        _clock.UtcNow = Now.AddDays(7 * weeksAfterThePeriod);
        for (var week = 1; week <= weeksAfterThePeriod; week++)
            await AddAsync(Ads(16, NewestWeek.AddDays(7 * week), StockholmsLan, GroupA));

        var publication = await PublishAsync();
        var counted = await RunbookAsync();

        var insights = publication.Insights;
        insights.Period.EndDate.ShouldBe(new DateOnly(2026, 12, 20));
        insights.Weeks[^1].EndDate.ShouldBe(insights.Period.EndDate.AddDays(7 * weeksAfterThePeriod));
        var withheld = 0;
        for (var w = 0; w < insights.Weeks.Count; w++)
        {
            var week = $"{insights.Weeks[w].IsoYear}-W{insights.Weeks[w].IsoWeek:D2}";
            Compare(insights.National.Weekly[w].NewAds, "nya annonser", week, "Hela landet");
            Compare(insights.National.Weekly[w].RemoteAds, "distansannonser", week, "Hela landet");
            Compare(insights.UnspecifiedRegion.Weekly[w], "nya annonser", week, "Inget län angivet");
            foreach (var region in insights.Regions)
                Compare(region.Weekly[w], "nya annonser", week, region.Name);
        }

        Compare(insights.National.Period.NewAds, "nya annonser", "perioden", "Hela landet");
        Compare(insights.National.Period.RemoteAds, "distansannonser", "perioden", "Hela landet");
        Compare(insights.UnspecifiedRegion.Period, "nya annonser", "perioden", "Inget län angivet");
        foreach (var region in insights.Regions)
            Compare(region.Period, "nya annonser", "perioden", region.Name);

        foreach (var group in publication.OccupationGroupCounts)
        {
            Compare(InsightCellDto.Of(CellState.Exact, group.NewAds), "nya annonser", "perioden",
                group.RegionName ?? "Hela landet", group.OccupationGroupName);
        }

        publication.OccupationGroupCounts.ShouldNotBeEmpty();
        withheld.ShouldBeGreaterThan(0, "the ads must make the floor withhold a number, or that branch is not read");

        void Compare(InsightCellDto cell, string figure, string week, string region, string group = "")
        {
            var row = (figure, week, region, group);
            if (cell.State == CellState.Exact)
            {
                counted[row].ShouldBe(cell.Value!.Value.ToString(CultureInfo.InvariantCulture), row.ToString());
            }
            else if (cell.State == CellState.BelowThreshold)
            {
                counted[row].ShouldBe("färre än 10", row.ToString());
            }
            else
            {
                withheld++;
                int.Parse(counted[row], CultureInfo.InvariantCulture).ShouldBeGreaterThanOrEqualTo(10, row.ToString());
            }
        }
    }

    /// <summary>Ads over three weeks, two län and none, three groups and remote, with cells on both sides of ten.</summary>
    private async Task<IReadOnlyList<JobAd>> AddAMixedMarketAsync()
    {
        JobAd[] ads =
        [
            .. Ads(40, NewestWeek, StockholmsLan, GroupA),
            .. Ads(25, NewestWeek.AddDays(-7), StockholmsLan, GroupB),
            .. Ads(12, NewestWeek.AddDays(2), StockholmsLan, GroupB, remote: true),
            .. Ads(18, NewestWeek.AddDays(1), VastraGotalandsLan, GroupA),
            .. Ads(4, NewestWeek.AddDays(1), VastraGotalandsLan, GroupB),
            .. Ads(3, NewestWeek.AddDays(-7), VastraGotalandsLan, GroupC, remote: true),
            .. Ads(14, NewestWeek.AddDays(3), lan: null, GroupA),
            .. Ads(6, NewestWeek.AddDays(3), StockholmsLan, group: null),
            .. Ads(30, NewestWeek.AddDays(-35), StockholmsLan, GroupA),
        ];
        await AddAsync(ads);
        return ads;
    }

    private JobMarketPublicationSampler Sampler() =>
        new(_provider.GetRequiredService<IServiceScopeFactory>(), _clock, new SwedishCalendar(),
            new TaxonomyReadModel(_provider.GetRequiredService<IServiceScopeFactory>()),
            NullLogger<JobMarketPublicationSampler>.Instance);

    private async Task<JobMarketPublication> PublishAsync()
    {
        var sampler = Sampler();
        await sampler.SampleAsync(Ct);
        return sampler.Current.ShouldNotBeNull();
    }

    private JobAd[] Ads(
        int count, DateTimeOffset publishedAt, string? lan = StockholmsLan, string? group = GroupA, bool? remote = null) =>
        [.. Enumerable.Range(0, count).Select(_ =>
        {
            var externalId = $"8{++_externalIds:D7}";
            return JobAd.Import(
                title: "Systemutvecklare",
                company: Company.Create("Exempelbolaget AB").Value,
                description: "Vi söker en utvecklare.",
                url: $"https://arbetsformedlingen.se/platsbanken/annonser/{externalId}",
                external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                rawPayload: $"{{\"id\":\"{externalId}\"}}",
                facets: TestFacets.From(occupationGroup: group, region: lan, remote: remote),
                declaredContacts: [],
                publishedAt: publishedAt,
                expiresAt: null,
                clock: _clock,
                applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        })];

    private async Task AddAsync(IEnumerable<JobAd> ads)
    {
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.JobAds.AddRange(ads);
        await db.SaveChangesAsync(Ct);
    }

    private async Task ChangeAsync(IEnumerable<JobAd> ads, Action<JobAd> change)
    {
        var ids = ads.Select(ad => ad.Id).ToList();
        ids.ShouldNotBeEmpty();
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var ad in await db.JobAds.Where(j => ids.Contains(j.Id)).ToListAsync(Ct))
            change(ad);

        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Runs <c>docs/runbooks/insikter-counts.sql</c> as committed, with this class's instant for <c>now()</c>.</summary>
    private async Task<Dictionary<(string Figure, string Week, string Region, string Group), string>> RunbookAsync()
    {
        var sql = (await File.ReadAllTextAsync(RunbookPath(), Ct))
            .Replace("now()", $"'{_clock.UtcNow:O}'::timestamptz", StringComparison.Ordinal);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new Dictionary<(string, string, string, string), string>();
        while (await reader.ReadAsync(Ct))
            rows.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)), reader.GetString(4));

        return rows;
    }

    // thisFile = <repo>/tests/Jobbliggaren.Api.IntegrationTests/Insights/JobMarketPublicationReadTests.cs → up three = repo root.
    private static string RunbookPath([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(thisFile)!, "..", "..", "..", "docs", "runbooks", "insikter-counts.sql"));
}
