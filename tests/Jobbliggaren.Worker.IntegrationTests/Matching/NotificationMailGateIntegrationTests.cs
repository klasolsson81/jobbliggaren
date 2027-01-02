using System.Security.Cryptography;
using System.Text.Json;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
using Jobbliggaren.Application.NotificationFeed;
using Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;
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
using Jobbliggaren.Worker.IntegrationTests.Hosting;
using Jobbliggaren.Worker.IntegrationTests.PeriodicReport;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Matching;

/// <summary>
/// ADR 0217 (#1665) — every notification mail sender through its own gate, on real Postgres: the real scan
/// with <see cref="TopMatchMailDispatcher"/>, and both sections of <see cref="PeriodicReportJob"/>
/// (security-auditor V1). The Top and Strong rows are written by the real scan; a follow hit is seeded by
/// <see cref="FollowedCompanyAdHit.Create"/>, the write <c>CompanyWatchScanJob</c> makes. Every consent is set by the
/// aggregate's own methods: the watch, the Toppmatch mail and the Strong matches of the report are on unless a test names
/// otherwise.
/// <para>
/// The clocks are in 2032, after every other class's in this collection, so no other class's Top row is
/// inside the dispatcher's window, and each test has its own day. The report runs in the night to the next Monday.
/// </para>
/// </summary>
[Collection("Worker")]
public sealed class NotificationMailGateIntegrationTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    private readonly string _run = Guid.NewGuid().ToString("N")[..20];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static string Cron => BackgroundMatchingWorker.Cron;

    private sealed record Recipient(Guid UserId, string Email);
    // Toppmatch mails, and the reports that held each section.
    private sealed record Mails(int TopMatch, int Strong, int FollowedCompany);
    private sealed record Ads(JobAdId Top, JobAdId Strong, JobAdId FollowedCompany);

    private string Group => $"grp-{_run}";
    private string Region => $"reg-{_run}";
    private string Employment => $"emp-{_run}";
    private string Skill => $"skill-{_run}";

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // UNREACHABLE, declared per AGENTS.md §5 Tests: the ADR 0217 migration writes the new keys on every row
    // (ReplaceMailConsentWithOneChoicePerMailMigrationTests) and today's writer emits every key. Each due set is SQL over the
    // jsonb, where a missing key is NULL. This asserts only that such a row is read as "off" and breaks nothing for others.
    [Fact]
    public async Task NoSender_IfARowEverLackedTheKeysOfTheTwoNewMails_SendsThem_AndEveryOtherMailStillGoes()
    {
        var at = Occurrence(new DateTimeOffset(2032, 1, 12, 10, 0, 0, TimeSpan.Zero));
        var lacking = await RegisterAsync(at, followConsent: true);
        var control = await RegisterAsync(at, followConsent: true);
        await RemoveKeysAsync(lacking, KeysOfTheTwoNewMails);
        var ads = await SeedAdsAsync(at, lacking, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, lacking).ShouldBe(new Mails(TopMatch: 0, Strong: 0, FollowedCompany: 1));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        (await MatchAsync(lacking, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await MatchAsync(lacking, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
    }

    // Every mail off stops every sender and touches nothing in the app: the scan still writes the Top and Strong rows,
    // because matching runs on the watch, which stands, and the bell still lists them.
    [Fact]
    public async Task EveryMailOff_NoSenderMails_ButTheScanStillWritesTheTopAndStrongRows_AndTheBellListsThem()
    {
        var at = Occurrence(new DateTimeOffset(2032, 2, 9, 10, 0, 0, TimeSpan.Zero));
        var off = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.TurnMailOff(Enum.GetValues<MailChoice>(), clock));
        var control = await RegisterAsync(at, followConsent: true);
        var ads = await SeedAdsAsync(at, off, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, off).ShouldBe(new Mails(0, 0, 0));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        var top = await MatchAsync(off, ads.Top);
        top.Grade.ShouldBe(NotifiableMatchGrade.Top);
        top.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        var strong = await MatchAsync(off, ads.Strong);
        strong.Grade.ShouldBe(NotifiableMatchGrade.Strong);
        strong.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await HitStatusAsync(off, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(await ReadSeekerAsync(off)).ShouldBeTrue();

        var bell = await BellAsync(off);
        bell.Items.Where(item => item.Kind == NotificationFeedSourceKind.Match).Select(item => item.JobAdId)
            .ShouldBe([ads.Top.Value, ads.Strong.Value], ignoreOrder: true);
    }

    // The watch takes the mails about matches with it, while the follow mail needs no watch and still goes.
    [Fact]
    public async Task TheWatchWithdrawn_NoMatchMailIsSent_AndTheFollowMailStillGoes()
    {
        var at = Occurrence(new DateTimeOffset(2032, 2, 23, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.UpdateNotificationConsent(enabled: false, clock));
        var control = await RegisterAsync(at, followConsent: true);
        var ads = await SeedAdsAsync(at, user, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 0, Strong: 0, FollowedCompany: 1));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // ADR 0217: nothing stored before a yes is mailed, by any sender, whether the mail was never on or is turned on again.
    // Every row is still inside the senders' windows, so the bound alone holds them back. What comes after is mailed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryMailTurnedOnAfterTheRowsWereStored_MailsNoneOfThem_AndWhatComesAfterwardsGoes(bool onBefore)
    {
        var at = Occurrence(new DateTimeOffset(2032, onBefore ? 6 : 8, 14, 10, 0, 0, TimeSpan.Zero));
        MailChoice[] mails = [MailChoice.TopMatch, MailChoice.StrongMatchInReport, MailChoice.FollowedCompany];
        var user = await RegisterAsync(at, followConsent: onBefore,
            (seeker, clock) => seeker.TurnMailOff(mails, clock), matchMails: onBefore);
        var held = await SeedAdsAsync(at, user);
        var whileOff = Substitute.For<IEmailSender>();
        await RunMatchingAsync(at, whileOff);
        MailsTo(whileOff, user).ShouldBe(new Mails(0, 0, 0));

        await SwitchAsync(user, at.AddMinutes(30),
            (seeker, clock) => seeker.TurnMailOn(mails, grantsWatch: false, clock).IsSuccess.ShouldBeTrue());
        var later = Occurrence(at.AddHours(1));
        var fresh = await SeedAdsAsync(later, user);
        var sender = Substitute.For<IEmailSender>();
        await RunMatchingAsync(later, sender);
        await RunReportAsync(later, sender);

        MailsTo(sender, user).ShouldBe(new Mails(1, 1, 1));
        (await MatchAsync(user, held.Top)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await MatchAsync(user, held.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await HitStatusAsync(user, held.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        (await MatchAsync(user, fresh.Top)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await MatchAsync(user, fresh.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await HitStatusAsync(user, fresh.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
    }

    // Each mail hangs on its own choice and no other's (Klas's case, #2107, and the two beside it).
    [Theory]
    [InlineData(MailChoice.TopMatch, 3)]
    [InlineData(MailChoice.StrongMatchInReport, 4)]
    [InlineData(MailChoice.FollowedCompany, 5)]
    public async Task OneMailOff_ThatOneIsNotMailedAndItsRowWaits_AndTheOthersGo(MailChoice off, int month)
    {
        var at = Occurrence(new DateTimeOffset(2032, month, 10, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true, (seeker, clock) => seeker.SetMail(off, on: false, clock));
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(
            TopMatch: off == MailChoice.TopMatch ? 0 : 1,
            Strong: off == MailChoice.StrongMatchInReport ? 0 : 1,
            FollowedCompany: off == MailChoice.FollowedCompany ? 0 : 1));
        var top = await MatchAsync(user, ads.Top);
        top.Grade.ShouldBe(NotifiableMatchGrade.Top);
        top.NotificationStatus.ShouldBe(off == MailChoice.TopMatch ? NotificationStatus.Pending : NotificationStatus.Sent);
        var strong = await MatchAsync(user, ads.Strong);
        strong.Grade.ShouldBe(NotifiableMatchGrade.Strong);
        strong.NotificationStatus.ShouldBe(
            off == MailChoice.StrongMatchInReport ? NotificationStatus.Pending : NotificationStatus.Sent);
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(
            off == MailChoice.FollowedCompany ? FollowedCompanyAdHitStatus.Pending : FollowedCompanyAdHitStatus.Sent);
    }

    // ─────────────────────────── Runs ───────────────────────────

    private static DateTimeOffset Occurrence(DateTimeOffset after) => CronMinuteField.NextAfter(Cron, after);

    private async Task RunMatchingAsync(DateTimeOffset at, IEmailSender sender)
    {
        var scopes = fixture.Services.GetRequiredService<IServiceScopeFactory>();
        var clock = new FixedClock(at);
        await new BackgroundMatchingJob(
                scopes,
                new TopMatchMailDispatcher(scopes, sender, clock, NullLogger<TopMatchMailDispatcher>.Instance),
                clock,
                NullLogger<BackgroundMatchingJob>.Instance)
            .RunAsync(Ct);
    }

    private Task<int> RunReportAsync(DateTimeOffset after, IEmailSender sender) =>
        PeriodicReportRig.RunAsync(fixture, sender, PeriodicReportRig.MondayNightAfter(after), Ct);

    private static Mails MailsTo(IEmailSender sender, Recipient recipient)
    {
        var reports = PeriodicReportRig.ReportsTo(sender, recipient.Email);
        return new Mails(
            sender.ReceivedCalls().Count(call =>
                call.GetMethodInfo().Name == nameof(IEmailSender.SendMatchNotificationEmailAsync)
                && (string?)call.GetArguments()[0] == recipient.Email),
            reports.Count(report => report.Matches?.Strong is not null),
            reports.Count(report => report.FollowedCompanies is not null));
    }

    // ─────────────────────────── Seeding ───────────────────────────

    private async Task<Recipient> RegisterAsync(
        DateTimeOffset at, bool followConsent, Action<JobSeeker, IDateTimeProvider>? switches = null, bool matchMails = true)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var email = $"mail-gate-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await sp.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user)).Succeeded.ShouldBeTrue();

        var clock = new FixedClock(at.AddHours(-1));
        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        var preferences = MatchPreferences.Create([Group], [Region], [Employment], preferredSkills: [Skill]);
        preferences.IsSuccess.ShouldBeTrue();
        seeker.UpdateMatchPreferences(preferences.Value, clock);
        seeker.UpdateNotificationConsent(enabled: true, clock);
        if (matchMails)
        {
            seeker.SetMail(MailChoice.TopMatch, on: true, clock);
            seeker.SetMail(MailChoice.StrongMatchInReport, on: true, clock);
        }

        if (followConsent)
            seeker.SetMail(MailChoice.FollowedCompany, on: true, clock);
        switches?.Invoke(seeker, clock);

        var db = sp.GetRequiredService<AppDbContext>();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        return new Recipient(user.Id, email);
    }

    private async Task SwitchAsync(Recipient recipient, DateTimeOffset at, Action<JobSeeker, IDateTimeProvider> switches)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.SingleAsync(stored => stored.UserId == recipient.UserId, Ct);
        switches(seeker, new FixedClock(at));
        await db.SaveChangesAsync(Ct);
    }

    // A Top ad and a Strong ad for this test's profile, and an ad of a company each recipient follows with a
    // Pending hit on it. Strong is Top without the skill signal: the must-have is met and both secondaries
    // are confirmed, but the ad names the skill only as a requirement.
    private async Task<Ads> SeedAdsAsync(DateTimeOffset at, params Recipient[] recipients)
    {
        var ingestedAt = at.AddMinutes(-3);
        var top = await SaveAsync(Import(Group, Region, Employment, MustHaveSkill(), ingestedAt));
        var strong = await SaveAsync(Import(Group, Region, Employment, MustHaveOnly(), ingestedAt));
        var organizationNumber = "559" + RandomNumberGenerator.GetInt32(1_000_000, 10_000_000)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        var followed = await SaveAsync(Import(
            $"none-{_run}", region: null, employment: null, TestKeywordExtraction.None, ingestedAt, organizationNumber));

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(ingestedAt);
        var number = OrganizationNumber.Create(organizationNumber);
        number.IsSuccess.ShouldBeTrue();
        number.Value.IsPersonnummerShaped().ShouldBeFalse();
        foreach (var recipient in recipients)
        {
            var watch = CompanyWatch.Follow(recipient.UserId, number.Value, clock);
            watch.IsSuccess.ShouldBeTrue();
            var hit = FollowedCompanyAdHit.Create(recipient.UserId, followed, watch.Value.Id, clock);
            hit.IsSuccess.ShouldBeTrue();
            db.CompanyWatches.Add(watch.Value);
            db.FollowedCompanyAdHits.Add(hit.Value);
        }

        await db.SaveChangesAsync(Ct);
        return new Ads(top, strong, followed);
    }

    // The pair JobAdKeywordExtractor writes when the employer states a must-have skill the text also names.
    private JobAdTermExtraction MustHaveSkill() => TestKeywordExtraction.Returning(ExtractedTerms.From(
    [
        new ExtractedTerm(Skill, "Testkompetens", ExtractedTermKind.Skill,
            ExtractedTermSource.Description, "Testkompetens", Skill, 1),
        MustHaveTerm(),
    ]));

    // The requirement pass alone: JobAdKeywordExtractor writes it for any employer-stated must-have, and the
    // skill pass adds nothing when the text does not name the skill.
    private JobAdTermExtraction MustHaveOnly() => TestKeywordExtraction.Returning(ExtractedTerms.From([MustHaveTerm()]));

    private ExtractedTerm MustHaveTerm() => new(Skill, "Testkompetens", ExtractedTermKind.Requirement,
        ExtractedTermSource.MustHave, "Testkompetens", Skill, 1);

    private static JobAd Import(
        string group,
        string? region,
        string? employment,
        JobAdTermExtraction extract,
        DateTimeOffset ingestedAt,
        string? organizationNumber = null)
    {
        var externalId = $"mail-gate-{Guid.NewGuid():N}";
        var fields = new Dictionary<string, object?>
        {
            ["id"] = externalId,
            ["occupation_group"] = new { concept_id = group },
            ["workplace_address"] = region is null ? null : new { region_concept_id = region },
            ["employment_type"] = employment is null ? null : new { concept_id = employment },
        };
        if (organizationNumber is not null)
            fields["employer"] = new { name = "Test AB", organization_number = organizationNumber };
        var payload = JsonSerializer.Serialize(fields);
        var imported = JobAd.Import("Testtjänst", Company.Create("Test AB").Value, "beskrivning",
            $"https://example.test/jobs/{externalId}",
            ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: payload, facets: TestFacets.FromPayload(payload), declaredContacts: [],
            publishedAt: ingestedAt.AddDays(-1), expiresAt: ingestedAt.AddDays(60),
            clock: new FixedClock(ingestedAt), applicationUrl: null, extractTerms: extract);
        imported.IsSuccess.ShouldBeTrue();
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

    private static readonly string[] KeysOfTheTwoNewMails =
    [
        nameof(Preferences.TopMatchMailEnabled),
        nameof(Preferences.TopMatchMailAt),
        nameof(Preferences.TopMatchMailWithdrawnAt),
        nameof(Preferences.StrongMatchReportMailEnabled),
        nameof(Preferences.StrongMatchReportMailAt),
        nameof(Preferences.StrongMatchReportMailWithdrawnAt),
    ];

    // The current writer emits every key (PreferencesConsentBackcompatTests.CurrentWriter_EmitsEveryPreferencesParameterAsAKey),
    // so a row without some of them is this one with those taken away.
    private async Task RemoveKeysAsync(Recipient recipient, string[] keys)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var written = await db.Database.ExecuteSqlAsync(
            $"UPDATE job_seekers SET preferences = preferences - {keys} WHERE user_id = {recipient.UserId}",
            Ct);
        written.ShouldBe(1);
    }

    // ─────────────────────────── Read-back ───────────────────────────

    private async Task<UserJobAdMatch> MatchAsync(Recipient recipient, JobAdId ad)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().UserJobAdMatches.AsNoTracking()
            .SingleAsync(match => match.UserId == recipient.UserId && match.JobAdId == ad, Ct);
    }

    private async Task<FollowedCompanyAdHitStatus> HitStatusAsync(Recipient recipient, JobAdId ad)
    {
        using var scope = fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<AppDbContext>().FollowedCompanyAdHits
                .AsNoTracking().IgnoreQueryFilters()
                .SingleAsync(hit => hit.UserId == recipient.UserId && hit.JobAdId == ad, Ct))
            .NotificationStatus;
    }

    private async Task<NotificationFeedDto> BellAsync(Recipient recipient)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var owner = Substitute.For<ICurrentUser>();
        owner.UserId.Returns(recipient.UserId);
        owner.IsAuthenticated.Returns(true);
        return await new GetMyNotificationFeedQueryHandler(
                sp.GetRequiredService<IAppDbContext>(),
                owner,
                sp.GetRequiredService<IMatchProfileBuilder>(),
                sp.GetRequiredService<IPerUserJobAdSearchQuery>())
            .Handle(new GetMyNotificationFeedQuery(), Ct);
    }

    private async Task<JobSeeker> ReadSeekerAsync(Recipient recipient)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().JobSeekers.AsNoTracking()
            .SingleAsync(seeker => seeker.UserId == recipient.UserId, Ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
