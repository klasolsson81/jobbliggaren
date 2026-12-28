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
/// ADR 0164 (#1665) - <see cref="WithdrawWatchMailConsentsWhileTheReportIsOff.WithdrawSql"/>, the statement the migration
/// runs, against real Postgres on a database of its own.
/// <para>
/// <b>The premise of the seeded rows.</b> They are rows written before the migration, by a version whose "off" wrote only
/// its own keys and whose yes was never refused. The consents are therefore given through the aggregate with everything on,
/// and that version's "off", or a row that never had the e-mail consent, is then written to the document as it wrote it.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class WithdrawWatchMailConsentsMigrationTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private const string ReportOff = """'{"PeriodicReportMailOffAt":"2026-12-26T08:00:00+00:00"}'""";

    private const string MailWithdrawn =
        """'{"NotificationMailConsentEnabled":false,"NotificationMailConsentWithdrawnAt":"2026-12-26T08:00:00+00:00"}'""";

    private static readonly string[] MailConsentKeys =
    [
        nameof(Preferences.NotificationMailConsentEnabled), nameof(Preferences.NotificationMailConsentAt),
        nameof(Preferences.NotificationMailConsentWithdrawnAt), nameof(Preferences.NotificationMailConsentCarriedOverAt),
    ];

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero) };
    private string _connectionString = string.Empty;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync(Ct);

    public async ValueTask DisposeAsync() => await postgres.DropDatabaseAsync(_connectionString);

    private AppDbContext NewDb() => new(
        new DbContextOptionsBuilder<AppDbContext>(MigrationsOptionsFactory.BuildAppOptions(_connectionString))
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options);

    [Fact]
    public void Up_runs_the_statement_and_nothing_else_and_Down_runs_nothing()
    {
        var migration = new WithdrawWatchMailConsentsWhileTheReportIsOff();

        migration.UpOperations.ShouldHaveSingleItem().ShouldBeOfType<SqlOperation>()
            .Sql.ShouldBe(WithdrawWatchMailConsentsWhileTheReportIsOff.WithdrawSql);
        migration.DownOperations.ShouldBeEmpty();
    }

    [Fact]
    public async Task It_ends_each_consent_that_stands_while_the_mail_or_the_report_is_off_and_touches_nothing_else()
    {
        var bothReportOff = await SeedAsync(follow: true, criterion: true, ReportOff);
        var followMailWithdrawn = await SeedAsync(follow: true, criterion: false, MailWithdrawn);
        var criterionReportOff = await SeedAsync(follow: false, criterion: true, ReportOff);
        var followMailNeverGiven = await SeedAsync(follow: true, criterion: false);
        await RemoveKeysAsync(followMailNeverGiven, MailConsentKeys);
        var softDeleted = await SeedAsync(follow: true, criterion: true, ReportOff);
        await SoftDeleteAsync(softDeleted);
        var withdrawnBefore = await SeedAsync(follow: true, criterion: true, ReportOff, withdrawFollow: true);
        var everythingOn = await SeedAsync(follow: true, criterion: true);
        var neverGiven = await SeedAsync(follow: false, criterion: false, ReportOff);
        var before = await DocumentsAsync();
        // The gates were closed for these rows already: the migration stops no mail and starts none.
        (await AdmittedAsync()).ShouldBe([everythingOn], ignoreOrder: true);

        var logged = await RunAsync();

        logged.ShouldHaveSingleItem().ShouldContain(
            "6 account(s) before, 0 after; ended 4 followed-company consent(s) and 4 Branschbevakning consent(s).");
        var after = await DocumentsAsync();
        var stamp = after[bothReportOff][nameof(Preferences.FollowedCompanyNotificationConsentWithdrawnAt)]!.GetValue<string>();
        stamp.ShouldEndWith("+00:00");
        (DateTimeOffset.Parse(stamp, System.Globalization.CultureInfo.InvariantCulture) - await DatabaseNowAsync())
            .Duration().ShouldBeLessThan(TimeSpan.FromMinutes(5), "the migration's own time");
        foreach (var (user, follow, criterion) in new[]
                 {
                     (bothReportOff, true, true), (followMailWithdrawn, true, false), (criterionReportOff, false, true),
                     (followMailNeverGiven, true, false), (softDeleted, true, true), (withdrawnBefore, false, true),
                     (everythingOn, false, false), (neverGiven, false, false),
                 })
        {
            var expected = (JsonObject)before[user].DeepClone();
            if (follow)
            {
                expected[nameof(Preferences.FollowedCompanyNotificationsEnabled)] = false;
                expected[nameof(Preferences.FollowedCompanyNotificationConsentWithdrawnAt)] = stamp;
            }

            if (criterion)
            {
                expected[nameof(Preferences.CriterionAdMailConsentEnabled)] = false;
                expected[nameof(Preferences.CriterionAdMailConsentWithdrawnAt)] = stamp;
            }

            JsonNode.DeepEquals(after[user], expected).ShouldBeTrue($"{after[user]} is not {expected}");
        }

        // Read as the app reads it, and nothing is mailed that was not before.
        await using (var db = NewDb())
        {
            var read = (await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == bothReportOff, Ct)).Preferences;
            read.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
            read.FollowedCompanyNotificationConsentWithdrawnAt.ShouldNotBeNull().Offset.ShouldBe(TimeSpan.Zero);
            read.CriterionAdMailConsentWithdrawnAt.ShouldBe(read.FollowedCompanyNotificationConsentWithdrawnAt);
        }

        (await AdmittedAsync()).ShouldBe([everythingOn], ignoreOrder: true);

        (await RunAsync()).ShouldHaveSingleItem().ShouldContain("0 account(s) before, 0 after; ended 0 ");
        (await DocumentsAsync()).ShouldAllBe(row => JsonNode.DeepEquals(row.Value, after[row.Key]));
    }

    // While a release rolls out the older version can still write an "off" that leaves a consent standing after the
    // migration has run. The next "off", repeated or of the other switch, withdraws it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_repeated_off_withdraws_what_an_older_versions_off_left_standing(bool withTheReportsSwitch)
    {
        var user = await SeedAsync(follow: true, criterion: true, ReportOff);
        await using var db = NewDb();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == user, Ct);
        var offAt = seeker.Preferences.PeriodicReportMailOffAt.ShouldNotBeNull();

        var withdrawn = withTheReportsSwitch
            ? seeker.SetPeriodicReportMail(on: false, _clock)
            : seeker.UpdateNotificationMailConsent(enabled: false, _clock);
        await db.SaveChangesAsync(Ct);

        withdrawn.ShouldBe(new WatchMailConsentsWithdrawn(FollowedCompany: true, CriterionAd: true));
        await using var fresh = NewDb();
        var stored = (await fresh.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == user, Ct)).Preferences;
        stored.PeriodicReportMailOffAt.ShouldBe(offAt);
        stored.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(_clock.UtcNow);
        stored.CriterionAdMailConsentWithdrawnAt.ShouldBe(_clock.UtcNow);
    }

    private async Task<Guid> SeedAsync(bool follow, bool criterion, string? thenWritten = null, bool withdrawFollow = false)
    {
        var userId = Guid.NewGuid();
        await using (var db = NewDb())
        {
            var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
            seeker.UpdateNotificationMailConsent(enabled: true, _clock);
            if (follow)
                seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, _clock).IsSuccess.ShouldBeTrue();
            if (withdrawFollow)
                seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, _clock).IsSuccess.ShouldBeTrue();
            if (criterion)
                seeker.UpdateCriterionAdMailConsent(enabled: true, _clock).IsSuccess.ShouldBeTrue();
            db.JobSeekers.Add(seeker);
            await db.SaveChangesAsync(Ct);
        }

        if (thenWritten is not null)
            await ExecuteAsync($"UPDATE job_seekers SET preferences = preferences || {thenWritten}::jsonb WHERE user_id = @id", userId);
        return userId;
    }

    private Task RemoveKeysAsync(Guid userId, string[] keys) => ExecuteAsync(
        $"UPDATE job_seekers SET preferences = preferences - ARRAY[{string.Join(",", keys.Select(key => $"'{key}'"))}] WHERE user_id = @id",
        userId);

    private async Task SoftDeleteAsync(Guid userId)
    {
        await using var db = NewDb();
        (await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct)).SoftDelete(_clock);
        await db.SaveChangesAsync(Ct);
    }

    private async Task ExecuteAsync(string sql, Guid userId)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, conn);
        command.Parameters.AddWithValue("id", userId);
        (await command.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
    }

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
        await using (var run = new NpgsqlCommand(WithdrawWatchMailConsentsWhileTheReportIsOff.WithdrawSql, conn))
            await run.ExecuteNonQueryAsync(Ct);
        return logged;
    }

    private async Task<Dictionary<Guid, JsonObject>> DocumentsAsync()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT user_id, preferences::text FROM job_seekers", conn);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var documents = new Dictionary<Guid, JsonObject>();
        while (await reader.ReadAsync(Ct))
            documents.Add(reader.GetGuid(0), JsonNode.Parse(reader.GetString(1))!.AsObject());
        return documents;
    }

    private async Task<DateTimeOffset> DatabaseNowAsync()
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT now()", conn);
        return new DateTimeOffset((DateTime)(await command.ExecuteScalarAsync(Ct))!);
    }

    private async Task<List<Guid>> AdmittedAsync()
    {
        await using var db = NewDb();
        var followed = await NotificationMail.FollowedCompany.Apply(db.JobSeekers.AsNoTracking()).Select(js => js.UserId).ToListAsync(Ct);
        var criterion = await NotificationMail.CriterionAds.Apply(db.JobSeekers.AsNoTracking()).Select(js => js.UserId).ToListAsync(Ct);
        return [.. followed.Union(criterion)];
    }
}
