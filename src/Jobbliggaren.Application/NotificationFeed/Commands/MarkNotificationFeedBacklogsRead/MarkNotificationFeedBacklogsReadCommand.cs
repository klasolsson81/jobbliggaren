using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Mediator;

namespace Jobbliggaren.Application.NotificationFeed.Commands.MarkNotificationFeedBacklogsRead;

/// <summary>
/// #2402 — what arrived while the user had the whole bell switched off is marked read in it, every source's backlog in
/// turn, so switching the bell back ON does not flood it. Sent by the switch-on endpoint BEFORE
/// <c>SetNotificationFeedCommand</c> clears the stamp, for the reason <c>MarkNotificationFeedBacklogReadCommand</c>
/// gives; each source reads the stamps itself and marks from the earliest one set.
///
/// <para>
/// Owner-scoped, benign and unaudited, as <c>MarkNotificationFeedBacklogReadCommand</c> is, and apart from the settings
/// command for the same reason (ADR 0146). It carries nothing: the sources are the bell's whole list, so the request
/// cannot choose them.
/// </para>
/// </summary>
public sealed record MarkNotificationFeedBacklogsReadCommand : ICommand<Result>, IAuthenticatedRequest;
