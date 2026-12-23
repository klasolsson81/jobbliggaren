using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds.Junior;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJuniorItJobAds;

// CA2012: NSubstitute stubs and receive-checks on a ValueTask-returning port member are the library's own idiom (the
// same waiver as GetPublicJobAdQueryHandlerTests).
#pragma warning disable CA2012

/// <summary>
/// One page of the open junior IT list (ADR 0186), filtered (#2297): the value check, the total, the range, the names, the
/// options and the floor's outcome, over the port. The port is a substitute that keeps the real adapter's contract: one
/// count row per kommun id of the filtered list, each at least one, the ads without a kommun as one null row; a page of at
/// most <c>take</c> rows; option counts of at least one per concept, never a null concept; and a floor that holds only over
/// a whole list of at least the floor's number of ads. The taxonomy port keeps the real adapter's: one row per asked id, a
/// null label for an id the snapshot does not know. The junior field is what <c>JuniorFieldResolver</c> builds: the
/// tree's groups of the shipped rules' field. Membership, the filter, order and SQL are measured on Postgres in
/// <c>JuniorItJobAdQueryReadTests</c>.
/// </summary>
public class GetPublicJuniorItJobAdsQueryHandlerTests
{
    private const string Stockholm = "mun_sthlm";
    private const string Solna = "mun_solna";
    private const string Goteborg = "mun_gbg";
    private const string Ystad = "mun_ystad";
    private const string Are = "mun_are";
    private const string Angelholm = "mun_angelholm";
    private const string Ostersund = "mun_ostersund";
    private const string StockholmsLan = "reg_ab";
    private const string VastraGotalandsLan = "reg_o";
    private const string NorrlandsLan = "reg_z";
    private const string Developers = "grp_dev";
    private const string Testers = "grp_test";
    private const string PersonalAssistants = "grp_assist";
    private const string Permanent = "emp_perm";
    private const string Temporary = "emp_temp";
    private const string FullTime = "wt_full";
    private const string PartTime = "wt_part";
    private const int PageSize = PublicJuniorItJobAdLimits.PageSize;

    private static readonly DateTimeOffset Now = FakeDateTimeProvider.Default.UtcNow;
    private static readonly JuniorRuleSet DataItRules = JuniorRuleSetLoader.LoadDataIt();

    private static readonly TaxonomyTreeDto Tree = new(
        Regions:
        [
            new TaxonomyRegionDto(StockholmsLan, "Stockholms län", [new(Stockholm, "Stockholm"), new(Solna, "Solna")]),
            new TaxonomyRegionDto(VastraGotalandsLan, "Västra Götalands län", [new(Goteborg, "Göteborg")]),
            new TaxonomyRegionDto(
                NorrlandsLan, "Jämtlands län",
                [new(Ystad, "Ystad"), new(Are, "Åre"), new(Angelholm, "Ängelholm"), new(Ostersund, "Östersund")]),
        ],
        OccupationFields:
        [
            new TaxonomyOccupationFieldDto(
                DataItRules.OccupationFieldConceptId, "Data/IT", [],
                [new(Developers, "Mjukvaru- och systemutvecklare m.fl."), new(Testers, "Testare och testledare")]),
            new TaxonomyOccupationFieldDto("field_social", "Socialt arbete", [], [new(PersonalAssistants, "Personliga assistenter")]),
        ],
        EmploymentTypes: [new(Permanent, "Tillsvidareanställning"), new(Temporary, "Tidsbegränsad anställning")],
        WorktimeExtents: [new(FullTime, "Heltid"), new(PartTime, "Deltid")]);

    private static readonly PublicJobAdFilter InStockholm = PublicJobAdFilter.None with { Municipality = Stockholm };
    private static readonly PublicJobAdFilter InGoteborg = PublicJobAdFilter.None with { Municipality = Goteborg };

    private readonly IJuniorItJobAdQuery _port = Substitute.For<IJuniorItJobAdQuery>();
    private readonly ITaxonomyReadModel _taxonomy = Substitute.For<ITaxonomyReadModel>();
    private readonly IJuniorFieldCatalog _juniorFields = Substitute.For<IJuniorFieldCatalog>();
    private IDateTimeProvider _clock = FakeDateTimeProvider.Default;

    public GetPublicJuniorItJobAdsQueryHandlerTests()
    {
        var names = Tree.Regions.SelectMany(r => r.Municipalities.Select(m => (m.ConceptId, m.Label)))
            .Concat(Tree.Regions.Select(r => (r.ConceptId, r.Label)))
            .ToDictionary(p => p.ConceptId, p => p.Label, StringComparer.Ordinal);

        _taxonomy.GetTreeAsync(Arg.Any<CancellationToken>()).Returns(_ => new ValueTask<TaxonomyTreeDto>(Tree));
        _taxonomy.ResolveLabelsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => new ValueTask<IReadOnlyList<TaxonomyLabelDto>>(
                call.Arg<IReadOnlyList<string>>()
                    .Select(id => new TaxonomyLabelDto(id, names.GetValueOrDefault(id)))
                    .ToList()));

        var dataIt = Tree.OccupationFields.Single(f => f.ConceptId == DataItRules.OccupationFieldConceptId);
        _juniorFields.ResolveEnabledAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<IReadOnlyList<JuniorField>>(
            [
                new JuniorField(
                    dataIt.ConceptId,
                    dataIt.OccupationGroups.Select(g => g.ConceptId).ToHashSet(StringComparer.Ordinal),
                    DataItRules),
            ]));

        OptionsAre(new PublicJobAdOptionCounts([], [], 0, [], [], []));
    }

    private void CountsAre(params (string? Kommun, int Count)[] counts) =>
        _port.CountByMunicipalityAsync(Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<IReadOnlyList<JuniorItMunicipalityCount>>(
                counts.Select(c => new JuniorItMunicipalityCount(c.Kommun, c.Count)).ToList()));

    private void OptionsAre(PublicJobAdOptionCounts counts) =>
        _port.CountOptionsAsync(Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<PublicJobAdOptionCounts>(counts));

    // The real adapter can only answer true over a whole list of at least the floor's number of ads, so every test that
    // stubs true also stubs counts that sum to at least that.
    private void FloorIs(bool holds) =>
        _port.MeetsFloorAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<bool>(holds));

    private void PageIs(IReadOnlyList<JuniorItJobAdRow> rows) =>
        _port.ReadPageAsync(
                Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<JobAdSortBy>(), Arg.Any<int>(),
                Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ => new ValueTask<IReadOnlyList<JuniorItJobAdRow>>(rows));

    private static JuniorItJobAdRow Row(string title, string? kommun, string? lan, int hoursAgo, DateTimeOffset? expiresAt = null) =>
        new(Guid.NewGuid(), title, "Exempelbolaget AB", kommun, lan, Now.AddHours(-hoursAgo), expiresAt);

    private static List<JuniorItJobAdRow> RowsIn(string? kommun, string? lan, int count) =>
        [.. Enumerable.Range(1, count).Select(i => Row($"Junior utvecklare {i}", kommun, lan, i))];

    private static List<PublicJobAdOptionCount> Counted(params (string ConceptId, int Count)[] counts) =>
        [.. counts.Select(c => new PublicJobAdOptionCount(c.ConceptId, c.Count))];

    private ValueTask<PublicJuniorItJobAdsPage> HandleAsync(
        PublicJobAdFilter? filter = null, JobAdSortBy sortBy = JobAdSortBy.PublishedAtDesc, int page = 1) =>
        new GetPublicJuniorItJobAdsQueryHandler(_port, _taxonomy, _juniorFields, _clock)
            .Handle(new GetPublicJuniorItJobAdsQuery(filter ?? PublicJobAdFilter.None, sortBy, page), CancellationToken.None);

    private ValueTask<IReadOnlyList<JuniorItJobAdRow>> ThePageWasNotReadAsync() =>
        _port.DidNotReceive().ReadPageAsync(
            Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<JobAdSortBy>(), Arg.Any<int>(), Arg.Any<int>(),
            Arg.Any<CancellationToken>());

    private ValueTask<IReadOnlyList<TaxonomyLabelDto>> ThePortWasNotAskedAsync() =>
        _taxonomy.DidNotReceive().ResolveLabelsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());

    [Fact]
    public async Task Handle_AnEmptyList_AnswersPageOneAsAMeasuredZero_WithoutReadingAPage()
    {
        CountsAre();

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.Items.ShouldBeEmpty();
        page.Rows.TotalCount.ShouldBe(0);
        page.Rows.Page.ShouldBe(1);
        page.Rows.PageSize.ShouldBe(PageSize);
        page.Rows.TotalPages.ShouldBe(0);
        page.Options.Municipalities.ShouldBeEmpty();
        await ThePageWasNotReadAsync();
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_AnEmptyList_HasNoPageTwo()
    {
        CountsAre();

        (await HandleAsync(page: 2)).ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchPage>();
        await ThePageWasNotReadAsync();
    }

    [Fact]
    public async Task Handle_TheTotal_IsEveryKommunsCount_AndTheAdsWithoutAKommun()
    {
        CountsAre((Stockholm, 3), (Goteborg, 2), (null, 1));
        PageIs([.. RowsIn(Stockholm, StockholmsLan, 3), .. RowsIn(Goteborg, VastraGotalandsLan, 2), .. RowsIn(null, null, 1)]);

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.TotalCount.ShouldBe(6);
        page.Rows.TotalPages.ShouldBe(1);
        page.Rows.Items.Count.ShouldBe(6);
    }

    [Fact]
    public async Task Handle_PassesTheFilter_ToTheCountThePageAndTheOptions_AndNotToTheFloor()
    {
        var filter = new PublicJobAdFilter(
            Municipality: Goteborg, Region: StockholmsLan, Remote: true, OccupationGroup: Testers,
            EmploymentType: Temporary, WorktimeExtent: PartTime);
        CountsAre((Goteborg, 2));
        PageIs(RowsIn(Goteborg, VastraGotalandsLan, 2));

        await HandleAsync(filter);

        await _port.Received(1).CountByMunicipalityAsync(Now, filter, Arg.Any<CancellationToken>());
        await _port.Received(1).ReadPageAsync(Now, filter, JobAdSortBy.PublishedAtDesc, 0, PageSize, Arg.Any<CancellationToken>());
        await _port.Received(1).CountOptionsAsync(Now, filter, Arg.Any<CancellationToken>());
        await _port.Received(1).MeetsFloorAsync(Now, Arg.Any<CancellationToken>());
    }

    // Unknown ids, an id of another axis, a group outside the junior field, and one unknown value beside known ones.
    public static TheoryData<PublicJobAdFilter> ValuesTheListDoesNotOffer =>
    [
        PublicJobAdFilter.None with { Municipality = "mun_unknown" },
        PublicJobAdFilter.None with { Municipality = StockholmsLan },
        PublicJobAdFilter.None with { Region = "reg_unknown" },
        PublicJobAdFilter.None with { Region = Stockholm },
        PublicJobAdFilter.None with { OccupationGroup = PersonalAssistants },
        PublicJobAdFilter.None with { OccupationGroup = "grp_unknown" },
        PublicJobAdFilter.None with { EmploymentType = "emp_unknown" },
        PublicJobAdFilter.None with { EmploymentType = FullTime },
        PublicJobAdFilter.None with { WorktimeExtent = "wt_unknown" },
        InStockholm with { OccupationGroup = Developers, WorktimeExtent = "wt_unknown" },
    ];

    [Theory]
    [MemberData(nameof(ValuesTheListDoesNotOffer))]
    public async Task Handle_AValueTheListDoesNotOffer_IsNoSuchValue_BeforeAnyAdIsRead(PublicJobAdFilter filter)
    {
        CountsAre((Stockholm, 3));

        (await HandleAsync(filter)).ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchValue>();

        _port.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_EveryOfferedValue_IsAnswered()
    {
        var filter = new PublicJobAdFilter(
            Municipality: Solna, Region: VastraGotalandsLan, Remote: true, OccupationGroup: Developers,
            EmploymentType: Permanent, WorktimeExtent: FullTime);
        CountsAre();

        (await HandleAsync(filter)).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();
    }

    [Fact]
    public async Task Handle_AChosenValueWithNoAd_IsAnEmptyFirstPage_WhoseOptionIsStillOffered_AndHasNoSecond()
    {
        CountsAre();
        OptionsAre(new PublicJobAdOptionCounts(Counted((Stockholm, 3)), Counted((StockholmsLan, 3)), 0, [], [], []));

        var one = (await HandleAsync(InGoteborg)).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();
        var two = await HandleAsync(InGoteborg, page: 2);

        one.Rows.Items.ShouldBeEmpty();
        one.Rows.TotalCount.ShouldBe(0);
        one.Options.Municipalities.ShouldBe([
            new PublicJobAdOptionDto(Goteborg, "Göteborg", 0),
            new PublicJobAdOptionDto(Stockholm, "Stockholm", 3),
        ]);
        two.ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchPage>();
        await ThePageWasNotReadAsync();
    }

    [Fact]
    public async Task Handle_EachChosenValueWithNoAd_IsOfferedOnItsOwnAxis_AtZero()
    {
        var filter = new PublicJobAdFilter(
            Municipality: null, Region: StockholmsLan, Remote: false, OccupationGroup: Testers,
            EmploymentType: Temporary, WorktimeExtent: PartTime);
        CountsAre();

        var options = (await HandleAsync(filter)).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>().Options;

        options.Municipalities.ShouldBeEmpty();
        options.Regions.ShouldBe([new PublicJobAdOptionDto(StockholmsLan, "Stockholms län", 0)]);
        options.OccupationGroups.ShouldBe([new PublicJobAdOptionDto(Testers, "Testare och testledare", 0)]);
        options.EmploymentTypes.ShouldBe([new PublicJobAdOptionDto(Temporary, "Tidsbegränsad anställning", 0)]);
        options.WorktimeExtents.ShouldBe([new PublicJobAdOptionDto(PartTime, "Deltid", 0)]);
    }

    [Fact]
    public async Task Handle_OnePageAndOneAd_HasAPageTwoOfThatAd_AndNoPageThree()
    {
        CountsAre((Stockholm, PageSize + 1));
        var last = Row("Sist", Stockholm, StockholmsLan, 100);
        PageIs([last]);

        var two = (await HandleAsync(page: 2)).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();
        var three = await HandleAsync(page: 3);

        two.Rows.Items.Select(r => r.Id).ShouldBe([last.Id]);
        two.Rows.Page.ShouldBe(2);
        two.Rows.TotalPages.ShouldBe(2);
        three.ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchPage>();
        await _port.Received(1).ReadPageAsync(
            Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<JobAdSortBy>(), Arg.Any<int>(), Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReadsThePage_InTheChosenFilterAndOrder_AtThePagesSlice()
    {
        CountsAre((Stockholm, 2 * PageSize + 5));
        PageIs(RowsIn(Stockholm, StockholmsLan, 5));

        await HandleAsync(InStockholm, JobAdSortBy.ExpiresAtAsc, 3);

        await _port.Received(1).ReadPageAsync(
            Now, InStockholm, JobAdSortBy.ExpiresAtAsc, 2 * PageSize, PageSize, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReadsTheClockOnce_SoTheCountThePageTheOptionsAndTheFloorDescribeOneInstant()
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now, Now.AddMinutes(1));
        _clock = clock;
        CountsAre((Stockholm, 1));
        PageIs(RowsIn(Stockholm, StockholmsLan, 1));

        await HandleAsync();

        _ = clock.Received(1).UtcNow;
        await _port.Received(1).CountByMunicipalityAsync(Now, PublicJobAdFilter.None, Arg.Any<CancellationToken>());
        await _port.Received(1).ReadPageAsync(
            Now, PublicJobAdFilter.None, JobAdSortBy.PublishedAtDesc, 0, PageSize, Arg.Any<CancellationToken>());
        await _port.Received(1).CountOptionsAsync(Now, PublicJobAdFilter.None, Arg.Any<CancellationToken>());
        await _port.Received(1).MeetsFloorAsync(Now, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_AnswersTheFloorsOutcome_AsThePortGivesIt(bool holds)
    {
        CountsAre((Stockholm, 60), (Goteborg, 50));
        PageIs(RowsIn(Stockholm, StockholmsLan, PageSize));
        FloorIs(holds);

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.FloorHolds.ShouldBe(holds);
    }

    [Fact]
    public async Task Handle_TheFloor_IsTheWholeListsOutcome_ForAFilterTheDeadlineOrderAndALaterPage()
    {
        CountsAre((Goteborg, 50));
        PageIs(RowsIn(Goteborg, VastraGotalandsLan, PageSize));
        FloorIs(true);

        var page = (await HandleAsync(InGoteborg, JobAdSortBy.ExpiresAtAsc, 2))
            .ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.TotalCount.ShouldBe(50);
        page.FloorHolds.ShouldBeTrue();
        await _port.Received(1).MeetsFloorAsync(Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_APagePastTheEnd_NeverReadsTheOptionsOrTheFloor()
    {
        CountsAre((Stockholm, 3));

        (await HandleAsync(page: 2)).ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchPage>();

        await _port.DidNotReceive().CountOptionsAsync(
            Arg.Any<DateTimeOffset>(), Arg.Any<PublicJobAdFilter>(), Arg.Any<CancellationToken>());
        await _port.DidNotReceive().MeetsFloorAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AFloorReadThatThrows_Throws_AndAnswersNoOutcome()
    {
        CountsAre((Stockholm, 3));
        PageIs(RowsIn(Stockholm, StockholmsLan, 3));
        _port.MeetsFloorAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns<ValueTask<bool>>(_ => throw new DatabaseFailure());

        await Should.ThrowAsync<DatabaseFailure>(async () => await HandleAsync());
    }

    // The adapter's database errors are DbExceptions (NpgsqlException is one).
    private sealed class DatabaseFailure() : System.Data.Common.DbException("The database did not answer.");

    [Fact]
    public async Task Handle_ShapesEachRow_AsItsSevenValues_InThePortsOrder_WithKommunAndLanNamed()
    {
        var named = Row("Junior utvecklare", Stockholm, StockholmsLan, 1, Now.AddDays(10));
        var drifted = Row("Trainee", "mun_drifted", VastraGotalandsLan, 2);
        var unplaced = Row("Praktikant", null, null, 3);
        CountsAre((Stockholm, 1), ("mun_drifted", 1), (null, 1));
        PageIs([named, drifted, unplaced]);

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.Items.ShouldBe([
            new PublicJuniorItJobAdDto(
                named.Id, "Junior utvecklare", "Exempelbolaget AB", "Stockholm", "Stockholms län", named.PublishedAt, Now.AddDays(10)),
            new PublicJuniorItJobAdDto(
                drifted.Id, "Trainee", "Exempelbolaget AB", null, "Västra Götalands län", drifted.PublishedAt, null),
            new PublicJuniorItJobAdDto(
                unplaced.Id, "Praktikant", "Exempelbolaget AB", null, null, unplaced.PublishedAt, null),
        ]);
    }

    [Fact]
    public async Task Handle_TheOptions_AreTheNamedConcepts_InSwedishAlphabeticalOrder_WithTheRemoteCount()
    {
        // A concept the taxonomy cannot name is no option, but its ads still count in the total.
        CountsAre((Stockholm, 2), (Goteborg, 5), (Solna, 2), (null, 4), ("mun_drifted", 7));
        PageIs([
            .. RowsIn(Stockholm, StockholmsLan, 2), .. RowsIn(Goteborg, VastraGotalandsLan, 5),
            .. RowsIn(Solna, StockholmsLan, 2), .. RowsIn(null, null, 3), .. RowsIn(null, "reg_drifted", 1),
            .. RowsIn("mun_drifted", null, 7),
        ]);
        OptionsAre(new PublicJobAdOptionCounts(
            Municipalities: Counted((Stockholm, 2), (Goteborg, 5), (Solna, 2), ("mun_drifted", 7)),
            Regions: Counted((VastraGotalandsLan, 5), (StockholmsLan, 4), ("reg_drifted", 1)),
            Remote: 3,
            OccupationGroups: Counted((Testers, 4), (Developers, 16)),
            EmploymentTypes: Counted((Temporary, 6), (Permanent, 14)),
            WorktimeExtents: Counted((PartTime, 1), (FullTime, 17), ("wt_drifted", 2))));

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.TotalCount.ShouldBe(20);
        page.Options.Municipalities.ShouldBe([
            new PublicJobAdOptionDto(Goteborg, "Göteborg", 5),
            new PublicJobAdOptionDto(Solna, "Solna", 2),
            new PublicJobAdOptionDto(Stockholm, "Stockholm", 2),
        ]);
        page.Options.Regions.ShouldBe([
            new PublicJobAdOptionDto(StockholmsLan, "Stockholms län", 4),
            new PublicJobAdOptionDto(VastraGotalandsLan, "Västra Götalands län", 5),
        ]);
        page.Options.OccupationGroups.ShouldBe([
            new PublicJobAdOptionDto(Developers, "Mjukvaru- och systemutvecklare m.fl.", 16),
            new PublicJobAdOptionDto(Testers, "Testare och testledare", 4),
        ]);
        page.Options.EmploymentTypes.ShouldBe([
            new PublicJobAdOptionDto(Temporary, "Tidsbegränsad anställning", 6),
            new PublicJobAdOptionDto(Permanent, "Tillsvidareanställning", 14),
        ]);
        page.Options.WorktimeExtents.ShouldBe([
            new PublicJobAdOptionDto(PartTime, "Deltid", 1),
            new PublicJobAdOptionDto(FullTime, "Heltid", 17),
        ]);
        page.Options.Remote.ShouldBe(3);
    }

    [Fact]
    public async Task Handle_TheOptions_PutÅÄÖAfterZ_InThatOrder()
    {
        CountsAre((Ostersund, 1), (Angelholm, 1), (Are, 1), (Ystad, 1));
        PageIs([.. RowsIn(Ostersund, null, 1), .. RowsIn(Angelholm, null, 1), .. RowsIn(Are, null, 1), .. RowsIn(Ystad, null, 1)]);
        OptionsAre(new PublicJobAdOptionCounts(
            Counted((Ostersund, 1), (Angelholm, 1), (Are, 1), (Ystad, 1)), [], 0, [], [], []));

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Options.Municipalities.Select(p => p.Name).ShouldBe(["Ystad", "Åre", "Ängelholm", "Östersund"]);
    }

    [Fact]
    public async Task Handle_AsksTheTaxonomyOnce_WithEachRowsPlaceIdOnce_AndNeverANullId()
    {
        CountsAre((Stockholm, 2), (Goteborg, 1), (null, 1));
        PageIs([
            Row("Ett", Stockholm, StockholmsLan, 1),
            Row("Två", Stockholm, StockholmsLan, 2),
            Row("Tre", Goteborg, VastraGotalandsLan, 3),
            Row("Fyra", null, VastraGotalandsLan, 4),
        ]);

        await HandleAsync();

        string[] asked = [Goteborg, Stockholm, StockholmsLan, VastraGotalandsLan];
        await _taxonomy.Received(1).ResolveLabelsAsync(
            Arg.Is<IReadOnlyList<string>>(ids => ids.Order(StringComparer.Ordinal).SequenceEqual(asked)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AListWhoseAdsHaveNoPlace_NeverAsksTheTaxonomyForNames()
    {
        // An absent address block gives both ids null (PlatsbankenJobSource.MapFacets,
        // PlatsbankenJobSourceFacetMappingTests.RefetchByExternalIdAsync_YieldsEmptyFacets_WhenTheSourceCarriesNone).
        CountsAre((null, 1));
        PageIs(RowsIn(null, null, 1));

        var page = (await HandleAsync()).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();

        page.Rows.TotalCount.ShouldBe(1);
        page.Options.Municipalities.ShouldBeEmpty();
        page.Rows.Items.Single().MunicipalityName.ShouldBeNull();
        await ThePortWasNotAskedAsync();
    }
}
#pragma warning restore CA2012
