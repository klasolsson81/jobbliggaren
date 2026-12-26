using System.Data.Common;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewCriterionAds;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211 D6) — the report's Branschbevakning section on real Postgres: the consent's instant is read out of
/// the preferences' jsonb and compared in SQL, the claim fence follows a consent that changes during the run, and the
/// section reads match rows only while the matching consent stands (DPIA K4, K8, K10).
/// </summary>
[Collection("Worker")]
public sealed class CriterionReportIntegrationTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task RunAsync_MailsWhatWasFoundAfterTheConsent_AndNeverWhatWasThereAtItOrBefore()
    {
        var consentAt = Now.AddDays(-2);
        var (userId, email) = await SeekerAsync(consentAt);
        var watch = await WatchAsync(userId);
        await HitAsync(watch, "Före", consentAt.AddMilliseconds(-1));
        await HitAsync(watch, "Samma stund", consentAt);
        await HitAsync(watch, "Efter", consentAt.AddMilliseconds(1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var section = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().CriterionAds.ShouldNotBeNull();
        section.Items.Select(item => item.JobTitle).ShouldBe(["Efter"]);
        section.Count.Total.ShouldBe(1);
        (await StatusesAsync(userId)).Order().ShouldBe(
            [
                CompanyWatchCriterionAdHitStatus.Pending, CompanyWatchCriterionAdHitStatus.Pending,
                CompanyWatchCriterionAdHitStatus.Sent,
            ],
            ignoreOrder: true);

        var again = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(fixture, again, PeriodicReportRig.MondayNightAfter(Now), Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task RunAsync_ARecipientOfEverySection_GetsOneMail_WithEachAdOnce()
    {
        var (userId, email) = await SeekerAsync(Now.AddDays(-2), matching: true, follow: true);
        var watch = await WatchAsync(userId);
        var other = await WatchAsync(userId);
        var matched = await AdAsync("Matchad");
        var followed = await AdAsync("Följd");
        var twice = await AdAsync("Två bevakningar");
        await SaveAsync(db =>
        {
            db.UserJobAdMatches.Add(UserJobAdMatch.Create(
                userId, matched, NotifiableMatchGrade.Strong, [], new FixedClock(Now.AddHours(-3))).Value);
            db.UserJobAdMatches.Add(UserJobAdMatch.Create(
                userId, twice, NotifiableMatchGrade.Top, [], new FixedClock(Now.AddHours(-3))).Value);
        });
        await FollowHitAsync(userId, followed);
        foreach (var ad in new[] { matched, followed, twice })
            await HitAsync(watch, ad, Now.AddHours(-2));
        await HitAsync(other, twice, Now.AddHours(-1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var mail = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem();
        mail.Matches.ShouldNotBeNull().Strong.ShouldNotBeNull().Items.Select(item => item.JobTitle).ShouldBe(["Matchad"]);
        mail.Matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1));
        mail.FollowedCompanies.ShouldNotBeNull().Items.Select(item => item.JobTitle).ShouldBe(["Följd"]);
        mail.CriterionAds.ShouldNotBeNull().Items.Select(item => item.JobTitle).ShouldBe(["Två bevakningar"]);
        mail.CriterionAds.Count.Total.ShouldBe(1);
        (await StatusesAsync(userId)).ShouldAllBe(status => status == CompanyWatchCriterionAdHitStatus.Sent);
    }

    // The number is the one the watch's own page shows.
    [Fact]
    public async Task RunAsync_TheNumber_IsThePagesOwn()
    {
        var (userId, email) = await SeekerAsync(Now.AddDays(-2));
        var watch = await WatchAsync(userId);
        for (var i = 0; i < PeriodicReportEmail.MaxItemsPerList + 2; i++)
            await HitAsync(watch, $"Roll {i}", Now.AddHours(-2).AddSeconds(i));
        int onThePage;
        using (var scope = fixture.Services.CreateScope())
        {
            var owner = Substitute.For<ICurrentUser>();
            owner.UserId.Returns(userId);
            var page = await new ListNewCriterionAdsQueryHandler(
                    scope.ServiceProvider.GetRequiredService<IAppDbContext>(), owner,
                    Substitute.For<IFailedAccessLogger>(),
                    scope.ServiceProvider.GetRequiredService<IMatchProfileBuilder>(),
                    scope.ServiceProvider.GetRequiredService<IPerUserJobAdSearchQuery>())
                .Handle(new ListNewCriterionAdsQuery(watch.Id.Value), Ct);
            onThePage = page.ShouldNotBeNull().Rows.Count;
        }

        var sender = Substitute.For<IEmailSender>();
        await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct);

        var section = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().CriterionAds.ShouldNotBeNull();
        section.Count.ShouldBe(new PeriodicReportCount(onThePage, ListNewCriterionAdsQueryHandler.MaxRows));
        section.Items.Count.ShouldBe(PeriodicReportEmail.MaxItemsPerList);
    }

    // K8: withdrawn, or withdrawn and given again, between the read of the rows and the claim. A new consent covers
    // nothing found before it, so the rows read under the old one are left alone.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheConsentChangesAfterTheRowsAreRead_NothingIsClaimedOrMailed(bool givenAgain)
    {
        var (userId, _) = await SeekerAsync(Now.AddDays(-2));
        await HitAsync(await WatchAsync(userId), "Annons", Now.AddHours(-2));
        var interleave = new AfterTheRowsAreRead(userId, () => SaveAsync(db =>
        {
            var seeker = db.JobSeekers.Single(js => js.UserId == userId);
            seeker.UpdateCriterionAdMailConsent(enabled: false, new FixedClock(Now));
            if (givenAgain)
                seeker.UpdateCriterionAdMailConsent(enabled: true, new FixedClock(Now));
        }));
        var sender = Substitute.For<IEmailSender>();

        (await RunAsync(sender, interleave)).ShouldBe(0);

        interleave.Fired.ShouldBe(1, "the change must land inside the run");
        sender.ReceivedCalls().ShouldBeEmpty();
        (await StatusesAsync(userId)).ShouldBe([CompanyWatchCriterionAdHitStatus.Pending]);
    }

    // The delete cascades to the claimed hits. The mail has left, so what is left of the claim must still be marked.
    [Fact]
    public async Task RunAsync_AWatchIsDeletedWhileTheMailIsHandedOver_TheOtherRowsAreStillMarkedSent()
    {
        var (userId, email) = await SeekerAsync(Now.AddDays(-2), matching: true);
        var deleted = await WatchAsync(userId);
        await HitAsync(deleted, "Borttagen 1", Now.AddHours(-2));
        await HitAsync(deleted, "Borttagen 2", Now.AddHours(-2));
        await HitAsync(await WatchAsync(userId), "Kvar", Now.AddHours(-2));
        var matched = await AdAsync("Match");
        await SaveAsync(db => db.UserJobAdMatches.Add(UserJobAdMatch.Create(
            userId, matched, NotifiableMatchGrade.Strong, [], new FixedClock(Now.AddHours(-1))).Value));
        var sender = Substitute.For<IEmailSender>();
        sender.SendPeriodicReportEmailAsync(email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(_ => SaveAsync(db =>
                db.CompanyWatchCriteria.Remove(db.CompanyWatchCriteria.Single(watch => watch.Id == deleted.Id))));

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem();
        (await StatusesAsync(userId)).ShouldBe([CompanyWatchCriterionAdHitStatus.Sent]);
        using var scope = fixture.Services.CreateScope();
        var match = await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
            .SingleAsync(row => row.UserId == userId, Ct);
        match.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        match.SentAt.ShouldBe(Now);
    }

    // K10: match rows are read to leave out an ad already mailed as a match, and only while the matching consent stands.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_TheSectionReadsMatchRows_OnlyWhileTheMatchingConsentStands(bool matching)
    {
        var (userId, email) = await SeekerAsync(Now.AddDays(-2), matching);
        await HitAsync(await WatchAsync(userId), "Annons", Now.AddHours(-2));
        var statements = new RecordedStatements();
        var sender = Substitute.For<IEmailSender>();

        (await RunAsync(sender, statements)).ShouldBe(1);

        PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().CriterionAds.ShouldNotBeNull();
        var ofTheSection = statements.Texts
            .Where(sql => sql.Contains("company_watch_criterion_ad_hits", StringComparison.Ordinal))
            .ToList();
        ofTheSection.ShouldNotBeEmpty();
        ofTheSection.Any(sql => sql.Contains("user_job_ad_matches", StringComparison.Ordinal)).ShouldBe(matching);
        ofTheSection.ShouldAllBe(sql => !sql.Contains("followed_company_ad_hits", StringComparison.Ordinal),
            "the followed companies' consent was never given");
    }

    // #1665, D4: a first consent to matching reads seven days back, so the scan can store a match of an ad the report has
    // already mailed from a watch. It is not mailed again while the consent that ad was mailed under stands.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task RunAsync_AnAdAlreadyMailedFromAWatch_IsNotMailedAgainAsAMatch(bool followed, bool consentStands)
    {
        var (userId, email) = await SeekerAsync(Now.AddDays(-2), follow: true);
        var mailed = await AdAsync("Redan mejlad");
        if (followed)
            await FollowHitAsync(userId, mailed);
        else
            await HitAsync(await WatchAsync(userId), mailed, Now.AddHours(-2));
        var sender = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var consented = new FixedClock(Now.AddHours(8));
        var stored = new FixedClock(Now.AddHours(9));
        var fresh = await AdAsync("Ny");
        await SaveAsync(db =>
        {
            var seeker = db.JobSeekers.Single(js => js.UserId == userId);
            seeker.UpdateNotificationConsent(enabled: true, consented);
            seeker.UpdateGoodMatchReportMail(enabled: true, consented);
            if (!consentStands && followed)
                seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, consented);
            if (!consentStands && !followed)
                seeker.UpdateCriterionAdMailConsent(enabled: false, consented);
            foreach (var ad in new[] { mailed, fresh })
                db.UserJobAdMatches.Add(UserJobAdMatch.Create(userId, ad, NotifiableMatchGrade.Good, [], stored).Value);
        });
        (await PeriodicReportRig.RunAsync(fixture, sender, PeriodicReportRig.MondayNightAfter(Now), Ct)).ShouldBe(1);

        var listed = PeriodicReportRig.ReportsTo(sender, email)[^1].Matches.ShouldNotBeNull().Good.ShouldNotBeNull();
        listed.Items.Select(item => item.JobTitle)
            .ShouldBe(consentStands ? ["Ny"] : ["Ny", "Redan mejlad"], ignoreOrder: true);
        listed.Count.Total.ShouldBe(consentStands ? 1 : 2);
        using var scope = fixture.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
                .SingleAsync(match => match.UserId == userId && match.JobAdId == mailed, Ct))
            .NotificationStatus.ShouldBe(consentStands ? NotificationStatus.Pending : NotificationStatus.Sent);
    }

    private async Task<int> RunAsync(IEmailSender sender, IInterceptor interceptor)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var options = new DbContextOptionsBuilder<AppDbContext>(sp.GetRequiredService<DbContextOptions<AppDbContext>>())
            .AddInterceptors(interceptor);
        await using var db = new AppDbContext(options.Options);
        return await PeriodicReportRig.RunAsync(sp, db, sender, Now, Ct);
    }

    private async Task<(Guid UserId, string Email)> SeekerAsync(
        DateTimeOffset consentAt, bool matching = false, bool follow = false)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"criterion-report-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        var clock = new FixedClock(consentAt);
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        seeker.UpdateCriterionAdMailConsent(enabled: true, clock);
        if (matching) seeker.UpdateNotificationConsent(enabled: true, clock);
        if (follow) seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, clock);
        var db = sp.GetRequiredService<AppDbContext>();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        return (user.Id, email);
    }

    /// <summary>A Branschbevakning as the scan leaves it. The scan's own writes are under test in its own suite.</summary>
    private async Task<CompanyWatchCriterion> WatchAsync(Guid userId)
    {
        var watch = CompanyWatchCriterion.Create(
            userId, CompanyWatchCriteriaSpec.Create(["63910"], ["0180"]).Value, null, new FixedClock(Now.AddDays(-30))).Value;
        watch.RecordScan(CompanyWatchCriterionScanOutcome.Scanned, Now.AddHours(-1), new FixedClock(Now.AddHours(-1)));
        await SaveAsync(db => db.CompanyWatchCriteria.Add(watch));
        return watch;
    }

    private async Task<JobAdId> HitAsync(CompanyWatchCriterion watch, string title, DateTimeOffset at)
    {
        var ad = await AdAsync(title);
        await HitAsync(watch, ad, at);
        return ad;
    }

    private Task HitAsync(CompanyWatchCriterion watch, JobAdId ad, DateTimeOffset at) => SaveAsync(db =>
        db.CompanyWatchCriterionAdHits.Add(CompanyWatchCriterionAdHit.Create(watch, ad, new FixedClock(at)).Value));

    private async Task FollowHitAsync(Guid userId, JobAdId ad)
    {
        var clock = new FixedClock(Now.AddHours(-3));
        var orgNr = "55" + Random.Shared.Next(100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        var follow = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        await SaveAsync(db =>
        {
            db.CompanyWatches.Add(follow);
            db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(userId, ad, follow.Id, clock).Value);
        });
    }

    private async Task<JobAdId> AdAsync(string title)
    {
        var externalId = $"crit-{Guid.NewGuid():N}";
        var payload = $"{{\"id\":\"{externalId}\"}}";
        var ad = JobAd.Import(
            title: title,
            company: Company.Create("Acme AB").Value,
            description: "beskrivning",
            url: $"https://example.com/jobs/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: payload,
            facets: TestFacets.FromPayload(payload),
            publishedAt: Now.AddDays(-1),
            expiresAt: Now.AddDays(60),
            clock: new FixedClock(Now), declaredContacts: [], applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        await SaveAsync(db => db.JobAds.Add(ad));
        return ad.Id;
    }

    private async Task SaveAsync(Action<AppDbContext> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(db);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<CompanyWatchCriterionAdHitStatus>> StatusesAsync(Guid userId)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().CompanyWatchCriterionAdHits.AsNoTracking()
            .Where(hit => hit.UserId == userId).Select(hit => hit.NotificationStatus).ToListAsync(Ct);
    }

    /// <summary>Runs the change once, right after the read that returns the user's rows with their titles.</summary>
    private sealed class AfterTheRowsAreRead(Guid userId, Func<Task> change) : DbCommandInterceptor
    {
        public int Fired { get; private set; }

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (Fired == 0
                && command.CommandText.Contains("company_watch_criterion_ad_hits", StringComparison.Ordinal)
                && command.CommandText.Contains(".title", StringComparison.Ordinal)
                && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid id && id == userId))
            {
                Fired++;
                await change();
            }

            return result;
        }
    }

    private sealed class RecordedStatements : DbCommandInterceptor
    {
        public List<string> Texts { get; } = [];

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            Texts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
