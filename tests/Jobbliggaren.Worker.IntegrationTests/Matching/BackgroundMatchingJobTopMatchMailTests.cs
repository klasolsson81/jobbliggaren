using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Commands.UpsertExternalJobAd;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationConsent;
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
using Jobbliggaren.Worker.Hosting;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Jobbliggaren.Worker.IntegrationTests.Hosting;
using Jobbliggaren.Worker.IntegrationTests.PeriodicReport;
using Mediator;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Matching;

/// <summary>
/// ADR 0161 (#2106) — the Toppmatch mail end to end on real Postgres: the real scan, scorer and
/// <see cref="TopMatchMailDispatcher"/>, run at consecutive occurrences of
/// <see cref="BackgroundMatchingWorker.Cron"/>. Every ad is built by <c>JobAd.Import</c> with the clock
/// at its ingest time, the same stamp <c>UpsertExternalJobAdCommandHandler</c> gives a new ad.
/// <para>
/// The container is shared with the whole collection, so every test has its own concept ids and
/// counts mails per address. The clocks are set in 2031 so that no other class's rows come before
/// these in the dispatcher's oldest-first order and spend the run's cap of 20 mails.
/// </para>
/// </summary>
[Collection("Worker")]
public sealed class BackgroundMatchingJobTopMatchMailTests(WorkerTestFixture fixture)
{
    private readonly string _run = Guid.NewGuid().ToString("N")[..20];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static string Cron => BackgroundMatchingWorker.Cron;

    private sealed record Profile(string Group, string Region, string Employment, string Skill);
    private sealed record Recipient(Guid UserId, string Email);

    private Profile Mine => new($"grp-{_run}", $"reg-{_run}", $"emp-{_run}", $"skill-{_run}");
    private Profile Another => new($"grp-{_run}b", $"reg-{_run}b", $"emp-{_run}b", $"skill-{_run}b");

    // ADR 0161 D8: two consecutive runs over the same ads mail each (user, ad) pair once.
    [Fact]
    public async Task RunAsync_TwoConsecutiveRuns_MailEachUserAndAdOnce()
    {
        var first = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 2, 3, 10, 0, 0, TimeSpan.Zero));
        var second = CronMinuteField.NextAfter(Cron, first);
        var userA = await RegisterAsync(Mine, first.AddHours(-1));
        var userB = await RegisterAsync(Mine, first.AddHours(-1));
        var settled = await SaveAsync(ImportTopAd(Mine, first.AddMinutes(-3)));
        var insideTheWindow = await SaveAsync(ImportTopAd(Mine, first.AddMinutes(-1)));
        var sender = Substitute.For<IEmailSender>();

        await RunAtAsync(first, sender);
        await RunAtAsync(second, sender);

        foreach (var user in new[] { userA, userB })
        {
            var mail = MailsTo(sender, user).ShouldHaveSingleItem();
            mail.Items.Select(item => item.JobAdId)
                .ShouldBe([settled.Value, insideTheWindow.Value], ignoreOrder: true);
            foreach (var ad in new[] { settled, insideTheWindow })
            {
                var match = (await MatchesAsync(user, ad)).ShouldHaveSingleItem();
                match.NotificationStatus.ShouldBe(NotificationStatus.Sent);
                match.SentAt.ShouldBe(first);
            }
        }
    }

    // ADR 0161 D2: the watermark trails the clock, so the next run reads an ad ingested inside the
    // settle window again and scores it, and the existing-pair check keeps it to one row and one mail.
    [Fact]
    public async Task RunAsync_AdInsideTheSettleWindow_IsScoredAgainByTheNextRun_WithoutANewRowOrASecondMail()
    {
        var first = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 2, 17, 10, 0, 0, TimeSpan.Zero));
        var second = CronMinuteField.NextAfter(Cron, first);
        var user = await RegisterAsync(Mine, first.AddHours(-1));
        var ad = await SaveAsync(ImportTopAd(Mine, first - BackgroundMatchingJob.IngestSettleWindow / 2));
        var sender = Substitute.For<IEmailSender>();
        using var scorerScope = fixture.Services.CreateScope();
        var scorer = new RecordingScorer(scorerScope.ServiceProvider.GetRequiredService<IMatchScorer>());
        var scopes = new OverridingScopeFactory(
            fixture.Services.GetRequiredService<IServiceScopeFactory>(),
            new Dictionary<Type, object> { [typeof(IMatchScorer)] = scorer });

        await RunAtAsync(first, sender, scopes);
        var scoredInTheFirstRun = scorer.BatchesFor(Mine).Count;
        await RunAtAsync(second, sender, scopes);

        scoredInTheFirstRun.ShouldBe(1);
        scorer.BatchesFor(Mine).Count.ShouldBe(2);
        scorer.BatchesFor(Mine)[^1].ShouldContain(ad);
        (await MatchesAsync(user, ad)).ShouldHaveSingleItem().NotificationStatus.ShouldBe(NotificationStatus.Sent);
        MailsTo(sender, user).ShouldHaveSingleItem();
        (await WatermarkAsync(user)).ShouldBe(second - BackgroundMatchingJob.IngestSettleWindow);
    }

    // ADR 0161 D10 pin 2. The ad is ingested a second after a run, the worst case for an ad no run
    // raced, and the user was scanned by that run, since a cold-start user is outside the bound (D3).
    [Fact]
    public async Task RunAsync_AtTheFirstOccurrenceAfterAnAdsIngest_MailsItOnceWithinTheBound()
    {
        var previousRun = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 3, 3, 10, 0, 0, TimeSpan.Zero));
        var ingestedAt = previousRun.AddSeconds(1);
        var nextRun = CronMinuteField.NextAfter(Cron, ingestedAt);
        var user = await RegisterAsync(Mine, previousRun.AddHours(-1));
        await SaveAsync(ImportUnrelatedAd(previousRun.AddMinutes(-4)));
        var sender = Substitute.For<IEmailSender>();
        await RunAtAsync(previousRun, sender);
        (await WatermarkAsync(user)).ShouldBe(previousRun - BackgroundMatchingJob.IngestSettleWindow);

        var ad = await SaveAsync(ImportTopAd(Mine, ingestedAt));
        await RunAtAsync(nextRun, sender);

        var mail = MailsTo(sender, user).ShouldHaveSingleItem();
        mail.Items.ShouldHaveSingleItem().JobAdId.ShouldBe(ad.Value);
        var match = (await MatchesAsync(user, ad)).ShouldHaveSingleItem();
        match.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (match.SentAt.ShouldNotBeNull() - ingestedAt).ShouldBeLessThanOrEqualTo(BackgroundMatchingJob.TopMatchMailBound);
    }

    // ADR 0161 D10 pin 3, the race D2 closes. JobAd.Import stamps CreatedAt when it builds the ad, and
    // UpsertExternalJobAdCommandHandler commits it afterwards; here the ad is stamped 30 s before run k
    // and committed after run k's read. Run k still advances the user's watermark, over another ad.
    [Fact]
    public async Task RunAsync_AdStampedBeforeARunButCommittedAfterItsRead_IsMailedByTheNextRunWithinTheBound()
    {
        var runK = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 3, 17, 10, 0, 0, TimeSpan.Zero));
        var runKPlusOne = CronMinuteField.NextAfter(Cron, runK);
        var stampedAt = runK.AddSeconds(-30);
        var user = await RegisterAsync(Mine, runK.AddHours(-1));
        await SaveAsync(ImportUnrelatedAd(runK.AddMinutes(-3)));
        var sender = Substitute.For<IEmailSender>();

        var stampedNotCommitted = ImportTopAd(Mine, stampedAt);
        await RunAtAsync(runK, sender);
        var watermark = await WatermarkAsync(user);
        var ad = await SaveAsync(stampedNotCommitted);

        (await MatchesAsync(user, ad)).ShouldBeEmpty();
        MailsTo(sender, user).ShouldBeEmpty();
        watermark.ShouldBe(runK - BackgroundMatchingJob.IngestSettleWindow);
        stampedAt.ShouldBeGreaterThan(watermark!.Value, "the trailing watermark leaves the ad readable");
        stampedAt.ShouldBeLessThanOrEqualTo(runK, "a watermark advanced to run k's clock would have skipped it for good");

        await RunAtAsync(runKPlusOne, sender);

        MailsTo(sender, user).ShouldHaveSingleItem().Items.ShouldHaveSingleItem().JobAdId.ShouldBe(ad.Value);
        var match = (await MatchesAsync(user, ad)).ShouldHaveSingleItem();
        match.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (match.SentAt.ShouldNotBeNull() - stampedAt).ShouldBeLessThanOrEqualTo(BackgroundMatchingJob.TopMatchMailBound);
    }

    // security-auditor V2 through the real scan: a never-scanned user's first run reaches ColdStartDays
    // back, so it writes a fresh Top row for an ad ingested three days ago. The row is not mailed as
    // news. The control's fresh ad shows that the same run's send phase mails.
    [Fact]
    public async Task RunAsync_FreshTopMatchForAnAdIngestedThreeDaysAgo_IsPersistedButNotMailed()
    {
        var now = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 3, 31, 10, 0, 0, TimeSpan.Zero));
        var target = await RegisterAsync(Mine, now.AddMinutes(-1));
        var control = await RegisterAsync(Another, now.AddMinutes(-1));
        var oldAd = await SaveAsync(ImportTopAd(Mine, now.AddDays(-3)));
        var freshAd = await SaveAsync(ImportTopAd(Another, now.AddMinutes(-3)));
        var sender = Substitute.For<IEmailSender>();

        await RunAtAsync(now, sender);

        var match = (await MatchesAsync(target, oldAd)).ShouldHaveSingleItem();
        match.Grade.ShouldBe(NotifiableMatchGrade.Top);
        match.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        MailsTo(sender, target).ShouldBeEmpty();
        MailsTo(sender, control).ShouldHaveSingleItem().Items.ShouldHaveSingleItem().JobAdId.ShouldBe(freshAd.Value);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.JobAds.SingleAsync(ad => ad.Id == oldAd, Ct)).Archive(new FixedClock(now)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    // ADR 0170 (#2154): a preference the user left empty is open to every ad, so it confirms. A user who
    // states an occupation, the skill the ad requires and at most one of ort / anställningsform now gets
    // a Toppmatch, and the direct mail, for an ad that carries ANY value on the dimension left empty.
    // Before ADR 0170 the empty dimension confirmed nothing and the same ad graded Strong (the digest).
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task RunAsync_UserWhoLeftAPreferenceEmpty_IsMailedATopMatch_WhateverTheAdCarriesThere(
        bool statesRegion, bool statesEmployment)
    {
        var run = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 4, 7, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(Mine, run.AddHours(-1), statesRegion, statesEmployment);
        var ad = await SaveAsync(ImportTopAd(
            Mine,
            run.AddMinutes(-3),
            region: statesRegion ? Mine.Region : Another.Region,
            employment: statesEmployment ? Mine.Employment : Another.Employment));
        var sender = Substitute.For<IEmailSender>();

        await RunAtAsync(run, sender);

        var match = (await MatchesAsync(user, ad)).ShouldHaveSingleItem();
        match.Grade.ShouldBe(NotifiableMatchGrade.Top);
        match.NotificationStatus.ShouldBe(NotificationStatus.Sent);
        var mail = MailsTo(sender, user).ShouldHaveSingleItem();
        mail.Items.ShouldHaveSingleItem().JobAdId.ShouldBe(ad.Value);
    }

    // The contradiction floor is untouched: a user who STATES ort and employment, and an ad that carries
    // another ort, still gets no row and no mail. The control ad matches on every dimension and IS mailed,
    // alone: the scan reached the user, so the absence of a mail for the other ad is the floor's doing.
    [Fact]
    public async Task RunAsync_UserWhoStatesAPreferenceTheAdContradicts_IsNotMailed()
    {
        var run = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 4, 14, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(Mine, run.AddHours(-1));
        var contradicted = await SaveAsync(ImportTopAd(Mine, run.AddMinutes(-4), region: Another.Region));
        var control = await SaveAsync(ImportTopAd(Mine, run.AddMinutes(-3)));
        var sender = Substitute.For<IEmailSender>();

        await RunAtAsync(run, sender);

        (await MatchesAsync(user, contradicted)).ShouldBeEmpty();
        MailsTo(sender, user).ShouldHaveSingleItem().Items.ShouldHaveSingleItem().JobAdId.ShouldBe(control.Value);
    }

    // Klas 2026-10-13: Distans-only is a STATED ort, so it stays neutral. A consenting user whose only ort choice is
    // Distans, with employment and the required skill stated, gets a Strong row (employment confirms, the ort does
    // not) for an on-site ad whose requirements are all met: never Top, so never the direct mail. The control user
    // (nothing ticked for ort, otherwise identical) gets the Toppmatch mail for the same kind of ad, so the absence
    // for the Distans-only user is the rule's doing and not the scan missing her.
    [Fact]
    public async Task RunAsync_DistansOnlyUser_GetsAStrongRowAndNoDirectMail_ForAnOnSiteAdWithEveryRequirementMet()
    {
        var run = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 4, 21, 10, 0, 0, TimeSpan.Zero));
        var distans = await RegisterAsync(Mine, run.AddHours(-1), statesRegion: false, ticksDistans: true);
        var control = await RegisterAsync(Another, run.AddHours(-1), statesRegion: false);
        var onSiteForDistans = await SaveAsync(ImportTopAd(Mine, run.AddMinutes(-3), region: "reg-on-site-" + _run));
        var onSiteForControl = await SaveAsync(ImportTopAd(Another, run.AddMinutes(-3), region: "reg-on-site-" + _run));
        var sender = Substitute.For<IEmailSender>();

        await RunAtAsync(run, sender);

        var strong = (await MatchesAsync(distans, onSiteForDistans)).ShouldHaveSingleItem();
        strong.Grade.ShouldBe(NotifiableMatchGrade.Strong);
        MailsTo(sender, distans).ShouldBeEmpty();

        (await MatchesAsync(control, onSiteForControl)).ShouldHaveSingleItem().Grade.ShouldBe(NotifiableMatchGrade.Top);
        MailsTo(sender, control).ShouldHaveSingleItem().Items.ShouldHaveSingleItem().JobAdId.ShouldBe(onSiteForControl.Value);
    }

    // ADR 0217: the mail's own time is the lower bound, strict, in SQL over the jsonb. The scan stores the row at its own
    // clock whether the mail is on or not. The second ad comes in after the mail was turned on and is mailed.
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task RunAsync_ATopMatchStoredAroundTheMailsOn_IsMailedOnlyWhenItCameAfter(int onAtSecond, bool mailed)
    {
        var first = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 5, 19, 10, 0, 0, TimeSpan.Zero));
        var second = CronMinuteField.NextAfter(Cron, first);
        var user = await RegisterAsync(Mine, first.AddHours(-1), toppmatchMail: false);
        var around = await SaveAsync(ImportTopAd(Mine, first.AddMinutes(-4)));
        var sender = Substitute.For<IEmailSender>();

        if (onAtSecond <= 0)
            await SetMailAsync(user, MailChoice.TopMatch, on: true, first.AddSeconds(onAtSecond));
        await RunAtAsync(first, sender);
        if (onAtSecond > 0)
            await SetMailAsync(user, MailChoice.TopMatch, on: true, first.AddSeconds(onAtSecond));
        MailsTo(sender, user).Count.ShouldBe(mailed ? 1 : 0);

        var after = await SaveAsync(ImportTopAd(Mine, second.AddMinutes(-3)));
        await RunAtAsync(second, sender);

        MailsTo(sender, user).SelectMany(mail => mail.Items).Select(item => item.JobAdId)
            .ShouldBe(mailed ? [around.Value, after.Value] : [after.Value]);
        (await MatchesAsync(user, around)).ShouldHaveSingleItem()
            .NotificationStatus.ShouldBe(mailed ? NotificationStatus.Sent : NotificationStatus.Pending);
    }

    // #2138 (ADR 0208, Amendment 2026-12-23). The mailed match is deleted when its ad has ended. The source then sends the
    // ad again, the next run reads its ingest time a second time (the settle window, D2), and the consent is turned off
    // and on, which refills seven days back. The ad stays Archived, so it gets no new row and no second mail. The active
    // ad is the control: its row stays, and the refill writes it anew, so both later runs did reach this user.
    [Fact]
    public async Task RunAsync_AfterTheMatchOfAnEndedAdWasDeleted_WritesNoNewRow_AndMailsTheAdOnce()
    {
        var first = CronMinuteField.NextAfter(Cron, new DateTimeOffset(2031, 4, 28, 10, 0, 0, TimeSpan.Zero));
        var second = CronMinuteField.NextAfter(Cron, first);
        var third = CronMinuteField.NextAfter(Cron, second);
        var user = await RegisterAsync(Mine, first.AddHours(-1));
        var ended = await SaveAsync(ImportTopAd(Mine, first.AddMinutes(-1)));
        var active = await SaveAsync(ImportTopAd(Mine, first.AddMinutes(-1)));
        var sender = Substitute.For<IEmailSender>();
        await RunAtAsync(first, sender);
        MailsTo(sender, user).ShouldHaveSingleItem().Items.Select(item => item.JobAdId)
            .ShouldBe([ended.Value, active.Value], ignoreOrder: true);

        await ArchiveAsync(ended, first);
        await RunEndedAdRetentionAsync();

        (await MatchesAsync(user, ended)).ShouldBeEmpty();
        var kept = (await MatchesAsync(user, active)).ShouldHaveSingleItem();
        kept.NotificationStatus.ShouldBe(NotificationStatus.Sent);

        (await SendAgainFromTheSourceAsync(ended, first)).ShouldBe(JobAdStatus.Archived);
        await RunAtAsync(second, sender);

        (await MatchesAsync(user, ended)).ShouldBeEmpty();
        (await MatchesAsync(user, active)).ShouldHaveSingleItem().Id.ShouldBe(kept.Id);

        await SetConsentAsync(user, enabled: false, second.AddSeconds(1));
        (await MatchesAsync(user, active)).ShouldBeEmpty();
        await GiveTheWatchWithTheToppmatchMailAsync(user, second.AddSeconds(2));
        await RunAtAsync(third, sender);

        (await MatchesAsync(user, ended)).ShouldBeEmpty();
        (await MatchesAsync(user, active)).ShouldHaveSingleItem()
            .NotificationStatus.ShouldBe(NotificationStatus.Withheld);
        MailsTo(sender, user).Count.ShouldBe(1);
    }

    // #1665 (ADR 0211 D4). The report mails an evening ad as a followed company's. The reader consents to matching the next
    // morning, and the first scan reads the ad again. It is not mailed a second time while the follow consent stands.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_AnAdTheReportMailedAsAFollowedCompanys_IsNotMailedAgainAsATopMatch(bool followConsentStands)
    {
        await PeriodicReportRig.EmptyTheQueueAsync(fixture);
        var report = PeriodicReportRig.MondayNightAfter(new DateTimeOffset(2031, 5, 7, 0, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(Mine, report.AddDays(-2), matching: false);
        var mailed = await SaveAsync(ImportTopAd(Mine, report.AddHours(-4)));
        await FollowedCompanyHitAsync(user, mailed, report.AddHours(-2));
        var sender = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(fixture, sender, report, Ct)).ShouldBe(1);
        PeriodicReportRig.ReportsTo(sender, user.Email).ShouldHaveSingleItem()
            .FollowedCompanies.ShouldNotBeNull().Count.Total.ShouldBe(1);

        await GiveTheWatchWithTheToppmatchMailAsync(user, report.AddHours(7));
        if (!followConsentStands)
            await SetMailAsync(user, MailChoice.FollowedCompany, on: false, report.AddHours(7));
        var scan = CronMinuteField.NextAfter(Cron, report.AddHours(7));
        var fresh = await SaveAsync(ImportTopAd(Mine, scan.AddMinutes(-3)));
        await RunAtAsync(scan, sender);

        MailsTo(sender, user).ShouldHaveSingleItem().Items.Select(item => item.JobAdId)
            .ShouldBe(followConsentStands ? [fresh.Value] : [mailed.Value, fresh.Value], ignoreOrder: true);
        var match = (await MatchesAsync(user, mailed)).ShouldHaveSingleItem();
        match.Grade.ShouldBe(NotifiableMatchGrade.Top);
        match.NotificationStatus.ShouldBe(followConsentStands ? NotificationStatus.Pending : NotificationStatus.Sent);
    }

    private async Task FollowedCompanyHitAsync(Recipient user, JobAdId ad, DateTimeOffset at)
    {
        // Only what is found after the consent is mailed.
        await SetMailAsync(user, MailChoice.FollowedCompany, on: true, at.AddHours(-1));
        var orgNr = "55" + Random.Shared.Next(100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
        var clock = new FixedClock(at);
        var watch = CompanyWatch.Follow(user.UserId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.CompanyWatches.Add(watch);
        db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(user.UserId, ad, watch.Id, clock).Value);
        await db.SaveChangesAsync(Ct);
    }

    private async Task SetMailAsync(Recipient user, MailChoice mail, bool on, DateTimeOffset at)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.JobSeekers.SingleAsync(seeker => seeker.UserId == user.UserId, Ct)).SetMail(mail, on, new FixedClock(at));
        await db.SaveChangesAsync(Ct);
    }

    // The mail's own switch, on an account whose watch is off (ADR 0217): the one act gives both.
    private async Task GiveTheWatchWithTheToppmatchMailAsync(Recipient user, DateTimeOffset at)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Substitute.For<ICurrentUser>();
        owner.UserId.Returns(user.UserId);
        (await new UpdateMailChoicesCommandHandler(db, owner, new FixedClock(at))
            .Handle(new UpdateMailChoicesCommand(TopMatch: true, GrantsWatch: true), Ct)).Value.WatchGranted.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task ArchiveAsync(JobAdId id, DateTimeOffset at)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.JobAds.SingleAsync(ad => ad.Id == id, Ct)).Archive(new FixedClock(at)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task RunEndedAdRetentionAsync()
    {
        using var scope = fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EndedAdMatchRetentionWorker>().RunAsync(Ct);
    }

    // The ingest's own path: the same external id through the real command, whose handler updates the stored ad.
    private async Task<JobAdStatus> SendAgainFromTheSourceAsync(JobAdId id, DateTimeOffset at)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = (await db.JobAds.AsNoTracking().SingleAsync(ad => ad.Id == id, Ct)).External!.ExternalId;
        var payload = $"{{\"id\":\"{externalId}\",\"occupation_group\":{{\"concept_id\":\"{Mine.Group}\"}}}}";
        var outcome = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(
            new UpsertExternalJobAdCommand(JobSource.Platsbanken, externalId, new JobAdImportItem(
                ExternalId: externalId, Title: "Testtjänst igen", CompanyName: "Test AB", Description: "beskrivning",
                Url: $"https://example.test/jobs/{externalId}", ApplicationUrl: null, PublishedAt: at,
                ExpiresAt: at.AddDays(60), SanitizedRawPayload: payload, Facets: TestFacets.FromPayload(payload),
                Requirements: [], DeclaredContacts: [])), Ct);
        outcome.IsSuccess.ShouldBeTrue();

        using var readScope = fixture.Services.CreateScope();
        var stored = await readScope.ServiceProvider.GetRequiredService<AppDbContext>().JobAds.AsNoTracking()
            .SingleAsync(ad => ad.Id == id, Ct);
        stored.Title.ShouldBe("Testtjänst igen", "the source's update must reach the stored ad");
        return stored.Status;
    }

    private async Task SetConsentAsync(Recipient user, bool enabled, DateTimeOffset at)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var owner = Substitute.For<ICurrentUser>();
        owner.UserId.Returns(user.UserId);
        (await new UpdateNotificationConsentCommandHandler(db, owner, new FixedClock(at))
            .Handle(new UpdateNotificationConsentCommand(enabled), Ct)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    private async Task RunAtAsync(DateTimeOffset at, IEmailSender sender, IServiceScopeFactory? scopes = null)
    {
        scopes ??= fixture.Services.GetRequiredService<IServiceScopeFactory>();
        var clock = new FixedClock(at);
        await new BackgroundMatchingJob(
                scopes,
                new TopMatchMailDispatcher(scopes, sender, clock, NullLogger<TopMatchMailDispatcher>.Instance),
                clock,
                NullLogger<BackgroundMatchingJob>.Instance)
            .RunAsync(Ct);
    }

    private static List<MatchNotificationEmail> MailsTo(IEmailSender sender, Recipient recipient) =>
    [
        .. sender.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IEmailSender.SendMatchNotificationEmailAsync)
                           && (string?)call.GetArguments()[0] == recipient.Email)
            .Select(call => (MatchNotificationEmail)call.GetArguments()[1]!),
    ];

    private async Task<Recipient> RegisterAsync(
        Profile profile,
        DateTimeOffset at,
        bool statesRegion = true,
        bool statesEmployment = true,
        bool ticksDistans = false,
        bool matching = true,
        bool toppmatchMail = true)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"top-mail-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        var clock = new FixedClock(at);
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        var preferences = MatchPreferences.Create(
            [profile.Group],
            statesRegion ? [profile.Region] : [],
            statesEmployment ? [profile.Employment] : [],
            preferredSkills: [profile.Skill],
            preferredRemote: ticksDistans);
        preferences.IsSuccess.ShouldBeTrue();
        seeker.UpdateMatchPreferences(preferences.Value, clock);
        if (matching)
        {
            seeker.UpdateNotificationConsent(enabled: true, clock);
            if (toppmatchMail)
                seeker.SetMail(MailChoice.TopMatch, on: true, clock);
        }


        var db = sp.GetRequiredService<AppDbContext>();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        return new Recipient(user.Id, email);
    }

    // Top for a user of the same profile: occupation, region and employment match, and the ad requires a
    // skill the user confirms. The terms are the pair JobAdKeywordExtractor writes when the employer
    // states a must-have skill that the text also names: a Requirement term and a Skill term on one concept.
    private static JobAd ImportTopAd(
        Profile profile, DateTimeOffset ingestedAt, string? region = null, string? employment = null)
    {
        var terms = ExtractedTerms.From(
        [
            new ExtractedTerm(profile.Skill, "Testkompetens", ExtractedTermKind.Skill,
                ExtractedTermSource.Description, "Testkompetens", profile.Skill, 1),
            new ExtractedTerm(profile.Skill, "Testkompetens", ExtractedTermKind.Requirement,
                ExtractedTermSource.MustHave, "Testkompetens", profile.Skill, 1),
        ]);
        return Import(profile.Group, region ?? profile.Region, employment ?? profile.Employment, ingestedAt,
            TestKeywordExtraction.Returning(terms));
    }

    private JobAd ImportUnrelatedAd(DateTimeOffset ingestedAt) =>
        Import($"none-{_run}", region: null, employment: null, ingestedAt, TestKeywordExtraction.None);

    private static JobAd Import(
        string group, string? region, string? employment, DateTimeOffset ingestedAt, JobAdTermExtraction extract)
    {
        var externalId = $"top-mail-{Guid.NewGuid():N}";
        var regionJson = region is null ? "null" : $"{{\"region_concept_id\":\"{region}\"}}";
        var employmentJson = employment is null ? "null" : $"{{\"concept_id\":\"{employment}\"}}";
        var payload = $"{{\"id\":\"{externalId}\",\"occupation_group\":{{\"concept_id\":\"{group}\"}},"
            + $"\"workplace_address\":{regionJson},\"employment_type\":{employmentJson}}}";
        var imported = JobAd.Import("Testtjänst", Company.Create("Test AB").Value, "beskrivning",
            $"https://example.test/jobs/{externalId}",
            ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: payload, facets: TestFacets.FromPayload(payload), declaredContacts: [],
            publishedAt: ingestedAt.AddDays(-1), expiresAt: ingestedAt.AddDays(60),
            clock: new FixedClock(ingestedAt), applicationUrl: null, extractTerms: extract);
        imported.IsSuccess.ShouldBeTrue();
        imported.Value.CreatedAt.ShouldBe(ingestedAt);
        return imported.Value;
    }

    private async Task<JobAdId> SaveAsync(JobAd ad)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.JobAds.Add(ad);
        await db.SaveChangesAsync(Ct);
        return ad.Id;
    }

    private async Task<List<UserJobAdMatch>> MatchesAsync(Recipient user, JobAdId ad)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
            .Where(match => match.UserId == user.UserId && match.JobAdId == ad)
            .ToListAsync(Ct);
    }

    private async Task<DateTimeOffset?> WatermarkAsync(Recipient user)
    {
        using var scope = fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().JobSeekers.AsNoTracking()
            .SingleAsync(seeker => seeker.UserId == user.UserId, Ct)).LastMatchScanAt;
    }

    // Records which ads each full batch scored, by the profile's occupation group, which is unique to
    // this test's users.
    private sealed class RecordingScorer(IMatchScorer inner) : IMatchScorer
    {
        private readonly List<(IReadOnlyList<string> Groups, IReadOnlyList<JobAdId> Ads)> _fullBatches = [];

        public List<IReadOnlyList<JobAdId>> BatchesFor(Profile profile) =>
            [.. _fullBatches.Where(batch => batch.Groups.Contains(profile.Group)).Select(batch => batch.Ads)];

        public ValueTask<MatchScore> ScoreAsync(
            JobAdId jobAdId, CandidateMatchProfile profile, CancellationToken cancellationToken) =>
            inner.ScoreAsync(jobAdId, profile, cancellationToken);

        public ValueTask<IReadOnlyDictionary<JobAdId, MatchScore>> ScoreBatchAsync(
            IReadOnlyList<JobAdId> jobAdIds, CandidateMatchProfile profile, CancellationToken cancellationToken) =>
            inner.ScoreBatchAsync(jobAdIds, profile, cancellationToken);

        public ValueTask<FullScoredMatch> ScoreFullAsync(
            JobAdId jobAdId, FullCandidateMatchProfile profile, CancellationToken cancellationToken) =>
            inner.ScoreFullAsync(jobAdId, profile, cancellationToken);

        public ValueTask<IReadOnlyDictionary<JobAdId, FullScoredMatch>> ScoreFullBatchAsync(
            IReadOnlyList<JobAdId> jobAdIds, FullCandidateMatchProfile profile, CancellationToken cancellationToken)
        {
            _fullBatches.Add((profile.Fast.SsykGroupConceptIds, jobAdIds));
            return inner.ScoreFullBatchAsync(jobAdIds, profile, cancellationToken);
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
