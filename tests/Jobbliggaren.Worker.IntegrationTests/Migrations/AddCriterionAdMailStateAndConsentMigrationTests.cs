using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;

namespace Jobbliggaren.Worker.IntegrationTests.Migrations;

/// <summary>
/// #1665 (K7) — <c>AddCriterionAdMailStateAndConsent</c>: two columns on <c>company_watch_criterion_ad_hits</c>. Every hit
/// that exists when it runs becomes <c>Withheld</c> and can never be claimed for a mail; an insert that does not know the
/// column, which is what an older image writes after a rollback, still succeeds and gets the same state; and the current
/// code's insert is <c>Pending</c>. Every other column is as before across Up, Down and a second Up. Run as
/// <c>jobbliggaren_app</c>, the role production migrates with.
/// </summary>
public sealed class AddCriterionAdMailStateAndConsentMigrationTests : IAsyncLifetime
{
    private const string ThisMigrationName = "AddCriterionAdMailStateAndConsent";
    private const string HitTable = "company_watch_criterion_ad_hits";
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();
    private string _appConnectionString = string.Empty;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync(Ct);
        _appConnectionString = await TestDatabaseProvisioner.ProvisionAndGetAppConnectionStringAsync(
            _postgres.GetConnectionString(), ct: Ct);
        await using var superuser = new NpgsqlConnection(_postgres.GetConnectionString());
        await superuser.OpenAsync(Ct);
        await using var extension = new NpgsqlCommand("CREATE EXTENSION IF NOT EXISTS pg_trgm;", superuser);
        await extension.ExecuteNonQueryAsync(Ct);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task MigrateAsync_ShouldMakeEveryExistingHitUnmailable_KeepOldInsertsWorking_AndAddNothingElse_AcrossUpDownAndReUp()
    {
        await using var db = NewAppContext();
        var migrations = db.Database.GetMigrations().ToList();
        var thisMigration = migrations.Single(m => m.EndsWith("_" + ThisMigrationName, StringComparison.Ordinal));
        var previousMigration = migrations[migrations.IndexOf(thisMigration) - 1];
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previousMigration, Ct);
        (await NewColumnsAsync()).ShouldBeEmpty();
        var previousSchema = await ReadSchemaOutsideThisMigrationAsync();
        var criterion = await WriteCriterionAsync();
        var existing = await InsertAsAnOlderImageAsync(criterion);

        await migrator.MigrateAsync(thisMigration, Ct);

        await AssertUpAsync(previousSchema);
        (await StatusTextAsync(existing)).ShouldBe("Withheld");
        var afterRollback = await InsertAsAnOlderImageAsync(criterion);
        (await StatusTextAsync(afterRollback)).ShouldBe("Withheld");
        var current = await WriteHitWithTheCurrentCodeAsync(criterion);
        (await StatusTextAsync(current)).ShouldBe("Pending");

        // A withheld hit reads as itself and refuses every transition towards a mail.
        await using (var reader = NewAppContext())
        {
            var withheld = await reader.CompanyWatchCriterionAdHits
                .SingleAsync(h => h.Id == new CompanyWatchCriterionAdHitId(existing), Ct);
            withheld.NotificationStatus.ShouldBe(CompanyWatchCriterionAdHitStatus.Withheld);
            withheld.SentAt.ShouldBeNull();
            withheld.MarkQueued().IsFailure.ShouldBeTrue();
            withheld.MarkSent(new FixedClock(Now)).IsFailure.ShouldBeTrue();
            withheld.MarkFailed().IsFailure.ShouldBeTrue();
        }

        await migrator.MigrateAsync(previousMigration, Ct);

        (await NewColumnsAsync()).ShouldBeEmpty();
        (await ReadSchemaOutsideThisMigrationAsync()).ShouldBe(previousSchema);

        await migrator.MigrateAsync(thisMigration, Ct);

        await AssertUpAsync(previousSchema);
        (await StatusTextAsync(existing)).ShouldBe("Withheld");
        (await StatusTextAsync(current)).ShouldBe("Withheld", "a second Up cannot know what was mailed, so nothing is mailed");
    }

    private async Task AssertUpAsync(List<string> previousSchema)
    {
        (await NewColumnsAsync()).ShouldBe([
            "notification_status|character varying|20|NO|'Withheld'::character varying",
            "sent_at|timestamp with time zone||YES|",
        ]);
        (await ReadSchemaOutsideThisMigrationAsync()).ShouldBe(previousSchema);
    }

    private AppDbContext NewAppContext() =>
        new(MigrationsOptionsFactory.BuildAppOptions(_appConnectionString));

    private async Task<CompanyWatchCriterion> WriteCriterionAsync()
    {
        var criterion = CompanyWatchCriterion.Create(
            Guid.NewGuid(), CompanyWatchCriteriaSpec.Create(["62010"], ["0180"]).Value, null, new FixedClock(Now)).Value;
        await using var writer = NewAppContext();
        writer.CompanyWatchCriteria.Add(criterion);
        await writer.SaveChangesAsync(Ct);
        return criterion;
    }

    private async Task<Guid> WriteHitWithTheCurrentCodeAsync(CompanyWatchCriterion criterion)
    {
        var hit = CompanyWatchCriterionAdHit.Create(criterion, JobAdId.New(), new FixedClock(Now)).Value;
        await using var writer = NewAppContext();
        writer.CompanyWatchCriterionAdHits.Add(hit);
        await writer.SaveChangesAsync(Ct);
        return hit.Id.Value;
    }

    // The columns the scan's insert named before this migration.
    private async Task<Guid> InsertAsAnOlderImageAsync(CompanyWatchCriterion criterion)
    {
        var id = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(_appConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            $"""
            INSERT INTO {HitTable} (id, user_id, job_ad_id, company_watch_criterion_id, created_at,
                                    read_in_notification_feed, dismissed_from_notification_feed)
            VALUES (@id, @user, gen_random_uuid(), @criterion, @created, false, false)
            """, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user", criterion.UserId);
        command.Parameters.AddWithValue("criterion", criterion.Id.Value);
        command.Parameters.AddWithValue("created", Now);
        await command.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private async Task<string> StatusTextAsync(Guid hitId) =>
        (await ReadStringsAsync($"SELECT notification_status FROM {HitTable} WHERE id = '{hitId}'")).ShouldHaveSingleItem();

    private Task<List<string>> NewColumnsAsync() => ReadStringsAsync(
        $"""
        SELECT column_name || '|' || data_type || '|' || coalesce(character_maximum_length::text, '')
               || '|' || is_nullable || '|' || coalesce(column_default, '')
        FROM information_schema.columns
        WHERE table_schema = 'public' AND table_name = '{HitTable}' AND column_name IN ('notification_status', 'sent_at')
        ORDER BY column_name
        """);

    private Task<List<string>> ReadSchemaOutsideThisMigrationAsync() => ReadStringsAsync(
        $"""
        SELECT table_name || '.' || column_name || '|' || data_type || '|' || is_nullable || '|' || coalesce(column_default, '')
        FROM information_schema.columns
        WHERE table_schema = 'public'
          AND NOT (table_name = '{HitTable}' AND column_name IN ('notification_status', 'sent_at'))
        UNION ALL
        SELECT tablename || '|' || indexname || '|' || indexdef FROM pg_indexes WHERE schemaname = 'public'
        ORDER BY 1
        """);

    private async Task<List<string>> ReadStringsAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_appConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
            values.Add(reader.GetString(0));
        return values;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
