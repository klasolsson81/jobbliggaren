namespace Jobbliggaren.Application.NotificationFeed.Sources;

/// <summary>
/// #2402 — the bell's off-stamps, combined for the switch-on backlog (<see cref="INotificationFeedReadMarker.MarkBacklogAsync"/>):
/// a row is hidden from the earliest stamp that is set and hides it.
/// </summary>
internal static class NotificationFeedStamps
{
    /// <summary>The earlier of the two stamps that are set; <c>null</c> when neither is.</summary>
    internal static DateTimeOffset? Earliest(DateTimeOffset? first, DateTimeOffset? second) =>
        first is { } a && second is { } b ? (a <= b ? a : b) : first ?? second;
}
