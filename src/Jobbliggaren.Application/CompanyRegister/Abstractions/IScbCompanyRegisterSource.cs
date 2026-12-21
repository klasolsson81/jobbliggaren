namespace Jobbliggaren.Application.CompanyRegister.Abstractions;

/// <summary>
/// The SCB POPULATION channel port (ADR 0091): streams SCB's company register in page-sized batches,
/// so the orchestrator can bulk-upsert it into the local <c>company_register</c> read-model. This is a
/// DIFFERENT channel from the per-org.nr lookup port <c>ICompanyRegistry</c> (ADR 0088): that answers
/// one org.nr → name on demand; this replicates the register locally for browse and the smart watches.
/// The two never share an implementation (ADR 0091 D12(2)).
///
/// <para>
/// <b>Port surface is BCL + Application ACL types only</b> (parity <c>IJobSource</c>). The
/// implementation lives in Infrastructure and translates SCB's wire rows into
/// <see cref="ScbCompanyRecord"/>; Application never sees the wire format.
/// </para>
///
/// <para>
/// <b>Legal entities only, excluded twice (ADR 0091 D11):</b> the implementation requests one legal
/// form at a time and never requests the forms that hold natural persons. The orchestrator then runs
/// every yielded row through the ingest filter before persisting.
/// </para>
/// </summary>
public interface IScbCompanyRegisterSource
{
    /// <summary>
    /// Streams the register as batches of at most one page each. Writes the per-form counts and the
    /// truncated/errored verdict into <paramref name="outcome"/> as it goes; the orchestrator reads
    /// that verdict afterwards to decide whether the deregister sweep may run. Every row received is
    /// yielded, readable or not, except a row whose own legal form is not the one requested.
    /// </summary>
    IAsyncEnumerable<IReadOnlyList<ScbCompanyRecord>> StreamLegalEntitiesAsync(
        ScbSyncOutcome outcome, CancellationToken cancellationToken);
}
