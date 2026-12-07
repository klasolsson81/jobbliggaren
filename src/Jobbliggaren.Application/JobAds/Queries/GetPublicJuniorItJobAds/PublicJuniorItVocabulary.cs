using System.Globalization;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// #2297 — the values <c>/junior</c> offers on each axis, with their names: every kommun and län of the taxonomy, the
/// occupation groups of the enabled junior fields, and the employment types and worktime extents the taxonomy codes. A
/// value outside these is a 404 (<see cref="PublicJuniorItJobAdsPage.NoSuchValue"/>), so a group outside the field never
/// reaches a statement.
/// </summary>
internal sealed class PublicJuniorItVocabulary
{
    private static readonly StringComparer SwedishOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("sv-SE"), CompareOptions.None);

    private readonly IReadOnlyDictionary<string, string> _municipalities;
    private readonly IReadOnlyDictionary<string, string> _regions;
    private readonly IReadOnlyDictionary<string, string> _occupationGroups;
    private readonly IReadOnlyDictionary<string, string> _employmentTypes;
    private readonly IReadOnlyDictionary<string, string> _worktimeExtents;

    private PublicJuniorItVocabulary(
        IReadOnlyDictionary<string, string> municipalities,
        IReadOnlyDictionary<string, string> regions,
        IReadOnlyDictionary<string, string> occupationGroups,
        IReadOnlyDictionary<string, string> employmentTypes,
        IReadOnlyDictionary<string, string> worktimeExtents)
    {
        _municipalities = municipalities;
        _regions = regions;
        _occupationGroups = occupationGroups;
        _employmentTypes = employmentTypes;
        _worktimeExtents = worktimeExtents;
    }

    public static PublicJuniorItVocabulary Of(TaxonomyTreeDto tree, IReadOnlyCollection<string> juniorGroups) => new(
        NamesOf(tree.Regions.SelectMany(r => r.Municipalities).Select(m => (m.ConceptId, m.Label))),
        NamesOf(tree.Regions.Select(r => (r.ConceptId, r.Label))),
        NamesOf(tree.OccupationFields
            .SelectMany(f => f.OccupationGroups)
            .Where(g => juniorGroups.Contains(g.ConceptId))
            .Select(g => (g.ConceptId, g.Label))),
        NamesOf(tree.EmploymentTypes.Select(e => (e.ConceptId, e.Label))),
        NamesOf(tree.WorktimeExtents.Select(w => (w.ConceptId, w.Label))));

    /// <summary>Whether every value the filter chooses is one the list offers.</summary>
    public bool Admits(PublicJobAdFilter filter) =>
        Offers(_municipalities, filter.Municipality)
        && Offers(_regions, filter.Region)
        && Offers(_occupationGroups, filter.OccupationGroup)
        && Offers(_employmentTypes, filter.EmploymentType)
        && Offers(_worktimeExtents, filter.WorktimeExtent);

    /// <summary>
    /// The counted options, named and in Swedish order. A value without a name cannot be offered, though its ads still
    /// count in the total. A chosen value no ad carries is added with a count of 0. Only for a filter
    /// <see cref="Admits"/> accepts.
    /// </summary>
    public PublicJuniorItOptionsDto Name(JuniorItOptionCounts counts, PublicJobAdFilter filter) => new(
        Municipalities: Options(_municipalities, counts.Municipalities, filter.Municipality),
        Regions: Options(_regions, counts.Regions, filter.Region),
        OccupationGroups: Options(_occupationGroups, counts.OccupationGroups, filter.OccupationGroup),
        EmploymentTypes: Options(_employmentTypes, counts.EmploymentTypes, filter.EmploymentType),
        WorktimeExtents: Options(_worktimeExtents, counts.WorktimeExtents, filter.WorktimeExtent),
        Remote: counts.Remote);

    private static bool Offers(IReadOnlyDictionary<string, string> names, string? chosen) =>
        chosen is null || names.ContainsKey(chosen);

    private static List<PublicJuniorItOptionDto> Options(
        IReadOnlyDictionary<string, string> names, IReadOnlyList<JuniorItOptionCount> counts, string? chosen)
    {
        var options = counts
            .Where(c => names.ContainsKey(c.ConceptId))
            .Select(c => new PublicJuniorItOptionDto(c.ConceptId, names[c.ConceptId], c.Count))
            .ToList();

        if (chosen is not null && !options.Exists(o => string.Equals(o.ConceptId, chosen, StringComparison.Ordinal)))
            options.Add(new PublicJuniorItOptionDto(chosen, names[chosen], 0));

        return options
            .OrderBy(o => o.Name, SwedishOrder)
            .ThenBy(o => o.ConceptId, StringComparer.Ordinal)
            .ToList();
    }

    // A concept the taxonomy lists twice keeps its first name.
    private static Dictionary<string, string> NamesOf(IEnumerable<(string ConceptId, string Label)> concepts)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (conceptId, label) in concepts)
            names.TryAdd(conceptId, label);

        return names;
    }
}
