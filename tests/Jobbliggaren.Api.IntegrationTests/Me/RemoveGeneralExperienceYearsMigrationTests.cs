using System.Text.Json.Nodes;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.MyProfile;

/// <summary>
/// #2516 (ADR 0147) - <see cref="RemoveGeneralExperienceYears.RemoveSql"/>, the statement the migration runs, against
/// real Postgres on a database of its own: the general years go, and nothing else in the row moves.
/// <para>
/// <b>The premise of the seeded rows.</b> They are rows written before the migration. That version wrote today's
/// document plus an <c>ExperienceYears</c> key, a number or null, on every write, so the row is written through the
/// aggregate and the key is added to it. A row that was never written holds the column's default, without the key.
/// </para>
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class RemoveGeneralExperienceYearsMigrationTests(SharedPostgresFixture postgres) : IAsyncLifetime
{
    private const string Key = "ExperienceYears";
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
    public void The_migration_runs_that_statement_and_nothing_else() =>
        new RemoveGeneralExperienceYears().UpOperations.ShouldHaveSingleItem()
            .ShouldBeOfType<SqlOperation>().Sql.ShouldBe(RemoveGeneralExperienceYears.RemoveSql);

    [Fact]
    public async Task It_removes_the_general_years_and_leaves_the_rest_of_every_row_and_a_second_run_changes_nothing()
    {
        var both = await SeedAsync(WithOccupationYears(), "7");
        var bothAndDeleted = await SeedAsync(WithOccupationYears(), "12", softDelete: true);
        var generalOnly = await SeedAsync(MatchPreferences.Empty, "0");
        var occupationOnly = await SeedAsync(WithOccupationYears(), "null");
        var neverWritten = await SeedAsync(null, null);
        Guid[] carrying = [both, bothAndDeleted, generalOnly, occupationOnly];
        var before = await RowsAsync();
        before.Count.ShouldBe(5);
        before.Where(row => Preferences(row.Value).ContainsKey(Key)).Select(row => row.Key)
            .ShouldBe(carrying, ignoreOrder: true);

        await RemoveAsync();

        var after = await RowsAsync();
        after.Keys.ShouldBe(before.Keys, ignoreOrder: true);
        foreach (var (id, row) in before)
        {
            Preferences(row).Remove(Key);
            JsonNode.DeepEquals(after[id], row).ShouldBeTrue($"only {Key} may go, but {row} became {after[id]}");
        }

        OccupationExperience[] years = [new("grp_a", 4), new("grp_b", null)];
        foreach (var id in new[] { both, bothAndDeleted, occupationOnly })
            (await ReadAsync(id)).PreferredOccupationExperience.ShouldBe(years);
        (await ReadAsync(both)).ShouldBe(WithOccupationYears());
        (await ReadAsync(generalOnly)).ShouldBe(MatchPreferences.Empty);
        (await ReadAsync(neverWritten)).ShouldBe(MatchPreferences.Empty);

        await RemoveAsync();

        foreach (var (id, row) in await RowsAsync())
            JsonNode.DeepEquals(row, after[id]).ShouldBeTrue();
    }

    private static MatchPreferences WithOccupationYears() =>
        MatchPreferences.Create(
            preferredOccupationGroups: ["grp_a", "grp_b"],
            preferredRegions: ["reg_a"],
            preferredEmploymentTypes: ["et_a"],
            preferredMunicipalities: ["kn_a"],
            preferredSkills: ["sk_a"],
            preferredOccupationExperience: [new OccupationExperience("grp_a", 4), new OccupationExperience("grp_b", null)],
            preferredRemote: true).Value;

    // Null preferences leave the row as the database made it, with the column's own default.
    private async Task<Guid> SeedAsync(MatchPreferences? preferences, string? generalYears, bool softDelete = false)
    {
        await using var db = NewDb();
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(_clock), _clock).Value;
        if (preferences is not null)
            seeker.UpdateMatchPreferences(preferences, _clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(Ct);
        if (softDelete)
        {
            seeker.SoftDelete(_clock);
            await db.SaveChangesAsync(Ct);
        }

        var id = seeker.Id.Value;
        if (preferences is null)
            await db.Database.ExecuteSqlAsync(
                $"UPDATE job_seekers SET match_preferences = DEFAULT WHERE id = {id}", Ct);
        if (generalYears is not null)
            await db.Database.ExecuteSqlAsync(
                $"UPDATE job_seekers SET match_preferences = match_preferences || jsonb_build_object('ExperienceYears', {generalYears}::jsonb) WHERE id = {id}",
                Ct);
        return id;
    }

    private async Task RemoveAsync()
    {
        await using var db = NewDb();
        await db.Database.ExecuteSqlRawAsync(RemoveGeneralExperienceYears.RemoveSql, Ct);
    }

    private async Task<MatchPreferences> ReadAsync(Guid id)
    {
        await using var db = NewDb();
        return (await db.JobSeekers.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(js => js.Id == new JobSeekerId(id), Ct)).MatchPreferences;
    }

    // Every column of every row, as the database holds it.
    private async Task<Dictionary<Guid, JsonObject>> RowsAsync()
    {
        await using var db = NewDb();
        var rows = await db.Database
            .SqlQuery<string>($"""SELECT to_jsonb(js)::text AS "Value" FROM job_seekers js""")
            .ToListAsync(Ct);
        return rows.Select(row => JsonNode.Parse(row)!.AsObject()).ToDictionary(row => row["id"]!.GetValue<Guid>());
    }

    private static JsonObject Preferences(JsonObject row) => row["match_preferences"]!.AsObject();
}
