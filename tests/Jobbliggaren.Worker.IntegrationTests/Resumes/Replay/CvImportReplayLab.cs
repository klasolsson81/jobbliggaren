using System.Security.Cryptography;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Commands.ImportResume;
using Jobbliggaren.Application.Resumes.Jobs.ParsedResumeRetention;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Jobbliggaren.Infrastructure.Security;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
            services.GetRequiredService<IBinaryFieldSealer>(),
            correlation,
            Substitute.For<IRequestContextProvider>());

        var result = await handler.Handle(
            new ImportResumeCommand("cv.pdf", CvPdfFixtures.ContentType, file, acknowledgePersonnummer), ct);
        result.IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);

        return new ParsedResumeId(result.Value.ParsedResumeId);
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
