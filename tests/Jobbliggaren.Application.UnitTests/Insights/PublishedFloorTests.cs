using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Infrastructure.Time;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Insights.InsightsTestData;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>
/// The privacy floor (security-auditor 2026-10-18, #2090) read from the outside: a reader takes everything that is
/// published, knows every way the figures add up, and tries to work out a count of 1 to 9. The reader here shares no code
/// with the suppression. The period is followed by zero to three weeks outside it.
/// </summary>
public class PublishedFloorTests
{
    private const int RegionCount = 5;
    private const int GroupCount = 8;

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 40)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void EveryPublishedNumber_IsTheTrueCountAndAtLeastTen(int seed)
    {
        var weeksAfter = seed % 4;
        var publication = RandomPublication(new Random(seed), out var truth, weeksAfter);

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
        var weeksAfter = seed % 4;
        var publication = RandomPublication(new Random(seed), out var truth, weeksAfter);
        truth.Values.Count(count => count is > 0 and < 10).ShouldBeGreaterThan(5, "the table must hold something to hide");

        var known = Published(publication);
        var determined = SolvedByElimination(known, truth.Keys, weeksAfter);

        determined.Where(name => truth[name] is > 0 and < 10).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void NoSmallCount_IsNarrowedByTheLabelsAndSumsTogether(int seed)
    {
        var weeksAfter = seed % 4;
        var publication = RandomPublication(new Random(seed), out var truth, weeksAfter);

        var highest = HighestPossible(Published(publication), truth.Keys, weeksAfter);

        foreach (var (name, count) in truth.Where(cell => cell.Value is > 0 and < 10))
            highest[name].ShouldBeGreaterThanOrEqualTo(9, $"{name} holds {count}");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void ASmallCount_HasTheWholeRangeThatTheLabelsGive(int seed)
    {
        var weeksAfter = seed % 4;
        var publication = RandomPublication(new Random(seed), out var truth, weeksAfter);

        var exact = Published(publication).Where(c => c.Value.State == CellState.Exact).Select(c => c.Key).ToHashSet();
        var withNumbers = new Reader(truth, exact, weeksAfter, knowsEveryLabel: true);
        var labelsOnly = new Reader(truth, [], weeksAfter, knowsEveryLabel: true);

        exact.Count.ShouldBeGreaterThan(20);
        foreach (var (name, count) in truth.Where(cell => cell.Value is > 0 and < 10))
            withNumbers.RangeOf(name).ShouldBe(labelsOnly.RangeOf(name), $"{name} holds {count}");
    }

    [Fact]
    public void ANearlyEmptyTable_IsPublishedWithTheWholeRangeThatTheLabelsGive_OrNotAtAll()
    {
        const int tables = 1500;
        var (refused, small) = (0, 0);
        for (var seed = 1; seed <= tables; seed++)
        {
            var counts = SparseCounts(new Random(seed));
            JobMarketPublication publication;
            try
            {
                publication = Build(counts);
            }
            catch (SmallCountExposedException)
            {
                refused++;
                continue;
            }

            var truth = TrueCells(counts, weeksAfter: 0);
            var published = Published(publication).Where(c => c.Value.State == CellState.Exact).Select(c => c.Key).ToHashSet();
            var withNumbers = new Reader(truth, published, weeksAfter: 0);
            var labelsOnly = new Reader(truth, [], weeksAfter: 0);

            // The same question when a small count may be ten as well: do the numbers show that hidden cells are fewer
            // than ten together?
            var tenWithNumbers = new Reader(truth, published, weeksAfter: 0, highest: 10);
            var tenLabelsOnly = new Reader(truth, [], weeksAfter: 0, highest: 10);
            foreach (var (name, count) in truth.Where(cell => cell.Value is > 0 and < 10))
            {
                small++;
                withNumbers.RangeOf(name).ShouldBe(labelsOnly.RangeOf(name), $"seed {seed}: {name} holds {count}");
                tenWithNumbers.RangeOf(name).High.ShouldBe(tenLabelsOnly.RangeOf(name).High, $"seed {seed}: {name} holds {count}");
            }
        }

        small.ShouldBeGreaterThan(10_000);
        refused.ShouldBeLessThan(tables / 100);
    }

    [Fact]
    public void AMissingGroup_CanBeAnythingToAReader_SoTheWeeksDoNotGiveASmallCountAway()
    {
        // security-auditor 2026-12-24: l0 has 30 - 10 = 20 in week 11 and l1 has 0, l2 is hidden with at least ten, and the
        // country has 31. That left 0 or 1 for the ads without a län, because no group was allowed to be under ten.
        List<NewAdCount> counts =
        [
            new(8, null, "g0", false, 10),
            new(9, "l0", "g3", false, 10), new(9, "l1", "g3", false, 2), new(9, "l1", "g0", false, 9),
            new(9, null, "g2", false, 18),
            new(10, null, "g3", false, 7), new(10, null, "g1", false, 3),
            new(11, "l0", "g2", false, 10), new(11, "l0", "g1", false, 10), new(11, "l2", "g1", false, 10),
            new(11, null, "g3", false, 1),
        ];

        var published = Published(Build(counts)).Where(c => c.Value.State == CellState.Exact).Select(c => c.Key).ToHashSet();

        published.ShouldContain("week 11");
        new Reader(TrueCells(counts, weeksAfter: 0), published, weeksAfter: 0).RangeOf("- week 11").ShouldBe((0, 9));
    }

    [Fact]
    public void ATableThatCannotKeepThePromise_IsNotPublished()
    {
        // Eleven ads in all. The week says 11 whatever the period does, and l0 is labelled under ten, so at least two of the
        // ads have a group: one more than the labels say.
        List<NewAdCount> counts =
            [new(10, "l0", null, false, 3), new(10, "l2", "g3", false, 2), new(10, null, "g3", false, 6)];

        Should.Throw<SmallCountExposedException>(() => Build(counts));
    }

    /// <summary>Few ads in few län and groups, with weeks that are nearly empty, all in the period.</summary>
    private static List<NewAdCount> SparseCounts(Random random)
    {
        var counts = new List<NewAdCount>();
        for (var week = 8; week < 12; week++)
        {
            var scale = random.Next(3) switch { 0 => 4.5, 1 => 15, _ => 30 };
            foreach (var region in (string?[])["l0", "l1", "l2", null])
            {
                if (random.Next(3) == 0)
                    continue;

                foreach (var group in (string?[])["g0", "g1", "g2", "g3", null])
                {
                    if (random.Next(2) == 0)
                        continue;

                    var count = (int)(random.NextDouble() * random.NextDouble() * scale);
                    if (count > 0)
                        counts.Add(new NewAdCount(week, region, group, random.Next(5) == 0, count));
                }
            }
        }

        return counts;
    }

    /// <summary>A plausible table: two large län and three small, groups of very different size, and a few remote ads.</summary>
    internal static JobMarketPublication RandomPublication(
        Random random, out Dictionary<string, int> truth, int weeksAfter = 0)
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

        truth = TrueCells(counts, weeksAfter);
        return Build(counts, weeksAfter);
    }

    private static JobMarketPublication Build(IEnumerable<NewAdCount> counts, int weeksAfter = 0)
    {
        var taxonomy = TaxonomyOf(
            Enumerable.Range(0, RegionCount).Select(l => (Region(l)!, $"Län {l}")),
            [.. Enumerable.Range(0, GroupCount).Select(g => (Group(g)!, $"Grupp {g}"))]);
        var now = Now.AddDays(7 * weeksAfter);
        return JobMarketPublicationBuilder.Build(
            now, InsightWeeks.NewestCompleteAt(now, new SwedishCalendar()), counts, taxonomy);
    }

    private static bool IsInPeriod(int week, int weeksAfter) => week >= 8 - weeksAfter && week < 12 - weeksAfter;

    private static string? Region(int l) => l == RegionCount ? null : $"l{l}";

    private static string? Group(int g) => g == GroupCount ? null : $"g{g}";

    private static Dictionary<string, int> TrueCells(List<NewAdCount> counts, int weeksAfter)
    {
        var cells = new Dictionary<string, int>();
        foreach (var name in Sums(weeksAfter).SelectMany(s => (string[])[s.Total, .. s.Parts]))
            cells[name] = 0;

        foreach (var c in counts)
        {
            var l = c.RegionConceptId ?? "-";
            var g = c.OccupationGroupConceptId ?? "-";
            var place = c.Remote ? "remote" : "onsite";
            cells[$"week {c.Week}"] += c.Count;
            cells[$"{place} {c.Week}"] += c.Count;
            cells[$"{l} week {c.Week}"] += c.Count;
            if (!IsInPeriod(c.Week, weeksAfter))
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
    private static IEnumerable<(string Total, string[] Parts)> Sums(int weeksAfter)
    {
        string[] regions = [.. Enumerable.Range(0, RegionCount + 1).Select(l => Region(l) ?? "-")];
        string[] groups = [.. Enumerable.Range(0, GroupCount + 1).Select(g => Group(g) ?? "-")];
        int[] period = [.. Enumerable.Range(8 - weeksAfter, 4)];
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
        Dictionary<string, InsightCellDto> published, IEnumerable<string> names, int weeksAfter)
    {
        var unknown = names.Where(n => !published.TryGetValue(n, out var cell) || cell.State != CellState.Exact).ToArray();
        var column = unknown.Select((name, i) => (name, i)).ToDictionary(c => c.name, c => c.i);
        var rows = Sums(weeksAfter).Select(sum =>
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
        Dictionary<string, InsightCellDto> published, IEnumerable<string> names, int weeksAfter)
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

        var sums = Sums(weeksAfter).ToList();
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

    /// <summary>
    /// Knows the numbers it is given, the labels that are published and which counts are zero. One that knows every label also
    /// knows which of the missing groups hold fewer than ten. Finds the range of a cell, up to <c>highest</c>, as a largest flow: each
    /// cell runs from one sum to another, between the lowest and the highest count the reader allows it.
    /// </summary>
    private sealed class Reader
    {
        private const int Unbounded = 100_000;
        private readonly int _highest;
        private readonly Dictionary<string, (int From, int To, int Value, int Low, int High)> _cells = [];
        private readonly Dictionary<string, int> _sums = [];

        public Reader(
            Dictionary<string, int> truth, HashSet<string> numbers, int weeksAfter, bool knowsEveryLabel = false, int highest = 9)
        {
            _highest = highest;
            foreach (var (name, count) in truth)
            {
                var (from, to) = Ends(name, weeksAfter);
                var hasLabel = knowsEveryLabel || HasLabel(name);
                var (low, high) = numbers.Contains(name) || count == 0 ? (count, count)
                    : !hasLabel ? (0, Unbounded)
                    : count < 10 ? (0, highest) : (10, Unbounded);
                _cells[name] = (Sum(from), Sum(to), count, low, high);
            }
        }

        public (int Low, int High) RangeOf(string name)
        {
            var cell = _cells[name];
            return (cell.Value - Flow(name, cell.From, cell.To, cell.Value - cell.Low),
                cell.Value + Flow(name, cell.To, cell.From, Math.Min(cell.High, _highest) - cell.Value));
        }

        private static bool HasLabel(string name) =>
            name.Contains("week", StringComparison.Ordinal)
            || name.StartsWith("remote", StringComparison.Ordinal)
            || (name.EndsWith("period", StringComparison.Ordinal) && !name.StartsWith("onsite", StringComparison.Ordinal));

        private int Sum(string name) => _sums.TryGetValue(name, out var sum) ? sum : _sums[name] = _sums.Count;

        private static (string From, string To) Ends(string name, int weeksAfter)
        {
            var parts = name.Split(' ');
            var week = int.TryParse(parts[^1], out var w) ? w : -1;
            var alone = !IsInPeriod(week, weeksAfter);
            return parts switch
            {
                ["period"] => ("out", "in"),
                ["week", _] => ($"into {week}", $"of {week}"),
                [_, "week", _] => (alone ? "outside" : $"{parts[0]} total", $"into {week}"),
                ["remote" or "onsite", "period"] => (parts[0], "out"),
                ["remote" or "onsite", _] => ($"of {week}", alone ? "outside" : parts[0]),
                [_, "period"] => ($"{parts[0]} groups", $"{parts[0]} total"),
                ["all", _] => ("in", $"group {parts[1]}"),
                _ => ($"group {parts[1]}", $"{parts[0]} groups"),
            };
        }

        private int Flow(string except, int start, int end, int wanted)
        {
            var room = new int[_sums.Count, _sums.Count];
            foreach (var cell in _cells.Where(c => c.Key != except).Select(c => c.Value))
            {
                room[cell.From, cell.To] += cell.High - cell.Value;
                room[cell.To, cell.From] += cell.Value - cell.Low;
            }

            var flow = 0;
            while (flow < wanted && Step(wanted - flow) is > 0 and var step)
                flow += step;

            return flow;

            int Step(int most)
            {
                var cameFrom = Enumerable.Repeat(-1, _sums.Count).ToArray();
                cameFrom[start] = start;
                var open = new Queue<int>([start]);
                while (cameFrom[end] < 0 && open.TryDequeue(out var at))
                {
                    for (var next = 0; next < _sums.Count; next++)
                    {
                        if (cameFrom[next] >= 0 || room[at, next] == 0)
                            continue;

                        cameFrom[next] = at;
                        open.Enqueue(next);
                    }
                }

                if (cameFrom[end] < 0)
                    return 0;

                for (var at = end; at != start; at = cameFrom[at])
                    most = Math.Min(most, room[cameFrom[at], at]);

                for (var at = end; at != start; at = cameFrom[at])
                {
                    room[cameFrom[at], at] -= most;
                    room[at, cameFrom[at]] += most;
                }

                return most;
            }
        }
    }
}
