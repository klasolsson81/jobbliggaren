using System.Collections.Frozen;

namespace Jobbliggaren.Application.BackgroundJobs;

/// <summary>
/// Single source of truth for the Hangfire recurring-job ids. Used both by the
/// Worker's <c>RecurringJobRegistrar</c> (registration) and by the admin operator
/// surface's trigger validator (the closed allowlist).
///
/// <para>
/// SECURITY (#204 / TD-83, security-auditor T7 — fan-out/RCE prevention): the
/// admin "trigger now" surface accepts ONLY a member of <see cref="All"/>. An
/// operator can never trigger an arbitrary job type with arbitrary arguments —
/// only one of these known, parameterless recurring jobs. Keeping the registrar
/// and the allowlist on the same constants closes the drift risk (a registered
/// id missing from the allowlist would be untriggerable; an allowlisted id
/// without registration would validate then no-op). The parity is locked by a
/// test (registrar id-set == <see cref="All"/>).
/// </para>
///
/// Lives in Application (BCL-only) because Worker already depends on Application;
/// Application must not depend on Worker, so the constants cannot live in the
/// Worker registrar. This also retires the magic-string anti-pattern (CLAUDE.md
/// §5) on both the registration and the validation side.
/// </summary>
public static class RecurringJobIds
{
    public const string SyncPlatsbankenStream = "sync-platsbanken-stream";
    public const string SyncPlatsbankenSnapshot = "sync-platsbanken-snapshot";
    public const string AuditLogRetention = "audit-log-retention";
    public const string RetainPlatsbankenJobAds = "retain-platsbanken-job-ads";
    public const string BackgroundMatching = "background-matching";
    public const string CompanyWatchScan = "company-watch-scan";
    public const string ExpireJobAds = "expire-job-ads";
    public const string HardDeleteAccounts = "hard-delete-accounts";
    public const string PurgeStaleRawPayloads = "purge-stale-raw-payloads";
    public const string ReapStrandedMatches = "reap-stranded-matches";
    public const string BackfillFieldEncryption = "backfill-field-encryption";
    public const string ParsedResumeRetention = "parsed-resume-retention";
    public const string DigestDispatchDaily = "digest-dispatch-daily";
    public const string DigestDispatchWeekly = "digest-dispatch-weekly";
    public const string RefreshLandingStats = "refresh-landing-stats";

    /// <summary>#560 (ADR 0091) — full SCB company-register population/refresh (legal-entities-only).
    /// Cron is config-driven (<c>ScbRegister:SyncCadenceCron</c>).</summary>
    public const string SyncScbCompanyRegister = "sync-scb-company-register";

    /// <summary>
    /// #1681 (ADR 0139) — resolve every saved smart watch (a predicate) into the register companies it
    /// matches, out of the request path. Cron is config-driven
    /// (<c>CompanyWatchMaterialisation:CadenceCron</c>), on its OWN options section: tying it to
    /// <c>ScbRegister:*</c> would inherit that section's <c>Enabled=false</c> default and the job would
    /// never run in the default posture (security-auditor Major 3).
    /// </summary>
    public const string MaterialiseCompanyWatchCriteria = "materialise-company-watch-criteria";

    /// <summary>
    /// #1681 clause (ii) — the reconciling sweep: recompute only those criteria whose stored
    /// membership does not describe their current predicate, so a user's OWN edit does not wait for
    /// <see cref="MaterialiseCompanyWatchCriteria"/>. Cron is config-driven
    /// (<c>CompanyWatchMaterialisation:SweepCron</c>), in the same options section because the two
    /// cadences constrain one another.
    ///
    /// <para>
    /// A SECOND id rather than a faster cadence on the first, because the two jobs answer two
    /// different change-reasons — the register moved (weekly, external) versus a predicate moved
    /// (continuous, user) — and because they take opposite retry postures. They share one distributed
    /// lock all the same; see <c>CompanyWatchCriterionMaterialisationWorker</c>.
    /// </para>
    /// </summary>
    public const string SweepChangedCompanyWatchCriteria = "sweep-changed-company-watch-criteria";

    /// <summary>
    /// #1682 — rebuild the occupation-group × SNI-division profile out of our own ads, the measured
    /// answer the bransch picker gives a typed occupation word. Cron is config-driven
    /// (<c>OccupationDivisionProfile:CadenceCron</c>), its own section, clock-padded after the daily
    /// snapshot ingest rather than chained to it (senior-cto-advisor D1, 2026-09-14). A third actor
    /// beside the two above — "our own ad corpus moved" — so a third id, not a third method.
    /// </summary>
    public const string BuildOccupationDivisionProfile = "build-occupation-division-profile";

    /// <summary>#1979 — sends the operator notices for saved feedback, every minute.</summary>
    public const string DispatchFeedbackNotifications = "dispatch-feedback-notifications";

    /// <summary>#1979 — deletes feedback older than 90 days, daily.</summary>
    public const string FeedbackRetention = "feedback-retention";

    /// <summary>
    /// ADR 0175 (#1663) — the nightly Branschbevakning scan: each criterion's new Active member-company ads
    /// become hits. Cron is config-driven (<c>CompanyWatchCriterionScan:CadenceCron</c>, default 03:55 UTC) on its
    /// own options section.
    /// </summary>
    public const string ScanCompanyWatchCriteria = "scan-company-watch-criteria";

    /// <summary>#1981 PR 3 (ADR 0181) — deletes our own send counts the longest delivery period can no longer read, daily.</summary>
    public const string EmailSendCountRetention = "email-send-count-retention";

    /// <summary>#1981 PR 4a (ADR 0185) — reads the DMARC report mailbox read-only and stores accepted reports, hourly.</summary>
    public const string DmarcReportIngestion = "dmarc-report-ingestion";

    /// <summary>#1981 PR 4a (ADR 0185) — deletes DMARC reports and ledger rows received twelve months ago, daily.</summary>
    public const string DmarcReportRetention = "dmarc-report-retention";

    /// <summary>
    /// #2264 (ADR 0187) — classifies listed ads in the enabled occupation fields as junior, not junior or unclear,
    /// every two minutes; the one writer of the junior verdict.
    /// </summary>
    public const string ClassifyJuniorJobAds = "classify-junior-job-ads";

    /// <summary>#2138 (ADR 0208) — deletes the stored background matches whose ad is no longer active, daily.</summary>
    public const string EndedAdMatchRetention = "ended-ad-match-retention";

    /// <summary>
    /// The closed set of triggerable recurring-job ids. Ordinal comparison — these
    /// are stable internal slugs, not user text.
    /// </summary>
    public static readonly FrozenSet<string> All = new[]
    {
        SyncPlatsbankenStream,
        SyncPlatsbankenSnapshot,
        AuditLogRetention,
        RetainPlatsbankenJobAds,
        BackgroundMatching,
        CompanyWatchScan,
        ExpireJobAds,
        HardDeleteAccounts,
        PurgeStaleRawPayloads,
        ReapStrandedMatches,
        BackfillFieldEncryption,
        ParsedResumeRetention,
        DigestDispatchDaily,
        DigestDispatchWeekly,
        RefreshLandingStats,
        SyncScbCompanyRegister,
        MaterialiseCompanyWatchCriteria,
        SweepChangedCompanyWatchCriteria,
        BuildOccupationDivisionProfile,
        DispatchFeedbackNotifications,
        FeedbackRetention,
        ScanCompanyWatchCriteria,
        EmailSendCountRetention,
        DmarcReportIngestion,
        DmarcReportRetention,
        ClassifyJuniorJobAds,
        EndedAdMatchRetention,
    }.ToFrozenSet(StringComparer.Ordinal);
}
