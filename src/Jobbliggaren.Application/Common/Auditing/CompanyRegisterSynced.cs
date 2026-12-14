namespace Jobbliggaren.Application.Common.Auditing;

/// <summary>
/// #560 (ADR 0091) — audit-event for a completed SCB company-register refresh run (parity
/// <see cref="JobAdsSynced"/>). This is BOTH the GDPR Art. 30 accountability record for the
/// legal-entities-only bulk processing AND the completed-run watermark: the orchestrator reads the
/// largest <c>RowsUpserted</c> over the baseline window as the relative-floor baseline for the
/// deregister sweep (parity <c>GetMaxObservedSnapshotSizeAsync</c> over <c>System.JobAdsSynced</c>). A dedicated
/// single-row sync-state table was deliberately NOT introduced (senior-cto-advisor 2026-07-04, Fork
/// 6 — YAGNI: no consumer needs it in this PR; the audit row suffices and stays consistent with the
/// existing system-job accountability pattern).
///
/// <para>
/// <b>No org.nr, no PII (CLAUDE.md §5):</b> the payload is aggregate counts only — the personnummer-
/// exclusion count proves the GDPR guard fired without ever naming a value.
/// </para>
/// </summary>
/// <param name="RowsExcludedPersonnummerShaped">Rows dropped by the defense-in-depth personnummer
/// guard before persistence — the audited proof the legal-entities-only invariant held.</param>
public sealed record CompanyRegisterSynced(
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    int RowsUpserted,
    int RowsDeregistered,
    int RowsExcludedPersonnummerShaped,
    int RowsExcludedInvalid,
    int TotalRowsFetched,
    bool SweepApplied,
    string? SweepSkipReason,
    // #640 — count of (kommun, SNI) partitions the sweep excluded (partition-scoped sweep); 0 when no
    // dense-metro over-cap tail existed. Aggregate count only, no org.nr (CLAUDE.md §5).
    int ProtectedPartitionCount,
    // #708 — count of SCB-rejected partition requests (raknaforetag/hamtaforetag non-success, each
    // latching the run truncated). Makes a truncated run diagnosable from the durable audit row alone:
    // SweepApplied=false WITH FailedPartitionCount>0 = SCB rejected queries (see the WARN 5702 partition
    // descriptors in the run log); =0 = the truncation came from another latch. Aggregate count only —
    // partition identities live in the log, keeping this payload's Art. 30 counts-only shape (D9).
    int FailedPartitionCount,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt)
    : SystemAuditEvent(
        EventType: "System.CompanyRegisterSynced",
        AggregateType: "System.CompanyRegisterSync",
        AggregateId,
        OccurredAt);
