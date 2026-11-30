using Jobbliggaren.Application.JobAds.Abstractions;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;

/// <summary>
/// ADR 0043 — the labels of <see cref="ITaxonomyReadModel.ResolveLabelsAsync"/>, each with its wider value in
/// the same filter dimension (#2366, ADR 0043 Amendment 2026-12-01): a municipality's region from the read
/// model's own containment, an occupation name's group from <see cref="IOccupationNameClassification"/>.
/// Concept ids are unique across kinds, so every other kind finds neither and answers <c>null</c>. The DoS cap
/// is enforced by <c>ResolveTaxonomyLabelsQueryValidator</c> before the handler (Validation pipeline).
/// </summary>
public sealed class ResolveTaxonomyLabelsQueryHandler(
    ITaxonomyReadModel taxonomy,
    IOccupationNameClassification occupationNames)
    : IQueryHandler<ResolveTaxonomyLabelsQuery, IReadOnlyList<ResolvedTaxonomyLabelDto>>
{
    public async ValueTask<IReadOnlyList<ResolvedTaxonomyLabelDto>> Handle(
        ResolveTaxonomyLabelsQuery query, CancellationToken cancellationToken)
    {
        var labels = await taxonomy.ResolveLabelsAsync(query.ConceptIds, cancellationToken);
        var resolved = new List<ResolvedTaxonomyLabelDto>(labels.Count);
        foreach (var label in labels)
        {
            var regions = await taxonomy.GetContainingRegionsAsync([label.ConceptId], cancellationToken);
            var wider = regions.Count > 0 ? regions[0] : occupationNames.GroupOf(label.ConceptId);
            resolved.Add(new ResolvedTaxonomyLabelDto(label.ConceptId, label.Label, wider));
        }
        return resolved;
    }
}
