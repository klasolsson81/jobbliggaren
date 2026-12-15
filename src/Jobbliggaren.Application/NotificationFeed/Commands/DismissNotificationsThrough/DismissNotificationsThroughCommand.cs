using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Mediator;

namespace Jobbliggaren.Application.NotificationFeed.Commands.DismissNotificationsThrough;

/// <summary>
/// #2402 — "Rensa alla" for ONE source: every row of the source the bell could list, read or not, and no newer than
/// <see cref="Through"/>, the token the feed returned for it, is taken out of the bell, as the X takes one. A
/// <c>null</c> token is what the feed returns when nothing is new; the source then bounds the clear by its own
/// watermark, or clears nothing (see <c>INotificationFeedReadMarker.DismissThroughAsync</c>). Never the server's clock.
///
/// <para>
/// Owner-scoped, benign and unaudited, as <c>DismissNotificationCommand</c> is. It writes the bell's own flags and
/// nothing else: no watermark, no <c>JobSeeker</c>, no e-mail state, so it is not a <c>JobSeeker</c> writer and is not
/// replayed. Its answer carries no count.
/// </para>
/// </summary>
public sealed record DismissNotificationsThroughCommand(NotificationFeedSourceKind Kind, DateTimeOffset? Through)
    : ICommand<Result>, IAuthenticatedRequest;
