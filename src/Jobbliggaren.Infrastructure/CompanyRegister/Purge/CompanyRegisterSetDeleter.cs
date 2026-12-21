using System.Data.Common;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.Auditing;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// Deletes from <c>company_register</c> the rows a set file names, when they are exactly the stated
/// number and none of them was synced after the stated cutoff (ADR 0198, Amendment 2026-12-15 (2)).
/// The set's kind decides the ground the audit row states. It is the one place the
/// register is hard-deleted from: the sync only ever marks a row Deregistered (ADR 0091 D7).
///
/// <para>The lock, the count, the DELETE, the check of what it affected and the audit row are one
/// transaction, so a deletion without its audit row, or an audit row for a deletion that did not
/// happen, cannot be committed. A run that refuses writes nothing at all.</para>
///
/// <para>It touches <c>company_register</c> and <c>audit_log</c> and nothing else. The member rows
/// derived from the register are left to the materialisation that owns them.</para>
/// </summary>
internal sealed class CompanyRegisterSetDeleter
{
    private readonly string _connectionString;
    private readonly IDateTimeProvider _clock;
    private readonly Func<AppDbContext, CompanyRegisterRowsDeleted, CancellationToken, Task> _recordAudit;
    private readonly Func<DbConnection, DbTransaction, CancellationToken, Task>? _betweenCountAndDelete;

    public CompanyRegisterSetDeleter(string appConnectionString)
        : this(appConnectionString, new DateTimeProvider(), RecordThroughTheSystemAuditorAsync, betweenCountAndDelete: null)
    {
    }

    /// <param name="betweenCountAndDelete">A test's way to break, from inside the transaction, the
    /// invariant the table lock gives: that the DELETE affects what was just counted. Production
    /// passes none.</param>
    internal CompanyRegisterSetDeleter(
        string appConnectionString,
        IDateTimeProvider clock,
        Func<AppDbContext, CompanyRegisterRowsDeleted, CancellationToken, Task> recordAudit,
        Func<DbConnection, DbTransaction, CancellationToken, Task>? betweenCountAndDelete)
    {
        _connectionString = CompanyRegisterSetSql.WritingConnectionString(appConnectionString);
        _clock = clock;
        _recordAudit = recordAudit;
        _betweenCountAndDelete = betweenCountAndDelete;
    }

    public async Task<CompanyRegisterSetOutcome> DeleteAsync(
        CompanyRegisterSetKind kind,
        string path,
        int size,
        int expectedCount,
        DateTimeOffset notSyncedAfter,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(expectedCount, 1);

        var startedAt = _clock.UtcNow;
        var outcome = new CompanyRegisterSetOutcome
        {
            Operation = CompanyRegisterSetOperation.Delete,
            Result = CompanyRegisterSetResult.Refused,
            Kind = kind,
            ExpectedCount = expectedCount,
            NotSyncedAfter = notSyncedAfter,
        };

        var read = CompanyRegisterSet.Read(path, size, kind);
        if (read.Set is not { } set)
            return outcome with { Reason = CompanyRegisterSetRefusal.SetFileMalformed, BadLines = read.BadLines };

        outcome = outcome with { SetSize = set.Count };

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_connectionString)
            .UseSnakeCaseNamingConvention()
            .UseLoggerFactory(NullLoggerFactory.Instance)
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();

        CompanyRegisterRowsDeleted deleted;
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            var npgsqlTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();

            try
            {
                await using var @lock = new NpgsqlCommand(CompanyRegisterSetSql.LockTable, connection, npgsqlTransaction);
                await @lock.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (PostgresException ex) when (ex.SqlState == CompanyRegisterSetSql.LockNotAvailableSqlState)
            {
                return outcome with { Result = CompanyRegisterSetResult.LockNotAvailable };
            }

            long matched;
            long syncedAfterCutoff;
            await using (var count = new NpgsqlCommand(CompanyRegisterSetSql.CountDeletable, connection, npgsqlTransaction))
            {
                count.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
                count.AddSet(set);
                count.AddInstant("cutoff", notSyncedAfter);
                await using var reader = await count.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                matched = reader.GetInt64(0);
                syncedAfterCutoff = reader.GetInt64(1);
            }

            outcome = outcome with { Matched = matched, SyncedAfterCutoff = syncedAfterCutoff };
            if (CompanyRegisterSetGate.RefuseDelete(matched, syncedAfterCutoff, expectedCount) is { } refusal)
                return outcome with { Reason = refusal };

            if (_betweenCountAndDelete is not null)
                await _betweenCountAndDelete(connection, npgsqlTransaction, cancellationToken).ConfigureAwait(false);

            long affected;
            long active;
            long deregistered;
            await using (var delete = new NpgsqlCommand(CompanyRegisterSetSql.DeleteSet, connection, npgsqlTransaction))
            {
                delete.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
                delete.AddSet(set);
                delete.AddStatusActive();
                delete.AddStatusDeregistered();
                delete.AddInstant("cutoff", notSyncedAfter);
                await using var reader = await delete.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                affected = reader.GetInt64(0);
                active = reader.GetInt64(1);
                deregistered = reader.GetInt64(2);
            }

            // Leaving here disposes the transaction uncommitted, which rolls the DELETE back.
            if (CompanyRegisterSetGate.RefuseDeleted(affected, active, deregistered, expectedCount) is { } notAsExpected)
                return outcome with { Reason = notAsExpected };

            var completedAt = _clock.UtcNow;
            deleted = new CompanyRegisterRowsDeleted(
                AggregateId: Guid.NewGuid(),
                OccurredAt: completedAt,
                Ground: kind.Ground(),
                RowsDeleted: (int)affected,
                RowsDeletedActive: (int)active,
                RowsDeletedDeregistered: (int)deregistered,
                ExpectedCount: expectedCount,
                SetSize: set.Count,
                NotSyncedAfter: notSyncedAfter.ToUniversalTime(),
                StartedAt: startedAt,
                CompletedAt: completedAt);

            await _recordAudit(db, deleted, cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        // The deletion is committed. From here nothing may turn it into a failure.
        var vacuumed = await VacuumAsync(connection).ConfigureAwait(false);

        return outcome with
        {
            Result = CompanyRegisterSetResult.Deleted,
            RowsDeleted = deleted.RowsDeleted,
            RowsDeletedActive = deleted.RowsDeletedActive,
            RowsDeletedDeregistered = deleted.RowsDeletedDeregistered,
            Vacuumed = vacuumed,
            RunId = deleted.AggregateId,
            StartedAt = deleted.StartedAt,
            CompletedAt = deleted.CompletedAt,
        };
    }

    /// <summary>
    /// A plain VACUUM, so the deleted rows' space is reclaimable and their content is not left in
    /// dead tuples longer than it has to be. PostgreSQL skips, without an error, a table the role may
    /// not vacuum, so that it ran is read from the table's <c>last_vacuum</c> and never assumed.
    /// </summary>
    private static async Task<bool> VacuumAsync(NpgsqlConnection connection)
    {
        try
        {
            var before = await LastVacuumAsync(connection).ConfigureAwait(false);

            await using (var vacuum = new NpgsqlCommand(CompanyRegisterSetSql.Vacuum, connection))
            {
                vacuum.CommandTimeout = CompanyRegisterSetSql.VacuumCommandTimeoutSeconds;
                await vacuum.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
            }

            var after = await LastVacuumAsync(connection).ConfigureAwait(false);
            return after is not null && (before is null || after > before);
        }
        // The outcome says so, and the next vacuum of the table does the work.
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            return false;
        }
    }

    private static async Task<DateTime?> LastVacuumAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(CompanyRegisterSetSql.LastVacuum, connection);
        command.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
        return await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false) as DateTime?;
    }

    private static Task RecordThroughTheSystemAuditorAsync(
        AppDbContext db, CompanyRegisterRowsDeleted deleted, CancellationToken cancellationToken) =>
        new SystemEventAuditor(db, new RunCorrelation(deleted.AggregateId), NullLogger<SystemEventAuditor>.Instance)
            .RecordAsync(deleted, cancellationToken);

    // The run's one row carries the run id as its correlation id.
    private sealed class RunCorrelation(Guid runId) : ICorrelationIdProvider
    {
        public Guid Current { get; } = runId;
    }
}
