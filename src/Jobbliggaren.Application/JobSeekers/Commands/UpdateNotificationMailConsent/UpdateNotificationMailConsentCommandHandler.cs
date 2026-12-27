using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;

/// <summary>
/// #2413 — loads the current user's JobSeeker tracked so <c>UnitOfWorkBehavior</c> persists the change, and echoes its
/// id for the audit row.
/// </summary>
public sealed class UpdateNotificationMailConsentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateNotificationMailConsentCommand, Result<NotificationMailConsentOutcome>>
{
    public async ValueTask<Result<NotificationMailConsentOutcome>> Handle(
        UpdateNotificationMailConsentCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure<NotificationMailConsentOutcome>(
                DomainError.Validation("JobSeeker.Unauthorized", "Användaren är inte autentiserad."));

        var jobSeeker = await db.JobSeekers
            .FirstOrDefaultAsync(js => js.UserId == currentUser.UserId.Value, cancellationToken);

        if (jobSeeker is null)
            return Result.Failure<NotificationMailConsentOutcome>(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        var turnedOn = default(ReportMatchesTurnedOn);
        var withdrawn = default(WatchMailConsentsWithdrawn);
        if (command.Enabled && command.TextCoversTheReport)
            turnedOn = jobSeeker.GrantNotificationMailConsentCoveringTheReport(clock);
        else
            withdrawn = jobSeeker.UpdateNotificationMailConsent(command.Enabled, clock);

        return Result.Success(new NotificationMailConsentOutcome(jobSeeker.Id.Value, turnedOn, withdrawn));
    }
}
