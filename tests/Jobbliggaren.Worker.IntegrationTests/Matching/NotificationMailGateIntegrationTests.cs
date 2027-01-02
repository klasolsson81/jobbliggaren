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
/// ADR 0164 (#2107), #2413 — every notification mail sender through its own gate, on real Postgres: the real scan
/// with <see cref="TopMatchMailDispatcher"/>, and both sections of <see cref="PeriodicReportJob"/>
/// (security-auditor V1). The Top and Strong rows are written by the real scan; a follow hit is seeded by
/// <see cref="FollowedCompanyAdHit.Create"/>, the write <c>CompanyWatchScanJob</c> makes. Every consent and switch is
/// set by the aggregate's own methods, the e-mail consent granted unless a test names otherwise, except in the two
/// legacy-row tests, which name their actor where they write.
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
    private sealed record Mails(int TopMatch, int Summary, int FollowedCompany);
    private sealed record Ads(JobAdId Top, JobAdId Strong, JobAdId FollowedCompany);

    private string Group => $"grp-{_run}";
    private string Region => $"reg-{_run}";
    private string Employment => $"emp-{_run}";
    private string Skill => $"skill-{_run}";

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // architect Kritiskt (#2107 form round). The actor is every row written before migration
    // AddNotificationMailPauses, whose writer's Preferences had no pause keys, as #2413's migration left it: its carry
    // adds the e-mail consent's keys and leaves every other key as it was
    // (NotificationMailConsentMigrationTests.MapSql_LeavesEveryOtherKeyAndEveryOtherColumnAsItWas). Each due set is SQL
    // over the jsonb, where a missing key is NULL, so a consenting row of that shape must be in all three.
    [Fact]
    public async Task EverySender_MailsAConsentingRowWrittenBeforeTheMailTypeKeysExisted()
    {
        var at = Occurrence(new DateTimeOffset(2032, 1, 12, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true);
        (await HasAnyKeyAsync(user, MailTypeKeys)).ShouldBeTrue();
        await RemoveKeysAsync(user, MailTypeKeys);
        (await HasAnyKeyAsync(user, MailTypeKeys)).ShouldBeFalse();
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 1, Summary: 1, FollowedCompany: 1));
        (await MatchAsync(user, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await MatchAsync(user, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await HasAnyKeyAsync(user, MailTypeKeys)).ShouldBeFalse("the senders read the row in its legacy shape");
    }

    // #2413 (T6, T13). The actor is every row written before migration AddNotificationMailConsentAndRetireMailPause: its
    // writer emitted no e-mail consent key and the retired pause key as a JSON null. Both purpose consents are granted and
    // both mail types are on, so the missing e-mail consent is the only reason no sender mails it; a control that holds the
    // consent is mailed by the same runs. The scan still writes the rows, which wait in the app.
    [Fact]
    public async Task NoSender_MailsARowWrittenBeforeTheMailConsentKeysExisted_ButTheScanStillWritesItsRows()
    {
        var at = Occurrence(new DateTimeOffset(2032, 1, 26, 10, 0, 0, TimeSpan.Zero));
        var legacy = await RegisterAsync(at, followConsent: true);
        var control = await RegisterAsync(at, followConsent: true);
        await WriteAsBeforeTheMailConsentKeysAsync(legacy);
        (await HasAnyKeyAsync(legacy, MailConsentKeys)).ShouldBeFalse();
        var ads = await SeedAdsAsync(at, legacy, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, legacy).ShouldBe(new Mails(0, 0, 0));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        (await MatchAsync(legacy, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await MatchAsync(legacy, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await HitStatusAsync(legacy, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        var stored = await ReadSeekerAsync(legacy);
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(stored).ShouldBeTrue();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(stored).ShouldBeTrue();
    }

    // #2413 (T3) — withdrawing the e-mail consent stops every mail, and ends the follow consent, which is to a mail
    // (#1665). It touches nothing in the app: the scan still writes the Top and
    // Strong rows, because matching runs on the match consent, which the withdrawal leaves standing, and the bell still
    // lists them.
    [Fact]
    public async Task MailConsentWithdrawn_NoSenderMails_ButTheScanStillWritesTheTopAndStrongRows_AndTheBellListsThem()
    {
        var at = Occurrence(new DateTimeOffset(2032, 2, 9, 10, 0, 0, TimeSpan.Zero));
        var withdrawn = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.UpdateNotificationMailConsent(enabled: false, clock));
        var control = await RegisterAsync(at, followConsent: true);
        var ads = await SeedAdsAsync(at, withdrawn, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, withdrawn).ShouldBe(new Mails(0, 0, 0));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        var top = await MatchAsync(withdrawn, ads.Top);
        top.Grade.ShouldBe(NotifiableMatchGrade.Top);
        top.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        var strong = await MatchAsync(withdrawn, ads.Strong);
        strong.Grade.ShouldBe(NotifiableMatchGrade.Strong);
        strong.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await HitStatusAsync(withdrawn, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        var stored = (await ReadSeekerAsync(withdrawn)).Preferences;
        stored.NotificationMailConsentWithdrawnAt.ShouldNotBeNull();
        stored.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        stored.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        stored.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(stored.NotificationMailConsentWithdrawnAt);

        var bell = await BellAsync(withdrawn);
        bell.Items.Where(item => item.Kind == NotificationFeedSourceKind.Match).Select(item => item.JobAdId)
            .ShouldBe([ads.Top.Value, ads.Strong.Value], ignoreOrder: true);
    }

    // #2413 (T3) — the e-mail consent is no purpose consent: with it granted and the match consent withdrawn, no match
    // mail is sent, while the follow mail it also covers still goes.
    [Fact]
    public async Task MailConsentOn_MatchConsentWithdrawn_NoMatchMailIsSent_AndTheFollowMailStillGoes()
    {
        var at = Occurrence(new DateTimeOffset(2032, 2, 23, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.UpdateNotificationConsent(enabled: false, clock));
        var control = await RegisterAsync(at, followConsent: true);
        var ads = await SeedAdsAsync(at, user, control);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 0, Summary: 0, FollowedCompany: 1));
        MailsTo(sender, control).ShouldBe(new Mails(1, 1, 1));
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        NotificationConsent.NotificationMail.IsSatisfiedBy(await ReadSeekerAsync(user)).ShouldBeTrue();
    }

    // The match consent still stood, so its row is mailed. The follow consent ended with the e-mail consent and is not
    // given again by it (#1665).
    [Fact]
    public async Task MailConsentWithdrawn_ThenRegrantedAfterTheToppmatchWindow_MailsTheHeldSummary_NotTheToppmatchOrTheFollowRow()
    {
        var at = Occurrence(new DateTimeOffset(2032, 6, 14, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.UpdateNotificationMailConsent(enabled: false, clock));
        var ads = await SeedAdsAsync(at, user);
        var whilePaused = Substitute.For<IEmailSender>();
        await RunMatchingAsync(at, whilePaused);
        await RunReportAsync(at, whilePaused);
        MailsTo(whilePaused, user).ShouldBe(new Mails(0, 0, 0));

        var later = Occurrence(at + TopMatchMailDispatcher.DirectMailWindow + TimeSpan.FromDays(1));
        await SwitchAsync(user, later, (seeker, clock) => seeker.UpdateNotificationMailConsent(enabled: true, clock));
        var afterLift = Substitute.For<IEmailSender>();
        await RunMatchingAsync(later, afterLift);
        await RunReportAsync(later, afterLift);

        MailsTo(afterLift, user).ShouldBe(new Mails(TopMatch: 0, Summary: 1, FollowedCompany: 0));
        (await MatchAsync(user, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        (await MatchAsync(user, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
    }

    // Klas's case (#2107): the Toppmatch mail on, the summary off. The Toppmatch goes, the summary does not,
    // and the Strong row waits in the app.
    [Fact]
    public async Task ToppmatchMailOn_SummaryOff_TheToppmatchIsMailed_AndTheSummaryIsNot()
    {
        var at = Occurrence(new DateTimeOffset(2032, 3, 8, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: false,
            (seeker, clock) => seeker.SetMatchSummaryMail(on: false, clock));
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 1, Summary: 0, FollowedCompany: 0));
        (await MatchAsync(user, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        var strong = await MatchAsync(user, ads.Strong);
        strong.Grade.ShouldBe(NotifiableMatchGrade.Strong);
        strong.NotificationStatus.ShouldBe(NotificationStatus.Pending);
    }

    [Fact]
    public async Task ToppmatchMailOff_NoToppmatchIsMailed_ButTheSummaryIs()
    {
        var at = Occurrence(new DateTimeOffset(2032, 4, 12, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: false,
            (seeker, clock) => seeker.SetTopMatchMail(on: false, clock));
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 0, Summary: 1, FollowedCompany: 0));
        var top = await MatchAsync(user, ads.Top);
        top.Grade.ShouldBe(NotifiableMatchGrade.Top);
        top.NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await MatchAsync(user, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
    }

    // The followed companies' part of the report hangs on its consent and the report, so neither match switch reaches it.
    [Fact]
    public async Task ToppmatchMailAndSummaryOff_TheFollowedCompanyMailStillGoes()
    {
        var at = Occurrence(new DateTimeOffset(2032, 5, 10, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true, (seeker, clock) =>
        {
            seeker.SetTopMatchMail(on: false, clock);
            seeker.SetMatchSummaryMail(on: false, clock);
        });
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 0, Summary: 0, FollowedCompany: 1));
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await MatchAsync(user, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await MatchAsync(user, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
    }

    // #1665: the report's own switch stops both sections and leaves the Toppmatch mail alone.
    [Fact]
    public async Task ReportOff_TheToppmatchIsMailed_AndNoPartOfTheReportIs()
    {
        var at = Occurrence(new DateTimeOffset(2032, 7, 12, 10, 0, 0, TimeSpan.Zero));
        var user = await RegisterAsync(at, followConsent: true,
            (seeker, clock) => seeker.SetPeriodicReportMail(on: false, clock));
        var ads = await SeedAdsAsync(at, user);
        var sender = Substitute.For<IEmailSender>();

        await RunMatchingAsync(at, sender);
        await RunReportAsync(at, sender);

        MailsTo(sender, user).ShouldBe(new Mails(TopMatch: 1, Summary: 0, FollowedCompany: 0));
        (await MatchAsync(user, ads.Top)).NotificationStatus.ShouldBe(NotificationStatus.Sent);
        (await MatchAsync(user, ads.Strong)).NotificationStatus.ShouldBe(NotificationStatus.Pending);
        (await HitStatusAsync(user, ads.FollowedCompany)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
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
            reports.Count(report => report.Matches is not null),
            reports.Count(report => report.FollowedCompanies is not null));
    }

    // ─────────────────────────── Seeding ───────────────────────────

    private async Task<Recipient> RegisterAsync(
        DateTimeOffset at, bool followConsent, Action<JobSeeker, IDateTimeProvider>? switches = null)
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
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        if (followConsent)
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, clock).IsSuccess.ShouldBeTrue();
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

    private static readonly string[] MailTypeKeys =
    [
        nameof(Preferences.TopMatchMailOffAt),
        nameof(Preferences.MatchSummaryMailOffAt),
        nameof(Preferences.PeriodicReportMailOffAt),
    ];

    private static readonly string[] MailConsentKeys =
    [
        nameof(Preferences.NotificationMailConsentEnabled),
        nameof(Preferences.NotificationMailConsentAt),
        nameof(Preferences.NotificationMailConsentWithdrawnAt),
        nameof(Preferences.NotificationMailConsentCarriedOverAt),
    ];

    // The current writer emits every key (PreferencesConsentBackcompatTests.CurrentWriter_EmitsEveryPreferencesParameterAsAKey),
    // so an older writer's row is this one without the keys added since.
    private async Task RemoveKeysAsync(Recipient recipient, string[] keys)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var written = await db.Database.ExecuteSqlAsync(
            $"UPDATE job_seekers SET preferences = preferences - {keys} WHERE user_id = {recipient.UserId}",
            Ct);
        written.ShouldBe(1);
    }

    // The writer before AddNotificationMailConsentAndRetireMailPause also emitted the retired pause key, as a JSON null
    // when nothing was paused (NotificationMailConsentMigrationTests measures that writer's document).
    private async Task WriteAsBeforeTheMailConsentKeysAsync(Recipient recipient)
    {
        await RemoveKeysAsync(recipient, MailConsentKeys);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var written = await db.Database.ExecuteSqlAsync(
            $$"""
            UPDATE job_seekers SET preferences = preferences || '{"NotificationMailOffAt": null}'::jsonb
            WHERE user_id = {{recipient.UserId}}
            """,
            Ct);
        written.ShouldBe(1);
    }

    private async Task<bool> HasAnyKeyAsync(Recipient recipient, string[] keys)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database.SqlQuery<bool>(
                $"""SELECT jsonb_exists_any(preferences, {keys}) AS "Value" FROM job_seekers WHERE user_id = {recipient.UserId}""")
            .SingleAsync(Ct);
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
