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
/// #1665 — <c>PUT /api/v1/me/periodic-report-mail</c>, the report's own switch, end to end on the wired API and real
/// Postgres. "Off" also withdraws the two consents that work only through the report, and "on" restores neither. Every other
/// consent, the choice of Good matches, the cadence and the other switches stay as they were.
/// </summary>
[Collection("Api")]
public class PeriodicReportMailEndpointTests(ApiFactory factory)
{
    private const string MailPath = "/api/v1/me/periodic-report-mail";
    private const string ConsentPath = "/api/v1/me/background-match-notification-consent";
    private const string FollowPath = "/api/v1/me/followed-company-notification-consent";
    private const string CadencePath = "/api/v1/me/digest-cadence";
    private const string EventType = "JobSeeker.PeriodicReportMailUpdated";

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<Guid> AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", ct);
        return Guid.Parse(me.GetProperty("userId").GetString()!);
    }

    private async Task<JsonElement> GetProfileAsync(CancellationToken ct)
    {
        var response = await _client.GetAsync("/api/v1/me/profile", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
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

    private async Task<int> ReadAuditEntryCountAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditLogEntries.CountAsync(ct);
    }

    [Fact]
    public async Task PUT_periodic_report_mail_anonymous_returns_401_and_writes_no_audit_row()
    {
        var ct = TestContext.Current.CancellationToken;
        var before = await ReadAuditEntryCountAsync(ct);

        var response = await _client.PutAsJsonAsync(MailPath, new { enabled = false }, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadAuditEntryCountAsync(ct)).ShouldBe(before);
    }

    [Fact]
    public async Task PUT_periodic_report_mail_returns_204_and_profile_reads_the_new_value_back()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync("/api/v1/me/notification-mail-consent", new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetProfileAsync(ct)).GetProperty("periodicReportMailEnabled").GetBoolean().ShouldBeTrue();

        (await _client.PutAsJsonAsync(MailPath, new { enabled = false }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var off = await GetProfileAsync(ct);
        off.GetProperty("periodicReportMailEnabled").GetBoolean().ShouldBeFalse();
        off.GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeTrue();
        off.GetProperty("topMatchMailEnabled").GetBoolean().ShouldBeTrue();
        (await ReadSeekerAsync(userId, ct)).Preferences.PeriodicReportMailOffAt.ShouldNotBeNull();

        (await _client.PutAsJsonAsync(MailPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetProfileAsync(ct)).GetProperty("periodicReportMailEnabled").GetBoolean().ShouldBeTrue();
        (await ReadSeekerAsync(userId, ct)).Preferences.PeriodicReportMailOffAt.ShouldBeNull();
    }

    [Fact]
    public async Task PUT_periodic_report_mail_without_enabled_returns_400_and_writes_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        var jobSeekerId = (await ReadSeekerAsync(userId, ct)).Id.Value;
        var auditBefore = (await ReadAuditEntriesAsync(jobSeekerId, ct)).Count;

        var put = await _client.PutAsJsonAsync(MailPath, new { }, ct);

        put.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadSeekerAsync(userId, ct)).Preferences.PeriodicReportMailOffAt.ShouldBeNull();
        (await ReadAuditEntriesAsync(jobSeekerId, ct)).Count.ShouldBe(auditBefore);
    }

    [Fact]
    public async Task PUT_periodic_report_mail_writes_exactly_one_audit_row_with_the_requested_enabled_and_what_it_withdrew()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        var jobSeekerId = (await ReadSeekerAsync(userId, ct)).Id.Value;
        var before = (await ReadAuditEntriesAsync(jobSeekerId, ct)).Select(a => a.Id).ToHashSet();

        (await _client.PutAsJsonAsync(MailPath, new { enabled = false }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var added = (await ReadAuditEntriesAsync(jobSeekerId, ct)).Where(a => !before.Contains(a.Id)).ToList();
        var entry = added.ShouldHaveSingleItem();
        entry.EventType.ShouldBe(EventType);
        entry.AggregateType.ShouldBe("JobSeeker");
        entry.AggregateId.ShouldBe(jobSeekerId);
        entry.UserId.ShouldBe(userId);
        using var payload = JsonDocument.Parse(entry.Payload.ShouldNotBeNull());
        payload.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["enabled", "followedCompanyConsentWithdrawn", "criterionAdMailConsentWithdrawn"], ignoreOrder: true);
        payload.RootElement.EnumerateObject().ShouldAllBe(property => property.Value.ValueKind == JsonValueKind.False);
    }

    [Fact]
    public async Task PUT_periodic_report_mail_writes_its_stamp_and_the_two_withdrawals_and_nothing_else()
    {
        var ct = TestContext.Current.CancellationToken;
        var userId = await AuthenticateAsync(ct);
        (await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync("/api/v1/me/notification-mail-consent", new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync(FollowPath, new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync("/api/v1/me/criterion-ad-mail-consent", new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync("/api/v1/me/good-match-report-mail", new { enabled = true }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _client.PutAsJsonAsync(CadencePath, new { cadence = "Daily" }, ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var consents = (await ReadSeekerAsync(userId, ct)).Preferences;
        DateTimeOffset? offAt = null;

        foreach (var enabled in new[] { false, true })
        {
            (await _client.PutAsJsonAsync(MailPath, new { enabled }, ct))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);

            var profile = await GetProfileAsync(ct);
            profile.GetProperty("backgroundMatchNotificationsEnabled").GetBoolean().ShouldBeTrue();
            profile.GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeTrue();
            profile.GetProperty("followedCompanyNotificationsEnabled").GetBoolean().ShouldBeFalse();
            profile.GetProperty("criterionAdMailConsentEnabled").GetBoolean().ShouldBeFalse();
            profile.GetProperty("digestCadence").GetString().ShouldBe("Daily");
            var stored = (await ReadSeekerAsync(userId, ct)).Preferences;
            offAt ??= stored.PeriodicReportMailOffAt.ShouldNotBeNull();
            stored.ShouldBe(consents with
            {
                PeriodicReportMailOffAt = enabled ? null : offAt,
                FollowedCompanyNotificationsEnabled = false,
                FollowedCompanyNotificationConsentWithdrawnAt = offAt,
                CriterionAdMailConsentEnabled = false,
                CriterionAdMailConsentWithdrawnAt = offAt,
            });
        }
    }
}
