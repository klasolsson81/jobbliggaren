using System.Globalization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Insights.Common;

namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>The ISO weeks the figures cover: the newest complete ones, cut at Swedish midnight on Monday.</summary>
public static class InsightWeeks
{
    public const int Count = 12;

    /// <summary>The newest weeks that the period totals add up.</summary>
    public const int InPeriod = 4;

    /// <returns>The weeks, oldest first.</returns>
    public static IReadOnlyList<InsightWeekDto> NewestCompleteAt(DateTimeOffset now, ISwedishCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var today = calendar.DayOf(now);
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var runningWeek = today.AddDays(-daysSinceMonday);

        return [.. Enumerable.Range(0, Count).Select(i => WeekFrom(runningWeek.AddDays(7 * (i - Count))))];
    }

    private static InsightWeekDto WeekFrom(DateOnly monday)
    {
        var date = monday.ToDateTime(TimeOnly.MinValue);
        return new InsightWeekDto(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date), monday, monday.AddDays(6));
    }
}
