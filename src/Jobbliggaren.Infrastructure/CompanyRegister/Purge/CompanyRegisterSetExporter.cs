using System.Data;
using Npgsql;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// Writes a set file for stored rows of <c>company_register</c> that the sync no longer delivers
/// (ADR 0198, Amendment 2026-12-15 (2)). There are two selections, one per kind of set. It reads
/// through a session whose transactions start read-only, and it deletes nothing.
///
/// <para>The file is written under a temporary name beside its final one, read back through the
/// reader the deletion uses, and renamed only when what was read back is the selection. A final
/// file that already exists is never replaced.</para>
/// </summary>
internal sealed class CompanyRegisterSetExporter(string appConnectionString)
{
    internal const string TemporarySuffix = ".partial";

    private readonly string _connectionString = CompanyRegisterSetSql.ReadOnlyConnectionString(appConnectionString);

    /// <summary>
    /// The rows of legal forms 21 and 22: the rows that still carry <paramref name="stamp"/>, the
    /// <c>synced_at</c> of the last run that fetched the two forms, after a complete run that left
    /// them out.
    /// </summary>
    public Task<CompanyRegisterSetOutcome> ExportStampedAsync(
        DateTimeOffset stamp, int expectedCount, string path, CancellationToken cancellationToken) =>
        ExportAsync(
            CompanyRegisterSetKind.LegalForms21And22,
            new CompanyRegisterSetOutcome
            {
                Operation = CompanyRegisterSetOperation.Export,
                Result = CompanyRegisterSetResult.Refused,
                Kind = CompanyRegisterSetKind.LegalForms21And22,
                ExpectedCount = expectedCount,
                Stamp = stamp,
            },
            CompanyRegisterSetSql.CountAtStamp,
            CompanyRegisterSetSql.SelectAtStamp,
            instantName: "stamp",
            stamp,
            expectedCount,
            path,
            cancellationToken);

    /// <summary>
    /// The rows whose organisation number begins with 1 and whose <c>synced_at</c> is not later than
    /// <paramref name="notSyncedAfter"/>. It refuses unless a run later than that cutoff exists,
    /// since only then are these the rows no later run delivered.
    /// </summary>
    public Task<CompanyRegisterSetOutcome> ExportBeginningWith1Async(
        DateTimeOffset notSyncedAfter, int expectedCount, string path, CancellationToken cancellationToken) =>
        ExportAsync(
            CompanyRegisterSetKind.OrgNrBeginningWith1,
            new CompanyRegisterSetOutcome
            {
                Operation = CompanyRegisterSetOperation.Export,
                Result = CompanyRegisterSetResult.Refused,
                Kind = CompanyRegisterSetKind.OrgNrBeginningWith1,
                ExpectedCount = expectedCount,
                NotSyncedAfter = notSyncedAfter,
            },
            CompanyRegisterSetSql.CountBeginningWith1NotSyncedAfter,
            CompanyRegisterSetSql.SelectBeginningWith1NotSyncedAfter,
            instantName: "cutoff",
            notSyncedAfter,
            expectedCount,
            path,
            cancellationToken);

    private async Task<CompanyRegisterSetOutcome> ExportAsync(
        CompanyRegisterSetKind kind,
        CompanyRegisterSetOutcome outcome,
        string countSql,
        string selectSql,
        string instantName,
        DateTimeOffset instant,
        int expectedCount,
        string path,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(expectedCount, 1);

        var finalPath = Path.GetFullPath(path);
        var temporaryPath = finalPath + TemporarySuffix;
        if (IsInsideARepository(finalPath))
            return outcome with { Reason = CompanyRegisterSetRefusal.SetPathInsideARepository };

        if (File.Exists(finalPath) || File.Exists(temporaryPath))
            return outcome with { Reason = CompanyRegisterSetRefusal.SetFileExists };

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // One snapshot for the count and the selection.
        await using var transaction = await connection
            .BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken)
            .ConfigureAwait(false);

        long selected;
        long selectedActive;
        await using (var count = new NpgsqlCommand(countSql, connection, transaction))
        {
            count.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
            count.AddStatusActive();
            count.AddInstant(instantName, instant);
            await using var reader = await count.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            selected = reader.GetInt64(0);
            selectedActive = reader.GetInt64(1);

            if (kind == CompanyRegisterSetKind.OrgNrBeginningWith1)
            {
                DateTimeOffset? latestSyncedAt = await reader.IsDBNullAsync(2, cancellationToken).ConfigureAwait(false)
                    ? null
                    : new DateTimeOffset(reader.GetDateTime(2), TimeSpan.Zero);
                outcome = outcome with { LatestSyncedAt = latestSyncedAt };

                if (CompanyRegisterSetGate.RefuseExportCutoff(instant, latestSyncedAt) is { } cutoffRefusal)
                    return outcome with { Reason = cutoffRefusal };
            }
        }

        outcome = outcome with { Selected = selected, SelectedActive = selectedActive };
        if (CompanyRegisterSetGate.RefuseExport(selected, selectedActive, expectedCount) is { } refusal)
            return outcome with { Reason = refusal };

        var selection = new List<string>(expectedCount);
        await using (var select = new NpgsqlCommand(selectSql, connection, transaction))
        {
            select.CommandTimeout = CompanyRegisterSetSql.CommandTimeoutSeconds;
            select.AddInstant(instantName, instant);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                selection.Add(reader.GetString(0));
        }

        var text = CompanyRegisterSet.Format(selection);
        try
        {
            await WriteNewAsync(temporaryPath, text, cancellationToken).ConfigureAwait(false);

            var written = CompanyRegisterSet.Read(temporaryPath, expectedCount, kind);
            if (written.Set is null)
            {
                return outcome with
                {
                    Reason = CompanyRegisterSetRefusal.SetFileMalformed,
                    BadLines = written.BadLines,
                };
            }

            if (CompanyRegisterSet.Format(written.Set.OrganizationNumbers) != text)
                return outcome with { Reason = CompanyRegisterSetRefusal.WrittenFileDiffersFromSelection };

            File.Move(temporaryPath, finalPath, overwrite: false);
            return outcome with { Result = CompanyRegisterSetResult.Exported, SetSize = written.Set.Count };
        }
        finally
        {
            // A no-op after the rename; on every other way out the temporary file does not stay.
            File.Delete(temporaryPath);
        }
    }

    private static async Task WriteNewAsync(string path, string text, CancellationToken cancellationToken)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        // On Windows the file's access is its directory's, which the procedure sets before the run.
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        await using var stream = new FileStream(path, options);
        await stream.WriteAsync(CompanyRegisterSet.FileEncoding.GetBytes(text), cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    // A set file is handled as personal data and the repository is public: a path under a checkout
    // is one `git add` from being published.
    private static bool IsInsideARepository(string fullPath)
    {
        for (var directory = Path.GetDirectoryName(fullPath);
            directory is not null;
            directory = Path.GetDirectoryName(directory))
        {
            var marker = Path.Combine(directory, ".git");
            if (Directory.Exists(marker) || File.Exists(marker))
                return true;
        }

        return false;
    }
}
