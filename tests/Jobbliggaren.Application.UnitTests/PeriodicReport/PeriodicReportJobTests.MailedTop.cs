using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.PeriodicReport;

/// <summary>
/// #1665 (Klas 2026-12-26: the report is a summary and leaves nothing out): the Top matches a Toppmatch mail has already
/// sent are listed first. They are read and never claimed, need the Toppmatch mail and the report on, and cause no report.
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

    private Task<UserJobAdMatch> StoredAsync(UserJobAdMatch row) =>
        _db.UserJobAdMatches.AsNoTracking().SingleAsync(match => match.Id == row.Id, Ct);

    // Mailed half an hour ago: a Toppmatch mail is no report, so it holds none back.
    [Fact]
    public async Task RunAsync_ATopMatchThatHasBeenMailed_IsListedApart_NotCounted_AndItsRowIsUntouched()
    {
        var userId = await SeekerAsync(good: true);
        var top = await MailedTopAsync(userId, await AdAsync("Topp", "Alfa AB"), TimeSpan.FromMinutes(30));
        var before = await StoredAsync(top);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        var listed = matches.MailedTop.ShouldNotBeNull();
        listed.Items.ShouldBe([new PeriodicReportAdItem("Topp", "Alfa AB")]);
        listed.Count.ShouldBe(new PeriodicReportCount(1, PeriodicReportEmail.MaxItemsPerList));
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Others.ShouldBeNull("the listed one is not counted again");
        matches.Total.ShouldBe(1, "a repetition is not a new match");
        var after = await StoredAsync(top);
        after.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        after.SentAt.ShouldBe(before.SentAt);
    }

    // Every state but Sent: no mail has named the ad, so the report does not either.
    [Fact]
    public async Task RunAsync_TopMatchesNoMailHasSent_AreNeverListed_OnlyCounted()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        await MailedTopAsync(userId, await AdAsync("Mejlad"), TimeSpan.FromHours(2));
        await MatchAsync(userId, await AdAsync("Väntar"), NotifiableMatchGrade.Top);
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
        Titles(matches.MailedTop).ShouldBe(["Mejlad"]);
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 3, Limit: 3), "the withheld one is not read");
    }

    [Fact]
    public async Task RunAsync_TheToppmatchMailIsPaused_ListsNoTop_ButTheNumberStays()
    {
        var userId = await SeekerAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Före pausen"), TimeSpan.FromHours(5));
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromHours(3));
        await MatchAsync(userId, await AdAsync("Under pausen"), NotifiableMatchGrade.Top);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        matches.MailedTop.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 2, Limit: 2));
    }

    [Fact]
    public async Task RunAsync_TheToppmatchMailIsOnAgain_NeverListsWhatCameDuringThePause()
    {
        var userId = await SeekerAsync(good: true);
        await SetToppmatchMailAsync(userId, on: false, TimeSpan.FromDays(3));
        await MatchAsync(userId, await AdAsync("Under pausen"), NotifiableMatchGrade.Top, TimeSpan.FromDays(2));
        await SetToppmatchMailAsync(userId, on: true, TimeSpan.FromHours(4));
        await MailedTopAsync(userId, await AdAsync("Efter pausen"), TimeSpan.FromHours(1));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.MailedTop).ShouldBe(["Efter pausen"]);
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1));
    }

    // Read again after the claim and before the hand-over: only the list goes, and its ad is a number again.
    [Fact]
    public async Task RunAsync_TheToppmatchMailIsPausedAfterTheRowsAreRead_DropsTheList_AndTheRestIsMailed()
    {
        var userId = await SeekerAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => seeker.SetTopMatchMail(on: false, _clock));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        matches.MailedTop.ShouldBeNull();
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1));
    }

    [Fact]
    public async Task RunAsync_NothingButMailedTop_SendsNothing()
    {
        var userId = await SeekerAsync(follow: true, good: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // The news goes between the claim and the hand-over, and the Top match that is left carries no mail on its own.
    [Fact]
    public async Task RunAsync_TheOnlyNewSectionClosesAfterTheClaim_MailedTopIsNotSentAlone()
    {
        var userId = await SeekerAsync(good: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));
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
        var userId = await SeekerAsync(follow: true);
        var shared = await AdAsync("Topp");
        await MailedTopAsync(userId, shared, TimeSpan.FromHours(1));
        var watch = await WatchAsync(userId);
        await HitAsync(userId, shared, watch);
        await HitAsync(userId, await AdAsync("Följd"), watch);
        await MatchAsync(userId, await AdAsync("Väntar"), NotifiableMatchGrade.Top);

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["Topp"]);
        mail.Matches!.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1));
        Titles(mail.FollowedCompanies).ShouldBe(["Följd"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_AReportWithoutANewMatch_AndTheMatchingConsentOrTheListClosed_HasNoMatchSection(bool consentGone)
    {
        var userId = await SeekerAsync(follow: true);
        await MailedTopAsync(userId, await AdAsync("Topp"), TimeSpan.FromHours(1));
        await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        AfterTheClaimOf(userId, seeker =>
        {
            if (consentGone)
                seeker.UpdateNotificationConsent(enabled: false, _clock);
            else
                seeker.SetTopMatchMail(on: false, _clock);
        });

        (await RunAsync()).ShouldBe(1);

        _sent.ShouldHaveSingleItem().Mail.Matches.ShouldBeNull();
    }

    // When it was mailed decides, not when it was found: the second one was found before the first report.
    [Fact]
    public async Task RunAsync_TheNextReport_ListsOnlyWhatHasBeenMailedSinceTheLastOne()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        await MailedTopAsync(userId, await AdAsync("Första"), TimeSpan.FromHours(3));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[^1].Mail.Matches.ShouldNotBeNull().MailedTop).ShouldBe(["Första"]);

        _clock.UtcNow = MondayNight.AddDays(1);
        await MailedTopAsync(userId, await AdAsync("Andra"), sentAgo: TimeSpan.FromHours(23), age: TimeSpan.FromHours(25));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);

        var matches = _sent[^1].Mail.Matches.ShouldNotBeNull();
        Titles(matches.MailedTop).ShouldBe(["Andra"]);
        matches.Others.ShouldBeNull();
    }

    [Theory]
    [InlineData(DigestCadence.Weekly, 7)]
    [InlineData(DigestCadence.Daily, 1)]
    public async Task RunAsync_TheFirstReport_ListsTopMailedOnePeriodBack(DigestCadence cadence, int days)
    {
        var userId = await SeekerAsync(cadence, good: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await MailedTopAsync(userId, await AdAsync("I perioden"), TimeSpan.FromDays(days) - TimeSpan.FromMinutes(1));
        await MailedTopAsync(userId, await AdAsync("Före den"), TimeSpan.FromDays(days) + TimeSpan.FromMinutes(1));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull().MailedTop).ShouldBe(["I perioden"]);
    }

    // The last report is four weeks old, so the age bound is what decides: an hour on each side of fourteen days.
    [Fact]
    public async Task RunAsync_AnEndedAdOrARowOlderThanFourteenDays_IsNotListed()
    {
        var userId = await SeekerAsync(good: true);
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

        Titles(_sent[^1].Mail.Matches.ShouldNotBeNull().MailedTop).ShouldBe(["Yngre"]);
    }

    [Fact]
    public async Task RunAsync_MoreMailedTopThanTheCap_ListsTheNewestTen_AndTheRestAreInItsOwnCount()
    {
        var userId = await SeekerAsync(good: true);
        for (var i = 0; i < PeriodicReportEmail.MaxItemsPerList + 2; i++)
            await MailedTopAsync(userId, await AdAsync($"Topp {i}"), TimeSpan.FromHours(i + 1));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.MailedTop).ShouldBe(Enumerable.Range(0, PeriodicReportEmail.MaxItemsPerList).Select(i => $"Topp {i}"));
        matches.MailedTop!.Count.ShouldBe(new PeriodicReportCount(12, 12));
        matches.Others.ShouldBeNull();
    }
}
