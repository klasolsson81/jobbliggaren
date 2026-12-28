using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobSeekers.Commands.SetPeriodicReportMail;

/// <summary>
/// ADR 0164 (#1665) — loads the current user's JobSeeker tracked so <c>UnitOfWorkBehavior</c> persists the
/// change, and echoes its id for the audit row.
/// </summary>
public sealed class SetPeriodicReportMailCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<SetPeriodicReportMailCommand, Result<PeriodicReportMailOutcome>>
{
    public async ValueTask<Result<PeriodicReportMailOutcome>> Handle(
        SetPeriodicReportMailCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure<PeriodicReportMailOutcome>(
                DomainError.Validation("JobSeeker.Unauthorized", "Användaren är inte autentiserad."));

        var jobSeeker = await db.JobSeekers
            .FirstOrDefaultAsync(js => js.UserId == currentUser.UserId.Value, cancellationToken);

        if (jobSeeker is null)
            return Result.Failure<PeriodicReportMailOutcome>(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        var withdrawn = jobSeeker.SetPeriodicReportMail(command.Enabled, clock);

        return Result.Success(new PeriodicReportMailOutcome(jobSeeker.Id.Value, withdrawn));
    }
}
