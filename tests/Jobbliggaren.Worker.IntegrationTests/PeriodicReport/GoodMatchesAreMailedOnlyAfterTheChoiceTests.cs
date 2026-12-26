using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.Common;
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
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211, Amendment 2026-12-26) — the report lists a Good match only when the recipient has chosen it, and only
/// one that was stored after the choice. On real Postgres, where the choice is a key in the jsonb preferences and the
/// bound is a comparison with its stamp.
/// </summary>
[Collection("Worker")]
public sealed class GoodMatchesAreMailedOnlyAfterTheChoiceTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // Every account that consented to e-mail before the release: its rows have no choice, and the release makes none.
    [Fact]
    public async Task WithoutTheChoice_GoodMatchesAreCountedAndNeverListed_AndCauseNoMail()
    {
        var (userId, email) = await SeekerAsync(chosenAt: null);
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddHours(-2));
        var sender = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(0);

        await MatchAsync(userId, "Stark", NotifiableMatchGrade.Strong, Now.AddHours(-1));
        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        matches.Good.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 1, Top: 0, Limit: 1));
        (await StatusesAsync(userId)).ShouldBe(new Dictionary<string, NotificationStatus>
        {
            ["Bra"] = NotificationStatus.Pending,
            ["Stark"] = NotificationStatus.Sent,
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task OnlyAGoodMatchStoredStrictlyAfterTheChoice_IsMailed_AndOnlyOnce()
    {
        var chosenAt = Now.AddHours(-5);
        var (userId, email) = await SeekerAsync(chosenAt);
        await MatchAsync(userId, "Före", NotifiableMatchGrade.Good, chosenAt.AddMinutes(-1));
        await MatchAsync(userId, "Samtidigt", NotifiableMatchGrade.Good, chosenAt);
        await MatchAsync(userId, "Efter", NotifiableMatchGrade.Good, chosenAt.AddMinutes(1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(1), Ct)).ShouldBe(0);
        (await PeriodicReportRig.RunAsync(fixture, sender, PeriodicReportRig.MondayNightAfter(Now), Ct)).ShouldBe(0);

        GoodTitles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem()).ShouldBe(["Efter"]);
        (await StatusesAsync(userId)).ShouldBe(new Dictionary<string, NotificationStatus>
        {
            ["Före"] = NotificationStatus.Pending,
            ["Samtidigt"] = NotificationStatus.Pending,
            ["Efter"] = NotificationStatus.Sent,
        }, ignoreOrder: true);
    }

    // The grant that turns the choice on by itself: off and on again stamps it anew, and a repeated yes moves nothing.
    [Fact]
    public async Task GoodMatchesStoredWhileEmailWasOff_AreNotMailedWhenItIsTurnedOnAgain()
    {
        var (userId, email) = await SeekerAsync(chosenAt: null);
        await ChangeAsync(userId, Now.AddDays(-2), (seeker, clock) => seeker.UpdateNotificationMailConsent(false, clock));
        await MatchAsync(userId, "Medan det var av", NotifiableMatchGrade.Good, Now.AddDays(-1).AddHours(-1));
        await ChangeAsync(userId, Now.AddDays(-1),
            (seeker, clock) => seeker.GrantNotificationMailConsentCoveringTheReport(clock).Good.ShouldBeTrue());
        await MatchAsync(userId, "Ny", NotifiableMatchGrade.Good, Now.AddDays(-1).AddHours(1));
        await ChangeAsync(userId, Now.AddHours(-1),
            (seeker, clock) => seeker.GrantNotificationMailConsentCoveringTheReport(clock).Good.ShouldBeFalse());
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        GoodTitles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem()).ShouldBe(["Ny"]);
    }

    // The report off is a pause: on again it takes with it what was stored meanwhile, up to the age every row has, and the
    // choice of Good matches keeps its stamp.
    [Fact]
    public async Task MatchesStoredWhileTheReportWasOff_AreMailedWhenItIsOnAgain_ButNoneOlderThanFourteenDays()
    {
        var chosenAt = Now.AddDays(-30);
        var (userId, email) = await SeekerAsync(chosenAt);
        await ChangeAsync(userId, Now.AddDays(-20), (seeker, clock) => seeker.SetPeriodicReportMail(on: false, clock));
        await MatchAsync(userId, "Bra, femton dagar", NotifiableMatchGrade.Good, Now.AddDays(-15));
        await MatchAsync(userId, "Bra, tretton dagar", NotifiableMatchGrade.Good, Now.AddDays(-13));
        await MatchAsync(userId, "Stark, femton dagar", NotifiableMatchGrade.Strong, Now.AddDays(-15));
        await MatchAsync(userId, "Stark, tretton dagar", NotifiableMatchGrade.Strong, Now.AddDays(-13));
        var sender = Substitute.For<IEmailSender>();
        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(0);

        await ChangeAsync(userId, Now, (seeker, clock) => seeker.SetPeriodicReportMail(on: true, clock));
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(1), Ct)).ShouldBe(1);

        var mail = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem();
        GoodTitles(mail).ShouldBe(["Bra, tretton dagar"]);
        mail.Matches!.Strong.ShouldNotBeNull().Items.Select(item => item.JobTitle).ShouldBe(["Stark, tretton dagar"]);
        (await StatusesAsync(userId))["Bra, femton dagar"].ShouldBe(NotificationStatus.Pending);
    }

    private static IEnumerable<string> GoodTitles(PeriodicReportEmail mail) =>
        mail.Matches.ShouldNotBeNull().Good.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    private Task ChangeAsync(Guid userId, DateTimeOffset at, Action<JobSeeker, IDateTimeProvider> change) =>
        SaveAsync(async db => change(
            await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct), new FixedClock(at)));

    private async Task<(Guid UserId, string Email)> SeekerAsync(DateTimeOffset? chosenAt)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"report-stored-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        // Before every choice and row a test seeds.
        var clock = new FixedClock(Now.AddDays(-31));
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        if (chosenAt is { } at)
            seeker.UpdateGoodMatchReportMail(enabled: true, new FixedClock(at));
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

    private async Task<Dictionary<string, NotificationStatus>> StatusesAsync(Guid userId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                select new { ad.Title, match.NotificationStatus })
            .ToDictionaryAsync(row => row.Title, row => row.NotificationStatus, Ct);
    }

    private async Task SaveAsync(Func<AppDbContext, Task> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await change(db);
        await db.SaveChangesAsync(Ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
