using System.Text.Json;
using System.Text.Json.Serialization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;

namespace Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedNonTopMatches;

/// <summary>
/// #2402 — whether Good and Strong matches reach the notification bell for the current user. <c>enabled: true</c> means
/// they do; <c>false</c> keeps every match below Top out of the bell. A delivery choice, never a consent or a
/// withdrawal: <see cref="JobSeeker.SetNotificationFeedNonTopMatches"/> writes only its own stamp, and the command
/// carries no consent field and no grade, so a replay after a concurrency conflict re-applies only this value (ADR
/// 0146). Owner-scoped; one control, one write.
/// <para>
/// <b>Required on the wire:</b> a body without <c>enabled</c> is a 400, never a bound <c>false</c>.
/// </para>
/// <para>
/// <b>Auditable (GDPR Art. 5(2)):</b> the audit row carries the requested <c>enabled</c> and nothing else (no stamp,
/// no prior value, no count of rows marked).
/// </para>
/// <para>
/// Switching ON first marks the matches below Top that arrived while it was off as read. That mark is NOT in this
/// command or its handler, for the reason <c>SetNotificationFeedMatchesCommand</c> gives: the endpoint sends the match
/// source's backlog mark before this one.
/// </para>
/// </summary>
public sealed record SetNotificationFeedNonTopMatchesCommand([property: JsonRequired] bool Enabled)
    : ICommand<Result<Guid>>, IAuthenticatedRequest, IAuditableCommand<Result<Guid>>,
      IAuditPayloadCommand<Result<Guid>>, IReplayOnConcurrencyConflict
{
    // Stable, append-only event name (audit queries depend on it).
    public string EventType => "JobSeeker.NotificationFeedNonTopMatchesUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<Guid> response) => response.Value;

    public string? BuildAuditPayload(Result<Guid> response, IIdentifierPseudonymizer pseudonymizer)
        => JsonSerializer.Serialize(new Dictionary<string, bool> { ["enabled"] = Enabled });
}
