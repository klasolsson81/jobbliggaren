namespace Jobbliggaren.Application.Common.Auditing;

/// <summary>
/// Audit event for one deletion of rows from <c>company_register</c> by an organisation-number set
/// (ADR 0198, Amendment 2026-12-15 (2)). Written in the same transaction as the deletion, so no
/// deletion commits without it.
///
/// <para>The payload is counts, two timestamps of the run, the cutoff and two fixed strings. It
/// never carries an organisation number, a name, a digest of the set, a path or an operator.</para>
/// </summary>
/// <param name="Ground">The decision the deletion rests on: one of the two constants of this type.
/// Any other value is refused, so the field is never free text.</param>
/// <param name="RowsDeleted">Rows the deletion removed.</param>
/// <param name="RowsDeletedActive">Of them, rows whose status was Active.</param>
/// <param name="RowsDeletedDeregistered">Of them, rows whose status was Deregistered.</param>
/// <param name="ExpectedCount">The count the operator stated; the deletion ran only because the rows
/// it selected were exactly this many.</param>
/// <param name="SetSize">Organisation numbers in the set the deletion selected by.</param>
/// <param name="NotSyncedAfter">The cutoff: only rows whose <c>synced_at</c> is not later were
/// deleted, and a set row stamped later refused the run.</param>
/// <param name="CompletedAt">Taken before the commit, since the row is written inside the
/// transaction it records.</param>
public sealed record CompanyRegisterRowsDeleted(
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    string Ground,
    int RowsDeleted,
    int RowsDeletedActive,
    int RowsDeletedDeregistered,
    int ExpectedCount,
    int SetSize,
    DateTimeOffset NotSyncedAfter,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt)
    : SystemAuditEvent(
        EventType: EventTypeName,
        AggregateType: AggregateTypeName,
        AggregateId,
        OccurredAt)
{
    public const string EventTypeName = "System.CompanyRegisterRowsDeleted";

    public const string AggregateTypeName = "System.CompanyRegisterRowsDeletion";

    public const string SelectorName = "organization-number-set-not-synced-after-cutoff";

    /// <summary>The stored rows of legal forms 21 and 22.</summary>
    public const string GroundLegalForms21And22 = "ADR 0198 Amendment 2026-12-15 point 6";

    /// <summary>The stored rows whose organisation number begins with 1 and that no run since
    /// 2026-07-11 has delivered.</summary>
    public const string GroundOrgNrBeginningWith1 = "ADR 0198 Amendment 2026-12-15 (2) point 1";

    public string Ground { get; } = Ground is GroundLegalForms21And22 or GroundOrgNrBeginningWith1
        ? Ground
        : throw new ArgumentOutOfRangeException(nameof(Ground));

    /// <summary>How the rows were selected. One selector exists.</summary>
    public string Selector { get; } = SelectorName;
}
