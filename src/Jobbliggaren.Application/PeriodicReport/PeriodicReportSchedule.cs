using Jobbliggaren.Application.Common.Abstractions;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// When the periodic report may be sent (#1665, ADR 0211 D2): the first two hours of a Swedish day, every night to a
/// Daily recipient and the night to Monday to a Weekly one. The clock decides, not the cron, so a run that starts late
/// or by hand never mails in the daytime. The window closes before the hour daylight saving skips or repeats.
/// </summary>
public static class PeriodicReportSchedule
{
    public static readonly TimeSpan WindowLength = TimeSpan.FromHours(2);

    /// <summary>The night <paramref name="now"/> falls in, or null outside the window.</summary>
    public static PeriodicReportNight? NightAt(DateTimeOffset now, ISwedishCalendar calendar) =>
        now - calendar.StartOfDay(now) < WindowLength
            ? new PeriodicReportNight(calendar.DayOf(now))
            : null;
}

/// <summary>An open window, by the Swedish day it opens. A Daily recipient is always due in one.</summary>
public sealed record PeriodicReportNight(DateOnly Day)
{
    public bool WeeklyIsDue => Day.DayOfWeek == DayOfWeek.Monday;
}
