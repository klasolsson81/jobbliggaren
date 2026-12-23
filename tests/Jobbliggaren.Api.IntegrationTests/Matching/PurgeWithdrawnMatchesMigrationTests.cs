using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Matching;

/// <summary>
/// ADR 0208 (#2138) - <see cref="KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches.PurgeSql"/>, the statement the
/// migration runs, against real Postgres on a database of its own.
/// <para>
/// <b>The premise of the seeded rows.</b> They are rows written before the migration: until then a withdrawal stamped
/// the seeker and left the match rows. The seeker is therefore written through the aggregate alone, which is what that
/// version's command did, and the kept-withdrawal key is removed from the document, because that version never wrote it.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class PurgeWithdrawnMatchesMigrationTests(SharedPostgresFixture postgres) : IAsyncLifetime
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

    [Fact]
    public async Task Purge_deletes_the_rows_of_withdrawn_consents_and_no_others_and_a_second_run_changes_nothing()
    {
        var consenting = await SeedAsync(true);
        var withdrawn = await SeedAsync(true, false);
        var grantedAgain = await SeedAsync(true, false, true);
        var withdrawnAndDeleted = await SeedAsync(true, false);
        await SoftDeleteAsync(withdrawnAndDeleted);

        await PurgeAsync();

        Guid[] kept = [consenting, grantedAgain];
        (await OwnersAsync()).ShouldBe(kept, ignoreOrder: true);

        await PurgeAsync();
        (await OwnersAsync()).ShouldBe(kept, ignoreOrder: true);
    }

    // The withdrawal of an account from before the migration is kept by its next grant, so the first scan after it can
    // still tell the ads that may have been mailed.
    [Fact]
    public async Task A_grant_after_an_older_withdrawal_carries_that_withdrawal_over()
    {
        var userId = await SeedAsync(true, false);

        await using var db = NewDb();
        var seeker = await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct);
        seeker.Preferences.NotificationConsentLastWithdrawnAt.ShouldBeNull();
        var withdrawnAt = seeker.Preferences.NotificationConsentWithdrawnAt;
        withdrawnAt.ShouldNotBeNull();

        _clock.UtcNow = _clock.UtcNow.AddDays(1);
        seeker.UpdateNotificationConsent(enabled: true, _clock);
        await db.SaveChangesAsync(Ct);

        await using var fresh = NewDb();
        var stored = (await fresh.JobSeekers.AsNoTracking().SingleAsync(js => js.UserId == userId, Ct)).Preferences;
        stored.NotificationConsentWithdrawnAt.ShouldBeNull();
        stored.NotificationConsentLastWithdrawnAt.ShouldBe(withdrawnAt);
    }

    private async Task<Guid> SeedAsync(params bool[] consentHistory)
    {
        await using var db = NewDb();
        var userId = Guid.NewGuid();
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
        foreach (var enabled in consentHistory)
        {
            _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
            seeker.UpdateNotificationConsent(enabled, _clock);
        }

        db.JobSeekers.Add(seeker);
        db.UserJobAdMatches.Add(
            UserJobAdMatch.Create(userId, JobAdId.New(), NotifiableMatchGrade.Good, [], _clock).Value);
        await db.SaveChangesAsync(Ct);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE job_seekers SET preferences = preferences - 'NotificationConsentLastWithdrawnAt' WHERE user_id = {userId}",
            Ct);
        return userId;
    }

    private async Task SoftDeleteAsync(Guid userId)
    {
        await using var db = NewDb();
        (await db.JobSeekers.SingleAsync(js => js.UserId == userId, Ct)).SoftDelete(_clock);
        await db.SaveChangesAsync(Ct);
    }

    private async Task PurgeAsync()
    {
        await using var db = NewDb();
        await db.Database.ExecuteSqlRawAsync(KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches.PurgeSql, Ct);
    }

    private async Task<List<Guid>> OwnersAsync()
    {
        await using var db = NewDb();
        return await db.UserJobAdMatches.AsNoTracking().Select(match => match.UserId).ToListAsync(Ct);
    }
}
