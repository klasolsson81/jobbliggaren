using Jobbliggaren.Application.JobAds.Abstractions;

namespace Jobbliggaren.Infrastructure.Taxonomy;

/// <summary>
/// #2366 — the <see cref="IOccupationNameClassification"/> over the lineage loaded at host start. It keeps the
/// lineage's group lookup and nothing else of it, so it can never become a second reader of the search rule.
/// </summary>
internal sealed class OccupationNameClassification : IOccupationNameClassification
{
    private readonly Func<string, string?> _groupOf;

    public OccupationNameClassification(OccupationNameLineage lineage)
    {
        ArgumentNullException.ThrowIfNull(lineage);
        _groupOf = lineage.GroupOf;
    }

    public string? GroupOf(string occupationNameConceptId) => _groupOf(occupationNameConceptId);
}
