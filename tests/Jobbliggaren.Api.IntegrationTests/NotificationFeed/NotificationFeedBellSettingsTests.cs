using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using static Jobbliggaren.Api.IntegrationTests.NotificationFeed.NotificationFeedTestSeed;

namespace Jobbliggaren.Api.IntegrationTests.NotificationFeed;

/// <summary>
/// #2402 - the bell's own settings end to end against Testcontainers Postgres: the switch for the whole bell, the grade
/// floor for matches, "Rensa alla" and the backlog each switch-on marks. Only a real provider proves that the floor,
/// the master conjunct and the clear translate, and only the wired stack proves the surface: the 204 for every owner,
/// the 400s, the routes that must not collide and the two buckets. Every seed goes through an aggregate; a switch's
/// stamp is written by the aggregate's own setter with the clock set to the instant the case needs. Every test uses
/// fresh users (the shared <c>[Collection("Api")]</c> database is never reset).
/// </summary>
[Collection("Api")]
public class NotificationFeedBellSettingsTests(ApiFactory factory)
{
    private const string Matches = "matches";
    private const string FollowedAds = "followed-company-ads";
    private const string Criterion = "company-watch-criterion-ads";

    private const string Master = "Master";
    private const string Type = "Type";
    private const string Floor = "Floor";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string KindOf(string source) => source switch
    {
        Matches => "Match",
        FollowedAds => "FollowedCompanyAd",
        Criterion => "CompanyWatchCriterionAd",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    // ── seeding ──────────────────────────────────────────────────────────────────────────────

    private sealed record Producer(string Source, CompanyWatchId Watch, CompanyWatchCriterionId Criterion);

    private async Task<Producer> ProducerAsync(string source, Guid userId) => new(
        source,
        source == FollowedAds ? await SeedWatchAsync(factory, userId, Ct) : default,
        source == Criterion ? await SeedCriterionAsync(factory, userId, Ct) : default);

    private Task SeedRowAsync(Producer producer, Guid userId, JobAdId ad, DateTimeOffset at) =>
        producer.Source switch
        {
            Matches => SeedMatchAsync(factory, userId, ad, at, Ct),
            FollowedAds => SeedHitAsync(factory, userId, ad, producer.Watch, at, Ct),
            Criterion => SeedCriterionHitAsync(factory, producer.Criterion, ad, at, Ct),
            _ => throw new ArgumentOutOfRangeException(nameof(producer), producer.Source, null),
        };

    private async Task ConsentAsync(Guid userId, bool enabled)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct);
        seeker.UpdateNotificationConsent(enabled, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>
    /// A switch turned off at <paramref name="at"/>: the aggregate's own setter, with the clock at that instant, which is
    /// how the request writes it at "now". Lets a case order its stamps among its rows.
    /// </summary>
    private async Task SwitchOffAtAsync(Guid userId, string source, string which, DateTimeOffset at)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct);
        var clock = new FakeDateTimeProvider(at);
        switch (which, source)
        {
            case (Master, _): seeker.SetNotificationFeed(false, clock); break;
            case (Floor, _): seeker.SetNotificationFeedNonTopMatches(false, clock); break;
            case (Type, Matches): seeker.SetNotificationFeedMatches(false, clock); break;
            case (Type, FollowedAds): seeker.SetNotificationFeedFollowedAds(false, clock); break;
            case (Type, Criterion): seeker.SetNotificationFeedCriterionAds(false, clock); break;
            default: throw new ArgumentOutOfRangeException(nameof(which), which, null);
        }

        await db.SaveChangesAsync(Ct);
    }

    private async Task ReadMatchInBellAsync(Guid userId, JobAdId adId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.UserJobAdMatches.Where(m => m.UserId == userId && m.JobAdId == adId)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.ReadInNotificationFeed, true), Ct);
    }

    // ── the requests ─────────────────────────────────────────────────────────────────────────

    private static string SwitchPath(string source, string which) => which switch
    {
        Master => FeedPath,
        Floor => $"{FeedPath}/non-top-matches",
        _ => $"{FeedPath}/{source}",
    };

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string path, bool enabled) =>
        client.PutAsJsonAsync(path, new { enabled }, Ct);

    private static Task<HttpResponseMessage> ClearAsync(HttpClient client, string source, DateTimeOffset? token) =>
        client.PostAsJsonAsync($"{FeedPath}/{source}/dismiss", new { throughToken = token?.ToString("O") }, Ct);

    // ── reading back ─────────────────────────────────────────────────────────────────────────

    private async Task<JobSeeker> SeekerAsync(Guid userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct);
    }

    private async Task<int> AuditRowsAsync(Guid userId)
    {
        var jobSeekerId = (await SeekerAsync(userId)).Id.Value;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditLogEntries.CountAsync(a => a.AggregateId == jobSeekerId, Ct);
    }

    /// <summary>The bell's two flags on every row of the ad in the source, never an empty list.</summary>
    private async Task<List<(bool Read, bool Dismissed)>> FlagsAsync(Guid userId, string source, JobAdId ad)
    {
        List<(bool Read, bool Dismissed)> flags = source switch
        {
            Matches => [MatchFlags(await MatchRowAsync(factory, userId, ad, Ct))],
            FollowedAds => [.. (await HitRowsAsync(factory, userId, ad, Ct)).Select(h => (h.ReadInNotificationFeed, h.DismissedFromNotificationFeed))],
            _ => [.. (await CriterionHitRowsAsync(factory, userId, ad, Ct)).Select(h => (h.ReadInNotificationFeed, h.DismissedFromNotificationFeed))],
        };
        flags.ShouldNotBeEmpty();
        return flags;
    }

    private static (bool Read, bool Dismissed) MatchFlags(UserJobAdMatch match) =>
        (match.ReadInNotificationFeed, match.DismissedFromNotificationFeed);

    private async Task<bool> ReadAsync(Guid userId, string source, JobAdId ad) =>
        (await FlagsAsync(userId, source, ad)).All(f => f.Read);

    private static GetMyNotificationFeedQueryHandler HandlerFor(AppDbContext db, Guid userId)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        return new GetMyNotificationFeedQueryHandler(
            db, currentUser, Substitute.For<IMatchProfileBuilder>(), Substitute.For<IPerUserJobAdSearchQuery>());
    }

    // ── T2: the backlog's min-rule ──────────────────────────────────────────────────────────

    /// <summary>Every non-empty subset of <paramref name="items"/>, in every order.</summary>
    private static IEnumerable<string[]> Orders(string[] items, string[] prefix)
    {
        if (prefix.Length > 0)
            yield return prefix;
        foreach (var item in items.Except(prefix))
            foreach (var order in Orders(items, [.. prefix, item]))
                yield return order;
    }

    /// <summary>Each order the three match stamps can be set in, and each of the set switches as the one turned on.</summary>
    public static TheoryData<string, string> MatchCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var order in Orders([Master, Type, Floor], []))
            foreach (var on in order)
                data.Add(string.Join(',', order), on);
        return data;
    }

    /// <summary>
    /// The same for the two sources the floor never reaches: the floor's stamp is among the orders, and the switch turned
    /// on is one that marks this source's backlog.
    /// </summary>
    public static TheoryData<string, string, string> UngradedCases()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var source in (string[])[FollowedAds, Criterion])
            foreach (var order in Orders([Master, Type, Floor], []))
                foreach (var on in order.Where(o => o != Floor))
                    data.Add(source, string.Join(',', order), on);
        return data;
    }

    // Stamps at +10, +20, +30 minutes in the order given; rows on either side of each. The oracle is written as the rule
    // reads, not as the code computes it: a row is marked when a stamp that hides it now was set before it was created.
    private static DateTimeOffset StampAt(int position) => Base.AddMinutes(10 * (position + 1));

    private static readonly int[] RowMinutes = [5, 15, 25, 35];

    private static bool Expected(DateTimeOffset createdAt, IEnumerable<string> hiders, string[] order) =>
        hiders.Any(h => Array.IndexOf(order, h) is var i and >= 0 && StampAt(i) < createdAt);

    [Theory]
    [MemberData(nameof(MatchCases))]
    public async Task A_switch_on_marks_every_match_created_after_the_earliest_stamp_that_hides_it(string stamps, string on)
    {
        var order = stamps.Split(',');
        var (client, userId) = await RegisterUserAsync(factory, "backlog-match", Ct);
        await ConsentAsync(userId, true);
        List<(JobAdId Ad, DateTimeOffset At, NotifiableMatchGrade Grade)> rows = [];
        foreach (var minute in RowMinutes)
        {
            foreach (var grade in (NotifiableMatchGrade[])[NotifiableMatchGrade.Top, NotifiableMatchGrade.Strong])
            {
                var ad = await SeedAdAsync(factory, $"{grade} {minute}", Ct);
                await SeedMatchAsync(factory, userId, ad, grade, Base.AddMinutes(minute), Ct);
                rows.Add((ad, Base.AddMinutes(minute), grade));
            }
        }

        for (var i = 0; i < order.Length; i++)
            await SwitchOffAtAsync(userId, Matches, order[i], StampAt(i));

        (await PutAsync(client, SwitchPath(Matches, on), true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var (ad, at, grade) in rows)
        {
            string[] hiders = grade == NotifiableMatchGrade.Top ? [Master, Type] : [Master, Type, Floor];
            (await ReadAsync(userId, Matches, ad)).ShouldBe(
                Expected(at, hiders, order), $"{grade} created at +{(at - Base).TotalMinutes} min, stamps {stamps}, on {on}");
        }

        var preferences = (await SeekerAsync(userId)).Preferences;
        (on == Master ? preferences.NotificationFeedOffAt
            : on == Floor ? preferences.NotificationFeedNonTopMatchesOffAt
            : preferences.NotificationFeedMatchesOffAt).ShouldBeNull("the switch turned on clears its own stamp");
    }

    [Theory]
    [MemberData(nameof(UngradedCases))]
    public async Task A_switch_on_marks_every_followed_or_criterion_row_after_the_earliest_stamp_and_the_floor_hides_none(
        string source, string stamps, string on)
    {
        var order = stamps.Split(',');
        var (client, userId) = await RegisterUserAsync(factory, $"backlog-{source}", Ct);
        await ConsentAsync(userId, true);
        var producer = await ProducerAsync(source, userId);
        List<(JobAdId Ad, DateTimeOffset At)> rows = [];
        foreach (var minute in RowMinutes)
        {
            var ad = await SeedAdAsync(factory, $"Rad {minute}", Ct);
            await SeedRowAsync(producer, userId, ad, Base.AddMinutes(minute));
            rows.Add((ad, Base.AddMinutes(minute)));
        }

        for (var i = 0; i < order.Length; i++)
            await SwitchOffAtAsync(userId, source, order[i], StampAt(i));

        (await PutAsync(client, SwitchPath(source, on), true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var (ad, at) in rows)
            (await ReadAsync(userId, source, ad)).ShouldBe(
                Expected(at, [Master, Type], order), $"created at +{(at - Base).TotalMinutes} min, stamps {stamps}, on {on}");
    }

    // dotnet-architect's case: the master off at T1, the type at T2, the master back on while the type stays off. "The later
    // stamp" would mark only what came after T2, and the rows between T1 and T2 would flood in when the type comes back.
    [Fact]
    public async Task The_master_on_before_the_type_marks_from_the_masters_stamp_and_nothing_floods_when_the_type_returns()
    {
        var (client, userId) = await RegisterUserAsync(factory, "backlog-t1-t2", Ct);
        await ConsentAsync(userId, true);
        var before = await SeedAdAsync(factory, "Före T1", Ct);
        var between = await SeedAdAsync(factory, "Mellan T1 och T2", Ct);
        var afterMasterOn = await SeedAdAsync(factory, "Medan typen var av", Ct);
        await SeedMatchAsync(factory, userId, before, Base.AddMinutes(5), Ct);
        await SeedMatchAsync(factory, userId, between, Base.AddMinutes(15), Ct);
        await SwitchOffAtAsync(userId, Matches, Master, Base.AddMinutes(10));
        await SwitchOffAtAsync(userId, Matches, Type, Base.AddMinutes(20));

        (await PutAsync(client, FeedPath, true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ReadAsync(userId, Matches, between)).ShouldBeTrue();
        (await ReadAsync(userId, Matches, before)).ShouldBeFalse();

        await SeedMatchAsync(factory, userId, afterMasterOn, Base.AddMinutes(25), Ct);
        (await PutAsync(client, $"{FeedPath}/{Matches}", true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ReadAsync(userId, Matches, afterMasterOn)).ShouldBeTrue();
        var feed = await GetFeedAsync(client, Ct);
        Source(feed, "Match").UnreadCount.ShouldBe(1, "only the row from before either stamp is unread");
        feed.Items.Where(i => i.IsUnread).Select(i => i.JobAdId).ShouldBe([before.Value]);
    }

    // The match backlog keeps the consent EXISTS (security V40): with the consent withdrawn through the production endpoint
    // the master's switch-on marks the followed company's row and leaves the match. The control differs only in the consent.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_whole_bells_backlog_marks_a_match_only_under_the_consent(bool consent)
    {
        var (client, userId) = await RegisterUserAsync(factory, "backlog-consent", Ct);
        await ConsentAsync(userId, true);
        if (!consent)
        {
            (await client.PutAsJsonAsync("/api/v1/me/background-match-notification-consent", new { enabled = false }, Ct))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var match = await SeedAdAsync(factory, "Match", Ct);
        var followed = await SeedAdAsync(factory, "Följd", Ct);
        await SeedMatchAsync(factory, userId, match, Base.AddMinutes(15), Ct);
        await SeedHitAsync(factory, userId, followed, await SeedWatchAsync(factory, userId, Ct), Base.AddMinutes(15), Ct);
        await SwitchOffAtAsync(userId, Matches, Master, Base.AddMinutes(10));

        (await PutAsync(client, FeedPath, true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ReadAsync(userId, Matches, match)).ShouldBe(consent);
        (await ReadAsync(userId, FollowedAds, followed)).ShouldBeTrue();
    }

    // ── T3: the grade floor ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Under_the_floor_only_a_Top_match_reaches_the_bell_and_the_others_return_unread_when_it_lifts()
    {
        var (client, userId) = await RegisterUserAsync(factory, "floor-grades", Ct);
        await ConsentAsync(userId, true);
        var good = await SeedAdAsync(factory, "Bra", Ct);
        var strong = await SeedAdAsync(factory, "Stark", Ct);
        var top = await SeedAdAsync(factory, "Topp", Ct);
        await SeedMatchAsync(factory, userId, good, NotifiableMatchGrade.Good, Base.AddMinutes(1), Ct);
        await SeedMatchAsync(factory, userId, strong, NotifiableMatchGrade.Strong, Base.AddMinutes(2), Ct);
        await SeedMatchAsync(factory, userId, top, NotifiableMatchGrade.Top, Base.AddMinutes(3), Ct);

        (await PutAsync(client, $"{FeedPath}/non-top-matches", false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var floored = await GetFeedAsync(client, Ct);
        floored.Settings.NonTopMatches.ShouldBe(false);
        floored.Items.Select(i => (i.Kind, i.JobAdId)).ShouldBe([("Match", top.Value)]);
        Source(floored, "Match").UnreadCount.ShouldBe(1);

        (await PutAsync(client, $"{FeedPath}/non-top-matches", true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var lifted = await GetFeedAsync(client, Ct);
        lifted.Settings.NonTopMatches.ShouldBe(true);
        lifted.Items.Select(i => i.JobAdId).ShouldBe([top.Value, strong.Value, good.Value]);
        lifted.Items.ShouldAllBe(i => i.IsUnread, "what was unread before the floor is unread again");
        Source(lifted, "Match").UnreadCount.ShouldBe(3);
    }

    // The statement that names the newest unread rows when read rows crowd them out of the window carries the floor too:
    // twenty newer Top rows read in the bell, then an unread Good row, then an unread Top row.
    [Fact]
    public async Task Under_the_floor_the_unread_rows_named_beyond_the_window_are_Top_rows_only()
    {
        var (client, userId) = await RegisterUserAsync(factory, "floor-fallback", Ct);
        await ConsentAsync(userId, true);
        var unreadTop = await SeedAdAsync(factory, "Oläst topp", Ct);
        var unreadGood = await SeedAdAsync(factory, "Oläst bra", Ct);
        await SeedMatchAsync(factory, userId, unreadTop, NotifiableMatchGrade.Top, Base.AddMinutes(1), Ct);
        await SeedMatchAsync(factory, userId, unreadGood, NotifiableMatchGrade.Good, Base.AddMinutes(2), Ct);
        for (var n = 1; n <= GetMyNotificationFeedQueryHandler.MaxItems; n++)
        {
            var read = await SeedAdAsync(factory, $"Läst {n}", Ct);
            await SeedMatchAsync(factory, userId, read, NotifiableMatchGrade.Top, Base.AddMinutes(10 + n), Ct);
            await ReadMatchInBellAsync(userId, read);
        }

        await SwitchOffAtAsync(userId, Matches, Floor, Base.AddMinutes(100));

        var feed = await GetFeedAsync(client, Ct);
        Source(feed, "Match").UnreadCount.ShouldBe(1);
        feed.Items.Where(i => i.IsUnread).Select(i => i.JobAdId).ShouldBe([unreadTop.Value]);
        feed.Items.ShouldNotContain(i => i.JobAdId == unreadGood.Value);
    }

    // B3: the floor is an equality on the stored name, never an ordinal comparison over the grade.
    [Fact]
    public async Task The_floor_compares_the_grade_by_equality_in_every_statement()
    {
        var (_, userId) = await RegisterUserAsync(factory, "floor-sql", Ct);
        await ConsentAsync(userId, true);
        await SeedMatchAsync(factory, userId, await SeedAdAsync(factory, "M", Ct), NotifiableMatchGrade.Good, Base.AddMinutes(1), Ct);
        await SwitchOffAtAsync(userId, Matches, Floor, Base.AddMinutes(5));

        using var scope = factory.Services.CreateScope();
        var texts = new StatementText();
        await using var db = NewContext(scope, texts);
        await HandlerFor(db, userId).Handle(new GetMyNotificationFeedQuery(), Ct);

        var comparisons = texts.Texts
            .SelectMany(t => Regex.Matches(t, @"\.grade\s*(=|<>|<=|>=|<|>|IN\b)\s*[^\s,)]*", RegexOptions.IgnoreCase))
            .Select(m => m.Value)
            .ToList();
        texts.Texts[0].ShouldContain("NotificationFeedNonTopMatchesOffAt", Case.Sensitive);
        comparisons.ShouldNotBeEmpty("the floor reaches the statements");
        comparisons.ShouldAllBe(c => Regex.IsMatch(c, @"^\.grade\s*=\s*'Top'$", RegexOptions.IgnoreCase));
    }

    // One notification per ad (ADR 0173) under the floor: a hidden match no longer holds its ad, so the lower source lists it;
    // with the floor lifted the match holds it again. A Top match holds it either way.
    [Theory]
    [InlineData(FollowedAds)]
    [InlineData(Criterion)]
    public async Task Under_the_floor_a_lower_grades_ad_is_listed_by_the_lower_source_and_held_by_the_match_without_it(string source)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"floor-held-{source}", Ct);
        await ConsentAsync(userId, true);
        var producer = await ProducerAsync(source, userId);
        var good = await SeedAdAsync(factory, "Bra", Ct);
        var top = await SeedAdAsync(factory, "Topp", Ct);
        await SeedMatchAsync(factory, userId, good, NotifiableMatchGrade.Good, Base.AddMinutes(1), Ct);
        await SeedMatchAsync(factory, userId, top, NotifiableMatchGrade.Top, Base.AddMinutes(2), Ct);
        await SeedRowAsync(producer, userId, good, Base.AddMinutes(3));
        await SeedRowAsync(producer, userId, top, Base.AddMinutes(4));

        (await GetFeedAsync(client, Ct)).Items.Select(i => (i.Kind, i.JobAdId))
            .ShouldBe([("Match", good.Value), ("Match", top.Value)], ignoreOrder: true);

        (await PutAsync(client, $"{FeedPath}/non-top-matches", false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetFeedAsync(client, Ct)).Items.Select(i => (i.Kind, i.JobAdId))
            .ShouldBe([(KindOf(source), good.Value), ("Match", top.Value)], ignoreOrder: true);
    }

    // ── T4: "Rensa alla" ────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Matches)]
    [InlineData(FollowedAds)]
    [InlineData(Criterion)]
    public async Task Rensa_alla_clears_every_row_through_the_token_beyond_the_twenty_and_keeps_a_row_after_it(string source)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"clear-beyond-{source}", Ct);
        await ConsentAsync(userId, true);
        var producer = await ProducerAsync(source, userId);
        List<JobAdId> through = [];
        for (var n = 1; n <= GetMyNotificationFeedQueryHandler.MaxItems + 5; n++)
        {
            var ad = await SeedAdAsync(factory, $"Rad {n}", Ct);
            await SeedRowAsync(producer, userId, ad, Base.AddMinutes(n));
            through.Add(ad);
        }

        var token = Source(await GetFeedAsync(client, Ct), KindOf(source)).AcknowledgedThrough;
        token.ShouldNotBeNull();
        var later = await SeedAdAsync(factory, "Efter läsningen", Ct);
        await SeedRowAsync(producer, userId, later, token.Value.AddMinutes(1));

        (await ClearAsync(client, source, token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var ad in through)
            (await FlagsAsync(userId, source, ad)).ShouldAllBe(f => f.Read && f.Dismissed);
        (await FlagsAsync(userId, source, later)).ShouldAllBe(f => !f.Read && !f.Dismissed);
        (await GetFeedAsync(client, Ct)).Items.Select(i => i.JobAdId).ShouldBe([later.Value]);
    }

    // V41: null is the token the feed returns when nothing is new. Match and follow then clear through the watermark they
    // read inside the statement; the criterion source has no token to fall back on and clears nothing.
    [Theory]
    [InlineData(Matches, "/api/v1/me/matches/seen")]
    [InlineData(FollowedAds, "/api/v1/me/followed-company-ads/seen")]
    [InlineData(Criterion, null)]
    public async Task A_null_token_clears_through_the_watermark_for_match_and_follow_and_nothing_for_the_criterion_source(
        string source, string? watermarkPath)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"clear-null-{source}", Ct);
        await ConsentAsync(userId, true);
        var producer = await ProducerAsync(source, userId);
        var seen = await SeedAdAsync(factory, "Sedd", Ct);
        var unseen = await SeedAdAsync(factory, "Ny", Ct);
        await SeedRowAsync(producer, userId, seen, Base.AddMinutes(1));
        await SeedRowAsync(producer, userId, unseen, Base.AddMinutes(10));
        if (watermarkPath is not null)
        {
            (await client.PostAsJsonAsync(watermarkPath, new { seenThrough = Base.AddMinutes(1).ToString("O") }, Ct))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await ClearAsync(client, source, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var clearsThroughTheWatermark = watermarkPath is not null;
        (await FlagsAsync(userId, source, seen)).ShouldAllBe(f => f.Dismissed == clearsThroughTheWatermark);
        (await FlagsAsync(userId, source, unseen)).ShouldAllBe(f => !f.Dismissed && !f.Read);
    }

    // senior-cto-advisor's M2 ruling (2026-12-15): the Branschbevakning source clears only what NewHits admits. The scan
    // deletes no hit of a criterion it answers TooBroad, and its next Scanned answer lists them again, so clearing them
    // would act on rows the user never saw.
    [Fact]
    public async Task Rensa_alla_keeps_the_hits_of_a_criterion_last_answered_too_broad_and_the_bell_lists_them_once_it_scans_again()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-too-broad", Ct);
        var listed = await SeedCriterionAsync(factory, userId, Ct);
        var tooBroad = await SeedCriterionAsync(factory, userId, CompanyWatchCriterionScanOutcome.Scanned, ["62010"], Ct);
        var shown = await SeedAdAsync(factory, "Listad", Ct);
        var held = await SeedAdAsync(factory, "Från en bevakning som blev för bred", Ct);
        await SeedCriterionHitAsync(factory, tooBroad, held, Base.AddMinutes(1), Ct);
        await SeedCriterionHitAsync(factory, listed, shown, Base.AddMinutes(2), Ct);
        await RecordScanAsync(factory, tooBroad, CompanyWatchCriterionScanOutcome.TooBroad, Base.AddMinutes(3), Ct);

        var token = Source(await GetFeedAsync(client, Ct), KindOf(Criterion)).AcknowledgedThrough;
        token.ShouldNotBeNull();
        token.Value.ShouldBeGreaterThan(Base.AddMinutes(1), "the held hit is no newer than the token");
        (await ClearAsync(client, Criterion, token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(userId, Criterion, shown)).ShouldAllBe(f => f.Read && f.Dismissed);
        (await FlagsAsync(userId, Criterion, held)).ShouldAllBe(f => !f.Read && !f.Dismissed);

        await RecordScanAsync(factory, tooBroad, CompanyWatchCriterionScanOutcome.Scanned, Base.AddMinutes(4), Ct);
        (await GetFeedAsync(client, Ct)).Items.Select(i => i.JobAdId).ShouldBe([held.Value]);
    }

    // senior-cto-advisor's panel routing (2026-12-15, dotnet-architect's finding): an unfollow keeps the watch's hits and a
    // refollow revives the same watch, so the follow source clears no hit of a watch the user no longer follows.
    [Fact]
    public async Task Rensa_alla_keeps_the_hits_of_an_unfollowed_company_and_the_bell_lists_them_once_it_is_followed_again()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-unfollowed", Ct);
        var orgNrA = "55" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var orgNrB = "55" + Random.Shared.Next(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var watchA = await FollowAsync(client, orgNrA);
        var watchB = await FollowAsync(client, orgNrB);
        var adA = await SeedAdAsync(factory, "Avföljt företag", Ct);
        var adB = await SeedAdAsync(factory, "Följt företag", Ct);
        await SeedHitAsync(factory, userId, adA, watchA, Base.AddMinutes(1), Ct);
        await SeedHitAsync(factory, userId, adB, watchB, Base.AddMinutes(2), Ct);
        (await client.DeleteAsync($"/api/v1/me/company-watches/{watchA.Value}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var token = Source(await GetFeedAsync(client, Ct), KindOf(FollowedAds)).AcknowledgedThrough;
        token.ShouldNotBeNull();
        token.Value.ShouldBeGreaterThan(Base.AddMinutes(1), "the unfollowed company's hit is no newer than the token");
        (await ClearAsync(client, FollowedAds, token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, FollowedAds, adB)).ShouldAllBe(f => f.Read && f.Dismissed);

        (await FollowAsync(client, orgNrA)).ShouldBe(watchA, "a refollow revives the same watch");
        (await GetFeedAsync(client, Ct)).Items.Select(i => i.JobAdId).ShouldBe([adA.Value]);
    }

    private static async Task<CompanyWatchId> FollowAsync(HttpClient client, string organizationNumber)
    {
        var response = await client.PostAsJsonAsync("/api/v1/me/company-watches", new { organizationNumber }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return new CompanyWatchId(body.GetProperty("id").GetGuid());
    }

    [Theory]
    [InlineData(Matches, Master)]
    [InlineData(Matches, Type)]
    [InlineData(FollowedAds, Master)]
    [InlineData(FollowedAds, Type)]
    [InlineData(Criterion, Master)]
    [InlineData(Criterion, Type)]
    public async Task Rensa_alla_writes_nothing_while_the_bell_or_the_type_is_off_and_still_answers_204(string source, string which)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"clear-off-{source}", Ct);
        await ConsentAsync(userId, true);
        var ad = await SeedAdAsync(factory, "Rad", Ct);
        await SeedRowAsync(await ProducerAsync(source, userId), userId, ad, Base.AddMinutes(1));
        (await PutAsync(client, SwitchPath(source, which), false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ClearAsync(client, source, Base.AddDays(1))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(userId, source, ad)).ShouldAllBe(f => !f.Read && !f.Dismissed);
    }

    // ADR 0173 D5': a row the bell holds under a higher source is still the source's row, and the clear takes it. A match
    // the floor hides is not one the bell can list (V41), and the clear leaves it.
    [Fact]
    public async Task Rensa_alla_clears_a_held_row_and_leaves_a_match_the_floor_hides()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-held-floor", Ct);
        await ConsentAsync(userId, true);
        var watch = await SeedWatchAsync(factory, userId, Ct);
        var heldAd = await SeedAdAsync(factory, "Hållen", Ct);
        await SeedMatchAsync(factory, userId, heldAd, NotifiableMatchGrade.Strong, Base.AddMinutes(1), Ct);
        await SeedHitAsync(factory, userId, heldAd, watch, Base.AddMinutes(2), Ct);
        var good = await SeedAdAsync(factory, "Bra", Ct);
        var top = await SeedAdAsync(factory, "Topp", Ct);
        await SeedMatchAsync(factory, userId, good, NotifiableMatchGrade.Good, Base.AddMinutes(3), Ct);
        await SeedMatchAsync(factory, userId, top, NotifiableMatchGrade.Top, Base.AddMinutes(4), Ct);

        (await GetFeedAsync(client, Ct)).Items.ShouldNotContain(i => i.Kind == "FollowedCompanyAd", "the match holds the ad");
        (await ClearAsync(client, FollowedAds, Base.AddMinutes(10))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, FollowedAds, heldAd)).ShouldAllBe(f => f.Read && f.Dismissed);

        (await PutAsync(client, $"{FeedPath}/non-top-matches", false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClearAsync(client, Matches, Base.AddMinutes(10))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(userId, Matches, top)).ShouldAllBe(f => f.Read && f.Dismissed);
        (await FlagsAsync(userId, Matches, good)).ShouldAllBe(f => !f.Read && !f.Dismissed);
        (await FlagsAsync(userId, Matches, heldAd)).ShouldAllBe(f => !f.Read && !f.Dismissed);
    }

    [Fact]
    public async Task Rensa_alla_clears_a_criterion_hit_a_top_match_holds()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-held-criterion", Ct);
        await ConsentAsync(userId, true);
        var criterion = await SeedCriterionAsync(factory, userId, Ct);
        var heldAd = await SeedAdAsync(factory, "Hållen", Ct);
        await SeedMatchAsync(factory, userId, heldAd, NotifiableMatchGrade.Top, Base.AddMinutes(1), Ct);
        await SeedCriterionHitAsync(factory, criterion, heldAd, Base.AddMinutes(2), Ct);

        var feed = await GetFeedAsync(client, Ct);
        feed.Items.ShouldNotContain(i => i.Kind == "CompanyWatchCriterionAd", "the match holds the ad");
        var token = Source(feed, KindOf(Criterion)).AcknowledgedThrough;
        token.ShouldNotBeNull();
        (await ClearAsync(client, Criterion, token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(userId, Criterion, heldAd)).ShouldAllBe(f => f.Read && f.Dismissed);
    }

    [Fact]
    public async Task Rensa_alla_sets_both_flags_and_clears_neither_on_any_row()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-flags", Ct);
        await ConsentAsync(userId, true);
        var unread = await SeedAdAsync(factory, "Oläst", Ct);
        var read = await SeedAdAsync(factory, "Läst", Ct);
        var readAfter = await SeedAdAsync(factory, "Läst efter gränsen", Ct);
        await SeedMatchAsync(factory, userId, unread, Base.AddMinutes(1), Ct);
        await SeedMatchAsync(factory, userId, read, Base.AddMinutes(2), Ct);
        await SeedMatchAsync(factory, userId, readAfter, Base.AddMinutes(20), Ct);
        await ReadMatchInBellAsync(userId, read);
        await ReadMatchInBellAsync(userId, readAfter);

        (await ClearAsync(client, Matches, Base.AddMinutes(10))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ClearAsync(client, Matches, Base.AddMinutes(10))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(userId, Matches, unread)).ShouldBe([(true, true)]);
        (await FlagsAsync(userId, Matches, read)).ShouldBe([(true, true)]);
        (await FlagsAsync(userId, Matches, readAfter)).ShouldBe([(true, false)], "a row after the token keeps its read flag");
    }

    // IDOR (V42): the answer is the same 204 whoever's rows the token would reach, and only the caller's are written.
    [Theory]
    [InlineData(Matches)]
    [InlineData(FollowedAds)]
    [InlineData(Criterion)]
    public async Task Rensa_alla_never_writes_another_users_row(string source)
    {
        var (owner, ownerId) = await RegisterUserAsync(factory, $"clear-idor-owner-{source}", Ct);
        var (_, otherId) = await RegisterUserAsync(factory, $"clear-idor-other-{source}", Ct);
        await ConsentAsync(ownerId, true);
        await ConsentAsync(otherId, true);
        var ad = await SeedAdAsync(factory, "Annan användares rad", Ct);
        await SeedRowAsync(await ProducerAsync(source, otherId), otherId, ad, Base.AddMinutes(1));

        (await ClearAsync(owner, source, Base.AddDays(1))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await FlagsAsync(otherId, source, ad)).ShouldAllBe(f => !f.Read && !f.Dismissed);
    }

    // Security V40 in V19's form, on Npgsql: the positive control first, for an unread and an already-read row; then the
    // consent is withdrawn through the production endpoint, and the rows differ from the control's only in the consent.
    [Fact]
    public async Task Rensa_alla_clears_matches_while_the_consent_is_held_and_writes_none_once_it_is_withdrawn()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-consent", Ct);
        await ConsentAsync(userId, true);
        var unread = await SeedAdAsync(factory, "Oläst", Ct);
        var read = await SeedAdAsync(factory, "Läst", Ct);
        var unreadAfter = await SeedAdAsync(factory, "Oläst efter återkallelsen", Ct);
        var readAfter = await SeedAdAsync(factory, "Läst efter återkallelsen", Ct);
        await SeedMatchAsync(factory, userId, unread, Base.AddMinutes(1), Ct);
        await SeedMatchAsync(factory, userId, read, Base.AddMinutes(2), Ct);
        await SeedMatchAsync(factory, userId, unreadAfter, Base.AddMinutes(11), Ct);
        await SeedMatchAsync(factory, userId, readAfter, Base.AddMinutes(12), Ct);
        await ReadMatchInBellAsync(userId, read);
        await ReadMatchInBellAsync(userId, readAfter);

        (await ClearAsync(client, Matches, Base.AddMinutes(5))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, Matches, unread)).ShouldBe([(true, true)]);
        (await FlagsAsync(userId, Matches, read)).ShouldBe([(true, true)]);

        (await client.PutAsJsonAsync("/api/v1/me/background-match-notification-consent", new { enabled = false }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ClearAsync(client, Matches, Base.AddMinutes(15))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, Matches, unreadAfter)).ShouldBe([(false, false)]);
        (await FlagsAsync(userId, Matches, readAfter)).ShouldBe([(true, false)]);
    }

    // ── T5: the master off costs one statement ──────────────────────────────────────────────

    // Security V32 (Art. 5(1)(c)): with the bell off the read evaluates the switches in one statement and reads nothing
    // else: no source row, watch, criterion or count.
    [Fact]
    public async Task With_the_bell_off_one_request_runs_one_statement_and_answers_the_switches_alone()
    {
        var (client, userId) = await RegisterUserAsync(factory, "bell-off-cost", Ct);
        await ConsentAsync(userId, true);
        var watch = await SeedWatchAsync(factory, userId, Ct);
        var criterion = await SeedCriterionAsync(factory, userId, Ct);
        await SeedMatchAsync(factory, userId, await SeedAdAsync(factory, "M", Ct), Base.AddMinutes(1), Ct);
        await SeedHitAsync(factory, userId, await SeedAdAsync(factory, "F", Ct), watch, Base.AddMinutes(2), Ct);
        await SeedCriterionHitAsync(factory, criterion, await SeedAdAsync(factory, "K", Ct), Base.AddMinutes(3), Ct);
        (await PutAsync(client, FeedPath, false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using (var scope = factory.Services.CreateScope())
        {
            var texts = new StatementText();
            await using var db = NewContext(scope, texts);

            var feed = await HandlerFor(db, userId).Handle(new GetMyNotificationFeedQuery(), Ct);

            feed.Items.ShouldBeEmpty();
            feed.Sources.ShouldBeEmpty();
            feed.Settings.Enabled.ShouldBeFalse();
            texts.Texts.ShouldHaveSingleItem().ShouldContain("NotificationFeedOffAt", Case.Sensitive);
            foreach (var table in (string[])["user_job_ad_matches", "followed_company_ad_hits", "company_watch_criterion_ad_hits", "company_watches", "company_watch_criteria", "job_ads"])
                texts.Texts[0].ShouldNotContain(table, Case.Insensitive);
        }

        var response = await client.GetAsync(FeedPath, Ct);
        response.Headers.CacheControl!.Private.ShouldBeTrue();
        response.Headers.CacheControl.NoStore.ShouldBeTrue();
        var body = await response.Content.ReadFromJsonAsync<FeedBody>(Ct);
        body.ShouldNotBeNull();
        body.Items.ShouldBeEmpty();
        body.Sources.ShouldBeEmpty();
        body.Settings.ShouldBe(new FeedSettings(false, true, true, true, true));
    }

    // Security V35: the match switches are not on the wire while the consent does not hold; the others are.
    [Fact]
    public async Task The_match_switches_are_null_while_the_consent_does_not_hold()
    {
        var (client, userId) = await RegisterUserAsync(factory, "settings-consent", Ct);
        await ConsentAsync(userId, false);

        (await GetFeedAsync(client, Ct)).Settings.ShouldBe(new FeedSettings(true, null, null, true, true));

        await ConsentAsync(userId, true);
        (await PutAsync(client, $"{FeedPath}/non-top-matches", false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetFeedAsync(client, Ct)).Settings.ShouldBe(new FeedSettings(true, true, false, true, true));
    }

    // ── T7: the two new PUTs ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Master, "JobSeeker.NotificationFeedUpdated")]
    [InlineData(Floor, "JobSeeker.NotificationFeedNonTopMatchesUpdated")]
    public async Task A_new_switch_returns_204_and_writes_one_audit_row_carrying_only_enabled(string which, string eventType)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"switch-audit-{which}", Ct);
        var jobSeekerId = (await SeekerAsync(userId)).Id.Value;

        (await PutAsync(client, SwitchPath(Matches, which), false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = (await db.AuditLogEntries.Where(a => a.AggregateId == jobSeekerId).ToListAsync(Ct))
            .Where(a => a.EventType == eventType).ShouldHaveSingleItem();
        using var payload = JsonDocument.Parse(entry.Payload!);
        payload.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["enabled"]);
        payload.RootElement.GetProperty("enabled").GetBoolean().ShouldBeFalse();
    }

    [Theory]
    [InlineData(Master)]
    [InlineData(Floor)]
    public async Task A_new_switch_writes_only_its_own_stamp_and_reads_back_in_the_feeds_settings(string which)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"switch-own-{which}", Ct);
        await ConsentAsync(userId, true);
        var before = (await SeekerAsync(userId)).Preferences;

        (await PutAsync(client, SwitchPath(Matches, which), false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var after = (await SeekerAsync(userId)).Preferences;
        var stamp = which == Master ? after.NotificationFeedOffAt : after.NotificationFeedNonTopMatchesOffAt;
        stamp.ShouldNotBeNull();
        after.ShouldBe(which == Master
            ? before with { NotificationFeedOffAt = stamp }
            : before with { NotificationFeedNonTopMatchesOffAt = stamp });
        var settings = (await GetFeedAsync(client, Ct)).Settings;
        (which == Master ? settings.Enabled : settings.NonTopMatches).ShouldBe(false);

        // A second "off" keeps the first stamp; "on" clears it.
        (await PutAsync(client, SwitchPath(Matches, which), false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SeekerAsync(userId)).Preferences.ShouldBe(after);
        (await PutAsync(client, SwitchPath(Matches, which), true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SeekerAsync(userId)).Preferences.ShouldBe(before);
    }

    // The backlog is composed in the endpoint before the command clears the stamp (ADR 0146 D3): rows created while the
    // bell was off arrive read in every source, rows from before stay unread.
    [Fact]
    public async Task The_bells_switch_on_marks_what_arrived_in_every_source_while_it_was_off()
    {
        var (client, userId) = await RegisterUserAsync(factory, "bell-on-backlog", Ct);
        await ConsentAsync(userId, true);
        Dictionary<string, (Producer Producer, JobAdId Before, JobAdId During)> rows = [];
        foreach (var source in (string[])[Matches, FollowedAds, Criterion])
            rows[source] = (await ProducerAsync(source, userId), await SeedAdAsync(factory, "Före", Ct), await SeedAdAsync(factory, "Under", Ct));
        foreach (var row in rows.Values)
            await SeedRowAsync(row.Producer, userId, row.Before, Base.AddMinutes(1));

        (await PutAsync(client, FeedPath, false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        foreach (var row in rows.Values)
            await SeedRowAsync(row.Producer, userId, row.During, DateTimeOffset.UtcNow.AddMinutes(10));
        (await PutAsync(client, FeedPath, true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var (source, row) in rows)
        {
            (await ReadAsync(userId, source, row.During)).ShouldBeTrue(source);
            (await ReadAsync(userId, source, row.Before)).ShouldBeFalse(source);
        }
    }

    // The floor's switch-on marks the match backlog for the grades it hid, and never a Top match: Top was never hidden.
    [Fact]
    public async Task The_floors_switch_on_marks_the_lower_grades_that_arrived_under_it_and_no_Top_match()
    {
        var (client, userId) = await RegisterUserAsync(factory, "floor-on-backlog", Ct);
        await ConsentAsync(userId, true);
        var strongBefore = await SeedAdAsync(factory, "Stark före", Ct);
        var strongDuring = await SeedAdAsync(factory, "Stark under", Ct);
        var topDuring = await SeedAdAsync(factory, "Topp under", Ct);
        await SeedMatchAsync(factory, userId, strongBefore, NotifiableMatchGrade.Strong, Base.AddMinutes(1), Ct);

        (await PutAsync(client, $"{FeedPath}/non-top-matches", false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await SeedMatchAsync(factory, userId, strongDuring, NotifiableMatchGrade.Strong, DateTimeOffset.UtcNow.AddMinutes(10), Ct);
        await SeedMatchAsync(factory, userId, topDuring, NotifiableMatchGrade.Top, DateTimeOffset.UtcNow.AddMinutes(11), Ct);
        (await PutAsync(client, $"{FeedPath}/non-top-matches", true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ReadAsync(userId, Matches, strongDuring)).ShouldBeTrue();
        (await ReadAsync(userId, Matches, topDuring)).ShouldBeFalse();
        (await ReadAsync(userId, Matches, strongBefore)).ShouldBeFalse();
    }

    // ── T7: the dismiss POST ────────────────────────────────────────────────────────────────

    public enum Owner { NothingToClear, OnlyForeignRows, ConsentWithdrawn, BellOff, NullToken }

    // Security V42: no oracle. Every request from a signed-in owner is a 204, and none writes an audit row.
    [Theory]
    [InlineData(Owner.NothingToClear)]
    [InlineData(Owner.OnlyForeignRows)]
    [InlineData(Owner.ConsentWithdrawn)]
    [InlineData(Owner.BellOff)]
    [InlineData(Owner.NullToken)]
    public async Task Rensa_alla_answers_204_for_every_signed_in_owner_and_writes_no_audit_row(Owner owner)
    {
        var (client, userId) = await RegisterUserAsync(factory, $"clear-204-{owner}", Ct);
        await ConsentAsync(userId, true);
        if (owner == Owner.OnlyForeignRows)
        {
            var (_, otherId) = await RegisterUserAsync(factory, "clear-204-other", Ct);
            await ConsentAsync(otherId, true);
            await SeedMatchAsync(factory, otherId, await SeedAdAsync(factory, "Främmande", Ct), Base.AddMinutes(1), Ct);
        }
        else if (owner != Owner.NothingToClear)
        {
            await SeedMatchAsync(factory, userId, await SeedAdAsync(factory, "Egen", Ct), Base.AddMinutes(1), Ct);
        }

        if (owner == Owner.ConsentWithdrawn)
            await ConsentAsync(userId, false);
        if (owner == Owner.BellOff)
            (await PutAsync(client, FeedPath, false)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var audited = await AuditRowsAsync(userId);

        foreach (var source in (string[])[Matches, FollowedAds, Criterion])
        {
            (await ClearAsync(client, source, owner == Owner.NullToken ? null : Base.AddDays(1)))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await AuditRowsAsync(userId)).ShouldBe(audited);
    }

    // The new POST sits beside the row's X and "Markera alla"; each request reaches its own handler. A row X has no body
    // (the clear would 400 on it), the clear's segment is not a GUID (the X's route needs one), and "Markera alla" refuses
    // the null the clear accepts.
    [Fact]
    public async Task The_clear_the_row_X_and_Markera_alla_each_reach_their_own_handler()
    {
        var (client, userId) = await RegisterUserAsync(factory, "clear-routes", Ct);
        await ConsentAsync(userId, true);
        var x = await SeedAdAsync(factory, "Krysset", Ct);
        var marked = await SeedAdAsync(factory, "Markerad", Ct);
        var cleared = await SeedAdAsync(factory, "Rensad", Ct);
        await SeedMatchAsync(factory, userId, x, Base.AddMinutes(30), Ct);
        await SeedMatchAsync(factory, userId, marked, Base.AddMinutes(20), Ct);
        await SeedMatchAsync(factory, userId, cleared, Base.AddMinutes(10), Ct);

        (await client.PostAsync($"{FeedPath}/{Matches}/{x.Value}/dismiss", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, Matches, x)).ShouldBe([(true, true)]);
        (await FlagsAsync(userId, Matches, marked)).ShouldBe([(false, false)], "the X dismisses its own row only");

        (await client.PostAsJsonAsync($"{FeedPath}/{Matches}/read", new { throughToken = (string?)null }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PostAsJsonAsync($"{FeedPath}/{Matches}/read", new { throughToken = Base.AddMinutes(25).ToString("O") }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, Matches, marked)).ShouldBe([(true, false)], "Markera alla reads and never dismisses");

        (await ClearAsync(client, Matches, Base.AddMinutes(15))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await FlagsAsync(userId, Matches, cleared)).ShouldBe([(true, true)]);
        (await FlagsAsync(userId, Matches, marked)).ShouldBe([(true, false)], "the clear stops at its token");
    }

    // ── T7: the two buckets' wiring ─────────────────────────────────────────────────────────

    // B9: one bucket for the five switches, 20 tokens, QueueLimit 0; consent-write (which carries the Art. 7(3)
    // withdrawals, #2413) is never drawn on. The shared factory leaves the production numbers on this policy.
    [Fact]
    public async Task The_five_switches_share_one_bucket_of_twenty_that_never_starves_a_consent_withdrawal()
    {
        var (client, _) = await RegisterUserAsync(factory, "bucket-settings", Ct);
        string[] paths =
        [
            FeedPath, $"{FeedPath}/{Matches}", $"{FeedPath}/{FollowedAds}", $"{FeedPath}/{Criterion}", $"{FeedPath}/non-top-matches",
        ];
        List<HttpStatusCode> codes = [];
        HttpResponseMessage? rejected = null;
        for (var n = 0; n < 30 && rejected is null; n++)
        {
            var response = await PutAsync(client, paths[n % paths.Length], enabled: n % 2 == 1);
            codes.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                rejected = response;
        }

        codes.Take(20).ShouldAllBe(c => c == HttpStatusCode.NoContent);
        rejected.ShouldNotBeNull("the 21st save in a burst is refused");
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(ReplenishmentPeriod(new RateLimitingOptions().NotificationFeedSettings));
        (await client.PutAsJsonAsync("/api/v1/me/background-match-notification-consent", new { enabled = false }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent, "the consent's withdrawal is on consent-write, never on this bucket");
    }

    // B9: "Rensa alla" has its own bucket, 6 tokens, QueueLimit 0; the X and "Markera alla" are never drawn on.
    [Fact]
    public async Task Rensa_alla_has_a_bucket_of_six_that_never_starves_the_X_or_Markera_alla()
    {
        var (client, _) = await RegisterUserAsync(factory, "bucket-dismiss", Ct);
        List<HttpStatusCode> codes = [];
        HttpResponseMessage? rejected = null;
        for (var n = 0; n < 12 && rejected is null; n++)
        {
            var response = await ClearAsync(client, Matches, null);
            codes.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                rejected = response;
        }

        codes.Take(6).ShouldAllBe(c => c == HttpStatusCode.NoContent);
        rejected.ShouldNotBeNull("the 7th clear in a burst is refused");
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(ReplenishmentPeriod(new RateLimitingOptions().NotificationFeedDismissThrough));
        (await client.PostAsync($"{FeedPath}/{Matches}/{Guid.NewGuid()}/dismiss", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync($"{FeedPath}/{Matches}/read", new { throughToken = Base.ToString("O") }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static TimeSpan ReplenishmentPeriod(RateLimitingOptions.PolicyOptions policy) =>
        TimeSpan.FromSeconds(policy.WindowSeconds / policy.SegmentsPerWindow);
}
