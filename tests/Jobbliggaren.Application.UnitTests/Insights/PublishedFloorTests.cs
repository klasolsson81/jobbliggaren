using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Insights.InsightsTestData;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>
/// The privacy floor (security-auditor 2026-10-18, #2090) read from the outside: a reader takes everything that is
/// published, knows every way the figures add up, and tries to work out a count of 1 to 9. The reader here shares no code
/// with the suppression.
/// </summary>
public class PublishedFloorTests
{
    private const int RegionCount = 5;
    private const int GroupCount = 8;
    private const int FirstPeriodWeek = 8;

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 40)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void EveryPublishedNumber_IsTheTrueCountAndAtLeastTen(int seed)
    {
        var publication = RandomPublication(new Random(seed), out var truth);

        var known = Published(publication);

        known.Values.ShouldAllBe(cell => cell.State != CellState.Exact || cell.Value >= 10);
        foreach (var (name, cell) in known)
        {
            if (cell.State == CellState.Exact)
                cell.Value.ShouldBe(truth[name], name);
            else
                (cell.State == CellState.BelowThreshold).ShouldBe(truth[name] < 10, name);
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void NoSmallCount_FollowsFromThePublishedSums(int seed)
    {
        var publication = RandomPublication(new Random(seed), out var truth);
        truth.Values.Count(count => count is > 0 and < 10).ShouldBeGreaterThan(5, "the table must hold something to hide");

        var known = Published(publication);
        var determined = SolvedByElimination(known, truth.Keys);

        determined.Where(name => truth[name] is > 0 and < 10).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void NoSmallCount_IsNarrowedByTheLabelsAndSumsTogether(int seed)
    {
        var publication = RandomPublication(new Random(seed), out var truth);

        var highest = HighestPossible(Published(publication), truth.Keys);

        foreach (var (name, count) in truth.Where(cell => cell.Value is > 0 and < 10))
            highest[name].ShouldBeGreaterThanOrEqualTo(9, $"{name} holds {count}");
    }

    /// <summary>A plausible table: two large län and three small, groups of very different size, and a few remote ads.</summary>
    internal static JobMarketPublication RandomPublication(Random random, out Dictionary<string, int> truth)
    {
        double[] regionWeight = [12, 6, 1, 0.6, 0.3, 0.5];
        var counts = new List<NewAdCount>();
        for (var week = 0; week < 12; week++)
        {
            for (var l = 0; l <= RegionCount; l++)
            {
                for (var g = 0; g <= GroupCount; g++)
                {
                    foreach (var remote in new[] { false, true })
                    {
                        var expected = regionWeight[l] * 8 / (1 + g) * (remote ? 0.05 : 1);
                        var count = (int)Math.Round(expected * random.NextDouble() * 1.5);
                        if (count > 0)
                            counts.Add(new NewAdCount(week, Region(l), Group(g), remote, count));
                    }
                }
            }
        }

        truth = TrueCells(counts);
        var taxonomy = TaxonomyOf(
            Enumerable.Range(0, RegionCount).Select(l => (Region(l)!, $"Län {l}")),
            [.. Enumerable.Range(0, GroupCount).Select(g => (Group(g)!, $"Grupp {g}"))]);
        return JobMarketPublicationBuilder.Build(Now, Weeks, counts, taxonomy);
    }

    private static string? Region(int l) => l == RegionCount ? null : $"l{l}";

    private static string? Group(int g) => g == GroupCount ? null : $"g{g}";

    private static Dictionary<string, int> TrueCells(List<NewAdCount> counts)
    {
        var cells = new Dictionary<string, int>();
        foreach (var name in Sums().SelectMany(s => (string[])[s.Total, .. s.Parts]))
            cells[name] = 0;

        foreach (var c in counts)
        {
            var l = c.RegionConceptId ?? "-";
            var g = c.OccupationGroupConceptId ?? "-";
            var place = c.Remote ? "remote" : "onsite";
            cells[$"week {c.Week}"] += c.Count;
            cells[$"{place} {c.Week}"] += c.Count;
            cells[$"{l} week {c.Week}"] += c.Count;
            if (c.Week < FirstPeriodWeek)
                continue;

            cells["period"] += c.Count;
            cells[$"{place} period"] += c.Count;
            cells[$"{l} period"] += c.Count;
            cells[$"all {g}"] += c.Count;
            cells[$"{l} {g}"] += c.Count;
        }

        return cells;
    }

    /// <summary>Every way the figures add up, the sums that follow from the others included.</summary>
    private static IEnumerable<(string Total, string[] Parts)> Sums()
    {
        string[] regions = [.. Enumerable.Range(0, RegionCount + 1).Select(l => Region(l) ?? "-")];
        string[] groups = [.. Enumerable.Range(0, GroupCount + 1).Select(g => Group(g) ?? "-")];
        int[] period = [.. Enumerable.Range(FirstPeriodWeek, 4)];
        for (var week = 0; week < 12; week++)
        {
            var w = week;
            yield return ($"week {w}", [.. regions.Select(l => $"{l} week {w}")]);
            yield return ($"week {w}", [$"remote {w}", $"onsite {w}"]);
        }

        yield return ("period", [.. period.Select(w => $"week {w}")]);
        yield return ("remote period", [.. period.Select(w => $"remote {w}")]);
        yield return ("onsite period", [.. period.Select(w => $"onsite {w}")]);
        yield return ("period", ["remote period", "onsite period"]);
        yield return ("period", [.. regions.Select(l => $"{l} period")]);
        yield return ("period", [.. groups.Select(g => $"all {g}")]);
        foreach (var l in regions)
        {
            yield return ($"{l} period", [.. period.Select(w => $"{l} week {w}")]);
            yield return ($"{l} period", [.. groups.Select(g => $"{l} {g}")]);
        }

        foreach (var g in groups)
            yield return ($"all {g}", [.. regions.Select(l => $"{l} {g}")]);
    }

    private static Dictionary<string, InsightCellDto> Published(JobMarketPublication publication)
    {
        var insights = publication.Insights;
        var cells = new Dictionary<string, InsightCellDto>
        {
            ["period"] = insights.National.Period.NewAds,
            ["remote period"] = insights.National.Period.RemoteAds,
            ["- period"] = insights.UnspecifiedRegion.Period,
        };
        for (var w = 0; w < 12; w++)
        {
            cells[$"week {w}"] = insights.National.Weekly[w].NewAds;
            cells[$"remote {w}"] = insights.National.Weekly[w].RemoteAds;
            cells[$"- week {w}"] = insights.UnspecifiedRegion.Weekly[w];
            foreach (var region in insights.Regions)
                cells[$"{region.ConceptId} week {w}"] = region.Weekly[w];
        }

        foreach (var region in insights.Regions)
            cells[$"{region.ConceptId} period"] = region.Period;

        foreach (var count in publication.OccupationGroupCounts)
        {
            cells[$"{count.RegionConceptId ?? "all"} {count.OccupationGroupConceptId}"] =
                InsightCellDto.Of(CellState.Exact, count.NewAds);
        }

        return cells;
    }

    /// <summary>Solves the sums as linear equations and names every unpublished cell they leave with a single value.</summary>
    private static List<string> SolvedByElimination(
        Dictionary<string, InsightCellDto> published, IEnumerable<string> names)
    {
        var unknown = names.Where(n => !published.TryGetValue(n, out var cell) || cell.State != CellState.Exact).ToArray();
        var column = unknown.Select((name, i) => (name, i)).ToDictionary(c => c.name, c => c.i);
        var rows = Sums().Select(sum =>
        {
            var row = new double[unknown.Length];
            if (column.TryGetValue(sum.Total, out var total))
                row[total] -= 1;
            foreach (var part in sum.Parts.Where(column.ContainsKey))
                row[column[part]] += 1;
            return row;
        }).ToList();

        // Reduced row echelon form. A row left with one unknown gives that unknown away.
        var done = 0;
        for (var c = 0; c < unknown.Length && done < rows.Count; c++)
        {
            var pivot = Enumerable.Range(done, rows.Count - done).MaxBy(r => Math.Abs(rows[r][c]));
            if (Math.Abs(rows[pivot][c]) < 1e-9)
                continue;

            (rows[done], rows[pivot]) = (rows[pivot], rows[done]);
            var scale = rows[done][c];
            for (var i = 0; i < unknown.Length; i++)
                rows[done][i] /= scale;

            for (var r = 0; r < rows.Count; r++)
            {
                var factor = rows[r][c];
                if (r == done || Math.Abs(factor) < 1e-9)
                    continue;

                for (var i = 0; i < unknown.Length; i++)
                    rows[r][i] -= factor * rows[done][i];
            }

            done++;
        }

        return [.. rows
            .Select(row => Enumerable.Range(0, unknown.Length).Where(i => Math.Abs(row[i]) > 1e-9).ToArray())
            .Where(left => left.Length == 1)
            .Select(left => unknown[left[0]])];
    }

    /// <summary>Tightens the range of every cell from the labels and the sums until nothing moves.</summary>
    private static Dictionary<string, long> HighestPossible(
        Dictionary<string, InsightCellDto> published, IEnumerable<string> names)
    {
        const long unbounded = 1_000_000;
        var low = new Dictionary<string, long>();
        var high = new Dictionary<string, long>();
        foreach (var name in names)
        {
            (low[name], high[name]) = published.GetValueOrDefault(name) switch
            {
                { State: CellState.Exact, Value: { } value } => (value, value),
                { State: CellState.BelowThreshold } => (0, 9),
                { State: CellState.Withheld } => (10, unbounded),
                _ => (0L, unbounded),
            };
        }

        var sums = Sums().ToList();
        var moved = true;
        while (moved)
        {
            moved = false;
            foreach (var (total, parts) in sums)
            {
                var (lowParts, highParts) = (parts.Sum(p => low[p]), parts.Sum(p => high[p]));
                Tighten(total, lowParts, highParts);
                foreach (var part in parts)
                    Tighten(part, low[total] - (highParts - high[part]), high[total] - (lowParts - low[part]));
            }
        }

        return high;

        void Tighten(string name, long atLeast, long atMost)
        {
            if (atLeast > low[name])
                (low[name], moved) = (atLeast, true);
            if (atMost < high[name])
                (high[name], moved) = (atMost, true);
        }
    }
}
