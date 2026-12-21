using Npgsql;
using NpgsqlTypes;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// The statements of the set operations and the connections they run on (ADR 0198). The set is
/// always one bound array parameter and never part of a statement's text, and no connection has
/// error detail on: with it, a database error quotes the row it failed on.
/// </summary>
internal static class CompanyRegisterSetSql
{
    internal const string ReadOnlySession = "-c default_transaction_read_only=on";

    internal const int CommandTimeoutSeconds = 120;
    internal const int VacuumCommandTimeoutSeconds = 600;

    /// <summary>PostgreSQL's <c>lock_not_available</c>: what NOWAIT raises when the table is held.</summary>
    internal const string LockNotAvailableSqlState = "55P03";

    internal const string CountAtStamp = """
        SELECT count(*), count(*) FILTER (WHERE status = @active)
        FROM public.company_register
        WHERE synced_at = @stamp;
        """;

    internal const string SelectAtStamp = """
        SELECT organization_number
        FROM public.company_register
        WHERE synced_at = @stamp;
        """;

    // The group number is part of the statement's text: CompanyRegisterSetKindRules.EstateGroupNumber.
    internal const string CountBeginningWith1NotSyncedAfter = """
        SELECT count(*),
               count(*) FILTER (WHERE status = @active),
               (SELECT max(synced_at) FROM public.company_register)
        FROM public.company_register
        WHERE organization_number LIKE '1%' AND synced_at <= @cutoff;
        """;

    internal const string SelectBeginningWith1NotSyncedAfter = """
        SELECT organization_number
        FROM public.company_register
        WHERE organization_number LIKE '1%' AND synced_at <= @cutoff;
        """;

    internal const string CountBeginningWith1OutsideSet = """
        SELECT count(*)
        FROM public.company_register
        WHERE organization_number LIKE '1%' AND NOT (organization_number = ANY(@set));
        """;

    internal const string MeasureSet = """
        SELECT count(*),
               count(*) FILTER (WHERE status = @active),
               count(*) FILTER (WHERE status = @deregistered),
               count(*) FILTER (WHERE synced_at > @cutoff)
        FROM public.company_register
        WHERE organization_number = ANY(@set);
        """;

    internal const string LatestSyncedAt = "SELECT max(synced_at) FROM public.company_register;";

    internal const string CountMemberRows = """
        SELECT count(*)
        FROM public.company_watch_criterion_members
        WHERE organization_number = ANY(@set);
        """;

    // Conflicts with every writer and with a second holder of itself, and lets readers through.
    // NOWAIT: a held table ends the run at once instead of queueing a deletion behind a sync.
    internal const string LockTable =
        "LOCK TABLE public.company_register IN SHARE ROW EXCLUSIVE MODE NOWAIT;";

    internal const string CountDeletable = """
        SELECT count(*) FILTER (WHERE synced_at <= @cutoff),
               count(*) FILTER (WHERE synced_at > @cutoff)
        FROM public.company_register
        WHERE organization_number = ANY(@set);
        """;

    internal const string DeleteSet = """
        WITH deleted AS (
            DELETE FROM public.company_register
            WHERE organization_number = ANY(@set) AND synced_at <= @cutoff
            RETURNING status
        )
        SELECT count(*),
               count(*) FILTER (WHERE status = @active),
               count(*) FILTER (WHERE status = @deregistered)
        FROM deleted;
        """;

    internal const string LastVacuum = """
        SELECT last_vacuum
        FROM pg_stat_user_tables
        WHERE schemaname = 'public' AND relname = 'company_register';
        """;

    // Plain, never FULL: FULL rewrites the table under an exclusive lock.
    internal const string Vacuum = "VACUUM public.company_register;";

    internal static string ReadOnlyConnectionString(string appConnectionString)
    {
        var builder = Refusing(appConnectionString);
        builder.Options = ReadOnlySession;
        return builder.ConnectionString;
    }

    internal static string WritingConnectionString(string appConnectionString) =>
        Refusing(appConnectionString).ConnectionString;

    private static NpgsqlConnectionStringBuilder Refusing(string appConnectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(appConnectionString);
        if (!string.IsNullOrEmpty(builder.Options))
            throw new InvalidOperationException("The connection string already carries session options.");

        if (builder.IncludeErrorDetail)
            throw new InvalidOperationException("The connection string enables error detail.");

        // Not pooled: the connection is closed when its one operation is done.
        builder.Pooling = false;
        builder.ApplicationName = "jbl-company-register-set";
        // Npgsql otherwise tries GSS encryption first, and on an image without the Kerberos library
        // the runtime prints that it could not load it, on stderr and outside every logger.
        builder.GssEncryptionMode = GssEncryptionMode.Disable;
        return builder;
    }

    internal static void AddSet(this NpgsqlCommand command, CompanyRegisterSet set) =>
        command.Parameters.Add(new NpgsqlParameter("set", NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = set.OrganizationNumbers,
        });

    internal static void AddStatusActive(this NpgsqlCommand command) =>
        command.Parameters.AddWithValue("active", nameof(CompanyRegisterStatus.Active));

    internal static void AddStatusDeregistered(this NpgsqlCommand command) =>
        command.Parameters.AddWithValue("deregistered", nameof(CompanyRegisterStatus.Deregistered));

    internal static void AddInstant(this NpgsqlCommand command, string name, DateTimeOffset? value) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.TimestampTz)
        {
            Value = value is { } instant ? instant.UtcDateTime : DBNull.Value,
        });
}
