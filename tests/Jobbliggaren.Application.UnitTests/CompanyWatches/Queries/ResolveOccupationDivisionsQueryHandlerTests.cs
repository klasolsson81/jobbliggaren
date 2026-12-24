using FluentValidation.TestHelper;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.ResolveOccupationDivisions;
using Jobbliggaren.Application.JobAds.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyWatches.Queries;

/// <summary>
/// #1682 — the handler composes two ports and owns one number: the share percent. Both ports are
/// substituted; the search rows and the profile query's answers are the shapes those ports produce in
/// production (a Group or a Word row, a profile in one of its three factory states).
/// </summary>
public class ResolveOccupationDivisionsQueryHandlerTests
{
    private static readonly DateTimeOffset ProfiledAt = new(2026, 9, 14, 3, 35, 0, TimeSpan.Zero);
    private static readonly string[] OnlySystemutvecklare = ["DJh5_yyF_hEM"];

    [Fact]
    public async Task Handle_WordWithOneProfiledGroup_ReturnsItsDivisionsWithSharesRoundedOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("systemutvecklare", ct).Returns(Rows(
            Group("DJh5_yyF_hEM", "Mjukvaru- och systemutvecklare m.fl.", "Systemutvecklare/Programmerare")));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        profiles.GetDivisionProfilesAsync(Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(OnlySystemutvecklare)), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile>
            {
                ["DJh5_yyF_hEM"] = OccupationDivisionProfile.Profiled(
                    totalAds: 2249,
                    divisions: [new OccupationDivisionShare("78", 615), new OccupationDivisionShare("62", 375)],
                    withoutDivisionAdCount: 395,
                    profiledAt: ProfiledAt),
            });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery(" systemutvecklare "), ct);

        dto.Word.ShouldBe("systemutvecklare");
        var one = dto.Occupations.ShouldHaveSingleItem();
        one.State.ShouldBe(OccupationDivisionCandidateDto.StateProfiled);
        one.Label.ShouldBe("Mjukvaru- och systemutvecklare m.fl.");
        one.MatchedNames.ShouldBe(["Systemutvecklare/Programmerare"]);
        one.TotalAds.ShouldBe(2249);
        one.Divisions.ShouldBe([new DivisionShareDto("78", 615, 27), new DivisionShareDto("62", 375, 17)]);
        one.BelowThresholdAdCount.ShouldBe(864, "2249 - 615 - 375 - 395: every profiled ad is in exactly one of the three places");
        one.BelowThresholdSharePercent.ShouldBe(38, "864/2249 = 38.42 %");
        one.WithoutDivisionAdCount.ShouldBe(395);
        one.WithoutDivisionSharePercent.ShouldBe(18, "395/2249 = 17.56 %, rounded half away from zero");
        one.ProfiledAt.ShouldBe(ProfiledAt);
    }

    [Fact]
    public async Task Handle_WordWithSeveralGroups_KeepsTheSearchOrder_AndEachGroupsOwnState()
    {
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("sjuksköterska", ct).Returns(Rows(
            Group("Z8ci_bBE_tmx", "Grundutbildade sjuksköterskor", "Sjuksköterska, grundutbildad"),
            Group("6zAR_EHM_Kwj", "Övriga specialistsjuksköterskor", "Medicinskt ansvarig sjuksköterska")));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        profiles.GetDivisionProfilesAsync(Arg.Any<IReadOnlyList<string>>(), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile>
            {
                ["Z8ci_bBE_tmx"] = OccupationDivisionProfile.Profiled(
                    3317, [new OccupationDivisionShare("86", 1626)], 10, ProfiledAt),
                ["6zAR_EHM_Kwj"] = OccupationDivisionProfile.TooFewAds(12, ProfiledAt),
            });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("sjuksköterska"), ct);

        dto.Occupations.Select(o => o.OccupationGroupConceptId).ShouldBe(["Z8ci_bBE_tmx", "6zAR_EHM_Kwj"]);
        dto.Occupations[0].State.ShouldBe(OccupationDivisionCandidateDto.StateProfiled);
        dto.Occupations[1].State.ShouldBe(OccupationDivisionCandidateDto.StateTooFewAds);
        dto.Occupations[1].TotalAds.ShouldBe(12);
        dto.Occupations[1].Divisions.ShouldBeNull();
        dto.Occupations[1].WithoutDivisionSharePercent.ShouldBeNull();
        dto.Occupations[1].BelowThresholdAdCount.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_NotProfiled_CarriesNoNumbers_NeverAZero()
    {
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("revisor", ct).Returns(Rows(Group("rev", "Revisorer m.fl.", "Revisor")));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        profiles.GetDivisionProfilesAsync(Arg.Any<IReadOnlyList<string>>(), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile>
            {
                ["rev"] = OccupationDivisionProfile.NotProfiled,
            });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("revisor"), ct);

        var one = dto.Occupations.ShouldHaveSingleItem();
        one.State.ShouldBe(OccupationDivisionCandidateDto.StateNotProfiled);
        one.TotalAds.ShouldBeNull();
        one.Divisions.ShouldBeNull();
        one.WithoutDivisionAdCount.ShouldBeNull();
        one.BelowThresholdAdCount.ShouldBeNull();
        one.ProfiledAt.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_SharePercent_RoundsAMidpointAwayFromZero_NeverToEven()
    {
        // 1/8 = 12.5 % is a true midpoint: half-away-from-zero says 13, banker's rounding says 12.
        // Every other fixture in this class sits off the midpoint, so this is the only case that
        // can tell the delivered MidpointRounding from the default.
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("kock", ct).Returns(Rows(Group("kock", "Kockar och kallskänkor", "Kock")));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        profiles.GetDivisionProfilesAsync(Arg.Any<IReadOnlyList<string>>(), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile>
            {
                ["kock"] = OccupationDivisionProfile.Profiled(
                    8, [new OccupationDivisionShare("56", 6), new OccupationDivisionShare("78", 1)], 1, ProfiledAt),
            });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("kock"), ct);

        var one = dto.Occupations.ShouldHaveSingleItem();
        one.Divisions.ShouldBe([new DivisionShareDto("56", 6, 75), new DivisionShareDto("78", 1, 13)]);
        one.WithoutDivisionSharePercent.ShouldBe(13);
        one.BelowThresholdAdCount.ShouldBe(0);
        one.BelowThresholdSharePercent.ShouldBe(0);
    }

    [Fact]
    public async Task Handle_WordThatIsNoOccupation_ReturnsAnEmptyList_AndNeverAsksTheProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("bemanning", ct).Returns(OccupationSearchResult.Empty);
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("bemanning"), ct);

        dto.Occupations.ShouldBeEmpty();
        dto.HitsNotShown.ShouldBe(0);
        await profiles.DidNotReceive().GetDivisionProfilesAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_WordRow_GivesEachOfItsGroupsOnce_WithEveryNameThatReachedIt()
    {
        // projektledare: one Word row whose variants span several groups. Two of them share one group, and
        // that group is also reached by a Group row of its own, so it is folded across both row kinds.
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("projektledare", ct).Returns(Rows(
            OccupationSearchRow.ForWord(
                "Projektledare",
                [
                    new OccupationSearchVariant("n1", "Projektledare, el", "nDaB_vdy_eAy", "Ingenjörer och tekniker inom elektroteknik"),
                    new OccupationSearchVariant("n2", "Projektledare, IT", "DJh5_yyF_hEM", "Mjukvaru- och systemutvecklare m.fl."),
                    new OccupationSearchVariant("n3", "Projektledare, telekom", "nDaB_vdy_eAy", "Ingenjörer och tekniker inom elektroteknik"),
                ],
                exactMatch: false),
            Group("nDaB_vdy_eAy", "Ingenjörer och tekniker inom elektroteknik", "Elprojektledare"),
            OccupationSearchRow.ForGroup("lbl", "Projektledare m.fl.", [], labelHit: true, exactMatch: false)));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        IReadOnlyList<string>? asked = null;
        profiles.GetDivisionProfilesAsync(Arg.Do<IReadOnlyList<string>>(ids => asked = ids), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile>
            {
                ["nDaB_vdy_eAy"] = OccupationDivisionProfile.TooFewAds(3, ProfiledAt),
                ["DJh5_yyF_hEM"] = OccupationDivisionProfile.TooFewAds(4, ProfiledAt),
                ["lbl"] = OccupationDivisionProfile.TooFewAds(5, ProfiledAt),
            });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("projektledare"), ct);

        asked.ShouldBe(["nDaB_vdy_eAy", "DJh5_yyF_hEM", "lbl"]);
        dto.Occupations.Select(o => o.OccupationGroupConceptId).ShouldBe(["nDaB_vdy_eAy", "DJh5_yyF_hEM", "lbl"]);
        dto.Occupations[0].MatchedNames.ShouldBe(["Projektledare, el", "Projektledare, telekom", "Elprojektledare"]);
        dto.Occupations[1].MatchedNames.ShouldBe(["Projektledare, IT"]);
        dto.Occupations[2].MatchedNames.ShouldBeEmpty("a group reached by its own label names no occupation");
        dto.HitsNotShown.ShouldBe(0);
    }

    [Fact]
    public async Task Handle_SearchCutAtItsCap_CarriesTheExactNumberOfHitsNotShown()
    {
        var ct = TestContext.Current.CancellationToken;
        var searcher = Substitute.For<IOccupationSearcher>();
        searcher.SearchAsync("chef", ct).Returns(new OccupationSearchResult(
            [Group("bank", "Chefer inom bank, finans och försäkring", "Chef inom bank")], TotalRows: 11));
        var profiles = Substitute.For<IOccupationDivisionProfileQuery>();
        profiles.GetDivisionProfilesAsync(Arg.Any<IReadOnlyList<string>>(), ct)
            .Returns(new Dictionary<string, OccupationDivisionProfile> { ["bank"] = OccupationDivisionProfile.NotProfiled });

        var dto = await new ResolveOccupationDivisionsQueryHandler(searcher, profiles)
            .Handle(new ResolveOccupationDivisionsQuery("chef"), ct);

        dto.HitsNotShown.ShouldBe(10);
    }

    private static OccupationSearchResult Rows(params OccupationSearchRow[] rows) => new(rows, rows.Length);

    private static OccupationSearchRow Group(string id, string label, string name) =>
        OccupationSearchRow.ForGroup(
            id, label, [new OccupationSearchMatchedName($"{id}-name", name)], labelHit: false, exactMatch: false);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    public void Validator_RejectsAWordUnderTheFloor(string word)
    {
        new ResolveOccupationDivisionsQueryValidator()
            .TestValidate(new ResolveOccupationDivisionsQuery(word))
            .ShouldHaveValidationErrorFor(q => q.Word);
    }

    [Fact]
    public void Validator_RejectsAWordOverTheCeiling_AndAcceptsOneInside()
    {
        var validator = new ResolveOccupationDivisionsQueryValidator();
        validator.TestValidate(new ResolveOccupationDivisionsQuery(new string('a', 101)))
            .ShouldHaveValidationErrorFor(q => q.Word);
        validator.TestValidate(new ResolveOccupationDivisionsQuery("sjuksköterska"))
            .ShouldNotHaveAnyValidationErrors();
    }
}
