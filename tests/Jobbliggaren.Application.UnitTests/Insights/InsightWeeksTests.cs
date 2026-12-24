using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Infrastructure.Time;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Insights;

public class InsightWeeksTests
{
    private static readonly SwedishCalendar Calendar = new();

    [Fact]
    public void NewestCompleteAt_AThursday_EndsWithLastSunday_AndCoversTwelveWeeks()
    {
        var weeks = InsightWeeks.NewestCompleteAt(new DateTimeOffset(2026, 12, 24, 3, 40, 0, TimeSpan.Zero), Calendar);

        weeks.Count.ShouldBe(12);
        weeks[0].ShouldBe(new InsightWeekDto(2026, 40, new DateOnly(2026, 9, 28), new DateOnly(2026, 10, 4)));
        weeks[^1].ShouldBe(new InsightWeekDto(2026, 51, new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20)));
        weeks.Zip(weeks.Skip(1)).ShouldAllBe(pair => pair.Second.StartDate == pair.First.EndDate.AddDays(1));
    }

    [Theory]
    [InlineData("2026-12-20T22:59:59Z", 50)] // Sunday 23:59:59 in Sweden
    [InlineData("2026-12-20T23:00:00Z", 51)] // Monday 00:00 in Sweden, still Sunday in UTC
    [InlineData("2026-06-14T21:59:59Z", 23)] // the same boundary in summer time
    [InlineData("2026-06-14T22:00:00Z", 24)]
    public void NewestCompleteAt_TheWeekCloses_AtSwedishMidnightOnMonday(string now, int newestWeek) =>
        InsightWeeks.NewestCompleteAt(
                DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), Calendar)[^1]
            .IsoWeek.ShouldBe(newestWeek);

    [Fact]
    public void NewestCompleteAt_OverNewYear_NamesTheWeekByItsIsoYear()
    {
        var weeks = InsightWeeks.NewestCompleteAt(new DateTimeOffset(2027, 1, 13, 12, 0, 0, TimeSpan.Zero), Calendar);

        weeks[^2].ShouldBe(new InsightWeekDto(2026, 53, new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 3)));
        weeks[^1].ShouldBe(new InsightWeekDto(2027, 1, new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 10)));
    }
}
