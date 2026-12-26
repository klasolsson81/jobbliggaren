using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetFacetCounts;

// Fas E2c (ADR 0067 Beslut 4) — GetFacetCountsQueryHandler är en TUNN ADAPTER
// (spegelbild av ListJobAdsQueryHandler): mappar query → JobAdFilterCriteria och
// delegerar till IJobAdSearchQuery.FacetCountsAsync med rå Q — porten parsar den för
// varje konsument (#2143, residual-konsistens med list-vägen — E2c-architect §2).
// GROUP BY-kompositionen testas mot riktig Postgres i JobAdFacetCountsTests.
// #2565 — which port answers under the view choices is pinned here; that the numbers equal the list's is
// FacetCountsFollowTheViewTests, against real Postgres.
public class GetFacetCountsQueryHandlerTests
{
    private readonly IJobAdSearchQuery _search = Substitute.For<IJobAdSearchQuery>();

    private readonly IPerUserJobAdSearchQuery _perUserSearch = Substitute.For<IPerUserJobAdSearchQuery>();
    private readonly IMatchProfileBuilder _profileBuilder = Substitute.For<IMatchProfileBuilder>();
    private readonly IAppDbContext _db = Substitute.For<IAppDbContext>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();

    private GetFacetCountsQueryHandler NewHandler(IAppDbContext? db = null) =>
        new(_search, _perUserSearch, _profileBuilder, db ?? _db, _currentUser);

    private static FullCandidateMatchProfile Profile(params string[] occupationGroups) =>
        new(
            new CandidateMatchProfile(
                SsykGroupConceptIds: occupationGroups,
                PreferredRegionConceptIds: [],
                PreferredEmploymentTypeConceptIds: [],
                PreferredMunicipalityConceptIds: []),
            CvSkillConceptIds: []);

    private static Dictionary<string, int> EmptyCounts() => [];

    [Fact]
    public async Task Handle_WhenListsAreNull_MapsToEmptyFilterLists()
    {
        JobAdFilterCriteria? captured = null;
        _search.FacetCountsAsync(
                Arg.Do<JobAdFilterCriteria>(c => captured = c),
                Arg.Any<FacetDimension>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality),
            TestContext.Current.CancellationToken);

        captured.ShouldNotBeNull();
        captured!.OccupationGroup.ShouldBeEmpty();
        captured.Municipality.ShouldBeEmpty();
        captured.Region.ShouldBeEmpty();
        captured.Q.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_PassesDimensionAndListsThroughToPort()
    {
        JobAdFilterCriteria? captured = null;
        FacetDimension? capturedDim = null;
        _search.FacetCountsAsync(
                Arg.Do<JobAdFilterCriteria>(c => captured = c),
                Arg.Do<FacetDimension>(d => capturedDim = d),
                Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(
                FacetDimension.OccupationGroup,
                OccupationGroup: ["grpA"],
                Municipality: ["knA"],
                Region: ["regA"]),
            TestContext.Current.CancellationToken);

        capturedDim.ShouldBe(FacetDimension.OccupationGroup);
        captured!.OccupationGroup.ShouldBe(["grpA"]);
        captured.Municipality.ShouldBe(["knA"]);
        captured.Region.ShouldBe(["regA"]);
    }

    // #551 PR-B D5/D7 — an active Distans selection must reach the port as filter context, else a
    // facet-count for another dimension counts against a different WHERE than the list (residual
    // inconsistency). The port's ExcludeDimension then decides whether to keep or drop it per facet.
    [Fact]
    public async Task Handle_ThreadsRemoteFilterContextToPort()
    {
        JobAdFilterCriteria? captured = null;
        _search.FacetCountsAsync(
                Arg.Do<JobAdFilterCriteria>(c => captured = c),
                Arg.Any<FacetDimension>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(FacetDimension.OccupationGroup, Remote: true),
            TestContext.Current.CancellationToken);

        captured!.Remote.ShouldBeTrue();
    }

    [Fact]
    public async Task Handle_PassesTheRawQToThePort()
    {
        // #2143 — the port parses Q, minus-words included, for every consumer; a handler that
        // parsed first would drop the excluded terms before they reached it.
        JobAdFilterCriteria? captured = null;
        _search.FacetCountsAsync(
                Arg.Do<JobAdFilterCriteria>(c => captured = c),
                Arg.Any<FacetDimension>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(
                FacetDimension.Municipality,
                Q: "  lärare   -deltid  "),
            TestContext.Current.CancellationToken);

        captured!.Q.ShouldBe("  lärare   -deltid  ");
    }

    // #2199 — the occupation-name picks are Yrke filter context, passed through as they came.
    [Fact]
    public async Task Handle_ThreadsOccupationNamesToThePort_AndNullIsEmpty()
    {
        var captured = new List<JobAdFilterCriteria>();
        _search.FacetCountsAsync(Arg.Do<JobAdFilterCriteria>(captured.Add), Arg.Any<FacetDimension>(), Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(FacetDimension.OccupationName, OccupationName: ["z5AM_ayf_WcL"]),
            TestContext.Current.CancellationToken);
        await handler.Handle(new GetFacetCountsQuery(FacetDimension.OccupationName), TestContext.Current.CancellationToken);

        captured.Select(c => c.OccupationName).ShouldBe([["z5AM_ayf_WcL"], []]);
    }

    [Fact]
    public async Task Handle_ReturnsPortResultUnchanged()
    {
        var counts = new Dictionary<string, int> { ["grpA"] = 12, ["grpB"] = 3 };
        _search.FacetCountsAsync(
                Arg.Any<JobAdFilterCriteria>(),
                Arg.Any<FacetDimension>(),
                Arg.Any<CancellationToken>())
            .Returns(counts);
        var handler = NewHandler();

        var result = await handler.Handle(
            new GetFacetCountsQuery(FacetDimension.OccupationGroup),
            TestContext.Current.CancellationToken);

        result.ShouldBeSameAs(counts);
    }

    // #2073 — the employer filter is context like the others. The personnummer-shaped value goes through too: the
    // list searches it, so a count that dropped it would count every employer.
    [Fact]
    public async Task Handle_ThreadsEmployersToThePortUnchanged_AndNullIsEmpty()
    {
        var captured = new List<JobAdFilterCriteria>();
        _search.FacetCountsAsync(Arg.Do<JobAdFilterCriteria>(captured.Add), Arg.Any<FacetDimension>(), Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());
        var handler = NewHandler();

        await handler.Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality, Employer: ["5566010101", "8112189876"]),
            TestContext.Current.CancellationToken);
        await handler.Handle(new GetFacetCountsQuery(FacetDimension.Municipality), TestContext.Current.CancellationToken);

        captured.Select(c => c.Employer).ShouldBe([["5566010101", "8112189876"], []]);
    }

    // #2565 — the view choices. The anonymous port must never see match or status data (ADR 0076 Decision 5), so a
    // choice that narrows the ads moves the whole read to the per-user port.

    [Fact]
    public async Task Handle_WithoutAViewChoice_UsesTheAnonymousPort_AndLooksNobodyUp()
    {
        _search.FacetCountsAsync(Arg.Any<JobAdFilterCriteria>(), Arg.Any<FacetDimension>(), Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());

        // Related occupations alone broaden a profile nothing asks for, in the list too.
        await NewHandler().Handle(
            new GetFacetCountsQuery(FacetDimension.Region, IncludeRelated: true), TestContext.Current.CancellationToken);

        await _search.Received(1).FacetCountsAsync(
            Arg.Any<JobAdFilterCriteria>(), FacetDimension.Region, Arg.Any<CancellationToken>());
        _perUserSearch.ReceivedCalls().ShouldBeEmpty();
        _profileBuilder.ReceivedCalls().ShouldBeEmpty();
        _db.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_MatchGrades_CountThroughThePerUserPort_WithTheProfileAndTheChosenGrades()
    {
        var profile = Profile("grp-stated");
        _profileBuilder.BuildFullForSortAsync(Arg.Any<CancellationToken>(), includeRelated: true).Returns(profile);
        var counts = new Dictionary<string, int> { ["grpA"] = 2 };
        JobAdFilterCriteria? filter = null;
        _perUserSearch.FacetCountsPerUserAsync(
                Arg.Do<JobAdFilterCriteria>(f => filter = f), FacetDimension.Municipality, profile,
                Arg.Is<IReadOnlyList<MatchGrade>>(g => g.SequenceEqual(new[] { MatchGrade.Good, MatchGrade.Strong })),
                JobAdStatusFilter.None, default, Arg.Any<CancellationToken>())
            .Returns(counts);

        var result = await NewHandler().Handle(
            new GetFacetCountsQuery(
                FacetDimension.Municipality,
                OccupationGroup: ["grp-filter"],
                Q: "lärare",
                MatchGrades: [MatchGrade.Good, MatchGrade.Strong],
                IncludeRelated: true,
                OnlyMatched: true),
            TestContext.Current.CancellationToken);

        result.ShouldBeSameAs(counts);
        filter!.OccupationGroup.ShouldBe(["grp-filter"]);
        filter.Q.ShouldBe("lärare");
        _search.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_OnlyMatchedWithoutGrades_CountsTheWholeFilterableBand()
    {
        _profileBuilder.BuildFullForSortAsync(Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Profile("grp-stated"));
        IReadOnlyList<MatchGrade>? grades = null;
        _perUserSearch.FacetCountsPerUserAsync(
                Arg.Any<JobAdFilterCriteria>(), Arg.Any<FacetDimension>(), Arg.Any<FullCandidateMatchProfile?>(),
                Arg.Do<IReadOnlyList<MatchGrade>>(g => grades = g),
                Arg.Any<JobAdStatusFilter>(), Arg.Any<JobSeekerId>(), Arg.Any<CancellationToken>())
            .Returns(EmptyCounts());

        await NewHandler().Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality, OnlyMatched: true), TestContext.Current.CancellationToken);

        grades.ShouldBe([MatchGrade.Basic, MatchGrade.Related, MatchGrade.Good, MatchGrade.Strong]);
    }

    [Fact]
    public async Task Handle_MatchChoicesWithoutAStatedOccupation_AreInert_SoTheAnonymousPortAnswers()
    {
        _profileBuilder.BuildFullForSortAsync(Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Profile());
        var counts = new Dictionary<string, int> { ["grpA"] = 12 };
        _search.FacetCountsAsync(Arg.Any<JobAdFilterCriteria>(), Arg.Any<FacetDimension>(), Arg.Any<CancellationToken>())
            .Returns(counts);

        var result = await NewHandler().Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality, MatchGrades: [MatchGrade.Strong], OnlyMatched: true),
            TestContext.Current.CancellationToken);

        result.ShouldBeSameAs(counts);
        _perUserSearch.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_StatusChoice_CountsForTheSignedInUsersJobSeeker_WithoutAProfile()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var userId = Guid.NewGuid();
        var mine = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        var somebodyElse = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(clock), clock).Value;
        using var db = TestAppDbContextFactory.Create();
        db.JobSeekers.AddRange(somebodyElse, mine);
        await db.SaveChangesAsync(ct);
        _currentUser.UserId.Returns(userId);
        var counts = new Dictionary<string, int> { ["grpA"] = 9 };
        _perUserSearch.FacetCountsPerUserAsync(
                Arg.Any<JobAdFilterCriteria>(), FacetDimension.Municipality, null,
                Arg.Is<IReadOnlyList<MatchGrade>>(g => g.Count == 0),
                new JobAdStatusFilter(SavedOnly: true, AppliedOnly: false, HideApplied: true), mine.Id,
                Arg.Any<CancellationToken>())
            .Returns(counts);

        var result = await NewHandler(db).Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality, SavedOnly: true, HideApplied: true), ct);

        result.ShouldBeSameAs(counts);
        _profileBuilder.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_StatusChoiceWithoutAJobSeeker_CountsNothing_LikeTheListsEmptyPage()
    {
        using var db = TestAppDbContextFactory.Create();
        _currentUser.UserId.Returns(Guid.NewGuid());

        var result = await NewHandler(db).Handle(
            new GetFacetCountsQuery(FacetDimension.Municipality, HideApplied: true), TestContext.Current.CancellationToken);

        result.ShouldBeEmpty();
        _search.ReceivedCalls().ShouldBeEmpty();
        _perUserSearch.ReceivedCalls().ShouldBeEmpty();
    }
}
