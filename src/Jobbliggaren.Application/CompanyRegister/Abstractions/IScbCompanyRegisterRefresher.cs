namespace Jobbliggaren.Application.CompanyRegister.Abstractions;

/// <summary>
/// The use-case port for a full SCB company-register refresh (ADR 0091). ONE entry point
/// (<see cref="RefreshAsync"/>), invoked by the Worker's recurring Hangfire job. The implementation is
/// the Infrastructure orchestrator: it streams rows from <see cref="IScbCompanyRegisterSource"/>, runs
/// each through the legal-entities-only ingest filter, bulk-upserts the survivors into
/// <c>company_register</c>, runs the gated deregister sweep, and writes a <c>CompanyRegisterSynced</c>
/// audit row.
///
/// <para>
/// The port lives in Application (Worker depends on Application; Application must not depend on
/// Worker) and returns a plain result DTO. The Hangfire wrapper stays a thin
/// <c>DisableConcurrentExecution</c> shell (ADR 0023) that never sees the orchestration mechanics.
/// </para>
/// </summary>
public interface IScbCompanyRegisterRefresher
{
    /// <summary>
    /// Runs one full refresh: fetch → filter → upsert → gated deregister sweep → audit. Idempotent
    /// (upsert on org.nr; the sweep only flips status, never hard-deletes). The caller guards against
    /// overlap via <c>DisableConcurrentExecution</c>.
    /// </summary>
    Task<ScbCompanyRegisterRefreshResult> RefreshAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Aggregate outcome of one refresh run, returned to the caller and mirrored into the
/// <c>CompanyRegisterSynced</c> audit event. Counts only.
/// </summary>
/// <param name="RowsUpserted">Rows inserted or updated in <c>company_register</c> this run.</param>
/// <param name="RowsDeregistered">Rows flipped to Deregistered by the sweep (0 when it was
/// skipped).</param>
/// <param name="RowsExcludedPersonnummerShaped">Rows the ingest filter dropped because the org.nr is
/// personnummer-shaped.</param>
/// <param name="RowsExcludedInvalid">Rows the ingest filter dropped because the org.nr failed
/// validation or the row carried no name.</param>
/// <param name="RowsExcludedLegalForm">Rows the ingest filter dropped because the row's own legal
/// form is one the register never holds.</param>
/// <param name="RowsExcludedNaturalPersonIdentity">Rows the ingest filter dropped because the row's
/// <c>peOrgNr</c> is a natural person's.</param>
/// <param name="TotalRowsFetched">Rows received from SCB this run.</param>
/// <param name="SweepApplied">True when the deregister sweep ran.</param>
/// <param name="SweepSkipReason">Why the sweep was skipped, when <paramref name="SweepApplied"/> is
/// false; null otherwise.</param>
/// <param name="StartedAt">Run start (from <c>IDateTimeProvider</c>).</param>
/// <param name="CompletedAt">Run completion (from <c>IDateTimeProvider</c>).</param>
public sealed record ScbCompanyRegisterRefreshResult(
    int RowsUpserted,
    int RowsDeregistered,
    int RowsExcludedPersonnummerShaped,
    int RowsExcludedInvalid,
    int RowsExcludedLegalForm,
    int RowsExcludedNaturalPersonIdentity,
    int TotalRowsFetched,
    bool SweepApplied,
    string? SweepSkipReason,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt);
