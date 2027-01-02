using System.Globalization;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewFollowedCompanyAds;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Time;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211): who gets a report, what it carries, and that no row is mailed twice. EF InMemory proves the
/// behaviour; that the queries translate, and what the locks and saves do, is proven against Postgres in the Worker suite.
/// Every seeded row gets its own CreatedAt, because InMemory cannot order by a strongly typed id on a tie.
/// </summary>
public partial class PeriodicReportJobTests
{
    // Monday 1 June 2026, 00:30 in Sweden: due for both cadences.
    private static readonly DateTimeOffset MondayNight = new(2026, 5, 31, 22, 30, 0, TimeSpan.Zero);
    private const string ToEmail = "seeker@example.com";

    private readonly AppDbContext _db = TestAppDbContextFactory.Create();
    private readonly MutableClock _clock = new(MondayNight);
    private readonly IEmailSender _sender = Substitute.For<IEmailSender>();
    private readonly IUserAccountService _accounts = Substitute.For<IUserAccountService>();
    private readonly IMatchProfileBuilder _profiles = Substitute.For<IMatchProfileBuilder>();
    private readonly IPerUserJobAdSearchQuery _search = Substitute.For<IPerUserJobAdSearchQuery>();
    private readonly HeldBackFollowers _heldBack = new();
    private readonly RecordingLogger<PeriodicReportJob> _logger = new();
    private readonly List<(string To, PeriodicReportEmail Mail)> _sent = [];
    private int _seeded;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public PeriodicReportJobTests()
    {
        _accounts.GetEmailAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(ToEmail);
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _sent.Add((call.ArgAt<string>(0), call.ArgAt<PeriodicReportEmail>(1)));
                return Task.CompletedTask;
            });
    }

    private Task<int> RunAsync() =>
        new PeriodicReportJob(_db, _sender, _accounts, _profiles, _search, _heldBack, new SwedishCalendar(), _clock, _logger)
            .RunAsync(Ct);

    // ---------- seeding ----------

    /// <summary>
    /// A recipient. With <paramref name="matching"/> the watch, the Toppmatch mail and the Strong matches of the report are
    /// on. Every mail was turned on before every row a test seeds: twenty days ago, and the followed companies'
    /// <paramref name="followAge"/> ago, by default a month.
    /// </summary>
    private async Task<Guid> SeekerAsync(
        DigestCadence? cadence = null, bool matching = true, bool follow = false, bool good = false,
        bool top = false, bool strong = true, TimeSpan? followAge = null)
    {
        var userId = Guid.NewGuid();
        var registered = new MutableClock(_clock.UtcNow - TimeSpan.FromDays(60));
        var chosen = new MutableClock(_clock.UtcNow - TimeSpan.FromDays(20));
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(registered), registered).Value;
        seeker.SetDigestCadence(cadence ?? DigestCadence.Weekly, registered).IsSuccess.ShouldBeTrue();
        if (follow)
            seeker.SetMail(MailChoice.FollowedCompany, on: true, new MutableClock(_clock.UtcNow - (followAge ?? Month)));
        if (matching)
        {
            seeker.UpdateNotificationConsent(enabled: true, chosen);
            seeker.SetMail(MailChoice.TopMatch, on: true, chosen);
            if (strong)
                seeker.SetMail(MailChoice.StrongMatchInReport, on: true, chosen);
            if (good)
                seeker.SetMail(MailChoice.GoodMatchInReport, on: true, chosen);
            if (top)
                seeker.SetMail(MailChoice.TopMatchInReport, on: true, chosen);
        }

        _db.JobSeekers.Add(seeker);
        await _db.SaveChangesAsync(Ct);
        return userId;
    }

    private Task SetMailAsync(Guid userId, MailChoice mail, bool on, TimeSpan ago) =>
        ChangeSeekerAsync(userId, seeker => seeker.SetMail(mail, on, new MutableClock(_clock.UtcNow - ago)));

    /// <summary>The report's own switch for a grade.</summary>
    private static MailChoice ReportMailOf(NotifiableMatchGrade grade) => grade switch
    {
        NotifiableMatchGrade.Top => MailChoice.TopMatchInReport,
        NotifiableMatchGrade.Strong => MailChoice.StrongMatchInReport,
        NotifiableMatchGrade.Good => MailChoice.GoodMatchInReport,
        _ => throw new ArgumentOutOfRangeException(nameof(grade), grade, null),
    };

    private async Task ChangeSeekerAsync(Guid userId, Action<JobSeeker> change)
    {
        change(await _db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct));
        await _db.SaveChangesAsync(Ct);
    }

    private async Task<JobAdId> AdAsync(string title = "Roll", string company = "Bolag", DateTimeOffset? expiresAt = null, TimeSpan? age = null)
    {
        var ad = JobAd.Create(
            title, Company.Create(company).Value, "Beskrivning", "https://example.com/jobb", JobSource.Platsbanken,
            _clock.UtcNow.AddDays(-1), expiresAt ?? _clock.UtcNow.AddDays(30),
            new MutableClock(_clock.UtcNow - (age ?? TimeSpan.Zero))).Value;
        _db.JobAds.Add(ad);
        await _db.SaveChangesAsync(Ct);
        return ad.Id;
    }

    /// <summary>Rows are seeded newest first: each one is a second older than the one before it.</summary>
    private MutableClock NextCreatedAt(TimeSpan? age) => new(_clock.UtcNow - (age ?? TimeSpan.FromSeconds(++_seeded)));

    private async Task<UserJobAdMatch> MatchAsync(
        Guid userId, JobAdId adId, NotifiableMatchGrade grade = NotifiableMatchGrade.Strong, TimeSpan? age = null)
    {
        var match = UserJobAdMatch.Create(userId, adId, grade, [], NextCreatedAt(age)).Value;
        _db.UserJobAdMatches.Add(match);
        await _db.SaveChangesAsync(Ct);
        return match;
    }

    private async Task<CompanyWatchId> WatchAsync(Guid userId, WatchFilterSpec? filter = null)
    {
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString("D8", CultureInfo.InvariantCulture);
        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, _clock).Value;
        if (filter is not null)
            watch.SetFilter(filter).IsSuccess.ShouldBeTrue();
        _db.CompanyWatches.Add(watch);
        await _db.SaveChangesAsync(Ct);
        return watch.Id;
    }

    private async Task<FollowedCompanyAdHit> HitAsync(
        Guid userId, JobAdId adId, CompanyWatchId watchId, TimeSpan? age = null)
    {
        var hit = FollowedCompanyAdHit.Create(userId, adId, watchId, NextCreatedAt(age)).Value;
        _db.FollowedCompanyAdHits.Add(hit);
        await _db.SaveChangesAsync(Ct);
        return hit;
    }

    private static WatchFilterSpec OnlyMatched => WatchFilterSpec.Create([], [], onlyMatched: true).Value;

    private void Profile(bool assessable, params JobAdId[] matching)
    {
        _profiles.BuildFullForUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(
            new FullCandidateMatchProfile(new CandidateMatchProfile(assessable ? ["ssyk-2512"] : [], [], [], []), []));
        _search.FilterToMatchingAsync(
                Arg.Any<FullCandidateMatchProfile>(), Arg.Any<IReadOnlyCollection<JobAdId>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<IReadOnlyCollection<JobAdId>>(1).Intersect(matching).ToHashSet());
    }

    private async Task<NotificationStatus> StatusAsync(UserJobAdMatch row) =>
        (await _db.UserJobAdMatches.AsNoTracking().SingleAsync(m => m.Id == row.Id, Ct)).NotificationStatus;

    private async Task<FollowedCompanyAdHitStatus> StatusAsync(FollowedCompanyAdHit row) =>
        (await _db.FollowedCompanyAdHits.AsNoTracking().SingleAsync(h => h.Id == row.Id, Ct)).NotificationStatus;

    /// <summary>The match section's titles in the mail's order: the Top list, the Strong one, then the Good one.</summary>
    private static IEnumerable<string> Titles(MatchReportContent? section) =>
        new[] { section.ShouldNotBeNull().Top, section.Strong, section.Good }.OfType<MatchReportList>().SelectMany(Titles);

    private static IEnumerable<string> Titles(MatchReportList? list) =>
        list.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    private static IEnumerable<string> Titles(FollowedCompanyReportContent? section) =>
        section.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    // ---------- one mail, its sections and its rows ----------

    [Fact]
    public async Task RunAsync_BothSourcesOn_SendsOneMailWithBothSections_AndMarksEveryRowSent()
    {
        var userId = await SeekerAsync(follow: true);
        var match = await MatchAsync(userId, await AdAsync("Systemutvecklare", "Acme AB"));
        var hit = await HitAsync(userId, await AdAsync("Snickare", "Beta AB"), await WatchAsync(userId));

        (await RunAsync()).ShouldBe(1);

        var (to, mail) = _sent.ShouldHaveSingleItem();
        to.ShouldBe(ToEmail);
        var strong = mail.Matches.ShouldNotBeNull().Strong.ShouldNotBeNull();
        strong.Items.ShouldBe([new PeriodicReportAdItem("Systemutvecklare", "Acme AB")]);
        strong.Count.ShouldBe(new PeriodicReportCount(1, PeriodicReportEmail.MaxItemsPerList));
        mail.Matches.Good.ShouldBeNull("a grade without a new match leaves no trace");
        mail.FollowedCompanies.ShouldNotBeNull().Items.ShouldBe([new PeriodicReportAdItem("Snickare", "Beta AB")]);
        mail.FollowedCompanies.Count.ShouldBe(new PeriodicReportCount(1, ListNewFollowedCompanyAdsQueryHandler.MaxRows));
        (await StatusAsync(match)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Fact]
    public async Task RunAsync_WithTheGoodChoiceOn_StrongAndGoodAreListedApart_AndClaimed_TopIsLeftAlone()
    {
        var userId = await SeekerAsync(good: true);
        var strong = await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        var top = await MatchAsync(userId, await AdAsync("Topp"), NotifiableMatchGrade.Top);

        await RunAsync();

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Strong).ShouldBe(["Stark"]);
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Total.ShouldBe(2);
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1), "what is listed is not counted again");
        (await StatusAsync(strong)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(top)).ShouldBe(NotificationStatus.Pending, "the user has not chosen Top matches in the report");
    }

    [Fact]
    public async Task RunAsync_NothingButTop_SendsNothing()
    {
        var userId = await SeekerAsync(follow: true, good: true);
        await MatchAsync(userId, await AdAsync(), NotifiableMatchGrade.Top);

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // Klas 2026-12-26: a user whose matches reach Good at most gets the report too, once they have chosen it.
    [Fact]
    public async Task RunAsync_NothingButGood_SendsAReport_AndNeverTheSameRowAgain()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Strong.ShouldBeNull("a grade without a new match leaves no trace");
        matches.Others.ShouldBeNull();
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Sent);

        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
    }

    // A Good row's time is the report's own, so it holds the recipient back from a second report the same night.
    [Fact]
    public async Task RunAsync_AGoodMatchMailedTonight_IsTheRecipientsLastReport()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        await MatchAsync(userId, await AdAsync("Första"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);

        _clock.UtcNow += TimeSpan.FromMinutes(10);
        var late = await MatchAsync(userId, await AdAsync("Andra"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(0);
        (await StatusAsync(late)).ShouldBe(NotificationStatus.Pending);
    }

    // Withheld is what the scan gives an ad from before a withdrawal of the matching consent (ADR 0208).
    [Fact]
    public async Task RunAsync_AWithheldGoodMatch_IsNeitherAReportNorPartOfOne()
    {
        var userId = await SeekerAsync(good: true);
        var withheld = UserJobAdMatch.CreateWithheld(
            userId, await AdAsync("Sparad"), NotifiableMatchGrade.Good, [], NextCreatedAt(null)).Value;
        _db.UserJobAdMatches.Add(withheld);
        await _db.SaveChangesAsync(Ct);

        (await RunAsync()).ShouldBe(0);

        await MatchAsync(userId, await AdAsync("Ny"), NotifiableMatchGrade.Good);
        (await RunAsync()).ShouldBe(1);
        var good = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull().Good.ShouldNotBeNull();
        Titles(good).ShouldBe(["Ny"]);
        good.Count.Total.ShouldBe(1);
        (await StatusAsync(withheld)).ShouldBe(NotificationStatus.Withheld);
    }

    [Theory]
    [InlineData(nameof(NotifiableMatchGrade.Strong))]
    [InlineData(nameof(NotifiableMatchGrade.Good))]
    public async Task RunAsync_MoreThanTheCap_ListsTheNewestTen_CountsAll_AndClaimsAll(string grade)
    {
        var userId = await SeekerAsync(good: true);
        var rows = new List<UserJobAdMatch>();
        for (var i = 0; i < PeriodicReportEmail.MaxItemsPerList + 2; i++)
            rows.Add(await MatchAsync(userId, await AdAsync($"Roll {i}"), Enum.Parse<NotifiableMatchGrade>(grade)));

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.Matches;
        Titles(section).ShouldBe(Enumerable.Range(0, PeriodicReportEmail.MaxItemsPerList).Select(i => $"Roll {i}"));
        section!.Total.ShouldBe(rows.Count);
        foreach (var row in rows)
            (await StatusAsync(row)).ShouldBe(NotificationStatus.Sent, "a row that was only counted never comes back");
    }

    // ---------- each grade's own choice (#1665, ADR 0217) ----------

    // Every other mail that says nothing about Top is on.
    [Fact]
    public async Task RunAsync_WithTheGoodChoiceOff_GoodIsNeitherAReportNorListed_OnlyANumberBesideAStrongMatch()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        await SetMailAsync(userId, MailChoice.CriterionAds, on: true, TimeSpan.Zero);
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(0);
        _sent.ShouldBeEmpty();

        await MatchAsync(userId, await AdAsync("Stark"));
        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches).ShouldBe(["Stark"]);
        matches.Good.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 1, Top: 0, Limit: 1));
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Pending, "a match that is only counted is never claimed");
    }

    // A late "on" lists nothing that was stored before it, and the bound is strict.
    [Theory]
    [InlineData(NotifiableMatchGrade.Good, -1, false)]
    [InlineData(NotifiableMatchGrade.Good, 0, false)]
    [InlineData(NotifiableMatchGrade.Good, 1, true)]
    [InlineData(NotifiableMatchGrade.Strong, -1, false)]
    [InlineData(NotifiableMatchGrade.Strong, 0, false)]
    [InlineData(NotifiableMatchGrade.Strong, 1, true)]
    public async Task RunAsync_AMatchStoredAroundItsGradesChoice_IsListedOnlyWhenItCameAfter(
        NotifiableMatchGrade grade, int seconds, bool listed)
    {
        var userId = await SeekerAsync(strong: false);
        var chosen = TimeSpan.FromDays(2);
        await SetMailAsync(userId, ReportMailOf(grade), on: true, chosen);
        var row = await MatchAsync(userId, await AdAsync("Match"), grade, age: chosen - TimeSpan.FromSeconds(seconds));

        (await RunAsync()).ShouldBe(listed ? 1 : 0);

        (await StatusAsync(row)).ShouldBe(listed ? NotificationStatus.Sent : NotificationStatus.Pending);
    }

    [Theory]
    [InlineData(NotifiableMatchGrade.Good)]
    [InlineData(NotifiableMatchGrade.Strong)]
    public async Task RunAsync_TheChoiceTurnedOffAndOn_NeverListsWhatCameWhileItWasOff(NotifiableMatchGrade grade)
    {
        var userId = await SeekerAsync(good: true);
        var before = await MatchAsync(userId, await AdAsync("Före"), grade, TimeSpan.FromHours(9));
        await SetMailAsync(userId, ReportMailOf(grade), on: false, TimeSpan.FromHours(8));
        var offPeriod = await MatchAsync(userId, await AdAsync("Under tiden"), grade, TimeSpan.FromHours(6));
        await SetMailAsync(userId, ReportMailOf(grade), on: true, TimeSpan.FromHours(4));
        await MatchAsync(userId, await AdAsync("Efter"), grade, TimeSpan.FromHours(2));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches).ShouldBe(["Efter"]);
        matches.Total.ShouldBe(1);
        (await StatusAsync(before)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(offPeriod)).ShouldBe(NotificationStatus.Pending);
    }

    // The watch off ends the mails about matches. On again by its own switch, the scan stores matches and no mail goes until
    // the mail is chosen again.
    [Theory]
    [InlineData(NotifiableMatchGrade.Top)]
    [InlineData(NotifiableMatchGrade.Strong)]
    [InlineData(NotifiableMatchGrade.Good)]
    public async Task RunAsync_TheWatchTurnedOffAndOn_MailsNothingStoredBeforeTheMailIsChosenAgain(NotifiableMatchGrade grade)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true, top: true);
        await ChangeSeekerAsync(userId, seeker =>
        {
            seeker.UpdateNotificationConsent(enabled: false, new MutableClock(_clock.UtcNow - TimeSpan.FromHours(8)));
            seeker.UpdateNotificationConsent(enabled: true, new MutableClock(_clock.UtcNow - TimeSpan.FromHours(7)));
        });
        var unchosen = await MatchAsync(userId, await AdAsync("Under tiden"), grade, TimeSpan.FromHours(6));
        (await RunAsync()).ShouldBe(0, "the watch gives back no mail");

        await SetMailAsync(userId, ReportMailOf(grade), on: true, TimeSpan.FromHours(4));
        await MatchAsync(userId, await AdAsync("Efter"), grade, TimeSpan.FromHours(2));
        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Efter"]);
        (await StatusAsync(unchosen)).ShouldBe(NotificationStatus.Pending);
    }

    // The same as for Good below, with the grades the other way round.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheStrongChoiceChangesAfterTheClaim_StrongIsLeftOut_AndGoodStillGoes(bool turnedOnAgain)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        var strong = await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => TurnOff(seeker, MailChoice.StrongMatchInReport, turnedOnAgain));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches).ShouldBe(["Bra"]);
        matches.Strong.ShouldBeNull();
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(strong)).ShouldBe(NotificationStatus.Queued, "it was claimed, so it is never mailed");

        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
    }

    // Off, and off and on again: a new stamp means the rows were read under a choice that no longer stands.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheChoiceChangesAfterTheClaim_GoodIsLeftOut_AndStrongStillGoes(bool turnedOnAgain)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, good: true);
        var strong = await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => ChangeTheChoice(seeker, turnedOnAgain));

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        Titles(matches).ShouldBe(["Stark"]);
        matches.Good.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 1, Top: 0, Limit: 1));
        (await StatusAsync(strong)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Queued, "it was claimed, so it is never mailed");
    }

    [Fact]
    public async Task RunAsync_NothingButGood_AndTheChoiceIsTurnedOffAfterTheClaim_SendsNothing()
    {
        var userId = await SeekerAsync(good: true);
        await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        AfterTheClaimOf(userId, seeker => ChangeTheChoice(seeker, turnedOnAgain: false));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheChoiceChangesBeforeTheClaim_GoodStaysPending_AndStrongStillGoes(bool turnedOnAgain)
    {
        var userId = await SeekerAsync(follow: true, good: true);
        await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        var followed = await AdAsync("Följd");
        await HitAsync(userId, followed, await WatchAsync(userId, OnlyMatched));
        Profile(assessable: true, followed);

        // The recipient changes the choice while the job is grading, after it has read the match rows.
        _search.When(search => search.FilterToMatchingAsync(
                Arg.Any<FullCandidateMatchProfile>(), Arg.Any<IReadOnlyCollection<JobAdId>>(), Arg.Any<CancellationToken>()))
            .Do(_ => ChangeSeekerAsync(userId, seeker => ChangeTheChoice(seeker, turnedOnAgain)).GetAwaiter().GetResult());

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Stark"]);
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Pending);
    }

    // One ad, one place: beside a listed Good match the followed company's section leaves the ad out, and it takes the ad
    // over when the Good match goes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_AGoodMatchThatIsAlsoAFollowedCompanysAd_IsShownOnce(bool choiceTurnedOffAfterTheClaim)
    {
        var userId = await SeekerAsync(follow: true, good: true);
        var shared = await AdAsync("I båda");
        await MatchAsync(userId, shared, NotifiableMatchGrade.Good);
        var hit = await HitAsync(userId, shared, await WatchAsync(userId));
        if (choiceTurnedOffAfterTheClaim)
            AfterTheClaimOf(userId, seeker => ChangeTheChoice(seeker, turnedOnAgain: false));

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        if (choiceTurnedOffAfterTheClaim)
        {
            mail.Matches.ShouldBeNull();
            Titles(mail.FollowedCompanies).ShouldBe(["I båda"]);
        }
        else
        {
            Titles(mail.Matches).ShouldBe(["I båda"]);
            mail.FollowedCompanies.ShouldBeNull();
        }

        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    private void ChangeTheChoice(JobSeeker seeker, bool turnedOnAgain) =>
        TurnOff(seeker, MailChoice.GoodMatchInReport, turnedOnAgain);

    private void TurnOff(JobSeeker seeker, MailChoice mail, bool turnedOnAgain)
    {
        seeker.SetMail(mail, on: false, _clock);
        if (turnedOnAgain)
            seeker.SetMail(mail, on: true, _clock);
    }

    // ---------- when a report is due ----------

    [Theory]
    [InlineData("2026-05-31T21:59:00Z")] // Sunday 23:59
    [InlineData("2026-06-01T00:00:00Z")] // Monday 02:00
    [InlineData("2026-06-01T08:00:00Z")] // Monday 10:00
    public async Task RunAsync_OutsideTheWindow_SendsNothing(string utc)
    {
        var row = await MatchAsync(await SeekerAsync(DigestCadence.Daily), await AdAsync());
        _clock.UtcNow = DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture);

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        (await StatusAsync(row)).ShouldBe(NotificationStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_OnTheNightToTuesday_MailsDailyAndLeavesWeeklyForMonday()
    {
        _clock.UtcNow = MondayNight.AddDays(1);
        var daily = await MatchAsync(await SeekerAsync(DigestCadence.Daily), await AdAsync("Daglig"));
        var weekly = await MatchAsync(await SeekerAsync(DigestCadence.Weekly), await AdAsync("Veckovis"));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Daglig"]);
        (await StatusAsync(daily)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(weekly)).ShouldBe(NotificationStatus.Pending);

        _clock.UtcNow = MondayNight.AddDays(7);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[1].Mail.Matches).ShouldBe(["Veckovis"]);
    }

    [Fact]
    public async Task RunAsync_NoRows_SendsNothing()
    {
        await SeekerAsync(follow: true);

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // ---------- pacing ----------

    [Fact]
    public async Task RunAsync_SixRecipients_MailsFive_AndTheNextRunTakesTheSixth()
    {
        var rows = new List<UserJobAdMatch>();
        for (var i = 0; i < 6; i++)
            rows.Add(await MatchAsync(await SeekerAsync(), await AdAsync()));

        (await RunAsync()).ShouldBe(5);

        var waiting = new List<UserJobAdMatch>();
        foreach (var row in rows)
        {
            if (await StatusAsync(row) == NotificationStatus.Pending)
                waiting.Add(row);
        }

        waiting.ShouldHaveSingleItem();

        _clock.UtcNow += TimeSpan.FromMinutes(1);
        (await RunAsync()).ShouldBe(1);
        (await StatusAsync(waiting[0])).ShouldBe(NotificationStatus.Sent);
        _sent.Count.ShouldBe(6);
    }

    [Fact]
    public async Task RunAsync_ANewRowTheSameNight_WaitsForTheNextNight()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        await MatchAsync(userId, await AdAsync());
        await RunAsync();

        // The other section's row, so the gap is shown to be the recipient's and not the section's.
        _clock.UtcNow += TimeSpan.FromMinutes(10);
        var late = await HitAsync(userId, await AdAsync("Sen annons"), await WatchAsync(userId));
        (await RunAsync()).ShouldBe(0);
        (await StatusAsync(late)).ShouldBe(FollowedCompanyAdHitStatus.Pending);

        _clock.UtcNow = MondayNight.AddDays(1).AddMinutes(-29); // the next night, 00:01
        (await RunAsync()).ShouldBe(1);
        Titles(_sent[1].Mail.FollowedCompanies).ShouldBe(["Sen annons"]);
    }

    [Fact]
    public async Task RunAsync_WhoHasWaitedLongest_IsMailedFirst()
    {
        // Yesterday's report is what puts the first recipient behind the other.
        _clock.UtcNow = MondayNight.AddDays(-1);
        var recent = await SeekerAsync(DigestCadence.Daily);
        await MatchAsync(recent, await AdAsync("Gårdagens"));
        await RunAsync();

        _clock.UtcNow = MondayNight;
        await MatchAsync(recent, await AdAsync("Nyligen mejlad"));
        await MatchAsync(await SeekerAsync(DigestCadence.Daily), await AdAsync("Aldrig mejlad"));

        (await RunAsync()).ShouldBe(2);

        _sent.Skip(1).Select(sent => Titles(sent.Mail.Matches).Single()).ShouldBe(["Aldrig mejlad", "Nyligen mejlad"]);
    }

    [Fact]
    public async Task RunAsync_WhenTheRunBudgetIsSpent_StopsAndLeavesTheRestPending()
    {
        for (var i = 0; i < 4; i++)
            await MatchAsync(await SeekerAsync(), await AdAsync());
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _clock.UtcNow += TimeSpan.FromSeconds(15);
                return Task.CompletedTask;
            });

        (await RunAsync()).ShouldBe(2, "two sends of 15 seconds spend the 25-second budget");

        (await _db.UserJobAdMatches.CountAsync(m => m.NotificationStatus == NotificationStatus.Pending, Ct)).ShouldBe(2);
    }

    // ---------- each section's own gate ----------

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RunAsync_OneSourceOn_SendsThatSectionAlone(bool matching, bool follow)
    {
        var userId = await SeekerAsync(matching: matching, follow: follow);
        var match = await MatchAsync(userId, await AdAsync("Match"));
        var hit = await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        (mail.Matches is not null).ShouldBe(matching);
        (mail.FollowedCompanies is not null).ShouldBe(follow);
        (await StatusAsync(match)).ShouldBe(matching ? NotificationStatus.Sent : NotificationStatus.Pending);
        (await StatusAsync(hit)).ShouldBe(follow ? FollowedCompanyAdHitStatus.Sent : FollowedCompanyAdHitStatus.Pending);
    }

    [Theory]
    [InlineData("never opted in")]
    [InlineData("matching withdrawn")]
    [InlineData("strong matches never on")]
    [InlineData("strong matches off")]
    public async Task RunAsync_AClosedMatchGate_SendsNothingAndLeavesTheRowPending(string why)
    {
        var userId = await SeekerAsync(matching: why != "never opted in", strong: why != "strong matches never on");
        var row = await MatchAsync(userId, await AdAsync());
        await ChangeSeekerAsync(userId, seeker =>
        {
            if (why == "matching withdrawn") seeker.UpdateNotificationConsent(enabled: false, _clock);
            if (why == "strong matches off") seeker.SetMail(MailChoice.StrongMatchInReport, on: false, _clock);
        });

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        (await StatusAsync(row)).ShouldBe(NotificationStatus.Pending);
    }

    // #1665: neither grade waits for the other, and the one that is off is not claimed.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_OneGradeOff_TheOtherIsStillListed_AndTheOffOneWaits(bool strongOn)
    {
        var userId = await SeekerAsync(strong: strongOn, good: !strongOn);
        var strong = await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);

        (await RunAsync()).ShouldBe(1);

        var matches = _sent.ShouldHaveSingleItem().Mail.Matches.ShouldNotBeNull();
        (matches.Strong is not null).ShouldBe(strongOn);
        (matches.Good is not null).ShouldBe(!strongOn);
        (await StatusAsync(strong)).ShouldBe(strongOn ? NotificationStatus.Sent : NotificationStatus.Pending);
        (await StatusAsync(good)).ShouldBe(strongOn ? NotificationStatus.Pending : NotificationStatus.Sent);
    }

    // #1665: with every mail off no section is read, the follow section's CV profile included, and a new yes reaches back
    // over nothing.
    [Fact]
    public async Task RunAsync_EveryMailTurnedOff_SendsNoSection_AndBuildsNoProfile_AndOnAgainMailsNothingFromBefore()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true, good: true);
        var strong = await MatchAsync(userId, await AdAsync("Stark"), age: TimeSpan.FromHours(3));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good, TimeSpan.FromHours(4));
        var ad = await AdAsync("Följd");
        var hit = await HitAsync(userId, ad, await WatchAsync(userId, OnlyMatched), TimeSpan.FromHours(5));
        Profile(assessable: true, ad);
        await ChangeSeekerAsync(userId, seeker => seeker.TurnMailOff(
            Enum.GetValues<MailChoice>(), new MutableClock(_clock.UtcNow - TimeSpan.FromHours(2))));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        await _profiles.DidNotReceive().BuildFullForUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        await ChangeSeekerAsync(userId, seeker => seeker.TurnMailOn(
                Enum.GetValues<MailChoice>(), grantsWatch: false, new MutableClock(_clock.UtcNow - TimeSpan.FromHours(1)))
            .IsSuccess.ShouldBeTrue());
        (await RunAsync()).ShouldBe(0);

        (await StatusAsync(strong)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // The profile is built from the CV, and an answer that holds every ad back leaves no row that says so.
    [Fact]
    public async Task RunAsync_EveryFollowedAdHeldBack_IsGradedOnceANight_AndAgainWhenANewerHitArrives()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var watch = await WatchAsync(userId, OnlyMatched);
        await HitAsync(userId, await AdAsync("Utanför yrket"), watch, age: TimeSpan.FromHours(2));
        Profile(assessable: true);

        for (var minute = 0; minute < 3; minute++)
        {
            (await RunAsync()).ShouldBe(0);
            _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        }

        await _profiles.Received(1).BuildFullForUserIdAsync(userId, Arg.Any<CancellationToken>());

        var matching = await AdAsync("I yrket");
        await HitAsync(userId, matching, watch, age: TimeSpan.FromMinutes(1));
        Profile(assessable: true, matching);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent.ShouldHaveSingleItem().Mail.FollowedCompanies).ShouldBe(["I yrket"]);
    }

    [Fact]
    public async Task RunAsync_EveryFollowedAdHeldBackLastNight_IsGradedAgainTonight()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var ad = await AdAsync("Ny i profilen");
        await HitAsync(userId, ad, await WatchAsync(userId, OnlyMatched), age: TimeSpan.FromHours(2));
        Profile(assessable: true);
        (await RunAsync()).ShouldBe(0);

        Profile(assessable: true, ad);
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        (await RunAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_ASectionClosedBeforeTheClaim_IsLeftOut_AndItsRowsStayPending()
    {
        var userId = await SeekerAsync(follow: true);
        var match = await MatchAsync(userId, await AdAsync("Match"));
        var ad = await AdAsync("Följd");
        var hit = await HitAsync(userId, ad, await WatchAsync(userId, OnlyMatched));
        Profile(assessable: true, ad);

        // The recipient turns the Strong matches off while the job is grading, after it has read the match rows.
        _search.When(search => search.FilterToMatchingAsync(
                Arg.Any<FullCandidateMatchProfile>(), Arg.Any<IReadOnlyCollection<JobAdId>>(), Arg.Any<CancellationToken>()))
            .Do(_ => SetMailAsync(userId, MailChoice.StrongMatchInReport, on: false, TimeSpan.Zero).GetAwaiter().GetResult());

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        mail.Matches.ShouldBeNull();
        Titles(mail.FollowedCompanies).ShouldBe(["Följd"]);
        (await StatusAsync(match)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Fact]
    public async Task RunAsync_ASectionClosedAfterTheClaim_IsLeftOut_AndItsRowsAreNeverMailed()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var sharedAd = await AdAsync("I båda");
        var match = await MatchAsync(userId, sharedAd);
        var hit = await HitAsync(userId, sharedAd, await WatchAsync(userId));
        AfterTheClaimOf(userId, seeker => seeker.SetMail(MailChoice.StrongMatchInReport, on: false, _clock));

        (await RunAsync()).ShouldBe(1);

        var mail = _sent.ShouldHaveSingleItem().Mail;
        mail.Matches.ShouldBeNull();
        Titles(mail.FollowedCompanies).ShouldBe(["I båda"], "the ad moves to the section that is still open");
        (await StatusAsync(match)).ShouldBe(NotificationStatus.Queued);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Fact]
    public async Task RunAsync_EveryMailTurnedOffAfterTheClaim_SendsNothing_NowOrWhenTheyAreOnAgain()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true, good: true);
        var strong = await MatchAsync(userId, await AdAsync("Stark"));
        var good = await MatchAsync(userId, await AdAsync("Bra"), NotifiableMatchGrade.Good);
        var hit = await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        AfterTheClaimOf(userId, seeker => seeker.TurnMailOff(Enum.GetValues<MailChoice>(), _clock));

        (await RunAsync()).ShouldBe(0);

        _accounts.GetEmailAsync(userId, Arg.Any<CancellationToken>()).Returns(ToEmail);
        await ChangeSeekerAsync(userId, seeker =>
            seeker.TurnMailOn(Enum.GetValues<MailChoice>(), grantsWatch: false, _clock).IsSuccess.ShouldBeTrue());
        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
        _sent.ShouldBeEmpty();
        (await StatusAsync(strong)).ShouldBe(NotificationStatus.Queued);
        (await StatusAsync(good)).ShouldBe(NotificationStatus.Queued);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Queued);
    }

    // #1665: only what is found after the yes, and the instant itself is not after it.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task RunAsync_AFollowedAdFoundAroundTheConsent_IsMailedOnlyWhenFoundAfterIt(int secondsAfter, bool mailed)
    {
        var consentAge = TimeSpan.FromHours(2);
        var userId = await SeekerAsync(DigestCadence.Daily, matching: false, follow: true, followAge: consentAge);
        var hit = await HitAsync(
            userId, await AdAsync("Följd"), await WatchAsync(userId), age: consentAge - TimeSpan.FromSeconds(secondsAfter));

        (await RunAsync()).ShouldBe(mailed ? 1 : 0);

        (await StatusAsync(hit)).ShouldBe(mailed ? FollowedCompanyAdHitStatus.Sent : FollowedCompanyAdHitStatus.Pending);
    }

    // The new yes starts from itself, and what is counted is counted from there.
    [Fact]
    public async Task RunAsync_FollowedCompaniesOffAndOnAgain_MailsNothingFoundBeforeTheNewConsent()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, matching: false, follow: true);
        var watch = await WatchAsync(userId);
        await HitAsync(userId, await AdAsync("Under första samtycket"), watch, age: TimeSpan.FromDays(6));
        await SetMailAsync(userId, MailChoice.FollowedCompany, on: false, TimeSpan.FromDays(5));
        await HitAsync(userId, await AdAsync("Medan det var återkallat"), watch, age: TimeSpan.FromDays(3));
        (await RunAsync()).ShouldBe(0);

        await SetMailAsync(userId, MailChoice.FollowedCompany, on: true, TimeSpan.FromDays(2));
        (await RunAsync()).ShouldBe(0);

        await HitAsync(userId, await AdAsync("Efter det nya"), watch, age: TimeSpan.FromDays(1));
        await RunAsync();
        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Efter det nya"]);
        section!.Count.Total.ShouldBe(1);
    }

    // The rows were read and claimed under a consent that has ended, so a new one does not send them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheFollowConsentIsWithdrawnAfterTheClaim_NothingIsMailed_AlsoWhenGivenAgain(bool givenAgain)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, matching: false, follow: true);
        var hit = await HitAsync(userId, await AdAsync("Följd"), await WatchAsync(userId));
        AfterTheClaimOf(userId, seeker => TurnOff(seeker, MailChoice.FollowedCompany, givenAgain));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Queued);
    }

    /// <summary>The address is read between the claim and the last gate read, so a change made there is one in that gap.</summary>
    private void AfterTheClaimOf(Guid userId, Action<JobSeeker> change) =>
        _accounts.GetEmailAsync(userId, Arg.Any<CancellationToken>()).Returns(async Task<string?> (_) =>
        {
            await ChangeSeekerAsync(userId, change);
            return ToEmail;
        });

    // ---------- failures and reruns ----------

    [Fact]
    public async Task RunAsync_ASendFails_EndsTheRun_AndTheClaimedRowsAreNeverMailedAgain()
    {
        for (var i = 0; i < 2; i++)
            await MatchAsync(await SeekerAsync(DigestCadence.Daily), await AdAsync());
        var attempts = 0;
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++attempts == 1 ? Task.FromException(new InvalidOperationException("provider down")) : Task.CompletedTask);

        (await RunAsync()).ShouldBe(0);

        attempts.ShouldBe(1, "the first failure ends the run");
        var statuses = await _db.UserJobAdMatches.AsNoTracking().Select(m => m.NotificationStatus).ToListAsync(Ct);
        statuses.ShouldBe([NotificationStatus.Queued, NotificationStatus.Pending], ignoreOrder: true);

        (await RunAsync()).ShouldBe(1);
        (await RunAsync()).ShouldBe(0);
        attempts.ShouldBe(2);
        statuses = await _db.UserJobAdMatches.AsNoTracking().Select(m => m.NotificationStatus).ToListAsync(Ct);
        statuses.ShouldBe([NotificationStatus.Queued, NotificationStatus.Sent], ignoreOrder: true);
    }

    [Fact]
    public async Task RunAsync_RunAgainAfterASend_SendsNothingMore()
    {
        await MatchAsync(await SeekerAsync(DigestCadence.Daily), await AdAsync());

        (await RunAsync()).ShouldBe(1);
        _clock.UtcNow += TimeSpan.FromMinutes(1);
        (await RunAsync()).ShouldBe(0);
        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);

        _sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunAsync_NoAccountEmail_SendsNothing_AndLeavesTheRowQueued()
    {
        var userId = await SeekerAsync();
        var row = await MatchAsync(userId, await AdAsync());
        _accounts.GetEmailAsync(userId, Arg.Any<CancellationToken>()).Returns((string?)null);

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
        (await StatusAsync(row)).ShouldBe(NotificationStatus.Queued);
    }

    [Fact]
    public async Task RunAsync_OneRecipientThrows_TheOthersAreStillMailed()
    {
        var failing = await SeekerAsync();
        await MatchAsync(failing, await AdAsync());
        await MatchAsync(await SeekerAsync(), await AdAsync("Den andra"));
        _accounts.GetEmailAsync(failing, Arg.Any<CancellationToken>())
            .Returns<Task<string?>>(_ => throw new InvalidOperationException("boom"));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Den andra"]);
    }

    // ---------- which ads ----------

    [Theory]
    [InlineData("archived")]
    [InlineData("erased")]
    [InlineData("past its last day")]
    public async Task RunAsync_AnAdThatHasEnded_IsNeitherListedNorCountedNorClaimed(string how)
    {
        var userId = await SeekerAsync(follow: true);
        var watchId = await WatchAsync(userId);
        var expiresAt = how == "past its last day" ? _clock.UtcNow.AddMinutes(-31) : (DateTimeOffset?)null;
        var endedMatchAd = await AdAsync("Slut match", expiresAt: expiresAt);
        var endedFollowAd = await AdAsync("Slut följd", expiresAt: expiresAt);
        var endedMatch = await MatchAsync(userId, endedMatchAd);
        var endedHit = await HitAsync(userId, endedFollowAd, watchId);
        await MatchAsync(userId, await AdAsync("Kvar match"));
        await HitAsync(userId, await AdAsync("Kvar följd"), watchId);
        foreach (var id in new[] { endedMatchAd, endedFollowAd })
        {
            var ad = await _db.JobAds.SingleAsync(a => a.Id == id, Ct);
            if (how == "archived") ad.Archive(_clock).IsSuccess.ShouldBeTrue();
            if (how == "erased") ad.Erase(_clock).IsSuccess.ShouldBeTrue();
        }

        await _db.SaveChangesAsync(Ct);

        await RunAsync();

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["Kvar match"]);
        mail.Matches!.Total.ShouldBe(1);
        Titles(mail.FollowedCompanies).ShouldBe(["Kvar följd"]);
        mail.FollowedCompanies!.Count.Total.ShouldBe(1);
        (await StatusAsync(endedMatch)).ShouldBe(NotificationStatus.Pending);
        (await StatusAsync(endedHit)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_ARowOlderThanFourteenDays_IsNotMailed()
    {
        var userId = await SeekerAsync(follow: true);
        var old = PeriodicReportJob.MaxRowAge + TimeSpan.FromSeconds(1);
        await MatchAsync(userId, await AdAsync("Gammal match"), age: old);
        await HitAsync(userId, await AdAsync("Gammal följd"), await WatchAsync(userId), age: old);

        (await RunAsync()).ShouldBe(0);

        await MatchAsync(userId, await AdAsync("Precis i tid"), age: PeriodicReportJob.MaxRowAge);
        (await RunAsync()).ShouldBe(1);
        Titles(_sent.ShouldHaveSingleItem().Mail.Matches).ShouldBe(["Precis i tid"]);
        _sent[0].Mail.FollowedCompanies.ShouldBeNull();
    }

    [Fact]
    public async Task RunAsync_AnAdInBothSections_IsListedOnce_AndBothRowsAreSent()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var watchId = await WatchAsync(userId);
        var shared = await AdAsync("I båda");
        var match = await MatchAsync(userId, shared);
        var sharedHit = await HitAsync(userId, shared, watchId);
        await HitAsync(userId, await AdAsync("Bara följd"), watchId);

        await RunAsync();

        var mail = _sent.ShouldHaveSingleItem().Mail;
        Titles(mail.Matches).ShouldBe(["I båda"]);
        Titles(mail.FollowedCompanies).ShouldBe(["Bara följd"]);
        mail.FollowedCompanies!.Count.Total.ShouldBe(1);
        (await StatusAsync(match)).ShouldBe(NotificationStatus.Sent);
        (await StatusAsync(sharedHit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Theory]
    [InlineData(nameof(NotifiableMatchGrade.Good))]
    [InlineData(nameof(NotifiableMatchGrade.Strong))]
    [InlineData(nameof(NotifiableMatchGrade.Top))]
    public async Task RunAsync_AnAdAlreadyMailedAsAMatch_IsNotMailedAgainAsAFollowedCompanysAd(string grade)
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var ad = await AdAsync("Redan mejlad");
        var match = await MatchAsync(userId, ad, Enum.Parse<NotifiableMatchGrade>(grade));
        match.MarkQueued().IsSuccess.ShouldBeTrue();
        match.MarkSent(new MutableClock(_clock.UtcNow.AddDays(-1))).IsSuccess.ShouldBeTrue();
        await _db.SaveChangesAsync(Ct);
        await HitAsync(userId, ad, await WatchAsync(userId));

        (await RunAsync()).ShouldBe(0);

        _sent.ShouldBeEmpty();
    }

    // ADR 0211, point 8: the row says that the report was sent, not whether the mail named the ad or only counted it.
    [Fact]
    public async Task RunAsync_AnAdThatAFollowedCompanysListOnlyCounted_IsNotMailedLaterAsAMatch()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        var watch = await WatchAsync(userId);
        for (var i = 0; i < PeriodicReportEmail.MaxItemsPerList; i++)
            await HitAsync(userId, await AdAsync($"Listad {i}"), watch);
        var countedOnly = await AdAsync("Bara räknad");
        var hit = await HitAsync(userId, countedOnly, watch);

        (await RunAsync()).ShouldBe(1);
        var first = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies.ShouldNotBeNull();
        first.Count.Total.ShouldBe(PeriodicReportEmail.MaxItemsPerList + 1);
        Titles(first).ShouldNotContain("Bara räknad");
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);

        _clock.UtcNow = MondayNight.AddDays(7);
        await ChangeSeekerAsync(userId, seeker => seeker.TurnMailOn(
                [MailChoice.StrongMatchInReport], grantsWatch: true, new MutableClock(_clock.UtcNow - TimeSpan.FromHours(1)))
            .Value.ShouldBeTrue());
        var match = await MatchAsync(userId, countedOnly);
        await MatchAsync(userId, await AdAsync("Ny"));

        (await RunAsync()).ShouldBe(1);

        Titles(_sent[^1].Mail.Matches).ShouldBe(["Ny"]);
        (await StatusAsync(match)).ShouldBe(NotificationStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_AHitTheUserHasOpenedOrPassed_IsNotMailed()
    {
        var userId = await SeekerAsync(follow: true);
        var watchId = await WatchAsync(userId);
        await HitAsync(userId, await AdAsync("Före vattenmärket"), watchId, age: TimeSpan.FromHours(3));
        var opened = await HitAsync(userId, await AdAsync("Öppnad"), watchId);
        opened.MarkSeen(_clock).IsSuccess.ShouldBeTrue();
        await ChangeSeekerAsync(userId, seeker => seeker.SetLastSeenFollowedAds(_clock.UtcNow.AddHours(-2), _clock));
        await HitAsync(userId, await AdAsync("Ny"), watchId);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Ny"]);
        section!.Count.Total.ShouldBe(1);
    }

    // ---------- the followed companies' watches and filters ----------

    [Fact]
    public async Task RunAsync_AnAdThroughTwoWatches_IsOneAd_AndBothRowsAreSent()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        var ad = await AdAsync("Samma annons");
        var first = await HitAsync(userId, ad, await WatchAsync(userId));
        var second = await HitAsync(userId, ad, await WatchAsync(userId));
        await HitAsync(userId, await AdAsync("Samma annons"), await WatchAsync(userId));

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Samma annons", "Samma annons"], "two ads that share a title are still two ads");
        section!.Count.Total.ShouldBe(2);
        (await StatusAsync(first)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await StatusAsync(second)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Fact]
    public async Task RunAsync_OnlyMatchedWatch_ListsTheMatchingAd_AndLeavesTheOtherPending()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        var watchId = await WatchAsync(userId, OnlyMatched);
        var matching = await AdAsync("Passar");
        var hit = await HitAsync(userId, matching, watchId);
        var gradedOut = await HitAsync(userId, await AdAsync("Passar inte"), watchId);
        Profile(assessable: true, matching);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Passar"]);
        section!.FilterSummary.ShouldBe(new FollowedCompanyFilterSummary(OnlyMatchedActive: true, LocationFilterActive: false));
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await StatusAsync(gradedOut)).ShouldBe(FollowedCompanyAdHitStatus.Pending, "the profile may change");
    }

    [Fact]
    public async Task RunAsync_AnAdThatPassesOneWatchAndFailsAnother_IsListed_AndNeverComesBack()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, matching: false, follow: true);
        var ad = await AdAsync("Via två");
        var gradedWatch = await WatchAsync(userId, OnlyMatched);
        var failing = await HitAsync(userId, ad, gradedWatch);
        await HitAsync(userId, ad, await WatchAsync(userId));
        Profile(assessable: true);

        await RunAsync();
        (await StatusAsync(failing)).ShouldBe(FollowedCompanyAdHitStatus.Sent);

        // The profile changes so that the ad now matches: the reader has already been told about it.
        Profile(assessable: true, ad);
        _clock.UtcNow = MondayNight.AddDays(1);
        (await RunAsync()).ShouldBe(0);
        _sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RunAsync_OnlyMatchedWatchWithoutAStatedOccupation_ListsEverything_AndDisclosesNoFilter()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        await HitAsync(userId, await AdAsync("Roll"), await WatchAsync(userId, OnlyMatched));
        Profile(assessable: false);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Roll"]);
        section!.FilterSummary.ShouldBeNull("a filter that does nothing holds no ad back");
        await _search.DidNotReceiveWithAnyArgs().FilterToMatchingAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task RunAsync_NoFilter_BuildsNoProfile_AndDisclosesNothing()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        await HitAsync(userId, await AdAsync(), await WatchAsync(userId));

        await RunAsync();

        _sent.ShouldHaveSingleItem().Mail.FollowedCompanies!.FilterSummary.ShouldBeNull();
        await _profiles.DidNotReceiveWithAnyArgs().BuildFullForUserIdAsync(default, Ct);
    }

    // The disclosure is about every followed company, so a filter that held back all of its ads is still disclosed.
    [Theory]
    [InlineData("municipality")]
    [InlineData("county")]
    [InlineData("only matched, all graded out")]
    [InlineData("only matched, no ad")]
    public async Task RunAsync_AFilterOnAWatchThatContributesNothing_IsStillDisclosed(string filter)
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        var spec = filter switch
        {
            "municipality" => WatchFilterSpec.Create(["kommun_a"], [], onlyMatched: false).Value,
            "county" => WatchFilterSpec.Create([], ["lan_skane"], onlyMatched: false).Value,
            _ => OnlyMatched,
        };
        var filtered = await WatchAsync(userId, spec);
        if (filter == "only matched, all graded out")
            await HitAsync(userId, await AdAsync("Bortgraderad"), filtered);
        await HitAsync(userId, await AdAsync("Ofiltrerad"), await WatchAsync(userId));
        Profile(assessable: true);

        await RunAsync();

        var section = _sent.ShouldHaveSingleItem().Mail.FollowedCompanies;
        Titles(section).ShouldBe(["Ofiltrerad"]);
        var onlyMatched = filter.StartsWith("only", StringComparison.Ordinal);
        section!.FilterSummary.ShouldBe(new FollowedCompanyFilterSummary(onlyMatched, !onlyMatched));
    }

    [Fact]
    public async Task RunAsync_AnUnfollowedCompanysAd_IsNotMailed_AndAFollowedOnesIs()
    {
        var userId = await SeekerAsync(matching: false, follow: true);
        var gone = await WatchAsync(userId);
        var hit = await HitAsync(userId, await AdAsync("Slutat följa"), gone);
        await HitAsync(userId, await AdAsync("Följer"), await WatchAsync(userId));
        (await _db.CompanyWatches.SingleAsync(w => w.Id == gone, Ct)).SoftDelete(_clock);
        await _db.SaveChangesAsync(Ct);

        await RunAsync();

        Titles(_sent.ShouldHaveSingleItem().Mail.FollowedCompanies).ShouldBe(["Följer"]);
        (await StatusAsync(hit)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // ---------- the log ----------

    [Fact]
    public async Task RunAsync_LogsCountsAndUserIdsOnly()
    {
        var userId = await SeekerAsync(DigestCadence.Daily, follow: true);
        var ad = await AdAsync("Hemlig titel", "Hemligt bolag");
        await MatchAsync(userId, ad);
        await HitAsync(userId, await AdAsync("Hemlig titel", "Hemligt bolag"), await WatchAsync(userId));
        await RunAsync();

        _clock.UtcNow = MondayNight.AddDays(1);
        await MatchAsync(userId, ad = await AdAsync("Hemlig titel", "Hemligt bolag"));
        _sender.SendPeriodicReportEmailAsync(Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("provider down")));
        await RunAsync();

        var adIds = await _db.JobAds.Select(a => a.Id).ToListAsync(Ct);
        var orgNrs = (await _db.CompanyWatches.ToListAsync(Ct)).Select(w => w.OrganizationNumber!.Value);
        var forbidden = new[] { "Hemlig", ToEmail }.Concat(adIds.Select(id => id.Value.ToString())).Concat(orgNrs).ToList();

        _logger.Records.ShouldContain(record => record.Message.Contains(userId.ToString(), StringComparison.Ordinal));
        foreach (var record in _logger.Records)
        {
            foreach (var value in forbidden)
                record.Message.ShouldNotContain(value);
        }
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }
}
