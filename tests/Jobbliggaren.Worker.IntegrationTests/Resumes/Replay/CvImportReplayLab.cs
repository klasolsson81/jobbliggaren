using System.Security.Cryptography;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Commands.ImportResume;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Jobs.ParsedResumeRetention;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Jobbliggaren.Infrastructure.Security;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Resumes.Replay;

/// <summary>
/// The replay's tests get a database of their own (the collection below has its own
/// <see cref="WorkerTestFixture"/>): they seed the taxonomy and delete whole tables between cases, which
/// the serial Worker collection's shared database must not see.
///
/// <para>The collection does not run beside any other: one of its tests redirects the process's
/// console to read what the replay prints, and one measures the replay process's memory.</para>
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CvImportReplayFixtureGroup : ICollectionFixture<WorkerTestFixture>
{
    public const string Name = "CvImportReplay";
}

/// <summary>
/// Arranges stored originals for the replay's tests <b>through production's own writers</b>
/// (AGENTS.md §5 <c>Tests:</c>): a job seeker registers through the aggregate, its key is created by
/// <c>IUserDataKeyStore</c> on first use, and every original is written by the real
/// <see cref="ImportResumeCommandHandler"/> over the real extractor, segmenter, deriver and skill
/// resolver, so the proposal columns the replay compares with are what an import stores.
///
/// <para>The one thing the lab controls is the clock: the replay's cohort is a fixed past instant
/// (<see cref="CvImportReplayPolicy.Cutoff"/>), so an import stamped with today's date is outside it.
/// The actor that puts a file inside the cohort is the clock at the time of its upload.</para>
///
/// <para>Every value in every file is invented.</para>
/// </summary>
internal sealed class CvImportReplayLab(WorkerTestFixture fixture) : IAsyncDisposable
{
    // The chain's services for the imports this lab makes, built once: the skill index alone holds some
    // twenty thousand concepts.
    private ServiceProvider? _importChain;

    internal const string Sentinel = "SENTINEL-CV-TEXT-7731";

    // The repo's synthetic personnummer: it passes the date and Luhn gates and belongs to no one.
    internal const string SyntheticPersonnummer = "811218-9876";

    internal static readonly DateTimeOffset BeforeCutoff = CvImportReplayPolicy.Cutoff.AddDays(-10);

    private static readonly string[] SkillLines =
        ["KOMPETENSER", "C#", "PostgreSQL", "TypeScript", "SQL", "Git", "Docker", "Scrum"];

    private const string DegreeWithASkill = "Civilingenjör, datateknik - Exempelhögskolan";
    private const string DegreeWithoutASkill = "Civilingenjör - Exempelhögskolan";

    /// <summary>A CV whose skills section is read and resolves, with the sentinel in its profile.</summary>
    internal static byte[] CvWithSkills { get; } = CvPdfFixtures.HeadingsInPlace(
        [.. CvPdfFixtures.DeveloperThenWarehouseCv.SelectMany(line =>
            line == "PROFIL" ? new[] { line, $"Projektkod {Sentinel}." } : [line])]);

    /// <summary>The same CV without its skills section: nothing to read there, at import or now.</summary>
    internal static byte[] CvWithoutSkills { get; } = CvPdfFixtures.HeadingsInPlace(
        [.. CvPdfFixtures.DeveloperThenWarehouseCv.Where(line => !SkillLines.Contains(line))]);

    /// <summary>The same CV with a personnummer in its text, which the import flags.</summary>
    internal static byte[] CvWithPersonnummer { get; } = CvPdfFixtures.HeadingsInPlace(
        [.. CvPdfFixtures.DeveloperThenWarehouseCv.SelectMany(line =>
            line == "Göteborg" ? new[] { line, $"Personnummer {SyntheticPersonnummer}" } : [line])]);

    /// <summary>The same CV whose one skill resolves to a concept that is never proposed (K3 (A)), and whose
    /// jobs and education name no skill for the reserve (ADR 0210) to find.</summary>
    internal static byte[] CvWithOnlyANeverProposedSkill { get; } =
        CvPdfFixtures.HeadingsInPlace(WithSkills("politik"));

    /// <summary>The same with a skill in its degree, which the reserve finds.</summary>
    internal static byte[] CvWithOnlyANeverProposedSkillAndOneInItsDegree { get; } = CvPdfFixtures.HeadingsInPlace(
        [.. WithSkills("politik").Select(line => line == DegreeWithoutASkill ? DegreeWithASkill : line)]);

    /// <summary>The same CV with one skill that is proposed and one that never is.</summary>
    internal static byte[] CvWithASkillAndANeverProposedSkill { get; } =
        CvPdfFixtures.HeadingsInPlace(WithSkills("C#", "politik"));

    /// <summary>The same, where the concept that is never proposed sorts after the one that is.</summary>
    internal static byte[] CvWithASkillAndALaterSortingNeverProposedSkill { get; } =
        CvPdfFixtures.HeadingsInPlace(WithSkills("C#", "jiddisch"));

    /// <summary>The same CV with one job, a religious office, and an education that names no occupation:
    /// nothing the import may propose (#2365).</summary>
    internal static byte[] CvWithOnlyAReligiousOffice { get; } = CvPdfFixtures.HeadingsInPlace(
    [
        "Anna Andersson", "anna.andersson@example.com", "Göteborg",
        "ARBETSLIVSERFARENHET", "Kyrkoherde - Exempelbolaget AB", "2018 - 2026",
        "KOMPETENSER", "C#", "SQL",
    ]);

    private static string[] WithSkills(params string[] skills) =>
    [
        .. CvPdfFixtures.DeveloperThenWarehouseCv
            .Where(line => line == SkillLines[0] || !SkillLines.Contains(line))
            .Select(line => line == DegreeWithASkill ? DegreeWithoutASkill : line)
            .SelectMany(line => line == SkillLines[0] ? [line, .. skills] : new[] { line }),
    ];

    internal FieldEncryptionOptions FieldEncryption { get; } = new()
    {
        Provider = "Local",
        LocalMasterKeyBase64 = WorkerTestFixture.TestMasterKeyBase64,
        LocalMasterKeyId = "local-v1",
    };

    internal string ConnectionString => fixture.ConnectionString;

    /// <summary>The replay's own container, composed as the Migrate mode composes it.</summary>
    internal ServiceProvider BuildReplay(Action<IServiceCollection>? overrides = null)
    {
        var services = new ServiceCollection().AddCvImportReplay(fixture.ConnectionString, FieldEncryption);
        overrides?.Invoke(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    internal Task<CvImportReplayRecord> RunAsync(ServiceProvider replay, CancellationToken ct) =>
        replay.GetRequiredService<CvImportReplayRunner>().RunAsync(
            Commit, CvImportReplayRegistration.CreateAuditTrail(fixture.ConnectionString), ct);

    internal static StatedReleaseCommit Commit =>
        StatedReleaseCommit.TryParse("d93236624", out var commit)
            ? commit
            : throw new InvalidOperationException("The test commit must parse.");

    /// <summary>Empties the tables the replay reads and seeds the taxonomy through the real seeder.</summary>
    internal async Task ResetAsync(CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM resume_files;
            DELETE FROM parsed_resumes;
            DELETE FROM user_data_keys;
            DELETE FROM job_seekers;
            DELETE FROM audit_log WHERE aggregate_type = 'System.CvImportReplay';
            """,
            ct);

        var seeder = ActivatorUtilities.CreateInstance<TaxonomySnapshotSeeder>(fixture.Services);
        await seeder.StartAsync(ct);
    }

    internal async Task<(Guid UserId, JobSeekerId Id)> SeedOwnerAsync(CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(clock), clock).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);
        return (seeker.UserId, seeker.Id);
    }

    /// <summary>
    /// One upload through the real import handler, stamped at <paramref name="uploadedAt"/>. The chain's
    /// ports are the replay container's own registrations, which CvImportChainRegistrationParityTests
    /// holds equal to the hosts'.
    /// </summary>
    internal async Task<ParsedResumeId> ImportAsync(
        (Guid UserId, JobSeekerId Id) owner,
        byte[] file,
        CancellationToken ct,
        bool acknowledgePersonnummer = false,
        DateTimeOffset? uploadedAt = null)
    {
        var chain = _importChain ??= BuildReplay();
        using var scope = fixture.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(uploadedAt ?? BeforeCutoff);

        // What FieldEncryptionKeyPrefetchBehavior does for the import command: set the owner and warm
        // (on first use: create) the owner's key.
        services.GetRequiredService<ICurrentDataOwner>().SetOwner(owner.Id);
        var dek = await services.GetRequiredService<IUserDataKeyStore>().GetOrCreateDataKeyAsync(owner.Id, ct);
        CryptographicOperations.ZeroMemory(dek);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(owner.UserId);
        var correlation = Substitute.For<ICorrelationIdProvider>();
        correlation.Current.Returns(Guid.NewGuid());
        var deriver = chain.GetRequiredService<IOccupationCodeDeriver>();

        var handler = new ImportResumeCommandHandler(
            db,
            currentUser,
            clock,
            chain.GetRequiredService<ICvTextExtractor>(),
            chain.GetRequiredService<ICvLayoutAnalyzer>(),
            chain.GetRequiredService<IResumeSegmenter>(),
            deriver,
            new OccupationExperienceDeriver(deriver, clock),
            chain.GetRequiredService<ISkillResolver>(),
            chain.GetRequiredService<INeverProposedSkillConcepts>(),
            chain.GetRequiredService<ICvParsingLexicon>(),
            services.GetRequiredService<IBinaryFieldSealer>(),
            correlation,
            Substitute.For<IRequestContextProvider>());

        var result = await handler.Handle(
            new ImportResumeCommand("cv.pdf", CvPdfFixtures.ContentType, file, acknowledgePersonnummer), ct);
        result.IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);

        return new ParsedResumeId(result.Value.ParsedResumeId);
    }

    /// <summary>
    /// What the import before PR #2392 stored for <paramref name="file"/>, rebuilt from its live parts:
    /// the Skills items the chain reads, resolved by the chain's resolver and not filtered, serialised by
    /// the column's own converter. That import is retired; today's writer stores no such concept
    /// (SkillProposalBoundaryTests, CvImportAnalysisNeverProposedSkillsTests,
    /// ImportResumeCommandHandlerTests, ImportNeverProposedSkillsTests).
    /// </summary>
    internal async Task<(IReadOnlyList<string> ConceptIds, string Json)> ProposalsOfTheImportBeforeTheFilterAsync(
        byte[] file, CancellationToken ct)
    {
        var chain = _importChain ??= BuildReplay();
        var analysis = await chain.GetRequiredService<CvImportAnalysis>().AnalyzeAsync(file, CvFileKind.Pdf, ct);
        var unfiltered = chain.GetRequiredService<ISkillResolver>()
            .ResolveDetailed(analysis.Content.Skills, ct)
            .Select(skill => new ProposedSkill(skill.ConceptId, skill.Label))
            .ToList();

        return ([.. unfiltered.Select(skill => skill.ConceptId)], SerialiseAsTheColumnDoes("_skillProposals", unfiltered));
    }

    /// <summary>
    /// What an import before the rule of #2365 stored for a CV with these roles, rebuilt from the live
    /// deriver, which still reads a religious office for the bransch picker. Today's import stores none
    /// (OccupationProposalBoundaryTests, CvImportAnalysisTests, ImportNeverProposedOccupationsTests).
    /// </summary>
    internal async Task<List<ProposedOccupation>> OccupationProposalsBeforeTheRuleAsync(
        IReadOnlyList<string> roles, CancellationToken ct)
    {
        var chain = _importChain ??= BuildReplay();
        var derived = await chain.GetRequiredService<IOccupationCodeDeriver>().DeriveManyAsync(roles, ct);

        return [.. derived.Candidates.Select(c =>
            new ProposedOccupation(c.OccupationGroupConceptId, c.OccupationGroupLabel, c.MatchedOn))];
    }

    internal Task StoreOccupationProposalsAsync(
        ParsedResumeId parsed, List<ProposedOccupation> proposals, CancellationToken ct) =>
        ExecuteAsync(
            "UPDATE parsed_resumes SET occupation_proposals = {1}::jsonb WHERE id = {0}", ct,
            parsed.Value, SerialiseAsTheColumnDoes("_occupationProposals", proposals));

    /// <summary>The value the column's own EF converter writes, by the property that maps it.</summary>
    internal string SerialiseAsTheColumnDoes(string property, object proposals)
    {
        using var scope = fixture.Services.CreateScope();
        var converter = scope.ServiceProvider.GetRequiredService<AppDbContext>().Model
            .FindEntityType(typeof(ParsedResume)).ShouldNotBeNull()
            .FindProperty(property).ShouldNotBeNull()
            .GetValueConverter().ShouldNotBeNull();

        return converter.ConvertToProvider(proposals).ShouldBeOfType<string>();
    }

    internal Task StoreSkillProposalsAsync(ParsedResumeId parsed, string json, CancellationToken ct) =>
        ExecuteAsync("UPDATE parsed_resumes SET skill_proposals = {1}::jsonb WHERE id = {0}", ct, parsed.Value, json);

    /// <summary>The concept ids of the stored proposals, in the order they are stored.</summary>
    internal async Task<IReadOnlyList<string>> StoredSkillConceptIdsAsync(ParsedResumeId parsed, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database
            .SqlQueryRaw<string>(
                "SELECT skill_proposals::text AS \"Value\" FROM parsed_resumes WHERE id = {0}", parsed.Value)
            .SingleAsync(ct);

        using var document = JsonDocument.Parse(stored);
        return [.. document.RootElement.EnumerateArray().Select(item => item.GetProperty("conceptId").GetString()!)];
    }

    internal async Task<ResumeFileId> FileOfAsync(ParsedResumeId parsed, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ResumeFiles
            .AsNoTracking()
            .Where(file => file.ParsedResumeId == parsed)
            .Select(file => file.Id)
            .SingleAsync(ct);
    }

    /// <summary>
    /// The cohort statement's own predicate over one stored value per probe, in one statement. Nothing
    /// is stored: the values are bound, and the statement reads no table.
    /// </summary>
    internal async Task<Dictionary<string, bool>> OfferedAsync(
        string column, string predicate, string parameter,
        string[] probes, string[] storedValues, object neverProposed, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT p.probe, {predicate}
            FROM (SELECT bound.probe, bound.stored::jsonb AS {column}
                  FROM unnest(@probes, @stored) AS bound(probe, stored)) p
            """;
        command.Parameters.AddWithValue("probes", probes);
        command.Parameters.AddWithValue("stored", storedValues);
        command.Parameters.Add(new NpgsqlParameter(parameter, NpgsqlDbType.Array | NpgsqlDbType.Text)
        {
            Value = neverProposed,
        });

        var offered = new Dictionary<string, bool>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            offered.Add(reader.GetString(0), reader.GetBoolean(1));

        return offered;
    }

    /// <summary>
    /// The name and type of every column the cohort statement hands the process, read from PostgreSQL's
    /// row description with the statement's own parameters bound.
    /// </summary>
    internal async Task<List<(string Name, Type Type)>> CohortColumnsAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = CvImportReplaySql.Cohort;
        command.Parameters.AddWithValue(CvImportReplaySql.CutoffParameter, CvImportReplayPolicy.Cutoff.ToUniversalTime());
        command.Parameters.AddWithValue(CvImportReplaySql.DiscardedParameter, ParsedResumeStatus.Discarded.Name);
        command.Parameters.AddWithValue(
            CvImportReplaySql.NeverProposedSkillsParameter, NeverProposedSkillConceptsLoader.LoadConceptIds());
        command.Parameters.AddWithValue(
            CvImportReplaySql.NeverProposedOccupationsParameter, ProposableOccupations.NeverProposedGroups.ToArray());

        await using var reader = await command.ExecuteReaderAsync(ct);

        return [.. Enumerable.Range(0, reader.FieldCount).Select(i => (reader.GetName(i), reader.GetFieldType(i)))];
    }

    /// <summary><c>JobSeeker.SoftDelete</c>: the owner has asked for the account to be deleted.</summary>
    internal async Task SoftDeleteOwnerAsync(JobSeekerId owner, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = await db.JobSeekers.SingleAsync(js => js.Id == owner, ct);
        seeker.SoftDelete(scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The real retention sweep, run as if the date were <paramref name="now"/>.</summary>
    internal async Task RunRetentionSweepAsync(DateTimeOffset now, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        await ActivatorUtilities
            .CreateInstance<ParsedResumeRetentionJob>(scope.ServiceProvider, (IDateTimeProvider)new FixedClock(now))
            .RunAsync(ct);
    }

    internal async Task ExecuteAsync(string sql, CancellationToken ct, params object[] parameters)
    {
        using var scope = fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(sql, parameters, ct);
    }

    internal async Task<int> CountAsync(string table, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
#pragma warning disable EF1002 // The table name is a literal of the calling test, never input.
        return await db.Database.SqlQueryRaw<int>($"SELECT count(*)::int AS \"Value\" FROM {table}").SingleAsync(ct);
#pragma warning restore EF1002
    }

    internal async Task<List<byte[]>> SealedContentOfAsync(JobSeekerId owner, CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ResumeFiles
            .AsNoTracking()
            .Where(f => f.JobSeekerId == owner)
            .Select(f => f.SealedContent)
            .ToListAsync(ct);
    }

    /// <summary>The replay's audit rows, oldest first: event type and stored payload.</summary>
    internal async Task<List<(string EventType, string Payload)>> ReplayAuditRowsAsync(CancellationToken ct)
    {
        using var scope = fixture.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogEntries
            .AsNoTracking()
            .Where(a => a.AggregateType == CvImportReplayStarted.AggregateTypeName)
            .OrderBy(a => a.OccurredAt).ThenBy(a => a.EventType == CvImportReplayStarted.EventTypeName ? 0 : 1)
            .Select(a => new { a.EventType, a.Payload })
            .ToListAsync(ct);
        return [.. rows.Select(r => (r.EventType, r.Payload ?? string.Empty))];
    }

    public async ValueTask DisposeAsync()
    {
        if (_importChain is not null)
            await _importChain.DisposeAsync();
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
