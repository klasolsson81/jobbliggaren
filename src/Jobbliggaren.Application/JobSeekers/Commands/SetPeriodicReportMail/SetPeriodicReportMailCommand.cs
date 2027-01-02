using System.Text.Json;
using System.Text.Json.Serialization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;

namespace Jobbliggaren.Application.JobSeekers.Commands.SetPeriodicReportMail;

/// <summary>
/// ADR 0164 (#1665) — turns the current user's periodic report on or off, whatever it contains. A pause for the match
/// choices. "Off" also withdraws the two consents that work only through the report, to mail about followed companies and
/// about Branschbevakningar, and "on" restores neither: <see cref="JobSeeker.SetPeriodicReportMail"/>. Owner-scoped; a
/// replay after a concurrency conflict decides again on the fresh row (ADR 0146).
/// <para>
/// <b>Required on the wire:</b> a body without <c>enabled</c> is a 400, never a bound <c>false</c>.
/// </para>
/// <para>
/// <b>Auditable (GDPR Art. 5(2)/7(1)):</b> the audit row carries the requested <c>enabled</c>, so whether a
/// mail was sent or held back can be reconstructed, and which of the two consents were withdrawn with it.
/// </para>
/// </summary>
public sealed record SetPeriodicReportMailCommand([property: JsonRequired] bool Enabled)
    : ICommand<Result<PeriodicReportMailOutcome>>, IAuthenticatedRequest, IAuditableCommand<Result<PeriodicReportMailOutcome>>,
      IAuditPayloadCommand<Result<PeriodicReportMailOutcome>>, IReplayOnConcurrencyConflict
{
    // Stable, append-only event name (audit queries depend on it).
    public string EventType => "JobSeeker.PeriodicReportMailUpdated";
    public string AggregateType => "JobSeeker";
    public Guid ExtractAggregateId(Result<PeriodicReportMailOutcome> response) => response.Value.JobSeekerId;

    public string? BuildAuditPayload(Result<PeriodicReportMailOutcome> response, IIdentifierPseudonymizer pseudonymizer)
        => JsonSerializer.Serialize(new Dictionary<string, bool>
        {
            ["enabled"] = Enabled,
            ["followedCompanyConsentWithdrawn"] = response.Value.Withdrawn.FollowedCompany,
            ["criterionAdMailConsentWithdrawn"] = response.Value.Withdrawn.CriterionAd,
        });
}

/// <summary>The updated job seeker, and which consents turning the report off took with it.</summary>
public sealed record PeriodicReportMailOutcome(Guid JobSeekerId, WatchMailConsentsWithdrawn Withdrawn);
