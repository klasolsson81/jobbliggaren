using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.PeriodicReport;

/// <summary>
/// #1665: the Top matches in the report, for whoever has chosen them. One list holds two kinds. Those the Toppmatch mail
/// has already sent are listed once, and cause a report when they were mailed after the choice was made. Those no mail has
/// named are claimed by the report once the Toppmatch mail can no longer take them. Either may cause a report alone.
/// </summary>
public partial class PeriodicReportJobTests
{
    /// <summary>A Top match as <c>TopMatchMailDispatcher</c> leaves it: claimed, mailed and stamped.</summary>
    private async Task<UserJobAdMatch> MailedTopAsync(Guid userId, JobAdId adId, TimeSpan sentAgo, TimeSpan? age = null)
    {
        var match = await MatchAsync(userId, adId, NotifiableMatchGrade.Top, age ?? sentAgo + TimeSpan.FromMinutes(5));
        match.MarkQueued().IsSuccess.ShouldBeTrue();
        match.MarkSent(new MutableClock(_clock.UtcNow - sentAgo)).IsSuccess.ShouldBeTrue();
        await _db.SaveChangesAsync(Ct);
        return match;
    }

    private Task SetToppmatchMailAsync(Guid userId, bool on, TimeSpan ago) =>
        ChangeSeekerAsync(userId, seeker => seeker.SetTopMatchMail(on, new MutableClock(_clock.UtcNow - ago)));

    /// <summary>A user who gets the report and has turned the mails sent right away off.</summary>
    private async Task<Guid> SeekerWithTopInTheReportOnlyAsync(DigestCadence? cadence = null, bool good = false)
    {
        var userId = await SeekerAsync(cadence, good: good, top: true);
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromDays(19));
        return userId;
    }

    private void ChangeTheTopChoice(JobSeeker seeker, bool turnedOnAgain)
    {
        seeker.UpdateTopMatchReportMail(enabled: false, _clock);
        if (turnedOnAgain)
            seeker.UpdateTopMatchReportMail(enabled: true, _clock);
    }

    private static readonly TimeSpan LateChoice = TimeSpan.FromHours(3);

    /// <summary>A user whose Toppmatch mails went for a long time before they chose Top matches in the report.</summary>
    private async Task<Guid> SeekerWithALateTopChoiceAsync(
        DigestCadence? cadence = null, bool good = false, bool follow = false)
    {
        var userId = await SeekerAsync(cadence, good: good, follow: follow);
        await ChangeSeekerAsync(userId, seeker =>
            seeker.UpdateTopMatchReportMail(enabled: true, new MutableClock(_clock.UtcNow - LateChoice)));
        return userId;
    }

    private Task<UserJobAdMatch> StoredAsync(UserJobAdMatch row) =>
        _db.UserJobAdMatches.AsNoTracking().SingleAsync(match => match.Id == row.Id, Ct);

    // Mailed half an hour ago: a Toppmatch mail is no report, so it holds none back.
    [Fact]
    public async Task RunAsync_ATopMatchThatHasBeenMailed_IsListed_NotCounted_AndItsRowSaysWhen()
    {
        var userId = await SeekerAsync(good: true, top: true);
        var top = await MailedTopAsync(userId, await AdAsync("Topp", "Alfa AB"), TimeSpan.FromMinutes(30));
        var before = await StoredAsync(top);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        var listed = matches.Top.ShouldNotBeNull();
        listed.Items.ShouldBe([new PeriodicReportAdItem("Topp", "Alfa AB")]);
        listed.Count.ShouldBe(new PeriodicReportCount(1, 1));
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Others.ShouldBeNull("the listed one is not counted again");
        var after = await StoredAsync(top);
        after.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        after.SentAt.ShouldBe(before.SentAt);
        after.ReportedAt.ShouldBe(_clock.UtcNow);
    }

    // Neither mailed nor free to mail: a claim whose send did not complete is never mailed again, and Withheld never was.
    [Fact]
    public async Task RunAsync_TopMatchesThatAreQueuedFailedOrWithheld_AreNeverListed()
    {
        var userId = await SeekerAsync(good: true, top: true);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(2));
        var queued = await MatchAsync(userId, await AdAsync("Köad"), NotifiableMatchGrade.Top);
        queued.MarkQueued().IsSuccess.ShouldBeTrue();
        var failed = await MatchAsync(userId, await AdAsync("Misslyckad"), NotifiableMatchGrade.Top);
        failed.MarkQueued().IsSuccess.ShouldBeTrue();
        failed.MarkFailed().IsSuccess.ShouldBeTrue();
        _db.UserJobAdMatches.Add(UserJobAdMatch.CreateWithheld(
            userId, await AdAsync("Undanhållen"), NotifiableMatchGrade.Top, [], NextCreatedAt(null)).Value);
        await _db.SaveChangesAsync(Ct);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(["Mejlad"]);
        matches.Top!.Count.ShouldBe(new PeriodicReportCount(3, 3), "the withheld one is not read");
        matches.Others.ShouldBeNull();
    }

    // ---------- one number for Top: what may only be counted is in the list's own count (security-auditor 2026-12-26) ----------

    // Waiting for the Toppmatch mail, which is on: the report may count such a match and never name or claim it.
    private Task<UserJobAdMatch> WaitingTopAsync(Guid userId, JobAdId adId, TimeSpan age) =>
        MatchAsync(userId, adId, NotifiableMatchGrade.Top, age);

    [Fact]
    public async Task RunAsync_TopThatMayOnlyBeCounted_IsInTheListsNumber_AndNeverNamedClaimedOrCountedTwice()
    {
        var userId = await SeekerAsync(top: true);
        var waiting = await WaitingTopAsync(userId, await AdAsync("Väntar"), TimeSpan.FromHours(1));

        (await RunAsync()).ShouldBe(0, "the number causes no report");

        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(3));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good, TimeSpan.FromHours(2));
        await MatchAsync(userId, await AdAsync("Stark"));
        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(["Mejlad"]);
        matches.Top!.Count.ShouldBe(new PeriodicReportCount(2, 2));
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 1, Top: 0, Limit: 1), "Good is still a number of its own");
        (await StatusAsync(waiting)).ShouldBe(NotificationStatus.Pending);
    }

    // The three listed ones are the oldest. The page shows the newest fifty, so with one more waiting than that a match is
    // neither in the mail nor on the page, and the mail says "fler än" the fifty-three the reader can see.
    [Theory]
    [InlineData(GetMyMatchesQueryHandler.MaxItems, false)]
    [InlineData(GetMyMatchesQueryHandler.MaxItems + 1, true)]
    public async Task RunAsync_TheNumberOfTop_IsExactOnlyWhileEachStandsInTheMailOrOnThePage(int waiting, bool aboveLimit)
    {
        var userId = await SeekerAsync(top: true);
        for (var i = 0; i < 3; i++)
            await MailedTopAsync(userId, await AdAsync($"Mejlad {i}"), TimeSpan.FromHours(20 + i));
        await MatchAsync(userId, await AdAsync("Stark"), NotifiableMatchGrade.Strong, TimeSpan.FromHours(30));
        for (var i = 0; i < waiting; i++)
            await WaitingTopAsync(userId, await AdAsync(), TimeSpan.FromMinutes(i + 1));

        (await RunAsync()).ShouldBe(1);

        var top = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull().Top.ShouldNotBeNull();
        top.Items.Count.ShouldBe(3);
        top.Count.ShouldBe(new PeriodicReportCount(3 + waiting, 3 + GetMyMatchesQueryHandler.MaxItems));
        top.Count.IsAboveLimit.ShouldBe(aboveLimit);
    }

    // The page is full of newer Good matches.
    [Fact]
    public async Task RunAsync_WhenThePageShowsNoneOfTheTopThatMayOnlyBeCounted_TheyAreNotInTheNumber()
    {
        var userId = await SeekerAsync(good: true, top: true);
        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(3));
        await WaitingTopAsync(userId, await AdAsync(), TimeSpan.FromHours(2));
        for (var i = 0; i < GetMyMatchesQueryHandler.MaxItems; i++)
            await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good, TimeSpan.FromMinutes(i + 1));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        matches.Top!.Count.ShouldBe(new PeriodicReportCount(1, 1));
        matches.Others.ShouldBeNull();
    }

    // The account from before the choice existed: every consent and switch is on, and the three keys are absent.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_WithTheTopChoiceOff_ListsNoTop_ClaimsNone_AndKeepsTheNumber(bool toppmatchMail)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(5));
        await SetToppmatchMailAsync(userId, toppmatchMail, TimeSpan.FromHours(3));
        var unmailed = await MatchAsync(userId, await AdAsync("Omejlad"), NotifiableMatchGrade.Top);

        (await RunAsync()).ShouldBe(0, "neither kind causes a report");

        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        matches.Top.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 2, Limit: 2));
        (await StatusAsync(unmailed)).ShouldBe(NotificationStatus.Pending);
    }

    // Klas 2026-12-26: the report without the mails sent right away. What they sent before they were turned off is listed too.
    [Fact]
    public async Task RunAsync_BothKindsOfTop_AreOneListNewestFirst_AndOnlyTheNeverMailedOneIsClaimed()
    {
        var userId = await SeekerAsync(top: true);
        var mailed = await MailedTopAsync(userId, await AdAsync("Mejlad direkt"), TimeSpan.FromHours(5));
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromHours(4));
        var older = await MatchAsync(userId, await AdAsync("Äldst"), NotifiableMatchGrade.Top, TimeSpan.FromHours(9));
        var newer = await MatchAsync(userId, await AdAsync("Nyast"), NotifiableMatchGrade.Top, TimeSpan.FromHours(1));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(["Nyast", "Mejlad direkt", "Äldst"]);
        matches.Top!.Count.Total.ShouldBe(3);
        matches.Total.ShouldBe(3);
        matches.Others.ShouldBeNull();
        (await StoredAsync(mailed)).SentAt.ShouldBe(_clock.UtcNow - TimeSpan.FromHours(5));
        foreach (var row in new[] { older, newer })
        {
            var stored = await StoredAsync(row);
            stored.NotificationStatus.ShouldBe(NotificationStatus.Sent);
            stored.SentAt.ShouldBe(_clock.UtcNow);
            stored.ReportedAt.ShouldBe(stored.SentAt);
        }
    }

    [Fact]
    public async Task RunAsync_ASingleNewTopMatch_IsAReport_AndIsNeverInANextOne()
    {
        var userId = await SeekerWithTopInTheReportOnlyAsync(DigestCadence.Daily);
        await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top);

        (await RunAsync()).ShouldBe(1);
        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Topp"]);

        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
        await MatchAsync(userId, await AdAsync("Nästa"), NotifiableMatchGrade.Top);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[^1].Mail.Matches).ShouldBe(["Nästa"], "what the report sent is not something the Toppmatch mail sent");
    }

    // A Top row the report sent is the report's own time, so it holds back a second report the same night.
    [Fact]
    public async Task RunAsync_AReportWithOnlyTop_IsTheRecipientsLastReport()
    {
        var userId = await SeekerWithTopInTheReportOnlyAsync(DigestCadence.Daily, good: true);
        await MatchAsync(userId, await AdAsync("Första"), NotifiableMatchGrade.Top);
        (await RunAsync()).ShouldBe(1);

        _clock.UtcNow += TimeSpan.FromMinutes(10);
        var topLate = await MatchAsync(userId, await AdAsync("Andra"), NotifiableMatchGrade.Top);
        var goodLate = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(0);

        (await StatusAsync(topLate)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(goodLate)).ShouldBe(NotificationStatus.Pending);
    }

    // A late "on" lists nothing that was stored before it, and the bound is strict.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task RunAsync_ANeverMailedTopMatchStoredAroundTheChoice_IsListedOnlyWhenItCameAfter(int seconds, bool listed)
    {
        var userId = await SeekerAsync();
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromDays(3));
        var chosen = _clock.UtcNow - TimeSpan.FromDays(2);
        await ChangeSeekerAsync(userId, seeker => seeker.UpdateTopMatchReportMail(enabled: true, new MutableClock(chosen)));
        var row = await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top,
            age: _clock.UtcNow - chosen.AddSeconds(seconds));

        (await RunAsync()).ShouldBe(listed ? 1 : 0);

        (await StatusAsync(row)).ShouldBe(listed ? NotificationStatus.Sent : NotificationStatus.Pending);
    }

    // The bound is for what no mail has named. What the Toppmatch mail sent before the choice was made is listed.
    [Fact]
    public async Task RunAsync_ATopMatchMailedBeforeTheChoiceWasMade_IsListed()
    {
        var userId = await SeekerAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Mejlad före valet"), TimeSpan.FromHours(6));
        await ChangeSeekerAsync(userId, seeker =>
            seeker.UpdateTopMatchReportMail(enabled: true, new MutableClock(_clock.UtcNow - TimeSpan.FromHours(3))));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Mejlad före valet", "Bra"]);
    }

    // With the Toppmatch mail on, a match belongs to it while both the match and its ad are younger than 24 hours.
    [Theory]
    [InlineData(true, 23, 23, false)]
    [InlineData(true, 25, 25, true)]
    [InlineData(true, 1, 25, true)]
    [InlineData(false, 1, 1, true)]
    public async Task RunAsync_ANeverMailedTopMatch_IsTakenOnlyWhenTheToppmatchMailWillNotSendIt(
        bool toppmatchMail, int matchHours, int adHours, bool taken)
    {
        var userId = await SeekerAsync(top: true);
        await SetToppmatchMailAsync(userId, toppmatchMail, TimeSpan.FromDays(3));
        var row = await MatchAsync(userId, await AdAsync("Topp", age: TimeSpan.FromHours(adHours)),
            NotifiableMatchGrade.Top, TimeSpan.FromHours(matchHours));

        (await RunAsync()).ShouldBe(taken ? 1 : 0);

        (await StatusAsync(row)).ShouldBe(taken ? NotificationStatus.Sent : NotificationStatus.Pending);
    }

    // Read again after the claim and before the hand-over. Off: the whole list goes, and its ads are a number. Made anew:
    // only what no mail has named was read under the old choice.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheTopChoiceChangesAfterTheClaim_DropsWhatItCovers_AndTheRestIsMailed(bool turnedOnAgain)
    {
        var userId = await SeekerWithTopInTheReportOnlyAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(1));
        var claimed = await MatchAsync(userId, await AdAsync("Omejlad"), NotifiableMatchGrade.Top);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => ChangeTheTopChoice(seeker, turnedOnAgain));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches).ShouldBe(turnedOnAgain ? ["Mejlad", "Bra"] : ["Bra"]);
        matches.Top?.Count.ShouldBe(new PeriodicReportCount(2, 2));
        matches.Others.ShouldBe(turnedOnAgain ? null : new OtherMatchCounts(Good: 0, Top: 2, Limit: 2));
        (await StatusAsync(claimed)).ShouldBe(NotificationStatus.Queued, "it was claimed, so it is never mailed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheTopChoiceChangesBeforeTheClaim_TheNeverMailedOneStaysPending(bool turnedOnAgain)
    {
        var userId = await SeekerAsync(follow: true, top: true);
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromDays(19));
        await MatchAsync(userId, await AdAsync("Stark"));
        var top = await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top);
        var followed = await AdAsync("Följd");
        await HitAsync(userId, followed, await WatchAsync(userId, OnlyMatched));
        Profile(assessable: true, followed);

        // The recipient changes the choice while the job is grading, after it has read the match rows.
        _search.When(search => search.FilterToMatchingAsync(
                Arg.Any<FullCandidateMatchProfile>(), Arg.Any<IReadOnlyCollection<JobAdId>>(), Arg.Any<CancellationToken>()))
            .Do(_ => ChangeSeekerAsync(userId, seeker => ChangeTheTopChoice(seeker, turnedOnAgain)).GetAwaiter().GetResult());

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Stark"]);
        (await StatusAsync(top)).ShouldBe(NotificationStatus.Pending);
    }

    // The new stamp of a new yes to e-mail: what was stored while e-mail was off is not listed.
    [Fact]
    public async Task RunAsync_EmailTurnedOffAndOn_NeverListsTopMatchesFromTheOffPeriod()
    {
        var userId = await SeekerWithTopInTheReportOnlyAsync();
        MutableClock Ago(int hours) => new(_clock.UtcNow - TimeSpan.FromHours(hours));
        await ChangeSeekerAsync(userId, seeker => seeker.UpdateNotificationMailConsent(enabled: false, Ago(8)));
        await MatchAsync(userId, await AdAsync("Under tiden"), NotifiableMatchGrade.Top, TimeSpan.FromHours(6));
        await ChangeSeekerAsync(
            userId, seeker => seeker.GrantNotificationMailConsentCoveringTheReport(Ago(4)).Top.ShouldBeTrue());
        await MatchAsync(userId, await AdAsync("Efter"), NotifiableMatchGrade.Top, TimeSpan.FromHours(2));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Efter"]);
    }

    // ---------- a mailed Top match may cause a report, once (Klas and security-auditor 2026-12-26) ----------

    // Condition 1, 3 and 6: a report of its own, then none the same night and none in the next period.
    [Theory]
    [InlineData(DigestCadence.Daily, 1)]
    [InlineData(DigestCadence.Weekly, 7)]
    public async Task RunAsync_NothingButMailedTop_IsAReport_AndNeverAnotherOne(DigestCadence cadence, int days)
    {
        var userId = await SeekerAsync(cadence, top: true);
        var top = await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(2));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Topp"]);
        var stored = await StoredAsync(top);
        stored.ReportedAt.ShouldBe(MondayNight);
        stored.SentAt.ShouldBe(MondayNight - TimeSpan.FromHours(2));

        // The report was tonight's: what comes later the same night waits.
        _clock.UtcNow += TimeSpan.FromMinutes(10);
        var late = await MatchAsync(userId, await AdAsync("Sent"));
        (await RunAsync()).ShouldBe(0);
        (await StatusAsync(late)).ShouldBe(NotificationStatus.Pending);

        _clock.UtcNow = MondayNight.AddDays(days);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[^1].Mail.Matches).ShouldBe(["Sent"]);
        _clock.UtcNow = MondayNight.AddDays(2 * days);
        (await RunAsync()).ShouldBe(0);
    }

    // Condition 1: the switch itself starts no send of old rows, and the bound is strict.
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task RunAsync_ATopMatchMailedAroundTheChoice_CausesAReportOnlyWhenItWentAfter(int seconds, int reports)
    {
        var userId = await SeekerWithALateTopChoiceAsync();
        var top = await MailedTopAsync(userId, await AdAsync("Topp"), LateChoice - TimeSpan.FromSeconds(seconds));

        (await RunAsync()).ShouldBe(reports);

        (await StoredAsync(top)).ReportedAt.ShouldBe(reports == 1 ? MondayNight : null);
    }

    // Condition 2 and 8: every row from before the column has none of the new stamp. They cause nothing, and a report that
    // something else causes lists only those mailed in its period.
    [Fact]
    public async Task RunAsync_RowsMailedBeforeTheChoice_AreNoBacklog()
    {
        var userId = await SeekerWithALateTopChoiceAsync(good: true);
        for (var day = 1; day <= 13; day++)
            await MailedTopAsync(userId, await AdAsync($"{day} dagar"), TimeSpan.FromDays(day) - TimeSpan.FromHours(1));

        (await RunAsync()).ShouldBe(0);

        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull().Top)
            .ShouldBe(Enumerable.Range(1, 7).Select(day => $"{day} dagar"));

        _clock.UtcNow = MondayNight.AddDays(7);
        (await RunAsync()).ShouldBe(0);
        await MatchAsync(userId, await AdAsync("Bra igen"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);
        _sent[^1].Mail.Matches.ShouldNotBeNull().Top.ShouldBeNull("each was listed once, or too old when the choice was made");
    }

    // Condition 3: the Toppmatch mail goes while the report is handed over, so its time is before the report's and the row
    // was not in it.
    [Fact]
    public async Task RunAsync_ATopMatchMailedDuringTheHandOver_IsInTheNextReport()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, top: true);
        await MailedTopAsync(userId, await AdAsync("Första"), TimeSpan.FromHours(2));
        var during = await AdAsync("Under överlämningen");
        _sender.When(sender => sender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>()))
            .Do(_ =>
            {
                if (_sent.Count > 1)
                    return;
                MailedTopAsync(userId, during, TimeSpan.Zero).GetAwaiter().GetResult();
                _clock.UtcNow += TimeSpan.FromSeconds(5);
            });
        await MatchAsync(userId, await AdAsync("Stark"));

        (await RunAsync()).ShouldBe(1);
        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Första", "Stark"]);

        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[^1].Mail.Matches).ShouldBe(["Under överlämningen"]);
    }

    // Condition 4: claimed before the hand-over, so a report that failed is not tried again with the same rows.
    [Fact]
    public async Task RunAsync_TheSendFails_TheMailedTopIsNeverListedAgain()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, top: true);
        var top = await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(2));
        DateTimeOffset? atTheHandOver = null;
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                atTheHandOver = (await StoredAsync(top)).ReportedAt;
                throw new InvalidOperationException("the provider is down");
            });

        (await RunAsync()).ShouldBe(0);

        atTheHandOver.ShouldBe(MondayNight);
        (await StoredAsync(top)).SentAt.ShouldBe(MondayNight - TimeSpan.FromHours(2));
        _sender.ClearReceivedCalls();
        foreach (var later in new[] { TimeSpan.FromMinutes(1), TimeSpan.FromDays(1) })
        {
            _clock.UtcNow = MondayNight + later;
            (await RunAsync()).ShouldBe(0);
        }

        await _sender.DidNotReceive().SendPeriodicReportEmailAsync(
            Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
    }

    // Condition 7: read again after the claim. Off, nothing goes. Made anew, the match was mailed before the choice that now
    // stands, so it causes no report either.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_NothingButMailedTop_AndTheChoiceChangesAfterTheClaim_SendsNothing(bool turnedOnAgain)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, top: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));
        AfterTheClaimOf(userId, seeker => ChangeTheTopChoice(seeker, turnedOnAgain));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // Mailed before the period, and after a choice that no longer stands: neither ground is left.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheChoiceIsMadeAnewAfterTheClaim_AnOlderMailedTopIsJudgedByTheNewOne(bool madeAnew)
    {
        var userId = await SeekerAsync(good: true, top: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromDays(10));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        if (madeAnew)
            AfterTheClaimOf(userId, seeker => ChangeTheTopChoice(seeker, turnedOnAgain: true));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(madeAnew ? ["Bra"] : ["Topp", "Bra"]);
    }

    // The news goes between the claim and the hand-over, and a match mailed before the choice carries no mail on its own.
    [Fact]
    public async Task RunAsync_TheOnlyNewSectionClosesAfterTheClaim_TopMailedBeforeTheChoiceIsNotSentAlone()
    {
        var userId = await SeekerWithALateTopChoiceAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(5));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => ChangeTheChoice(seeker, turnedOnAgain: false));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // Another source causes the report, and it stands in it all the same. The ad is the followed company's too, and
    // stands once.
    [Fact]
    public async Task RunAsync_AReportWithoutANewMatch_ListsTheMailedTopToo_AndEachAdOnce()
    {
        var userId = await SeekerWithALateTopChoiceAsync(follow: true);
        var shared = await AdAsync("Topp");
        var top = await MailedTopAsync(userId, shared, TimeSpan.FromHours(5));
        var watch = await WatchAsync(userId);
        await HitAsync(userId, shared, watch);
        await HitAsync(userId, await AdAsync("Följd"), watch);
        await MatchAsync(userId, await AdAsync("Väntar"), NotifiableMatchGrade.Top);

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["Topp"]);
        mail.Matches!.Top!.Count.ShouldBe(new PeriodicReportCount(2, 2), "the waiting one is only counted");
        mail.Matches.Others.ShouldBeNull();
        Titles(mail.FollowedCompanies).ShouldBe(["Följd"]);
        (await StoredAsync(top)).ReportedAt.ShouldBe(_clock.UtcNow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_AReportWithoutANewMatch_AndTheMatchingConsentOrTheListClosed_HasNoMatchSection(bool consentGone)
    {
        var userId = await SeekerAsync(follow: true, top: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));
        await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        AfterTheClaimOf(userId, seeker =>
        {
            if (consentGone)
                seeker.UpdateNotificationConsent(enabled: false, _clock);
            else
                ChangeTheTopChoice(seeker, turnedOnAgain: false);
        });

        (await RunAsync()).ShouldBe(1);

        _sent.ShouldHaveSingleItem().Mail.Matches.ShouldBeNull();
    }

    // When it was mailed decides, not when it was found: the second one was found before the first report.
    [Fact]
    public async Task RunAsync_TheNextReport_ListsOnlyWhatHasBeenMailedSinceTheLastOne()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true, top: true);
        await MailedTopAsync(userId, await AdAsync("Första"), TimeSpan.FromHours(3));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[^1].Mail.Matches.ShouldNotBeNull().Top).ShouldBe(["Första"]);

        _clock.UtcNow = MondayNight.AddDays(1);
        await MailedTopAsync(userId, await AdAsync("Andra"), sentAgo: TimeSpan.FromHours(23), age: TimeSpan.FromHours(25));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);

        var matches = _sent[^1].Mail.Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(["Andra"]);
        matches.Others.ShouldBeNull();
    }

    // What was mailed before the choice was made. The first report has no earlier one to count from.
    [Theory]
    [InlineData(DigestCadence.Weekly, 7)]
    [InlineData(DigestCadence.Daily, 1)]
    public async Task RunAsync_TheFirstReport_ListsTopMailedBeforeTheChoiceOnePeriodBack(DigestCadence cadence, int days)
    {
        var userId = await SeekerWithALateTopChoiceAsync(cadence, good: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await MailedTopAsync(userId, await AdAsync("I perioden"), TimeSpan.FromDays(days) - TimeSpan.FromMinutes(1));
        await MailedTopAsync(userId, await AdAsync("Före den"), TimeSpan.FromDays(days) + TimeSpan.FromMinutes(1));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull().Top).ShouldBe(["I perioden"]);
    }

    // The last report is four weeks old, so the age bound is what decides: an hour on each side of fourteen days.
    [Fact]
    public async Task RunAsync_AnEndedAdOrARowOlderThanFourteenDays_IsNotListed()
    {
        var userId = await SeekerAsync(good: true, top: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);

        _clock.UtcNow = MondayNight.AddDays(28);
        var fourteenDays = TimeSpan.FromDays(14);
        var anHour = TimeSpan.FromHours(1);
        await MailedTopAsync(userId, await AdAsync("Yngre"), fourteenDays - 2 * anHour, fourteenDays - anHour);
        await MailedTopAsync(userId, await AdAsync("Äldre"), fourteenDays - 2 * anHour, fourteenDays + anHour);
        await MailedTopAsync(userId, await AdAsync("Sista dagen passerad", expiresAt: _clock.UtcNow.AddMinutes(-31)), anHour);
        var archived = await AdAsync("Borttagen");
        await MailedTopAsync(userId, archived, anHour);
        (await _db.JobAds.SingleAsync(ad => ad.Id == archived, Ct)).Archive(_clock).IsSuccess.ShouldBeTrue();
        await _db.SaveChangesAsync(Ct);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        Titles(_sent[^1].Mail.Matches.ShouldNotBeNull().Top).ShouldBe(["Yngre"]);
    }

    [Fact]
    public async Task RunAsync_MoreMailedTopThanTheCap_ListsTheNewestTen_AndTheRestAreInItsOwnCount()
    {
        var userId = await SeekerAsync(good: true, top: true);
        for (var i = 0; i < PeriodicReportEmail.MaxItemsPerList + 2; i++)
            await MailedTopAsync(userId, await AdAsync($"Topp {i}"), TimeSpan.FromHours(i + 1));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(Enumerable.Range(0, PeriodicReportEmail.MaxItemsPerList).Select(i => $"Topp {i}"));
        matches.Top!.Count.ShouldBe(new PeriodicReportCount(12, 12));
        matches.Others.ShouldBeNull();
        (await _db.UserJobAdMatches.AsNoTracking()
                .CountAsync(match => match.UserId == userId && match.Grade == NotifiableMatchGrade.Top && match.ReportedAt == null, Ct))
            .ShouldBe(0, "the two in the number are not in a later report either");
    }
}
