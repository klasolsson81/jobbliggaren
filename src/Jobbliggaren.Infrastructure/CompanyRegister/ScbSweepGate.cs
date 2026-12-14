using System.Globalization;
using Jobbliggaren.Application.CompanyRegister.Abstractions;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// The deregister-sweep safety gate (ADR 0091 D7), a PURE decision so the "never falsely deregister"
/// invariant is unit-testable without a DB. The sweep marks companies absent from a fresh extract as
/// Deregistered; it may run ONLY when every check below passes.
///
/// <para>
/// The floors measure rows PERSISTED, never rows fetched. The sweep's predicate is
/// <c>synced_at &lt; runStartedAt</c>, and only an upsert moves <c>synced_at</c>, so the number that
/// says how much of the register this run vouched for is the upsert count (#2406).
/// </para>
///
/// <para>
/// The floors alone do not stop a run in which the ingest filter drops PART of the rows: such a run
/// can still persist more than the absolute floor, and where the baseline window holds no earlier run
/// nothing else compares it. The dropped rows' earlier records would then be deregistered. So the
/// gate also takes the filter's own exclusion count and skips the sweep above
/// <see cref="MaxFilterExclusions"/> (#2403).
/// </para>
/// </summary>
internal static class ScbSweepGate
{
    /// <summary>
    /// The most rows the ingest filter may drop in a run that still sweeps. A reviewed constant, not
    /// an option: an invariant that guards against false deregistration is not a dial. The value is
    /// recorded, with the measured run it was set from, in the swap's ADR.
    /// </summary>
    internal const int MaxFilterExclusions = 0;

    public const string SkipTruncatedOrErrored = "truncated-or-errored";
    public const string SkipFilterExclusions = "filter-exclusions-above-threshold";
    public const string SkipBelowAbsoluteFloor = "below-absolute-floor";
    public const string SkipBelowRelativeFloor = "below-relative-floor";

    /// <summary>The skip reason for a run SCB stopped with <paramref name="statusCode"/> (401, 403 or
    /// 429). Its own value, so that an expired key is visible in the audit row and not folded into
    /// <see cref="SkipTruncatedOrErrored"/>.</summary>
    public static string SkipSourceStopped(int statusCode) =>
        "source-stopped-" + statusCode.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Decides whether the deregister sweep may run. <paramref name="rowsUpserted"/> is this run's
    /// persisted row count; <paramref name="rowsExcludedByFilter"/> is every row the ingest filter
    /// dropped this run, whatever the cause; <paramref name="maxObservedUpserted"/> is the largest
    /// prior-run persisted count (null when the window holds no run, and only the absolute floor then
    /// applies).
    /// </summary>
    public static (bool Apply, string? SkipReason) Decide(
        ScbSyncOutcome outcome, int rowsUpserted, int rowsExcludedByFilter, ScbRegisterOptions options,
        int? maxObservedUpserted)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(options);

        if (outcome.StoppedByStatusCode is { } statusCode)
            return (false, SkipSourceStopped(statusCode));

        if (outcome.TruncatedOrErrored)
            return (false, SkipTruncatedOrErrored);

        if (rowsExcludedByFilter > MaxFilterExclusions)
            return (false, SkipFilterExclusions);

        if (rowsUpserted < options.FloorAbsolute)
            return (false, SkipBelowAbsoluteFloor);

        if (maxObservedUpserted is { } prior && rowsUpserted < prior * options.FloorRelativeRatio)
            return (false, SkipBelowRelativeFloor);

        return (true, null);
    }
}
