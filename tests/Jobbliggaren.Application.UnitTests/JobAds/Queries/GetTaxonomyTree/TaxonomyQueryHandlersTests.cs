using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetTaxonomyTree;

// ADR 0043 — GetTaxonomyTreeQueryHandler + ResolveTaxonomyLabelsQueryHandler
// är tunna adaptrar mot ITaxonomyReadModel-porten (speglar
// SuggestJobAdTermsQueryHandler). Ingen Npgsql/EF i Application — porten mockas
// med NSubstitute. Verifierar ren delegering + argument-passthrough.
//
// CA2012: NSubstitute-stubbning av ValueTask-returnerande port-medlemmar är
// ett känt analyzer-false-positive (substitute-anropet KONSUMERAS aldrig — det
// interceptas av NSubstitute för att registrera Returns). Suppression är
// scoped till mock-setup, inte produktionskod.
#pragma warning disable CA2012
public class TaxonomyQueryHandlersTests
{
    private readonly ITaxonomyReadModel _taxonomy = Substitute.For<ITaxonomyReadModel>();

    [Fact]
    public async Task Handle_ShouldReturnPortTree_WhenGetTaxonomyTreeQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        // C1 (ADR 0067) — additiv kaskad: Region bär Municipalities,
        // OccupationField bär Occupations + OccupationGroups.
        var tree = new TaxonomyTreeDto(
            [new TaxonomyRegionDto("r1", "Stockholms län",
                [new TaxonomyMunicipalityDto("kn1", "Stockholm")])],
            [new TaxonomyOccupationFieldDto("f1", "Data/IT",
                [new TaxonomyOccupationDto("o1", "Backend-utvecklare")],
                [new TaxonomyOccupationGroupDto("g1", "Mjukvaru- och systemutvecklare")])],
            [new TaxonomyOptionDto("emp1", "Vanlig anställning")],
            [new TaxonomyOptionDto("wt1", "Heltid")]);
        _taxonomy.GetTreeAsync(Arg.Any<CancellationToken>())
            .Returns(new ValueTask<TaxonomyTreeDto>(tree));
        var sut = new GetTaxonomyTreeQueryHandler(_taxonomy);

        var result = await sut.Handle(new GetTaxonomyTreeQuery(), ct);

        result.ShouldBeSameAs(tree);
    }

    [Fact]
    public async Task Handle_ShouldDelegateOnceToPort_WhenGetTaxonomyTreeQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        _taxonomy.GetTreeAsync(Arg.Any<CancellationToken>())
            .Returns(new ValueTask<TaxonomyTreeDto>(
                new TaxonomyTreeDto([], [], [], [])));
        var sut = new GetTaxonomyTreeQueryHandler(_taxonomy);

        await sut.Handle(new GetTaxonomyTreeQuery(), ct);

        await _taxonomy.Received(1).GetTreeAsync(Arg.Any<CancellationToken>());
    }

    private readonly IOccupationNameClassification _occupationNames =
        Substitute.For<IOccupationNameClassification>();

    private ResolveTaxonomyLabelsQueryHandler LabelsHandler(params TaxonomyLabelDto[] labels)
    {
        _taxonomy.ResolveLabelsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<IReadOnlyList<TaxonomyLabelDto>>(labels));
        _taxonomy.GetContainingRegionsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<IReadOnlyList<string>>((IReadOnlyList<string>)[]));
        // The real classification answers null for an id it does not file; a bare substitute would answer "".
        _occupationNames.GroupOf(Arg.Any<string>()).Returns((string?)null);
        return new ResolveTaxonomyLabelsQueryHandler(_taxonomy, _occupationNames);
    }

    [Fact]
    public async Task Handle_ShouldReturnPortLabelsInOrder_WhenResolveTaxonomyLabelsQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = LabelsHandler(
            new TaxonomyLabelDto("r1", "Stockholms län"),
            new TaxonomyLabelDto("unknown-xyz", Label: null));

        var result = await sut.Handle(new ResolveTaxonomyLabelsQuery(["r1", "unknown-xyz"]), ct);

        result.ShouldBe(
        [
            new ResolvedTaxonomyLabelDto("r1", "Stockholms län", WiderConceptId: null),
            new ResolvedTaxonomyLabelDto("unknown-xyz", Label: null, WiderConceptId: null),
        ]);
    }

    [Fact]
    public async Task Handle_ShouldPassConceptIdsThrough_WhenResolveTaxonomyLabelsQuery()
    {
        var ct = TestContext.Current.CancellationToken;
        IReadOnlyList<string> ids = ["a", "b", "c"];
        var sut = LabelsHandler();

        await sut.Handle(new ResolveTaxonomyLabelsQuery(ids), ct);

        await _taxonomy.Received(1).ResolveLabelsAsync(ids, Arg.Any<CancellationToken>());
    }

    // #2366 — the wider value in the same filter dimension (ADR 0043 Amendment 2026-12-01).
    [Fact]
    public async Task Handle_ShouldNameAMunicipalitysRegion_AsItsWiderValue()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = LabelsHandler(new TaxonomyLabelDto("m1", "Solna"));
        _taxonomy.GetContainingRegionsAsync(
                Arg.Is<IReadOnlyList<string>>(ids => ids.Count == 1 && ids[0] == "m1"),
                Arg.Any<CancellationToken>())
            .Returns(new ValueTask<IReadOnlyList<string>>((IReadOnlyList<string>)["r1"]));

        var result = await sut.Handle(new ResolveTaxonomyLabelsQuery(["m1"]), ct);

        result.ShouldBe([new ResolvedTaxonomyLabelDto("m1", "Solna", "r1")]);
    }

    [Fact]
    public async Task Handle_ShouldNameAnOccupationNamesGroup_AsItsWiderValue()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = LabelsHandler(new TaxonomyLabelDto("n1", "Backend-utvecklare"));
        _occupationNames.GroupOf("n1").Returns("g1");

        var result = await sut.Handle(new ResolveTaxonomyLabelsQuery(["n1"]), ct);

        result.ShouldBe([new ResolvedTaxonomyLabelDto("n1", "Backend-utvecklare", "g1")]);
    }

    [Fact]
    public async Task Handle_ShouldAnswerNull_ForAKindWithNoWiderValue_AndKeepAnUnknownIdsNullLabel()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = LabelsHandler(
            new TaxonomyLabelDto("r1", "Stockholms län"),
            new TaxonomyLabelDto("gone", Label: null),
            new TaxonomyLabelDto("g1", "Systemutvecklare"));

        var result = await sut.Handle(new ResolveTaxonomyLabelsQuery(["r1", "gone", "g1"]), ct);

        result.Select(r => r.WiderConceptId).ShouldAllBe(wider => wider == null);
        result.Select(r => r.ConceptId).ShouldBe(["r1", "gone", "g1"]);
        result[1].Label.ShouldBeNull();
    }
}
#pragma warning restore CA2012
