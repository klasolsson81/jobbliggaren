using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2394 (ADR 0166, trigger 12) — the withheld groups against the committed taxonomy, read through the real loader. The
/// set is a deny list: an id that names no group withholds nothing, and the group it was meant for is offered.
/// </summary>
public sealed class OccupationGroupsWithoutPublicFilterArtefactTests
{
    [Fact]
    public void TheWithheldGroups_AreExactlyTheseThreeInTheTaxonomy()
    {
        var withheld = TaxonomySnapshotLoader.Load().OccupationFields
            .SelectMany(field => field.OccupationGroups ?? [])
            .Where(group => OccupationGroupsWithoutPublicFilter.ConceptIds.Contains(group.ConceptId))
            .Select(group => group.Label)
            .Distinct(StringComparer.Ordinal);

        withheld.ShouldBe(
            ["Personliga assistenter", "Elevassistenter m.fl.", "Behandlingsassistenter och socialpedagoger m.fl."],
            ignoreOrder: true);
        OccupationGroupsWithoutPublicFilter.ConceptIds.Count.ShouldBe(3);
    }
}
