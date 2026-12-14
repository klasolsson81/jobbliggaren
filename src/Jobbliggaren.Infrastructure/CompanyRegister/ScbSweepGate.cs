using Jobbliggaren.Application.CompanyRegister.Abstractions;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// #560 (ADR 0091) — the deregister-sweep safety gate, extracted as a PURE decision so the "never
/// falsely deregister" invariant is unit-testable without a DB (parity the JobTech snapshot
/// floor-guard). The sweep marks companies absent from a fresh extract as Deregistered; it may run
/// ONLY when the extract completed cleanly AND cleared both floors, so a partial run (SCB 503 mid-run,
/// an un-sliceable partition, a cancelled job) can never flip the untouched majority.
///
/// <para>
/// The floors measure rows PERSISTED, never rows fetched. The sweep's predicate is
/// <c>synced_at &lt; runStartedAt</c>, and only an upsert moves <c>synced_at</c> — so the number that
/// says how much of the register this run vouched for is the upsert count. A fetched count is taken
/// before <see cref="ScbLegalEntityFilter"/>: a run whose every row the filter drops fetches the whole
/// register, persists nothing, and would clear a fetched-rows floor on its way to deregistering all of it.
/// </para>
/// </summary>
internal static class ScbSweepGate
{
    /// <summary>
    /// Decides whether the deregister sweep may run. <paramref name="rowsUpserted"/> is this run's
    /// persisted row count; <paramref name="maxObservedUpserted"/> is the largest prior-run persisted
    /// count (null on the first run — only the absolute floor then applies).
    /// </summary>
    public static (bool Apply, string? SkipReason) Decide(
        ScbSyncOutcome outcome, int rowsUpserted, ScbRegisterOptions options, int? maxObservedUpserted)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(options);

        if (outcome.TruncatedOrErrored)
            return (false, "truncated-or-errored");

        if (rowsUpserted < options.FloorAbsolute)
            return (false, "below-absolute-floor");

        if (maxObservedUpserted is { } prior && rowsUpserted < prior * options.FloorRelativeRatio)
            return (false, "below-relative-floor");

        return (true, null);
    }
}
