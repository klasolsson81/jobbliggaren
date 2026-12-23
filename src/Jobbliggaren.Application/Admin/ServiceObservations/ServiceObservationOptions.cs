using System.ComponentModel.DataAnnotations;

namespace Jobbliggaren.Application.Admin.ServiceObservations;

/// <summary>
/// Cadence and limits of the services sampler. Application owns the contract; the Api binds it (section
/// <c>ServiceObservation</c>) with <c>ValidateDataAnnotations</c> and <c>ValidateOnStart</c>. Every key has a
/// default, so no human-supplied value is needed to boot (CLAUDE.md §11, dev-boot contract). The verdict
/// thresholds are <see cref="ServiceObservationLimits"/>, not options: they are tied to the jobs' own cadence by
/// a test, and a setting can be made to disagree with the job it describes.
/// </summary>
public sealed class ServiceObservationOptions : IValidatableObject
{
    public const string SectionName = "ServiceObservation";

    /// <summary>
    /// Seconds between samples. 30, like the host sampler: the overview refreshes every 60 s while visible. The ceiling is
    /// 30 because the alive window (<see cref="ServiceObservationLimits.WorkerAliveWithin"/>) holds a heartbeat interval
    /// plus one sampling interval, twice.
    /// </summary>
    [Range(5, 30)]
    public int SampleIntervalSeconds { get; set; } = 30;

    /// <summary>A sample older than this when it is read is not judged at all: its row is Unknown.</summary>
    [Range(10, 3600)]
    public int StaleAfterSeconds { get; set; } = 120;

    /// <summary>
    /// The longest one source may take inside a tick. 5: the volatile Redis check bounds itself at 1.5 s and
    /// the audit read is one indexed range scan, so this only ever catches a hung connection.
    /// </summary>
    [Range(1, 30)]
    public int ProbeTimeoutSeconds { get; set; } = 5;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Three missed ticks is a stopped sampler; one slow tick is not. A limit at or below that would call
        // a healthy sampler stale.
        if (StaleAfterSeconds <= 3 * SampleIntervalSeconds)
        {
            yield return new ValidationResult(
                "StaleAfterSeconds must be more than three times SampleIntervalSeconds.",
                [nameof(StaleAfterSeconds)]);
        }
    }
}

/// <summary>
/// What the Api is told of the SCB company-register sync, which the Worker runs (#2403): whether it is switched on and
/// when its key expires. Never the key. Both are strings because the evaluator parses them: a mistyped value makes the
/// row Unknown or the date NotStated, where a <c>bool</c> property would stop the whole Api over a Worker setting.
/// </summary>
public sealed class CompanyRegisterObservationOptions
{
    public const string SectionName = "CompanyRegisterObservation";

    /// <summary>The value of the Worker's <c>ScbRegister:Enabled</c>. One <c>.env</c> variable feeds both hosts.</summary>
    public string? SyncEnabled { get; set; }

    /// <summary>The key's expiry date, <c>yyyy-MM-dd</c>.</summary>
    public string? KeyExpiresAt { get; set; }

    /// <summary>On, off, or null when the value is neither. Blank is off, the Worker's own default.</summary>
    public bool? SyncIsOn() =>
        string.IsNullOrWhiteSpace(SyncEnabled) ? false : bool.TryParse(SyncEnabled, out var on) ? on : null;
}

/// <summary>The thresholds behind the verdicts. The wire carries them as numbers, so the page words them from the API's own values.</summary>
public static class ServiceObservationLimits
{
    /// <summary>
    /// Alive when the newest heartbeat is at most this old. Hangfire's default heartbeat is 30 s; this is that
    /// plus one sampling interval, doubled, and well under its 5-minute server timeout. A test pins the
    /// default heartbeat and that the Worker sets none of its own.
    /// </summary>
    public static readonly TimeSpan WorkerAliveWithin = TimeSpan.FromSeconds(120);

    /// <summary>
    /// The stream job runs every ten minutes (<c>*/10 * * * *</c>). Overdue is two missed runs plus five
    /// minutes. A test pins this to the registered cron.
    /// </summary>
    public static readonly TimeSpan ImportOverdueAfter = TimeSpan.FromMinutes(25);

    /// <summary>How far back the audit log is asked for a stream run. Older than this is "none recorded".</summary>
    public static readonly TimeSpan ImportWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// The SCB register sync runs weekly. Overdue is one cadence plus a day. A test pins this to the registered cron.
    /// </summary>
    public static readonly TimeSpan CompanyRegisterOverdueAfter = TimeSpan.FromDays(8);

    /// <summary>How far back the audit log is asked for a register run. Older than this is "none recorded".</summary>
    public static readonly TimeSpan CompanyRegisterWindow = TimeSpan.FromDays(15);

    /// <summary>
    /// How much of the log a later register read covers again: a row carries its run's completion and is committed
    /// after it, so a read that starts exactly where the previous one ended could miss it.
    /// </summary>
    public static readonly TimeSpan CompanyRegisterReadOverlap = TimeSpan.FromHours(1);

    /// <summary>Days before the SCB key's expiry from which the page warns.</summary>
    public const int CompanyRegisterKeyNoticeDays = 90;

    /// <summary>
    /// A sample or heartbeat dated later than the API's own clock by more than this was stamped by a clock
    /// that has since stepped, and is not an observation.
    /// </summary>
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromSeconds(5);
}
