using System.Globalization;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Infrastructure.Time;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.PeriodicReport;

public class PeriodicReportScheduleTests
{
    private static readonly SwedishCalendar Calendar = new();

    private static PeriodicReportNight? NightAt(string utc) => PeriodicReportSchedule.NightAt(Utc(utc), Calendar);

    private static DateTimeOffset Utc(string instant) =>
        DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    [Theory]
    [InlineData("2026-05-31T22:00:00Z")] // Monday 00:00 in summer time
    [InlineData("2026-05-31T23:59:59Z")] // Monday 01:59:59
    [InlineData("2026-12-20T23:00:00Z")] // Monday 00:00 in winter time
    public void NightAt_TheNightToMonday_IsDueForDailyAndWeekly(string utc)
        => NightAt(utc).ShouldNotBeNull().WeeklyIsDue.ShouldBeTrue();

    [Theory]
    [InlineData("2026-05-30T22:30:00Z")] // Sunday 00:30
    [InlineData("2026-06-01T22:30:00Z")] // Tuesday 00:30
    [InlineData("2026-12-23T23:30:00Z")] // Thursday 00:30
    public void NightAt_AnyOtherNight_IsDueForDailyOnly(string utc)
        => NightAt(utc).ShouldNotBeNull().WeeklyIsDue.ShouldBeFalse();

    [Theory]
    [InlineData("2026-05-31T21:59:59Z")] // Sunday 23:59:59
    [InlineData("2026-06-01T00:00:00Z")] // Monday 02:00
    [InlineData("2026-06-01T10:00:00Z")] // Monday 12:00
    [InlineData("2026-12-20T22:59:59Z")] // Sunday 23:59:59 in winter time
    public void NightAt_OutsideTheWindow_IsNull(string utc) => NightAt(utc).ShouldBeNull();

    // The clocks change at 01:00 UTC on both dates. The window is over by then, so it is neither cut short nor repeated.
    [Theory]
    [InlineData("2026-03-28T22:00:00Z", "2026-03-28T23:00:00Z")]
    [InlineData("2026-10-24T21:00:00Z", "2026-10-24T22:00:00Z")]
    public void NightAt_WhenTheClocksChange_IsOpenForTwoHoursOnce(string scanFrom, string opens)
    {
        var from = Utc(scanFrom);
        var open = Enumerable.Range(0, 8 * 60)
            .Select(minute => from.AddMinutes(minute))
            .Where(instant => PeriodicReportSchedule.NightAt(instant, Calendar) is not null)
            .ToList();

        open.Count.ShouldBe(120);
        open[0].ShouldBe(Utc(opens));
        open[^1].ShouldBe(Utc(opens).AddMinutes(119));
    }
}
