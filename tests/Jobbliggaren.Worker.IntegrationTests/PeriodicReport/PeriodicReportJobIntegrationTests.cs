using System.Globalization;
using System.Security.Cryptography;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewFollowedCompanyAds;
using Jobbliggaren.Application.Matching.Jobs.EndedAdMatchRetention;
using Jobbliggaren.Application.Matching.Jobs.StrandedMatchReaper;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Jobbliggaren.Worker.Hosting;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// <see cref="PeriodicReportJob"/> against REAL Postgres: the gates over the jsonb preferences, the ad's lifecycle and
/// last day, the last report, and both claims, none of which EF InMemory translates. The seeded users have a real
/// Identity account, so <see cref="IUserAccountService.GetEmailAsync"/> finds the address.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class PeriodicReportJobIntegrationTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private readonly WorkerTestFixture _fixture = fixture;

    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(_fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // The Worker runs with ValidateOnBuild off (TD-103), so a missing registration would first show when Hangfire
    // resolves the wrapper. This is that resolution; the wrapper reads the real clock, so it sends only at night.
    [Fact]
    public async Task TheWorker_ResolvesFromTheWorkersRegistrations_AndRuns()
    {
        using var scope = _fixture.Services.CreateScope();
        var worker = scope.ServiceProvider.GetRequiredService<PeriodicReportWorker>();

        await Should.NotThrowAsync(() => worker.RunAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RunAsync_StrongMatchAndFollowedCompanysAd_AreOneMail_AndBothRowsAreSent()
    {
        var ct = TestContext.Current.CancellationToken;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
        var matched = await SeedActiveAdAsync("Backend-utvecklare", "Acme AB", ct);
        var followed = await SeedActiveAdAsync("Testledare", "Följd AB", ct);
        await SeedStrongPendingMatchAsync(userId, matched, ct);
        await SeedPendingFollowHitAsync(userId, followed, ct);
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct)).ShouldBe(1);

        var report = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem();
        report.Matches.ShouldNotBeNull().Strong.ShouldNotBeNull().Items.ShouldBe([new PeriodicReportAdItem("Backend-utvecklare", "Acme AB")]);
        report.FollowedCompanies.ShouldNotBeNull().Items.ShouldBe([new PeriodicReportAdItem("Testledare", "Följd AB")]);
        (await GetMatchAsync(userId, matched, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await GetHitAsync(userId, followed, ct)).NotificationStatus.ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // The scan writes both rows for an ad of a followed company that is also a Strong match. The reader gets it once.
    [Fact]
    public async Task RunAsync_AnAdInBothSources_IsListedAsAMatchOnly_AndNeitherRowComesBack()
    {
        var ct = TestContext.Current.CancellationToken;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
        var ad = await SeedActiveAdAsync("Backend-utvecklare", "Acme AB", ct);
        await SeedStrongPendingMatchAsync(userId, ad, ct);
        await SeedPendingFollowHitAsync(userId, ad, ct);
        var sender = Substitute.For<IEmailSender>();

        await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct);
        await PeriodicReportRig.RunAsync(_fixture, sender, PeriodicReportRig.MondayNightAfter(Now), ct);

        var report = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem();
        report.Matches.ShouldNotBeNull().Total.ShouldBe(1);
        report.FollowedCompanies.ShouldBeNull();
        (await GetHitAsync(userId, ad, ct)).NotificationStatus.ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // #864. An ad that has left Active, and one whose last day has passed while ExpireJobAdsJob has yet to run, is
    // neither listed nor claimed. Its match is deleted by EndedAdMatchRetentionJob.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_AMatchWhoseAdHasEnded_IsNeitherListedNorClaimed(bool archived)
    {
        var ct = TestContext.Current.CancellationToken;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
        var live = await SeedActiveAdAsync("Aktiv roll", "Live AB", ct);
        var ended = await SeedActiveAdAsync("Avslutad roll", "Gone AB", ct,
            expiresAt: archived ? Now.AddDays(60) : Now.AddMinutes(-30));
        await SeedStrongPendingMatchAsync(userId, live, ct);
        await SeedStrongPendingMatchAsync(userId, ended, ct);
        if (archived)
            await ArchiveAdAsync(ended, ct);
        var sender = Substitute.For<IEmailSender>();

        await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem()
            .Matches.ShouldNotBeNull().Strong.ShouldNotBeNull();
        matches.Items.Select(item => item.JobTitle).ShouldBe(["Aktiv roll"]);
        matches.Count.Total.ShouldBe(1);
        (await GetMatchAsync(userId, live, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await GetMatchAsync(userId, ended, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_SixRecipients_FiveAreMailedByOneRunAndTheSixthByTheNext_AndNobodyTwice()
    {
        var ct = TestContext.Current.CancellationToken;
        var ad = await SeedActiveAdAsync("Backend-utvecklare", "Acme AB", ct);
        var emails = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
            await SeedStrongPendingMatchAsync(userId, ad, ct);
            emails.Add(email);
        }

        var sender = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct)).ShouldBe(5);
        (await PeriodicReportRig.RunAsync(_fixture, sender, Now.AddMinutes(1), ct)).ShouldBe(1);
        (await PeriodicReportRig.RunAsync(_fixture, sender, Now.AddMinutes(2), ct)).ShouldBe(0);

        emails.ShouldAllBe(email => PeriodicReportRig.ReportsTo(sender, email).Count == 1);
    }

    // The matching scan runs through the night, so a new Strong row can arrive after the report went.
    [Fact]
    public async Task RunAsync_ANewRowLaterTheSameNight_IsNotASecondMail_AndWaitsForTheNextReport()
    {
        var ct = TestContext.Current.CancellationToken;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
        await SeedStrongPendingMatchAsync(userId, await SeedActiveAdAsync("Första", "Acme AB", ct), ct);
        var sender = Substitute.For<IEmailSender>();
        await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct);
        var late = await SeedActiveAdAsync("Andra", "Acme AB", ct);
        await SeedStrongPendingMatchAsync(userId, late, ct);

        (await PeriodicReportRig.RunAsync(_fixture, sender, Now.AddHours(1), ct)).ShouldBe(0);

        PeriodicReportRig.ReportsTo(sender, email).Count.ShouldBe(1);
        (await GetMatchAsync(userId, late, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Pending);

        (await PeriodicReportRig.RunAsync(_fixture, sender, PeriodicReportRig.MondayNightAfter(Now), ct)).ShouldBe(1);
        PeriodicReportRig.ReportsTo(sender, email)[1].Matches.ShouldNotBeNull().Strong.ShouldNotBeNull().Items
            .Select(item => item.JobTitle).ShouldBe(["Andra"]);
    }

    // The matches page shows the newest matches of every grade, so Good ones can push a Strong one off it. An exact
    // number would then promise rows the reader cannot open (ADR 0120).
    [Theory]
    [InlineData(0, true)]
    [InlineData(GetMyMatchesQueryHandler.MaxItems + 5, false)]
    public async Task RunAsync_TheMatchNumbers_AreExactOnlyWhileTheMatchesPageHoldsThemAll(int newerGood, bool exact)
    {
        var ct = TestContext.Current.CancellationToken;
        const int strong = PeriodicReportEmail.MaxItemsPerList + 2;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct, goodMatches: true);
        for (var i = 0; i < strong; i++)
            await SeedStrongPendingMatchAsync(userId, await SeedActiveAdAsync($"Stark {i}", "Acme AB", ct), ct, Now.AddHours(-2));
        for (var i = 0; i < newerGood; i++)
        {
            await SeedPendingMatchAsync(userId, await SeedActiveAdAsync($"Bra {i}", "Acme AB", ct),
                NotifiableMatchGrade.Good, Now.AddHours(-1), ct);
        }

        var sender = Substitute.For<IEmailSender>();

        await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        matches.Strong.ShouldNotBeNull().Count.Total.ShouldBe(strong);
        matches.Strong.Count.IsAboveLimit.ShouldBe(!exact);
        if (exact)
        {
            matches.Good.ShouldBeNull();
            return;
        }

        matches.Strong.Count.Limit.ShouldBe(PeriodicReportEmail.MaxItemsPerList, "the page shows none of them, the mail ten");
        matches.Good.ShouldNotBeNull().Count.ShouldBe(new PeriodicReportCount(newerGood, GetMyMatchesQueryHandler.MaxItems));
    }

    // #1665 (ADR 0211, Amendment 2026-12-26). A failed send leaves a Good row Queued. It is never mailed again, the
    // retention job leaves it alone while it is Queued, the reaper fails it, and then it goes with its ad.
    [Fact]
    public async Task RunAsync_AFailedSend_LeavesTheGoodRowQueued_ForTheReaperAndThenTheRetentionJob()
    {
        var ct = TestContext.Current.CancellationToken;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct, goodMatches: true);
        var ad = await SeedActiveAdAsync("Bra roll", "Acme AB", ct);
        await SeedPendingMatchAsync(userId, ad, NotifiableMatchGrade.Good, Now.AddHours(-1), ct);
        var sender = Substitute.For<IEmailSender>();
        sender.SendPeriodicReportEmailAsync(email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("provider down")), Task.CompletedTask);

        (await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct)).ShouldBe(0);
        (await GetMatchAsync(userId, ad, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Queued);
        var nextMonday = PeriodicReportRig.MondayNightAfter(Now);
        (await PeriodicReportRig.RunAsync(_fixture, sender, nextMonday, ct)).ShouldBe(0);
        PeriodicReportRig.ReportsTo(sender, email).Count.ShouldBe(1, "the failed send was the only one");

        await ArchiveAdAsync(ad, ct);
        await InScopeAsync(db => new EndedAdMatchRetentionJob(db, NullLogger<EndedAdMatchRetentionJob>.Instance).RunAsync(ct));
        (await GetMatchAsync(userId, ad, ct)).ShouldNotBeNull();

        await InScopeAsync(db => new StrandedMatchReaperJob(
            db, new FixedClock(nextMonday), NullLogger<StrandedMatchReaperJob>.Instance).RunAsync(ct));
        (await GetMatchAsync(userId, ad, ct))!.NotificationStatus.ShouldBe(NotificationStatus.Failed);

        await InScopeAsync(db => new EndedAdMatchRetentionJob(db, NullLogger<EndedAdMatchRetentionJob>.Instance).RunAsync(ct));
        (await GetMatchAsync(userId, ad, ct)).ShouldBeNull();
    }

    // The page shows the oldest unread hits first, and a hit stays unread after its mail. Earlier reports can therefore
    // fill the page with ads this mail does not count.
    [Theory]
    [InlineData(0, ListNewFollowedCompanyAdsQueryHandler.MaxRows)]
    [InlineData(ListNewFollowedCompanyAdsQueryHandler.MaxRows, PeriodicReportEmail.MaxItemsPerList)]
    public async Task RunAsync_TheFollowNumber_IsExactOnlyWhileThePageHoldsThemAll(int mailedBefore, int limit)
    {
        var ct = TestContext.Current.CancellationToken;
        const int fresh = PeriodicReportEmail.MaxItemsPerList + 2;
        var (userId, email) = await SeedConsentingWeeklyUserAsync(ct);
        var sender = Substitute.For<IEmailSender>();
        var earlier = Now.AddDays(-7);
        for (var i = 0; i < mailedBefore; i++)
            await SeedPendingFollowHitAsync(userId, await SeedActiveAdAsync($"Förra {i}", "Följd AB", ct), ct, earlier);
        await PeriodicReportRig.RunAsync(_fixture, sender, earlier, ct);
        for (var i = 0; i < fresh; i++)
            await SeedPendingFollowHitAsync(userId, await SeedActiveAdAsync($"Ny {i}", "Följd AB", ct), ct);

        await PeriodicReportRig.RunAsync(_fixture, sender, Now, ct);

        PeriodicReportRig.ReportsTo(sender, email)[^1]
            .FollowedCompanies.ShouldNotBeNull().Count.ShouldBe(new PeriodicReportCount(fresh, limit));
    }

    // ─────────────────────────── Seeding helpers 

    private async Task InScopeAsync(Func<IAppDbContext, Task> run)
    {
        using var scope = _fixture.Services.CreateScope();
        await run(scope.ServiceProvider.GetRequiredService<IAppDbContext>());
    }

    private async Task<(Guid UserId, string Email)> SeedConsentingWeeklyUserAsync(
        CancellationToken ct, bool goodMatches = false)
    {
        using var scope = _fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var db = sp.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);

        var email = $"report-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        var created = await userManager.CreateAsync(user);
        created.Succeeded.ShouldBeTrue("seed: Identity-user måste skapas");

        var jobSeeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        jobSeeker.UpdateNotificationConsent(enabled: true, clock);
        jobSeeker.UpdateNotificationMailConsent(enabled: true, clock);
        // Before every row the tests seed: only what is stored after the consent, or the choice, is listed.
        jobSeeker.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(Now.AddDays(-14)))
            .IsSuccess.ShouldBeTrue();
        if (goodMatches)
            jobSeeker.UpdateGoodMatchReportMail(enabled: true, new FixedClock(Now.AddDays(-14)));
        db.JobSeekers.Add(jobSeeker);
        await db.SaveChangesAsync(ct);
        return (user.Id, email);
    }

    private async Task<JobAdId> SeedActiveAdAsync(
        string title, string company, CancellationToken ct, DateTimeOffset? expiresAt = null)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = $"ext-{Guid.NewGuid():N}";
        var jobAd = JobAd.Import(
            title: title,
            company: Company.Create(company).Value,
            description: "beskrivning",
            url: $"https://example.com/jobs/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: $"{{\"id\":\"{externalId}\"}}",
            facets: TestFacets.FromPayload($"{{\"id\":\"{externalId}\"}}"),
            publishedAt: Now.AddDays(-1),
            expiresAt: expiresAt ?? Now.AddDays(60),
            clock: new FixedClock(Now), declaredContacts: [], applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(ct);
        return jobAd.Id;
    }

    private Task SeedStrongPendingMatchAsync(
        Guid userId, JobAdId jobAdId, CancellationToken ct, DateTimeOffset? createdAt = null) =>
        SeedPendingMatchAsync(userId, jobAdId, NotifiableMatchGrade.Strong, createdAt ?? Now, ct);

    private async Task SeedPendingMatchAsync(
        Guid userId, JobAdId jobAdId, NotifiableMatchGrade grade, DateTimeOffset createdAt, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var match = UserJobAdMatch.Create(
            userId, jobAdId, grade, [], new FixedClock(createdAt)).Value;
        db.UserJobAdMatches.Add(match);
        await db.SaveChangesAsync(ct);
    }

    private async Task SeedPendingFollowHitAsync(
        Guid userId, JobAdId jobAdId, CancellationToken ct, DateTimeOffset? createdAt = null)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(createdAt ?? Now);
        var orgNr = "559" + RandomNumberGenerator.GetInt32(1_000_000, 10_000_000).ToString(CultureInfo.InvariantCulture);
        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        db.CompanyWatches.Add(watch);
        db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(userId, jobAdId, watch.Id, clock).Value);
        await db.SaveChangesAsync(ct);
    }

    private async Task<FollowedCompanyAdHit> GetHitAsync(Guid userId, JobAdId jobAdId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.FollowedCompanyAdHits.AsNoTracking()
            .SingleAsync(hit => hit.UserId == userId && hit.JobAdId == jobAdId, ct);
    }

    // Archives via the DOMAIN transition production performs (ExpireJobAdsJob writes this same status).
    // Never a fabricated column value — that fiction (#843) is exactly what kept #864 alive.
    private async Task ArchiveAdAsync(JobAdId jobAdId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ad = await db.JobAds.FirstAsync(j => j.Id == jobAdId, ct);
        ad.Archive(new FixedClock(Now)).IsSuccess.ShouldBeTrue("seed: annonsen ska gå att arkivera");
        await db.SaveChangesAsync(ct);
    }

    private async Task<UserJobAdMatch?> GetMatchAsync(Guid userId, JobAdId jobAdId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.UserJobAdMatches
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId && m.JobAdId == jobAdId, ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
