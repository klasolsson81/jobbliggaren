using System.Text.Json;
using System.Text.Json.Serialization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;

/// <summary>
/// #2413 — sets the current user's e-mail consent (GDPR Art. 6(1)(a)/7, default off): whether any notification mail
/// may be sent. Owner-scoped. <see cref="JobSeeker.UpdateNotificationMailConsent"/> owns the stamping and writes this
/// consent's own keys only; one control, one write, so a replay after a concurrency conflict re-applies only this
/// value (ADR 0146).
/// <para>
/// <b>Required on the wire:</b> a body without <c>enabled</c> is a 400, never a bound <c>false</c> that would record a
/// withdrawal nobody made.
/// </para>
/// <para>
/// <b>Auditable (ADR 0022, GDPR Art. 5(2)/7(1)):</b> the audit row carries the requested <c>enabled</c>, so every
/// grant and every withdrawal can be shown even after a later grant has cleared the withdrawal stamp.
/// </para>
/// </summary>
public sealed record UpdateNotificationMailConsentCommand([property: JsonRequired] bool Enabled)
    : ICommand<Result<Guid>>, IAuthenticatedRequest, IAuditableCommand<Result<Guid>>,
      IAuditPayloadCommand<Result<Guid>>, IReplayOnConcurrencyConflict
{
    // Stable, append-only event name, read by EQUALITY and never by prefix: the rows named
    // "JobSeeker.NotificationMailUpdated" were written by the pause of every notification mail that this consent
    // replaced (ADR 0164), and they record a pause, never a consent.
    public string EventType => "JobSeeker.NotificationMailConsentUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<Guid> response) => response.Value;

    // The user's act as requested, not the resulting state: a new grant clears the withdrawal stamp.
    public string? BuildAuditPayload(Result<Guid> response, IIdentifierPseudonymizer pseudonymizer)
        => JsonSerializer.Serialize(new Dictionary<string, bool> { ["enabled"] = Enabled });
}
