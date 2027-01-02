using System.Text.Json;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;

/// <summary>
/// ADR 0217 (#1665) — turns one or more of the current user's notification mails on, or off. Each mail is a consent of its
/// own (GDPR Art. 6(1)(a)/7, default off). Owner-scoped. A mail that is not named is left as it is, and one call either
/// turns on or turns off, so a refused grant never takes a withdrawal with it (Art. 7(3)). All of it is saved in one
/// transaction. <see cref="JobSeeker"/> owns the stamping, and a replay after a concurrency conflict decides again on the
/// fresh row (ADR 0146).
/// <para>
/// <b><see cref="GrantsWatch"/>.</b> A mail about matches needs the background-match consent. The client sends true when it
/// showed the text that covers that consent beside the switch. On an account where the consent is off, a grant without it
/// is a 409 and nothing is written: the page was read before the watch was turned off elsewhere.
/// </para>
/// <para>
/// <b>Auditable (ADR 0022, GDPR Art. 5(2)/7(1)):</b> one row carries the mails as requested and whether the same act
/// turned the watch on. The history of that consent is therefore read from this event and from
/// <c>JobSeeker.NotificationConsentUpdated</c> together.
/// </para>
/// </summary>
public sealed record UpdateMailChoicesCommand(
    bool? TopMatch = null,
    bool? TopMatchInReport = null,
    bool? StrongMatchInReport = null,
    bool? GoodMatchInReport = null,
    bool? FollowedCompany = null,
    bool? CriterionAds = null,
    bool GrantsWatch = false)
    : ICommand<Result<MailChoicesOutcome>>, IAuthenticatedRequest, IAuditableCommand<Result<MailChoicesOutcome>>,
      IAuditPayloadCommand<Result<MailChoicesOutcome>>, IReplayOnConcurrencyConflict
{
    /// <summary>The mails the request names, each with what it asks for.</summary>
    internal IReadOnlyList<KeyValuePair<MailChoice, bool>> Requested { get; } =
    [
        .. new (MailChoice Choice, bool? On)[]
        {
            (MailChoice.TopMatch, TopMatch),
            (MailChoice.TopMatchInReport, TopMatchInReport),
            (MailChoice.StrongMatchInReport, StrongMatchInReport),
            (MailChoice.GoodMatchInReport, GoodMatchInReport),
            (MailChoice.FollowedCompany, FollowedCompany),
            (MailChoice.CriterionAds, CriterionAds),
        }
        .Where(mail => mail.On is not null)
        .Select(mail => KeyValuePair.Create(mail.Choice, mail.On!.Value)),
    ];

    // Stable, append-only event name. Before ADR 0217 each mail had an event of its own.
    public string EventType => "JobSeeker.MailChoicesUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<MailChoicesOutcome> response) => response.Value.JobSeekerId;

    // The user's act as requested, not the resulting state: a new grant clears the withdrawal stamp.
    public string? BuildAuditPayload(Result<MailChoicesOutcome> response, IIdentifierPseudonymizer pseudonymizer) =>
        JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["mails"] = Requested.ToDictionary(mail => JsonNamingPolicy.CamelCase.ConvertName(mail.Key.ToString()), mail => mail.Value),
            ["watchGranted"] = response.Value.WatchGranted,
        });
}

/// <summary>The updated job seeker, and whether the same act turned the watch for new ads on.</summary>
public sealed record MailChoicesOutcome(Guid JobSeekerId, bool WatchGranted);
