using System.Globalization;
using System.Text.Json.Nodes;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Persistence.Migrations;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Persistence;

/// <summary>
/// ADR 0217 (#1665) - the data step of <see cref="ReplaceMailConsentWithOneChoicePerMail"/>
/// (<see cref="ReplaceMailConsentWithOneChoicePerMail.MapSql"/>, the constant the migration runs, never a twin of it) against
/// real Postgres, each test on a database of its own. The invariant: every account gets exactly the mails after that it got
/// before, each with the time it was consented to, and the evidence of the older consent stays.
///
/// <para>
/// <b>The premise of the seeded rows.</b> They are rows written before the migration. Their writer is gone, so the document
/// is taken from the real one: a seeker registered today is written by EF's owned-JSON writer, and that document less the
/// migration's new keys, plus the four it purges, is the older writer's. That today's writer emits none of the four is
/// asserted on the document itself. Every account lists the mails it got before by hand, and the migration's own predicates
/// are held against that list before it runs.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class ReplaceMailConsentWithOneChoicePerMailMigrationTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private const string MailEnabled = "NotificationMailConsentEnabled";
    private const string MailAt = nameof(Preferences.NotificationMailConsentAt);
    private const string MailWithdrawnAt = nameof(Preferences.NotificationMailConsentWithdrawnAt);
    private const string MailCarriedOverAt = nameof(Preferences.NotificationMailConsentCarriedOverAt);
    private const string ReportOffAt = "PeriodicReportMailOffAt";
    private const string TopMatchOffAt = "TopMatchMailOffAt";
    private const string StrongOffAt = "MatchSummaryMailOffAt";
    private const string WatchEnabled = nameof(Preferences.BackgroundMatchNotificationsEnabled);
    private const string WatchWithdrawnAt = nameof(Preferences.NotificationConsentWithdrawnAt);
    private const string CarriedOverAt = nameof(Preferences.MailChoicesCarriedOverAt);

    private static readonly string[] PurgedKeys = [MailEnabled, ReportOffAt, TopMatchOffAt, StrongOffAt];

    private static readonly string[] NewKeys =
    [
        nameof(Preferences.TopMatchMailEnabled), nameof(Preferences.TopMatchMailAt), nameof(Preferences.TopMatchMailWithdrawnAt),
        nameof(Preferences.StrongMatchReportMailEnabled), nameof(Preferences.StrongMatchReportMailAt),
        nameof(Preferences.StrongMatchReportMailWithdrawnAt),
        nameof(Preferences.NotificationConsentGivenWithMail), CarriedOverAt,
    ];

    // The mails that had keys of their own before, as the document names them.
    private static readonly Dictionary<MailChoice, (string Enabled, string At, string WithdrawnAt)> KeptKeys = new()
    {
        [MailChoice.TopMatchInReport] = (nameof(Preferences.TopMatchReportMailEnabled),
            nameof(Preferences.TopMatchReportMailAt), nameof(Preferences.TopMatchReportMailWithdrawnAt)),
        [MailChoice.GoodMatchInReport] = (nameof(Preferences.GoodMatchReportMailEnabled),
            nameof(Preferences.GoodMatchReportMailAt), nameof(Preferences.GoodMatchReportMailWithdrawnAt)),
        [MailChoice.FollowedCompany] = (nameof(Preferences.FollowedCompanyNotificationsEnabled),
            nameof(Preferences.FollowedCompanyNotificationConsentAt),
            nameof(Preferences.FollowedCompanyNotificationConsentWithdrawnAt)),
        [MailChoice.CriterionAds] = (nameof(Preferences.CriterionAdMailConsentEnabled),
            nameof(Preferences.CriterionAdMailConsentAt), nameof(Preferences.CriterionAdMailConsentWithdrawnAt)),
    };

    private static readonly Dictionary<MailChoice, string> PredicatesBefore = new()
    {
        [MailChoice.TopMatch] = ReplaceMailConsentWithOneChoicePerMail.TopMatchBefore,
        [MailChoice.TopMatchInReport] = ReplaceMailConsentWithOneChoicePerMail.TopInReportBefore,
        [MailChoice.StrongMatchInReport] = ReplaceMailConsentWithOneChoicePerMail.StrongBefore,
        [MailChoice.GoodMatchInReport] = ReplaceMailConsentWithOneChoicePerMail.GoodBefore,
        [MailChoice.FollowedCompany] = ReplaceMailConsentWithOneChoicePerMail.FollowedBefore,
        [MailChoice.CriterionAds] = ReplaceMailConsentWithOneChoicePerMail.CriterionBefore,
    };

    private static readonly Dictionary<MailChoice, NotificationMailGate> Gates = new()
    {
        [MailChoice.TopMatch] = NotificationMail.TopMatch,
        [MailChoice.TopMatchInReport] = NotificationMail.TopMatchReport,
        [MailChoice.StrongMatchInReport] = NotificationMail.StrongMatchReport,
        [MailChoice.GoodMatchInReport] = NotificationMail.GoodMatchReport,
        [MailChoice.FollowedCompany] = NotificationMail.FollowedCompany,
        [MailChoice.CriterionAds] = NotificationMail.CriterionAds,
    };

    private static readonly MailChoice[] Every = Enum.GetValues<MailChoice>();

    private const string WatchStamp = "2026-09-01T08:00:00+00:00";
    // Seven fractional digits, one more than today's writer keeps. A copy that went through a timestamp type would lose the
    // last one, so it shows that the JSON value itself is copied, whatever precision a row holds.
    private const string FractionalMailStamp = "2026-12-16T09:15:30.1234567+00:00";
    private const string OwnStamp = "2026-12-27T08:00:00+00:00";
    private const string OffStamp = "2026-12-30T08:00:00+00:00";

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero) };
    private string _connectionString = string.Empty;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync(Ct);

    public async ValueTask DisposeAsync() => await postgres.DropDatabaseAsync(_connectionString);

    private AppDbContext NewDb() => new(
        new DbContextOptionsBuilder<AppDbContext>(MigrationsOptionsFactory.BuildAppOptions(_connectionString))
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options);

    // ---------- the seeded accounts ----------

    /// <summary>
    /// <paramref name="On"/> is the mails the account got before. <paramref name="Standing"/> is the choices with keys of
    /// their own that were on, whether or not their mail went.
    /// </summary>
    private sealed record Account(
        string Label, JsonObject Doc, MailChoice[] On, MailChoice[] Standing, bool HadTheMailConsent, bool SoftDeleted = false);

    private async Task<JsonObject> OlderWritersDocumentAsync()
    {
        var probe = Guid.NewGuid();
        await InsertAsync(probe, softDeleted: false);
        var written = (await DocumentsAsync())[probe];
        await ExecuteAsync("DELETE FROM job_seekers WHERE user_id = @id", probe);

        // Today's writer emits every key it knows, an unset stamp as a JSON null, and none of the purged ones.
        written.Select(pair => pair.Key).ShouldBe(
            typeof(Preferences).GetConstructors().Single().GetParameters().Select(parameter => parameter.Name!),
            ignoreOrder: true);
        written.Select(pair => pair.Key).Intersect(PurgedKeys).ShouldBeEmpty();
        written.ContainsKey(MailAt).ShouldBeTrue();
        written[MailAt].ShouldBeNull("an unset stamp is a JSON null");

        foreach (var key in NewKeys)
            written.Remove(key).ShouldBeTrue($"{key} is one of today's keys");
        written[MailEnabled] = false;
        foreach (var pause in new[] { ReportOffAt, TopMatchOffAt, StrongOffAt })
            written[pause] = null;
        return written;
    }

    private static List<Account> BuildAccounts(JsonObject older)
    {
        MailChoice[] own = [.. KeptKeys.Keys];
        MailChoice[] withoutWatch = [MailChoice.FollowedCompany, MailChoice.CriterionAds];

        // The watch and the e-mail consent on, nothing paused, and every mail with a key of its own on.
        JsonObject Open(Action<JsonObject>? change = null)
        {
            var doc = (JsonObject)older.DeepClone();
            doc[WatchEnabled] = true;
            doc[nameof(Preferences.NotificationConsentAt)] = WatchStamp;
            doc[MailEnabled] = true;
            doc[MailAt] = FractionalMailStamp;
            foreach (var (enabled, at, _) in KeptKeys.Values)
            {
                doc[enabled] = true;
                doc[at] = OwnStamp;
            }

            change?.Invoke(doc);
            return doc;
        }

        static void WithoutOwnChoices(JsonObject doc)
        {
            foreach (var (enabled, at, _) in KeptKeys.Values)
            {
                doc[enabled] = false;
                doc[at] = null;
            }
        }

        return
        [
            new("everything-on", Open(), Every, own, HadTheMailConsent: true),
            new("everything-on-soft-deleted", Open(), Every, own, true, SoftDeleted: true),
            new("the-two-mails-without-a-key-of-their-own", Open(WithoutOwnChoices),
                [MailChoice.TopMatch, MailChoice.StrongMatchInReport], [], true),
            // Carried over by the #2413 migration, and not saved since: the keys added after it are missing, and a missing
            // pause was "on".
            new("carried-over-and-written-before-the-choices", Open(doc =>
                {
                    doc[MailAt] = "2026-12-01T10:00:00.654321+00:00";
                    doc[MailCarriedOverAt] = "2026-12-15T10:00:00.123456+00:00";
                    foreach (var key in new[]
                             {
                                 nameof(Preferences.TopMatchReportMailEnabled), nameof(Preferences.TopMatchReportMailAt),
                                 nameof(Preferences.TopMatchReportMailWithdrawnAt), nameof(Preferences.GoodMatchReportMailEnabled),
                                 nameof(Preferences.GoodMatchReportMailAt), nameof(Preferences.GoodMatchReportMailWithdrawnAt),
                                 nameof(Preferences.CriterionAdMailConsentEnabled), nameof(Preferences.CriterionAdMailConsentAt),
                                 nameof(Preferences.CriterionAdMailConsentWithdrawnAt), ReportOffAt, TopMatchOffAt, StrongOffAt,
                             })
                        doc.Remove(key);
                }),
                [MailChoice.TopMatch, MailChoice.StrongMatchInReport, MailChoice.FollowedCompany],
                [MailChoice.FollowedCompany], true),
            // Each gate that was closed, one at a time.
            new("mail-consent-never-given", Open(doc => { doc[MailEnabled] = false; doc[MailAt] = null; }), [], own, false),
            new("mail-consent-withdrawn", Open(doc => { doc[MailEnabled] = false; doc[MailWithdrawnAt] = OffStamp; }), [], own, false),
            new("mail-consent-flag-on-with-a-withdrawal", Open(doc => doc[MailWithdrawnAt] = OffStamp), [], own, false),
            new("mail-consent-keys-never-written", Open(doc =>
                {
                    foreach (var key in new[] { MailEnabled, MailAt, MailWithdrawnAt, MailCarriedOverAt })
                        doc.Remove(key);
                }),
                [], own, false),
            new("watch-withdrawn", Open(doc => { doc[WatchEnabled] = false; doc[WatchWithdrawnAt] = OffStamp; }),
                withoutWatch, own, true),
            new("watch-never-given", Open(doc =>
                {
                    doc[WatchEnabled] = false;
                    doc[nameof(Preferences.NotificationConsentAt)] = null;
                }),
                withoutWatch, own, true),
            new("watch-flag-on-with-a-withdrawal", Open(doc => doc[WatchWithdrawnAt] = OffStamp), withoutWatch, own, true),
            new("report-off", Open(doc => doc[ReportOffAt] = OffStamp), [MailChoice.TopMatch], own, true),
            new("toppmatch-mail-paused", Open(doc => doc[TopMatchOffAt] = OffStamp),
                [.. Every.Except([MailChoice.TopMatch])], own, true),
            new("strong-matches-paused", Open(doc => doc[StrongOffAt] = OffStamp),
                [.. Every.Except([MailChoice.StrongMatchInReport])], own, true),
            // A choice that was off already keeps the time it was turned off, behind an open gate and a closed one.
            new("good-off-by-hand", Open(doc => TurnOff(doc, MailChoice.GoodMatchInReport)),
                [.. Every.Except([MailChoice.GoodMatchInReport])], [.. own.Except([MailChoice.GoodMatchInReport])], true),
            new("good-off-by-hand-and-then-the-report", Open(doc =>
                {
                    TurnOff(doc, MailChoice.GoodMatchInReport);
                    doc[ReportOffAt] = OffStamp;
                }),
                [MailChoice.TopMatch], [.. own.Except([MailChoice.GoodMatchInReport])], true),
            // Keys this migration does not know of must come through as they are.
            new("other-controls-moved", Open(doc =>
                {
                    doc["Language"] = "en";
                    doc["DigestCadence"] = 0;
                    doc[nameof(Preferences.NotificationFeedOffAt)] = OffStamp;
                    doc[nameof(Preferences.JuniorQuickLinkOffAt)] = OffStamp;
                    doc[nameof(Preferences.NotificationConsentLastWithdrawnAt)] = WatchStamp;
                }),
                Every, own, true),
            new("never-touched", (JsonObject)older.DeepClone(), [], [], false),
        ];

        static void TurnOff(JsonObject doc, MailChoice mail)
        {
            doc[KeptKeys[mail].Enabled] = false;
            doc[KeptKeys[mail].WithdrawnAt] = "2026-12-28T08:00:00+00:00";
        }
    }

    private async Task<(List<Account> Accounts, Dictionary<string, Guid> Users)> ArrangeAsync()
    {
        var accounts = BuildAccounts(await OlderWritersDocumentAsync());
        var users = accounts.ToDictionary(account => account.Label, _ => Guid.NewGuid());
        foreach (var account in accounts)
            await SeedAsync(users[account.Label], account.Doc, account.SoftDeleted);
        return (accounts, users);
    }

    private async Task SeedAsync(Guid userId, JsonObject doc, bool softDeleted = false)
    {
        await InsertAsync(userId, softDeleted);
        await ExecuteAsync(
            "UPDATE job_seekers SET preferences = @json::jsonb WHERE user_id = @id", userId, ("json", doc.ToJsonString()));
    }

    private async Task InsertAsync(Guid userId, bool softDeleted)
    {
        await using var db = NewDb();
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
        if (softDeleted)
            seeker.SoftDelete(_clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
    }

    // ---------- the tests ----------

    [Fact]
    public void Up_IsTheDataStepAndNothingElse_AndDownDoesNothing()
    {
        var migration = new ReplaceMailConsentWithOneChoicePerMail();

        migration.UpOperations.ShouldHaveSingleItem().ShouldBeOfType<SqlOperation>()
            .Sql.ShouldBe(ReplaceMailConsentWithOneChoicePerMail.MapSql, "no DDL, one data step");
        migration.DownOperations.ShouldBeEmpty();
    }

    // The whole document of every account: the two new mails, the four kept ones, the mark, the history, the purged keys and
    // every key the migration has no business with.
    [Fact]
    public async Task MapSql_WritesExactlyTheExpectedDocument_OnEveryAccount_AndNoOtherColumn()
    {
        var (accounts, users) = await ArrangeAsync();
        var columnsBefore = await OtherColumnsAsync();

        await RunAsync();

        var after = await DocumentsAsync();
        var stamp = after[users["everything-on"]][CarriedOverAt]!.GetValue<string>();
        stamp.ShouldEndWith("+00:00");
        (DateTimeOffset.Parse(stamp, CultureInfo.InvariantCulture) - await DatabaseNowAsync())
            .Duration().ShouldBeLessThan(TimeSpan.FromMinutes(5), "the migration's own time");
        foreach (var account in accounts)
        {
            var expected = (JsonObject)account.Doc.DeepClone();
            foreach (var key in PurgedKeys)
                expected.Remove(key);
            var mailAt = account.Doc[MailAt]?.GetValue<string>();
            var topMatch = account.On.Contains(MailChoice.TopMatch);
            expected[nameof(Preferences.TopMatchMailEnabled)] = topMatch;
            expected[nameof(Preferences.TopMatchMailAt)] = topMatch ? mailAt : null;
            expected[nameof(Preferences.TopMatchMailWithdrawnAt)] = null;
            var strong = account.On.Contains(MailChoice.StrongMatchInReport);
            expected[nameof(Preferences.StrongMatchReportMailEnabled)] = strong;
            expected[nameof(Preferences.StrongMatchReportMailAt)] = strong ? mailAt : null;
            expected[nameof(Preferences.StrongMatchReportMailWithdrawnAt)] = null;
            expected[nameof(Preferences.NotificationConsentGivenWithMail)] = false;
            expected[CarriedOverAt] = account.HadTheMailConsent ? stamp : null;
            foreach (var ended in account.Standing.Except(account.On))
            {
                expected[KeptKeys[ended].Enabled] = false;
                expected[KeptKeys[ended].WithdrawnAt] = stamp;
            }

            var actual = after[users[account.Label]];
            JsonNode.DeepEquals(actual, expected).ShouldBeTrue($"{account.Label}: {actual} is not {expected}");
        }

        (await OtherColumnsAsync()).ShouldBe(columnsBefore, ignoreOrder: true);
    }

    // Read as the app reads it: the copied time is the same instant to the tick, and each mail that is on has one.
    [Fact]
    public async Task MapSql_TheTwoNewMails_HaveTheTimeOfTheMailConsentToTheTick_AndTheModelReadsTheStamps()
    {
        var (accounts, users) = await ArrangeAsync();

        await RunAsync();

        (DateTimeOffset.Parse(FractionalMailStamp, CultureInfo.InvariantCulture).Ticks % TimeSpan.TicksPerMicrosecond)
            .ShouldNotBe(0, "the premise: finer than Postgres keeps");
        foreach (var account in accounts)
        {
            var prefs = (await ReadAsync(users[account.Label])).Preferences;
            DateTimeOffset? consentedAt = account.On.Length == 0 ? null
                : DateTimeOffset.Parse(account.Doc[MailAt]!.GetValue<string>(), CultureInfo.InvariantCulture);
            foreach (var mail in new[] { MailChoice.TopMatch, MailChoice.StrongMatchInReport })
                prefs.Mail(mail).ShouldBe(account.On.Contains(mail) ? (true, consentedAt, null) : (false, null, null), account.Label);
            foreach (var mail in account.On)
                prefs.Mail(mail).At.ShouldNotBeNull(account.Label);
            (prefs.MailChoicesCarriedOverAt is not null).ShouldBe(account.HadTheMailConsent, account.Label);
            prefs.MailChoicesCarriedOverAt?.Offset.ShouldBe(TimeSpan.Zero);
        }
    }

    // The invariant itself, mail by mail: what was mailed before, by the migration's own predicates over the older document,
    // is what the senders' gates admit after. A gate reads through the query filter, so a deleted account is in none.
    [Fact]
    public async Task MapSql_TheRecipientsOfEachMail_AreTheSameBeforeAndAfter()
    {
        var (accounts, users) = await ArrangeAsync();
        foreach (var (mail, predicate) in PredicatesBefore)
            (await UsersWhereAsync(predicate)).ShouldBe(Labelled(mail, accounts), ignoreOrder: true, $"{mail} before");

        await RunAsync();

        await using var db = NewDb();
        foreach (var (mail, gate) in Gates)
        {
            var expected = Labelled(mail, accounts.Where(account => !account.SoftDeleted));
            expected.Count.ShouldBeGreaterThan(0, "the premise: the seed has a recipient of each mail");
            (await gate.Apply(db.JobSeekers.AsNoTracking()).Select(js => js.UserId).ToListAsync(Ct))
                .ShouldBe(expected, ignoreOrder: true, $"{mail} after");
        }

        List<Guid> Labelled(MailChoice mail, IEnumerable<Account> among) =>
            [.. among.Where(account => account.On.Contains(mail)).Select(account => users[account.Label])];
    }

    [Fact]
    public async Task MapSql_LogsItsTotals_AndASecondRunMapsNobodyAndChangesNothing()
    {
        var (accounts, _) = await ArrangeAsync();
        int On(MailChoice mail) => accounts.Count(account => account.On.Contains(mail));
        var ended = accounts.Sum(account => account.Standing.Except(account.On).Count());
        ended.ShouldBeGreaterThan(0, "the premise: the seed has choices behind closed gates");

        (await RunAsync()).ShouldHaveSingleItem().ShouldBe(
            "#1665 ReplaceMailConsentWithOneChoicePerMail: "
            + $"{accounts.Count} account(s) mapped, {accounts.Count(account => account.HadTheMailConsent)} had the e-mail consent, "
            + $"{ended} choice(s) behind a closed gate ended, 0 differ. On before and after: "
            + $"top match {On(MailChoice.TopMatch)}, in the report: top {On(MailChoice.TopMatchInReport)}, "
            + $"strong {On(MailChoice.StrongMatchInReport)}, good {On(MailChoice.GoodMatchInReport)}, "
            + $"followed companies {On(MailChoice.FollowedCompany)}, Branschbevakningar {On(MailChoice.CriterionAds)}.");

        var afterOnce = await DocumentsAsync();
        (await RunAsync()).ShouldHaveSingleItem().ShouldBe(
            "#1665 ReplaceMailConsentWithOneChoicePerMail: 0 account(s) mapped, 0 had the e-mail consent, "
            + "0 choice(s) behind a closed gate ended, 0 differ. On before and after: top match 0, in the report: top 0, "
            + "strong 0, good 0, followed companies 0, Branschbevakningar 0.");
        var afterTwice = await DocumentsAsync();
        afterTwice.Count.ShouldBe(accounts.Count);
        afterTwice.ShouldAllBe(row => JsonNode.DeepEquals(row.Value, afterOnce[row.Key]));
    }

    // A mail without its time has no lower bound and no evidence (Art. 7(1)), so one such account stops the release, and the
    // account beside it, which could have been mapped, is left as it was too.
    [Theory]
    [InlineData(MailAt)]
    [InlineData(nameof(Preferences.TopMatchReportMailAt))]
    [InlineData(nameof(Preferences.GoodMatchReportMailAt))]
    [InlineData(nameof(Preferences.FollowedCompanyNotificationConsentAt))]
    [InlineData(nameof(Preferences.CriterionAdMailConsentAt))]
    public async Task MapSql_AnAccountThatWouldGetAMailWithoutItsTime_FailsTheWholeStatementAndChangesNothing(string missing)
    {
        var whole = BuildAccounts(await OlderWritersDocumentAsync()).Single(account => account.Label == "everything-on");
        var lacking = (JsonObject)whole.Doc.DeepClone();
        lacking[missing] = null;
        await SeedAsync(Guid.NewGuid(), whole.Doc);
        await SeedAsync(Guid.NewGuid(), lacking);
        var before = await DocumentsAsync();

        var failure = await Should.ThrowAsync<PostgresException>(RunAsync);

        failure.MessageText.ShouldContain("1 account(s) would get or lose a mail, or have one on without its time");
        var after = await DocumentsAsync();
        after.Count.ShouldBe(2);
        after.ShouldAllBe(row => JsonNode.DeepEquals(row.Value, before[row.Key]));
    }

    // The evidence for the mails sent under the older consent, and the mark, are the migrations' alone: no act through the
    // aggregate moves them, the watch's included.
    [Fact]
    public async Task AfterTheMigration_NoActOnAMailOrTheWatch_MovesTheHistory()
    {
        var (_, users) = await ArrangeAsync();
        var userId = users["carried-over-and-written-before-the-choices"];
        await RunAsync();
        var mapped = History((await ReadAsync(userId)).Preferences);
        mapped.At.ShouldNotBeNull();
        mapped.CarriedOverAt.ShouldNotBeNull();
        mapped.ChoicesCarriedOverAt.ShouldNotBeNull();

        foreach (var act in new Action<JobSeeker>[]
                 {
                     seeker => seeker.TurnMailOff(Every, _clock),
                     seeker => seeker.TurnMailOn(Every, grantsWatch: false, _clock).IsSuccess.ShouldBeTrue(),
                     seeker => seeker.UpdateNotificationConsent(enabled: false, _clock),
                     seeker => seeker.TurnMailOn([MailChoice.TopMatch], grantsWatch: true, _clock).IsSuccess.ShouldBeTrue(),
                 })
        {
            _clock.UtcNow = _clock.UtcNow.AddHours(1);
            await using (var db = NewDb())
            {
                act(await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct));
                await db.SaveChangesAsync(Ct);
            }

            History((await ReadAsync(userId)).Preferences).ShouldBe(mapped);
        }
    }

    private static (DateTimeOffset? At, DateTimeOffset? WithdrawnAt, DateTimeOffset? CarriedOverAt,
        DateTimeOffset? ChoicesCarriedOverAt) History(Preferences prefs) =>
        (prefs.NotificationMailConsentAt, prefs.NotificationMailConsentWithdrawnAt,
            prefs.NotificationMailConsentCarriedOverAt, prefs.MailChoicesCarriedOverAt);

    // ---------- running and reading ----------

    /// <summary>Runs the statement and returns what it writes to the server's log, which this session also asks for.</summary>
    private async Task<List<string>> RunAsync()
    {
        List<string> logged = [];
        await using var conn = new NpgsqlConnection(_connectionString);
        conn.Notice += (_, args) =>
        {
            if (args.Notice.MessageText.Contains("#1665", StringComparison.Ordinal))
                logged.Add(args.Notice.MessageText);
        };
        await conn.OpenAsync(Ct);
        await using (var ask = new NpgsqlCommand("SET client_min_messages = log", conn))
            await ask.ExecuteNonQueryAsync(Ct);
        await using (var run = new NpgsqlCommand(ReplaceMailConsentWithOneChoicePerMail.MapSql, conn))
            await run.ExecuteNonQueryAsync(Ct);
        return logged;
    }

    // Soft-deleted rows too: the gates are what the query filter is for.
    private async Task<JobSeeker> ReadAsync(Guid userId)
    {
        await using var db = NewDb();
        return await db.JobSeekers.IgnoreQueryFilters().AsNoTracking().SingleAsync(js => js.UserId == userId, Ct);
    }

    private async Task<Dictionary<Guid, JsonObject>> DocumentsAsync() =>
        (await QueryAsync("SELECT user_id, preferences::text FROM job_seekers"))
        .ToDictionary(row => row.UserId, row => JsonNode.Parse(row.Value)!.AsObject());

    private Task<List<(Guid UserId, string Value)>> OtherColumnsAsync() =>
        QueryAsync("SELECT user_id, (to_jsonb(job_seekers) - 'preferences')::text FROM job_seekers");

    private async Task<List<Guid>> UsersWhereAsync(string predicate) =>
        [.. (await QueryAsync($"SELECT user_id, '' FROM job_seekers WHERE {predicate}")).Select(row => row.UserId)];

    private async Task<List<(Guid UserId, string Value)>> QueryAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, conn);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<(Guid, string)>();
        while (await reader.ReadAsync(Ct))
            rows.Add((reader.GetGuid(0), reader.GetString(1)));
        return rows;
    }

    private async Task ExecuteAsync(string sql, Guid userId, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, conn);
        command.Parameters.AddWithValue("id", userId);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
    }

    private async Task<DateTimeOffset> DatabaseNowAsync()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT now()", conn);
        return new DateTimeOffset((DateTime)(await command.ExecuteScalarAsync(Ct))!);
    }
}
