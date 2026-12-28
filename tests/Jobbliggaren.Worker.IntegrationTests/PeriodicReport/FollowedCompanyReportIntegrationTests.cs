using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.GetNewFollowedCompanyAdCount;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewFollowedCompanyAds;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// The report's section of followed companies' ads (ADR 0211 D4, ADR 0087 D5) against REAL Postgres: its own consent on
/// the shared cadence, the seen-in-app suppression (#453), an ended follow, and the set the page it links to shows.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class FollowedCompanyReportIntegrationTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private readonly WorkerTestFixture _fixture = fixture;

    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(_fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RunAsync_ConsentingUser_IsMailedTheAd_AndTheHitIsSent()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var (jobAdId, watchId) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, jobAdId, watchId, ct);
        var sender = Substitute.For<IEmailSender>();

        await RunJobAsync(sender, ct);

        var report = PeriodicReportRig.ReportsTo(sender, await EmailOfAsync(userId, ct)).ShouldHaveSingleItem();
        report.Matches.ShouldBeNull();
        report.FollowedCompanies.ShouldNotBeNull().Count.Total.ShouldBe(1);
        (await StatusOfAsync(userId, jobAdId, watchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    [Fact]
    public async Task RunAsync_WithoutTheFollowConsent_NothingIsMailed_AndTheHitStaysPending()
    {
        // The scan writes a hit for every follower, whatever the e-mail consent says (7C).
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedWeeklyUserAsync(followConsent: false, ct);
        var (jobAdId, watchId) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, jobAdId, watchId, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct)).ShouldBe(0);

        (await StatusOfAsync(userId, jobAdId, watchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // The cadence is read from the jsonb column in SQL.
    [Fact]
    public async Task RunAsync_OnATuesdayNight_TheDailyUserIsMailed_AndTheWeeklyUserWaits()
    {
        var ct = TestContext.Current.CancellationToken;
        var daily = await SeedFollowUserAsync(followConsent: true, DigestCadence.Daily, ct);
        var weekly = await SeedFollowUserAsync(followConsent: true, DigestCadence.Weekly, ct);
        var (dailyAd, dailyWatch) = await SeedAdAndWatchAsync(daily, ct);
        await SeedPendingFollowHitAsync(daily, dailyAd, dailyWatch, ct);
        var (weeklyAd, weeklyWatch) = await SeedAdAndWatchAsync(weekly, ct);
        await SeedPendingFollowHitAsync(weekly, weeklyAd, weeklyWatch, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct, at: Now.AddDays(1))).ShouldBe(1);

        (await StatusOfAsync(daily, dailyAd, dailyWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await StatusOfAsync(weekly, weeklyAd, weeklyWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_AUserWithoutAnAccountAddress_KeepsTheClaimQueued()
    {
        // The claim is made before the address is read, and a claim is never mailed twice (TD-114).
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedFollowUserAsync(
            followConsent: true, DigestCadence.Weekly, ct, withIdentityEmail: false);
        var (jobAdId, watchId) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, jobAdId, watchId, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct)).ShouldBe(0);

        (await StatusOfAsync(userId, jobAdId, watchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Queued);
    }

    [Fact]
    public async Task RunAsync_MoreAdsThanTheListHolds_CountsAndClaimsThemAll()
    {
        var ct = TestContext.Current.CancellationToken;
        const int Ads = PeriodicReportEmail.MaxItemsPerList + 2;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var seeded = new List<(JobAdId JobAdId, CompanyWatchId WatchId)>();
        for (var i = 0; i < Ads; i++)
        {
            var (jobAdId, watchId) = await SeedAdAndWatchAsync(userId, ct);
            await SeedPendingFollowHitAsync(userId, jobAdId, watchId, ct);
            seeded.Add((jobAdId, watchId));
        }

        var sender = Substitute.For<IEmailSender>();
        await RunJobAsync(sender, ct);

        var section = PeriodicReportRig.ReportsTo(sender, await EmailOfAsync(userId, ct)).ShouldHaveSingleItem()
            .FollowedCompanies.ShouldNotBeNull();
        section.Items.Count.ShouldBe(PeriodicReportEmail.MaxItemsPerList);
        section.Count.Total.ShouldBe(Ads);
        foreach (var (jobAdId, watchId) in seeded)
            (await StatusOfAsync(userId, jobAdId, watchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // The number is the number of ads the reader finds on the page it links to and in the app's own count: an ad
    // reached through two watches is one ad (#1576), and an "endast matchade" watch holds back what it holds back there.
    [Fact]
    public async Task RunAsync_TheNumber_IsThePagesAndTheAppsOwn()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var (twice, watchA) = await SeedAdAndWatchAsync(userId, ct);
        var (once, watchB) = await SeedAdAndWatchAsync(userId, ct);
        var gradeWatch = await SeedOnlyMatchedWatchAsync(userId, ct);
        var (heldBack, unfollowed) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, twice, watchA, ct);
        await SeedPendingFollowHitAsync(userId, twice, watchB, ct);
        await SeedPendingFollowHitAsync(userId, once, watchB, ct);
        await SeedPendingFollowHitAsync(userId, heldBack, gradeWatch, ct);
        await UnfollowAsync(unfollowed, ct);

        int onThePage, inTheApp;
        using (var scope = _fixture.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<IAppDbContext>();
            var owner = Substitute.For<ICurrentUser>();
            owner.UserId.Returns(userId);
            var builder = BelowGoodFor(userId, sp.GetRequiredService<IMatchProfileBuilder>());
            var search = BelowGood(sp.GetRequiredService<IPerUserJobAdSearchQuery>());
            onThePage = (await new ListNewFollowedCompanyAdsQueryHandler(db, owner, builder, search)
                .Handle(new ListNewFollowedCompanyAdsQuery(), ct)).Rows.Count;
            inTheApp = (await new GetNewFollowedCompanyAdCountQueryHandler(db, owner, builder, search)
                .Handle(new GetNewFollowedCompanyAdCountQuery(), ct)).Count;
        }

        var sender = Substitute.For<IEmailSender>();
        await RunJobAsync(sender, ct, belowGoodFor: userId);

        var section = PeriodicReportRig.ReportsTo(sender, await EmailOfAsync(userId, ct)).ShouldHaveSingleItem()
            .FollowedCompanies.ShouldNotBeNull();
        section.Count.Total.ShouldBe(2);
        section.Count.Total.ShouldBe(onThePage);
        section.Count.Total.ShouldBe(inTheApp);
        section.FilterSummary.ShouldBe(new FollowedCompanyFilterSummary(OnlyMatchedActive: true, LocationFilterActive: false));
        (await StatusOfAsync(userId, heldBack, gradeWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending,
            "the grade may change before the row ages out (8C)");
    }

    // --------------------------- #453: what the user has opened in the app is not mailed

    [Fact]
    public async Task RunAsync_AnAdOpenedInTheApp_IsNotMailed_AndTheUnopenedOneIs()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var (seenAdId, seenWatchId) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, seenAdId, seenWatchId, ct);
        var (unseenAdId, unseenWatchId) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, unseenAdId, unseenWatchId, ct);
        await MarkHitSeenAsync(userId, seenAdId, seenWatchId, ct);
        var sender = Substitute.For<IEmailSender>();

        await RunJobAsync(sender, ct);

        PeriodicReportRig.ReportsTo(sender, await EmailOfAsync(userId, ct)).ShouldHaveSingleItem()
            .FollowedCompanies.ShouldNotBeNull().Count.Total.ShouldBe(1);
        var seenHit = await GetHitAsync(userId, seenAdId, seenWatchId, ct);
        seenHit!.NotificationStatus.ShouldBe(FollowedCompanyAdHitStatus.Pending);
        seenHit.SeenAt.ShouldNotBeNull("the seen stamp survives the run");
        (await StatusOfAsync(userId, unseenAdId, unseenWatchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // Hits exist before the e-mail consent does, because the scan writes them for every follower. A late opt-in mails
    // none of them (#1665), and of what is found after it, not what is already opened in the app (M-E6). The bound is
    // read from the jsonb column in SQL, in the query for the recipients too: the first user has nothing found after it.
    [Fact]
    public async Task RunAsync_AfterALateOptIn_OnlyTheUnopenedAdsFoundAfterItAreMailed()
    {
        var ct = TestContext.Current.CancellationToken;
        var consentAt = Now.AddHours(-2);
        var nothingAfter = await SeedWeeklyUserAsync(followConsent: false, ct);
        var userId = await SeedWeeklyUserAsync(followConsent: false, ct);
        var left = new List<(Guid UserId, JobAdId JobAdId, CompanyWatchId WatchId)>();
        foreach (var (owner, second) in new[] { (nothingAfter, -1), (nothingAfter, 0), (userId, -1), (userId, 0) })
        {
            var (adId, watchId) = await SeedAdAndWatchAsync(owner, ct);
            await SeedPendingFollowHitAsync(owner, adId, watchId, ct, consentAt.AddSeconds(second));
            left.Add((owner, adId, watchId));
        }

        var (openedAd, openedWatch) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, openedAd, openedWatch, ct, consentAt.AddSeconds(1));
        await MarkHitSeenAsync(userId, openedAd, openedWatch, ct);
        left.Add((userId, openedAd, openedWatch));
        var (mailedAd, mailedWatch) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, mailedAd, mailedWatch, ct, consentAt.AddSeconds(1));
        await GrantFollowedCompanyConsentAsync(nothingAfter, consentAt, ct);
        await GrantFollowedCompanyConsentAsync(userId, consentAt, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct)).ShouldBe(1);

        PeriodicReportRig.ReportsTo(sender, await EmailOfAsync(userId, ct)).ShouldHaveSingleItem()
            .FollowedCompanies.ShouldNotBeNull().Count.Total.ShouldBe(1);
        (await StatusOfAsync(userId, mailedAd, mailedWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        foreach (var (owner, adId, watchId) in left)
            (await StatusOfAsync(owner, adId, watchId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // --------------------------- What can no longer be shown is neither mailed nor claimed
    // The unfollowed state comes from CompanyWatch.SoftDelete, the method UnfollowCompanyCommandHandler calls.

    [Fact]
    public async Task RunAsync_AnEndedFollowAndAPurgedAd_AreNotMailed_AndTheirHitsStayPending()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var (ad, watch) = await SeedAdAndWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, ad, watch, ct);
        await UnfollowAsync(watch, ct);
        var (purgedAd, purgedAdsWatch) = await SeedHitForMissingAdAsync(userId, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct)).ShouldBe(0);

        (await StatusOfAsync(userId, ad, watch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        (await StatusOfAsync(userId, purgedAd, purgedAdsWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_AdViaUnfollowedWatchAndGradedOutActiveWatch_IsNotEmailed()
    {
        // Two org.nrs stand in for a direct and a brand-group follow of one employer; the set
        // keys on watch.Id. CompanyWatchScanJobIntegrationTests'
        // RunAsync_MemberFollowedBothDirectlyAndViaGroup_CreatesTwoHits_MultimapOracle pins that the
        // scan writes one hit per watch for such an ad.
        var ct = TestContext.Current.CancellationToken;
        var userId = await SeedConsentingWeeklyFollowUserAsync(ct);
        var (adId, endedWatch) = await SeedAdAndWatchAsync(userId, ct);
        var gradeWatch = await SeedOnlyMatchedWatchAsync(userId, ct);
        await SeedPendingFollowHitAsync(userId, adId, endedWatch, ct);
        await SeedPendingFollowHitAsync(userId, adId, gradeWatch, ct);
        await UnfollowAsync(endedWatch, ct);
        var sender = Substitute.For<IEmailSender>();

        (await RunJobAsync(sender, ct, belowGoodFor: userId)).ShouldBe(0);

        (await StatusOfAsync(userId, adId, endedWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        (await StatusOfAsync(userId, adId, gradeWatch, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // belowGoodFor: that user gets an assessable profile under which every ad grades below Good, which
    // is what the real adapter answers for an ad outside the user's occupation.
    private Task<int> RunJobAsync(
        IEmailSender sender, CancellationToken ct, Guid? belowGoodFor = null, DateTimeOffset? at = null) =>
        PeriodicReportRig.RunAsync(_fixture, sender, at ?? Now, ct,
            belowGoodFor is { } userId ? real => BelowGoodFor(userId, real) : null,
            belowGoodFor is null ? null : BelowGood);

    private static readonly FullCandidateMatchProfile Assessable =
        new(new CandidateMatchProfile(["ssyk-2512"], [], [], []), []);

#pragma warning disable CA2012
    private static IMatchProfileBuilder BelowGoodFor(Guid userId, IMatchProfileBuilder real)
    {
        var builder = Substitute.For<IMatchProfileBuilder>();
        builder.BuildFullForUserIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(ci => real.BuildFullForUserIdAsync(ci.ArgAt<Guid>(0), ci.ArgAt<CancellationToken>(1)));
        builder.BuildFullForUserIdAsync(userId, Arg.Any<CancellationToken>()).Returns(Assessable);
        builder.BuildFullForVerdictAsync(Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Assessable);
        builder.BuildFullForSortAsync(Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Assessable);
        return builder;
    }

    private static IPerUserJobAdSearchQuery BelowGood(IPerUserJobAdSearchQuery real)
    {
        var search = Substitute.For<IPerUserJobAdSearchQuery>();
        search.FilterToMatchingAsync(
                Assessable, Arg.Any<IReadOnlyCollection<JobAdId>>(), Arg.Any<CancellationToken>())
            .Returns(new HashSet<JobAdId>());
        return search;
    }
#pragma warning restore CA2012

    private async Task<FollowedCompanyAdHitStatus> StatusOfAsync(
        Guid userId, JobAdId jobAdId, CompanyWatchId watchId, CancellationToken ct) =>
        (await GetHitAsync(userId, jobAdId, watchId, ct)).ShouldNotBeNull().NotificationStatus;

    private async Task<string> EmailOfAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var email = await scope.ServiceProvider.GetRequiredService<IUserAccountService>()
            .GetEmailAsync(userId, ct);
        email.ShouldNotBeNullOrWhiteSpace();
        return email;
    }

    private async Task UnfollowAsync(CompanyWatchId watchId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var watch = await db.CompanyWatches.SingleAsync(w => w.Id == watchId, ct);
        watch.SoftDelete(new FixedClock(Now));
        await db.SaveChangesAsync(ct);
    }

    // ─────────────────────────── Seeding

    private async Task<CompanyWatchId> SeedOnlyMatchedWatchAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString(
            "D8", System.Globalization.CultureInfo.InvariantCulture);
        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, new FixedClock(Now)).Value;
        watch.SetFilter(WatchFilterSpec.Create(municipalities: null, regions: null, onlyMatched: true).Value)
            .IsSuccess.ShouldBeTrue();
        db.CompanyWatches.Add(watch);
        await db.SaveChangesAsync(ct);
        return watch.Id;
    }

    private Task<Guid> SeedConsentingWeeklyFollowUserAsync(CancellationToken ct)
        => SeedFollowUserAsync(followConsent: true, DigestCadence.Weekly, ct);

    private Task<Guid> SeedWeeklyUserAsync(bool followConsent, CancellationToken ct)
        => SeedFollowUserAsync(followConsent, DigestCadence.Weekly, ct);

    private async Task<Guid> SeedFollowUserAsync(
        bool followConsent, DigestCadence cadence, CancellationToken ct, bool withIdentityEmail = true)
    {
        using var scope = _fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var db = sp.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);

        Guid userId;
        if (withIdentityEmail)
        {
            var email = $"follow-{Guid.NewGuid():N}@test.local";
            var user = new ApplicationUser { UserName = email, Email = email };
            (await userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();
            userId = user.Id;
        }
        else
        {
            // No Identity user → GetEmailAsync returns null (the orphan-consent no-email path).
            userId = Guid.NewGuid();
        }

        var jobSeeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        jobSeeker.SetDigestCadence(cadence, clock);
        jobSeeker.UpdateNotificationMailConsent(enabled: true, clock);
        // Before the hits, which are stored at Now: only what is found after the consent is mailed.
        if (followConsent)
            jobSeeker.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(Now.AddDays(-1)))
                .IsSuccess.ShouldBeTrue();

        db.JobSeekers.Add(jobSeeker);
        await db.SaveChangesAsync(ct);
        return userId;
    }

    // Seeds a Pending hit whose watch is real but whose ad row does NOT exist (a purged/retracted ad;
    // JobAdId is a by-identity no-FK soft-reference, so this is legitimate).
    private async Task<(JobAdId JobAdId, CompanyWatchId WatchId)> SeedHitForMissingAdAsync(
        Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString(
            "D8", System.Globalization.CultureInfo.InvariantCulture);
        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        db.CompanyWatches.Add(watch);
        var phantomAdId = JobAdId.New(); // no job_ads row
        db.FollowedCompanyAdHits.Add(
            FollowedCompanyAdHit.Create(userId, phantomAdId, watch.Id, clock).Value);
        await db.SaveChangesAsync(ct);
        return (phantomAdId, watch.Id);
    }

    private async Task<(JobAdId JobAdId, CompanyWatchId WatchId)> SeedAdAndWatchAsync(
        Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString(
            "D8", System.Globalization.CultureInfo.InvariantCulture);

        var externalId = $"fd-{Guid.NewGuid():N}";
        var rawPayload =
            $"{{\"id\":\"{externalId}\",\"employer\":{{\"name\":\"Acme AB\",\"organization_number\":\"{orgNr}\"}}}}";
        var jobAd = JobAd.Import(
            title: "Backend-utvecklare",
            company: Company.Create("Acme AB").Value,
            description: "beskrivning",
            url: $"https://example.com/jobs/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: rawPayload,
            facets: TestFacets.FromPayload(rawPayload),
            publishedAt: Now.AddDays(-1),
            expiresAt: Now.AddDays(60),
            clock: clock, declaredContacts: [], applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(jobAd);

        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        db.CompanyWatches.Add(watch);

        await db.SaveChangesAsync(ct);
        return (jobAd.Id, watch.Id);
    }

    private async Task SeedPendingFollowHitAsync(
        Guid userId, JobAdId jobAdId, CompanyWatchId watchId, CancellationToken ct, DateTimeOffset? foundAt = null)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hit = FollowedCompanyAdHit.Create(userId, jobAdId, watchId, new FixedClock(foundAt ?? Now)).Value;
        db.FollowedCompanyAdHits.Add(hit);
        await db.SaveChangesAsync(ct);
    }

    // A late opt-in: the consent is given after hits already exist.
    private async Task GrantFollowedCompanyConsentAsync(Guid userId, DateTimeOffset at, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == userId, ct);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(at)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);
    }

    // #453 - stamp SeenAt on a Pending hit (the in-app "opened this ad" signal) via the domain method.
    private async Task MarkHitSeenAsync(
        Guid userId, JobAdId jobAdId, CompanyWatchId watchId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hit = await db.FollowedCompanyAdHits.SingleAsync(
            h => h.UserId == userId && h.JobAdId == jobAdId && h.CompanyWatchId == watchId, ct);
        hit.MarkSeen(new FixedClock(Now)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);
    }

    private async Task<FollowedCompanyAdHit?> GetHitAsync(
        Guid userId, JobAdId jobAdId, CompanyWatchId watchId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.FollowedCompanyAdHits
            .AsNoTracking()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                h => h.UserId == userId && h.JobAdId == jobAdId && h.CompanyWatchId == watchId, ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
