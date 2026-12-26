using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Notifications;
using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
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
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// #1665 (ADR 0211) — the report lists the Top matches a Toppmatch mail has sent, and only those. On real Postgres, with
/// the Toppmatch mail sent by its own dispatcher before the report runs.
/// </summary>
[Collection("Worker")]
public sealed class MailedTopMatchesInTheReportTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task WhatTheToppmatchMailSent_IsListedOnce_ItsRowUnchanged_AndWhatItNeverSentIsANumber()
    {
        var (userId, email) = await SeekerAsync();
        await MatchAsync(userId, "För gammal för direktmejl", NotifiableMatchGrade.Top, Now.AddDays(-3));
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-5));
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddHours(-4));
        await SendToppmatchMailsAsync(Now.AddHours(-3));
        await MatchAsync(userId, "Efter mejlet", NotifiableMatchGrade.Top, Now.AddHours(-1));
        var before = await RowsAsync(userId);
        before["Mejlad direkt"].Status.ShouldBe(NotificationStatus.Sent);
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        Titles(matches.MailedTop).ShouldBe(["Mejlad direkt"]);
        Titles(matches.Good).ShouldBe(["Bra"]);
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 2, Limit: 2));
        var after = await RowsAsync(userId);
        foreach (var title in new[] { "Mejlad direkt", "För gammal för direktmejl", "Efter mejlet" })
            after[title].ShouldBe(before[title], "the report changes no Top row");

        var nextWeek = PeriodicReportRig.MondayNightAfter(Now);
        await MatchAsync(userId, "Bra igen", NotifiableMatchGrade.Good, nextWeek.AddHours(-1));
        (await PeriodicReportRig.RunAsync(fixture, sender, nextWeek, Ct)).ShouldBe(1);
        PeriodicReportRig.ReportsTo(sender, email)[^1].Matches.ShouldNotBeNull().MailedTop.ShouldBeNull();
    }

    [Fact]
    public async Task WithTheToppmatchMailPaused_TheListIsGone_AndTheNumberStays()
    {
        var (userId, email) = await SeekerAsync();
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-5));
        await SendToppmatchMailsAsync(Now.AddHours(-4));
        await ChangeAsync(userId, Now.AddHours(-3), (seeker, clock) => seeker.SetTopMatchMail(on: false, clock));
        await MatchAsync(userId, "Bra", NotifiableMatchGrade.Good, Now.AddHours(-1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        var matches = PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        matches.MailedTop.ShouldBeNull();
        matches.Others.ShouldBe(new OtherMatchCounts(Good: 0, Top: 1, Limit: 1));
    }

    [Fact]
    public async Task WithNothingNew_AMailedTopMatchCausesNoReport()
    {
        var (userId, _) = await SeekerAsync();
        await MatchAsync(userId, "Mejlad direkt", NotifiableMatchGrade.Top, Now.AddHours(-5));
        await SendToppmatchMailsAsync(Now.AddHours(-4));

        (await PeriodicReportRig.RunAsync(fixture, Substitute.For<IEmailSender>(), Now, Ct)).ShouldBe(0);
    }

    private static IEnumerable<string> Titles(MatchReportList? list) =>
        list.ShouldNotBeNull().Items.Select(item => item.JobTitle);

    private async Task SendToppmatchMailsAsync(DateTimeOffset at) =>
        (await new TopMatchMailDispatcher(
                fixture.Services.GetRequiredService<IServiceScopeFactory>(),
                Substitute.For<IEmailSender>(),
                new FixedClock(at),
                NullLogger<TopMatchMailDispatcher>.Instance)
            .DispatchAsync(MailPacingRule.TopMatch, Ct)).ShouldBe(1);

    private Task ChangeAsync(Guid userId, DateTimeOffset at, Action<JobSeeker, IDateTimeProvider> change) =>
        SaveAsync(async db => change(
            await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct), new FixedClock(at)));

    private async Task<(Guid UserId, string Email)> SeekerAsync()
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"report-mailed-top-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        // Before every choice and row a test seeds.
        var clock = new FixedClock(Now.AddDays(-31));
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        seeker.UpdateGoodMatchReportMail(enabled: true, clock);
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

    private async Task<Dictionary<string, (NotificationStatus Status, DateTimeOffset? SentAt)>> RowsAsync(Guid userId)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                select new { ad.Title, match.NotificationStatus, match.SentAt })
            .ToDictionaryAsync(row => row.Title, row => (row.NotificationStatus, row.SentAt), Ct);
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
