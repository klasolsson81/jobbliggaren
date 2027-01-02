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
/// #1665 (ADR 0217) — the report lists the matches of a grade only when the recipient has turned that grade's mail on, and
/// only those stored after it. On real Postgres, where the choice is a key in the jsonb preferences and the bound is a
/// comparison with its stamp. The Toppmatch mail is off throughout, so a Top match is the report's.
/// </summary>
[Collection("Worker")]
public sealed class MatchesAreMailedOnlyAfterTheChoiceTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task WithoutTheChoice_GoodMatchesAreCountedAndNeverListed_AndCauseNoMail()
    {
        var (userId, email) = await SeekerAsync();
        await SetMailAsync(userId, NotifiableMatchGrade.Strong, on: true, Now.AddDays(-30));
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

    [Theory]
    [InlineData(NotifiableMatchGrade.Top)]
    [InlineData(NotifiableMatchGrade.Strong)]
    [InlineData(NotifiableMatchGrade.Good)]
    public async Task OnlyAMatchStoredStrictlyAfterTheChoice_IsMailed_AndOnlyOnce(NotifiableMatchGrade grade)
    {
        var chosenAt = Now.AddHours(-5);
        var (userId, email) = await SeekerAsync();
        await SetMailAsync(userId, grade, on: true, chosenAt);
        await MatchAsync(userId, "Före", grade, chosenAt.AddMinutes(-1));
        await MatchAsync(userId, "Samtidigt", grade, chosenAt);
        await MatchAsync(userId, "Efter", grade, chosenAt.AddMinutes(1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);
        (await PeriodicReportRig.RunAsync(fixture, sender, Now.AddMinutes(1), Ct)).ShouldBe(0);
        (await PeriodicReportRig.RunAsync(fixture, sender, PeriodicReportRig.MondayNightAfter(Now), Ct)).ShouldBe(0);

        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem(), grade).ShouldBe(["Efter"]);
        (await StatusesAsync(userId)).ShouldBe(new Dictionary<string, NotificationStatus>
        {
            ["Före"] = NotificationStatus.Pending,
            ["Samtidigt"] = NotificationStatus.Pending,
            ["Efter"] = NotificationStatus.Sent,
        }, ignoreOrder: true);
    }

    // Off and on again stamps the choice anew, and a repeated yes moves nothing.
    [Theory]
    [InlineData(NotifiableMatchGrade.Top)]
    [InlineData(NotifiableMatchGrade.Strong)]
    [InlineData(NotifiableMatchGrade.Good)]
    public async Task MatchesStoredWhileTheirMailWasOff_AreNotMailedWhenItIsTurnedOnAgain(NotifiableMatchGrade grade)
    {
        var (userId, email) = await SeekerAsync();
        await SetMailAsync(userId, grade, on: true, Now.AddDays(-4));
        await MatchAsync(userId, "Under första valet", grade, Now.AddDays(-3));
        await SetMailAsync(userId, grade, on: false, Now.AddDays(-2));
        await MatchAsync(userId, "Medan det var av", grade, Now.AddDays(-1).AddHours(-1));
        await SetMailAsync(userId, grade, on: true, Now.AddDays(-1));
        await MatchAsync(userId, "Ny", grade, Now.AddDays(-1).AddHours(1));
        await SetMailAsync(userId, grade, on: true, Now.AddHours(-1));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem(), grade).ShouldBe(["Ny"]);
    }

    // The age every row has is a second bound, also under a choice older than it.
    [Theory]
    [InlineData(NotifiableMatchGrade.Top)]
    [InlineData(NotifiableMatchGrade.Strong)]
    [InlineData(NotifiableMatchGrade.Good)]
    public async Task UnderAnOldChoice_NoMatchOlderThanFourteenDaysIsMailed(NotifiableMatchGrade grade)
    {
        var (userId, email) = await SeekerAsync();
        await SetMailAsync(userId, grade, on: true, Now.AddDays(-30));
        await MatchAsync(userId, "Femton dagar", grade, Now.AddDays(-15));
        await MatchAsync(userId, "Tretton dagar", grade, Now.AddDays(-13));
        var sender = Substitute.For<IEmailSender>();

        (await PeriodicReportRig.RunAsync(fixture, sender, Now, Ct)).ShouldBe(1);

        Titles(PeriodicReportRig.ReportsTo(sender, email).ShouldHaveSingleItem(), grade).ShouldBe(["Tretton dagar"]);
        (await StatusesAsync(userId))["Femton dagar"].ShouldBe(NotificationStatus.Pending);
    }

    private static IEnumerable<string> Titles(PeriodicReportEmail mail, NotifiableMatchGrade grade)
    {
        var matches = mail.Matches.ShouldNotBeNull();
        var list = grade switch
        {
            NotifiableMatchGrade.Top => matches.Top,
            NotifiableMatchGrade.Strong => matches.Strong,
            _ => matches.Good,
        };
        return list.ShouldNotBeNull().Items.Select(item => item.JobTitle);
    }

    /// <summary>The report's own switch for the grade.</summary>
    private Task SetMailAsync(Guid userId, NotifiableMatchGrade grade, bool on, DateTimeOffset at) =>
        SaveAsync(async db => (await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct)).SetMail(
            grade switch
            {
                NotifiableMatchGrade.Top => MailChoice.TopMatchInReport,
                NotifiableMatchGrade.Strong => MailChoice.StrongMatchInReport,
                _ => MailChoice.GoodMatchInReport,
            },
            on,
            new FixedClock(at)));

    /// <summary>A recipient with the watch on and every mail off.</summary>
    private async Task<(Guid UserId, string Email)> SeekerAsync()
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
