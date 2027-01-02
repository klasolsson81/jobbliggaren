using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.MyProfile;

/// <summary>
/// ADR 0217 (#1665) — <c>PATCH /api/v1/me/mail-choices</c>, the one route of the six notification mails, end to end on the
/// wired API and real Postgres: each mail's stored triple and the value the settings page reads, what is refused and that a
/// refusal writes nothing, the audit row, the consent bucket, and that the routes it replaced are gone.
/// </summary>
[Collection("Api")]
public sealed class MailChoicesEndpointTests(ApiFactory factory)
{
    private const string MailsPath = "/api/v1/me/mail-choices";
    private const string WatchPath = "/api/v1/me/background-match-notification-consent";
    private const string CadencePath = "/api/v1/me/digest-cadence";
    private const string BellPath = "/api/v1/me/notification-feed";
    private const string SeenPath = "/api/v1/me/jobs/seen";
    private const string EventType = "JobSeeker.MailChoicesUpdated";

    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The mail, its name on the wire and the profile's property for it.</summary>
    public static TheoryData<MailChoice, string, string> EveryMail() => new()
    {
        { MailChoice.TopMatch, "topMatch", "topMatchMailEnabled" },
        { MailChoice.TopMatchInReport, "topMatchInReport", "topMatchReportMailEnabled" },
        { MailChoice.StrongMatchInReport, "strongMatchInReport", "strongMatchReportMailEnabled" },
        { MailChoice.GoodMatchInReport, "goodMatchInReport", "goodMatchReportMailEnabled" },
        { MailChoice.FollowedCompany, "followedCompany", "followedCompanyNotificationsEnabled" },
        { MailChoice.CriterionAds, "criterionAds", "criterionAdMailConsentEnabled" },
    };

    private static readonly string[] ProfileProperties =
        [.. EveryMail().Select(row => row.Data.Item3)];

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

    private Task<HttpResponseMessage> PatchAsync(string json) =>
        _client.PatchAsync(MailsPath, new StringContent(json, Encoding.UTF8, "application/json"), Ct);

    private async Task PatchOkAsync(string json) =>
        (await PatchAsync(json)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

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
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogEntries.CountAsync(Ct);
    }

    [Fact]
    public async Task PATCH_anonymous_returns_401_and_writes_no_audit_row()
    {
        var before = await ReadAuditEntryCountAsync();

        (await PatchAsync("""{"followedCompany":true}""")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        (await ReadAuditEntryCountAsync()).ShouldBe(before);
    }

    // Every other mail is on and other controls are moved off their defaults, so a write that touched any of them would show.
    [Theory]
    [MemberData(nameof(EveryMail))]
    public async Task PATCH_one_mail_stores_its_triple_and_the_profile_reads_it_back_and_nothing_else_moves(
        MailChoice mail, string wire, string property)
    {
        var userId = await AuthenticateAsync();
        await PutAsync(WatchPath, new { enabled = true });
        await PutAsync(CadencePath, new { cadence = "Daily" });
        await PutAsync(BellPath, new { enabled = false });
        var others = EveryMail().Select(row => row.Data).Where(row => row.Item1 != mail).ToList();
        await PatchOkAsync($"{{{string.Join(',', others.Select(row => $"\"{row.Item2}\":true"))}}}");
        var before = (await ReadSeekerAsync(userId)).Preferences;
        before.DigestCadence.ShouldBe(DigestCadence.Daily, "the cadence write must have landed for this test to see it");
        before.Mail(mail).ShouldBe((false, null, null));
        (await GetProfileAsync()).GetProperty(property).GetBoolean().ShouldBeFalse();

        await PatchOkAsync($"{{\"{wire}\":true}}");

        var on = (await ReadSeekerAsync(userId)).Preferences;
        on.Mail(mail).Enabled.ShouldBeTrue();
        var givenAt = on.Mail(mail).At.ShouldNotBeNull();
        on.Mail(mail).WithdrawnAt.ShouldBeNull();
        (await ProfileMailsOnAsync()).ShouldBe(ProfileProperties, ignoreOrder: true);
        ShouldDifferOnlyIn(mail, before, on);

        await PatchOkAsync($"{{\"{wire}\":false}}");

        var off = (await ReadSeekerAsync(userId)).Preferences;
        off.Mail(mail).Enabled.ShouldBeFalse();
        off.Mail(mail).At.ShouldBe(givenAt);
        var withdrawnAt = off.Mail(mail).WithdrawnAt.ShouldNotBeNull();
        (await ProfileMailsOnAsync()).ShouldBe(ProfileProperties.Except([property]), ignoreOrder: true);
        ShouldDifferOnlyIn(mail, before, off);

        await PatchOkAsync($"{{\"{wire}\":true}}");

        var again = (await ReadSeekerAsync(userId)).Preferences.Mail(mail);
        again.At.ShouldNotBeNull().ShouldBeGreaterThan(withdrawnAt, "a new yes is the new lower bound");
        again.WithdrawnAt.ShouldBeNull();
    }

    private async Task<List<string>> ProfileMailsOnAsync()
    {
        var profile = await GetProfileAsync();
        return [.. ProfileProperties.Where(property => profile.GetProperty(property).GetBoolean())];
    }

    private static void ShouldDifferOnlyIn(MailChoice mail, Preferences before, Preferences after)
    {
        foreach (var other in Enum.GetValues<MailChoice>().Where(other => other != mail))
            after.Mail(other).ShouldBe(before.Mail(other));
        (after.DigestCadence, after.Language, after.NotificationFeedOffAt, after.BackgroundMatchNotificationsEnabled,
                after.NotificationConsentAt, after.NotificationConsentWithdrawnAt, after.NotificationConsentGivenWithMail)
            .ShouldBe((before.DigestCadence, before.Language, before.NotificationFeedOffAt,
                before.BackgroundMatchNotificationsEnabled, before.NotificationConsentAt,
                before.NotificationConsentWithdrawnAt, before.NotificationConsentGivenWithMail));
    }

    // Each mail as a bool and never a stamp, and none of the names ADR 0217 retired.
    [Fact]
    public async Task GET_profile_carries_no_stamp_and_no_retired_name()
    {
        await AuthenticateAsync();
        await PatchOkAsync("""{"topMatch":true,"grantsWatch":true}""");
        await PatchOkAsync("""{"topMatch":false}""");

        var names = (await GetProfileAsync()).EnumerateObject().Select(property => property.Name).ToList();

        names.Where(name => name.Contains("mail", StringComparison.OrdinalIgnoreCase)
                || name.Contains("notification", StringComparison.OrdinalIgnoreCase))
            .ShouldBe([.. ProfileProperties, "backgroundMatchNotificationsEnabled"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"grantsWatch":true}""")]
    [InlineData("""{"topMatch":null}""")]
    [InlineData("""{"rapporten":true}""")]
    [InlineData("""{"topMatch":"true"}""")]
    [InlineData("""{"strongMatchInReport":true,"followedCompany":false}""")]
    [InlineData("""{"followedCompany":true,"grantsWatch":true}""")]
    [InlineData("""{"topMatch":false,"grantsWatch":true}""")]
    public async Task PATCH_that_says_nothing_or_two_things_returns_400_and_writes_nothing(string json)
    {
        var userId = await AuthenticateAsync();
        await PatchOkAsync("""{"topMatch":true,"followedCompany":true,"grantsWatch":true}""");

        await ShouldBeRefusedAndWriteNothingAsync(userId, json, HttpStatusCode.BadRequest);
    }

    // The page was read while the watch was on. Nothing of the act is written, the mail that needs no watch included.
    [Theory]
    [InlineData("topMatch")]
    [InlineData("topMatchInReport")]
    [InlineData("strongMatchInReport")]
    [InlineData("goodMatchInReport")]
    public async Task PATCH_a_mail_about_matches_with_the_watch_off_returns_409_and_writes_nothing_unless_it_grants_the_watch(
        string wire)
    {
        var userId = await AuthenticateAsync();

        await ShouldBeRefusedAndWriteNothingAsync(
            userId, $"{{\"{wire}\":true,\"followedCompany\":true}}", HttpStatusCode.Conflict);

        await PatchOkAsync($"{{\"{wire}\":true,\"grantsWatch\":true}}");

        var stored = (await ReadSeekerAsync(userId)).Preferences;
        stored.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        stored.NotificationConsentGivenWithMail.ShouldBeTrue();
        stored.NotificationConsentAt.ShouldNotBeNull();
        (await GetProfileAsync()).GetProperty("backgroundMatchNotificationsEnabled").GetBoolean().ShouldBeTrue();
    }

    private async Task ShouldBeRefusedAndWriteNothingAsync(Guid userId, string json, HttpStatusCode status)
    {
        var before = await ReadSeekerAsync(userId);
        var auditBefore = (await ReadAuditEntriesAsync(before.Id.Value)).Count;

        (await PatchAsync(json)).StatusCode.ShouldBe(status);

        var after = await ReadSeekerAsync(userId);
        after.Preferences.ShouldBe(before.Preferences);
        after.UpdatedAt.ShouldBe(before.UpdatedAt);
        (await ReadAuditEntriesAsync(before.Id.Value)).Count.ShouldBe(auditBefore);
    }

    // One act, one row, with what was asked for and whether it gave the watch.
    [Theory]
    [InlineData("""{"topMatch":true,"criterionAds":true,"grantsWatch":true}""",
        """{"mails":{"topMatch":true,"criterionAds":true},"watchGranted":true}""")]
    [InlineData("""{"followedCompany":true}""", """{"mails":{"followedCompany":true},"watchGranted":false}""")]
    [InlineData("""{"goodMatchInReport":false}""", """{"mails":{"goodMatchInReport":false},"watchGranted":false}""")]
    public async Task PATCH_writes_exactly_one_audit_row(string json, string payload)
    {
        var userId = await AuthenticateAsync();
        var jobSeekerId = (await ReadSeekerAsync(userId)).Id.Value;
        var before = (await ReadAuditEntriesAsync(jobSeekerId)).Select(a => a.Id).ToHashSet();

        await PatchOkAsync(json);

        var entry = (await ReadAuditEntriesAsync(jobSeekerId)).Where(a => !before.Contains(a.Id)).ShouldHaveSingleItem();
        entry.EventType.ShouldBe(EventType);
        entry.AggregateType.ShouldBe("JobSeeker");
        entry.UserId.ShouldBe(userId);
        using var written = JsonDocument.Parse(entry.Payload.ShouldNotBeNull());
        using var expected = JsonDocument.Parse(payload);
        JsonElement.DeepEquals(written.RootElement, expected.RootElement).ShouldBeTrue(entry.Payload);
    }

    // ---------- the routes it replaced ----------

    public static TheoryData<string> TheRemovedRoutes() =>
    [
        "/api/v1/me/notification-mail-consent",
        "/api/v1/me/followed-company-notification-consent",
        "/api/v1/me/criterion-ad-mail-consent",
        "/api/v1/me/good-match-report-mail",
        "/api/v1/me/top-match-report-mail",
        "/api/v1/me/top-match-mail",
        "/api/v1/me/match-summary-mail",
        "/api/v1/me/periodic-report-mail",
        // Retired before them (#2413).
        "/api/v1/me/notification-mail",
    ];

    [Theory]
    [MemberData(nameof(TheRemovedRoutes))]
    public async Task A_removed_route_answers_404_and_is_mapped_nowhere(string route)
    {
        await AuthenticateAsync();

        (await _client.PutAsJsonAsync(route, new { enabled = true }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        Endpoints().ShouldNotContain(endpoint => endpoint.RoutePattern.RawText == route);
    }

    // ---------- the consent bucket ----------

    [Fact]
    public void Exactly_the_two_consent_routes_carry_the_consent_bucket()
    {
        var onConsentWrite = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
                == RateLimitingExtensions.ConsentWritePolicy)
            .ToList();

        onConsentWrite.Select(endpoint => (endpoint.RoutePattern.RawText, string.Join(',', Methods(endpoint))))
            .ShouldBe([(WatchPath, "PUT"), (MailsPath, "PATCH")], ignoreOrder: true);
        onConsentWrite.ShouldAllBe(endpoint => endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0);
    }

    [Theory]
    [InlineData(CadencePath, "PUT")]
    [InlineData(SeenPath, "POST")]
    public void The_cadence_and_the_automatic_seen_mark_are_on_me_write(string route, string method) =>
        Endpoints()
            .Where(endpoint => endpoint.RoutePattern.RawText == route && Methods(endpoint).Contains(method))
            .ShouldHaveSingleItem()
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.ShouldBe(RateLimitingExtensions.MeWritePolicy);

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
            var response = n % 2 == 0
                ? await PatchAsync("""{"topMatch":false}""")
                : await _client.PutAsJsonAsync(WatchPath, new { enabled = false }, Ct);
            codes.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                rejected = response;
        }

        codes.Take(options.PermitLimit).ShouldAllBe(code => code == HttpStatusCode.NoContent);
        rejected.ShouldNotBeNull($"write {options.PermitLimit + 1} in a burst is refused");
        rejected.Headers.RetryAfter.ShouldNotBeNull().Delta
            .ShouldBe(TimeSpan.FromSeconds(options.WindowSeconds / options.SegmentsPerWindow));
        await PutAsync(CadencePath, new { cadence = "Daily" });
    }

    // GDPR Art. 7(3): what browsing sends by itself never stands in the way of a withdrawal.
    [Fact]
    public async Task Browsing_cannot_spend_the_consent_bucket()
    {
        await AuthenticateAsync();
        var burst = new RateLimitingOptions().ConsentWrite.PermitLimit;
        for (var n = 0; n < burst + 5; n++)
            await _client.PostAsync(SeenPath, content: null, Ct);

        for (var n = 0; n < burst / 2; n++)
        {
            await PatchOkAsync("""{"followedCompany":false}""");
            await PutAsync(WatchPath, new { enabled = false });
        }
    }

    private List<RouteEndpoint> Endpoints()
    {
        _ = _factory.CreateClient();
        return _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
    }

    private static IEnumerable<string> Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
}
