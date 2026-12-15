using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.NotificationFeed;
using Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;
using Jobbliggaren.Application.NotificationFeed.Sources;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Matching;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.NotificationFeed;

/// <summary>
/// #1666 — the bell's handler: no user gives an empty feed, every source answers once, and the merge
/// interleaves the sources newest first, capped.
/// </summary>
public class GetMyNotificationFeedQueryHandlerTests
{
    private static readonly DateTimeOffset T0 = NotificationFeedSeed.T0;

    private static NotificationFeedItemDto Item(
        NotificationFeedSourceKind kind, Guid adId, DateTimeOffset at, bool unread = true) =>
        new(kind, adId, "Roll", "Bolag AB", at, unread,
            kind == NotificationFeedSourceKind.Match ? NotifiableMatchGrade.Good : null);

    private static readonly NotificationFeedSettingsDto AllOn = new(true, true, true, true, true);

    private static NotificationFeedDto Merge(IReadOnlyList<NotificationSourceRead> reads, int maxItems) =>
        GetMyNotificationFeedQueryHandler.Merge(reads, maxItems, AllOn);

    private static GetMyNotificationFeedQueryHandler HandlerFor(Jobbliggaren.Infrastructure.Persistence.AppDbContext db, Guid userId)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        return new GetMyNotificationFeedQueryHandler(
            db, currentUser, Substitute.For<IMatchProfileBuilder>(), Substitute.For<IPerUserJobAdSearchQuery>());
    }

    private static NotificationSourceRead Read(
        NotificationFeedSourceKind kind, int? unread, DateTimeOffset? horizon,
        params NotificationFeedItemDto[] items) =>
        new(kind, unread, items.Length == 0 ? null : items.Max(i => i.OccurredAt), items, horizon);

    [Fact]
    public async Task Handle_WithoutASignedInUser_ReturnsTheEmptyFeed()
    {
        using var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);
        var handler = new GetMyNotificationFeedQueryHandler(
            db, currentUser, Substitute.For<IMatchProfileBuilder>(), Substitute.For<IPerUserJobAdSearchQuery>());

        var feed = await handler.Handle(new GetMyNotificationFeedQuery(), TestContext.Current.CancellationToken);

        feed.ShouldBeSameAs(NotificationFeedDto.Empty);
    }

    [Fact]
    public async Task Handle_AnswersOncePerSource_InListOrder()
    {
        using var db = TestAppDbContextFactory.Create();
        var userId = Guid.NewGuid();
        new NotificationFeedSeed().Seeker(db, userId, backgroundMatchConsent: true);
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        var handler = new GetMyNotificationFeedQueryHandler(
            db, currentUser, Substitute.For<IMatchProfileBuilder>(), Substitute.For<IPerUserJobAdSearchQuery>());

        var feed = await handler.Handle(new GetMyNotificationFeedQuery(), TestContext.Current.CancellationToken);

        feed.Sources.Select(s => s.Kind).ShouldBe(NotificationFeedSources.All.Select(s => s.Kind));
        feed.Sources.ShouldAllBe(s => s.UnreadCount == 0 && s.AcknowledgedThrough == null);
        feed.Items.ShouldBeEmpty();
    }

    // #2402 (security V32): with the whole bell off the answer is the user's switches and nothing else; no source runs.
    [Fact]
    public async Task Handle_WithTheBellOff_ReturnsTheSwitchesAndNoSource()
    {
        using var db = TestAppDbContextFactory.Create();
        var userId = Guid.NewGuid();
        var seeker = new NotificationFeedSeed().Seeker(db, userId, backgroundMatchConsent: true);
        seeker.SetNotificationFeed(on: false, FakeDateTimeProvider.Default);
        seeker.SetNotificationFeedFollowedAds(on: false, FakeDateTimeProvider.Default);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var feed = await HandlerFor(db, userId).Handle(new GetMyNotificationFeedQuery(), TestContext.Current.CancellationToken);

        feed.Items.ShouldBeEmpty();
        feed.Sources.ShouldBeEmpty();
        // The type switches keep their values while the bell is off.
        feed.Settings.ShouldBe(new NotificationFeedSettingsDto(
            Enabled: false, Matches: true, NonTopMatches: true, FollowedCompanyAds: false, CompanyWatchCriterionAds: true));
    }

    // #2402: the match switches are offered only under the consent the match rows are produced under.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_ProjectsTheSwitchesAsOnOff_AndTheMatchSwitchesOnlyUnderTheConsent(bool consent)
    {
        using var db = TestAppDbContextFactory.Create();
        var userId = Guid.NewGuid();
        var seeker = new NotificationFeedSeed().Seeker(db, userId, backgroundMatchConsent: consent);
        seeker.SetNotificationFeedNonTopMatches(on: false, FakeDateTimeProvider.Default);
        seeker.SetNotificationFeedCriterionAds(on: false, FakeDateTimeProvider.Default);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var feed = await HandlerFor(db, userId).Handle(new GetMyNotificationFeedQuery(), TestContext.Current.CancellationToken);

        feed.Settings.ShouldBe(new NotificationFeedSettingsDto(
            Enabled: true,
            Matches: consent ? true : null,
            NonTopMatches: consent ? false : null,
            FollowedCompanyAds: true,
            CompanyWatchCriterionAds: false));
        feed.Sources.Count.ShouldBe(NotificationFeedSources.All.Count);
    }

    [Fact]
    public async Task Handle_WithoutAnAccountBehindTheUser_ReturnsTheEmptyFeed()
    {
        using var db = TestAppDbContextFactory.Create();

        var feed = await HandlerFor(db, Guid.NewGuid()).Handle(new GetMyNotificationFeedQuery(), TestContext.Current.CancellationToken);

        feed.ShouldBeSameAs(NotificationFeedDto.Empty);
        feed.Settings.ShouldBe(NotificationFeedSettingsDto.None);
    }

    [Fact]
    public void Merge_PassesTheSettingsThroughUnchanged()
    {
        var settings = new NotificationFeedSettingsDto(true, null, null, false, true);

        GetMyNotificationFeedQueryHandler.Merge([], maxItems: 20, settings).Settings.ShouldBeSameAs(settings);
    }

    [Fact]
    public void Merge_InterleavesTheSourcesNewestFirst_AndPassesTheCountsThrough()
    {
        var newest = Guid.NewGuid();
        var followedAd = Guid.NewGuid();
        var oldest = Guid.NewGuid();
        var match = Read(NotificationFeedSourceKind.Match, 2, null,
            Item(NotificationFeedSourceKind.Match, newest, T0.AddHours(3)),
            Item(NotificationFeedSourceKind.Match, oldest, T0.AddHours(1)));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 1, null,
            Item(NotificationFeedSourceKind.FollowedCompanyAd, followedAd, T0.AddHours(2)));

        var feed = Merge([match, followed], maxItems: 20);

        feed.Items.Select(i => (i.Kind, i.JobAdId)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, newest),
            (NotificationFeedSourceKind.FollowedCompanyAd, followedAd),
            (NotificationFeedSourceKind.Match, oldest),
        ]);
        feed.Sources.Select(s => (s.Kind, s.UnreadCount)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, (int?)2),
            (NotificationFeedSourceKind.FollowedCompanyAd, (int?)1),
        ]);
    }

    [Fact]
    public void Merge_WhenTheMatchGateTurnsOffBetweenTheTwoReads_KeepsBothRowsOfTheAd_AndBothCounts()
    {
        var shared = Guid.NewGuid();
        var match = Read(NotificationFeedSourceKind.Match, 1, null,
            Item(NotificationFeedSourceKind.Match, shared, T0.AddHours(2)));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 1, null,
            Item(NotificationFeedSourceKind.FollowedCompanyAd, shared, T0.AddHours(1)));

        var feed = Merge([match, followed], maxItems: 20);

        feed.Items.Select(i => (i.Kind, i.JobAdId)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, shared),
            (NotificationFeedSourceKind.FollowedCompanyAd, shared),
        ]);
        feed.Sources.Select(s => (s.Kind, s.UnreadCount)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, (int?)1),
            (NotificationFeedSourceKind.FollowedCompanyAd, (int?)1),
        ]);
    }

    // The followed ad has the lowest id of the three, so its place after both matches is the kind's doing, not the id's.
    [Fact]
    public void Merge_BreaksATieByKindThenAdId()
    {
        var lowest = new Guid("00000000-0000-0000-0000-000000000001");
        var low = new Guid("00000000-0000-0000-0000-000000000002");
        var high = new Guid("00000000-0000-0000-0000-000000000003");
        var at = T0.AddHours(1);
        var match = Read(NotificationFeedSourceKind.Match, 2, null,
            Item(NotificationFeedSourceKind.Match, high, at),
            Item(NotificationFeedSourceKind.Match, low, at));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 1, null,
            Item(NotificationFeedSourceKind.FollowedCompanyAd, lowest, at));

        var feed = Merge([followed, match], maxItems: 20);

        feed.Items.Select(i => (i.Kind, i.JobAdId)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, low),
            (NotificationFeedSourceKind.Match, high),
            (NotificationFeedSourceKind.FollowedCompanyAd, lowest),
        ]);
    }

    // A windowed source may be missing READ rows at or before its horizon, so no read row that old is
    // shown from any source — an older read match must not stand where a followed ad the window never
    // read belongs. An UNREAD row is never cut: it is selected because it is unread (#2130, ADR 0162 D4).
    [Fact]
    public void Merge_StillClipsAReadRowAtTheHorizon()
    {
        var match = Read(NotificationFeedSourceKind.Match, 0, null,
            Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(5), unread: false),
            Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(1), unread: false));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 0, horizon: T0.AddHours(2),
            Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(3), unread: false),
            Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(2), unread: false));

        var feed = Merge([match, followed], maxItems: 20);

        feed.Items.Select(i => i.OccurredAt).ShouldBe([T0.AddHours(5), T0.AddHours(3)]);
    }

    [Fact]
    public void Merge_NeverClipsAnUnreadRowAtTheHorizon()
    {
        var match = Read(NotificationFeedSourceKind.Match, 2, null,
            Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(5)),
            Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(1)));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 2, horizon: T0.AddHours(2),
            Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(3)),
            Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(2)));

        var feed = Merge([match, followed], maxItems: 20);

        feed.Items.Select(i => i.OccurredAt).ShouldBe(
            [T0.AddHours(5), T0.AddHours(3), T0.AddHours(2), T0.AddHours(1)]);
        feed.Items.ShouldAllBe(i => i.IsUnread);
    }

    // The badge counts the three older unread follow rows, so the panel must show them: twenty newer
    // read matches cannot take their places (the fixed footer links were the only way out before).
    [Fact]
    public void Merge_TakesUnreadFirst_SoTwentyNewerReadMatchesNeverHideThreeOlderUnreadFollowRows()
    {
        var readMatches = Enumerable.Range(1, 20)
            .Select(i => Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(10).AddMinutes(i), unread: false))
            .ToArray();
        var unreadFollows = Enumerable.Range(1, 3)
            .Select(i => Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(1).AddMinutes(i)))
            .ToArray();
        var match = Read(NotificationFeedSourceKind.Match, 0, null, readMatches);
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 3, null, unreadFollows);

        var feed = Merge([match, followed], maxItems: 20);

        feed.Items.Count.ShouldBe(20);
        feed.Items.Where(i => i.IsUnread).Select(i => i.JobAdId)
            .ShouldBe(unreadFollows.OrderByDescending(i => i.OccurredAt).Select(i => i.JobAdId));
        feed.Items.Count(i => !i.IsUnread).ShouldBe(17);
    }

    [Fact]
    public void Merge_WithMoreUnreadThanTheCap_ShowsTheNewestUnreadAndNoReadRow()
    {
        var unread = Enumerable.Range(1, 25)
            .Select(i => Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddMinutes(i)))
            .ToArray();
        var read = Enumerable.Range(1, 5)
            .Select(i => Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(5).AddMinutes(i), unread: false))
            .ToArray();

        var feed = Merge(
            [Read(NotificationFeedSourceKind.Match, 0, null, read),
             Read(NotificationFeedSourceKind.FollowedCompanyAd, 25, null, unread)],
            maxItems: 20);

        feed.Items.Count.ShouldBe(20);
        feed.Items.ShouldAllBe(i => i.IsUnread);
        feed.Items.Select(i => i.OccurredAt).ShouldBe(
            unread.OrderByDescending(i => i.OccurredAt).Take(20).Select(i => i.OccurredAt));
        feed.Sources.Single(s => s.Kind == NotificationFeedSourceKind.FollowedCompanyAd).UnreadCount.ShouldBe(25);
    }

    [Fact]
    public void Merge_FillsTheRestWithTheNewestReadRows()
    {
        var unread = Enumerable.Range(1, 3)
            .Select(i => Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(1).AddMinutes(i)))
            .ToArray();
        var read = Enumerable.Range(1, 20)
            .Select(i => Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(10).AddMinutes(i), unread: false))
            .ToArray();

        var feed = Merge(
            [Read(NotificationFeedSourceKind.Match, 0, null, read),
             Read(NotificationFeedSourceKind.FollowedCompanyAd, 3, null, unread)],
            maxItems: 20);

        feed.Items.Count(i => i.IsUnread).ShouldBe(3);
        feed.Items.Where(i => !i.IsUnread).Select(i => i.OccurredAt).ShouldBe(
            read.OrderByDescending(i => i.OccurredAt).Take(17).Select(i => i.OccurredAt));
    }

    // The selection is displayed by time, never regrouped: a row does not move when its state changes.
    [Fact]
    public void Merge_DisplaysTheSelectionByTime_TiesByKindThenAdId()
    {
        var lowest = new Guid("00000000-0000-0000-0000-000000000001");
        var low = new Guid("00000000-0000-0000-0000-000000000002");
        var high = new Guid("00000000-0000-0000-0000-000000000003");
        var at = T0.AddHours(1);
        var match = Read(NotificationFeedSourceKind.Match, 0, null,
            Item(NotificationFeedSourceKind.Match, high, at, unread: false),
            Item(NotificationFeedSourceKind.Match, low, at, unread: false),
            Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), at.AddHours(1), unread: false));
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, 1, null,
            Item(NotificationFeedSourceKind.FollowedCompanyAd, lowest, at));

        var feed = Merge([followed, match], maxItems: 20);

        feed.Items.Select(i => (i.Kind, i.IsUnread)).ShouldBe(
        [
            (NotificationFeedSourceKind.Match, false),
            (NotificationFeedSourceKind.Match, false),
            (NotificationFeedSourceKind.Match, false),
            (NotificationFeedSourceKind.FollowedCompanyAd, true),
        ]);
        feed.Items.Skip(1).Select(i => i.JobAdId).ShouldBe([low, high, lowest]);
    }

    // A source that refused to count still returned its rows; the preference for unread rows does not
    // depend on the number, which is only the badge's.
    [Fact]
    public void Merge_InTheRefusedState_StillPrefersUnreadRows()
    {
        var readMatches = Enumerable.Range(1, 20)
            .Select(i => Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddHours(10).AddMinutes(i), unread: false))
            .ToArray();
        var unreadFollows = Enumerable.Range(1, 2)
            .Select(i => Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(1).AddMinutes(i)))
            .ToArray();

        var feed = Merge(
            [Read(NotificationFeedSourceKind.Match, 0, null, readMatches),
             Read(NotificationFeedSourceKind.FollowedCompanyAd, unread: null, null, unreadFollows)],
            maxItems: 20);

        feed.Items.Count(i => i.IsUnread).ShouldBe(2);
        feed.Items.Count.ShouldBe(20);
        feed.Sources.Single(s => s.Kind == NotificationFeedSourceKind.FollowedCompanyAd).UnreadCount.ShouldBeNull();
    }

    [Fact]
    public void Merge_CapsTheRows_ButNeverTheCounts()
    {
        var items = Enumerable.Range(1, 25)
            .Select(i => Item(NotificationFeedSourceKind.Match, Guid.NewGuid(), T0.AddMinutes(i)))
            .ToArray();
        var match = Read(NotificationFeedSourceKind.Match, 25, null, items);

        var feed = Merge([match], maxItems: 20);

        feed.Items.Count.ShouldBe(20);
        feed.Items[0].OccurredAt.ShouldBe(T0.AddMinutes(25));
        feed.Sources.ShouldHaveSingleItem().UnreadCount.ShouldBe(25);
    }

    [Fact]
    public void Merge_PassesARefusedCountThroughAsNull()
    {
        var followed = Read(NotificationFeedSourceKind.FollowedCompanyAd, unread: null, null,
            Item(NotificationFeedSourceKind.FollowedCompanyAd, Guid.NewGuid(), T0.AddHours(1)));

        var feed = Merge([followed], maxItems: 20);

        feed.Sources.ShouldHaveSingleItem().UnreadCount.ShouldBeNull();
        feed.Items.ShouldHaveSingleItem();
    }
}
