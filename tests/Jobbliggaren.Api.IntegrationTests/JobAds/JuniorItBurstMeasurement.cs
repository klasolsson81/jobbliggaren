using System.Diagnostics;
using System.Threading.RateLimiting;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Migrate;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2297 (security-auditor's M3 on the plan) — one address's whole junior-list bucket arriving at once, against the
/// box's connection ceiling. The bucket (<see cref="RateLimitingOptions.PublicJobAdJuniorIt"/>) admits its permit limit
/// in one instant and queues nothing; the route's bulkhead
/// (<see cref="RateLimitingOptions.PublicJobAdJuniorItBulkhead"/>) lets only its permits through to the handler and
/// refuses the rest at once. Each call let through holds a connection from a pool the API's connection string does not
/// size, so Npgsql's default applies, as on the box.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is timed:</b> for each of <see cref="JuniorLatencyCorpus.CandidateViewsAsync"/>'s views, on a cleared pool,
/// the bucket's permit limit of calls released together, each taking a lease from a bulkhead built by the route's own
/// <see cref="RateLimitingExtensions.RouteBulkheadOptions"/> before it opens its scope, as a request does in the global
/// limiter. Written to the output: calls served, calls the bulkhead refused (the route's 429), refusals by the server
/// (<c>53300</c>), pool timeouts, the most client backends the app role held at once (sampled as the superuser), the
/// time until the last call returned, and the p95 of the served calls.
/// </para>
/// <para>
/// ⚠ <b>OBSERVE-ONLY</b> for the times (ADR 0045), which are a developer machine's, with the box's other clients (the
/// Worker, the API's other routes) not running. Asserted is the server's setting, the pool's size, and the bulkhead's
/// bound, which no machine changes: every call is served or refused by the bulkhead, none by the server or the pool,
/// and the app role never holds more backends than the bulkhead's permits.
/// </para>
/// </remarks>
[Trait("Category", "SmokeTest")]
public sealed class JuniorItBurstMeasurement(JuniorItBurstFixture fixture, ITestOutputHelper output)
    : IClassFixture<JuniorItBurstFixture>
{
    private readonly JuniorItBurstFixture _fixture = fixture;
    private readonly ITestOutputHelper _output = output;

    [Fact]
    public async Task JuniorIt_OneAddressesBurst_AgainstTheBoxsConnectionCeiling()
    {
        var ct = TestContext.Current.CancellationToken;
        (await _fixture.SettingAsync("max_connections", ct)).ShouldBe(
            JuniorItBurstFixture.MaxConnections.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "the server runs at deploy/docker-compose.yml's max_connections");

        JuniorListCorpus corpus;
        await using (var scope = _fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).MaxPoolSize.ShouldBe(
                100, "the app's connection string names no pool size, so Npgsql's default applies, as on the box");
            var seeding = Stopwatch.StartNew();
            corpus = await JuniorLatencyCorpus.SeedJuniorListAsync(
                _fixture.Services, db, withOrganisationNumbers: true, JuniorCorpusShape.R2, ct);
            _output.WriteLine($"Seeded {JuniorCorpusShape.R2.TotalRows:N0} ads in {seeding.Elapsed.TotalSeconds:F0} s.");
        }

        var clock = new MutableFakeDateTimeProvider { UtcNow = DateTimeOffset.UtcNow };
        IReadOnlyList<JuniorItView> views;
        await using (var scope = _fixture.Services.CreateAsyncScope())
            views = await JuniorLatencyCorpus.CandidateViewsAsync(Handler(scope, corpus, clock), ct);

        var options = new RateLimitingOptions();
        var burst = options.PublicJobAdJuniorIt.PermitLimit;
        var permits = options.PublicJobAdJuniorItBulkhead.PermitLimit;
        _output.WriteLine(
            $"{burst} calls at once per view through a bulkhead of {permits}, "
            + $"max_connections {JuniorItBurstFixture.MaxConnections}:");
        var results = new List<BurstResult>();
        foreach (var view in views)
        {
            var result = await BurstAsync(view.Query, burst, options, corpus, clock, ct);
            results.Add(result);
            _output.WriteLine(
                $"{view.Label,-44} served {result.Served,2}  bulkhead 429 {result.Shed,2}  refused {result.Refused,2}  "
                + $"pool timeouts {result.PoolTimeouts,2}  peak app backends {result.PeakBackends,2}  "
                + $"drained in {result.DrainMs,6:F0} ms  p95 {result.ServedP95,6:F1} ms");
        }

        results.SelectMany(r => r.Others).ShouldBeEmpty("a call failed for a reason other than the measured refusals");
        foreach (var result in results)
        {
            (result.Served + result.Shed).ShouldBe(burst, "every call is served or refused by the bulkhead");
            result.Refused.ShouldBe(0, "the server refused a connection behind the bulkhead");
            result.PoolTimeouts.ShouldBe(0, "the pool timed out behind the bulkhead");
            result.PeakBackends.ShouldBeLessThanOrEqualTo(permits, "the app role held more backends than the bulkhead's permits");
        }
    }

    private async Task<BurstResult> BurstAsync(
        GetPublicJuniorItJobAdsQuery query, int calls, RateLimitingOptions options, JuniorListCorpus corpus,
        IDateTimeProvider clock, CancellationToken ct)
    {
        NpgsqlConnection.ClearAllPools();
        await _fixture.WaitForNoAppBackendsAsync(ct);
        using var bulkhead = new ConcurrencyLimiter(
            RateLimitingExtensions.RouteBulkheadOptions(options.PublicJobAdJuniorItBulkhead));

        using var sampling = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var samplingOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var peak = _fixture.SamplePeakAppBackendsAsync(samplingOpen, sampling.Token);
        await samplingOpen.Task.WaitAsync(ct);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drain = new Stopwatch();
        var outcomes = Enumerable.Range(0, calls).Select(_ => Task.Run(async () =>
        {
            await release.Task;
            var call = Stopwatch.StartNew();
            using var lease = bulkhead.AttemptAcquire();
            if (!lease.IsAcquired)
                return Outcome.Shed();
            try
            {
                await using var scope = _fixture.Services.CreateAsyncScope();
                await Handler(scope, corpus, clock).Handle(query, ct);
                return Outcome.Served(call.Elapsed.TotalMilliseconds);
            }
            catch (Exception failure) when (!ct.IsCancellationRequested)
            {
                return Outcome.Failed(failure);
            }
        }, ct)).ToArray();

        drain.Start();
        release.SetResult();
        var results = await Task.WhenAll(outcomes);
        drain.Stop();
        await sampling.CancelAsync();

        var served = results.Where(r => r.Kind == OutcomeKind.Served).Select(r => r.Milliseconds).ToList();
        return new BurstResult(
            served.Count,
            results.Count(r => r.Kind == OutcomeKind.Shed),
            results.Count(r => r.Kind == OutcomeKind.Refused),
            results.Count(r => r.Kind == OutcomeKind.PoolTimeout),
            [.. results.Where(r => r.Kind == OutcomeKind.Other).Select(r => r.Description!)],
            await peak,
            drain.Elapsed.TotalMilliseconds,
            served.Count == 0 ? double.NaN : JuniorLatencyCorpus.P95(served));
    }

    // One scope per call, as one request has: its own context and resolver, the host's singletons for the rest.
    private static GetPublicJuniorItJobAdsQueryHandler Handler(
        AsyncServiceScope scope, JuniorListCorpus corpus, IDateTimeProvider clock)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return new GetPublicJuniorItJobAdsQueryHandler(
            new JuniorItJobAdQuery(db, SearchTextResolvers.ForJuniorList(db, corpus.Catalog, corpus.Taxonomy)),
            corpus.Taxonomy,
            corpus.Catalog,
            clock);
    }

    private sealed record BurstResult(
        int Served, int Shed, int Refused, int PoolTimeouts, IReadOnlyList<string> Others, int PeakBackends,
        double DrainMs, double ServedP95);

    private enum OutcomeKind
    {
        Served,
        Shed,
        Refused,
        PoolTimeout,
        Other,
    }

    private sealed record Outcome(OutcomeKind Kind, double Milliseconds, string? Description)
    {
        public static Outcome Served(double milliseconds) => new(OutcomeKind.Served, milliseconds, null);

        public static Outcome Shed() => new(OutcomeKind.Shed, 0, null);

        // 53300 is too_many_connections, the server's refusal; Npgsql reports an exhausted pool as a timeout inside an
        // NpgsqlException. Either can arrive wrapped, so the chain is walked.
        public static Outcome Failed(Exception failure)
        {
            for (var e = failure; e is not null; e = e.InnerException)
            {
                if (e is PostgresException { SqlState: PostgresErrorCodes.TooManyConnections })
                    return new(OutcomeKind.Refused, 0, null);
                if (e is NpgsqlException { InnerException: TimeoutException })
                    return new(OutcomeKind.PoolTimeout, 0, null);
            }

            return new(OutcomeKind.Other, 0, failure.GetType().FullName);
        }
    }
}

/// <summary>
/// <see cref="JobAdBrowsePlanFixture"/>'s slice on a server of its own at the box's <c>max_connections</c>, with the
/// superuser reads <see cref="JuniorItBurstMeasurement"/> takes of the server's own views.
/// </summary>
public sealed class JuniorItBurstFixture()
    : JobAdBrowsePlanFixture(new PostgreSqlBuilder("postgres:18").WithCommand("-c", $"max_connections={MaxConnections}"))
{
    /// <summary><c>deploy/docker-compose.yml</c>'s <c>max_connections</c> for the postgres service.</summary>
    public const int MaxConnections = 60;

    private const string AppBackends =
        "SELECT count(*)::int FROM pg_stat_activity WHERE usename = @role AND backend_type = 'client backend';";

    public async Task<string> SettingAsync(string name, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(SuperuserConnectionString);
        await connection.OpenAsync(ct);
        await using var show = new NpgsqlCommand("SELECT current_setting(@name);", connection);
        show.Parameters.AddWithValue("name", name);
        return (string)(await show.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Waits until the backends of a cleared pool have left, so a burst starts from none.</summary>
    public async Task WaitForNoAppBackendsAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(SuperuserConnectionString);
        await connection.OpenAsync(ct);
        await using var count = AppBackendsCommand(connection);
        var waited = Stopwatch.StartNew();
        while ((int)(await count.ExecuteScalarAsync(ct))! > 0)
        {
            waited.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30), "a cleared pool's backends never left");
            await Task.Delay(50, ct);
        }
    }

    /// <summary>
    /// The most client backends the app role holds at once until <paramref name="stop"/>, read in a loop on a connection
    /// of the superuser's, which <paramref name="open"/> says is open. It holds one of the server's connections.
    /// </summary>
    public async Task<int> SamplePeakAppBackendsAsync(TaskCompletionSource open, CancellationToken stop)
    {
        await using var connection = new NpgsqlConnection(SuperuserConnectionString);
        await connection.OpenAsync(CancellationToken.None);
        await using var count = AppBackendsCommand(connection);
        open.SetResult();
        var peak = 0;
        while (!stop.IsCancellationRequested)
            peak = Math.Max(peak, (int)(await count.ExecuteScalarAsync(CancellationToken.None))!);
        return peak;
    }

    private static NpgsqlCommand AppBackendsCommand(NpgsqlConnection connection)
    {
        var command = new NpgsqlCommand(AppBackends, connection);
        command.Parameters.AddWithValue("role", Roles.App);
        return command;
    }
}
