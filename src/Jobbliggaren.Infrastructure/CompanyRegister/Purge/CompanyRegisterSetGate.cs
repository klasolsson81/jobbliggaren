namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

/// <summary>
/// The conditions of the set operations, as pure decisions over measured counts (ADR 0198). Each
/// returns the reason to refuse, or null to go on.
/// </summary>
internal static class CompanyRegisterSetGate
{
    /// <summary>An export writes the set only when the rows it selected are exactly the expected
    /// number and none of them is Active: an Active row is one the last complete run saw, or one
    /// its sweep has not reached, and neither is a row to delete.</summary>
    internal static string? RefuseExport(long selected, long selectedActive, int expectedCount)
    {
        if (selected != expectedCount)
            return CompanyRegisterSetRefusal.CountDiffersFromExpected;

        return selectedActive != 0 ? CompanyRegisterSetRefusal.ActiveRowsInSelection : null;
    }

    /// <summary>An export by cutoff needs a run after the cutoff: only then does "not synced after
    /// the cutoff" mean "no later run delivered the row". A cutoff at or past the table's latest
    /// stamp would select every row of the group.</summary>
    internal static string? RefuseExportCutoff(DateTimeOffset notSyncedAfter, DateTimeOffset? latestSyncedAt) =>
        latestSyncedAt is { } latest && notSyncedAfter < latest
            ? null
            : CompanyRegisterSetRefusal.CutoffNotBeforeLatestSync;

    /// <summary>A deletion goes on only when no row of the set was synced after the cutoff, which
    /// would be a row a later run fetched again, and the rows it would delete are exactly the
    /// expected number.</summary>
    internal static string? RefuseDelete(long matched, long syncedAfterCutoff, int expectedCount)
    {
        if (syncedAfterCutoff != 0)
            return CompanyRegisterSetRefusal.RowsSyncedAfterCutoff;

        return matched != expectedCount ? CompanyRegisterSetRefusal.CountDiffersFromExpected : null;
    }

    /// <summary>What the DELETE reported must be the expected number, and its two statuses must add
    /// up to it. Under the table lock this cannot differ from <see cref="RefuseDelete"/>'s count; it
    /// is checked because the transaction is rolled back if it ever does.</summary>
    internal static string? RefuseDeleted(long affected, long active, long deregistered, int expectedCount) =>
        affected != expectedCount || active + deregistered != affected
            ? CompanyRegisterSetRefusal.AffectedDiffersFromExpected
            : null;
}
