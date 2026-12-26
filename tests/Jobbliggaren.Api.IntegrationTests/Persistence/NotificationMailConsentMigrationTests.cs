using System.Globalization;
using System.Text.Json.Nodes;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Persistence;

/// <summary>
/// #2413 - the data step of <see cref="AddNotificationMailConsentAndRetireMailPause"/>
/// (<see cref="AddNotificationMailConsentAndRetireMailPause.MapSql"/>, the SPOT constant the migration runs, never a
/// twin of it) against real Postgres, each test on a database of its own. The step carries the e-mail consent to the
/// accounts that were mailed before, and purges the retired <c>NotificationMailOffAt</c> key; the invariant it exists to
/// keep is that no account is mailed after that was not mailed before (Art. 5(1)(d)/7), and none that was mailed
/// stops being.
///
/// <para>
/// <b>The premise of the seeded rows.</b> They are "rows written before migration X": raw jsonb, because the only
/// actor that wrote <c>NotificationMailOffAt</c>, <c>JobSeeker.SetNotificationMail</c> (ADR 0164), no longer exists, so
/// no code path in <c>src/</c> can produce a paused master any more. The documents are the retired writer's shape, and
/// that shape is taken from the real writer rather than typed out: a freshly registered seeker is written by
/// <c>Register</c> and EF's owned-JSON writer, its document is read back raw, the four keys of this migration are
/// removed and <c>NotificationMailOffAt</c> is added as the JSON null that the writer gives every unset
/// <c>DateTimeOffset?</c> (asserted below on the document that writer actually produced). The row written before
/// <c>20261011102453_AddNotificationMailPauses</c> is the eight-key document of that time.
/// </para>
///
/// <para>
/// The consent is asserted through the DbContext, as the senders read it. Raw SQL is used only where the claim is about
/// the document itself: a key is absent, a value is the same JSON value, a second run changes no byte.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class NotificationMailConsentMigrationTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private const string Master = "NotificationMailOffAt";

    private const string PauseStamp = "2026-10-11T08:00:00+00:00";
    private const string ConsentStamp = "2026-09-01T08:00:00+00:00";
    // Seven fractional digits: what the owned-JSON writer gives a DateTimeOffset with ticks. A copy that went through a
    // microsecond type would lose the last digit.
    private const string FractionalConsentStamp = "2026-10-12T09:15:30.1234567+00:00";

    private static readonly string[] NewKeys =
    [
        nameof(Preferences.NotificationMailConsentEnabled),
        nameof(Preferences.NotificationMailConsentAt),
        nameof(Preferences.NotificationMailConsentWithdrawnAt),
        nameof(Preferences.NotificationMailConsentCarriedOverAt),
    ];

    private static readonly string[] TouchedKeys = [.. NewKeys, Master];

    private static readonly string TouchedKeysSql = "ARRAY[" + string.Join(",", TouchedKeys.Select(k => $"'{k}'")) + "]::text[]";

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero) };
    private string _connectionString = string.Empty;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync(Ct);

    public async ValueTask DisposeAsync() => await postgres.DropDatabaseAsync(_connectionString);

    private AppDbContext NewDb() => new(
        new DbContextOptionsBuilder<AppDbContext>(MigrationsOptionsFactory.BuildAppOptions(_connectionString))
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options);

    private sealed record Account(string Label, JsonObject Doc, bool SoftDeleted, bool Carried);

    private sealed record Seeded(IReadOnlyList<Account> Accounts, IReadOnlyDictionary<string, Guid> UserIds);

    // ---- the seeded accounts ------------------------------------------------------------------------------------

    // The document the retired writer produced, taken from the current writer's own output (see the class summary).
    private async Task<JsonObject> RetiredWriterDocumentAsync()
    {
        var probe = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
        await using (var db = NewDb())
        {
            db.JobSeekers.Add(probe);
            await db.SaveChangesAsync(Ct);
        }

        var json = (await QueryAsync("SELECT preferences::text FROM job_seekers WHERE user_id = @id",
            [("id", probe.UserId)])).Single();
        await using (var conn = new NpgsqlConnection(_connectionString))
        {
            await conn.OpenAsync(Ct);
            await using var delete = new NpgsqlCommand("DELETE FROM job_seekers WHERE user_id = @id", conn);
            delete.Parameters.AddWithValue("id", probe.UserId);
            await delete.ExecuteNonQueryAsync(Ct);
        }

        var written = JsonNode.Parse(json)!.AsObject();

        // The premises, measured on the document the writer produced: it emits EVERY key, and an unset
        // DateTimeOffset? as a JSON null (key present), never by leaving the key out. The retired Master key had the
        // same type and the same writer, so it was written as `"NotificationMailOffAt": null` on every row.
        var parameters = typeof(Preferences).GetConstructors().Single().GetParameters();
        written.Select(p => p.Key).ShouldBe(parameters.Select(p => p.Name!), ignoreOrder: true);
        foreach (var nullable in parameters.Where(p => Nullable.GetUnderlyingType(p.ParameterType) == typeof(DateTimeOffset)))
        {
            written.ContainsKey(nullable.Name!).ShouldBeTrue($"{nullable.Name} is written as a key");
            written[nullable.Name!].ShouldBeNull($"{nullable.Name} is written as a JSON null");
        }

        foreach (var key in NewKeys)
            written.Remove(key);
        written[Master] = null;
        return written;
    }

    private static JsonObject Doc(JsonObject retiredWriter, Action<JsonObject> tweak)
    {
        var doc = (JsonObject)retiredWriter.DeepClone();
        tweak(doc);
        return doc;
    }

    // The eight keys of a row written before 20261011102453_AddNotificationMailPauses.
    private static JsonObject BeforeThePauses(JsonObject retiredWriter, Action<JsonObject> tweak)
    {
        string[] keys =
        [
            "Language", "BackgroundMatchNotificationsEnabled", "DigestCadence", "NotificationConsentAt",
            "NotificationConsentWithdrawnAt", "FollowedCompanyNotificationsEnabled",
            "FollowedCompanyNotificationConsentAt", "FollowedCompanyNotificationConsentWithdrawnAt",
        ];
        var doc = new JsonObject();
        foreach (var key in keys)
            doc[key] = retiredWriter[key]?.DeepClone();
        tweak(doc);
        return doc;
    }

    // Each unmapped account fails exactly ONE conjunct of the carry predicate, so a predicate that lost a conjunct
    // would carry it.
    private static List<Account> BuildAccounts(JsonObject w) =>
    [
        new("row7-on-master-key-json-null",
            Doc(w, d => { d["BackgroundMatchNotificationsEnabled"] = true; d["NotificationConsentAt"] = ConsentStamp; }),
            SoftDeleted: false, Carried: true),
        new("row7-on-master-paused",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = ConsentStamp;
                d[Master] = PauseStamp;
            }),
            false, false),
        new("row7-and-row8-on-master-paused",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = ConsentStamp;
                d["FollowedCompanyNotificationsEnabled"] = true;
                d["FollowedCompanyNotificationConsentAt"] = ConsentStamp;
                d[Master] = PauseStamp;
            }),
            false, false),
        new("neither-consent", Doc(w, _ => { }), false, false),
        new("row7-withdrawn",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = false;
                d["NotificationConsentAt"] = ConsentStamp;
                d["NotificationConsentWithdrawnAt"] = PauseStamp;
            }),
            false, false),
        new("row7-on-written-before-the-pauses",
            BeforeThePauses(w, d => { d["BackgroundMatchNotificationsEnabled"] = true; d["NotificationConsentAt"] = ConsentStamp; }),
            false, true),
        new("row7-on-soft-deleted",
            Doc(w, d => { d["BackgroundMatchNotificationsEnabled"] = true; d["NotificationConsentAt"] = ConsentStamp; }),
            true, false),
        new("row7-on-soft-deleted-master-paused",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = ConsentStamp;
                d[Master] = PauseStamp;
            }),
            true, false),
        new("row7-flag-on-consent-stamp-json-null",
            Doc(w, d => d["BackgroundMatchNotificationsEnabled"] = true), false, false),
        new("row7-flag-on-consent-stamp-key-missing",
            Doc(w, d => { d["BackgroundMatchNotificationsEnabled"] = true; d.Remove("NotificationConsentAt"); }),
            false, false),
        new("row7-flag-on-with-a-withdrawal-stamp",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = ConsentStamp;
                d["NotificationConsentWithdrawnAt"] = PauseStamp;
            }),
            false, false),
        new("row7-and-row8-on-fractional-stamp-cadence-daily-bell-off",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = FractionalConsentStamp;
                d["FollowedCompanyNotificationsEnabled"] = true;
                d["FollowedCompanyNotificationConsentAt"] = PauseStamp;
                d["DigestCadence"] = 0;
                d["NotificationFeedOffAt"] = PauseStamp;
            }),
            false, true),
        new("row7-on-top-match-mail-paused",
            Doc(w, d =>
            {
                d["BackgroundMatchNotificationsEnabled"] = true;
                d["NotificationConsentAt"] = ConsentStamp;
                d["TopMatchMailOffAt"] = PauseStamp;
            }),
            false, true),
        new("row8-only-master-on",
            Doc(w, d =>
            {
                d["FollowedCompanyNotificationsEnabled"] = true;
                d["FollowedCompanyNotificationConsentAt"] = ConsentStamp;
            }),
            false, false),
    ];

    private async Task<Seeded> ArrangeAsync()
    {
        var retiredWriter = await RetiredWriterDocumentAsync();
        var accounts = BuildAccounts(retiredWriter);
        var userIds = accounts.ToDictionary(a => a.Label, _ => Guid.NewGuid());

        await using (var db = NewDb())
        {
            foreach (var account in accounts)
            {
                var seeker = JobSeeker.Register(
                    userIds[account.Label], TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
                if (account.SoftDeleted)
                    seeker.SoftDelete(_clock);
                db.JobSeekers.Add(seeker);
            }

            await db.SaveChangesAsync(Ct);
        }

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        foreach (var account in accounts)
        {
            await using var update = new NpgsqlCommand(
                "UPDATE job_seekers SET preferences = @json::jsonb WHERE user_id = @id", conn);
            update.Parameters.AddWithValue("json", account.Doc.ToJsonString());
            update.Parameters.AddWithValue("id", userIds[account.Label]);
            (await update.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        return new Seeded(accounts, userIds);
    }

    // ---- reading and running ------------------------------------------------------------------------------------

    private async Task<List<string>> QueryAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, conn);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
            rows.Add(reader.GetString(0));
        return rows;
    }

    // user_id -> the value of one SQL expression over the row.
    private async Task<Dictionary<Guid, string>> RawByUserAsync(string expression)
    {
        var rows = await QueryAsync($"SELECT user_id::text || '|' || COALESCE(({expression}), '(null)') FROM job_seekers");
        return rows.Select(r => r.Split('|', 2)).ToDictionary(p => Guid.Parse(p[0]), p => p[1]);
    }

    private async Task<HashSet<Guid>> UserIdsWhereAsync(string where) =>
        [.. (await QueryAsync($"SELECT user_id::text FROM job_seekers WHERE {where}")).Select(Guid.Parse)];

    // Every row, soft-deleted included, as the model reads it.
    private async Task<Dictionary<string, JobSeeker>> ReadAsync(Seeded seeded)
    {
        await using var db = NewDb();
        var seekers = await db.JobSeekers.IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
        return seeded.UserIds.ToDictionary(p => p.Key, p => seekers.Single(s => s.UserId == p.Value));
    }

    /// <summary>MapSql as the migration runs it: one transaction, and the transaction's now() is read inside it.</summary>
    private async Task<(DateTimeOffset Now, List<string> Notices)> RunMapSqlAsync()
    {
        await using var db = NewDb();
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var notices = new List<string>();
        ((NpgsqlConnection)db.Database.GetDbConnection()).Notice += (_, e) => notices.Add(e.Notice.MessageText);

        await db.Database.ExecuteSqlRawAsync(AddNotificationMailConsentAndRetireMailPause.MapSql, Ct);
        var now = await db.Database.SqlQueryRaw<DateTimeOffset>("SELECT now() AS \"Value\"").SingleAsync(Ct);
        await tx.CommitAsync(Ct);
        return (now, notices);
    }

    private static Preferences WithoutTheMailConsent(Preferences p) => p with
    {
        NotificationMailConsentEnabled = false,
        NotificationMailConsentAt = null,
        NotificationMailConsentWithdrawnAt = null,
        NotificationMailConsentCarriedOverAt = null,
    };

    private static DateTimeOffset Parse(JsonNode? stamp) =>
        DateTimeOffset.Parse(stamp!.GetValue<string>(), CultureInfo.InvariantCulture);

    // ---- the tests ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Carry_GrantsTheMailConsentToExactlyTheAccountsMailedBefore_CopyingItsOwnConsentStampExactly()
    {
        var seeded = await ArrangeAsync();
        var carriedUsers = seeded.Accounts.Where(a => a.Carried).Select(a => seeded.UserIds[a.Label]).ToHashSet();
        carriedUsers.Count.ShouldBeGreaterThan(0, "the premise: the seed has carried accounts");

        // The constant is quotable as a WHERE clause on its own, which is how the box's counts-only read uses it.
        (await UserIdsWhereAsync(AddNotificationMailConsentAndRetireMailPause.CarryPredicate))
            .ShouldBe(carriedUsers, ignoreOrder: true, "the predicate selects exactly the accounts the seed says were mailed");

        var before = await ReadAsync(seeded);
        var (now, _) = await RunMapSqlAsync();
        var after = await ReadAsync(seeded);

        foreach (var account in seeded.Accounts)
        {
            var was = before[account.Label];
            var prefs = after[account.Label].Preferences;
            var because = $"account '{account.Label}'";

            // The withdrawal stamp is written nowhere: a withdrawal nobody made is never recorded (Art. 7(3)).
            prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull(because);

            if (account.Carried)
            {
                prefs.NotificationMailConsentEnabled.ShouldBeTrue(because);
                prefs.NotificationMailConsentAt.ShouldNotBeNull(because);
                // The row's own first-grant stamp: the same instant to the tick, and never now().
                prefs.NotificationMailConsentAt.ShouldBe(was.Preferences.NotificationConsentAt, because);
                prefs.NotificationMailConsentAt.ShouldBe(Parse(account.Doc["NotificationConsentAt"]), because);
                prefs.NotificationMailConsentAt.ShouldNotBe(now, because);
                // The format the migration writes is one the model's reader parses back to a DateTimeOffset.
                prefs.NotificationMailConsentCarriedOverAt.ShouldNotBeNull(because);
                prefs.NotificationMailConsentCarriedOverAt.ShouldBe(now, because);
            }
            else
            {
                prefs.NotificationMailConsentEnabled.ShouldBeFalse(because);
                prefs.NotificationMailConsentAt.ShouldBeNull(because);
                prefs.NotificationMailConsentCarriedOverAt.ShouldBeNull(because);
            }
        }

        // The same JSON value, no re-serialisation: jsonb equality of the two keys, on exactly the carried rows.
        (await UserIdsWhereAsync("preferences->'NotificationMailConsentAt' = preferences->'NotificationConsentAt'"))
            .ShouldBe(carriedUsers, ignoreOrder: true);
        (await UserIdsWhereAsync("preferences ? 'NotificationMailConsentCarriedOverAt'"))
            .ShouldBe(carriedUsers, ignoreOrder: true);
        (await UserIdsWhereAsync("preferences ? 'NotificationMailConsentWithdrawnAt'")).ShouldBeEmpty();

        // The predicate matches nothing now, which is what stops a second run: it checks the key the carry wrote.
        (await UserIdsWhereAsync(AddNotificationMailConsentAndRetireMailPause.CarryPredicate))
            .ShouldBeEmpty("a carried row carries the key, so a second run selects nothing");
    }

    [Fact]
    public async Task MapSql_LeavesEveryOtherKeyAndEveryOtherColumnAsItWas()
    {
        var seeded = await ArrangeAsync();
        var rawBefore = await RawByUserAsync($"(preferences - {TouchedKeysSql})::text");
        var otherColumnsBefore = await RawByUserAsync("(to_jsonb(job_seekers) - 'preferences')::text");
        var before = await ReadAsync(seeded);

        await RunMapSqlAsync();

        var rawAfter = await RawByUserAsync($"(preferences - {TouchedKeysSql})::text");
        var otherColumnsAfter = await RawByUserAsync("(to_jsonb(job_seekers) - 'preferences')::text");
        var after = await ReadAsync(seeded);

        foreach (var account in seeded.Accounts)
        {
            var user = seeded.UserIds[account.Label];
            var because = $"account '{account.Label}'";

            // Rows 7 and 8, the type pauses, the cadence and the bell: every key but the five touched ones.
            rawAfter[user].ShouldBe(rawBefore[user], because);
            WithoutTheMailConsent(after[account.Label].Preferences)
                .ShouldBe(WithoutTheMailConsent(before[account.Label].Preferences), because);
            // Every column but preferences, updated_at among them: the mutator was never run.
            otherColumnsAfter[user].ShouldBe(otherColumnsBefore[user], because);
        }
    }

    [Fact]
    public async Task Purge_RemovesTheRetiredKeyFromEveryRow_AndTheNoticeReportsCountsOnly()
    {
        var seeded = await ArrangeAsync();
        var carried = seeded.Accounts.Count(a => a.Carried);
        var heldBack = seeded.Accounts.Count(a => a.Doc[Master] is not null);
        // Every row but the one written before the pauses carries the key, as a JSON null when nothing was paused.
        var carryingTheKey = seeded.Accounts.Count(a => a.Doc.ContainsKey(Master));
        carryingTheKey.ShouldBe(seeded.Accounts.Count - 1, "the premise: only the pre-pauses row lacks the key");
        (await UserIdsWhereAsync($"preferences ? '{Master}'")).Count.ShouldBe(carryingTheKey);

        var (_, notices) = await RunMapSqlAsync();

        (await UserIdsWhereAsync($"preferences ? '{Master}'")).ShouldBeEmpty(
            "no row keeps the key, soft-deleted rows included");
        await using var db = NewDb();
        (await db.JobSeekers.IgnoreQueryFilters().CountAsync(js => js.DeletedAt != null, Ct))
            .ShouldBe(seeded.Accounts.Count(a => a.SoftDeleted), "the premise: soft-deleted rows were in the table");

        notices.ShouldHaveSingleItem().ShouldContain(
            $"carried the consent to {carried} account(s), held back {heldBack} paused account(s), " +
            $"purged the retired NotificationMailOffAt key from {carryingTheKey} row(s).");
    }

    [Fact]
    public async Task SecondRun_ChangesNothing_AndCarriesNoAccountWhoseMasterWasPaused()
    {
        var seeded = await ArrangeAsync();
        await RunMapSqlAsync();
        var afterOnce = await RawByUserAsync("preferences::text");
        var stateAfterOnce = await ReadAsync(seeded);

        var (_, notices) = await RunMapSqlAsync();

        var afterTwice = await RawByUserAsync("preferences::text");
        foreach (var account in seeded.Accounts)
            afterTwice[seeded.UserIds[account.Label]].ShouldBe(
                afterOnce[seeded.UserIds[account.Label]], $"account '{account.Label}'");

        // The hazard the held-back step closes: the purge erases the pause that the carry predicate reads, so without a
        // key left behind, the second run would find these accounts looking as if they never had one.
        var after = await ReadAsync(seeded);
        foreach (var label in new[] { "row7-on-master-paused", "row7-and-row8-on-master-paused" })
        {
            after[label].Preferences.NotificationMailConsentEnabled.ShouldBeFalse(label);
            NotificationMail.TopMatch.IsSatisfiedBy(after[label]).ShouldBeFalse(label);
            NotificationMail.StrongMatchReport.IsSatisfiedBy(after[label]).ShouldBeFalse(label);
            NotificationMail.FollowedCompany.IsSatisfiedBy(after[label]).ShouldBeFalse(label);
        }

        foreach (var account in seeded.Accounts)
            after[account.Label].Preferences.ShouldBe(stateAfterOnce[account.Label].Preferences, account.Label);
        notices.ShouldHaveSingleItem().ShouldContain(
            "carried the consent to 0 account(s), held back 0 paused account(s), purged the retired " +
            "NotificationMailOffAt key from 0 row(s).");
    }

    [Fact]
    public async Task SecondRun_AfterTheUserWithdrew_DoesNotGrantTheConsentAgain()
    {
        var seeded = await ArrangeAsync();
        const string label = "row7-on-master-key-json-null";
        await RunMapSqlAsync();

        // The production actor of a withdrawal after the carry: the mutator, saved by the unit of work.
        await using (var db = NewDb())
        {
            var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == seeded.UserIds[label], Ct);
            seeker.Preferences.NotificationMailConsentEnabled.ShouldBeTrue("the premise: the carry granted it");
            seeker.UpdateNotificationMailConsent(false, _clock);
            await db.SaveChangesAsync(Ct);
        }

        await RunMapSqlAsync();

        var after = (await ReadAsync(seeded))[label];
        after.Preferences.NotificationMailConsentEnabled.ShouldBeFalse();
        after.Preferences.NotificationMailConsentWithdrawnAt.ShouldNotBeNull();
        NotificationMail.TopMatch.IsSatisfiedBy(after).ShouldBeFalse();
    }

    [Fact]
    public async Task Gates_AreTheSameBeforeAndAfter_ExceptTheNamedUnmappedAccounts_AndNoMailStartsThatDidNotRun()
    {
        var seeded = await ArrangeAsync();
        await RunMapSqlAsync();
        var after = await ReadAsync(seeded);

        // The old gate, from the seed: row 7 holds, the master pause is unset, the mail type is not paused. A JSON null
        // and a missing key both read as unset.
        static (bool Top, bool Summary, bool Follow) Old(JsonObject d)
        {
            var master = d[Master] is null;
            var row7 = d["BackgroundMatchNotificationsEnabled"]?.GetValue<bool>() == true
                && d["NotificationConsentWithdrawnAt"] is null;
            var row8 = d["FollowedCompanyNotificationsEnabled"]?.GetValue<bool>() == true
                && d["FollowedCompanyNotificationConsentWithdrawnAt"] is null;
            return (row7 && master && d["TopMatchMailOffAt"] is null,
                row7 && master && d["MatchSummaryMailOffAt"] is null,
                row8 && master);
        }

        // The new gate, two ways: on the entity, and in the SQL the senders' due sets are built from. The SQL form runs
        // on the soft-delete filtered set, which is why a deleted account never reaches a sender at all.
        await using var db = NewDb();
        var top = (await NotificationMail.TopMatch.Apply(db.JobSeekers).Select(js => js.UserId).ToListAsync(Ct)).ToHashSet();
        var summary = (await NotificationMail.StrongMatchReport.Apply(db.JobSeekers).Select(js => js.UserId).ToListAsync(Ct)).ToHashSet();
        var follow = (await NotificationMail.FollowedCompany.Apply(db.JobSeekers).Select(js => js.UserId).ToListAsync(Ct)).ToHashSet();

        var reachable = seeded.Accounts.Where(a => !a.SoftDeleted).ToList();
        foreach (var account in seeded.Accounts.Where(a => a.SoftDeleted))
        {
            var user = seeded.UserIds[account.Label];
            top.ShouldNotContain(user, account.Label);
            summary.ShouldNotContain(user, account.Label);
            follow.ShouldNotContain(user, account.Label);
        }

        // An account whose mail stops: the old gate sent it, the new one does not. The reverse, a mail that starts, is
        // asserted empty for every account and every mail.
        List<string> topLost = [], summaryLost = [], followLost = [];
        foreach (var account in reachable)
        {
            var user = seeded.UserIds[account.Label];
            var seeker = after[account.Label];
            var old = Old(account.Doc);
            var because = $"account '{account.Label}'";

            var newTop = NotificationMail.TopMatch.IsSatisfiedBy(seeker);
            var newSummary = NotificationMail.StrongMatchReport.IsSatisfiedBy(seeker);
            var newFollow = NotificationMail.FollowedCompany.IsSatisfiedBy(seeker);
            top.Contains(user).ShouldBe(newTop, $"{because} (SQL, Toppmatch)");
            summary.Contains(user).ShouldBe(newSummary, $"{because} (SQL, summary)");
            follow.Contains(user).ShouldBe(newFollow, $"{because} (SQL, follow)");

            (!newTop || old.Top).ShouldBeTrue($"{because}: the Toppmatch mail starts nowhere");
            (!newSummary || old.Summary).ShouldBeTrue($"{because}: the summary starts nowhere");
            (!newFollow || old.Follow).ShouldBeTrue($"{because}: the follow mail starts nowhere");
            if (old.Top && !newTop) topLost.Add(account.Label);
            if (old.Summary && !newSummary) summaryLost.Add(account.Label);
            if (old.Follow && !newFollow) followLost.Add(account.Label);
        }

        // The two match mails: equal, except for a row-7 flag with no consent stamp to copy. The old gate never read the
        // stamp, the carry will not write a consent without its evidence (Art. 7(1)), and the box holds none of these
        // (M3 reads it as a stop condition). The follow mail: equal, except for a row 8 without a row 7, which the
        // carry's row-7 condition leaves unmapped, accepted against a measured count of none (security-auditor, #2413).
        string[] flagWithoutStamp = ["row7-flag-on-consent-stamp-json-null", "row7-flag-on-consent-stamp-key-missing"];
        topLost.ShouldBe(flagWithoutStamp, ignoreOrder: true);
        summaryLost.ShouldBe(flagWithoutStamp, ignoreOrder: true);
        followLost.ShouldBe(["row8-only-master-on"]);
    }

    [Fact]
    public void Up_IsTheDataStepAndNothingElse_AndDownDoesNothing()
    {
        var migration = new AddNotificationMailConsentAndRetireMailPause();

        migration.UpOperations.ShouldHaveSingleItem().ShouldBeOfType<SqlOperation>()
            .Sql.ShouldBe(AddNotificationMailConsentAndRetireMailPause.MapSql, "no DDL, one data step");
        migration.DownOperations.ShouldBeEmpty();
    }
}
