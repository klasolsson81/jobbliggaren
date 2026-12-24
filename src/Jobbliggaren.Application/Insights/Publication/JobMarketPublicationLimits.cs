namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>When the public job market figures are counted and how long they are served (ADR 0211). Constants, not options.</summary>
public static class JobMarketPublicationLimits
{
    /// <summary>How often the Api asks whether a count is due, and so how soon it tries again after a failed one.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The daily count, in UTC: after the 02:00 import of the whole source and its hour, so a week that closed at Swedish
    /// midnight on Monday is published complete the same morning.
    /// </summary>
    public static readonly TimeOnly DailyAt = new(4, 10);

    /// <summary>The oldest publication that is served. After a week without a count the newest complete week is missing.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    /// <summary>The newest daily count time that has passed at <paramref name="now"/>.</summary>
    public static DateTimeOffset NewestDailyCount(DateTimeOffset now)
    {
        var today = new DateTimeOffset(DateOnly.FromDateTime(now.UtcDateTime), DailyAt, TimeSpan.Zero);
        return today <= now ? today : today.AddDays(-1);
    }
}
