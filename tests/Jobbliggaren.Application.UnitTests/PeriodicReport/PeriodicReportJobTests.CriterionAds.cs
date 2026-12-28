using System.Reflection;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewCriterionAds;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211 D5, D6; DPIA Part D §D10): the section of ads from the recipient's Branschbevakningar, and the
/// numbers of Good and Top matches beside the Strong ones.
/// </summary>
public partial class PeriodicReportJobTests
{
    private static readonly TimeSpan Month = TimeSpan.FromDays(30);

    /// <summary>A recipient with a Branschbevakning whose mail consent was given <paramref name="consentAge"/> ago.</summary>
    private async Task<Guid> CriterionSeekerAsync(
        TimeSpan? consentAge = null, bool matching = false, bool follow = false,
        DigestCadence cadence = DigestCadence.Daily)
    {
        var userId = await SeekerAsync(cadence, matching, follow);
        await ConsentAsync(userId, on: true, consentAge ?? Month);
        return userId;
    }

    private Task ConsentAsync(Guid userId, bool on, TimeSpan age) =>
        ChangeSeekerAsync(userId, seeker => seeker
            .UpdateCriterionAdMailConsent(on, new MutableClock(_clock.UtcNow - age)).IsSuccess.ShouldBeTrue());

    /// <summary>A Branschbevakning as the scan leaves it: created two months ago, last scanned an hour ago.</summary>
    private async Task<CompanyWatchCriterion> CriterionAsync(
        Guid userId, CompanyWatchCriterionScanOutcome outcome = CompanyWatchCriterionScanOutcome.Scanned)
    {
        var criterion = CompanyWatchCriterion.Create(
            userId, CompanyWatchCriteriaSpec.Create(["63910"], ["0180"]).Value, "Hemlig bevakning",
            new MutableClock(_clock.UtcNow.AddDays(-60))).Value;
        criterion.RecordScan(outcome, _clock.UtcNow.AddHours(-1), _clock);
        _db.CompanyWatchCriteria.Add(criterion);
        await _db.SaveChangesAsync(Ct);
        return criterion;
    }

    private async Task<CompanyWatchCriterionAdHit> CriterionHitAsync(
        CompanyWatchCriterion criterion, JobAdId adId, TimeSpan? age = null)
    {
        var hit = CompanyWatchCriterionAdHit.Create(criterion, adId, NextCreatedAt(age)).Value;
        _db.CompanyWatchCriterionAdHits.Add(hit);
        await _db.SaveChangesAsync(Ct);
        return hit;
    }

    private async Task<CompanyWatchCriterionAdHitStatus> StatusAsync(CompanyWatchCriterionAdHit row) =>
        (await _db.CompanyWatchCriterionAdHits.AsNoTracking().SingleAsync(h => h.Id == row.Id, Ct)).NotificationStatus;

    private static IEnumerable<string> Titles(CriterionReportContent? section) =>
        section.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    // ---------- the section and its consent ----------

    [Fact]
    public async Task RunAsync_EverySourceOn_SendsOneMailWithThreeSections()
    {
        var userId = await CriterionSeekerAsync(matching: true, follow: true);
        await MatchAsync(userId, await AdAsync("Match"));
        await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        var hit = await CriterionHitAsync(await CriterionAsync(userId), await AdAsync("Bransch", "Gamma AB"));

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["Match"]);
        Titles(mail.FollowedCompanies).ShouldBe(["Följd"]);
        mail.CriterionAds.ShouldNotBeNull().Items.ShouldBe([new PeriodicReportAdItem("Bransch", "Gamma AB")]);
        mail.CriterionAds.Count.ShouldBe(new PeriodicReportCount(1, ListNewCriterionAdsQueryHandler.MaxRows));
        (await StatusAsync(hit)).ShouldBe(CompanyWatchCriterionAdHitStatus.Sent);
    }

    [Theory]
    [InlineData("never given")]
    [InlineData("withdrawn")]
    [InlineData("e-mail withdrawn")]
    [InlineData("e-mail withdrawn and given again")]
    [InlineData("the report off and on again")]
    public async Task RunAsync_WithoutTheBranschbevakningConsent_TheSectionIsAbsent_WhateverElseIsOn(string why)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, matching: true, follow: true);
        if (why != "never given") await ConsentAsync(userId, on: true, Month);
        if (why == "withdrawn") await ConsentAsync(userId, on: false, TimeSpan.FromDays(1));
        await ChangeSeekerAsync(userId, seeker =>
        {
            if (why.StartsWith("e-mail", StringComparison.Ordinal)) seeker.UpdateNotificationMailConsent(enabled: false, _clock);
            if (why == "e-mail withdrawn and given again") seeker.UpdateNotificationMailConsent(enabled: true, _clock);
            if (why == "the report off and on again")
            {
                seeker.SetPeriodicReportMail(on: false, _clock);
                seeker.SetPeriodicReportMail(on: true, _clock);
            }
        });
        await MatchAsync(userId, await AdAsync("Match"));
        await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        var hit = await CriterionHitAsync(await CriterionAsync(userId), await AdAsync("Bransch"));

        await RunAsync();

        if (why == "e-mail withdrawn")
            _sent.ShouldBeEmpty();
        else
            _sent.ShouldHaveSingleItem().Mail.CriterionAds.ShouldBeNull();
        (await StatusAsync(hit)).ShouldBe(CompanyWatchCriterionAdHitStatus.Pending);
    }

    // K4: the scan has stored hits for months before anyone could say yes to a mail.
    [Fact]
    public async Task RunAsync_ALateOptIn_MailsNothingFoundBeforeIt()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, matching: false);
        var criterion = await CriterionAsync(userId);
        for (var i = 0; i < 100; i++)
            await CriterionHitAsync(criterion, await AdAsync($"Före {i}"), age: TimeSpan.FromHours(2) + TimeSpan.FromSeconds(i));
        await ConsentAsync(userId, on: true, TimeSpan.FromHours(2)); // the instant of the newest hit: the bound is strict

        (await RunAsync()).ShouldBe(0);
        _sent.ShouldBeEmpty();

        await CriterionHitAsync(criterion, await AdAsync("Efter"), age: TimeSpan.FromHours(1));
        (await RunAsync()).ShouldBe(1);
        var section = _sent.ShouldHaveSingleItem().Mail.CriterionAds;
        Titles(section).ShouldBe(["Efter"]);
        section!.Count.Total.ShouldBe(1);
    }

    // K3: a new grant after a withdrawal starts from itself.
    [Fact]
    public async Task RunAsync_OffAndOnAgain_MailsNothingFoundBeforeTheNewConsent()
    {
        var userId = await CriterionSeekerAsync(consentAge: Month);
        var criterion = await CriterionAsync(userId);
        await CriterionHitAsync(criterion, await AdAsync("Under första samtycket"), age: TimeSpan.FromDays(6));
        await ConsentAsync(userId, on: false, TimeSpan.FromDays(5));
        await CriterionHitAsync(criterion, await AdAsync("Medan det var återkallat"), age: TimeSpan.FromDays(3));
        await ConsentAsync(userId, on: true, TimeSpan.FromDays(2));

        (await RunAsync()).ShouldBe(0);

        await CriterionHitAsync(criterion, await AdAsync("Efter det nya"), age: TimeSpan.FromDays(1));
        await RunAsync();
        Titles(_sent.ShouldHaveSingleItem().Mail.CriterionAds).ShouldBe(["Efter det nya"]);
    }

    // K5: the rows of two months in which no report went out, as when the job has not run.
    [Fact]
    public async Task RunAsync_NoReportForTwoMonths_MailsAtMostTheLastFourteenDays()
    {
        var userId = await CriterionSeekerAsync(consentAge: TimeSpan.FromDays(59));
        var criterion = await CriterionAsync(userId);
        foreach (var days in new[] { 58, 40, 20, 15 })
            await CriterionHitAsync(criterion, await AdAsync($"{days} dagar"), age: TimeSpan.FromDays(days));
        await CriterionHitAsync(criterion, await AdAsync("13 dagar"), age: TimeSpan.FromDays(13));

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.CriterionAds;
        Titles(section).ShouldBe(["13 dagar"]);
        section!.Count.Total.ShouldBe(1);
    }

    // K8: the last read is directly before the hand-over.
    [Theory]
    [InlineData("withdrawn")]
    [InlineData("withdrawn and given again")]
    [InlineData("the e-mail consent withdrawn")]
    [InlineData("the account deleted")]
    public async Task RunAsync_TheConsentChangesAfterTheClaim_NothingIsMailed_NowOrLater(string change)
    {
        var userId = await CriterionSeekerAsync();
        var hit = await CriterionHitAsync(await CriterionAsync(userId), await AdAsync());
        AfterTheClaimOf(userId, seeker =>
        {
            if (change.StartsWith("withdrawn", StringComparison.Ordinal))
                seeker.UpdateCriterionAdMailConsent(enabled: false, _clock);
            if (change == "withdrawn and given again")
                seeker.UpdateCriterionAdMailConsent(enabled: true, _clock);
            if (change == "the e-mail consent withdrawn")
                seeker.UpdateNotificationMailConsent(enabled: false, _clock);
            if (change == "the account deleted")
                seeker.SoftDelete(_clock);
        });

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        (await StatusAsync(hit)).ShouldBe(CompanyWatchCriterionAdHitStatus.Queued);
        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task RunAsync_TheConsentIsWithdrawnAfterTheClaim_TheOtherSectionsAreStillMailed()
    {
        var userId = await CriterionSeekerAsync(matching: true);
        await MatchAsync(userId, await AdAsync("Match"));
        await CriterionHitAsync(await CriterionAsync(userId), await AdAsync("Bransch"));
        AfterTheClaimOf(userId, seeker => seeker.UpdateCriterionAdMailConsent(enabled: false, _clock));

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["Match"]);
        mail.CriterionAds.ShouldBeNull();
    }

    // ---------- which ads ----------

    // K6: the section is the app's own set, so each of these is missing on the page it links to as well.
    [Theory]
    [InlineData("archived")]
    [InlineData("erased")]
    [InlineData("past its last day")]
    [InlineData("found before the watch was changed")]
    [InlineData("seen on the watch's page")]
    [InlineData("the watch is too broad")]
    [InlineData("another user's")]
    [InlineData("stored before the report could mail it")]
    public async Task RunAsync_AnAdTheSectionMayNotShow_IsNeitherListedNorCountedNorClaimed(string how)
    {
        var userId = await CriterionSeekerAsync();
        var kept = await CriterionAsync(userId);
        await CriterionHitAsync(kept, await AdAsync("Kvar"));
        var owner = how == "another user's" ? await SeekerAsync(DigestCadence.Daily, matching: false) : userId;
        var criterion = await CriterionAsync(owner);
        var adId = await AdAsync("Borta", expiresAt: how == "past its last day" ? _clock.UtcNow.AddMinutes(-31) : null);
        var hit = await CriterionHitAsync(criterion, adId, age: TimeSpan.FromHours(3));
        var ad = await _db.JobAds.SingleAsync(a => a.Id == adId, Ct);
        switch (how)
        {
            case "archived":
                ad.Archive(_clock).IsSuccess.ShouldBeTrue();
                break;
            case "erased":
                ad.Erase(_clock).IsSuccess.ShouldBeTrue();
                break;
            case "found before the watch was changed":
                criterion.UpdateCriteria(
                    CompanyWatchCriteriaSpec.Create(["62010"], ["0180"]).Value, new MutableClock(_clock.UtcNow.AddHours(-2)))
                    .IsSuccess.ShouldBeTrue();
                criterion.RecordScan(CompanyWatchCriterionScanOutcome.Scanned, _clock.UtcNow.AddHours(-1), _clock);
                break;
            case "seen on the watch's page":
                // SetNewCriterionAdsSeenCommandHandler writes this column with one UPDATE, which InMemory cannot run.
                _db.Entry(criterion).Property(c => c.NewAdsSeenThrough).CurrentValue = _clock.UtcNow.AddHours(-2);
                break;
            case "the watch is too broad":
                criterion.RecordScan(CompanyWatchCriterionScanOutcome.TooBroad, _clock.UtcNow, _clock);
                break;
            case "stored before the report could mail it":
                // The migration's default for every row that was there before it.
                _db.Entry(hit).Property(h => h.NotificationStatus).CurrentValue = CompanyWatchCriterionAdHitStatus.Withheld;
                break;
        }

        await _db.SaveChangesAsync(Ct);
        var before = await StatusAsync(hit);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.CriterionAds;
        Titles(section).ShouldBe(["Kvar"]);
        section!.Count.Total.ShouldBe(1);
        (await StatusAsync(hit)).ShouldBe(before);
    }

    [Fact]
    public async Task RunAsync_AnAdTwoWatchesFound_IsOneAd_AlsoWhenTheSecondFindsItLater()
    {
        var userId = await CriterionSeekerAsync();
        var ad = await AdAsync("Samma annons");
        var first = await CriterionHitAsync(await CriterionAsync(userId), ad);
        var second = await CriterionHitAsync(await CriterionAsync(userId), ad);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.CriterionAds;
        Titles(section).ShouldBe(["Samma annons"]);
        section!.Count.Total.ShouldBe(1);
        (await StatusAsync(first)).ShouldBe(CompanyWatchCriterionAdHitStatus.Sent);
        (await StatusAsync(second)).ShouldBe(CompanyWatchCriterionAdHitStatus.Sent);

        _clock.UtcNow = MondayNight.AddDays(1);
        await CriterionHitAsync(await CriterionAsync(userId), ad);
        (await RunAsync()).ShouldBe(0);
        _sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunAsync_ASendThatFailed_IsNotTriedAgain_NotEvenThroughAnotherWatch()
    {
        var userId = await CriterionSeekerAsync();
        var ad = await AdAsync();
        var hit = await CriterionHitAsync(await CriterionAsync(userId), ad);
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("provider down")));
        (await RunAsync()).ShouldBe(0);
        (await StatusAsync(hit)).ShouldBe(CompanyWatchCriterionAdHitStatus.Queued);

        _sender.ClearReceivedCalls();
        _clock.UtcNow = MondayNight.AddDays(1);
        await CriterionHitAsync(await CriterionAsync(userId), ad);
        (await RunAsync()).ShouldBe(0);
        await _sender.DidNotReceiveWithAnyArgs().SendPeriodicReportEmailAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task RunAsync_AnAdInEverySection_IsListedInTheFirst_AndTheLaterSectionsAreLeftOut()
    {
        var userId = await CriterionSeekerAsync(matching: true, follow: true);
        var ad = await AdAsync("I alla");
        await MatchAsync(userId, ad);
        await HitAsync(userId, ad, await WatchAsync(userId));
        var hit = await CriterionHitAsync(await CriterionAsync(userId), ad);

        await RunAsync();

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["I alla"]);
        mail.FollowedCompanies.ShouldBeNull();
        mail.CriterionAds.ShouldBeNull("an empty section leaves no trace");
        (await StatusAsync(hit)).ShouldBe(CompanyWatchCriterionAdHitStatus.Sent, "it never comes back");
    }

    [Fact]
    public async Task RunAsync_AFollowedCompanysAdFoundByAWatch_StandsUnderTheCompany()
    {
        var userId = await CriterionSeekerAsync(follow: true);
        var criterion = await CriterionAsync(userId);
        var shared = await AdAsync("I båda");
        await HitAsync(userId, shared, await WatchAsync(userId));
        await CriterionHitAsync(criterion, shared);
        await CriterionHitAsync(criterion, await AdAsync("Bara bransch"));

        await RunAsync();

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.FollowedCompanies).ShouldBe(["I båda"]);
        Titles(mail.CriterionAds).ShouldBe(["Bara bransch"]);
        mail.CriterionAds!.Count.Total.ShouldBe(1);
    }

    [Theory]
    [InlineData("match", true)]
    [InlineData("followed", true)]
    [InlineData("followed", false)]
    public async Task RunAsync_AnAdMailedInAnotherSectionBefore_IsLeftOut_WhileThatSectionsConsentStands(
        string source, bool consentStands)
    {
        var userId = await CriterionSeekerAsync(matching: source == "match", follow: source == "followed");
        var ad = await AdAsync("Redan mejlad");
        if (source == "match")
            await MatchAsync(userId, ad, NotifiableMatchGrade.Strong);
        else
            await HitAsync(userId, ad, await WatchAsync(userId));
        await RunAsync();
        _sent.ShouldHaveSingleItem();

        if (!consentStands)
            await ChangeSeekerAsync(userId, seeker => seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, _clock));
        _clock.UtcNow = MondayNight.AddDays(1);
        await CriterionHitAsync(await CriterionAsync(userId), ad);

        (await RunAsync()).ShouldBe(consentStands ? 0 : 1);
    }

    [Fact]
    public async Task RunAsync_AWatchWithMoreThanItsPageShows_StatesNoExactNumber()
    {
        var userId = await CriterionSeekerAsync(consentAge: TimeSpan.FromDays(2));
        var criterion = await CriterionAsync(userId);
        for (var i = 0; i < ListNewCriterionAdsQueryHandler.MaxRows - 10; i++)
            await CriterionHitAsync(criterion, await AdAsync($"Äldre {i}"), age: TimeSpan.FromDays(20) + TimeSpan.FromSeconds(i));
        for (var i = 0; i < 11; i++)
            await CriterionHitAsync(criterion, await AdAsync($"Ny {i}"));

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.CriterionAds.ShouldNotBeNull();
        section.Count.ShouldBe(new PeriodicReportCount(11, PeriodicReportEmail.MaxItemsPerList));
    }

    // ---------- what the section never does ----------

    // K10 (M12). That it reads no match row either is proven on the SQL in the Worker suite.
    [Fact]
    public async Task RunAsync_BranschbevakningarOnly_BuildsNoProfile_AndGradesNothing()
    {
        var userId = await CriterionSeekerAsync();
        await CriterionHitAsync(await CriterionAsync(userId), await AdAsync());

        (await RunAsync()).ShouldBe(1);

        _profiles.ReceivedCalls().ShouldBeEmpty();
        _search.ReceivedCalls().ShouldBeEmpty();
    }

    // K11: an allow-list, so a new field is a decision and not a leak.
    [Fact]
    public void TheSectionsContent_HoldsTitleEmployerAndCountOnly()
    {
        static IEnumerable<string> Fields(Type type) =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).Order(StringComparer.Ordinal);

        Fields(typeof(CriterionReportContent)).ShouldBe(["Count", "Items"]);
        Fields(typeof(PeriodicReportAdItem)).ShouldBe(["CompanyName", "JobTitle"]);
        Fields(typeof(PeriodicReportCount)).ShouldBe(["IsAboveLimit", "Limit", "Total"]);
    }

    // K14.
    [Fact]
    public async Task RunAsync_MovesNothingOfTheUsers()
    {
        var userId = await CriterionSeekerAsync();
        var criterion = await CriterionAsync(userId);
        var hit = await CriterionHitAsync(criterion, await AdAsync());
        var before = (await _db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct)).Preferences;

        (await RunAsync()).ShouldBe(1);

        var row = await _db.CompanyWatchCriterionAdHits.AsNoTracking().SingleAsync(h => h.Id == hit.Id, Ct);
        row.ReadInNotificationFeed.ShouldBeFalse();
        row.DismissedFromNotificationFeed.ShouldBeFalse();
        (await _db.CompanyWatchCriteria.AsNoTracking().SingleAsync(c => c.Id == criterion.Id, Ct))
            .NewAdsSeenThrough.ShouldBeNull();
        (await _db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct)).Preferences.ShouldBe(before);
    }

    // K15.
    [Fact]
    public async Task RunAsync_LogsNothingAboutTheAdsOrTheWatch()
    {
        var userId = await CriterionSeekerAsync();
        var criterion = await CriterionAsync(userId);
        var ad = await AdAsync("Hemlig titel", "Hemligt bolag");
        await CriterionHitAsync(criterion, ad);

        await RunAsync();

        _logger.Records.ShouldContain(record => record.Message.Contains("1 Branschbevakning ads", StringComparison.Ordinal));
        foreach (var record in _logger.Records)
        {
            foreach (var value in new[] { "Hemlig", "63910", "0180", ToEmail, ad.Value.ToString(), criterion.Id.Value.ToString() })
                record.Message.ShouldNotContain(value);
        }
    }

    [Fact]
    public async Task RunAsync_ABranschbevakningReportYesterday_IsTheRecipientsLastReport()
    {
        var userId = await CriterionSeekerAsync(matching: true);
        await CriterionHitAsync(await CriterionAsync(userId), await AdAsync());
        (await RunAsync()).ShouldBe(1);

        _clock.UtcNow += TimeSpan.FromMinutes(10);
        await MatchAsync(userId, await AdAsync());
        (await RunAsync()).ShouldBe(0, "one report per recipient and night, whichever section it held");
    }

    // ---------- the numbers of the match section ----------

    private async Task<OtherMatchCounts?> OthersAsync()
    {
        (await RunAsync()).ShouldBe(1);
        return _sent[^1].Mail.Matches.ShouldNotBeNull().Others;
    }

    [Fact]
    public async Task RunAsync_TopBesideAGoodMatch_IsCountedAndLeftAlone()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        var top = await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top);
        await MatchAsync(userId, await AdAsync("Topp två"), NotifiableMatchGrade.Top);

        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 2, 2));

        Titles(_sent[0].Mail.Matches).ShouldBe(["Bra"], "a Top match no mail has sent is never listed");
        (await StatusAsync(top)).ShouldBe(NotificationStatus.Pending);
    }

    // Without the choice of Good matches the mail says how many there are, and they stay unclaimed.
    [Fact]
    public async Task RunAsync_WithTheGoodChoiceOff_GoodAndTopBesideAStrongMatch_AreCountedAndLeftAlone()
    {
        var userId = await SeekerAsync();
        await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        await MatchAsync(userId, await AdAsync("Bra två"), NotifiableMatchGrade.Good);
        await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top);

        (await OthersAsync()).ShouldBe(new OtherMatchCounts(Good: 2, Top: 1, Limit: 3));

        Titles(_sent[0].Mail.Matches).ShouldBe(["Stark"], "neither is listed");
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Pending);
    }

    // The page shows the newest fifty of every grade, so the number stops at the Good and Top ones among them.
    [Fact]
    public async Task RunAsync_WithTheGoodChoiceOff_MoreGoodThanTheMatchesPageShows_StopsAtWhatItShows()
    {
        var userId = await SeekerAsync();
        await MatchAsync(userId, await AdAsync());
        for (var i = 0; i < GetMyMatchesQueryHandler.MaxItems + 3; i++)
            await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);

        var others = await OthersAsync();

        others.ShouldBe(new OtherMatchCounts(53, 0, 49));
        others!.IsAboveLimit.ShouldBeTrue();
    }

    [Fact]
    public async Task RunAsync_NoTopMatches_CountsNone()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync());
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);

        (await OthersAsync()).ShouldBeNull();
    }

    // The period is the recipient's own: a week or a day before the first report, then since the last one.
    [Theory]
    [InlineData(DigestCadence.Weekly, 7)]
    [InlineData(DigestCadence.Daily, 1)]
    public async Task RunAsync_TheFirstReport_CountsTopOnePeriodBack(DigestCadence cadence, int days)
    {
        var userId = await SeekerAsync(cadence, good: true);
        await MatchAsync(userId, await AdAsync());
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top, TimeSpan.FromDays(days) - TimeSpan.FromMinutes(1));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top, TimeSpan.FromDays(days) + TimeSpan.FromMinutes(1));

        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 1, 1));
    }

    // The reports in between carried Good matches alone, so a Good row's SentAt is what "the last report" is read from.
    [Fact]
    public async Task RunAsync_TheNextReport_CountsTopSinceTheLastOne_AndNeverFurtherBackThanFourteenDays()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top);
        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 1, 1));

        _clock.UtcNow = MondayNight.AddDays(3);
        await ChangeSeekerAsync(userId, seeker => seeker.SetDigestCadence(DigestCadence.Daily, _clock));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top, TimeSpan.FromDays(2));
        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 1, 1), "the first report's Top match is not counted twice");

        _clock.UtcNow = MondayNight.AddDays(28);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top, TimeSpan.FromDays(15));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top, TimeSpan.FromDays(13));
        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 1, 1));
    }

    [Fact]
    public async Task RunAsync_WithheldAndEndedTopMatches_AreNotCounted()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync());
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top);
        var archived = await AdAsync();
        await MatchAsync(userId, archived, NotifiableMatchGrade.Top);
        (await _db.JobAds.SingleAsync(a => a.Id == archived, Ct)).Archive(_clock).IsSuccess.ShouldBeTrue();
        await MatchAsync(userId, await AdAsync(expiresAt: _clock.UtcNow.AddMinutes(-31)), NotifiableMatchGrade.Top);
        var withheld = UserJobAdMatch.CreateWithheld(userId, await AdAsync(), NotifiableMatchGrade.Top, [], NextCreatedAt(null)).Value;
        _db.UserJobAdMatches.Add(withheld);
        await _db.SaveChangesAsync(Ct);

        (await OthersAsync()).ShouldBe(new OtherMatchCounts(0, 1, 1));
    }

    // The page shows the newest fifty of every grade. Seeded newest first: 5 Strong, 60 Good, 12 Strong, 3 Top. So the
    // page holds the 5 newest Strong and 45 Good, and none of the Top ones.
    [Fact]
    public async Task RunAsync_MoreThanTheMatchesPageShows_NoNumberCountsPastWhatTheReaderCanSee()
    {
        var userId = await SeekerAsync(good: true);
        foreach (var (grade, count) in new[]
                 {
                     (NotifiableMatchGrade.Strong, 5), (NotifiableMatchGrade.Good, 60), (NotifiableMatchGrade.Strong, 12),
                     (NotifiableMatchGrade.Top, 3),
                 })
        {
            for (var i = 0; i < count; i++)
                await MatchAsync(userId, await AdAsync(), grade);
        }

        (await OthersAsync()).ShouldBeNull("the page shows none of them, so the mail does not promise any");

        var matches = _sent[0].Mail.Matches.ShouldNotBeNull();
        matches.Strong.ShouldNotBeNull().Count.ShouldBe(
            new PeriodicReportCount(17, PeriodicReportEmail.MaxItemsPerList), "the mail lists ten itself, the page five");
        matches.Good.ShouldNotBeNull().Count.ShouldBe(new PeriodicReportCount(60, 45));
        matches.Strong.Count.IsAboveLimit.ShouldBeTrue();
        matches.Good.Count.IsAboveLimit.ShouldBeTrue();
    }

    [Fact]
    public async Task RunAsync_MoreTopThanTheMatchesPageShows_StopsAtWhatItShows()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        for (var i = 0; i < GetMyMatchesQueryHandler.MaxItems + 3; i++)
            await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top);

        var top = await OthersAsync();

        top.ShouldBe(new OtherMatchCounts(0, 53, 49));
        top!.IsAboveLimit.ShouldBeTrue();
    }

    [Fact]
    public async Task RunAsync_TheMatchSectionIsPaused_ListsAndCountsNothing()
    {
        var userId = await CriterionSeekerAsync(matching: true);
        await ChangeSeekerAsync(userId, seeker => seeker.SetMatchSummaryMail(on: false, _clock));
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Good);
        await CriterionHitAsync(await CriterionAsync(userId), await AdAsync());

        (await RunAsync()).ShouldBe(1);

        _sent.ShouldHaveSingleItem().Mail.Matches.ShouldBeNull();
    }
}
