using System.Diagnostics;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.JobAds;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries;
using Jobbliggaren.Application.CompanyWatches.Queries.GetCriterionAdMagnitude;
using Jobbliggaren.Application.CompanyWatches.Queries.ListCompanyWatchCriteria;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Application.Matching.Profiles;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;
using NSubstitute;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Jobbliggaren.Api.IntegrationTests.CompanyWatches;

/// <summary>
/// #2643 (ADR 0216) — the breadth gate <see cref="CompanyWatchCriterionMember.MaxPerCriterion"/> derived again, by the
/// protocol of <c>docs/reviews/2026-09-08-1706-bound-rederivation.md</c>, now that a member is a company with an Active ad.
/// The composed read is <see cref="ListCompanyWatchCriteriaQueryHandler"/> itself, for one user at
/// <see cref="CompanyWatchCriterion.MaxPerUser"/> criteria, against ADR 0045 class (a): <b>p95 300 ms</b>.
///
/// <para>
/// <b>The fixture</b> has production's order of size on 2026-12-27: its number of ads, Active and Archived, its table
/// width, the spread of the Active ads over the table, and the number of Active ads per advertiser in nine bands. The
/// server runs with production's memory settings. Every organisation number is made up.
/// </para>
///
/// <para>
/// <b>The cohorts</b>, all of 20 criteria:
/// <list type="bullet">
/// <item><b>Everyday</b>: each criterion is the 95th percentile of one industry code in the whole country, 78 companies
/// with 572 ads together. It does not depend on the bound, since every code is under all of the candidates.</item>
/// <item><b>AtBound</b>: each criterion holds the candidate number of companies, every one with an Active ad. This is the
/// widest set the bound admits.</item>
/// <item><b>OldRule</b>: #1706's own cohort, members at the candidate and the everyday number of ads. A run no longer writes
/// it, because most of its companies have no ad. It is kept as an upper estimate that compares with the report of
/// 2026-09-08.</item>
/// <item><b>FarTail</b>: each criterion has exactly <see cref="CriterionMatchingAdSetResolver.MaxSetSize"/> ads, no ad in
/// two criteria, so 40 000 ads are graded. It is the state the rate limit <c>CompanyWatchCriteriaList</c> is priced
/// on.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>The control.</b> Other work on the computer can triple a figure. After every timed read a statement that only uses
/// the processor is timed too, and a repeat counts as disturbed when the control's p95 is over
/// <see cref="DisturbedAt"/> times its lowest p50 in the run. A disturbed repeat is printed with a star and does not
/// decide the bound. The rule was set before the runs that it was used on.
/// </para>
///
/// <para>
/// ⚠ <b>OBSERVE-ONLY</b> (ADR 0045): the durations go to test output and into
/// <c>docs/reviews/2026-12-27-2643-bound-rederivation.md</c>. What is asserted is that the measured state is the seeded one.
/// </para>
/// </summary>
[Trait("Category", "SmokeTest")]
public sealed class CriterionListLatencyMeasurement(CriterionListLatencyFixture fixture, ITestOutputHelper output)
    : IClassFixture<CriterionListLatencyFixture>
{
    private const int ActiveAdsWithoutEmployer = 360;
    private const int ArchivedAds = 211_581;
    private const int ArchivedAdsOfAdvertisers = 184_305;
    private const int ArchivedAdsWithEmployer = 210_149;
    private const string EmployerIndex = "ix_job_ads_organization_number_status";
    private const string CreateEmployerIndex = $"CREATE INDEX IF NOT EXISTS {EmployerIndex} ON job_ads (organization_number, status)";
    private const string Control = "SELECT sum(g) FROM generate_series(1, 300000) g";
    private const double DisturbedAt = 2.0;
    private const int EverydayCompanies = 78;
    private const int EverydayAds = 572;
    private const int OtherUsersCriteria = 200;

    /// <summary>Production's advertisers by number of Active ads, 2026-12-27: employers and ads per band.</summary>
    private static readonly (int Employers, int Ads)[] AdvertiserBands =
    [
        (3_710, 3_710), (1_097, 2_194), (763, 2_598), (674, 4_444), (426, 5_770), (283, 8_593), (94, 6_409), (44, 6_051),
        (17, 5_029),
    ];

    private static readonly int[] Candidates = [1_000, 2_000, 2_500, 3_000];

    private readonly Random _random = new(2643);

    /// <summary>
    /// What <c>ix_job_ads_organization_number_status</c> changes. Most ads of an advertising company are archived, and
    /// without the index every one of them is read from the table to find the Active ones.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task The_list_without_and_with_the_index_on_employer_and_status()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await WorldAsync(ct);
        await SetProfileAsync(world, ceiling: false, ct);
        var cohorts = new List<Cohort>
        {
            new("OneEveryday", [Everyday(world.Advertisers)[0]]), new("Everyday", Everyday(world.Advertisers)),
            new("AtBound 2500", AtBound(world.Advertisers, 2_500)),
        };
        await ExecuteAsync($"DROP INDEX {EmployerIndex}", ct);
        output.WriteLine("Without the index:");
        await SweepAsync(world, cohorts, repeats: 3, otherUsers: 0, iterations: 20, ct);
        await DetailPageAsync(world, cohorts[^1], ct);
        await ExecuteAsync(CreateEmployerIndex, ct);
        await ExecuteAsync("VACUUM (ANALYZE) job_ads", ct);
        output.WriteLine("With it:");
        await SweepAsync(world, cohorts, repeats: 3, otherUsers: 0, iterations: 20, ct);
        await DetailPageAsync(world, cohorts[^1], ct);
    }

    /// <summary>Regime A: this user's criteria are the only ones. Interleaved, every other repeat in reverse, as in #1706.</summary>
    [Fact(Explicit = true)]
    public async Task The_everyday_list_at_each_candidate_bound_where_one_user_owns_every_criterion()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await WorldAsync(ct);
        await SetProfileAsync(world, ceiling: false, ct);
        var everyday = Everyday(world.Advertisers);
        await SweepAsync(
            world, [new("Everyday", everyday), .. Candidates.Select(b => new Cohort($"OldRule {b}", OldRule(everyday, b)))],
            repeats: 7, otherUsers: 0, LatencyMeasurementTools.Iterations, ct);
    }

    /// <summary>Regime B: 200 other criteria of the same size, where the planner uses the member table's primary key.</summary>
    [Fact(Explicit = true)]
    public async Task The_everyday_list_among_two_hundred_other_criteria()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await WorldAsync(ct);
        await SetProfileAsync(world, ceiling: false, ct);
        var everyday = Everyday(world.Advertisers);
        await SweepAsync(
            world, [new("Everyday", everyday), new("OldRule 2500", OldRule(everyday, 2_500))],
            repeats: 7, OtherUsersCriteria, LatencyMeasurementTools.Iterations, ct);
    }

    /// <summary>The widest lists there are. They are reported, and the rate limit is priced on them.</summary>
    [Fact(Explicit = true)]
    public async Task The_widest_lists()
    {
        var ct = TestContext.Current.CancellationToken;
        var world = await WorldAsync(ct);
        var cohorts = new List<Cohort> { new("FarTail", FarTail(world.Advertisers)) };
        cohorts.AddRange(Candidates.Where(b => b is 1_000 or 2_500).Select(b => new Cohort($"AtBound {b}", AtBound(world.Advertisers, b))));
        await SetProfileAsync(world, ceiling: false, ct);
        output.WriteLine("Realistic profile:");
        await SweepAsync(world, cohorts, repeats: 3, otherUsers: 0, iterations: 20, ct);
        await SetProfileAsync(world, ceiling: true, ct);
        output.WriteLine("Every occupation group, region and municipality stated:");
        await SweepAsync(world, [cohorts[0]], repeats: 3, otherUsers: 0, iterations: 20, ct);
    }

    private async Task<World> WorldAsync(CancellationToken ct)
    {
        var seeding = Stopwatch.StartNew();
        if (fixture.World is not World world)
        {
            world = await SeedAsync(ct);
            fixture.World = world;
        }

        output.WriteLine($"Ready in {seeding.Elapsed.TotalSeconds:F0} s. {await DescribeTableAsync(ct)}");
        return world;
    }

    private async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var connection = (NpgsqlConnection)scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, connection) { CommandTimeout = 300 };
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task SweepAsync(
        World world, IReadOnlyList<Cohort> cohorts, int repeats, int otherUsers, int iterations, CancellationToken ct)
    {
        var p95s = cohorts.ToDictionary(c => c.Name, _ => new List<double>());
        var p50s = cohorts.ToDictionary(c => c.Name, _ => new List<double>());
        var controls = cohorts.ToDictionary(c => c.Name, _ => new List<double>());
        var states = new Dictionary<string, string>();
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            foreach (var cohort in repeat % 2 == 0 ? cohorts : cohorts.Reverse())
            {
                await WriteMembersAsync(world, cohort, otherUsers, ct);
                states[cohort.Name] = await VerifyAsync(world, cohort, ct);
                var (reads, control) = await TimeAsync(() => ReadAsync(world, ct), iterations, ct);
                p50s[cohort.Name].Add(LatencyMeasurementTools.Percentile(reads, 0.50));
                p95s[cohort.Name].Add(LatencyMeasurementTools.Percentile(reads, 0.95));
                controls[cohort.Name].Add(LatencyMeasurementTools.Percentile(control, 0.95));
                fixture.CalmControl = Math.Min(fixture.CalmControl, LatencyMeasurementTools.Percentile(control, 0.50));
            }
        }

        foreach (var cohort in cohorts)
        {
            var factors = controls[cohort.Name].Select(c => c / fixture.CalmControl).ToList();
            var calm = p95s[cohort.Name].Where((_, i) => factors[i] <= DisturbedAt).Order().ToList();
            output.WriteLine(
                $"  {cohort.Name,-13} p95 [{string.Join(" ", p95s[cohort.Name].Select((v, i) => $"{v,6:F1}{(factors[i] > DisturbedAt ? "*" : " ")}"))}]  "
                + $"control [{string.Join(" ", factors.Select(f => $"{f:F1}"))}]  "
                + (calm.Count == 0 ? "no calm repeat  " : $"calm {calm.Count}: median {LatencyMeasurementTools.Percentile(calm, 0.5),6:F1}  worst {calm[^1],6:F1}  ")
                + $"p50 median {LatencyMeasurementTools.Percentile([.. p50s[cohort.Name].Order()], 0.5),6:F1}  "
                + states[cohort.Name]);
        }
    }

    /// <summary>Five warm-up reads, then each timed read followed by the control. Both come back sorted.</summary>
    private async Task<(List<double> Reads, List<double> Control)> TimeAsync(Func<Task> read, int iterations, CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var connection = (NpgsqlConnection)scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using var control = new NpgsqlCommand(Control, connection);
        for (var i = 0; i < 5; i++)
        {
            await read();
            await control.ExecuteScalarAsync(ct);
        }

        var (reads, controls) = (new List<double>(iterations), new List<double>(iterations));
        for (var i = 0; i < iterations; i++)
        {
            var started = Stopwatch.GetTimestamp();
            await read();
            reads.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            started = Stopwatch.GetTimestamp();
            await control.ExecuteScalarAsync(ct);
            controls.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        reads.Sort();
        controls.Sort();
        return (reads, controls);
    }

    /// <summary>The two reads behind one criterion's page of ads, <c>/{id}/ads</c> and <c>/{id}/ad-count</c>.</summary>
    private async Task DetailPageAsync(World world, Cohort cohort, CancellationToken ct)
    {
        await WriteMembersAsync(world, cohort, otherUsers: 0, ct);
        var (id, fingerprint) = (world.Criteria[0].Id, CriteriaFingerprint.Of(world.Criteria[0].Criteria));
        await using var scope = fixture.Services.CreateAsyncScope();
        var browse = scope.ServiceProvider.GetRequiredService<ICompanyWatchBrowseQuery>();
        (await browse.BrowseAdIdsAsync(id, fingerprint, 1, 20, ct)).Page!.Items.Count.ShouldBe(20);
        var page = await LatencyMeasurementTools.MeasureAsync(
            () => browse.BrowseAdIdsAsync(id, fingerprint, 1, 20, ct).AsTask(), ct);
        var count = await LatencyMeasurementTools.MeasureAsync(
            () => browse.CountActiveAdsAsync(id, fingerprint, CriterionAdMagnitudeDto.Ceiling, ct).AsTask(), ct);
        output.WriteLine($"  One criterion, {cohort.Name}: page p50 {page.P50:F1} p95 {page.P95:F1}, count p50 {count.P50:F1} p95 {count.P95:F1}");
    }

    /// <summary>One request: its own scope, context and resolver, as the API gives each one.</summary>
    private async Task<IReadOnlyList<CompanyWatchCriterionDto>> ReadAsync(World world, CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(world.UserId);
        var resolver = new CriterionMatchingAdSetResolver(
            new MatchProfileBuilder(db, user, world.Taxonomy),
            new PerUserJobAdSearchQuery(
                db,
                SearchTextResolvers.For(scope, scope.ServiceProvider.GetRequiredService<IOccupationSynonymExpander>()),
                scope.ServiceProvider.GetRequiredService<IDateTimeProvider>()),
            scope.ServiceProvider.GetRequiredService<ICompanyWatchBrowseQuery>());
        return await new ListCompanyWatchCriteriaQueryHandler(db, user, resolver)
            .Handle(new ListCompanyWatchCriteriaQuery(), ct);
    }

    /// <summary>The handler's answer against the seeded state: every criterion counted, and graded exactly when it fits.</summary>
    private async Task<string> VerifyAsync(World world, Cohort cohort, CancellationToken ct)
    {
        var rows = (await ReadAsync(world, ct)).ToDictionary(r => r.Id);
        rows.Count.ShouldBe(CompanyWatchCriterion.MaxPerUser);
        var graded = 0;
        for (var k = 0; k < cohort.Slices.Count; k++)
        {
            var row = rows[world.Criteria[k].Id.Value];
            var ads = cohort.Slices[k].Sum(m => m.Ads);
            row.Ads.Magnitude.ShouldBe(Math.Min(ads, CriterionAdMagnitudeDto.Ceiling), $"{cohort.Name}, criterion {k}");
            var fits = ads <= CriterionMatchingAdSetResolver.MaxSetSize;
            row.Matching.Count.HasValue.ShouldBe(fits, $"{cohort.Name}, criterion {k}: {ads} ads");
            graded += fits ? ads : 0;
        }

        return $"({cohort.Slices[0].Count:N0} companies, {cohort.Slices.Average(s => s.Sum(m => m.Ads)):N0} ads each, "
            + $"{graded:N0} graded, {rows.Values.Sum(r => r.Matching.Count ?? 0):N0} matching)";
    }

    private List<IReadOnlyList<Member>> Everyday(IReadOnlyList<Member> advertisers)
    {
        // Disjoint slices, so the graded union is the sum. A draw is kept when its ads are within 2 % of the target.
        var free = advertisers.ToList();
        var slices = new List<IReadOnlyList<Member>>();
        for (var draws = 0; slices.Count < CompanyWatchCriterion.MaxPerUser; draws++)
        {
            draws.ShouldBeLessThan(100_000, "the everyday slice can be drawn from this distribution");
            var slice = _random.GetItems(free.ToArray(), EverydayCompanies * 2).Distinct().Take(EverydayCompanies).ToList();
            if (slice.Count < EverydayCompanies || Math.Abs(slice.Sum(m => m.Ads) - EverydayAds) > EverydayAds * 0.02)
                continue;
            slices.Add(slice);
            free = [.. free.Except(slice)];
        }

        return slices;
    }

    private List<IReadOnlyList<Member>> AtBound(IReadOnlyList<Member> advertisers, int bound) =>
        [.. Enumerable.Range(0, CompanyWatchCriterion.MaxPerUser)
            .Select(_ => (IReadOnlyList<Member>)advertisers.OrderBy(_ => _random.Next()).Take(bound).ToList())];

    private static List<IReadOnlyList<Member>> OldRule(List<IReadOnlyList<Member>> everyday, int bound) =>
        [.. everyday.Select((slice, k) => (IReadOnlyList<Member>)
            [.. slice, .. Enumerable.Range(0, bound - slice.Count).Select(i => new Member(5590000000L + (k * 10_000) + i, 0))])];

    private static List<IReadOnlyList<Member>> FarTail(IReadOnlyList<Member> advertisers)
    {
        // The largest advertisers first, each into the criterion with the most room left.
        var slices = Enumerable.Range(0, CompanyWatchCriterion.MaxPerUser).Select(_ => new List<Member>()).ToArray();
        var room = Enumerable.Repeat(CriterionMatchingAdSetResolver.MaxSetSize, slices.Length).ToArray();
        foreach (var m in advertisers.OrderByDescending(m => m.Ads))
        {
            var k = Array.IndexOf(room, room.Max());
            if (room[k] < m.Ads)
                continue;
            slices[k].Add(m);
            room[k] -= m.Ads;
        }

        room.ShouldAllBe(r => r == 0);
        return [.. slices];
    }

    private async Task WriteMembersAsync(World world, Cohort cohort, int otherUsers, CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            await using (var clear = new NpgsqlCommand(
                "TRUNCATE company_watch_criterion_members, company_watch_criterion_materialisations", connection, transaction))
                await clear.ExecuteNonQueryAsync(ct);

            await using (var copy = await connection.BeginBinaryImportAsync(
                "COPY company_watch_criterion_members (criterion_id, organization_number) FROM STDIN (FORMAT BINARY)", ct))
            {
                foreach (var (criterion, k) in Written(world, cohort.Slices.Count, otherUsers))
                {
                    foreach (var member in cohort.Slices[k % cohort.Slices.Count])
                    {
                        await copy.StartRowAsync(ct);
                        await copy.WriteAsync(criterion.Id.Value, NpgsqlDbType.Uuid, ct);
                        await copy.WriteAsync(member.OrganizationNumber, NpgsqlDbType.Text, ct);
                    }
                }

                await copy.CompleteAsync(ct);
            }

            foreach (var (criterion, k) in Written(world, cohort.Slices.Count, otherUsers))
            {
                await using var state = new NpgsqlCommand(
                    """
                    INSERT INTO company_watch_criterion_materialisations
                        (criterion_id, state, member_count, excluded_personnummer_shaped, materialised_at, criteria_fingerprint)
                    VALUES (@id, @state, @members, 0, now(), @fingerprint)
                    """, connection, transaction);
                state.Parameters.AddWithValue("id", criterion.Id.Value);
                state.Parameters.AddWithValue("state", MaterialisationState.Materialised.ToString());
                state.Parameters.AddWithValue("members", cohort.Slices[k % cohort.Slices.Count].Count);
                state.Parameters.AddWithValue("fingerprint", CriteriaFingerprint.Of(criterion.Criteria).Value);
                await state.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }

        foreach (var table in new[] { "company_watch_criterion_members", "company_watch_criterion_materialisations" })
        {
            await using var vacuum = new NpgsqlCommand($"VACUUM (ANALYZE) {table}", connection) { CommandTimeout = 300 };
            await vacuum.ExecuteNonQueryAsync(ct);
        }
    }

    private static IEnumerable<(CompanyWatchCriterion Criterion, int Slice)> Written(World world, int slices, int otherUsers) =>
        world.Criteria.Take(slices).Concat(world.OthersCriteria.Take(otherUsers)).Select((c, k) => (c, k));

    private async Task SetProfileAsync(World world, bool ceiling, CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new CriterionHitStockSeed.FixedClock(DateTimeOffset.UtcNow);
        var seeker = await db.JobSeekers.SingleAsync(s => s.UserId == world.UserId, ct);
        var regions = world.Tree.Regions;
        seeker.UpdateMatchPreferences(
            MatchPreferences.Create(
                ceiling ? world.Groups : world.Groups.Take(5),
                (ceiling ? regions : regions.Take(2)).Select(r => r.ConceptId),
                ceiling ? null : world.Tree.EmploymentTypes.Take(2).Select(e => e.ConceptId),
                ceiling
                    ? regions.SelectMany(r => r.Municipalities).Select(m => m.ConceptId)
                    : regions.Skip(2).SelectMany(r => r.Municipalities).Take(3).Select(m => m.ConceptId)).Value,
            clock);
        await db.SaveChangesAsync(ct);
    }

    private async Task<World> SeedAsync(CancellationToken ct)
    {
        var scopeFactory = fixture.Services.GetRequiredService<IServiceScopeFactory>();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Test");
        await new TaxonomySnapshotSeeder(scopeFactory, environment, NullLogger<TaxonomySnapshotSeeder>.Instance)
            .StartAsync(ct);
        var taxonomy = new TaxonomyReadModel(scopeFactory);
        var tree = await taxonomy.GetTreeAsync(ct);
        var groups = tree.OccupationFields.SelectMany(f => f.OccupationGroups).Select(g => g.ConceptId).Distinct()
            .Order(StringComparer.Ordinal).ToArray();

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));

        var advertisers = AdvertiserBands
            .SelectMany(b => Enumerable.Range(0, b.Employers).Select(i => (b.Ads * (i + 1) / b.Employers) - (b.Ads * i / b.Employers)))
            .Select((ads, i) => new Member(5520000000L + i, ads))
            .ToList();
        await SeedAdsAsync(db, tree, groups, advertisers, ct);

        var clock = new CriterionHitStockSeed.FixedClock(DateTimeOffset.UtcNow.AddDays(-10));
        var userId = Guid.NewGuid();
        CompanyWatchCriterion Criterion(Guid owner, int k) => CompanyWatchCriterion.Create(
            owner, CompanyWatchCriteriaSpec.Create([(62_010 + k).ToString(System.Globalization.CultureInfo.InvariantCulture)], ["0180"]).Value,
            null, clock).Value;
        var criteria = Enumerable.Range(0, CompanyWatchCriterion.MaxPerUser).Select(k => Criterion(userId, k)).ToList();
        var others = Enumerable.Range(0, OtherUsersCriteria).Select(k => Criterion(Guid.NewGuid(), k)).ToList();
        db.CompanyWatchCriteria.AddRange(criteria.Concat(others));
        db.JobSeekers.Add(JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value);
        await db.SaveChangesAsync(ct);
        return new World(userId, taxonomy, tree, groups, advertisers, criteria, others);
    }

    /// <summary>
    /// The ads in one statement. The Active ones lie at random over the last 72 % of the table, which gives production's
    /// number of pages that hold one, and the length of the text varies so that the pages hold production's 4,6 rows. The
    /// text-search indexes are dropped first: no statement measured here can use them, and filling them takes minutes. The
    /// text is stored PLAIN, because repeated words would otherwise be compressed out of the table. One ad in eight is in the
    /// realistic profile's five occupation groups and every other one near it, so that the profile matches a few per cent.
    /// </summary>
    private async Task SeedAdsAsync(
        AppDbContext db, TaxonomyTreeDto tree, string[] groups, List<Member> advertisers, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX ix_job_ads_search_vector, ix_job_ads_title_lower_trgm, ix_job_ads_description_lower_trgm,
                       ix_job_ads_extracted_lexemes, ix_job_ads_company_name_lower_trgm;
            ALTER TABLE job_ads ALTER COLUMN description SET STORAGE PLAIN;
            """, ct);

        var active = advertisers.SelectMany(m => Enumerable.Repeat((string?)m.OrganizationNumber, m.Ads))
            .Concat(Enumerable.Repeat((string?)null, ActiveAdsWithoutEmployer))
            .ToArray();
        _random.Shuffle(active);

        // The archive belongs mostly to the companies that advertise now, in proportion to how much they do.
        var advertising = active.OfType<string>().ToArray();
        var archived = Enumerable.Range(0, ArchivedAdsOfAdvertisers).Select(i => (string?)advertising[i % advertising.Length])
            .Concat(Enumerable.Range(0, ArchivedAdsWithEmployer - ArchivedAdsOfAdvertisers)
                .Select(i => (string?)new Member(5580000000L + (i % 20_000), 0).OrganizationNumber))
            .Concat(Enumerable.Repeat((string?)null, ArchivedAds - ArchivedAdsWithEmployer))
            .ToArray();
        _random.Shuffle(archived);
        var total = active.Length + ArchivedAds;
        var firstMixed = (int)(total * 0.28);
        var positions = Enumerable.Range(firstMixed, total - firstMixed).ToArray();
        _random.Shuffle(positions);
        var activePositions = positions.Take(active.Length).ToHashSet();
        var (nextActive, nextArchived) = (0, 0);
        var isActive = Enumerable.Range(0, total).Select(activePositions.Contains).ToArray();
        var employers = isActive.Select(a => a ? active[nextActive++] : archived[nextArchived++]).ToArray();
        var municipalities = tree.Regions
            .SelectMany(r => r.Municipalities.Select(m => (Municipality: m.ConceptId, Region: r.ConceptId)))
            .ToArray();
        var employmentTypes = tree.EmploymentTypes.Select(e => e.ConceptId).ToArray();

        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO job_ads (
                id, title, company_name, description, url, source, external_source, external_id, raw_payload, status,
                published_at, expires_at, created_at, remote, organization_number, occupation_group_concept_id,
                region_concept_id, municipality_concept_id, employment_type_concept_id)
            SELECT gen_random_uuid(), 'Systemutvecklare ' || i, 'Foretag ' || (i % 3000) || ' AB',
                   'Beskrivning ' || i || '. ' || repeat('Arbetsuppgifter, kvalifikationer och villkor. ', 20 + (i * 7) % 22),
                   'https://example.com/jobb/' || i, 'Platsbanken', 'Platsbanken', 'cw-list-latency-' || i,
                   jsonb_build_object('id', i), CASE WHEN a.active THEN 'Active' ELSE 'Archived' END,
                   now() - ((@total - i) || ' seconds')::interval, now() + interval '60 days', now() - interval '2 days',
                   false,
                   a.org,
                   (@groups::text[])[1 + CASE WHEN i % 8 = 0 THEN (i / 8) % 5 ELSE (i * 31) % cardinality(@groups) END],
                   (@regions::text[])[1 + (i * 17) % CASE WHEN i % 9 < 4 THEN @nearby ELSE cardinality(@regions) END],
                   (@municipalities::text[])[1 + (i * 17) % CASE WHEN i % 9 < 4 THEN @nearby ELSE cardinality(@regions) END],
                   (@employmentTypes::text[])[1 + i % cardinality(@employmentTypes)]
            FROM (SELECT (n - 1)::int AS i, active, org
                  FROM unnest(@active::boolean[], @orgs::text[]) WITH ORDINALITY AS u(active, org, n)) a
            ORDER BY i;
            """,
            [
                new NpgsqlParameter("total", total),
                new NpgsqlParameter("nearby", tree.Regions.Take(2).Sum(r => r.Municipalities.Count)),
                new NpgsqlParameter("groups", groups),
                new NpgsqlParameter("regions", municipalities.Select(m => m.Region).ToArray()),
                new NpgsqlParameter("municipalities", municipalities.Select(m => m.Municipality).ToArray()),
                new NpgsqlParameter("employmentTypes", employmentTypes),
                new NpgsqlParameter("active", isActive),
                new NpgsqlParameter("orgs", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = employers },
            ],
            ct);
        await db.Database.ExecuteSqlRawAsync(CreateEmployerIndex, ct);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) job_ads;", ct);
    }

    private async Task<string> DescribeTableAsync(CancellationToken ct)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            SELECT count(*), count(*) FILTER (WHERE status = 'Active'),
                   count(DISTINCT organization_number) FILTER (WHERE status = 'Active'),
                   pg_relation_size('job_ads') / 8192,
                   count(DISTINCT (ctid::text::point)[0]) FILTER (WHERE status = 'Active'),
                   current_setting('shared_buffers'), current_setting('work_mem'), current_setting('server_version')
            FROM job_ads
            """, connection);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        (await r.ReadAsync(ct)).ShouldBeTrue();
        return $"job_ads: {r.GetInt64(0):N0} rows, {r.GetInt64(1):N0} Active, {r.GetInt64(2):N0} advertisers, "
            + $"{r.GetInt64(3):N0} pages, {r.GetInt64(4):N0} of them with an Active ad. "
            + $"shared_buffers {r.GetString(5)}, work_mem {r.GetString(6)}, server {r.GetString(7)}.";
    }

    private sealed record Member(string OrganizationNumber, int Ads)
    {
        public Member(long number, int ads)
            : this(number.ToString(System.Globalization.CultureInfo.InvariantCulture), ads)
        {
        }
    }

    private sealed record Cohort(string Name, IReadOnlyList<IReadOnlyList<Member>> Slices);

    private sealed record World(
        Guid UserId, TaxonomyReadModel Taxonomy, TaxonomyTreeDto Tree, string[] Groups, IReadOnlyList<Member> Advertisers,
        IReadOnlyList<CompanyWatchCriterion> Criteria, IReadOnlyList<CompanyWatchCriterion> OthersCriteria);
}

/// <summary>The browse-plan slice on a server with the box's memory settings (<c>deploy/docker-compose.yml</c>).</summary>
public sealed class CriterionListLatencyFixture() : JobAdBrowsePlanFixture(
    new PostgreSqlBuilder("postgres:18")
        .WithCommand("-c", "shared_buffers=640MB", "-c", "work_mem=8MB", "-c", "effective_cache_size=1536MB")
        .WithCreateParameterModifier(p => p.HostConfig!.ShmSize = 256L * 1024 * 1024))
{
    /// <summary>Seeded by the first measurement that runs, and shared by the others.</summary>
    public object? World { get; set; }

    /// <summary>The control's lowest p50 so far, in milliseconds: what the statement costs when nothing disturbs it.</summary>
    public double CalmControl { get; set; } = double.MaxValue;
}
