using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.MyProfile;

// Spår 3 PR-A (ADR 0076-amendment) — MatchPreferencesJsonConverter-kontraktet på
// den faktiska persistensvägen (riktig Postgres jsonb i job_seekers.match_preferences
// via AppDbContext; konvertern är internal i Infrastructure och testas medvetet via
// beteendet — etablerat mönster, se SearchCriteriaJsonbBackcompatTests). Spår 3 lägger
// till en 4:e dimension PreferredMunicipalities; dessa tester låser den TOLERANTA
// läsvägen + array-skrivformen (INGEN scoring — det är PR-B):
//
//   1. KRITISK tolerans: en GAMMAL rad (skriven FÖRE municipality-nyckeln fanns,
//      eller kolumnens '{}'-default) saknar "PreferredMunicipalities" → läses som TOM
//      lista, INTE en krasch (saknad nyckel → tom lista, samma mönster som de tre
//      befintliga dimensionerna).
//   2. Skalär-OCH-array-tolerans för den nya nyckeln (ReadStringOrStringArray-återbruk).
//   3. Write emitterar municipalities som array; round-trip bevarar dem (sorterad ordinal).
//
// Seedar via JobSeeker-aggregatet (EF fyller alla obligatoriska kolumner) och muterar
// sedan ENBART match_preferences-kolumnen med rå jsonb för att simulera en godtycklig
// redan-persistent form. RÖD tills MatchPreferences + konvertern bär municipality-nyckeln.
// Test-isolation: rensa job_seekers på BÅDE entry OCH exit (#300 PR-4, senior-cto-advisor;
// #352 generaliserade detta till MalformedJsonbSeedTestBase). Flera tester nedan seedar
// AVSIKTLIGT trasig MatchPreferences-jsonb (Years="five"/5.5/71 — fail-closed-
// testerna) som konvertern inte kan läsa. I [Collection("Api")] delas EN Testcontainers-DB,
// så en sådan rad poison:ar varje grann-test som gör en bred JobSeekers.ToListAsync (t.ex.
// JobAdMatchDetailEndpointTests.FindSeekerByStatedOccupation). Clean-on-entry ENSAM räcker
// inte: det SISTA trasiga-seed-testet lämnar sin rad kvar utan efterföljare som DELETE:ar den.
// Basklassens clean-on-exit gör klassen ordnings-oberoende: ingen test överlever sina egna
// toxiska rader.
[Collection("Api")]
public sealed class MatchPreferencesJsonbBackcompatTests(ApiFactory factory)
    : MalformedJsonbSeedTestBase(factory)
{
    protected override IReadOnlyList<string> TablesToClear => ["job_seekers"];

    private async Task<JobSeeker> SeedSeekerAsync(MatchPreferences? prefs, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(clock), clock).Value;
        if (prefs is not null)
            seeker.UpdateMatchPreferences(prefs, clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);
        return seeker;
    }

    // Skriver RÅ jsonb direkt i match_preferences-kolumnen (kringgår EF-mappningen)
    // för att simulera en redan-persistent rad i godtycklig form.
    private async Task SetRawMatchPreferencesAsync(
        Guid jobSeekerId, string json, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "UPDATE job_seekers SET match_preferences = @json::jsonb WHERE id = @id";
        cmd.Parameters.AddWithValue("json", json);
        cmd.Parameters.AddWithValue("id", jobSeekerId);
        await cmd.ExecuteNonQueryAsync(ct);
        await conn.CloseAsync();
    }

    // Läser match_preferences som RÅ text (verifierar Write-formen on-disk).
    private async Task<string> ReadRawMatchPreferencesAsync(Guid jobSeekerId, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var conn = (NpgsqlConnection)db.Database.GetDbConnection();
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT match_preferences::text FROM job_seekers WHERE id = @id";
        cmd.Parameters.AddWithValue("id", jobSeekerId);
        var raw = (string)(await cmd.ExecuteScalarAsync(ct))!;
        await conn.CloseAsync();
        return raw;
    }

    private async Task<MatchPreferences> ReloadPreferencesAsync(JobSeekerId id, CancellationToken ct)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reloaded = await db.JobSeekers.SingleAsync(js => js.Id == id, ct);
        return reloaded.MatchPreferences;
    }

    // ---------------------------------------------------------------
    // (1) KRITISK tolerans — gammal rad UTAN PreferredMunicipalities-nyckel
    // läses som TOM municipality-lista (inte krasch).
    // ---------------------------------------------------------------

    [Fact]
    public async Task OldRow_WithoutMunicipalitiesKey_DeserializesToEmptyMunicipalities()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);

        // En rad skriven FÖRE municipality-dimensionen infördes: bara de tre
        // ursprungliga nycklarna finns, "PreferredMunicipalities" saknas helt.
        var legacyJson = """
            {"PreferredOccupationGroups":["grp_12345"],"PreferredRegions":["stockholm_AB"],"PreferredEmploymentTypes":["et_fast"]}
            """;
        await SetRawMatchPreferencesAsync(seeker.Id.Value, legacyJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.PreferredMunicipalities.ShouldBeEmpty();
        // De tre ursprungliga dimensionerna är oförändrade (ingen regression).
        prefs.PreferredOccupationGroups.ShouldBe(["grp_12345"]);
        prefs.PreferredRegions.ShouldBe(["stockholm_AB"]);
        prefs.PreferredEmploymentTypes.ShouldBe(["et_fast"]);
    }

    [Fact]
    public async Task BareEmptyObject_DeserializesToEmptyMunicipalities()
    {
        // Kolumnens '{}'-default (befintlig rad vid ADD COLUMN) → alla nycklar
        // saknas → MatchPreferences.Empty, inkl. tom municipality-lista.
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);
        await SetRawMatchPreferencesAsync(seeker.Id.Value, "{}", ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.PreferredMunicipalities.ShouldBeEmpty();
        prefs.PreferredOccupationGroups.ShouldBeEmpty();
        prefs.PreferredRegions.ShouldBeEmpty();
        prefs.PreferredEmploymentTypes.ShouldBeEmpty();
    }

    // ---------------------------------------------------------------
    // (2) Nya nyckeln tolereras i BÅDE skalär- och array-form
    // (ReadStringOrStringArray-återbruk, default-deny för övriga former).
    // ---------------------------------------------------------------

    [Fact]
    public async Task MunicipalitiesKey_ScalarForm_ReadsAsSingleElementList()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);

        var json = """
            {"PreferredOccupationGroups":[],"PreferredRegions":[],"PreferredEmploymentTypes":[],"PreferredMunicipalities":"sthlm_kn"}
            """;
        await SetRawMatchPreferencesAsync(seeker.Id.Value, json, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.PreferredMunicipalities.ShouldBe(["sthlm_kn"]);
    }

    [Fact]
    public async Task MunicipalitiesKey_ArrayForm_ReadsAsList()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);

        var json = """
            {"PreferredOccupationGroups":[],"PreferredRegions":[],"PreferredEmploymentTypes":[],"PreferredMunicipalities":["sthlm_kn","gbg_kn"]}
            """;
        await SetRawMatchPreferencesAsync(seeker.Id.Value, json, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.PreferredMunicipalities.ShouldBe(["gbg_kn", "sthlm_kn"]); // sorterad ordinal
    }

    // ---------------------------------------------------------------
    // (3) Write emitterar municipalities som array; round-trip bevarar dem.
    // ---------------------------------------------------------------

    [Fact]
    public async Task Write_EmitsMunicipalitiesAsArray()
    {
        var ct = TestContext.Current.CancellationToken;
        var prefs = MatchPreferences.Create(
            preferredOccupationGroups: null,
            preferredRegions: null,
            preferredEmploymentTypes: null,
            preferredMunicipalities: ["sthlm_kn", "gbg_kn"]).Value;
        var seeker = await SeedSeekerAsync(prefs, ct);

        var raw = await ReadRawMatchPreferencesAsync(seeker.Id.Value, ct);

        // Nyckeln skrivs alltid (array-form). jsonb normaliserar nyckelordning
        // on-disk → bara NÄRVARO + array-formen låses här, inte ordningen.
        raw.ShouldContain("\"PreferredMunicipalities\"");
        raw.ShouldContain("sthlm_kn");
        raw.ShouldContain("gbg_kn");
    }

    [Fact]
    public async Task NewForm_WithMunicipalities_RoundTripsThroughEf()
    {
        var ct = TestContext.Current.CancellationToken;
        var prefs = MatchPreferences.Create(
            preferredOccupationGroups: ["grp_12345"],
            preferredRegions: ["stockholm_AB"],
            preferredEmploymentTypes: ["et_fast"],
            preferredMunicipalities: ["uppsala_kn", "sthlm_kn"]).Value;
        var seeker = await SeedSeekerAsync(prefs, ct);

        var reloaded = await ReloadPreferencesAsync(seeker.Id, ct);

        reloaded.PreferredOccupationGroups.ShouldBe(["grp_12345"]);
        reloaded.PreferredRegions.ShouldBe(["stockholm_AB"]);
        reloaded.PreferredEmploymentTypes.ShouldBe(["et_fast"]);
        reloaded.PreferredMunicipalities.ShouldBe(["sthlm_kn", "uppsala_kn"]); // sorterad ordinal
        reloaded.ShouldBe(prefs); // strukturell equality bevarad (inkl. municipalities)
    }

    // ===============================================================
    // STEG 3 (ADR 0079) — PreferredSkills (5th list), and the numeric years of the per-occupation
    // overlay. Same backcompat contract as municipalities: a row written before STEG 3 lacks the
    // keys → empty, never a crash.
    // ===============================================================

    [Fact]
    public async Task OldRow_WithoutSkillOrOccupationExperienceKeys_DeserializesToEmpty()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);

        // A row written before STEG 3: the four dimensions exist, but no
        // "PreferredSkills" / "PreferredOccupationExperience" keys.
        var legacyJson = """
            {"PreferredOccupationGroups":["grp_12345"],"PreferredRegions":["stockholm_AB"],"PreferredEmploymentTypes":["et_fast"],"PreferredMunicipalities":["sthlm_kn"]}
            """;
        await SetRawMatchPreferencesAsync(seeker.Id.Value, legacyJson, ct);

        var prefs = await ReloadPreferencesAsync(seeker.Id, ct);

        prefs.PreferredSkills.ShouldBeEmpty();
        prefs.PreferredOccupationExperience.ShouldBeEmpty();
        // No regression on the existing dimensions.
        prefs.PreferredOccupationGroups.ShouldBe(["grp_12345"]);
        prefs.PreferredMunicipalities.ShouldBe(["sthlm_kn"]);
    }

    [Fact]
    public async Task SkillsKey_ScalarAndArrayForm_BothTolerated()
    {
        var ct = TestContext.Current.CancellationToken;

        var scalarSeeker = await SeedSeekerAsync(null, ct);
        await SetRawMatchPreferencesAsync(scalarSeeker.Id.Value,
            """{"PreferredSkills":"skill_java"}""", ct);
        (await ReloadPreferencesAsync(scalarSeeker.Id, ct))
            .PreferredSkills.ShouldBe(["skill_java"]);

        var arraySeeker = await SeedSeekerAsync(null, ct);
        await SetRawMatchPreferencesAsync(arraySeeker.Id.Value,
            """{"PreferredSkills":["skill_spring","skill_java"]}""", ct);
        (await ReloadPreferencesAsync(arraySeeker.Id, ct))
            .PreferredSkills.ShouldBe(["skill_java", "skill_spring"]); // sorterad ordinal
    }

    // #2516 — a row that still holds the retired general years: written before the key was removed, or
    // by a container of the previous version during a release. It is read whatever the key holds, and the
    // next write of the column leaves the key out with the years per occupation intact.
    [Theory]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("71")]
    public async Task RowWithTheRetiredExperienceYearsKey_IsRead_AndTheNextWriteDropsTheKey(string retired)
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);
        await SetRawMatchPreferencesAsync(seeker.Id.Value,
            $$"""
            {"PreferredOccupationGroups":["grp_a","grp_b"],"PreferredRegions":[],"PreferredEmploymentTypes":[],"PreferredMunicipalities":[],"PreferredSkills":["sk_a"],"ExperienceYears":{{retired}},"PreferredOccupationExperience":[{"ConceptId":"grp_a","Years":4},{"ConceptId":"grp_b","Years":null}],"PreferredRemote":true}
            """, ct);
        OccupationExperience[] years = [new("grp_a", 4), new("grp_b", null)];

        var read = await ReloadPreferencesAsync(seeker.Id, ct);

        read.PreferredOccupationGroups.ShouldBe(["grp_a", "grp_b"]);
        read.PreferredSkills.ShouldBe(["sk_a"]);
        read.PreferredOccupationExperience.ShouldBe(years);
        read.PreferredRemote.ShouldBeTrue();

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            var tracked = await db.JobSeekers.SingleAsync(js => js.Id == seeker.Id, ct);
            tracked.UpdateMatchPreferences(tracked.MatchPreferences.WithSkills(["sk_z"]).Value, clock);
            await db.SaveChangesAsync(ct);
        }

        (await ReadRawMatchPreferencesAsync(seeker.Id.Value, ct)).ShouldNotContain("\"ExperienceYears\"");
        var rewritten = await ReloadPreferencesAsync(seeker.Id, ct);
        rewritten.PreferredSkills.ShouldBe(["sk_z"]);
        rewritten.PreferredOccupationExperience.ShouldBe(years);
    }

    // Default-deny on the one numeric value: a non-number, a fraction and a number outside 0..70 (which
    // the domain re-validation refuses) are corruption, so the EF read throws and nothing is coerced.
    [Theory]
    [InlineData("\"five\"")]
    [InlineData("5.5")]
    [InlineData("71")]
    public async Task OccupationYears_InACorruptForm_FailsClosed(string years)
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(null, ct);
        await SetRawMatchPreferencesAsync(seeker.Id.Value,
            $$"""{"PreferredOccupationGroups":["grp_a"],"PreferredOccupationExperience":[{"ConceptId":"grp_a","Years":{{years}}}]}""",
            ct);

        await Should.ThrowAsync<Exception>(async () =>
            await ReloadPreferencesAsync(seeker.Id, ct));
    }

    [Fact]
    public async Task NewForm_WithSkillsAndOccupationYears_RoundTripsThroughEf()
    {
        var ct = TestContext.Current.CancellationToken;
        var prefs = MatchPreferences.Create(
            preferredOccupationGroups: ["grp_12345", "grp_67890"],
            preferredRegions: ["stockholm_AB"],
            preferredEmploymentTypes: ["et_fast"],
            preferredMunicipalities: ["sthlm_kn"],
            preferredSkills: ["skill_spring", "skill_java"],
            preferredOccupationExperience:
            [
                new OccupationExperience("grp_12345", 0),
                new OccupationExperience("grp_67890", null),
            ]).Value;
        var seeker = await SeedSeekerAsync(prefs, ct);

        var reloaded = await ReloadPreferencesAsync(seeker.Id, ct);

        reloaded.PreferredSkills.ShouldBe(["skill_java", "skill_spring"]); // sorterad ordinal
        reloaded.PreferredOccupationExperience.Select(e => e.Years).ShouldBe([0, null]); // zero is not "not stated"
        reloaded.ShouldBe(prefs); // strukturell equality bevarad
    }
}
