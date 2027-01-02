using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationConsent;

/// <summary>
/// ADR 0080 Vag 4 PR-6 — sets the current user's background-match notification consent.
/// Mirrors <c>DeleteAccountCommandHandler</c>'s owner-scoped audited shape: loads the JobSeeker
/// TRACKED so the <c>UnitOfWorkBehavior</c> persists the change, delegates the GDPR consent stamping
/// to the aggregate (<c>JobSeeker.UpdateNotificationConsent</c> — a grant is stamped, opt-out
/// records the withdrawal time), and echoes the JobSeeker id via <see cref="Result{T}"/> so
/// <c>AuditBehavior</c> can write the audit_log row (ADR 0022). NO AI/LLM, no PII.
/// <para>
/// <b>ADR 0208 (#2138) — a withdrawal deletes the user's stored matches</b> (GDPR Art. 17(1)(b): the consent was their
/// only basis). Tracked <c>RemoveRange</c>, so the rows and the withdrawal commit in one save. The aggregate's
/// <c>xmin</c> token orders it against <c>BackgroundMatchingJob</c>, which writes rows only in a save that also moves
/// this seeker's row: if the scan commits first this save conflicts and the command is replayed on a fresh read, new
/// rows included; if this commits first the scan's save conflicts and its re-read finds no consent.
/// </para>
/// </summary>
public sealed class UpdateNotificationConsentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateNotificationConsentCommand, Result<NotificationConsentOutcome>>
{
    public async ValueTask<Result<NotificationConsentOutcome>> Handle(
        UpdateNotificationConsentCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure<NotificationConsentOutcome>(
                DomainError.Validation("JobSeeker.Unauthorized", "Användaren är inte autentiserad."));

        var jobSeeker = await db.JobSeekers
            .FirstOrDefaultAsync(js => js.UserId == currentUser.UserId.Value, cancellationToken);

        if (jobSeeker is null)
            return Result.Failure<NotificationConsentOutcome>(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        var mailsEnded = jobSeeker.UpdateNotificationConsent(command.Enabled, clock);

        if (!command.Enabled)
        {
            var matches = await db.UserJobAdMatches
                .Where(match => match.UserId == jobSeeker.UserId)
                .ToListAsync(cancellationToken);
            db.UserJobAdMatches.RemoveRange(matches);
        }

        // Echo the JobSeeker id for the audit row (AuditBehavior.ExtractAggregateId); the endpoint
        // discards the value and returns 204.
        return Result.Success(new NotificationConsentOutcome(jobSeeker.Id.Value, mailsEnded));
    }
}
