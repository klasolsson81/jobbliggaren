using System.Data;
using Npgsql;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// Counts what a set file reaches in <c>company_register</c> and in the member table derived from it
/// (ADR 0198, Amendment 2026-12-15 (2)). It reads through a session whose transactions start
/// read-only, takes no lock and writes nothing, so it can be run before a deletion, to state what
/// the deletion would do, and after one, to show that nothing of the set is left.
/// </summary>
internal sealed class CompanyRegisterSetMeasurer(string appConnectionString)
{
    private readonly string _connectionString = CompanyRegisterSetSql.ReadOnlyConnectionString(appConnectionString);

    /// <param name="notSyncedAfter">The cutoff a deletion would be given. When stated, the rows of
    /// the set synced after it are counted: a deletion refuses if there is one.</param>
    public async Task<CompanyRegisterSetOutcome> MeasureAsync(
        CompanyRegisterSetKind kind,
        string path,
        int size,
        DateTimeOffset? notSyncedAfter,
        CancellationToken cancellationToken)
    {
        var outcome = new CompanyRegisterSetOutcome
        {
            Operation = CompanyRegisterSetOperation.Measure,
            Result = CompanyRegisterSetResult.Refused,
            Kind = kind,
            NotSyncedAfter = notSyncedAfter,
        };

        var read = CompanyRegisterSet.Read(path, size, kind);
        if (read.Set is not { } set)
            return outcome with { Reason = CompanyRegisterSetRefusal.SetFileMalformed, BadLines = read.BadLines };

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // One snapshot for every count.
        await using var transaction = await connection
            .BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken)
            .ConfigureAwait(false);

        outcome = outcome with { SetSize = set.Count };
        await using (var measure = new NpgsqlCommand(CompanyRegisterSetSql.MeasureSet, connection, transaction))
        {
            measure.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
            measure.AddSet(set);
            measure.AddStatusActive();
            measure.AddStatusDeregistered();
            measure.AddInstant("cutoff", notSyncedAfter);
            await using var reader = await measure.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            outcome = outcome with
            {
                Matched = reader.GetInt64(0),
                MatchedActive = reader.GetInt64(1),
                MatchedDeregistered = reader.GetInt64(2),
                SyncedAfterCutoff = notSyncedAfter is null ? null : reader.GetInt64(3),
            };
        }

        await using (var latest = new NpgsqlCommand(CompanyRegisterSetSql.LatestSyncedAt, connection, transaction))
        {
            latest.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
            if (await latest.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is DateTime latestSyncedAt)
            {
                outcome = outcome with { LatestSyncedAt = new DateTimeOffset(latestSyncedAt, TimeSpan.Zero) };
            }
        }

        outcome = outcome with
        {
            MemberRows = await CountAsync(
                CompanyRegisterSetSql.CountMemberRows, set, connection, transaction, cancellationToken)
                .ConfigureAwait(false),
        };

        if (kind == CompanyRegisterSetKind.OrgNrBeginningWith1)
        {
            outcome = outcome with
            {
                BeginningWith1OutsideSet = await CountAsync(
                    CompanyRegisterSetSql.CountBeginningWith1OutsideSet, set, connection, transaction, cancellationToken)
                    .ConfigureAwait(false),
            };
        }

        return outcome with { Result = CompanyRegisterSetResult.Measured };
    }

    private static async Task<long> CountAsync(
        string sql,
        CompanyRegisterSet set,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
        command.AddSet(set);
        return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }
}
