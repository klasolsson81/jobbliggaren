using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.MyProfile;

/// <summary>
/// #2413 — <c>PUT /api/v1/me/notification-mail-consent</c>, the e-mail consent, end to end on the wired API and real
/// Postgres. The load-bearing pins: a write in either direction stamps the consent's own triple and leaves both
/// purpose consents, both mail types, the cadence and the bell exactly as they were; it is audited under its own name
/// with the requested <c>enabled</c>, the text's version and whether it turned on the Top and the Good matches in the report (E10, #1665); it rides the consent bucket and no other route does (T8); and the
/// retired pause route is gone.
/// </summary>
[Collection("Api")]
public class NotificationMailConsentEndpointTests(ApiFactory factory)
{
    private const string ConsentPath = "/api/v1/me/notification-mail-consent";
    private const string MatchConsentPath = "/api/v1/me/background-match-notification-consent";
    private const string FollowConsentPath = "/api/v1/me/followed-company-notification-consent";
    private const string CriterionConsentPath = "/api/v1/me/criterion-ad-mail-consent";
    private const string GoodMatchReportMailPath = "/api/v1/me/good-match-report-mail";
    private const string TopMatchReportMailPath = "/api/v1/me/top-match-report-mail";
    private const string PeriodicReportMailPath = "/api/v1/me/periodic-report-mail";
    private const string TopMatchMailPath = "/api/v1/me/top-match-mail";
    private const string SummaryMailPath = "/api/v1/me/match-summary-mail";
    private const string CadencePath = "/api/v1/me/digest-cadence";
    private const string BellPath = "/api/v1/me/notification-feed";
    private const string EventType = "JobSeeker.NotificationMailConsentUpdated";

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

    private async Task<JsonElement> GetProfileAsync()
    {
        var response = await _client.GetAsync("/api/v1/me/profile", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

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
        return await db.AuditLogEntries
            .Where(a => a.AggregateId == aggregateId)
            .OrderBy(a => a.OccurredAt)
            .ToListAsync(Ct);
    }

    private async Task<int> ReadAuditEntryCountAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.AuditLogEntries.CountAsync(Ct);
    }

    [Fact]
    public async Task PUT_anonymous_returns_401_and_writes_no_audit_row()
    {
        var before = await ReadAuditEntryCountAsync();

        var response = await _client.PutAsJsonAsync(ConsentPath, new { enabled = true }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadAuditEntryCountAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task PUT_returns_204_and_the_profile_reads_the_consent_back_in_both_directions()
    {
        var userId = await AuthenticateAsync();
        (await GetProfileAsync()).GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeFalse();

        await PutAsync(ConsentPath, new { enabled = true });

        (await GetProfileAsync()).GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeTrue();
        var granted = (await ReadSeekerAsync(userId)).Preferences;
        granted.NotificationMailConsentEnabled.ShouldBeTrue();
        granted.NotificationMailConsentAt.ShouldNotBeNull();
        granted.NotificationMailConsentWithdrawnAt.ShouldBeNull();

        await PutAsync(ConsentPath, new { enabled = false });

        (await GetProfileAsync()).GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeFalse();
        var withdrawn = (await ReadSeekerAsync(userId)).Preferences;
        withdrawn.NotificationMailConsentEnabled.ShouldBeFalse();
        withdrawn.NotificationMailConsentAt.ShouldBe(granted.NotificationMailConsentAt);
        withdrawn.NotificationMailConsentWithdrawnAt.ShouldNotBeNull();
    }

    // The profile carries the consent as a bool and never a stamp.
    [Fact]
    public async Task GET_profile_after_a_grant_and_a_withdrawal_carries_no_stamp()
    {
        await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        await PutAsync(ConsentPath, new { enabled = false });

        var names = (await GetProfileAsync()).EnumerateObject().Select(property => property.Name).ToList();

        names.Where(name => name.Contains("notificationMailConsent", StringComparison.OrdinalIgnoreCase))
            .ShouldBe(["notificationMailConsentEnabled"]);
        names.ShouldNotContain(name => name.EndsWith("OffAt", StringComparison.OrdinalIgnoreCase));
    }

    // A missing `enabled` is refused, never bound to `false`: an empty body must not record a withdrawal nobody made.
    [Fact]
    public async Task PUT_without_enabled_returns_400_and_writes_nothing()
    {
        var userId = await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        var seeker = await ReadSeekerAsync(userId);
        var auditBefore = (await ReadAuditEntriesAsync(seeker.Id.Value)).Count;

        var put = await _client.PutAsJsonAsync(ConsentPath, new { }, Ct);

        put.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadSeekerAsync(userId)).Preferences.ShouldBe(seeker.Preferences);
        (await ReadAuditEntriesAsync(seeker.Id.Value)).Count.ShouldBe(auditBefore);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PUT_without_a_text_version_writes_exactly_one_audit_row_with_the_requested_enabled(bool enabled)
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
        entry.AggregateId.ShouldBe(jobSeekerId);
        entry.UserId.ShouldBe(userId);
        using var payload = JsonDocument.Parse(entry.Payload.ShouldNotBeNull());
        payload.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(
                [
                    "enabled", "textVersion", "goodMatchReportMailTurnedOn", "topMatchReportMailTurnedOn",
                    "followedCompanyConsentWithdrawn", "criterionAdMailConsentWithdrawn",
                ],
                ignoreOrder: true);
        payload.RootElement.GetProperty("enabled").ValueKind.ShouldBe(enabled ? JsonValueKind.True : JsonValueKind.False);
        payload.RootElement.GetProperty("textVersion").ValueKind.ShouldBe(JsonValueKind.Null);
        payload.RootElement.GetProperty("goodMatchReportMailTurnedOn").GetBoolean().ShouldBeFalse();
        payload.RootElement.GetProperty("topMatchReportMailTurnedOn").GetBoolean().ShouldBeFalse();
    }

    // #1665: the first yes under the text that names Top and Good matches in the report turns them on, also with the mails
    // sent right away off, and the audit row says so. A yes under another text does not, and what the client sent is not
    // stored.
    [Theory]
    [InlineData("2", true, "2")]
    [InlineData("3", true, "3")]
    [InlineData("someone@example.com", false, "unknown")]
    public async Task PUT_grant_with_a_text_version_turns_the_top_and_good_matches_on_only_when_the_server_knows_it(
        string textVersion, bool turnedOn, string audited)
    {
        var userId = await AuthenticateAsync();
        var jobSeekerId = (await ReadSeekerAsync(userId)).Id.Value;

        await PutAsync(TopMatchMailPath, new { enabled = false });

        await PutAsync(ConsentPath, new { enabled = true, textVersion });

        var profile = await GetProfileAsync();
        profile.GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeTrue();
        profile.GetProperty("goodMatchReportMailEnabled").GetBoolean().ShouldBe(turnedOn);
        profile.GetProperty("topMatchReportMailEnabled").GetBoolean().ShouldBe(turnedOn);
        profile.GetProperty("topMatchMailEnabled").GetBoolean().ShouldBeFalse();
        var stored = (await ReadSeekerAsync(userId)).Preferences;
        stored.GoodMatchReportMailAt.ShouldBe(turnedOn ? stored.NotificationMailConsentAt : null);
        stored.TopMatchReportMailAt.ShouldBe(turnedOn ? stored.NotificationMailConsentAt : null);
        var entry = (await ReadAuditEntriesAsync(jobSeekerId)).Where(a => a.EventType == EventType).ShouldHaveSingleItem();
        entry.Payload.ShouldNotBeNull().ShouldNotContain("@");
        using var payload = JsonDocument.Parse(entry.Payload);
        payload.RootElement.GetProperty("textVersion").GetString().ShouldBe(audited);
        payload.RootElement.GetProperty("goodMatchReportMailTurnedOn").GetBoolean().ShouldBe(turnedOn);
        payload.RootElement.GetProperty("topMatchReportMailTurnedOn").GetBoolean().ShouldBe(turnedOn);
    }

    // #1665, Major: who has turned the Good or the Top matches off themself keeps them off when e-mail is turned off and on.
    [Fact]
    public async Task PUT_regrant_never_turns_on_matches_in_the_report_the_user_has_turned_off()
    {
        var userId = await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true, textVersion = "2" });
        await PutAsync(GoodMatchReportMailPath, new { enabled = false });
        await PutAsync(TopMatchReportMailPath, new { enabled = false });
        var before = (await ReadSeekerAsync(userId)).Preferences;
        await PutAsync(ConsentPath, new { enabled = false, textVersion = "2" });

        await PutAsync(ConsentPath, new { enabled = true, textVersion = "2" });

        var stored = (await ReadSeekerAsync(userId)).Preferences;
        stored.NotificationMailConsentEnabled.ShouldBeTrue();
        stored.GoodMatchReportMailEnabled.ShouldBeFalse();
        stored.GoodMatchReportMailAt.ShouldBe(before.GoodMatchReportMailAt);
        stored.GoodMatchReportMailWithdrawnAt.ShouldBe(before.GoodMatchReportMailWithdrawnAt);
        stored.TopMatchReportMailEnabled.ShouldBeFalse();
        stored.TopMatchReportMailAt.ShouldBe(before.TopMatchReportMailAt);
        stored.TopMatchReportMailWithdrawnAt.ShouldBe(before.TopMatchReportMailWithdrawnAt);
    }

    // T5: every other control moved off its default first, so a write that touched any of them would show. The two consents
    // that cannot stand without this one have a class of their own, WatchMailConsentsEndpointTests.
    [Fact]
    public async Task PUT_in_either_direction_writes_the_consent_triple_and_nothing_else()
    {
        var userId = await AuthenticateAsync();
        await PutAsync(MatchConsentPath, new { enabled = true });
        await PutAsync(MatchConsentPath, new { enabled = false });
        await PutAsync(TopMatchMailPath, new { enabled = false });
        await PutAsync(CadencePath, new { cadence = "Daily" });
        await PutAsync(BellPath, new { enabled = false });
        var before = (await ReadSeekerAsync(userId)).Preferences;
        before.DigestCadence.ShouldBe(DigestCadence.Daily, "the cadence write must have landed for this test to see it");

        foreach (var enabled in new[] { true, false, true })
        {
            await PutAsync(ConsentPath, new { enabled });

            var stored = (await ReadSeekerAsync(userId)).Preferences;
            stored.NotificationMailConsentEnabled.ShouldBe(enabled);
            stored.ShouldBe(before with
            {
                NotificationMailConsentEnabled = stored.NotificationMailConsentEnabled,
                NotificationMailConsentAt = stored.NotificationMailConsentAt,
                NotificationMailConsentWithdrawnAt = stored.NotificationMailConsentWithdrawnAt,
            });
            stored.NotificationMailConsentCarriedOverAt.ShouldBeNull();
        }
    }

    // D6: a re-grant brings the mail types back as the user left them.
    [Fact]
    public async Task PUT_regrant_leaves_a_switched_off_mail_type_off()
    {
        var userId = await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        await PutAsync(TopMatchMailPath, new { enabled = false });
        var topMatchOffAt = (await ReadSeekerAsync(userId)).Preferences.TopMatchMailOffAt.ShouldNotBeNull();
        await PutAsync(ConsentPath, new { enabled = false });

        await PutAsync(ConsentPath, new { enabled = true });

        var profile = await GetProfileAsync();
        profile.GetProperty("notificationMailConsentEnabled").GetBoolean().ShouldBeTrue();
        profile.GetProperty("topMatchMailEnabled").GetBoolean().ShouldBeFalse();
        profile.GetProperty("matchSummaryMailEnabled").GetBoolean().ShouldBeTrue();
        (await ReadSeekerAsync(userId)).Preferences.TopMatchMailOffAt.ShouldBe(topMatchOffAt);
    }

    // T5 the other way: neither purpose consent's route writes the e-mail consent.
    [Theory]
    [InlineData(MatchConsentPath)]
    [InlineData(FollowConsentPath)]
    [InlineData(CriterionConsentPath)]
    [InlineData(GoodMatchReportMailPath)]
    [InlineData(TopMatchReportMailPath)]
    [InlineData(TopMatchMailPath)]
    [InlineData(SummaryMailPath)]
    public async Task PUT_on_another_control_in_either_direction_leaves_the_consent_triple_alone(string path)
    {
        var userId = await AuthenticateAsync();
        await PutAsync(ConsentPath, new { enabled = true });
        var before = (await ReadSeekerAsync(userId)).Preferences;

        foreach (var enabled in new[] { true, false })
        {
            await PutAsync(path, new { enabled });

            var stored = (await ReadSeekerAsync(userId)).Preferences;
            stored.NotificationMailConsentEnabled.ShouldBe(before.NotificationMailConsentEnabled);
            stored.NotificationMailConsentAt.ShouldBe(before.NotificationMailConsentAt);
            stored.NotificationMailConsentWithdrawnAt.ShouldBe(before.NotificationMailConsentWithdrawnAt);
            stored.NotificationMailConsentCarriedOverAt.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("GET")]
    public async Task The_retired_pause_route_is_gone(string method)
    {
        await AuthenticateAsync();

        var response = await _client.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), "/api/v1/me/notification-mail")
            {
                Content = method == "PUT" ? JsonContent.Create(new { enabled = false }) : null,
            },
            Ct);

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
    }

    // ── T8: the consent bucket's wiring ─────────────────────────────────────────────────────────

    private static readonly string[] ConsentRoutes =
    [
        MatchConsentPath, FollowConsentPath, ConsentPath, CriterionConsentPath, GoodMatchReportMailPath,
        TopMatchReportMailPath, PeriodicReportMailPath,
    ];

    [Fact]
    public void Exactly_the_seven_consent_routes_carry_the_consent_bucket()
    {
        var onConsentWrite = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
                == RateLimitingExtensions.ConsentWritePolicy)
            .Select(endpoint => (endpoint.RoutePattern.RawText, Methods: string.Join(',', Methods(endpoint))))
            .ToList();

        onConsentWrite.ShouldBe(ConsentRoutes.Select(route => ((string?)route, "PUT")), ignoreOrder: true);
        foreach (var route in ConsentRoutes)
            Single(route, "PUT").Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(TopMatchMailPath)]
    [InlineData(SummaryMailPath)]
    [InlineData(CadencePath)]
    public void The_mail_types_and_the_cadence_stay_on_me_write(string route)
    {
        var endpoint = Single(route, "PUT");

        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.ShouldBe(RateLimitingExtensions.MeWritePolicy);
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldNotBeEmpty();
    }

    [Fact]
    public void No_endpoint_maps_the_retired_pause_route() =>
        Endpoints().ShouldNotContain(endpoint => endpoint.RoutePattern.RawText == "/api/v1/me/notification-mail");

    // A spent bucket refuses the next consent write with the bucket's own Retry-After. The shared factory leaves the
    // production numbers on this policy. Every write is an "off", which goes through whatever the other controls say.
    [Fact]
    public async Task A_spent_consent_bucket_answers_429_with_one_replenishment_period_as_Retry_After()
    {
        await AuthenticateAsync();
        var options = new RateLimitingOptions().ConsentWrite;
        List<HttpStatusCode> codes = [];
        HttpResponseMessage? rejected = null;
        for (var n = 0; n < options.PermitLimit + 10 && rejected is null; n++)
        {
            var response = await _client.PutAsJsonAsync(ConsentRoutes[n % ConsentRoutes.Length], new { enabled = false }, Ct);
            codes.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                rejected = response;
        }

        codes.Take(options.PermitLimit).ShouldAllBe(code => code == HttpStatusCode.NoContent);
        rejected.ShouldNotBeNull($"write {options.PermitLimit + 1} in a burst is refused");
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta
            .ShouldBe(TimeSpan.FromSeconds(options.WindowSeconds / options.SegmentsPerWindow));
        (await _client.PutAsJsonAsync(TopMatchMailPath, new { enabled = false }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent, "a mail-type switch is on me-write, never on this bucket");
    }

    private List<RouteEndpoint> Endpoints()
    {
        _ = _factory.CreateClient();
        return _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
    }

    private RouteEndpoint Single(string route, string method) =>
        Endpoints()
            .Where(endpoint => string.Equals(endpoint.RoutePattern.RawText, route, StringComparison.Ordinal)
                               && Methods(endpoint).Contains(method))
            .ShouldHaveSingleItem();

    private static IEnumerable<string> Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
}
