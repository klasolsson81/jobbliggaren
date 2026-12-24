using System.Globalization;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;

namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>
/// Turns the true counts into what may be published (ADR 0212). Pure and deterministic: the same counts, weeks and taxonomy
/// give the same publication.
/// </summary>
/// <remarks>
/// Every count that can be worked out is a cell, also those no surface shows: ads without a län, ads without an occupation
/// group and ads that are not remote. The cells form one closed chain of balances, period total → groups → län × group →
/// län → län × week → week → remote or not → period total, which <see cref="SmallCellSuppression"/> reads as a network. The
/// sums <c>P = Σ P(l)</c> and <c>P = Σ N(w)</c> follow from the chain, so they need no balance of their own. A hidden group
/// cell, and the ads that are not remote, are the cells a reader sees no label for.
/// </remarks>
public static class JobMarketPublicationBuilder
{
    public const int TopOccupationGroups = 10;

    private static readonly StringComparer SwedishOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("sv-SE"), CompareOptions.None);

    public static JobMarketPublication Build(
        DateTimeOffset computedAt,
        IReadOnlyList<InsightWeekDto> weeks,
        IEnumerable<NewAdCount> counts,
        TaxonomyTreeDto taxonomy)
    {
        ArgumentNullException.ThrowIfNull(weeks);
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(taxonomy);

        var regions = InSwedishOrder(taxonomy.Regions.Select(r => new Concept(r.ConceptId, r.Label)));
        var groups = InSwedishOrder(taxonomy.OccupationFields
            .SelectMany(f => f.OccupationGroups)
            .Select(g => new Concept(g.ConceptId, g.Label)));

        var periodStart = InsightWeeks.PeriodStartIn(weeks);
        var table = new Table(weeks.Count, periodStart, regions, groups, counts);

        var insights = new JobMarketInsightsDto(
            ToWholeSeconds(computedAt),
            weeks,
            new InsightPeriodDto(
                weeks[periodStart].StartDate, weeks[periodStart + InsightWeeks.InPeriod - 1].EndDate, InsightWeeks.InPeriod),
            new NationalInsightsDto(
                [.. weeks.Select((_, w) => new NationalCountsDto(table.Week(w), table.RemoteWeek(w)))],
                new NationalCountsDto(table.Period, table.RemotePeriod),
                Top(table.NationalGroups())),
            [.. regions.Select((region, l) => new RegionInsightsDto(
                region.ConceptId, region.Name, table.RegionWeeks(l), table.RegionPeriod(l), Top(table.RegionGroups(l))))],
            new UnspecifiedRegionInsightsDto(table.RegionWeeks(regions.Count), table.RegionPeriod(regions.Count)));

        return new JobMarketPublication(
            insights,
            [
                .. table.NationalGroups().Select(g => ToCount(region: null, g)),
                .. regions.SelectMany((region, l) => table.RegionGroups(l).Select(g => ToCount(region, g))),
            ]);
    }

    private static IReadOnlyList<OccupationGroupInsightDto> Top(IEnumerable<GroupCount> groups) =>
        [.. groups.Take(TopOccupationGroups).Select(g => new OccupationGroupInsightDto(
            g.Group.ConceptId,
            g.Group.Name,
            g.Count,
            !OccupationGroupsWithoutPublicFilter.ConceptIds.Contains(g.Group.ConceptId)))];

    private static OccupationGroupCountDto ToCount(Concept? region, GroupCount g) =>
        new(region?.ConceptId, region?.Name, g.Group.ConceptId, g.Group.Name, g.Count);

    // A concept the taxonomy lists twice keeps its first name.
    private static List<Concept> InSwedishOrder(IEnumerable<Concept> concepts) =>
        [.. concepts
            .DistinctBy(c => c.ConceptId, StringComparer.Ordinal)
            .OrderBy(c => c.Name, SwedishOrder)
            .ThenBy(c => c.ConceptId, StringComparer.Ordinal)];

    private static DateTime ToWholeSeconds(DateTimeOffset instant) =>
        new(instant.UtcTicks - instant.UtcTicks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    private sealed record Concept(string ConceptId, string Name);

    private sealed record GroupCount(Concept Group, int Count);

    /// <summary>The true counts, their totals and the decided state of each. Only <see cref="InsightCellDto"/>s and
    /// exact group counts come out.</summary>
    private sealed class Table
    {
        // The balances of the chain. A week that is counted alone has no län or remote total to enter, so its ends meet in
        // Outside.
        private const int Outside = 0;
        private const int PeriodIn = 1;
        private const int PeriodOut = 2;
        private const int RemoteTotal = 3;
        private const int OnSiteTotal = 4;
        private const int FirstOfTheRest = 5;

        private readonly IReadOnlyList<Concept> _groups;
        private readonly int _noRegion;
        private readonly Surface _weeks = new();
        private readonly Surface _inPeriod = new();

        private readonly int[] _week;
        private readonly int[] _remoteWeek;
        private readonly int _period;
        private readonly int _remotePeriod;
        private readonly int[,] _regionWeek;
        private readonly int[] _regionPeriod;
        private readonly int[] _group;
        private readonly int[,] _regionGroup;

        public Table(
            int weekCount,
            int periodStart,
            IReadOnlyList<Concept> regions,
            IReadOnlyList<Concept> groups,
            IEnumerable<NewAdCount> counts)
        {
            _groups = groups;
            _noRegion = regions.Count;
            var noGroup = groups.Count;
            var periodEnd = periodStart + InsightWeeks.InPeriod;

            var week = new int[weekCount];
            var remoteWeek = new int[weekCount];
            var regionWeek = new int[_noRegion + 1, weekCount];
            var regionGroup = new int[_noRegion + 1, noGroup + 1];

            var regionIndex = IndexOf(regions);
            var groupIndex = IndexOf(groups);
            foreach (var c in counts)
            {
                var l = regionIndex.GetValueOrDefault(c.RegionConceptId ?? string.Empty, _noRegion);
                var g = groupIndex.GetValueOrDefault(c.OccupationGroupConceptId ?? string.Empty, noGroup);

                week[c.Week] += c.Count;
                regionWeek[l, c.Week] += c.Count;
                if (c.Remote)
                    remoteWeek[c.Week] += c.Count;
                if (c.Week >= periodStart && c.Week < periodEnd)
                    regionGroup[l, g] += c.Count;
            }

            var next = FirstOfTheRest;
            var groupBalance = Balances(noGroup + 1, ref next);
            var regionIn = Balances(_noRegion + 1, ref next);
            var regionOut = Balances(_noRegion + 1, ref next);
            var weekIn = Balances(weekCount, ref next);
            var weekOut = Balances(weekCount, ref next);

            _week = new int[weekCount];
            _remoteWeek = new int[weekCount];
            _regionWeek = new int[_noRegion + 1, weekCount];
            _regionPeriod = new int[_noRegion + 1];
            _group = new int[noGroup + 1];
            _regionGroup = new int[_noRegion + 1, noGroup + 1];

            // Every week is decided alone, so it is published the same way before, in and after its period. If the period had
            // a say, a number withheld for its sake would come out exact in the publication where the week stands outside it.
            var onSiteWeek = new int[weekCount];
            for (var w = 0; w < weekCount; w++)
            {
                _week[w] = _weeks.Add(week[w], weekIn[w], weekOut[w]);
                _remoteWeek[w] = _weeks.Add(remoteWeek[w], weekOut[w], Outside);
                onSiteWeek[w] = _weeks.Add(week[w] - remoteWeek[w], weekOut[w], Outside, hasLabel: false);
                for (var l = 0; l <= _noRegion; l++)
                    _regionWeek[l, w] = _weeks.Add(regionWeek[l, w], Outside, weekIn[w]);
            }

            _weeks.Decide(next);

            for (var w = periodStart; w < periodEnd; w++)
            {
                _inPeriod.Add(week[w], weekIn[w], weekOut[w], _weeks.StateOf(_week[w]));
                _inPeriod.Add(remoteWeek[w], weekOut[w], RemoteTotal, _weeks.StateOf(_remoteWeek[w]));
                _inPeriod.Add(week[w] - remoteWeek[w], weekOut[w], OnSiteTotal, _weeks.StateOf(onSiteWeek[w]), hasLabel: false);
                for (var l = 0; l <= _noRegion; l++)
                    _inPeriod.Add(regionWeek[l, w], regionOut[l], weekIn[w], _weeks.StateOf(_regionWeek[l, w]));
            }

            var period = week[periodStart..periodEnd].Sum();
            var remotePeriod = remoteWeek[periodStart..periodEnd].Sum();
            _period = _inPeriod.Add(period, PeriodOut, PeriodIn);
            _remotePeriod = _inPeriod.Add(remotePeriod, RemoteTotal, PeriodOut);
            _inPeriod.Add(period - remotePeriod, OnSiteTotal, PeriodOut, hasLabel: false);

            for (var l = 0; l <= _noRegion; l++)
                _regionPeriod[l] = _inPeriod.Add(Enumerable.Range(0, noGroup + 1).Sum(g => regionGroup[l, g]), regionIn[l], regionOut[l]);

            for (var g = 0; g <= noGroup; g++)
            {
                _group[g] = _inPeriod.Add(Enumerable.Range(0, _noRegion + 1).Sum(l => regionGroup[l, g]), PeriodIn, groupBalance[g], hasLabel: false);
                for (var l = 0; l <= _noRegion; l++)
                    _regionGroup[l, g] = _inPeriod.Add(regionGroup[l, g], groupBalance[g], regionIn[l], hasLabel: false);
            }

            _inPeriod.Decide(next);
        }

        public InsightCellDto Period => _inPeriod.Publish(_period);

        public InsightCellDto RemotePeriod => _inPeriod.Publish(_remotePeriod);

        public InsightCellDto Week(int w) => _weeks.Publish(_week[w]);

        public InsightCellDto RemoteWeek(int w) => _weeks.Publish(_remoteWeek[w]);

        public InsightCellDto RegionPeriod(int l) => _inPeriod.Publish(_regionPeriod[l]);

        public IReadOnlyList<InsightCellDto> RegionWeeks(int l) =>
            [.. Enumerable.Range(0, _week.Length).Select(w => _weeks.Publish(_regionWeek[l, w]))];

        public IEnumerable<GroupCount> NationalGroups() => Published(g => _group[g]);

        public IEnumerable<GroupCount> RegionGroups(int l) => Published(g => _regionGroup[l, g]);

        // The groups arrive in Swedish order and the sort is stable, so equal counts keep it.
        private IEnumerable<GroupCount> Published(Func<int, int> cellOf) =>
            Enumerable.Range(0, _groups.Count)
                .Where(g => _inPeriod.StateOf(cellOf(g)) == CellState.Exact)
                .Select(g => new GroupCount(_groups[g], _inPeriod.CountOf(cellOf(g))))
                .OrderByDescending(g => g.Count);

        private static int[] Balances(int count, ref int next)
        {
            var first = next;
            next += count;
            return [.. Enumerable.Range(first, count)];
        }

        private static Dictionary<string, int> IndexOf(IReadOnlyList<Concept> concepts) =>
            concepts.Select((c, i) => (c.ConceptId, i)).ToDictionary(c => c.ConceptId, c => c.i, StringComparer.Ordinal);
    }

    /// <summary>Cells that are decided together.</summary>
    private sealed class Surface
    {
        private readonly List<CountedCell> _cells = [];
        private IReadOnlyList<CellState> _states = [];

        /// <returns>The index of the cell, for the other members.</returns>
        public int Add(int count, int from, int to, CellState? decided = null, bool hasLabel = true)
        {
            _cells.Add(new CountedCell(count, from, to, decided, hasLabel));
            return _cells.Count - 1;
        }

        public void Decide(int balanceCount) => _states = SmallCellSuppression.Decide(balanceCount, _cells);

        public CellState StateOf(int cell) => _states[cell];

        public int CountOf(int cell) => _cells[cell].Count;

        public InsightCellDto Publish(int cell) => InsightCellDto.Of(_states[cell], _cells[cell].Count);
    }
}
