using System.Globalization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Insights.Common;

namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>The ISO weeks the figures cover: the newest complete ones, cut at Swedish midnight on Monday.</summary>
public static class InsightWeeks
{
    public const int Count = 12;

    /// <summary>How many weeks the period adds up.</summary>
    public const int InPeriod = 4;

    /// <summary>
    /// A Monday that starts a period. Every period is a block of four weeks counted from it, so two periods are the same or
    /// share no week. Never change it: a period that overlaps one already published gives counts under ten away, because the
    /// difference between them is the difference between single weeks (ADR 0211).
    /// </summary>
    public static readonly DateOnly PeriodAnchor = new(2026, 11, 23);

    /// <returns>The weeks, oldest first.</returns>
    public static IReadOnlyList<InsightWeekDto> NewestCompleteAt(DateTimeOffset now, ISwedishCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        var today = calendar.DayOf(now);
        var daysSinceMonday = ((int)today.DayOfWeek + 6) % 7;
        var runningWeek = today.AddDays(-daysSinceMonday);

        return [.. Enumerable.Range(0, Count).Select(i => WeekFrom(runningWeek.AddDays(7 * (i - Count))))];
    }

    /// <returns>The index of the first week in the newest period that has closed.</returns>
    public static int PeriodStartIn(IReadOnlyList<InsightWeekDto> weeks)
    {
        ArgumentNullException.ThrowIfNull(weeks);

        for (var first = weeks.Count - InPeriod; first >= 0; first--)
        {
            if ((weeks[first].StartDate.DayNumber - PeriodAnchor.DayNumber) % (7 * InPeriod) == 0)
                return first;
        }

        throw new ArgumentException("The weeks hold no whole period.", nameof(weeks));
    }

    private static InsightWeekDto WeekFrom(DateOnly monday)
    {
        var date = monday.ToDateTime(TimeOnly.MinValue);
        return new InsightWeekDto(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date), monday, monday.AddDays(6));
    }
}
