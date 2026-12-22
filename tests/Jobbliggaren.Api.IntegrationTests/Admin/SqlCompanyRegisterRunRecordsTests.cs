using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.Admin.ServiceObservations;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Admin.Services;
using Jobbliggaren.Infrastructure.Auditing;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Admin;

/// <summary>
/// #2403 (ADR 0159) — the newest completed SCB register run, read from a real audit log.
///
/// <para>
/// Every row goes through the REAL <see cref="SystemEventAuditor"/> with the real <see cref="CompanyRegisterSynced"/>,
/// because the reader depends on the key names the serialiser emits, and every reason comes from <see cref="ScbSweepGate"/>,
/// which is what writes it. The session runs under <c>Europe/Berlin</c>, as <see cref="SqlImportRunRecordsTests"/> does.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class SqlCompanyRegisterRunRecordsTests : IAsyncLifetime
{
    // Well before any run of this suite, so a query bounded by the database's now() would find nothing.
    private static readonly DateTimeOffset Now = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowStart = Now - ServiceObservationLimits.CompanyRegisterWindow;

    private readonly SharedPostgresFixture _postgres;
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = default!;

    public SqlCompanyRegisterRunRecordsTests(SharedPostgresFixture postgres) => _postgres = postgres;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = new NpgsqlConnectionStringBuilder(await _postgres.CreateDatabaseAsync())
        {
            Timezone = "Europe/Berlin",
        }.ConnectionString;

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(_connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .UseSnakeCaseNamingConvention()
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _postgres.DropDatabaseAsync(_connectionString);
    }

    private SqlCompanyRegisterRunRecords Sut() => new(_provider.GetRequiredService<IServiceScopeFactory>());

    private async Task RecordAsync(SystemAuditEvent run)
    {
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await new SystemEventAuditor(db, new FixedCorrelation(), NullLogger<SystemEventAuditor>.Instance)
            .RecordAsync(run, Ct);
    }

    private static CompanyRegisterSynced Run(DateTimeOffset completedAt, string? skipReason = null) =>
        new(
            AggregateId: Guid.NewGuid(), OccurredAt: completedAt,
            RowsUpserted: 1000, RowsDeregistered: 0,
            RowsExcludedPersonnummerShaped: 0, RowsExcludedInvalid: 0, RowsExcludedLegalForm: 0,
            RowsExcludedNaturalPersonIdentity: 0, TotalRowsFetched: 1000,
            SweepApplied: skipReason is null, SweepSkipReason: skipReason,
            FailedLegalFormCount: 0, RowsMisrouted: 0,
            StartedAt: completedAt.AddMinutes(-11), CompletedAt: completedAt);

    public static TheoryData<string?, CompanyRegisterRunOutcome> Endings => new()
    {
        { null, CompanyRegisterRunOutcome.Complete },
        { ScbSweepGate.SkipSourceStopped(401), CompanyRegisterRunOutcome.KeyRefused },
        { ScbSweepGate.SkipSourceStopped(403), CompanyRegisterRunOutcome.KeyRefused },
        { ScbSweepGate.SkipSourceStopped(429), CompanyRegisterRunOutcome.RateLimited },
        { ScbSweepGate.SkipTruncatedOrErrored, CompanyRegisterRunOutcome.Incomplete },
        { ScbSweepGate.SkipFilterExclusions, CompanyRegisterRunOutcome.SweepWithheld },
        { ScbSweepGate.SkipBelowAbsoluteFloor, CompanyRegisterRunOutcome.SweepWithheld },
        { ScbSweepGate.SkipBelowRelativeFloor, CompanyRegisterRunOutcome.SweepWithheld },
    };

    [Theory]
    [MemberData(nameof(Endings))]
    public async Task Latest_EveryEndingTheGateWrites_ReadsBackAsItsOutcome(string? skipReason, CompanyRegisterRunOutcome expected)
    {
        await RecordAsync(Run(Now.AddDays(-2), skipReason));

        var run = await Sut().LatestRunAsync(WindowStart, Ct);

        run.ShouldNotBeNull().Outcome.ShouldBe(expected);
        (run.CompletedAt - Now.AddDays(-2)).Duration().ShouldBeLessThan(TimeSpan.FromMilliseconds(1));
        run.CompletedAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    // A reason constant added to the gate without a mapping would leave the card saying "could not be determined".
    [Fact]
    public void Endings_CoverEveryReasonConstantOfTheGate()
    {
        var reasons = typeof(ScbSweepGate).GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        reasons.ShouldNotBeEmpty();
        reasons.ShouldBeSubsetOf(Endings.Select(row => row.Data.Item1!));
    }

    [Fact]
    public async Task Latest_ReturnsTheNewestRun_AndIgnoresANewerEventOfAnotherType()
    {
        await RecordAsync(Run(Now.AddDays(-9), ScbSweepGate.SkipTruncatedOrErrored));
        await RecordAsync(Run(Now.AddDays(-2), ScbSweepGate.SkipSourceStopped(429)));
        await RecordAsync(new JobAdsSynced(
            Guid.NewGuid(), Now.AddMinutes(-3), JobSource.Platsbanken.Value, JobAdsSynced.StreamJobType,
            1, 0, 0, 0, 0, 0, Now.AddMinutes(-4), Now.AddMinutes(-3)));

        var run = await Sut().LatestRunAsync(WindowStart, Ct);

        run.ShouldNotBeNull().Outcome.ShouldBe(CompanyRegisterRunOutcome.RateLimited);
    }

    [Fact]
    public async Task Latest_ARunBeforeTheBound_IsNotReturned()
    {
        await RecordAsync(Run(WindowStart.AddMinutes(-1)));

        (await Sut().LatestRunAsync(WindowStart, Ct)).ShouldBeNull();
        (await Sut().LatestRunAsync(WindowStart.AddMinutes(-2), Ct)).ShouldNotBeNull();
    }

    // Declared unreachable: the gate writes none of these. The reader fails rather than guess, and the row reads as unknown.
    [Theory]
    [InlineData(null, null)]
    [InlineData("true", "truncated-or-errored")]
    [InlineData("false", null)]
    [InlineData("false", "source-stopped-500")]
    [InlineData("false", "something-new")]
    public void OutcomeOf_AnEndingTheGateDoesNotWrite_Fails(string? applied, string? reason) =>
        Should.Throw<InvalidDataException>(() => SqlCompanyRegisterRunRecords.OutcomeOf(applied, reason));

    /// <summary>
    /// The first read after an Api start covers 15 days. The audit log is seeded at the stream import's rate (one row
    /// per ten minutes, 90 days) with the register's own two rows; the plan must reach them through the table's
    /// existing time index and never read a whole partition.
    /// </summary>
    [Fact]
    public async Task Latest_TheFifteenDayRead_UsesTheExistingTimeIndex()
    {
        await RecordAsync(Run(Now.AddDays(-9)));
        await RecordAsync(Run(Now.AddDays(-2)));
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(Ct);
        await using (var seed = new NpgsqlCommand("""
            INSERT INTO audit_log (id, occurred_at, correlation_id, event_type, aggregate_type, aggregate_id, payload)
            SELECT gen_random_uuid(), @now - g * interval '10 minutes', gen_random_uuid(),
                   'System.JobAdsSynced', 'System.JobAdSync', gen_random_uuid(), '{"Source":"Platsbanken"}'
            FROM generate_series(1, 12960) g;
            ANALYZE audit_log;
            """, connection))
        {
            seed.Parameters.AddWithValue("@now", Now.UtcDateTime);
            await seed.ExecuteNonQueryAsync(Ct);
        }

        await using var explain = new NpgsqlCommand("""
            EXPLAIN (ANALYZE, BUFFERS)
            SELECT occurred_at, payload->>'SweepApplied', payload->>'SweepSkipReason'
            FROM audit_log
            WHERE event_type = 'System.CompanyRegisterSynced' AND occurred_at >= @notBefore
            ORDER BY occurred_at DESC
            LIMIT 1
            """, connection);
        explain.Parameters.AddWithValue("@notBefore", WindowStart.UtcDateTime);
        var plan = new List<string>();
        await using (var reader = await explain.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
                plan.Add(reader.GetString(0));
        }

        var text = string.Join('\n', plan);
        TestContext.Current.TestOutputHelper?.WriteLine(text);
        text.ShouldNotContain("Seq Scan on audit_log_");
    }

    private sealed class FixedCorrelation : ICorrelationIdProvider
    {
        public Guid Current { get; } = Guid.NewGuid();
    }
}
