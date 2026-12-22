namespace Jobbliggaren.Application.Common.Auditing;

/// <summary>
/// Audit event for a completed SCB company-register refresh run (ADR 0091; parity
/// <see cref="JobAdsSynced"/>). This is BOTH the GDPR Art. 30 accountability record for the
/// legal-entities-only bulk processing AND the completed-run watermark: the orchestrator reads the
/// largest <c>RowsUpserted</c> over the baseline window as the relative-floor baseline for the
/// deregister sweep. A dedicated sync-state table was deliberately not introduced
/// (senior-cto-advisor 2026-07-04, Fork 6).
///
/// <para>
/// <b>No org.nr, no PII (AGENTS.md §5):</b> the payload is aggregate counts only. The four exclusion
/// counts prove the ingest guards ran without naming a value.
/// </para>
/// </summary>
/// <param name="RowsExcludedPersonnummerShaped">Rows dropped because the org.nr is
/// personnummer-shaped.</param>
/// <param name="RowsExcludedInvalid">Rows dropped because the org.nr failed validation or the row
/// carried no name.</param>
/// <param name="RowsExcludedLegalForm">Rows dropped because the row's own legal form is an
/// excluded one.</param>
/// <param name="RowsExcludedNaturalPersonIdentity">Rows dropped because the row's <c>peOrgNr</c> is a
/// natural person's.</param>
/// <param name="FailedLegalFormCount">Legal forms whose traversal stopped on a page. The
/// key replaced <c>FailedPartitionCount</c> when the unit changed from a partition to a legal form
/// (#2403), so a row carries one or the other, never a number whose unit has to be guessed.</param>
/// <param name="RowsMisrouted">Rows SCB sent on a page of another legal form than the row states.</param>
public sealed record CompanyRegisterSynced(
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    int RowsUpserted,
    int RowsDeregistered,
    int RowsExcludedPersonnummerShaped,
    int RowsExcludedInvalid,
    int RowsExcludedLegalForm,
    int RowsExcludedNaturalPersonIdentity,
    int TotalRowsFetched,
    bool SweepApplied,
    string? SweepSkipReason,
    int FailedLegalFormCount,
    int RowsMisrouted,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt)
    : SystemAuditEvent(
        EventType: EventTypeName,
        AggregateType: "System.CompanyRegisterSync",
        AggregateId,
        OccurredAt)
{
    /// <summary>The persisted event type, shared by the writer and both readers.</summary>
    public const string EventTypeName = "System.CompanyRegisterSynced";
}
