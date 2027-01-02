using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;

/// <summary>
/// ADR 0217 — loads the current user's JobSeeker tracked, so <c>UnitOfWorkBehavior</c> persists the change, and echoes its
/// id for the audit row. A mail turned off is not sent again from the next gate read, and stored matches stay: they rest
/// on the background-match consent.
/// </summary>
public sealed class UpdateMailChoicesCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateMailChoicesCommand, Result<MailChoicesOutcome>>
{
    public async ValueTask<Result<MailChoicesOutcome>> Handle(
        UpdateMailChoicesCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure<MailChoicesOutcome>(
                DomainError.Validation("JobSeeker.Unauthorized", "Användaren är inte autentiserad."));

        var jobSeeker = await db.JobSeekers
            .FirstOrDefaultAsync(js => js.UserId == currentUser.UserId.Value, cancellationToken);

        if (jobSeeker is null)
            return Result.Failure<MailChoicesOutcome>(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        jobSeeker.TurnMailOff([.. command.Requested.Where(mail => !mail.Value).Select(mail => mail.Key)], clock);

        var turnedOn = command.Requested.Where(mail => mail.Value).Select(mail => mail.Key).ToList();
        if (turnedOn.Count == 0)
            return Result.Success(new MailChoicesOutcome(jobSeeker.Id.Value, WatchGranted: false));

        var granted = jobSeeker.TurnMailOn(turnedOn, command.GrantsWatch, clock);
        return granted.IsSuccess
            ? Result.Success(new MailChoicesOutcome(jobSeeker.Id.Value, granted.Value))
            : Result.Failure<MailChoicesOutcome>(granted.Error);
    }
}
