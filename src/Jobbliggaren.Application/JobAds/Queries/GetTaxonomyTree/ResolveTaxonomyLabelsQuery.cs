using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;

/// <summary>
/// ADR 0043 — reverse-lookup för valda chips (concept-id → namn), and since #2366 each value's wider value in
/// its filter dimension. The cap per call is in <see cref="ResolveTaxonomyLabelsQueryValidator"/>.
/// </summary>
public sealed record ResolveTaxonomyLabelsQuery(IReadOnlyList<string> ConceptIds)
    : IQuery<IReadOnlyList<ResolvedTaxonomyLabelDto>>;
