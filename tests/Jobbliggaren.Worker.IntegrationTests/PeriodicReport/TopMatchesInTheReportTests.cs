using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Notifications;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211) — the Top matches in the report, on real Postgres, with the Toppmatch mail sent by its own dispatcher.
/// The report lists what that mail has sent, once, claims what no mail has named and that mail will not take, and no row
/// is sent by both, whichever of the two comes first.
/// </summary>
[Collection("Worker")]
public sealed class TopMatchesInTheReportTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task WithBothOn_TheReportListsWhatIsMailed_ClaimsWhatIsTooOldForTheMail_AndLeavesTheRestToIt()
    {
        var (userId, email) = await SeekerAsync();
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-3));
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-5));
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddHours(-4));
        await DispatchAsync(Now.AddHours(-3));
        await MatchAsync(userId, "Efter mejlet", NotifiableMatchGrade.Top, Now.AddHours(-1));
        var before = await RowsAsync(userId);
        before["Mejlad direkt"].Status.ShouldBe(NotificationStatus.Sent);
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        Titles(matches.Top).ShouldBe(["Mejlad direkt", "För gammal för direktmejl"]);
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Top!.Count.ShouldBe(new PeriodicReportCount(3, 3), "the one left to the Toppmatch mail is only counted");
        matches.Others.ShouldBeNull();
        var after = await RowsAsync(userId);
        after["Mejlad direkt"].ShouldBe(before["Mejlad direkt"] with { ReportedAt = Now }, "the send keeps its own time");
        after["Efter mejlet"].ShouldBe(before["Efter mejlet"], "it is younger than 24 hours, so it is the Toppmatch mail's");
        after["För gammal för direktmejl"].ShouldBe(new Row(NotificationStatus.Sent, Now, ReportedAt: Now));

        await DispatchAsync(Now.AddMinutes(5));
        var nextWeek = PeriodicReportRig.MondayNightAfter(Now);
        (await PeriodicReportRig.RunAsync(fixture, sender, nextWeek, Ct)).ShouldBe(1);
        Titles(PeriodicReportRig.ReportsTo(sender, email)[^1].Matches.ShouldNotBeNull().Top).ShouldBe(["Efter mejlet"]);
    }

    // Every mail is on but this one.
    [Fact]
    public async Task WithTheChoiceOff_NothingIsListedOrClaimed_AndTheNumberStays()
    {
        var (userId, email) = await SeekerAsync(topInTheReport: false);
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-3));
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-5));
        await DispatchAsync(Now.AddHours(-4));
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddHours(-1));
        var before = await RowsAsync(userId);
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        matches.Top.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 2, Limit: 2));
        var after = await RowsAsync(userId);
        foreach (var title in new[] { "För gammal för direktmejl", "Mejlad direkt" })
            after[title].ShouldBe(before[title]);
    }

    // Klas 2026-12-26: the report comes although it holds only what has been mailed right away. Once, and never on what was
    // mailed before the choice was made.
    [Theory]
    [InlineData(-4, 0)]
    [InlineData(-6, 1)]
    public async Task WithNothingButAMailedTopMatch_ThereIsOneReport_IfItWasMailedAfterTheChoice(int chosenAtHour, int reports)
    {
        var (userId, email) = await SeekerAsync(topInTheReport: false, cadence: DigestCadence.Daily);
        await ChangeAsync(userId, Now.AddHours(chosenAtHour),
            (seeker, clock) => seeker.SetMail(MailChoice.TopMatchInReport, on: true, clock));
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-6));
        await DispatchAsync(Now.AddHours(-5));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(reports);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(10), Ct)).ShouldBe(0);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddDays(1), Ct)).ShouldBe(0);

        PeriodicReportRig.ReportsTo(sender, email).Count.ShouldBe(reports);
        (await RowsAsync(userId))["Mejlad direkt"].ShouldBe(
            new Row(NotificationStatus.Sent, Now.AddHours(-5), reports == 1 ? Now : null));
    }

    // The report has read its rows when the Toppmatch mail sends one more, at a time no later than the report's own.
    [Fact]
    public async Task ATopMatchMailedWhileTheReportIsHandedOver_IsInTheNextReport()
    {
        var (userId, email) = await SeekerAsync(cadence: DigestCadence.Daily);
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-2));
        var sender = Substitute.For<IEmailSender>();
        var handedOver = 0;
        sender.SendPeriodicReportEmailAsync(email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(async Task (_) =>
            {
                if (++handedOver > 1)
                    return;
                await MatchAsync(userId, "Under överlämningen", NotifiableMatchGrade.Top, Now.AddMinutes(-1));
                await DispatchAsync(Now);
            });

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddDays(1), Ct)).ShouldBe(1);

        PeriodicReportRig.ReportsTo(sender, email).Select(mail => Titles(mail.Matches!.Top).Single())
            .ShouldBe(["För gammal för direktmejl", "Under överlämningen"]);
    }

    // The recipient withdraws the matching consent when the rows are read and not yet claimed, and their matches are deleted
    // with it. The gate read before the claim leaves them out.
    [Fact]
    public async Task WhenTheMatchesAreWithdrawnBeforeTheClaim_NoReportHasThem()
    {
        var (userId, email) = await SeekerAsync(cadence: DigestCadence.Daily);
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-6));
        await DispatchAsync(Now.AddHours(-5));
        await FollowedAdAsync(userId, "Följd");
        var sender = Substitute.For<IEmailSender>();

        await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct, real => new BeforeTheProfile(real, async () =>
        {
            await ChangeAsync(userId, Now, (seeker, clock) => seeker.UpdateNotificationConsent(enabled: false, clock));
            await SaveAsync(db => db.UserJobAdMatches.Where(match => match.UserId == userId).ExecuteDeleteAsync(Ct));
        }));
        await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(1), Ct);

        PeriodicReportRig.ReportsTo(sender, email).ShouldAllBe(mail => mail.Matches == null);
        (await RowsAsync(userId)).ShouldBeEmpty();
    }

    // Withdrawn while the mail is handed over: the rows of both kinds are gone when the send is saved.
    [Fact]
    public async Task WhenTheMatchesAreWithdrawnDuringTheHandOver_TheReportHasGone_AndTheRunEndsWell()
    {
        var (userId, email) = await SeekerAsync(cadence: DigestCadence.Daily);
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-2));
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-6));
        await DispatchAsync(Now.AddHours(-5));
        var sender = Substitute.For<IEmailSender>();
        sender.SendPeriodicReportEmailAsync(email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(async Task (_) =>
            {
                await ChangeAsync(userId, Now, (seeker, clock) => seeker.UpdateNotificationConsent(enabled: false, clock));
                await SaveAsync(db => db.UserJobAdMatches.Where(match => match.UserId == userId).ExecuteDeleteAsync(Ct));
            });

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(1), Ct)).ShouldBe(0);

        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches!.Top)
            .ShouldBe(["Mejlad direkt", "För gammal för direktmejl"]);
        (await RowsAsync(userId)).ShouldBeEmpty();
    }

    // Klas 2026-12-26: the report without the mails sent right away.
    [Fact]
    public async Task WithTheToppmatchMailOff_ASingleNewTopMatchIsAReport_AndNeitherMailTakesItAgain()
    {
        var (userId, email) = await SeekerAsync(toppmatchMail: false, cadence: DigestCadence.Daily);
        await MatchAsync(userId, "Topp", NotifiableMatchGrade.Top, Now.AddHours(-1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches!.Top).ShouldBe(["Topp"]);

        await ChangeAsync(userId, Now.AddMinutes(1), (seeker, clock) => seeker.SetMail(MailChoice.TopMatch, on: true, clock));
        await DispatchAsync(Now.AddMinutes(2), mails: 0);
        await MatchAsync(userId, "Nästa dag", NotifiableMatchGrade.Good, Now.AddHours(23));
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddDays(1), Ct)).ShouldBe(1);
        PeriodicReportRig.ReportsTo(sender, email)[^1].Matches.ShouldNotBeNull().Top
            .ShouldBeNull("the report sent it, the Toppmatch mail did not");
    }

    // ADR 0217: the Toppmatch mail never takes a match stored before it was turned on, so the report does not leave that one
    // to it, however new it is. Both sides of the bound, and both mails, over the same jsonb stamp.
    [Fact]
    public async Task WithTheToppmatchMailTurnedOnLate_TheReportTakesWhatCameBefore_AndTheMailWhatCameAfter()
    {
        var (userId, email) = await SeekerAsync(toppmatchMail: false);
        var turnedOn = Now.AddHours(-3);
        await ChangeAsync(userId, turnedOn, (seeker, clock) => seeker.SetMail(MailChoice.TopMatch, on: true, clock));
        await MatchAsync(userId, "Före", NotifiableMatchGrade.Top, turnedOn.AddSeconds(-1));
        await MatchAsync(userId, "Samtidigt", NotifiableMatchGrade.Top, turnedOn);
        await MatchAsync(userId, "Efter", NotifiableMatchGrade.Top, turnedOn.AddSeconds(1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        await DispatchAsync(Now.AddMinutes(1), mails: 1, sender);

        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches!.Top).ShouldBe(["Samtidigt", "Före"]);
        var rows = await RowsAsync(userId);
        rows["Före"].ShouldBe(new Row(NotificationStatus.Sent, Now, ReportedAt: Now));
        rows["Samtidigt"].ShouldBe(new Row(NotificationStatus.Sent, Now, ReportedAt: Now));
        rows["Efter"].ShouldBe(new Row(NotificationStatus.Sent, Now.AddMinutes(1), ReportedAt: null));
    }

    // A report with Top matches alone is a report: it holds back a second one the same night, and not the Toppmatch mail.
    [Fact]
    public async Task AReportWithOnlyTopMatches_HoldsBackASecondOneThatNight_AndNotTheToppmatchMail()
    {
        var (userId, email) = await SeekerAsync();
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-2));
        var sender = Substitute.For<IEmailSender>();
        // Finer than Postgres keeps: the two times of the report's own send are still equal when they are read back.
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddTicks(1_234_567), Ct)).ShouldBe(1);
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddMinutes(1));
        await MatchAsync(userId, "Ny topp", NotifiableMatchGrade.Top, Now.AddMinutes(1));

        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(10), Ct)).ShouldBe(0);
        await DispatchAsync(Now.AddMinutes(2));

        PeriodicReportRig.ReportsTo(sender, email).Count.ShouldBe(1);
        var rows = await RowsAsync(userId);
        rows["Ny topp"].ShouldBe(new Row(NotificationStatus.Sent, Now.AddMinutes(2), ReportedAt: null));
        rows["Bra"].Status.ShouldBe(NotificationStatus.Pending);
    }

    // ---------- both mails reach for the same row ----------

    // The dispatcher has read the row when its recipient turns that mail off and the report takes it. The dispatcher's own
    // claim then meets a row that is no longer Pending.
    [Fact]
    public async Task WhenTheReportClaimsARowTheDispatcherHasRead_OnlyTheReportMailsIt()
    {
        var (first, firstEmail) = await SeekerAsync();
        var (second, secondEmail) = await SeekerAsync();
        await MatchAsync(first, "Den förstas", NotifiableMatchGrade.Top, Now.AddHours(-2));
        await MatchAsync(second, "Den andras", NotifiableMatchGrade.Top, Now.AddHours(-1));
        var reports = Substitute.For<IEmailSender>();
        var toppmatchMails = Substitute.For<IEmailSender>();
        // The oldest is mailed first, so both rows are read when this runs.
        toppmatchMails.SendMatchNotificationEmailAsync(
                firstEmail, Arg.Any<MatchNotificationEmail>(), Arg.Any<CancellationToken>())
            .Returns(async Task (_) =>
            {
                await ChangeAsync(second, Now, (seeker, clock) => seeker.SetMail(MailChoice.TopMatch, on: false, clock));
                (await PeriodicReportRig.RunAsync(fixture, reports, Now, Ct)).ShouldBe(1);
            });

        await DispatchAsync(Now, mails: 1, toppmatchMails);

        Titles(PeriodicReportRig.ReportsTo(reports, secondEmail).ShouldHaveSingleItem().Matches!.Top).ShouldBe(["Den andras"]);
        await toppmatchMails.DidNotReceive().SendMatchNotificationEmailAsync(
            secondEmail, Arg.Any<MatchNotificationEmail>(), Arg.Any<CancellationToken>());
        (await RowsAsync(second))["Den andras"].ShouldBe(new Row(NotificationStatus.Sent, Now, ReportedAt: Now));
    }

    // The match passes 24 hours between the starts of the two runs. To the dispatcher, which started first, it is still new;
    // to the report it is too old for that mail. The dispatcher claims it when the report has read it. The report's claim
    // then fails whole, nothing is sent, and its next run lists the match as one already mailed.
    [Fact]
    public async Task WhenTheDispatcherClaimsARowTheReportHasRead_TheReportSendsNothing_AndItsNextRunReadsAgain()
    {
        var (userId, email) = await SeekerAsync();
        var dispatched = Now.AddMinutes(-1);
        await MatchAsync(userId, "Topp", NotifiableMatchGrade.Top,
            Now - TopMatchMailDispatcher.DirectMailWindow - TimeSpan.FromSeconds(30));
        await FollowedAdAsync(userId, "Följd");
        var reports = Substitute.For<IEmailSender>();

        // The followed ad is graded after the matches are read and before anything is claimed.
        (await PeriodicReportRig.RunAsync(fixture, reports, Now, Ct,
            real => new BeforeTheProfile(real, () => DispatchAsync(dispatched)))).ShouldBe(0);

        PeriodicReportRig.ReportsTo(reports, email).ShouldBeEmpty();
        (await RowsAsync(userId))["Topp"].ShouldBe(new Row(NotificationStatus.Sent, dispatched, ReportedAt: null));

        (await PeriodicReportRig.RunAsync(fixture, reports, Now.AddMinutes(1), Ct)).ShouldBe(1);
        var mail = PeriodicReportRig.ReportsTo(reports, email).ShouldHaveSingleItem();
        Titles(mail.Matches!.Top).ShouldBe(["Topp"]);
        mail.FollowedCompanies.ShouldNotBeNull().Items.Select(item => item.JobTitle).ShouldBe(["Följd"]);
        (await RowsAsync(userId))["Topp"].SentAt.ShouldBe(dispatched);
    }

    private sealed record Row(NotificationStatus Status, DateTimeOffset? SentAt, DateTimeOffset? ReportedAt);

    private static IEnumerable<string> Titles(MatchReportList? list) =>
        list.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    private async Task DispatchAsync(DateTimeOffset at, int mails = 1, IEmailSender? sender = null) =>
        (await new TopMatchMailDispatcher(
                fixture.Services.GetRequiredService<IServiceScopeFactory>(),
                sender ?? Substitute.For<IEmailSender>(),
                new FixedClock(at),
                NullLogger<TopMatchMailDispatcher>.Instance)
            .DispatchAsync(MailPacingRule.TopMatch, Ct)).ShouldBe(mails);

    private Task ChangeAsync(Guid userId, DateTimeOffset at, Action<JobSeeker, IDateTimeProvider> change) =>
        SaveAsync(async db => change(
            await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct), new FixedClock(at)));

    private async Task<(Guid UserId, string Email)> SeekerAsync(
        bool topInTheReport = true, bool toppmatchMail = true, DigestCadence cadence = DigestCadence.Weekly)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"report-top-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        // Before every choice and row a test seeds.
        var clock = new FixedClock(Now.AddDays(-31));
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.SetMail(MailChoice.FollowedCompany, on: true, clock);
        seeker.SetMail(MailChoice.StrongMatchInReport, on: true, clock);
        seeker.SetMail(MailChoice.GoodMatchInReport, on: true, clock);
        if (topInTheReport)
            seeker.SetMail(MailChoice.TopMatchInReport, on: true, clock);
        if (toppmatchMail)
            seeker.SetMail(MailChoice.TopMatch, on: true, clock);
        seeker.SetDigestCadence(cadence, clock).IsSuccess.ShouldBeTrue();
        var db = sp.GetRequiredService<AppDbContext>();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        return (user.Id, email);
    }

    private Task MatchAsync(Guid userId, string title, NotifiableMatchGrade grade, DateTimeOffset createdAt) =>
        SaveAsync(db =>
        {
            var externalId = $"ext-{Guid.NewGuid():N}";
            var ad = JobAd.Import(
                title: title,
                company: Company.Create("Acme AB").Value,
                description: "beskrivning",
                url: $"https://example.com/jobs/{externalId}",
                external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                rawPayload: $"{{\"id\":\"{externalId}\"}}",
                facets: TestFacets.FromPayload($"{{\"id\":\"{externalId}\"}}"),
                publishedAt: createdAt.AddHours(-1),
                expiresAt: Now.AddDays(60),
                clock: new FixedClock(createdAt), declaredContacts: [], applicationUrl: null,
                extractTerms: TestKeywordExtraction.None).Value;
            db.JobAds.Add(ad);
            db.UserJobAdMatches.Add(UserJobAdMatch.Create(userId, ad.Id, grade, [], new FixedClock(createdAt)).Value);
            return Task.CompletedTask;
        });

    // With a watch that lists matched ads only, the report builds the user's profile to grade the ad.
    private Task FollowedAdAsync(Guid userId, string title) =>
        SaveAsync(db =>
        {
            var clock = new FixedClock(Now.AddHours(-1));
            var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000)
                .ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            var externalId = $"ext-{Guid.NewGuid():N}";
            var payload =
                $"{{\"id\":\"{externalId}\",\"employer\":{{\"name\":\"Acme AB\",\"organization_number\":\"{orgNr}\"}}}}";
            var ad = JobAd.Import(
                title: title,
                company: Company.Create("Acme AB").Value,
                description: "beskrivning",
                url: $"https://example.com/jobs/{externalId}",
                external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                rawPayload: payload,
                facets: TestFacets.FromPayload(payload),
                publishedAt: Now.AddHours(-2),
                expiresAt: Now.AddDays(60),
                clock: clock, declaredContacts: [], applicationUrl: null,
                extractTerms: TestKeywordExtraction.None).Value;
            var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
            watch.SetFilter(WatchFilterSpec.Create(municipalities: null, regions: null, onlyMatched: true).Value)
                .IsSuccess.ShouldBeTrue();
            db.JobAds.Add(ad);
            db.CompanyWatches.Add(watch);
            db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(userId, ad.Id, watch.Id, clock).Value);
            return Task.CompletedTask;
        });

    private async Task<Dictionary<string, Row>> RowsAsync(Guid userId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                select new { ad.Title, match.NotificationStatus, match.SentAt, match.ReportedAt })
            .ToDictionaryAsync(row => row.Title, row => new Row(row.NotificationStatus, row.SentAt, row.ReportedAt), Ct);
    }

    private async Task SaveAsync(Func<AppDbContext, Task> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
    }

    private sealed class BeforeTheProfile(IMatchProfileBuilder inner, Func<Task> act)
        : IMatchProfileBuilder
    {
        public async ValueTask<FullCandidateMatchProfile> BuildFullForUserIdAsync(
            Guid userId, CancellationToken cancellationToken)
        {
            await act();
            return await inner.BuildFullForUserIdAsync(userId, cancellationToken);
        }

        public ValueTask<CandidateMatchProfile> BuildFromPreferencesAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFromPreferencesAsync(cancellationToken, includeRelated);

        public ValueTask<FullCandidateMatchProfile> BuildFullForSortAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFullForSortAsync(cancellationToken, includeRelated);

        public ValueTask<FullCandidateMatchProfile> BuildFullForVerdictAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFullForVerdictAsync(cancellationToken, includeRelated);

        public ValueTask<bool> GetPreferredRemoteForNotificationCountAsync(
            CancellationToken cancellationToken) =>
            inner.GetPreferredRemoteForNotificationCountAsync(cancellationToken);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
