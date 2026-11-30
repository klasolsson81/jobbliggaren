namespace Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;

/// <summary>
/// #2366 — a row of the labels endpoint: <see cref="TaxonomyLabelDto"/>'s two fields and the value's wider value
/// (ADR 0043 Amendment 2026-12-01). <see cref="TaxonomyLabelDto"/> itself is not widened, since saved and recent
/// searches carry it on the wire.
/// </summary>
/// <param name="ConceptId">The requested concept id, always set.</param>
/// <param name="Label">The snapshot's name, or <c>null</c> when the snapshot does not know the id.</param>
/// <param name="WiderConceptId">
/// The wider value in the same filter dimension, the one the backend ORs with this one: a municipality's region,
/// or an occupation name's group by JobTech's classification. <c>null</c> for every other kind and when nothing is
/// known, and the client then behaves as it did without it. A classification, not a guarantee that the narrower
/// value's ads fall inside the wider one.
/// </param>
public sealed record ResolvedTaxonomyLabelDto(string ConceptId, string? Label, string? WiderConceptId);
