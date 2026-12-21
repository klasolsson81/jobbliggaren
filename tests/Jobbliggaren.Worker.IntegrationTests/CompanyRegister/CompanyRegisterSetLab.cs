using System.Globalization;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// Arranges <c>company_register</c> for the set operations' tests (#2403, ADR 0198) <b>through
/// production's own writers</b> (AGENTS.md §5 <c>Tests:</c>): every row is written by
/// <see cref="ScbCompanyRegisterStore.UpsertBatchAsync"/> and marked Deregistered by
/// <see cref="ScbCompanyRegisterStore.DeregisterMissingAsync"/>, member rows by the real
/// <see cref="ICompanyWatchCriterionMaterialiser"/>, a follow by <see cref="CompanyWatch.Follow"/>.
///
/// <para>The state the operations exist for is the one complete runs leave: a first run at
/// <see cref="T0"/> stores the rows of every form, a later run at <see cref="T1"/> fetches only the
/// forms it still fetches and marks the rest Deregistered, so those keep the stamp <see cref="T0"/>.
/// That is the state on the box after the forms 21 and 22 stopped being fetched. The estates' set
/// (organisation numbers in group 1) is the rows of that group a later complete run did not deliver,
/// so their <c>synced_at</c> is an earlier run's (<see cref="SeedEstatesAsync"/>, and
/// <see cref="SeedThreeRunsAsync"/> for both sets on one table).</para>
///
/// <para>Every organisation number here is invented: each ends in a check digit that fails the Luhn
/// sum every issued number passes, so none can be anyone's. Group 1's are given a third digit of 9,
/// which no personnummer has. A set file is written under the system's temporary directory, never
/// under the checkout, which the export would rightly refuse.</para>
/// </summary>
internal sealed class CompanyRegisterSetLab : IDisposable
{
    // A first run's stamp with all six fractional digits in use, so a stamp that lost precision on its
    // way through text would select nothing.
    internal static readonly DateTimeOffset T0 = new DateTimeOffset(2026, 7, 1, 3, 0, 0, TimeSpan.Zero).AddTicks(1_234_560);
    internal static readonly DateTimeOffset T1 = T0.AddDays(7);
    internal static readonly DateTimeOffset T2 = T0.AddDays(14);

    internal const string Sni = "62010";
    internal const string DroppedKommun = "0180";
    internal const string KeptKommun = "1480";

    internal const string DeletedEventType = "System.CompanyRegisterRowsDeleted";

    private readonly WorkerTestFixture _fixture;

    internal CompanyRegisterSetLab(WorkerTestFixture fixture)
    {
        _fixture = fixture;
        Directory = Path.Combine(Path.GetTempPath(), "jbl-company-register-set-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        IsUnderARepositoryMarker(Directory).ShouldBeFalse(
            "The lab's directory must not be under a checkout, or every export would be refused for that.");
    }

    internal string Directory { get; }

    internal string ConnectionString => _fixture.ConnectionString;

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);

    /// <summary>A legal-entity-shaped number (third digit 9) nobody holds, outside group 1, ascending
    /// with <paramref name="serial"/>.</summary>
    internal static string OrgNr(int serial) => Invented("599", serial);

    /// <summary>A number in group 1 (an estate's group) nobody holds, ascending with
    /// <paramref name="serial"/>. Every one sorts before every <see cref="OrgNr"/>.</summary>
    internal static string BeginningWith1(int serial) => Invented("199", serial);

    internal static string[] BeginningWith1s(int first, int count) =>
        [.. Enumerable.Range(first, count).Select(serial => BeginningWith1(serial))];

    private static string Invented(string prefix, int serial)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(serial);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(serial, 999_999);
        var nine = prefix + serial.ToString("D6", CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < nine.Length; i++)
        {
            var product = (nine[i] - '0') * (i % 2 == 0 ? 2 : 1);
            sum += product > 9 ? product - 9 : product;
        }

        var luhn = (10 - (sum % 10)) % 10;
        return nine + (char)('0' + ((luhn + 1) % 10));
    }

    internal static string[] OrgNrs(int first, int count) =>
        [.. Enumerable.Range(first, count).Select(serial => OrgNr(serial))];

    internal string PathFor(string name) => Path.Combine(Directory, name);

    /// <summary>Writes a set file as the export writes it: <see cref="CompanyRegisterSet.Format"/> in
    /// <see cref="CompanyRegisterSet.FileEncoding"/>.</summary>
    internal string WriteSet(string name, IEnumerable<string> organizationNumbers)
    {
        var path = PathFor(name);
        File.WriteAllBytes(path, CompanyRegisterSet.FileEncoding.GetBytes(CompanyRegisterSet.Format([.. organizationNumbers])));
        return path;
    }

    internal async Task ResetAsync(CancellationToken ct)
    {
        await ExecuteAsync("DELETE FROM company_watch_criteria;", ct);
        await ExecuteAsync("TRUNCATE company_register;", ct);
        await ExecuteAsync($"DELETE FROM audit_log WHERE event_type = '{DeletedEventType}';", ct);
    }

    /// <summary>
    /// The state two complete runs leave: <paramref name="dropped"/> rows stored at <see cref="T0"/>
    /// and not fetched since, so Deregistered at that stamp, and <paramref name="kept"/> rows fetched
    /// again at <see cref="T1"/>. The two groups sit in different municipalities so a criterion can
    /// reach one of them only.
    /// </summary>
    internal async Task<TwoRuns> SeedTwoRunsAsync(int dropped, int kept, CancellationToken ct)
    {
        var x = OrgNrs(1, dropped);
        var a = OrgNrs(500_000, kept);

        await SeedFirstRunAsync(x, a, ct);
        await RunAsync(a, KeptKommun, T1, ct);

        return new TwoRuns(x, a);
    }

    /// <summary>The first complete run alone: every row Active at <see cref="T0"/>.</summary>
    internal async Task SeedFirstRunAsync(string[] dropped, string[] kept, CancellationToken ct)
    {
        await UpsertAsync(dropped, DroppedKommun, T0, ct);
        await RunAsync(kept, KeptKommun, T0, ct);
    }

    /// <summary>
    /// The estates' state: a complete run at <see cref="T0"/> stores <paramref name="estates"/> and
    /// <paramref name="redelivered"/> (group 1) and <paramref name="others"/> (not group 1); a complete
    /// run at <see cref="T1"/> delivers only <paramref name="redelivered"/>, so the other two groups are
    /// Deregistered and keep <see cref="T0"/>.
    /// </summary>
    internal async Task SeedEstatesAsync(string[] estates, string[] redelivered, string[] others, CancellationToken ct)
    {
        await UpsertAsync(estates, DroppedKommun, T0, ct);
        await UpsertAsync(others, DroppedKommun, T0, ct);
        await RunAsync(redelivered, KeptKommun, T0, ct);
        await RunAsync(redelivered, KeptKommun, T1, ct);
    }

    /// <summary>
    /// Both sets on one table, as on the box: a complete run at <see cref="T0"/> stores the estates
    /// and every row still delivered; a complete run at <see cref="T1"/> stores the forms 21 and 22 and
    /// every row still delivered, so the estates are Deregistered at <see cref="T0"/>; a complete run
    /// at <see cref="T2"/> no longer fetches the two forms, so their rows are Deregistered at
    /// <see cref="T1"/>.
    /// </summary>
    internal async Task<ThreeRuns> SeedThreeRunsAsync(int forms, int estates, int redelivered, int kept, CancellationToken ct)
    {
        var x = OrgNrs(1, forms);
        var e = BeginningWith1s(1, estates);
        var r = BeginningWith1s(500_000, redelivered);
        var a = OrgNrs(500_000, kept);

        await UpsertAsync(e, DroppedKommun, T0, ct);
        await UpsertAsync(r, KeptKommun, T0, ct);
        await RunAsync(a, KeptKommun, T0, ct);

        await UpsertAsync(x, DroppedKommun, T1, ct);
        await UpsertAsync(r, KeptKommun, T1, ct);
        await RunAsync(a, KeptKommun, T1, ct);

        await UpsertAsync(r, KeptKommun, T2, ct);
        await RunAsync(a, KeptKommun, T2, ct);

        return new ThreeRuns(x, e, r, a);
    }

    /// <summary>One complete run started at <paramref name="startedAt"/>: it upserts what it fetched
    /// and marks every row it did not touch Deregistered.</summary>
    internal async Task RunAsync(string[] fetched, string kommun, DateTimeOffset startedAt, CancellationToken ct)
    {
        await UpsertAsync(fetched, kommun, startedAt, ct);
        await using var scope = _fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScbCompanyRegisterStore>().DeregisterMissingAsync(startedAt, ct);
    }

    internal async Task UpsertAsync(string[] organizationNumbers, string kommun, DateTimeOffset syncedAt, CancellationToken ct)
    {
        await using var scope = _fixture.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScbCompanyRegisterStore>();
        await store.UpsertBatchAsync(
            [.. organizationNumbers.Select((orgNr, i) => new ScbCompanyRegisterEntry
            {
                OrganizationNumber = orgNr,
                Name = "Testbolag " + i.ToString(CultureInfo.InvariantCulture),
                SeatMunicipalityCode = kommun,
                SeatMunicipalityName = null,
                SniCodes = [Sni],
                HasAdvertisingBlock = false,
                ScbStatusRaw = "1",
                Status = CompanyRegisterStatus.Active,
            })],
            syncedAt,
            ct);
    }

    /// <summary>A saved criterion over the dropped rows' municipality, created by the aggregate.</summary>
    internal async Task SeedCriterionOverTheDroppedRowsAsync(CancellationToken ct)
    {
        await using var scope = _fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var spec = CompanyWatchCriteriaSpec.Create([Sni], [DroppedKommun]);
        spec.IsSuccess.ShouldBeTrue();
        var criterion = CompanyWatchCriterion.Create(Guid.NewGuid(), spec.Value, null, new FixedClock(T0));
        criterion.IsSuccess.ShouldBeTrue();
        db.CompanyWatchCriteria.Add(criterion.Value);
        await db.SaveChangesAsync(ct);
    }

    internal async Task MaterialiseAsync(CancellationToken ct)
    {
        await using var scope = _fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ICompanyWatchCriterionMaterialiser>().MaterialiseAsync(ct);
    }

    /// <summary>A user's follow of a company. <c>CompanyWatchFollowExecutor</c> stores a legal-entity
    /// number as it is, which is what <see cref="CompanyWatch.Follow"/> writes here.</summary>
    internal async Task FollowAsync(string orgNr, CancellationToken ct)
    {
        await using var scope = _fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var watch = CompanyWatch.Follow(Guid.NewGuid(), OrganizationNumber.Create(orgNr).Value, new FixedClock(T1)).Value;
        db.CompanyWatches.Add(watch);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The audit row a deletion writes, through the auditor production builds.</summary>
    internal async Task RecordThroughTheSystemAuditorAsync(SystemAuditEvent evt, CancellationToken ct)
    {
        await using var scope = _fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISystemEventAuditor>().RecordAsync(evt, ct);
    }

    internal async Task<IReadOnlyList<RegisterRow>> ReadRegisterAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT organization_number, status, synced_at FROM company_register ORDER BY organization_number;",
            connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<RegisterRow>();
        while (await reader.ReadAsync(ct))
            rows.Add(new RegisterRow(reader.GetString(0), reader.GetString(1), reader.GetFieldValue<DateTimeOffset>(2)));
        return rows;
    }

    internal async Task<IReadOnlyList<AuditRow>> ReadDeletionAuditRowsAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            """
            SELECT event_type, aggregate_type, aggregate_id, correlation_id, user_id, payload::text
            FROM audit_log
            WHERE event_type = @eventType
            ORDER BY occurred_at;
            """,
            connection);
        command.Parameters.AddWithValue("eventType", DeletedEventType);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<AuditRow>();
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new AuditRow(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetGuid(2),
                reader.GetGuid(3),
                reader.IsDBNull(4) ? null : reader.GetGuid(4),
                reader.GetString(5)));
        }

        return rows;
    }

    internal async Task<long> CountWhereOrgNrInAsync(string table, string[] organizationNumbers, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            $"SELECT count(*) FROM {table} WHERE organization_number = ANY(@set);", connection);
        command.Parameters.AddWithValue("set", organizationNumbers);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    internal async Task<DateTime?> LastVacuumAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(
            "SELECT last_vacuum FROM pg_stat_user_tables WHERE schemaname = 'public' AND relname = 'company_register';",
            connection);
        return await command.ExecuteScalarAsync(ct) as DateTime?;
    }

    internal async Task ExecuteAsync(string sql, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    internal async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    internal static bool IsUnderARepositoryMarker(string path)
    {
        for (var directory = Path.GetFullPath(path); directory is not null; directory = Path.GetDirectoryName(directory))
        {
            var marker = Path.Combine(directory, ".git");
            if (System.IO.Directory.Exists(marker) || File.Exists(marker))
                return true;
        }

        return false;
    }

    internal sealed record TwoRuns(string[] Dropped, string[] Kept);

    internal sealed record ThreeRuns(string[] Forms, string[] Estates, string[] Redelivered, string[] Kept);

    internal sealed record RegisterRow(string OrganizationNumber, string Status, DateTimeOffset SyncedAt);

    internal sealed record AuditRow(
        string EventType, string AggregateType, Guid AggregateId, Guid CorrelationId, Guid? UserId, string Payload);

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
