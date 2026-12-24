using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Infrastructure.Time;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Insights.InsightsTestData;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>
/// What a reader gains by saving every week's publication (ADR 0211). With an unchanged table the answer must be nothing: a
/// period never overlaps another, and a number that was withheld once is not shown later, or the reverse.
/// </summary>
public class PublicationsOverTimeTests
{
    private static readonly SwedishCalendar Calendar = new();
    private static readonly DateOnly FirstMonday = InsightWeeks.NewestCompleteAt(Now, Calendar)[0].StartDate;

    private static readonly (string Id, double Weight)[] Regions = [("l-stockholm", 12), ("l-orebro", 6), ("l-gavle", 0.8)];
    private static readonly string[] Groups = ["g-lakare", "g-systemutvecklare", "g-akare"];

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 25)];

    [Fact]
    public void Periods_AreTheSameOrShareNoWeek_AndLieInsideTheWeeksShown()
    {
        var periods = Enumerable.Range(0, 60).Select(i => Build(i, []).Insights).ToList();

        foreach (var insights in periods)
        {
            insights.Period.WeekCount.ShouldBe(4);
            var start = insights.Weeks.Index().Single(w => w.Item.StartDate == insights.Period.StartDate).Index;
            insights.Weeks[start + 3].EndDate.ShouldBe(insights.Period.EndDate);
            (insights.Weeks[^1].EndDate.DayNumber - insights.Period.EndDate.DayNumber).ShouldBeOneOf(0, 7, 14, 21);
        }

        foreach (var (one, next) in periods.Zip(periods.Skip(1)))
            (one.Period == next.Period || next.Period.StartDate == one.Period.EndDate.AddDays(1)).ShouldBeTrue();

        periods.Select(p => p.Period).Distinct().Count().ShouldBe(15);
    }

    [Fact]
    public void ACellThatASlidingPeriodGaveAway_IsNotPublishedForOverlappingWeeks()
    {
        // security-auditor 2026-12-24: over a sliding period this cell read 11, 18, 13, 17, 11, whose only solution is the
        // eight counts themselves, each under ten.
        int[] weekly = [0, 5, 0, 6, 7, 0, 4, 0];
        var counts = weekly.Index()
            .Select(w => new DatedCount(w.Index + 4, "l-orebro", "g-lakare", w.Item))
            .Concat(Enumerable.Range(0, 24).SelectMany(w => (DatedCount[])
            [
                new(w, "l-orebro", "g-systemutvecklare", 40), new(w, "l-stockholm", "g-lakare", 60),
                new(w, "l-stockholm", "g-systemutvecklare", 80),
            ]))
            .ToList();

        var published = Enumerable.Range(0, 5).Select(i => Build(i, counts))
            .Select(p => (p.Insights.Period, Count: p.OccupationGroupCounts.SingleOrDefault(c =>
                c.RegionConceptId == "l-orebro" && c.OccupationGroupConceptId == "g-lakare")?.NewAds))
            .Distinct()
            .ToList();

        published.Select(p => p.Period).ShouldBeUnique();
        published.Count.ShouldBe(2);
        published[1].Period.StartDate.ShouldBeGreaterThan(published[0].Period.EndDate);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void ANumber_HasTheSameStateInEveryPublicationThatHoldsIt(int seed)
    {
        var random = new Random(seed);
        var counts = new List<DatedCount>();
        for (var week = 0; week < 24; week++)
        {
            foreach (var (region, weight) in Regions)
            {
                foreach (var (g, group) in Groups.Index())
                    counts.Add(new DatedCount(week, region, group, (int)(weight * 6 / (1 + g) * random.NextDouble())));
            }
        }

        var seen = new Dictionary<string, InsightCellDto>();
        var again = 0;
        for (var i = 0; i < 12; i++)
        {
            foreach (var (name, cell) in Cells(Build(i, counts)))
            {
                if (seen.TryAdd(name, cell))
                    continue;

                again++;
                cell.ShouldBe(seen[name], name);
            }
        }

        again.ShouldBeGreaterThan(100);
        seen.Values.ShouldContain(c => c.State == CellState.Withheld);
    }

    private static IEnumerable<(string Name, InsightCellDto Cell)> Cells(JobMarketPublication publication)
    {
        var insights = publication.Insights;
        foreach (var (w, week) in insights.Weeks.Index())
        {
            yield return ($"{week.StartDate}", insights.National.Weekly[w].NewAds);
            yield return ($"{week.StartDate} remote", insights.National.Weekly[w].RemoteAds);
            foreach (var region in insights.Regions)
                yield return ($"{week.StartDate} {region.ConceptId}", region.Weekly[w]);
        }

        var period = $"period {insights.Period.StartDate}";
        yield return (period, insights.National.Period.NewAds);
        foreach (var region in insights.Regions)
            yield return ($"{period} {region.ConceptId}", region.Period);

        foreach (var count in publication.OccupationGroupCounts)
        {
            yield return ($"{period} {count.RegionConceptId} {count.OccupationGroupConceptId}",
                InsightCellDto.Of(CellState.Exact, count.NewAds));
        }
    }

    /// <summary>The publication <paramref name="weeksLater"/> weeks after the first, from counts dated from its first week.</summary>
    private static JobMarketPublication Build(int weeksLater, IEnumerable<DatedCount> counts)
    {
        var now = Now.AddDays(7 * weeksLater);
        var weeks = InsightWeeks.NewestCompleteAt(now, Calendar);
        return JobMarketPublicationBuilder.Build(now, weeks,
            counts.Where(c => c.Count > 0)
                .Select(c => (c, Week: weeks.Index().FirstOrDefault(w => w.Item.StartDate == FirstMonday.AddDays(7 * c.Week), (-1, null!)).Item1))
                .Where(x => x.Week >= 0)
                .Select(x => new NewAdCount(x.Week, x.c.Region, x.c.Group, Remote: false, x.c.Count)),
            InsightsTestData.Taxonomy);
    }

    private sealed record DatedCount(int Week, string Region, string Group, int Count);
}
