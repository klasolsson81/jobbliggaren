using System.Data;
using Jobbliggaren.Application.Admin.ServiceObservations;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace Jobbliggaren.Infrastructure.Admin.Services;

/// <summary>
/// The newest completed SCB register run, read from the audit log (#2403). SQL and a scope of its own for the reasons
/// <see cref="SqlImportRunRecords"/> gives. The run's reason token is mapped here, next to the gate that writes it,
/// and never leaves this class.
/// </summary>
internal sealed class SqlCompanyRegisterRunRecords(IServiceScopeFactory scopes) : ICompanyRegisterRunRecords
{
    private const int CommandTimeoutSeconds = 10;

    internal const string Sql = """
        SELECT occurred_at, payload->>'SweepApplied', payload->>'SweepSkipReason'
        FROM audit_log
        WHERE event_type = @eventType
          AND occurred_at >= @notBefore
        ORDER BY occurred_at DESC
        LIMIT 1
        """;

    public async Task<CompanyRegisterRun?> LatestRunAsync(DateTimeOffset notBefore, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);

        await using var command = new NpgsqlCommand(Sql, connection) { CommandTimeout = CommandTimeoutSeconds };
        command.Parameters.AddWithValue("@eventType", NpgsqlDbType.Text, CompanyRegisterSynced.EventTypeName);
        command.Parameters.AddWithValue("@notBefore", NpgsqlDbType.TimestampTz, notBefore.UtcDateTime);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        var completedAt = new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc));
        var sweepApplied = reader.IsDBNull(1) ? null : reader.GetString(1);
        var skipReason = reader.IsDBNull(2) ? null : reader.GetString(2);
        return new CompanyRegisterRun(completedAt, OutcomeOf(sweepApplied, skipReason));
    }

    // An ending this does not know is not guessed at: the read fails, and the sampler shows the row as unknown.
    internal static CompanyRegisterRunOutcome OutcomeOf(string? sweepApplied, string? skipReason) =>
        (sweepApplied, skipReason) switch
        {
            ("true", null) => CompanyRegisterRunOutcome.Complete,
            ("false", { } reason) when reason == ScbSweepGate.SkipSourceStopped(401)
                || reason == ScbSweepGate.SkipSourceStopped(403) => CompanyRegisterRunOutcome.KeyRefused,
            ("false", { } reason) when reason == ScbSweepGate.SkipSourceStopped(429) => CompanyRegisterRunOutcome.RateLimited,
            ("false", ScbSweepGate.SkipTruncatedOrErrored) => CompanyRegisterRunOutcome.Incomplete,
            ("false", ScbSweepGate.SkipFilterExclusions
                or ScbSweepGate.SkipBelowAbsoluteFloor
                or ScbSweepGate.SkipBelowRelativeFloor) => CompanyRegisterRunOutcome.SweepWithheld,
            _ => throw new InvalidDataException("A register run is recorded with an ending this reader does not know."),
        };
}
