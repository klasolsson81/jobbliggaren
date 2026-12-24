namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>When the public job market figures are counted and how long they are served (ADR 0212). Constants, not options.</summary>
public static class JobMarketPublicationLimits
{
    /// <summary>How often the Api asks whether a count is due, and so how soon it tries again after a failed one.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The daily count, in UTC: after the 02:00 import of the whole source and its hour. A week is published as soon as it
    /// has closed at Swedish midnight on Monday, and this count adds what the import brought in late the same morning.
    /// </summary>
    public static readonly TimeOnly DailyAt = new(4, 10);

    /// <summary>The oldest publication that is served. By then at least one newer week has closed.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(8);

    /// <summary>How far ahead of the clock a publication may be stamped and still count, for a clock that stepped back.</summary>
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromSeconds(5);

    /// <summary>The newest daily count time that has passed at <paramref name="now"/>.</summary>
    public static DateTimeOffset NewestDailyCount(DateTimeOffset now)
    {
        var today = new DateTimeOffset(DateOnly.FromDateTime(now.UtcDateTime), DailyAt, TimeSpan.Zero);
        return today <= now ? today : today.AddDays(-1);
    }
}
