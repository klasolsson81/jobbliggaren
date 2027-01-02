using System.Text.Json;
using System.Text.Json.Serialization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateCriterionAdMailConsent;

/// <summary>
/// #1665 — sets the current user's consent to get new ads from their Branschbevakningar by e-mail (GDPR
/// Art. 6(1)(a)/7, default off). Owner-scoped. <see cref="JobSeeker.UpdateCriterionAdMailConsent"/> owns the stamping and
/// writes this consent's own keys only, so a replay after a concurrency conflict re-applies only this value (ADR 0146).
/// A grant is a 409 while e-mail or the report is off, on a replay too. A withdrawal always goes through.
/// <para>
/// <b>Required on the wire:</b> a body without <c>enabled</c> is a 400, never a bound <c>false</c> that would record a
/// withdrawal nobody made.
/// </para>
/// <para>
/// <b>Auditable (ADR 0022, GDPR Art. 5(2)/7(1)):</b> the audit row carries the requested <c>enabled</c>. A new grant
/// moves the consent's stamp and clears the withdrawal's, so earlier ones are shown by these rows only, and by those of the
/// e-mail consent and the report, whose "off" withdraws this consent too.
/// </para>
/// </summary>
public sealed record UpdateCriterionAdMailConsentCommand([property: JsonRequired] bool Enabled)
    : ICommand<Result<Guid>>, IAuthenticatedRequest, IAuditableCommand<Result<Guid>>,
      IAuditPayloadCommand<Result<Guid>>, IReplayOnConcurrencyConflict
{
    // Stable, append-only event name (audit queries and the processing register depend on it).
    public string EventType => "JobSeeker.CriterionAdMailConsentUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<Guid> response) => response.Value;

    // The user's act as requested, not the resulting state.
    public string? BuildAuditPayload(Result<Guid> response, IIdentifierPseudonymizer pseudonymizer)
        => JsonSerializer.Serialize(new Dictionary<string, bool> { ["enabled"] = Enabled });
}
