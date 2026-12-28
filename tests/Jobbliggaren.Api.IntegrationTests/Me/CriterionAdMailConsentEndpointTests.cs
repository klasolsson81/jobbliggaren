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
/// #1665 — <c>PUT /api/v1/me/criterion-ad-mail-consent</c>, the consent to get new ads from the user's Branschbevakningar
/// by e-mail, end to end on the wired API and real Postgres. Its rate-limit bucket is pinned with the other consents' in
/// <see cref="NotificationMailConsentEndpointTests"/>.
/// </summary>
[Collection("Api")]
public class CriterionAdMailConsentEndpointTests(ApiFactory factory)
{
    private const string ConsentPath = "/api/v1/me/criterion-ad-mail-consent";
    private const string EventType = "JobSeeker.CriterionAdMailConsentUpdated";

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<Guid> AuthenticateAsync()
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: Ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);

        // This consent is refused while e-mail is off (WatchMailConsentsEndpointTests).
        await PutAsync("/api/v1/me/notification-mail-consent", new { enabled = true });
        var me = await _client.GetFromJsonAsync<JsonElement>("/api/v1/me", Ct);
        return Guid.Parse(me.GetProperty("userId").GetString()!);
    }

    private Task<JsonElement> GetProfileAsync() => _client.GetFromJsonAsync<JsonElement>("/api/v1/me/profile", Ct);

    private async Task PutAsync(string path, object body) =>
        (await _client.PutAsJsonAsync(path, body, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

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
        return await db.AuditLogEntries.Where(a => a.AggregateId == aggregateId).ToListAsync(Ct);
    }

    [Fact]
    public async Task PUT_anonymous_returns_401()
    {
        (await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // K1 and K3: off from the start, and a grant after a withdrawal is stamped anew in the stored row.
    [Fact]
    public async Task PUT_grant_withdrawal_and_new_grant_read_back_and_the_new_grant_moves_the_stamp()
    {
        var userId = await AuthenticateAsync();
        (await GetProfileAsync()).GetProperty("criterionAdMailConsentEnabled").GetBoolean().ShouldBeFalse();

        await PutAsync(ConsentPath, new { enabled = true });
        (await GetProfileAsync()).GetProperty("criterionAdMailConsentEnabled").GetBoolean().ShouldBeTrue();
        var first = (await ReadSeekerAsync(userId)).Preferences;
        first.CriterionAdMailConsentAt.ShouldNotBeNull();
        first.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();

        await PutAsync(ConsentPath, new { enabled = true });
        (await ReadSeekerAsync(userId)).Preferences.CriterionAdMailConsentAt
            .ShouldBe(first.CriterionAdMailConsentAt, "a repeated on moves nothing");

        await PutAsync(ConsentPath, new { enabled = false });
        (await GetProfileAsync()).GetProperty("criterionAdMailConsentEnabled").GetBoolean().ShouldBeFalse();
        var withdrawn = (await ReadSeekerAsync(userId)).Preferences;
        withdrawn.CriterionAdMailConsentAt.ShouldBe(first.CriterionAdMailConsentAt);
        withdrawn.CriterionAdMailConsentWithdrawnAt.ShouldNotBeNull();

        await PutAsync(ConsentPath, new { enabled = true });
        var second = (await ReadSeekerAsync(userId)).Preferences;
        second.CriterionAdMailConsentEnabled.ShouldBeTrue();
        second.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
        second.CriterionAdMailConsentAt.ShouldNotBeNull()
            .ShouldBeGreaterThan(withdrawn.CriterionAdMailConsentWithdrawnAt.Value);
    }

    [Fact]
    public async Task GET_profile_carries_the_flag_and_no_stamp()
    {
        await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        await PutAsync(ConsentPath, new { enabled = false });

        (await GetProfileAsync()).EnumerateObject().Select(property => property.Name)
            .Where(name => name.Contains("criterionAdMail", StringComparison.OrdinalIgnoreCase))
            .ShouldBe(["criterionAdMailConsentEnabled"]);
    }

    // A missing `enabled` is refused, never bound to `false`: an empty body must not record a withdrawal nobody made.
    [Fact]
    public async Task PUT_without_enabled_returns_400_and_writes_nothing()
    {
        var userId = await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        var seeker = await ReadSeekerAsync(userId);
        var auditBefore = (await ReadAuditEntriesAsync(seeker.Id.Value)).Count;

        (await _client.PutAsJsonAsync(ConsentPath, new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await ReadSeekerAsync(userId)).Preferences.ShouldBe(seeker.Preferences);
        (await ReadAuditEntriesAsync(seeker.Id.Value)).Count.ShouldBe(auditBefore);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PUT_writes_exactly_one_audit_row_carrying_only_the_requested_enabled(bool enabled)
    {
        var userId = await AuthenticateAsync();
        if (!enabled)
            await PutAsync(ConsentPath, new { enabled = true });
        var jobSeekerId = (await ReadSeekerAsync(userId)).Id.Value;
        var before = (await ReadAuditEntriesAsync(jobSeekerId)).Select(a => a.Id).ToHashSet();

        await PutAsync(ConsentPath, new { enabled });

        var entry = (await ReadAuditEntriesAsync(jobSeekerId)).Where(a => !before.Contains(a.Id)).ShouldHaveSingleItem();
        entry.EventType.ShouldBe(EventType);
        entry.AggregateType.ShouldBe("JobSeeker");
        entry.UserId.ShouldBe(userId);
        using var payload = JsonDocument.Parse(entry.Payload.ShouldNotBeNull());
        var property = payload.RootElement.EnumerateObject().ShouldHaveSingleItem();
        property.Name.ShouldBe("enabled");
        property.Value.GetBoolean().ShouldBe(enabled);
    }

    // K1: every other consent granted leaves this one off, and this one's writes leave every other key as it was.
    [Fact]
    public async Task The_consent_and_every_other_control_leave_each_other_alone()
    {
        var userId = await AuthenticateAsync();
        await PutAsync("/api/v1/me/background-match-notification-consent", new { enabled = true });
        await PutAsync("/api/v1/me/followed-company-notification-consent", new { enabled = true });
        await PutAsync("/api/v1/me/top-match-mail", new { enabled = false });
        await PutAsync("/api/v1/me/digest-cadence", new { cadence = "Daily" });
        await PutAsync("/api/v1/me/notification-feed/company-watch-criterion-ads", new { enabled = false });
        var before = (await ReadSeekerAsync(userId)).Preferences;
        before.CriterionAdMailConsentEnabled.ShouldBeFalse();
        before.CriterionAdMailConsentAt.ShouldBeNull();

        foreach (var enabled in new[] { true, false })
        {
            await PutAsync(ConsentPath, new { enabled });

            var stored = (await ReadSeekerAsync(userId)).Preferences;
            stored.CriterionAdMailConsentEnabled.ShouldBe(enabled);
            stored.ShouldBe(before with
            {
                CriterionAdMailConsentEnabled = stored.CriterionAdMailConsentEnabled,
                CriterionAdMailConsentAt = stored.CriterionAdMailConsentAt,
                CriterionAdMailConsentWithdrawnAt = stored.CriterionAdMailConsentWithdrawnAt,
            });
        }
    }
}
