using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
/// ADR 0164 (#1665) - the consents to mail about followed companies and about Branschbevakningar end with the e-mail
/// consent and with the report, end to end on the wired API and real Postgres: the stored row, the profile the settings
/// page reads, the audit row, and the refusal of a yes while either switch is off.
/// </summary>
[Collection("Api")]
public sealed class WatchMailConsentsEndpointTests(ApiFactory factory)
{
    private const string MailPath = "/api/v1/me/notification-mail-consent";
    private const string ReportPath = "/api/v1/me/periodic-report-mail";
    private const string FollowPath = "/api/v1/me/followed-company-notification-consent";
    private const string CriterionPath = "/api/v1/me/criterion-ad-mail-consent";

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> AuthenticateAsync()
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: Ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        return Guid.Parse(me.GetProperty("userId").GetString()!);
    }

    private async Task PutAsync(string path, bool enabled) =>
        (await _client.PutAsJsonAsync(path, new { enabled }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

    private async Task<(bool Follow, bool Criterion)> ProfileAsync()
    {
        var profile = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me/profile", Ct);
        return (profile.GetProperty("followedCompanyNotificationsEnabled").GetBoolean(),
            profile.GetProperty("criterionAdMailConsentEnabled").GetBoolean());
    }

    private async Task<JobSeeker> ReadSeekerAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct);
    }

    private async Task<List<AuditLogEntry>> ReadAuditEntriesAsync(Guid aggregateId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditLogEntries.Where(a => a.AggregateId == aggregateId).OrderBy(a => a.OccurredAt).ToListAsync(Ct);
    }

    private async Task<(string EventType, bool Follow, bool Criterion)> LastAuditedWithdrawalAsync(Guid jobSeekerId)
    {
        var last = (await ReadAuditEntriesAsync(jobSeekerId))[^1];
        using var payload = JsonDocument.Parse(last.Payload.ShouldNotBeNull());
        return (last.EventType, payload.RootElement.GetProperty("followedCompanyConsentWithdrawn").GetBoolean(),
            payload.RootElement.GetProperty("criterionAdMailConsentWithdrawn").GetBoolean());
    }

    [Theory]
    [InlineData(MailPath, "JobSeeker.NotificationMailConsentUpdated")]
    [InlineData(ReportPath, "JobSeeker.PeriodicReportMailUpdated")]
    public async Task PUT_off_withdraws_both_in_the_same_save_and_on_restores_neither(string abovePath, string eventType)
    {
        var userId = await AuthenticateAsync();
        await PutAsync(MailPath, true);
        await PutAsync(FollowPath, true);
        await PutAsync(CriterionPath, true);
        (await ProfileAsync()).ShouldBe((true, true));
        var given = await ReadSeekerAsync(userId);
        var auditBefore = (await ReadAuditEntriesAsync(given.Id.Value)).Count;

        await PutAsync(abovePath, false);

        (await ProfileAsync()).ShouldBe((false, false));
        var off = (await ReadSeekerAsync(userId)).Preferences;
        var offAt = abovePath == MailPath ? off.NotificationMailConsentWithdrawnAt : off.PeriodicReportMailOffAt;
        offAt.ShouldNotBeNull();
        off.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(offAt);
        off.CriterionAdMailConsentWithdrawnAt.ShouldBe(offAt);
        off.FollowedCompanyNotificationConsentAt.ShouldBe(given.Preferences.FollowedCompanyNotificationConsentAt);
        off.CriterionAdMailConsentAt.ShouldBe(given.Preferences.CriterionAdMailConsentAt);
        (await ReadAuditEntriesAsync(given.Id.Value)).Count.ShouldBe(auditBefore + 1, "one act, one row");
        (await LastAuditedWithdrawalAsync(given.Id.Value)).ShouldBe((eventType, true, true));

        await PutAsync(abovePath, false);
        (await ReadSeekerAsync(userId)).Preferences.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(offAt);
        (await LastAuditedWithdrawalAsync(given.Id.Value)).ShouldBe((eventType, false, false));

        await PutAsync(abovePath, true);
        (await ProfileAsync()).ShouldBe((false, false));

        await PutAsync(FollowPath, true);
        await PutAsync(CriterionPath, true);
        var again = (await ReadSeekerAsync(userId)).Preferences;
        again.FollowedCompanyNotificationConsentAt.ShouldNotBeNull().ShouldBeGreaterThan(offAt.Value);
        again.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBeNull();
        again.CriterionAdMailConsentAt.ShouldNotBeNull().ShouldBeGreaterThan(offAt.Value);
        again.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
    }

    // A yes to a mail that is off would mail nothing, so it is a conflict and leaves no trace. A no always goes through.
    [Theory]
    [InlineData(FollowPath, false, true)]
    [InlineData(FollowPath, true, false)]
    [InlineData(CriterionPath, false, true)]
    [InlineData(CriterionPath, true, false)]
    public async Task PUT_yes_while_the_mail_or_the_report_is_off_returns_409_and_writes_nothing(
        string path, bool mailOn, bool reportOn)
    {
        var userId = await AuthenticateAsync();
        if (mailOn)
            await PutAsync(MailPath, true);
        if (!reportOn)
            await PutAsync(ReportPath, false);
        var before = await ReadSeekerAsync(userId);
        var auditBefore = (await ReadAuditEntriesAsync(before.Id.Value)).Count;

        (await _client.PutAsJsonAsync(path, new { enabled = true }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var after = await ReadSeekerAsync(userId);
        after.Preferences.ShouldBe(before.Preferences);
        after.UpdatedAt.ShouldBe(before.UpdatedAt);
        (await ReadAuditEntriesAsync(before.Id.Value)).Count.ShouldBe(auditBefore);

        await PutAsync(path, false);
    }
}
