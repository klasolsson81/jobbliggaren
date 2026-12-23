using Jobbliggaren.Application.JobAds.Publication;

namespace Jobbliggaren.Application.JobAds.Listing;

/// <summary>
/// The public catalogue's filter over one snapshot (#2394, ADR 0176): which of its ads a <see cref="PublicJobAdFilter"/>
/// admits, and how many ads stand behind each option. One pass over the snapshot's ads answers both, so a filtered page
/// costs the database nothing beyond its own twenty rows (ADR 0064, rule (d)).
/// </summary>
/// <remarks>
/// The rules are the ones <c>/jobb</c> and <c>/junior</c> compose in SQL (<c>JobAdSearchComposition.ApplyListedFilter</c>
/// and <c>ExcludeDimension</c>), stated a second time because memory cannot run that composition:
/// <c>CatalogueFilterParityTests</c> holds the two equal on Postgres, axis by axis.
/// </remarks>
internal sealed class ListedJobAdFilterIndex
{
    private readonly IReadOnlyList<Guid> _ids;
    private readonly bool[] _remote;
    private readonly Axis _municipalities;
    private readonly Axis _regions;
    private readonly Axis _occupationGroups;
    private readonly Axis _employmentTypes;
    private readonly Axis _worktimeExtents;

    /// <param name="ids">The catalogue's order.</param>
    /// <param name="rows">The same ads in the same order.</param>
    public ListedJobAdFilterIndex(IReadOnlyList<Guid> ids, IReadOnlyList<ListedJobAdRow> rows)
    {
        _ids = ids;
        _remote = [.. rows.Select(row => row.Remote)];
        _municipalities = new Axis(rows, row => row.MunicipalityConceptId);
        _regions = new Axis(rows, row => row.RegionConceptId);
        _occupationGroups = new Axis(rows, row => row.OccupationGroupConceptId);
        _employmentTypes = new Axis(rows, row => row.EmploymentTypeConceptId);
        _worktimeExtents = new Axis(rows, row => row.WorktimeExtentConceptId);
    }

    public ListedJobAdSelection Select(PublicJobAdFilter filter, int skip, int take)
    {
        var municipality = _municipalities.CodeOf(filter.Municipality);
        var region = _regions.CodeOf(filter.Region);
        var occupationGroup = _occupationGroups.CodeOf(filter.OccupationGroup);
        var employmentType = _employmentTypes.CodeOf(filter.EmploymentType);
        var worktimeExtent = _worktimeExtents.CodeOf(filter.WorktimeExtent);
        var anyPlace = filter is { Municipality: null, Region: null, Remote: false };

        var municipalities = _municipalities.NewCounts();
        var regions = _regions.NewCounts();
        var occupationGroups = _occupationGroups.NewCounts();
        var employmentTypes = _employmentTypes.NewCounts();
        var worktimeExtents = _worktimeExtents.NewCounts();
        var remote = 0;
        var admitted = 0;
        var page = new List<Guid>(take);

        for (var i = 0; i < _ids.Count; i++)
        {
            // Kommun, län and distans are one axis and widen each other; the other three narrow.
            var inPlace = anyPlace
                || (filter.Remote && _remote[i])
                || _municipalities.Codes[i] == municipality
                || _regions.Codes[i] == region;
            var inGroup = Admits(occupationGroup, _occupationGroups.Codes[i]);
            var inEmployment = Admits(employmentType, _employmentTypes.Codes[i]);
            var inWorktime = Admits(worktimeExtent, _worktimeExtents.Codes[i]);

            // An option is counted under every axis but its own.
            if (inGroup && inEmployment && inWorktime)
            {
                Axis.Count(municipalities, _municipalities.Codes[i]);
                Axis.Count(regions, _regions.Codes[i]);
                if (_remote[i])
                    remote++;
            }

            if (!inPlace)
                continue;

            if (inEmployment && inWorktime)
                Axis.Count(occupationGroups, _occupationGroups.Codes[i]);
            if (inGroup && inWorktime)
                Axis.Count(employmentTypes, _employmentTypes.Codes[i]);
            if (inGroup && inEmployment)
                Axis.Count(worktimeExtents, _worktimeExtents.Codes[i]);

            if (inGroup && inEmployment && inWorktime)
            {
                if (admitted >= skip && page.Count < take)
                    page.Add(_ids[i]);
                admitted++;
            }
        }

        return new ListedJobAdSelection(admitted, page, new PublicJobAdOptionCounts(
            Municipalities: _municipalities.Name(municipalities),
            Regions: _regions.Name(regions),
            Remote: remote,
            OccupationGroups: _occupationGroups.Name(occupationGroups),
            EmploymentTypes: _employmentTypes.Name(employmentTypes),
            WorktimeExtents: _worktimeExtents.Name(worktimeExtents)));
    }

    private static bool Admits(int chosen, int actual) => chosen == Axis.NotChosen || chosen == actual;

    /// <summary>One axis as small numbers: each ad's value by its place in the list of values the snapshot holds.</summary>
    private sealed class Axis
    {
        /// <summary>The filter chooses nothing on the axis.</summary>
        public const int NotChosen = -2;

        private const int NoValue = -1;

        /// <summary>The filter chooses a value no ad carries. It equals no ad's code, so it admits nothing.</summary>
        private const int NotCarried = -3;

        private readonly List<string> _values = [];
        private readonly Dictionary<string, int> _codeOf = new(StringComparer.Ordinal);

        public Axis(IReadOnlyList<ListedJobAdRow> rows, Func<ListedJobAdRow, string?> valueOf)
        {
            Codes = new int[rows.Count];
            for (var i = 0; i < Codes.Length; i++)
                Codes[i] = valueOf(rows[i]) is { } value ? Add(value) : NoValue;
        }

        public int[] Codes { get; }

        public int CodeOf(string? chosen) =>
            chosen is null ? NotChosen : _codeOf.GetValueOrDefault(chosen, NotCarried);

        public int[] NewCounts() => new int[_values.Count];

        public static void Count(int[] counts, int code)
        {
            if (code != NoValue)
                counts[code]++;
        }

        public IReadOnlyList<PublicJobAdOptionCount> Name(int[] counts) =>
            [.. counts.Select((count, code) => new PublicJobAdOptionCount(_values[code], count)).Where(o => o.Count > 0)];

        private int Add(string value)
        {
            if (_codeOf.TryGetValue(value, out var code))
                return code;

            code = _values.Count;
            _values.Add(value);
            _codeOf.Add(value, code);
            return code;
        }
    }
}

/// <summary>One page of the ads a filter admits, how many it admits in all, and the ads behind each option.</summary>
public sealed record ListedJobAdSelection(int Count, IReadOnlyList<Guid> Ids, PublicJobAdOptionCounts Options);
