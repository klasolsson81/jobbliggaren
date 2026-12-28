using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.JobSeekers.Queries.GetMyProfile;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Persistence;

// ADR 0080 Vag 4 PR-1 — the GDPR-critical back-compat proof for the new consent fields on
// the `Preferences` value object (job_seekers.preferences jsonb, mapped via EF
// OwnsOne(...).ToJson()). dotnet-architect Major: the "additive jsonb, missing keys ->
// safe defaults (consent OFF)" claim must be PROVEN, not asserted — and EF owned-JSON does
// NOT share the tolerant custom-converter contract that MatchPreferences uses. consent OFF
// is "non-negotiable" (ADR 0080 Beslut 5), so a legacy `preferences` row written BEFORE
// ADR 0080 (lacking the new keys) MUST deserialize to BackgroundMatchNotificationsEnabled
// == false (and consent timestamps null), never a crash and never an accidental opt-IN.
[Collection("Api")]
public sealed class PreferencesConsentBackcompatTests(ApiFactory factory)
    : MalformedJsonbSeedTestBase(factory)
{
    protected override IReadOnlyList<string> TablesToClear => ["job_seekers"];

    private async Task<JobSeeker> SeedSeekerAsync(CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(clock), clock).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);
        return seeker;
    }

    private async Task SetRawPreferencesAsync(Guid jobSeekerId, string json, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE job_seekers SET preferences = @json::jsonb WHERE id = @id";
        cmd.Parameters.AddWithValue("json", json);
        cmd.Parameters.AddWithValue("id", jobSeekerId);
        await cmd.ExecuteNonQueryAsync(ct);
        await conn.CloseAsync();
    }

    private async Task<Preferences> ReloadPreferencesAsync(JobSeekerId id, CancellationToken ct) =>
        (await ReloadSeekerAsync(id, ct)).Preferences;

    private async Task<JobSeeker> ReloadSeekerAsync(JobSeekerId id, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.JobSeekers.SingleAsync(js => js.Id == id, ct);
    }

    private async Task<List<string>> StoredKeysAsync(Guid jobSeekerId, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database.SqlQuery<string>(
                $"""SELECT jsonb_object_keys(preferences) AS "Value" FROM job_seekers WHERE id = {jobSeekerId}""")
            .ToListAsync(ct);
    }

    // #2413 added the e-mail consent's four keys and retired NotificationMailOffAt, so every writer before it emitted the
    // retired key and none of the four.
    private static readonly string[] MailConsentKeys =
    [
        nameof(Preferences.NotificationMailConsentEnabled),
        nameof(Preferences.NotificationMailConsentAt),
        nameof(Preferences.NotificationMailConsentWithdrawnAt),
        nameof(Preferences.NotificationMailConsentCarriedOverAt),
    ];

    // #1665 added the Branschbevakning mail consent's three keys, so no writer before it emitted them.
    private static readonly string[] CriterionAdMailConsentKeys =
    [
        nameof(Preferences.CriterionAdMailConsentEnabled),
        nameof(Preferences.CriterionAdMailConsentAt),
        nameof(Preferences.CriterionAdMailConsentWithdrawnAt),
    ];

    // #1665 added the three keys of the Good matches in the report, so no writer before it emitted them.
    // The keys migration AddGoodMatchReportMail added: the choice of Good matches, and the pause of the whole report.
    private static readonly string[] GoodMatchReportMailKeys =
    [
        nameof(Preferences.PeriodicReportMailOffAt),
        nameof(Preferences.GoodMatchReportMailEnabled),
        nameof(Preferences.GoodMatchReportMailAt),
        nameof(Preferences.GoodMatchReportMailWithdrawnAt),
    ];

    private static readonly string[] TopMatchReportMailKeys =
    [
        nameof(Preferences.TopMatchReportMailEnabled),
        nameof(Preferences.TopMatchReportMailAt),
        nameof(Preferences.TopMatchReportMailWithdrawnAt),
    ];

    private const string RetiredMailPauseKey = "NotificationMailOffAt";

    private static readonly string[] RetiredKeys = ["EmailNotifications", "WeeklySummary", RetiredMailPauseKey];

    // The keys a writer from before #2413 emitted: the current writer's, less the e-mail consent's, less the kept
    // withdrawal (#2138), less the Branschbevakning mail consent's and
    // the two choices of matches in the report (#1665) and less those added after that writer, plus the retired pause key.
    private static IEnumerable<string> KeysOfAWriterBefore2413(params string[] addedSince) =>
        typeof(Preferences).GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.Name!)
            .Where(name => !MailConsentKeys.Contains(name) && !CriterionAdMailConsentKeys.Contains(name)
                && !GoodMatchReportMailKeys.Contains(name) && !TopMatchReportMailKeys.Contains(name)
                && !addedSince.Contains(name)
                && name != nameof(Preferences.NotificationConsentLastWithdrawnAt))
            .Append(RetiredMailPauseKey);

    [Fact]
    public async Task LegacyRow_WithoutConsentKeys_DeserializesToConsentOff()
    {
        // A `preferences` row written BEFORE ADR 0080: only the three original keys exist,
        // none of the Vag 4 consent keys. The GDPR-critical invariant is that this reads as
        // consent OFF (opt-in default), never an accidental opt-IN and never a crash.
        //
        // TD-115: the EmailNotifications/WeeklySummary keys are now UNMAPPED (the flags were
        // retired) — EF OwnsOne(...).ToJson() ignores them on read, so this legacy row still
        // deserializes cleanly (the unmapped-key tolerance the no-migration retire relies on).
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);

        var legacyJson = """
            {"Language":"sv","EmailNotifications":true,"WeeklySummary":false}
            """;
        await SetRawPreferencesAsync(seeker.Id.Value, legacyJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        prefs.NotificationConsentAt.ShouldBeNull();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
        // The surviving field is unchanged (no regression).
        prefs.Language.ShouldBe("sv");
    }

    [Fact]
    public async Task PreTd115Row_WithRetiredFlagKeysAndConsent_DeserializesCleanly()
    {
        // TD-115 retire back-compat proof (the CTO-mandated, GDPR-grade evidence): a row
        // written BETWEEN ADR 0080 and TD-115 carries BOTH the now-retired
        // EmailNotifications/WeeklySummary keys AND a live Vag 4 consent. After the retire,
        // the unmapped legacy keys must be silently ignored (no crash) while every surviving
        // field — crucially the opt-IN consent + its Art. 7 timestamp — round-trips intact.
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);

        var preTd115Json = """
            {"Language":"en","EmailNotifications":true,"WeeklySummary":true,"BackgroundMatchNotificationsEnabled":true,"DigestCadence":0,"NotificationConsentAt":"2026-06-24T03:20:00+00:00","NotificationConsentWithdrawnAt":null}
            """;
        await SetRawPreferencesAsync(seeker.Id.Value, preTd115Json, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.Language.ShouldBe("en");
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.DigestCadence.ShouldBe(DigestCadence.Daily);
        prefs.NotificationConsentAt.ShouldNotBeNull();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public async Task BareEmptyObject_DeserializesToAllSafeDefaults_ConsentOff()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        await SetRawPreferencesAsync(seeker.Id.Value, "{}", ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        prefs.NotificationConsentAt.ShouldBeNull();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
    }

    // ADR 0164 (#2107) — the actor is every row written before migration AddNotificationMailPauses: its
    // writer's Preferences had no pause keys, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). Both mail-type stamps must read as null, which is
    // "on", and the consents beside them must survive.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddNotificationMailPauses_ReadsEveryMailSwitchOn()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        string[] pauseKeys = [nameof(Preferences.TopMatchMailOffAt), nameof(Preferences.MatchSummaryMailOffAt)];
        pauseKeys.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforePausesJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-09-02T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null}
            """;
        await SetRawPreferencesAsync(seeker.Id.Value, beforePausesJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.TopMatchMailOffAt.ShouldBeNull();
        prefs.MatchSummaryMailOffAt.ShouldBeNull();
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        prefs.DigestCadence.ShouldBe(DigestCadence.Weekly);
    }

    // ADR 0162 (#2130) - the actor is every row written before migration AddNotificationFeedReadState: its writer's
    // Preferences had no bell keys, which the current writer emits (CurrentWriter_EmitsEveryPreferencesParameterAsAKey).
    // Both stamps must read as null, which is "on", so the bell does not go quiet for every existing user, and the
    // consents and the mail pauses beside them must survive.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddNotificationFeedReadState_ReadsBothBellSwitchesOn()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        string[] bellKeys =
        [
            nameof(Preferences.NotificationFeedMatchesOffAt),
            nameof(Preferences.NotificationFeedFollowedAdsOffAt),
        ];
        bellKeys.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforeTheBellJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-09-02T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null,"NotificationMailOffAt":"2026-10-11T08:00:00+00:00","TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null}
            """;
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheBellJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.NotificationFeedMatchesOffAt.ShouldBeNull();
        prefs.NotificationFeedFollowedAdsOffAt.ShouldBeNull();
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentEnabled.ShouldBeFalse("the retired pause key is no e-mail consent");
    }

    // ADR 0188 (#2265) - the actor is every row written before migration AddRecentJobSearchQuickLinkSlot: its writer's
    // Preferences had every key but the junior link's stamp, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). The stamp must read as null, which shows the link, and every
    // stamp and consent beside it must survive.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddRecentJobSearchQuickLinkSlot_ShowsTheJuniorLink_AndKeepsEveryOtherStamp()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        (await StoredKeysAsync(seeker.Id.Value, ct)).ShouldContain(nameof(Preferences.JuniorQuickLinkOffAt));

        var beforeTheQuickLinksJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-09-02T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null,"NotificationMailOffAt":"2026-10-11T08:00:00+00:00","TopMatchMailOffAt":null,"MatchSummaryMailOffAt":"2026-10-12T08:00:00+00:00","NotificationFeedMatchesOffAt":"2026-11-01T08:00:00+00:00","NotificationFeedFollowedAdsOffAt":null}
            """;
        // The document is that writer's shape: the stamps added since are the junior link's, the third bell switch's
        // (#1663 PR 3, whose migration follows this one) and the bell's own and its grade floor's (#2402).
        using var written = JsonDocument.Parse(beforeTheQuickLinksJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            KeysOfAWriterBefore2413(
                nameof(Preferences.JuniorQuickLinkOffAt),
                nameof(Preferences.NotificationFeedCriterionAdsOffAt),
                nameof(Preferences.NotificationFeedOffAt),
                nameof(Preferences.NotificationFeedNonTopMatchesOffAt)),
            ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheQuickLinksJson, ct);

        var reloaded = await ReloadSeekerAsync(seeker.Id, ct);
        var prefs = reloaded.Preferences;

        prefs.JuniorQuickLinkOffAt.ShouldBeNull();
        JobSeekerProfileDto.FromDomain(reloaded).JuniorQuickLinkEnabled.ShouldBeTrue();
        prefs.TopMatchMailOffAt.ShouldBeNull();
        prefs.MatchSummaryMailOffAt.ShouldBe(new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero));
        prefs.NotificationFeedMatchesOffAt.ShouldBe(new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero));
        prefs.NotificationFeedFollowedAdsOffAt.ShouldBeNull();
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.NotificationConsentAt.ShouldBe(new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero));
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        prefs.FollowedCompanyNotificationConsentAt.ShouldBe(new DateTimeOffset(2026, 9, 2, 8, 0, 0, TimeSpan.Zero));
        prefs.DigestCadence.ShouldBe(DigestCadence.Weekly);
    }

    // ADR 0175 D8 (#1663 PR 3) - the actor is every row written before migration AddNotificationFeedCriterionAdsSwitch, which
    // follows AddRecentJobSearchQuickLinkSlot: its writer's Preferences had every key but the third bell switch's stamp,
    // which the current writer emits (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). The stamp must read as null,
    // which is "on", so Branschbevakning notifications reach the bell from the start for every existing user (DPIA 560
    // §D9, ruling (2)), and the switches beside it keep their values.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddNotificationFeedCriterionAdsSwitch_ReadsTheThirdBellSwitchOn()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        (await StoredKeysAsync(seeker.Id.Value, ct)).ShouldContain(nameof(Preferences.NotificationFeedCriterionAdsOffAt));

        var beforeTheThirdSwitchJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":false,"FollowedCompanyNotificationConsentAt":null,"FollowedCompanyNotificationConsentWithdrawnAt":null,"NotificationMailOffAt":null,"TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null,"NotificationFeedMatchesOffAt":"2026-11-01T08:00:00+00:00","NotificationFeedFollowedAdsOffAt":null,"JuniorQuickLinkOffAt":null}
            """;
        // The document is that writer's shape: the stamps added since are the third bell switch's and the two #2402 added.
        using var written = JsonDocument.Parse(beforeTheThirdSwitchJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            KeysOfAWriterBefore2413(
                nameof(Preferences.NotificationFeedCriterionAdsOffAt),
                nameof(Preferences.NotificationFeedOffAt),
                nameof(Preferences.NotificationFeedNonTopMatchesOffAt)),
            ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheThirdSwitchJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.NotificationFeedCriterionAdsOffAt.ShouldBeNull();
        prefs.NotificationFeedMatchesOffAt.ShouldNotBeNull();
        prefs.NotificationFeedFollowedAdsOffAt.ShouldBeNull();
        prefs.JuniorQuickLinkOffAt.ShouldBeNull();
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
    }

    // #2402 - the actor is every row written before migration AddNotificationFeedMasterAndFloorSwitches: its writer's
    // Preferences had every key but the bell's own switch and its grade floor, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). Both must read as null, which is "on", in memory AND in SQL,
    // where a missing jsonb key is what the gates and the match source's floor compare: the bell stays on and Good and
    // Strong matches keep reaching it for every existing user, and the switches beside them keep their values.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddNotificationFeedMasterAndFloorSwitches_ReadsTheBellAndTheFloorOn()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        string[] newKeys = [nameof(Preferences.NotificationFeedOffAt), nameof(Preferences.NotificationFeedNonTopMatchesOffAt)];
        newKeys.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforeTheMasterJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":false,"FollowedCompanyNotificationConsentAt":null,"FollowedCompanyNotificationConsentWithdrawnAt":null,"NotificationMailOffAt":null,"TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null,"NotificationFeedMatchesOffAt":null,"NotificationFeedFollowedAdsOffAt":"2026-11-02T08:00:00+00:00","JuniorQuickLinkOffAt":null,"NotificationFeedCriterionAdsOffAt":null}
            """;
        // The document is that writer's shape: the stamps added since are the two #2402 added.
        using var written = JsonDocument.Parse(beforeTheMasterJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(KeysOfAWriterBefore2413(newKeys), ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheMasterJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.NotificationFeedOffAt.ShouldBeNull();
        prefs.NotificationFeedNonTopMatchesOffAt.ShouldBeNull();
        prefs.NotificationFeedFollowedAdsOffAt.ShouldBe(new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero));
        prefs.NotificationFeedMatchesOffAt.ShouldBeNull();
        prefs.NotificationFeedCriterionAdsOffAt.ShouldBeNull();
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();

        // In SQL: the gates read a missing key as on, and so does the floor's own comparison.
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mine = db.JobSeekers.Where(js => js.Id == seeker.Id);
        (await NotificationFeedGate.Matches.Apply(mine).AnyAsync(ct)).ShouldBeTrue();
        (await NotificationFeedGate.CriterionAds.Apply(mine).AnyAsync(ct)).ShouldBeTrue();
        (await NotificationFeedGate.FollowedAds.Apply(mine).AnyAsync(ct)).ShouldBeFalse("its own switch is off in the row");
        (await mine.AnyAsync(js => js.Preferences.NotificationFeedNonTopMatchesOffAt == null, ct)).ShouldBeTrue();
        (await mine.AnyAsync(js => js.Preferences.NotificationFeedOffAt == null, ct)).ShouldBeTrue();
    }

    // #2413 (T6) - the actor is every row written before migration AddNotificationMailConsentAndRetireMailPause: its writer's
    // Preferences had none of the e-mail consent's keys, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). Read without that migration's carry-over, such a row holds no
    // e-mail consent, in memory and in the gates' SQL, while both purpose consents and both mail types it holds survive.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddNotificationMailConsentAndRetireMailPause_ReadsNoMailConsent()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        MailConsentKeys.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforeTheMailConsentJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-09-01T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-09-02T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null,"NotificationMailOffAt":null,"TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null,"NotificationFeedMatchesOffAt":null,"NotificationFeedFollowedAdsOffAt":null,"JuniorQuickLinkOffAt":null,"NotificationFeedCriterionAdsOffAt":null,"NotificationFeedOffAt":null,"NotificationFeedNonTopMatchesOffAt":null}
            """;
        using var written = JsonDocument.Parse(beforeTheMailConsentJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(KeysOfAWriterBefore2413(), ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheMailConsentJson, ct);

        await ShouldReadNoMailConsentAsync(seeker.Id, followConsent: true, ct);
    }

    // #1665 (K1) - the actor is every row written before migration AddCriterionAdMailStateAndConsent: its writer's
    // Preferences had none of the Branschbevakning mail consent's keys, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). With every other consent granted, such a row holds no
    // Branschbevakning mail consent, in memory and in the gate's SQL.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddCriterionAdMailStateAndConsent_ReadsNoCriterionAdMailConsent()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        CriterionAdMailConsentKeys.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforeTheConsentJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-12-16T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"NotificationConsentLastWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-12-16T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null,"TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null,"NotificationFeedMatchesOffAt":null,"NotificationFeedFollowedAdsOffAt":null,"JuniorQuickLinkOffAt":null,"NotificationFeedCriterionAdsOffAt":null,"NotificationFeedOffAt":null,"NotificationFeedNonTopMatchesOffAt":null,"NotificationMailConsentEnabled":true,"NotificationMailConsentAt":"2026-12-16T08:00:00+00:00","NotificationMailConsentWithdrawnAt":null,"NotificationMailConsentCarriedOverAt":null}
            """;
        using var written = JsonDocument.Parse(beforeTheConsentJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            typeof(Preferences).GetConstructors().Single().GetParameters()
                .Select(parameter => parameter.Name!)
                .Except(CriterionAdMailConsentKeys).Except(GoodMatchReportMailKeys).Except(TopMatchReportMailKeys),
            ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheConsentJson, ct);

        var reloaded = await ReloadSeekerAsync(seeker.Id, ct);
        reloaded.Preferences.CriterionAdMailConsentEnabled.ShouldBeFalse();
        reloaded.Preferences.CriterionAdMailConsentAt.ShouldBeNull();
        reloaded.Preferences.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
        JobSeekerProfileDto.FromDomain(reloaded).CriterionAdMailConsentEnabled.ShouldBeFalse();
        NotificationMail.CriterionAds.IsSatisfiedBy(reloaded).ShouldBeFalse();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mine = db.JobSeekers.Where(js => js.Id == seeker.Id);
        (await NotificationMail.StrongMatchReport.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the row holds every other consent");
        (await NotificationMail.FollowedCompany.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the row holds every other consent");
        (await NotificationMail.CriterionAds.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
    }

    // #1665 - the actor is every row written before migrations AddGoodMatchReportMail and AddTopMatchReportMail: its writer's Preferences had none of
    // the choices' keys nor the report's pause, which the current writer emits
    // (CurrentWriter_EmitsEveryPreferencesParameterAsAKey). With every consent granted, such a row has not chosen Top or Good
    // matches and its report is on, in memory and in the gates' SQL.
    [Fact]
    public async Task LegacyRow_WrittenBeforeAddGoodMatchReportMail_ReadsTheTopAndGoodMatchesOff_AndTheReportOn()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        GoodMatchReportMailKeys.Concat(TopMatchReportMailKeys).ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));

        var beforeTheChoiceJson = """
            {"Language":"sv","BackgroundMatchNotificationsEnabled":true,"DigestCadence":1,"NotificationConsentAt":"2026-12-16T08:00:00+00:00","NotificationConsentWithdrawnAt":null,"NotificationConsentLastWithdrawnAt":null,"FollowedCompanyNotificationsEnabled":true,"FollowedCompanyNotificationConsentAt":"2026-12-16T08:00:00+00:00","FollowedCompanyNotificationConsentWithdrawnAt":null,"TopMatchMailOffAt":null,"MatchSummaryMailOffAt":null,"NotificationFeedMatchesOffAt":null,"NotificationFeedFollowedAdsOffAt":null,"JuniorQuickLinkOffAt":null,"NotificationFeedCriterionAdsOffAt":null,"NotificationFeedOffAt":null,"NotificationFeedNonTopMatchesOffAt":null,"NotificationMailConsentEnabled":true,"NotificationMailConsentAt":"2026-12-16T08:00:00+00:00","NotificationMailConsentWithdrawnAt":null,"NotificationMailConsentCarriedOverAt":null,"CriterionAdMailConsentEnabled":true,"CriterionAdMailConsentAt":"2026-12-26T09:00:00+00:00","CriterionAdMailConsentWithdrawnAt":null}
            """;
        using var written = JsonDocument.Parse(beforeTheChoiceJson);
        written.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(
            typeof(Preferences).GetConstructors().Single().GetParameters()
                .Select(parameter => parameter.Name!)
                .Except(GoodMatchReportMailKeys).Except(TopMatchReportMailKeys),
            ignoreOrder: true);
        await SetRawPreferencesAsync(seeker.Id.Value, beforeTheChoiceJson, ct);

        var reloaded = await ReloadSeekerAsync(seeker.Id, ct);
        reloaded.Preferences.GoodMatchReportMailEnabled.ShouldBeFalse();
        reloaded.Preferences.GoodMatchReportMailAt.ShouldBeNull();
        reloaded.Preferences.GoodMatchReportMailWithdrawnAt.ShouldBeNull();
        reloaded.Preferences.TopMatchReportMailEnabled.ShouldBeFalse();
        reloaded.Preferences.TopMatchReportMailAt.ShouldBeNull();
        reloaded.Preferences.TopMatchReportMailWithdrawnAt.ShouldBeNull();
        reloaded.Preferences.PeriodicReportMailOffAt.ShouldBeNull();
        JobSeekerProfileDto.FromDomain(reloaded).GoodMatchReportMailEnabled.ShouldBeFalse();
        JobSeekerProfileDto.FromDomain(reloaded).TopMatchReportMailEnabled.ShouldBeFalse();
        JobSeekerProfileDto.FromDomain(reloaded).PeriodicReportMailEnabled.ShouldBeTrue();
        NotificationMail.GoodMatchReport.IsSatisfiedBy(reloaded).ShouldBeFalse();
        NotificationMail.TopMatchReport.IsSatisfiedBy(reloaded).ShouldBeFalse();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mine = db.JobSeekers.Where(js => js.Id == seeker.Id);
        (await NotificationMail.StrongMatchReport.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the row holds every consent");
        (await NotificationMail.FollowedCompany.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the row holds every consent");
        (await NotificationMail.CriterionAds.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the row holds every consent");
        (await NotificationMail.GoodMatchReport.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
        (await NotificationMail.TopMatchReport.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
        (await NotificationMail.TopMatch.Apply(mine).AnyAsync(ct)).ShouldBeTrue("the mails sent right away go on");
    }

    // The gate's own SQL over the jsonb: a grant is admitted, and a withdrawal and a missing e-mail consent are not.
    [Fact]
    public async Task CriterionAdsGate_InSql_AdmitsOnlyWhileBothItsConsentsAreGranted()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);

        async Task<bool> AdmittedAfterAsync(Action<JobSeeker, IDateTimeProvider> act)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mine = db.JobSeekers.Where(js => js.Id == seeker.Id);
            act(await mine.SingleAsync(ct), scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());
            await db.SaveChangesAsync(ct);
            return await NotificationMail.CriterionAds.Apply(mine.AsNoTracking()).AnyAsync(ct);
        }

        (await AdmittedAfterAsync((js, clock) => js.UpdateNotificationMailConsent(true, clock))).ShouldBeFalse();
        (await AdmittedAfterAsync((js, clock) => js.UpdateCriterionAdMailConsent(true, clock))).ShouldBeTrue();
        (await AdmittedAfterAsync((js, clock) => js.UpdateCriterionAdMailConsent(false, clock))).ShouldBeFalse();
        (await AdmittedAfterAsync((js, clock) => js.UpdateCriterionAdMailConsent(true, clock))).ShouldBeTrue();
        (await AdmittedAfterAsync((js, clock) => js.UpdateNotificationMailConsent(false, clock))).ShouldBeFalse();
        (await AdmittedAfterAsync((js, clock) => js.UpdateNotificationMailConsent(true, clock))).ShouldBeFalse();
    }

    // #2413 (T6) - the actor is every row written between ADR 0080 and TD-115 (PreTd115Row_WithRetiredFlagKeysAndConsent_
    // DeserializesCleanly): its "EmailNotifications": true was a preference the retired flag recorded, never a consent to
    // e-mail notices, so it reads as none.
    [Fact]
    public async Task PreTd115Row_WithEmailNotificationsTrue_ReadsNoMailConsent()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);

        await SetRawPreferencesAsync(
            seeker.Id.Value,
            """
            {"Language":"sv","EmailNotifications":true,"WeeklySummary":true,"BackgroundMatchNotificationsEnabled":true,"DigestCadence":0,"NotificationConsentAt":"2026-06-24T03:20:00+00:00","NotificationConsentWithdrawnAt":null}
            """,
            ct);

        await ShouldReadNoMailConsentAsync(seeker.Id, followConsent: false, ct);
    }

    private async Task ShouldReadNoMailConsentAsync(JobSeekerId id, bool followConsent, CancellationToken ct)
    {
        var reloaded = await ReloadSeekerAsync(id, ct);
        var prefs = reloaded.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBeNull();
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        prefs.NotificationMailConsentCarriedOverAt.ShouldBeNull();
        JobSeekerProfileDto.FromDomain(reloaded).NotificationMailConsentEnabled.ShouldBeFalse();
        NotificationConsent.NotificationMail.IsSatisfiedBy(reloaded).ShouldBeFalse();
        NotificationMail.TopMatch.IsSatisfiedBy(reloaded).ShouldBeFalse();
        NotificationMail.StrongMatchReport.IsSatisfiedBy(reloaded).ShouldBeFalse();
        NotificationMail.FollowedCompany.IsSatisfiedBy(reloaded).ShouldBeFalse();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mine = db.JobSeekers.Where(js => js.Id == id);
        (await mine.Where(NotificationConsent.BackgroundMatch.Criteria).AnyAsync(ct))
            .ShouldBeTrue("the match consent the row holds survives, so only the e-mail consent can keep the mail out");
        (await mine.Where(NotificationConsent.FollowedCompany.Criteria).AnyAsync(ct)).ShouldBe(followConsent);
        (await mine.Where(NotificationConsent.NotificationMail.Criteria).AnyAsync(ct)).ShouldBeFalse();
        (await NotificationMail.TopMatch.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
        (await NotificationMail.StrongMatchReport.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
        (await NotificationMail.FollowedCompany.Apply(mine).AnyAsync(ct)).ShouldBeFalse();
    }

    // architect Nice-to-have 2 (#2107): a missing key reads as its type's CLR default, never as the
    // record's parameter default. The actor is a row written before ADR 0080 added DigestCadence, which
    // the current writer emits (CurrentWriter_EmitsEveryPreferencesParameterAsAKey), the shape of
    // LegacyRow_WithoutConsentKeys_DeserializesToConsentOff above.
    [Fact]
    public async Task LegacyRow_WithoutDigestCadenceKey_ReadsDaily_TheClrDefault_NotTheRecordDefaultWeekly()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        (await StoredKeysAsync(seeker.Id.Value, ct)).ShouldContain(nameof(Preferences.DigestCadence));
        new Preferences().DigestCadence.ShouldBe(DigestCadence.Weekly);
        default(DigestCadence).ShouldBe(DigestCadence.Daily);

        await SetRawPreferencesAsync(
            seeker.Id.Value, """{"Language":"sv","EmailNotifications":true,"WeeklySummary":false}""", ct);

        (await ReloadPreferencesAsync(seeker.Id, ct)).DigestCadence.ShouldBe(DigestCadence.Daily);
    }

    [Fact]
    public async Task EnabledConsent_RoundTripsThroughPreferencesJsonb()
    {
        // The forward path: opt-in stamps consent and round-trips through the owned-JSON.
        var ct = TestContext.Current.CancellationToken;
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.SetDigestCadence(DigestCadence.Daily, clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.DigestCadence.ShouldBe(DigestCadence.Daily);
        prefs.NotificationConsentAt.ShouldNotBeNull();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public async Task CurrentWriter_EmitsEveryPreferencesParameterAsAKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);
        var parameterNames = typeof(Preferences).GetConstructors().Single().GetParameters()
            .Select(parameter => parameter.Name!)
            .ToList();

        parameterNames.ShouldBeSubsetOf(await StoredKeysAsync(seeker.Id.Value, ct));
    }

    // The writer side of every retired key's legacy test above: neither the record nor a fresh row carries one.
    [Fact]
    public async Task CurrentWriter_EmitsNoRetiredKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(ct);

        typeof(Preferences).GetConstructors().Single().GetParameters().Select(parameter => parameter.Name!)
            .Intersect(RetiredKeys).ShouldBeEmpty();
        (await StoredKeysAsync(seeker.Id.Value, ct)).Intersect(RetiredKeys).ShouldBeEmpty();
    }
}
