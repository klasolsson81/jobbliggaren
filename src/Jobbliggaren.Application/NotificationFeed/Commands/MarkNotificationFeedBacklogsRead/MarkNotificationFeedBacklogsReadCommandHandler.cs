using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.NotificationFeed.Sources;
using Jobbliggaren.Domain.Common;
using Mediator;

namespace Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationFeedBacklogsRead;

/// <summary>
/// #2402 — hands the backlog mark to every source in turn. Each write is set-based and commits on its own; the handler
/// only READS the <c>JobSeeker</c>, so it is not a writer.
/// </summary>
public sealed class MarkNotificationFeedBacklogsReadCommandHandler(IAppDbContext db, ICurrentUser currentUser)
    : ICommandHandler<MarkNotificationFeedBacklogsReadCommand, Result>
{
    public async ValueTask<Result> Handle(
        MarkNotificationFeedBacklogsReadCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure(
                DomainError.Validation("NotificationFeed.Unauthorized", "Användaren är inte autentiserad."));

        var context = new NotificationFeedMarkContext(db, currentUser.UserId.Value);
        foreach (var marker in NotificationFeedSources.Markers)
            await marker.MarkBacklogAsync(context, cancellationToken);

        return Result.Success();
    }
}
