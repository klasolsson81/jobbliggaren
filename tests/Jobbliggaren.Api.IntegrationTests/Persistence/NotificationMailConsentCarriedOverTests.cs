using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Persistence;

/// <summary>
/// #2413 (T4) — the carry-over stamp is the row's own record that its e-mail consent was carried by
/// <see cref="AddNotificationMailConsentAndRetireMailPause"/>, so the mutator never writes it: a later withdrawal and a
/// re-grant leave it, and the carried grant stamp, exactly as the migration wrote them. The carried row is produced by its
/// own actor: an account written by the pre-#2413 writer (every key the current writer emits, less the e-mail consent's
/// four, plus <c>"NotificationMailOffAt": null</c>, the shape <see cref="NotificationMailConsentMigrationTests"/> measures),
/// carried by the migration's own <see cref="AddNotificationMailConsentAndRetireMailPause.MapSql"/>. A fresh database per
/// test, because that statement reads every row.
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class NotificationMailConsentCarriedOverTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero) };
    private string _connectionString = string.Empty;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync(Ct);

    public async ValueTask DisposeAsync() => await postgres.DropDatabaseAsync(_connectionString);

    private AppDbContext NewDb() => new(
        new DbContextOptionsBuilder<AppDbContext>(MigrationsOptionsFactory.BuildAppOptions(_connectionString))
            .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning))
            .Options);

    private async Task<Guid> CarriedAccountAsync()
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, _clock);
        await using (var db = NewDb())
        {
            db.JobSeekers.Add(seeker);
            await db.SaveChangesAsync(Ct);
        }

        await using (var conn = new NpgsqlConnection(_connectionString))
        {
            await conn.OpenAsync(Ct);
            await using var asBefore = new NpgsqlCommand(
                """
                UPDATE job_seekers
                SET preferences = preferences
                    - 'NotificationMailConsentEnabled' - 'NotificationMailConsentAt'
                    - 'NotificationMailConsentWithdrawnAt' - 'NotificationMailConsentCarriedOverAt'
                    || '{"NotificationMailOffAt": null}'::jsonb
                WHERE user_id = @id
                """,
                conn);
            asBefore.Parameters.AddWithValue("id", seeker.UserId);
            (await asBefore.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        await using (var db = NewDb())
        await using (var tx = await db.Database.BeginTransactionAsync(Ct))
        {
            await db.Database.ExecuteSqlRawAsync(AddNotificationMailConsentAndRetireMailPause.MapSql, Ct);
            await tx.CommitAsync(Ct);
        }

        return seeker.UserId;
    }

    private async Task<Preferences> ReadAsync(Guid userId)
    {
        await using var db = NewDb();
        return (await db.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct)).Preferences;
    }

    private async Task UpdateMailConsentAsync(Guid userId, bool enabled)
    {
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        await using var db = NewDb();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct);
        seeker.UpdateNotificationMailConsent(enabled, _clock);
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task A_withdrawal_and_a_regrant_through_the_mutator_leave_the_carried_stamps_as_the_migration_wrote_them()
    {
        var userId = await CarriedAccountAsync();
        var carried = await ReadAsync(userId);
        carried.NotificationMailConsentEnabled.ShouldBeTrue("the premise: the migration carried the consent");
        var carriedOverAt = carried.NotificationMailConsentCarriedOverAt.ShouldNotBeNull();
        carried.NotificationMailConsentAt.ShouldBe(carried.NotificationConsentAt);

        await UpdateMailConsentAsync(userId, enabled: false);

        var withdrawn = await ReadAsync(userId);
        withdrawn.NotificationMailConsentEnabled.ShouldBeFalse();
        withdrawn.NotificationMailConsentWithdrawnAt.ShouldBe(_clock.UtcNow);
        withdrawn.NotificationMailConsentCarriedOverAt.ShouldBe(carriedOverAt);
        withdrawn.NotificationMailConsentAt.ShouldBe(carried.NotificationMailConsentAt);

        await UpdateMailConsentAsync(userId, enabled: true);

        var regranted = await ReadAsync(userId);
        regranted.NotificationMailConsentEnabled.ShouldBeTrue();
        regranted.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        regranted.NotificationMailConsentCarriedOverAt.ShouldBe(carriedOverAt);
        regranted.NotificationMailConsentAt.ShouldBe(carried.NotificationMailConsentAt);
    }

    // A repeated grant of the carried consent is no new act, so it stamps nothing either.
    [Fact]
    public async Task A_grant_of_the_carried_consent_through_the_mutator_changes_no_stamp()
    {
        var userId = await CarriedAccountAsync();
        var carried = await ReadAsync(userId);

        await UpdateMailConsentAsync(userId, enabled: true);

        (await ReadAsync(userId)).ShouldBe(carried);
    }
}
