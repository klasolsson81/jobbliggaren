using System.Text.Json.Serialization;

namespace Jobbliggaren.Application.Admin.ServiceObservations;

/// <summary>
/// What the Worker process has shown of itself (#1982, ADR 0159). Not "running" and not "working": a Hangfire
/// server writes a heartbeat from its own timer, so the heartbeat is evidence of a live process and of nothing
/// the process does.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkerProcessState>))]
public enum WorkerProcessState
{
    /// <summary>The newest sign of life is at most <see cref="ServiceObservationLimits.WorkerAliveWithin"/> old.</summary>
    Alive,

    /// <summary>A server record exists and its newest heartbeat is older than that.</summary>
    Silent,

    /// <summary>No server record, and no sign of life inside the window, once the sampler has read the storage successfully for as long.</summary>
    NoServer,

    /// <summary>The source could not be read or is too old to judge.</summary>
    Unknown,
}

/// <summary>Whether the volatile Redis (sign-in challenges, OAuth state, registration claims) answers its health check.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VolatileStoreState>))]
public enum VolatileStoreState
{
    Reachable,
    Unreachable,
    Unknown,
}

/// <summary>
/// What the audit log holds of the Platsbanken stream sync (#1982, ADR 0159). A recorded run proves that the
/// stream job ran and was recorded. It does not prove that JobTech answered: a failed request ends the stream
/// quietly and is recorded as an empty, successful run (ADR 0159, residual s1).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<StreamImportState>))]
public enum StreamImportState
{
    /// <summary>The newest recorded run finished within <see cref="ServiceObservationLimits.ImportOverdueAfter"/>.</summary>
    Recorded,

    /// <summary>A run is recorded inside the window and it is older than that.</summary>
    Overdue,

    /// <summary>No run is recorded inside the window: ingestion off, or the job has not run for a day.</summary>
    NoneRecorded,

    Unknown,
}

/// <summary>
/// What the audit log holds of the weekly SCB company-register sync (#2403, ADR 0159 Amendment 2026-12-22). A run
/// that throws writes no record, so it shows here only as time passing; the failed-jobs row carries the failure itself.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CompanyRegisterSyncState>))]
public enum CompanyRegisterSyncState
{
    /// <summary>The sync is switched off. Never a warning.</summary>
    Off,

    /// <summary>The newest completed run is at most <see cref="ServiceObservationLimits.CompanyRegisterOverdueAfter"/> old.</summary>
    Recorded,

    /// <summary>A completed run is recorded inside the window and it is older than that.</summary>
    Overdue,

    /// <summary>No completed run inside the window: also what a sync that was just switched on reads until its first run.</summary>
    NoneRecorded,

    /// <summary>The source could not be read or is too old to judge, or the switch is neither true nor false.</summary>
    Unknown,
}

/// <summary>How a completed run ended. The audit log's own reason token never reaches the wire.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CompanyRegisterRunOutcome>))]
public enum CompanyRegisterRunOutcome
{
    /// <summary>The whole register was read and the deregister sweep ran.</summary>
    Complete,

    /// <summary>SCB answered 401 or 403: the key is expired, revoked or not accepted.</summary>
    KeyRefused,

    /// <summary>SCB answered 429.</summary>
    RateLimited,

    /// <summary>Some of the register was not read.</summary>
    Incomplete,

    /// <summary>The register was read, and a safety limit withheld the deregister sweep.</summary>
    SweepWithheld,
}

/// <summary>Where the SCB key's stated expiry date stands. The date is typed by an operator; the key itself is never in this process.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CompanyRegisterKeyState>))]
public enum CompanyRegisterKeyState
{
    /// <summary>The sync is not on, so no key is in use.</summary>
    NotWatched,

    /// <summary>The sync is on and no readable date is stated.</summary>
    NotStated,

    /// <summary>More than <see cref="ServiceObservationLimits.CompanyRegisterKeyNoticeDays"/> days remain.</summary>
    Valid,

    ExpiresSoon,

    /// <summary>The stated day has come.</summary>
    Expired,
}
