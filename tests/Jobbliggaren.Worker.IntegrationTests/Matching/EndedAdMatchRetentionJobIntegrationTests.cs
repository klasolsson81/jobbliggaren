using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Jobs.DigestDispatch;
using Jobbliggaren.Application.Matching.Jobs.StrandedMatchReaper;
using Jobbliggaren.Domain.Common;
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
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Matching;

/// <summary>
/// #2138 (ADR 0208, Amendment 2026-12-23) — the nightly deletion of matches whose ad has ended, resolved from the
/// Worker's own registrations and run against real Postgres: it deletes with <c>ExecuteDeleteAsync</c>, which EF
/// InMemory cannot run. That no ad is mailed twice is in <see cref="BackgroundMatchingJobTopMatchMailTests"/>.
/// </summary>
[Collection("Worker")]
public sealed class EndedAdMatchRetentionJobIntegrationTests(WorkerTestFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 6, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunAsync_DeletesTheMatchesOfEndedAds_KeepsThoseOfActiveAds_AndASecondRunDeletesNothing()
    {
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var active = await SeedAdAsync("Aktiv");
        var archived = await SeedAdAsync("Avslutad");
        var erased = await SeedAdAsync("Raderad");
        foreach (var user in new[] { userA, userB })
        {
            foreach (var ad in new[] { active, archived, erased })
                await SeedMatchAsync(user, ad, Now);
        }
        await ChangeAdAsync(archived, ad => ad.Archive(new FixedClock(Now)));
        await ChangeAdAsync(erased, ad => ad.Erase(new FixedClock(Now)));

        await RunRetentionAsync();

        (await AdsWithAMatchAsync(userA)).ShouldBe([active]);
        (await AdsWithAMatchAsync(userB)).ShouldBe([active]);
        var kept = await MatchAsync(userA, active);

        await RunRetentionAsync();

        (await AdsWithAMatchAsync(userA)).ShouldBe([active]);
        (await AdsWithAMatchAsync(userB)).ShouldBe([active]);
        (await MatchAsync(userA, active)).Id.ShouldBe(kept.Id);
    }

    // The ad's status alone decides: an ended ad's match goes whatever its mail came to, however new it is, and an active
    // ad's match stays however old it is.
    [Theory]
    [InlineData(NotificationStatus.Pending)]
    [InlineData(NotificationStatus.Sent)]
    [InlineData(NotificationStatus.Failed)]
    [InlineData(NotificationStatus.Withheld)]
    public async Task RunAsync_WhateverTheMailCameTo_TheAdsStatusDecides(NotificationStatus status)
    {
        var user = Guid.NewGuid();
        var active = await SeedAdAsync("Aktiv");
        var ended = await SeedAdAsync("Avslutad");
        await SeedMatchAsync(user, active, Now.AddDays(-90), status);
        await SeedMatchAsync(user, ended, DateTimeOffset.UtcNow, status);
        await ChangeAdAsync(ended, ad => ad.Archive(new FixedClock(Now)));

        await RunRetentionAsync();

        (await AdsWithAMatchAsync(user)).ShouldBe([active]);
    }

    // A send that never completed leaves its row Queued. The row waits for the reaper, which fails it after 48 hours, and
    // the retention run that follows the same night deletes it.
    [Fact]
    public async Task RunAsync_AStrandedQueuedRowOfAnEndedAd_WaitsForTheReaper_AndIsDeletedAfterIt()
    {
        var user = Guid.NewGuid();
        var ended = await SeedAdAsync("Avslutad");
        await SeedMatchAsync(user, ended, Now.AddHours(-49), NotificationStatus.Queued);
        await ChangeAdAsync(ended, ad => ad.Archive(new FixedClock(Now)));

        await RunRetentionAsync();

        (await MatchAsync(user, ended)).NotificationStatus.ShouldBe(NotificationStatus.Queued);

        using (var scope = fixture.Services.CreateScope())
        {
            await new StrandedMatchReaperJob(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                new FixedClock(Now), NullLogger<StrandedMatchReaperJob>.Instance).RunAsync(Ct);
        }
        await RunRetentionAsync();

        (await AdsWithAMatchAsync(user)).ShouldBeEmpty();
    }

    // The collision the Queued rule prevents. The digest claims every Pending Strong row, an ended ad's too, and sends
    // before it marks them Sent. Were the ended ad's row deleted during the send, that save would find one row too few
    // and roll back, and the active ad's row would stay Queued although its mail went out.
    [Fact]
    public async Task RunAsync_WhileADigestIsBeingSent_LeavesTheClaimedRows_AndTheDigestRecordsItsMail()
    {
        var (user, email) = await RegisterDigestUserAsync();
        var active = await SeedAdAsync("Aktiv");
        var ended = await SeedAdAsync("Avslutad");
        await SeedMatchAsync(user, active, Now);
        await SeedMatchAsync(user, ended, Now);
        await ChangeAdAsync(ended, ad => ad.Archive(new FixedClock(Now)));
        var sender = Substitute.For<IEmailSender>();
        var sends = 0;
        sender.SendMatchNotificationEmailAsync(email, Arg.Any<MatchNotificationEmail>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                sends++;
                await RunRetentionAsync();
            });

        await RunDigestAsync(sender);

        sends.ShouldBe(1, "the retention must run during the send");
        (await MatchAsync(user, active)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await MatchAsync(user, ended)).NotificationStatus.ShouldBe(NotificationStatus.Sent);

        await RunRetentionAsync();

        (await AdsWithAMatchAsync(user)).ShouldBe([active]);
    }

    private async Task RunRetentionAsync()
    {
        using var scope = fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EndedAdMatchRetentionWorker>().RunAsync(Ct);
    }

    private async Task RunDigestAsync(IEmailSender sender)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        await new DigestDispatchJob(sp.GetRequiredService<AppDbContext>(), sender,
            sp.GetRequiredService<IUserAccountService>(), sp.GetRequiredService<IMatchProfileBuilder>(),
            sp.GetRequiredService<IPerUserJobAdSearchQuery>(), new FixedClock(Now),
            sp.GetRequiredService<IOptions<DigestDispatchOptions>>(),
            NullLogger<DigestDispatchJob>.Instance).RunAsync(DigestCadence.Weekly, Ct);
    }

    private async Task<(Guid UserId, string Email)> RegisterDigestUserAsync()
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"ended-ad-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        var clock = new FixedClock(Now);
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        var db = sp.GetRequiredService<AppDbContext>();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        return (user.Id, email);
    }

    private async Task<JobAdId> SeedAdAsync(string title)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = $"ended-ad-{Guid.NewGuid():N}";
        var payload = $"{{\"id\":\"{externalId}\"}}";
        var ad = JobAd.Import(
            title, Company.Create("Test AB").Value, "beskrivning", $"https://example.test/jobs/{externalId}",
            ExternalReference.Create(JobSource.Platsbanken, externalId).Value, rawPayload: payload,
            facets: TestFacets.FromPayload(payload), declaredContacts: [], publishedAt: Now.AddDays(-1),
            expiresAt: Now.AddDays(60), clock: new FixedClock(Now), applicationUrl: null,
            extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(ad);
        await db.SaveChangesAsync(Ct);
        return ad.Id;
    }

    private async Task ChangeAdAsync(JobAdId id, Func<JobAd, Result> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(await db.JobAds.SingleAsync(ad => ad.Id == id, Ct)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
    }

    // A match as the scan writes it, moved to the asked status by the transitions the mail jobs and the reaper use.
    private async Task SeedMatchAsync(
        Guid user, JobAdId ad, DateTimeOffset at, NotificationStatus status = NotificationStatus.Pending)
    {
        var clock = new FixedClock(at);
        var match = status == NotificationStatus.Withheld
            ? UserJobAdMatch.CreateWithheld(user, ad, NotifiableMatchGrade.Strong, [], clock).Value
            : UserJobAdMatch.Create(user, ad, NotifiableMatchGrade.Strong, [], clock).Value;
        if (status is NotificationStatus.Queued or NotificationStatus.Sent or NotificationStatus.Failed)
            match.MarkQueued().IsSuccess.ShouldBeTrue();
        if (status == NotificationStatus.Sent)
            match.MarkSent(clock).IsSuccess.ShouldBeTrue();
        if (status == NotificationStatus.Failed)
            match.MarkFailed().IsSuccess.ShouldBeTrue();
        match.NotificationStatus.ShouldBe(status);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserJobAdMatches.Add(match);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<JobAdId>> AdsWithAMatchAsync(Guid user)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
            .Where(match => match.UserId == user)
            .Select(match => match.JobAdId)
            .ToListAsync(Ct);
    }

    private async Task<UserJobAdMatch> MatchAsync(Guid user, JobAdId ad)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
            .SingleAsync(match => match.UserId == user && match.JobAdId == ad, Ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
