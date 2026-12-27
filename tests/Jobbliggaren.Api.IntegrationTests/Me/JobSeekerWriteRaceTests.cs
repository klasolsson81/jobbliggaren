using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.MyProfile;

/// <summary>
/// ADR 0146 — two writes to one <c>job_seekers</c> row racing through the wired API on REAL
/// Postgres. <see cref="JobSeekerSaveRace"/> holds the first request at SaveChanges, after its
/// handler has read the row, until a second real request from the same session has committed.
/// Before the xmin token the held UPDATE rewrote the whole preferences document it had read, so a
/// withdrawal committed in that window was re-granted; now the held write conflicts and is re-run
/// on a fresh read, and a withdrawal that loses every attempt is refused visibly.
/// </summary>
[Collection("Api")]
public class JobSeekerWriteRaceTests(ApiFactory factory)
{
    private const string CadencePath = "/api/v1/me/digest-cadence";
    private const string ConsentPath = "/api/v1/me/background-match-notification-consent";
    private const string FollowPath = "/api/v1/me/followed-company-notification-consent";
    private const string ProfilePath = "/api/v1/me/profile";
    private const string MatchPreferencesPath = "/api/v1/me/match-preferences";
    private const string MailConsentPath = "/api/v1/me/notification-mail-consent";
    private const string CriterionConsentPath = "/api/v1/me/criterion-ad-mail-consent";
    private const string GoodMatchReportMailPath = "/api/v1/me/good-match-report-mail";
    private const string TopMatchReportMailPath = "/api/v1/me/top-match-report-mail";
    private const string PeriodicReportMailPath = "/api/v1/me/periodic-report-mail";
    private const string TopMatchMailPath = "/api/v1/me/top-match-mail";
    private const string FeedMatchesPath = "/api/v1/me/notification-feed/matches";

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private readonly HttpClient _competitor = factory.CreateClient();

    // Both clients carry the same session: the race is one data subject in two tabs.
    private async Task<Guid> AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        var bearer = new AuthenticationHeaderValue("Bearer", sessionId);
        _client.DefaultRequestHeaders.Authorization = bearer;
        _competitor.DefaultRequestHeaders.Authorization = bearer;

        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        return Guid.Parse(me.GetProperty("userId").GetString()!);
    }

    private async Task<JobSeeker> ReadSeekerAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, ct);
    }

    private async Task<List<AuditLogEntry>> ReadAuditEntriesAsync(Guid aggregateId, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditLogEntries
            .Where(a => a.AggregateId == aggregateId)
            .OrderBy(a => a.OccurredAt)
            .ToListAsync(ct);
    }

    [Fact]
    public async Task A_withdrawal_committed_inside_a_cadence_save_stands_and_the_cadence_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        var auditBefore = (await ReadAuditEntriesAsync(granted.Id.Value, ct)).Select(a => a.Id).ToHashSet();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(ConsentPath, new { enabled = false }, raceCt))
                .StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage cadenceSave;
        try
        {
            cadenceSave = await _client.PutAsJsonAsync(CadencePath, new { cadence = "Daily" }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        cadenceSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.NotificationConsentWithdrawnAt.ShouldNotBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.DigestCadence.ShouldBe(DigestCadence.Daily);
        stored.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        stored.NotificationConsentWithdrawnAt.ShouldBe(rightAfterWithdrawal.NotificationConsentWithdrawnAt);
        stored.NotificationConsentAt.ShouldBe(granted.Preferences.NotificationConsentAt);

        var added = (await ReadAuditEntriesAsync(granted.Id.Value, ct))
            .Where(a => !auditBefore.Contains(a.Id))
            .Select(a => a.EventType)
            .ToList();
        added.ShouldBe(
            ["JobSeeker.NotificationConsentUpdated", "JobSeeker.DigestCadenceUpdated"],
            ignoreOrder: true);
    }

    [Fact]
    public async Task A_followed_company_withdrawal_committed_inside_a_language_save_stands_and_the_language_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync(FollowPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        granted.Preferences.Language.ShouldNotBe("en");
        var auditBefore = (await ReadAuditEntriesAsync(granted.Id.Value, ct)).Select(a => a.Id).ToHashSet();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(FollowPath, new { enabled = false }, raceCt))
                .StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage languageSave;
        try
        {
            languageSave = await _client.PatchAsJsonAsync(ProfilePath, new { language = "en" }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        languageSave.StatusCode.ShouldBe(HttpStatusCode.OK);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.FollowedCompanyNotificationConsentWithdrawnAt.ShouldNotBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.Language.ShouldBe("en");
        stored.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        stored.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(
            rightAfterWithdrawal.FollowedCompanyNotificationConsentWithdrawnAt);
        stored.FollowedCompanyNotificationConsentAt.ShouldBe(
            granted.Preferences.FollowedCompanyNotificationConsentAt);

        var added = (await ReadAuditEntriesAsync(granted.Id.Value, ct))
            .Where(a => !auditBefore.Contains(a.Id))
            .Select(a => a.EventType)
            .ToList();
        added.ShouldBe(
            ["JobSeeker.FollowedCompanyNotificationConsentUpdated", "JobSeeker.ProfileUpdated"],
            ignoreOrder: true);
    }

    // #2413 — the withdrawal of the e-mail consent commits while a Toppmatch-mail save is held. The held save is re-run on a
    // fresh read, so it lays only its own stamp over the withdrawal and never restores the consent.
    [Fact]
    public async Task A_mail_consent_withdrawal_committed_inside_a_top_match_mail_save_stands_and_the_top_match_switch_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        granted.Preferences.NotificationMailConsentEnabled.ShouldBeTrue();
        granted.Preferences.TopMatchMailOffAt.ShouldBeNull();
        var auditBefore = (await ReadAuditEntriesAsync(granted.Id.Value, ct)).Select(a => a.Id).ToHashSet();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(MailConsentPath, new { enabled = false }, raceCt))
                .StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage topMatchSave;
        try
        {
            topMatchSave = await _client.PutAsJsonAsync(TopMatchMailPath, new { enabled = false }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        topMatchSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.NotificationMailConsentWithdrawnAt.ShouldNotBeNull();
        rightAfterWithdrawal.TopMatchMailOffAt.ShouldBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.NotificationMailConsentEnabled.ShouldBeFalse();
        stored.TopMatchMailOffAt.ShouldNotBeNull();
        stored.ShouldBe(granted.Preferences with
        {
            NotificationMailConsentEnabled = false,
            NotificationMailConsentWithdrawnAt = rightAfterWithdrawal.NotificationMailConsentWithdrawnAt,
            TopMatchMailOffAt = stored.TopMatchMailOffAt,
        });

        var added = (await ReadAuditEntriesAsync(granted.Id.Value, ct))
            .Where(a => !auditBefore.Contains(a.Id))
            .Select(a => a.EventType)
            .ToList();
        added.ShouldBe(
            ["JobSeeker.NotificationMailConsentUpdated", "JobSeeker.TopMatchMailUpdated"],
            ignoreOrder: true);
    }

    // #1665 — the withdrawal of the Branschbevakning mail consent commits while the e-mail consent's save is held. The
    // re-run lays only its own consent over the withdrawal, so a yes to one consent never restores the other.
    [Fact]
    public async Task A_criterion_ad_mail_withdrawal_committed_inside_a_mail_consent_save_stands_and_the_mail_consent_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync(CriterionConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        granted.Preferences.CriterionAdMailConsentEnabled.ShouldBeTrue();
        var auditBefore = (await ReadAuditEntriesAsync(granted.Id.Value, ct)).Select(a => a.Id).ToHashSet();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(CriterionConsentPath, new { enabled = false }, raceCt))
                .StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage mailConsentSave;
        try
        {
            mailConsentSave = await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        mailConsentSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.CriterionAdMailConsentWithdrawnAt.ShouldNotBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.NotificationMailConsentEnabled.ShouldBeTrue();
        stored.ShouldBe(granted.Preferences with
        {
            CriterionAdMailConsentEnabled = false,
            CriterionAdMailConsentWithdrawnAt = rightAfterWithdrawal.CriterionAdMailConsentWithdrawnAt,
        });

        (await ReadAuditEntriesAsync(granted.Id.Value, ct))
            .Where(a => !auditBefore.Contains(a.Id))
            .Select(a => a.EventType)
            .ShouldBe(
                ["JobSeeker.CriterionAdMailConsentUpdated", "JobSeeker.NotificationMailConsentUpdated"],
                ignoreOrder: true);
    }

    // #1665 — the report's "off" withdraws the consent too, so both writes can be under way at once. The re-run finds
    // nothing left to withdraw: the first withdrawal keeps its stamp, and the audit row of the switch claims none.
    [Fact]
    public async Task A_criterion_ad_mail_withdrawal_committed_inside_a_report_switch_save_stands_and_the_switch_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync(CriterionConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var before = await ReadSeekerAsync(userId, ct);
        before.Preferences.CriterionAdMailConsentEnabled.ShouldBeTrue();
        before.Preferences.PeriodicReportMailOffAt.ShouldBeNull();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(CriterionConsentPath, new { enabled = false }, raceCt))
                .StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage switchSave;
        try
        {
            switchSave = await _client.PutAsJsonAsync(PeriodicReportMailPath, new { enabled = false }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        switchSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.CriterionAdMailConsentWithdrawnAt.ShouldNotBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.PeriodicReportMailOffAt.ShouldNotBeNull();
        stored.ShouldBe(rightAfterWithdrawal with { PeriodicReportMailOffAt = stored.PeriodicReportMailOffAt });
        using var audited = JsonDocument.Parse((await ReadAuditEntriesAsync(before.Id.Value, ct))
            .Single(a => a.EventType == "JobSeeker.PeriodicReportMailUpdated").Payload!);
        audited.RootElement.GetProperty("criterionAdMailConsentWithdrawn").GetBoolean().ShouldBeFalse();
    }

    public static TheoryData<string, string> EveryConsentAndTheSwitchesItEndsWith()
    {
        var cases = new TheoryData<string, string>();
        foreach (var consent in new[] { FollowPath, CriterionConsentPath })
            foreach (var above in new[] { MailConsentPath, PeriodicReportMailPath })
                cases.Add(consent, above);
        return cases;
    }

    private static bool Stands(Preferences preferences, string consentPath) => consentPath == FollowPath
        ? preferences.FollowedCompanyNotificationsEnabled
        : preferences.CriterionAdMailConsentEnabled;

    // #1665 — "off" commits while a yes is held. The re-run decides on the fresh row, so the yes is refused and no consent
    // stands under a switch that is off.
    [Theory]
    [MemberData(nameof(EveryConsentAndTheSwitchesItEndsWith))]
    public async Task A_yes_that_loses_the_race_to_an_off_is_refused(string consentPath, string abovePath)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        HttpStatusCode? offStatus = null;
        Preferences? rightAfterOff = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            offStatus = (await _competitor.PutAsJsonAsync(abovePath, new { enabled = false }, raceCt)).StatusCode;
            rightAfterOff = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage yes;
        try
        {
            yes = await _client.PutAsJsonAsync(consentPath, new { enabled = true }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        offStatus.ShouldBe(HttpStatusCode.NoContent);
        yes.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.ShouldBe(rightAfterOff);
        Stands(stored, consentPath).ShouldBeFalse();
    }

    // The other way round: a yes commits while "off" is held, and the re-run withdraws the consent it did not see before.
    [Theory]
    [MemberData(nameof(EveryConsentAndTheSwitchesItEndsWith))]
    public async Task An_off_that_loses_the_race_to_a_yes_withdraws_it(string consentPath, string abovePath)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        HttpStatusCode? yesStatus = null;
        Preferences? rightAfterYes = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            yesStatus = (await _competitor.PutAsJsonAsync(consentPath, new { enabled = true }, raceCt)).StatusCode;
            rightAfterYes = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage off;
        try
        {
            off = await _client.PutAsJsonAsync(abovePath, new { enabled = false }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        yesStatus.ShouldBe(HttpStatusCode.NoContent);
        off.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Stands(rightAfterYes.ShouldNotBeNull(), consentPath).ShouldBeTrue();
        var stored = await ReadSeekerAsync(userId, ct);
        Stands(stored.Preferences, consentPath).ShouldBeFalse();
        var last = (await ReadAuditEntriesAsync(stored.Id.Value, ct))[^1];
        using var audited = JsonDocument.Parse(last.Payload.ShouldNotBeNull());
        audited.RootElement.GetProperty("followedCompanyConsentWithdrawn").GetBoolean().ShouldBe(consentPath == FollowPath);
        audited.RootElement.GetProperty("criterionAdMailConsentWithdrawn").GetBoolean().ShouldBe(consentPath != FollowPath);
    }

    // #1665 — a grant of e-mail that would turn the Good and the Top matches on is held while another write commits. The re-run decides
    // on the fresh row: a choice the user has just turned off stays off, and an e-mail consent that has just been given
    // under no known text is no longer a new grant.
    [Theory]
    [InlineData(GoodMatchReportMailPath, false)]
    [InlineData(TopMatchReportMailPath, false)]
    [InlineData(MailConsentPath, true)]
    public async Task A_mail_consent_save_that_loses_the_race_decides_about_the_reports_matches_on_the_fresh_row(
        string competingPath, bool competingValue)
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        foreach (var choice in new[] { GoodMatchReportMailPath, TopMatchReportMailPath })
        {
            (await _client.PutAsJsonAsync(choice, new { enabled = true }, ct))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var seeker = await ReadSeekerAsync(userId, ct);

        HttpStatusCode? competingStatus = null;
        Preferences? rightAfter = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            competingStatus = (await _competitor.PutAsJsonAsync(competingPath, new { enabled = competingValue }, raceCt))
                .StatusCode;
            rightAfter = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage grant;
        try
        {
            grant = await _client.PutAsJsonAsync(MailConsentPath, new { enabled = true, textVersion = "2" }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        competingStatus.ShouldBe(HttpStatusCode.NoContent);
        grant.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfter.ShouldNotBeNull();
        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.NotificationMailConsentEnabled.ShouldBeTrue();
        // A choice still on after a competing "off" of the other one is turned on anew, as by any new grant.
        var goodTurnedOn = competingPath == TopMatchReportMailPath;
        var topTurnedOn = competingPath == GoodMatchReportMailPath;
        stored.GoodMatchReportMailEnabled.ShouldBe(rightAfter.GoodMatchReportMailEnabled);
        stored.GoodMatchReportMailAt.ShouldBe(goodTurnedOn ? stored.NotificationMailConsentAt : rightAfter.GoodMatchReportMailAt);
        stored.GoodMatchReportMailWithdrawnAt.ShouldBe(rightAfter.GoodMatchReportMailWithdrawnAt);
        stored.TopMatchReportMailEnabled.ShouldBe(rightAfter.TopMatchReportMailEnabled);
        stored.TopMatchReportMailAt.ShouldBe(topTurnedOn ? stored.NotificationMailConsentAt : rightAfter.TopMatchReportMailAt);
        stored.TopMatchReportMailWithdrawnAt.ShouldBe(rightAfter.TopMatchReportMailWithdrawnAt);

        using var audited = JsonDocument.Parse((await ReadAuditEntriesAsync(seeker.Id.Value, ct))
            .Single(a => a.EventType == "JobSeeker.NotificationMailConsentUpdated" && a.Payload!.Contains("\"2\"")).Payload!);
        audited.RootElement.GetProperty("goodMatchReportMailTurnedOn").GetBoolean()
            .ShouldBe(goodTurnedOn, "the audit row says what the write that landed did");
        audited.RootElement.GetProperty("topMatchReportMailTurnedOn").GetBoolean()
            .ShouldBe(topTurnedOn, "the audit row says what the write that landed did");
    }

    // ADR 0162 (#2130) - the withdrawal of the match consent commits while a bell-switch save is held. The held save is re-run
    // on a fresh read, so it lays only its own stamp over the withdrawal and never restores the consent: the bell's switch
    // is a delivery choice and carries no consent field (security V3; the problem ADR 0164 D5 closed for the mail pauses).
    [Fact]
    public async Task A_withdrawal_committed_inside_a_bell_switch_save_stands_and_the_switch_still_lands()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        granted.Preferences.NotificationConsentWithdrawnAt.ShouldBeNull();
        granted.Preferences.NotificationFeedMatchesOffAt.ShouldBeNull();

        HttpStatusCode? withdrawalStatus = null;
        Preferences? rightAfterWithdrawal = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            withdrawalStatus = (await _competitor.PutAsJsonAsync(ConsentPath, new { enabled = false }, raceCt)).StatusCode;
            rightAfterWithdrawal = (await ReadSeekerAsync(userId, raceCt)).Preferences;
        });
        HttpResponseMessage switchSave;
        try
        {
            switchSave = await _client.PutAsJsonAsync(FeedMatchesPath, new { enabled = false }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        withdrawalStatus.ShouldBe(HttpStatusCode.NoContent);
        switchSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterWithdrawal.ShouldNotBeNull();
        rightAfterWithdrawal.NotificationConsentWithdrawnAt.ShouldNotBeNull();

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        // The withdrawal stands, and the switch landed: the held save re-ran on a fresh read and laid only its own stamp.
        stored.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        stored.NotificationConsentWithdrawnAt.ShouldBe(rightAfterWithdrawal.NotificationConsentWithdrawnAt);
        stored.NotificationFeedMatchesOffAt.ShouldNotBeNull();
    }

    // The cap: a withdrawal whose row is written again before every one of its attempts commits is
    // refused with 409, and nothing of it is stored — the consent is still on, and no consent row
    // records a withdrawal that did not happen.
    [Fact]
    public async Task A_withdrawal_that_loses_every_attempt_is_refused_with_409_and_writes_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var granted = await ReadSeekerAsync(userId, ct);
        var auditBefore = (await ReadAuditEntriesAsync(granted.Id.Value, ct)).Select(a => a.Id).ToHashSet();

        var competingStatuses = new List<HttpStatusCode>();
        string[] cadences = ["Daily", "Weekly", "Daily"];
        _factory.JobSeekerSaveRace.Arm(userId, times: 3, async raceCt =>
        {
            var cadence = cadences[competingStatuses.Count];
            competingStatuses.Add(
                (await _competitor.PutAsJsonAsync(CadencePath, new { cadence }, raceCt)).StatusCode);
        });
        HttpResponseMessage withdrawal;
        try
        {
            withdrawal = await _client.PutAsJsonAsync(ConsentPath, new { enabled = false }, ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(3);
        competingStatuses.ShouldBe([HttpStatusCode.NoContent, HttpStatusCode.NoContent, HttpStatusCode.NoContent]);
        withdrawal.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
        stored.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        stored.NotificationConsentWithdrawnAt.ShouldBeNull();
        stored.NotificationConsentAt.ShouldBe(granted.Preferences.NotificationConsentAt);
        stored.DigestCadence.ShouldBe(DigestCadence.Daily);

        var added = (await ReadAuditEntriesAsync(granted.Id.Value, ct))
            .Where(a => !auditBefore.Contains(a.Id))
            .Select(a => a.EventType)
            .ToList();
        added.ShouldBe(
            ["JobSeeker.DigestCadenceUpdated", "JobSeeker.DigestCadenceUpdated", "JobSeeker.DigestCadenceUpdated"]);
    }

    private static Task<HttpResponseMessage> PatchMatchPreferencesAsync(
        HttpClient client, string json, CancellationToken ct) =>
        client.PatchAsync(MatchPreferencesPath, new StringContent(json, Encoding.UTF8, "application/json"), ct);

    // #1918 — two tabs writing different parts of the match preferences. The held skills
    // request has read the row before the other tab's occupations commit; its replay reads that commit
    // and lays only the skills over it.
    [Fact]
    public async Task An_occupations_patch_committed_inside_a_skills_patch_stands_and_the_skills_still_land()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await PatchMatchPreferencesAsync(
            _client,
            """
            {
              "occupations": {"preferredOccupationGroups": ["grp_a", "grp_b"], "preferredOccupationExperience": [{"conceptId": "grp_a", "years": 4}]},
              "skills": {"preferredSkills": ["sk_a", "sk_b"]},
              "locations": {"preferredRegions": ["reg_a"], "preferredMunicipalities": ["kn_a"], "preferredRemote": true},
              "employmentTypes": {"preferredEmploymentTypes": ["et_a"]},
              "experience": {"experienceYears": 7}
            }
            """,
            ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var seeded = (await ReadSeekerAsync(userId, ct)).MatchPreferences;
        seeded.ShouldBe(MatchPreferences.Create(
            preferredOccupationGroups: ["grp_a", "grp_b"],
            preferredRegions: ["reg_a"],
            preferredEmploymentTypes: ["et_a"],
            preferredMunicipalities: ["kn_a"],
            preferredSkills: ["sk_a", "sk_b"],
            experienceYears: 7,
            preferredOccupationExperience: [new OccupationExperience("grp_a", 4)],
            preferredRemote: true).Value);

        HttpStatusCode? occupationsStatus = null;
        MatchPreferences? rightAfterOccupations = null;
        _factory.JobSeekerSaveRace.Arm(userId, times: 1, async raceCt =>
        {
            occupationsStatus = (await PatchMatchPreferencesAsync(
                _competitor,
                """{"occupations":{"preferredOccupationGroups":["grp_c"],"preferredOccupationExperience":[{"conceptId":"grp_c","years":2}]}}""",
                raceCt)).StatusCode;
            rightAfterOccupations = (await ReadSeekerAsync(userId, raceCt)).MatchPreferences;
        });
        HttpResponseMessage skillsSave;
        try
        {
            skillsSave = await PatchMatchPreferencesAsync(
                _client, """{"skills":{"preferredSkills":["sk_z"]}}""", ct);
        }
        finally
        {
            _factory.JobSeekerSaveRace.Disarm();
        }

        _factory.JobSeekerSaveRace.Fired.ShouldBe(1);
        occupationsStatus.ShouldBe(HttpStatusCode.NoContent);
        skillsSave.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        rightAfterOccupations.ShouldNotBeNull();
        rightAfterOccupations.PreferredOccupationGroups.ShouldBe(["grp_c"]);
        rightAfterOccupations.PreferredSkills.ShouldBe(seeded.PreferredSkills);

        var stored = (await ReadSeekerAsync(userId, ct)).MatchPreferences;
        stored.PreferredOccupationGroups.ShouldBe(["grp_c"]);
        stored.PreferredOccupationExperience.ShouldBe([new OccupationExperience("grp_c", 2)]);
        stored.PreferredSkills.ShouldBe(["sk_z"]);
        stored.PreferredRegions.ShouldBe(seeded.PreferredRegions);
        stored.PreferredMunicipalities.ShouldBe(seeded.PreferredMunicipalities);
        stored.PreferredRemote.ShouldBe(seeded.PreferredRemote);
        stored.PreferredEmploymentTypes.ShouldBe(seeded.PreferredEmploymentTypes);
        stored.ExperienceYears.ShouldBe(seeded.ExperienceYears);
    }
}
