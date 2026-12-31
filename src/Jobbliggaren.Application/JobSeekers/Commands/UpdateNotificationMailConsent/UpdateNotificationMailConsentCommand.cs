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
/// may be sent. Owner-scoped. <see cref="JobSeeker"/> owns the stamping. A replay after a concurrency conflict decides
/// again on the fresh row, so it gives the outcome the winning write leaves room for (ADR 0146).
/// <para>
/// <b>The text's version (#1665).</b> The client sends the version of the consent text it showed. A new grant under
/// a text in <see cref="TextsCoveringTheReport"/> also turns on the Top and the Good matches in the report
/// (<see cref="JobSeeker.GrantNotificationMailConsentCoveringTheReport"/>). Without a version, or with one the server
/// does not know, the consent is saved and nothing else is written.
/// </para>
/// <para>
/// <b>Required on the wire:</b> a body without <c>enabled</c> is a 400, never a bound <c>false</c> that would record a
/// withdrawal nobody made.
/// </para>
/// <para>
/// <b>Auditable (ADR 0022, GDPR Art. 5(2)/7(1)):</b> the audit row carries the requested <c>enabled</c>, so every
/// grant and every withdrawal can be shown even after a later grant has cleared the withdrawal stamp. It also carries the
/// text version, and for the Top and the Good matches each whether it was turned on. A version the server does not know is recorded as
/// <c>unknown</c>, never as the client wrote it. A withdrawal also withdraws the consents to mail about followed companies
/// and about Branschbevakningar (ADR 0164), and the row says which of them stood until then.
/// </para>
/// </summary>
public sealed record UpdateNotificationMailConsentCommand(
    [property: JsonRequired] bool Enabled, string? TextVersion = null)
    : ICommand<Result<NotificationMailConsentOutcome>>, IAuthenticatedRequest,
      IAuditableCommand<Result<NotificationMailConsentOutcome>>,
      IAuditPayloadCommand<Result<NotificationMailConsentOutcome>>, IReplayOnConcurrencyConflict
{
    /// <summary>
    /// The version of the consent text that is shown now. The same value stands beside the text, as
    /// <c>notificationMailConsent.textVersion</c> in <c>messages/{sv,en}/settings.json</c>. A changed text takes a new one.
    /// </summary>
    public const string CurrentTextVersion = "3";

    /// <summary>
    /// The versions whose text covers Top, Strong and Good matches in the report: "2" names the three grades, and "3" says
    /// "new matches". "2" stays, for a page that was open when "3" was released. A new grade or kind of mail is decided anew.
    /// </summary>
    public static readonly IReadOnlyList<string> TextsCoveringTheReport = ["2", CurrentTextVersion];

    internal bool TextCoversTheReport => TextVersion is not null && TextsCoveringTheReport.Contains(TextVersion);

    // Stable, append-only event name, read by EQUALITY and never by prefix: the rows named
    // "JobSeeker.NotificationMailUpdated" were written by the pause of every notification mail that this consent
    // replaced (ADR 0164), and they record a pause, never a consent.
    public string EventType => "JobSeeker.NotificationMailConsentUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<NotificationMailConsentOutcome> response) => response.Value.JobSeekerId;

    // The user's act as requested, not the resulting state: a new grant clears the withdrawal stamp.
    public string? BuildAuditPayload(
        Result<NotificationMailConsentOutcome> response, IIdentifierPseudonymizer pseudonymizer)
        => JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["enabled"] = Enabled,
            ["textVersion"] = TextVersion is null ? null : TextCoversTheReport ? TextVersion : "unknown",
            ["goodMatchReportMailTurnedOn"] = response.Value.TurnedOn.Good,
            ["topMatchReportMailTurnedOn"] = response.Value.TurnedOn.Top,
            ["followedCompanyConsentWithdrawn"] = response.Value.Withdrawn.FollowedCompany,
            ["criterionAdMailConsentWithdrawn"] = response.Value.Withdrawn.CriterionAd,
        });
}

/// <summary>
/// The updated job seeker, which matches in the report a grant also turned on, and which consents a withdrawal took with it.
/// </summary>
public sealed record NotificationMailConsentOutcome(
    Guid JobSeekerId, ReportMatchesTurnedOn TurnedOn, WatchMailConsentsWithdrawn Withdrawn);
