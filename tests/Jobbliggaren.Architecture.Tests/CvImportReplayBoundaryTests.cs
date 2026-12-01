using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Infrastructure.Security;
using Shouldly;

namespace Jobbliggaren.Architecture.Tests;

/// <summary>
/// The boundaries of the counts-only replay of the CV import (#2365, ADR 0197). The replay is the one
/// path that decrypts stored originals across users, so who may reach it, and who may open an original
/// at all, is pinned by exact membership: a new consumer fails here by name instead of passing a rule.
///
/// <para>The sweeps read IL dependencies over every production assembly, so a type that resolves the
/// opener from a scope instead of taking it in a constructor is seen too. Compiler-generated types
/// (an async method's state machine) are folded into the type that declares them.</para>
/// </summary>
public class CvImportReplayBoundaryTests
{
    private const string ApplicationReplay = "Jobbliggaren.Application.Resumes.Replay";
    private const string InfrastructureReplay = "Jobbliggaren.Infrastructure.Resumes.Replay";

    private const string ConcreteAuditor = "Jobbliggaren.Infrastructure.Auditing.SystemEventAuditor";

    private static readonly string Opener = typeof(IBinaryFieldOpener).FullName!;
    private static readonly string Warmer = typeof(ExistingDataKeyWarmer).FullName!;

    [Fact]
    public void IBinaryFieldOpener_IsUsedByTheTwoDownloadsAndTheReplaysOwnerSession_AndByNothingElse()
    {
        DependantsOf(Opener).ShouldBe(
        [
            "Jobbliggaren.Application.Resumes.Queries.DownloadResumeFile.DownloadParsedResumeOriginalQueryHandler",
            "Jobbliggaren.Application.Resumes.Queries.DownloadResumeFile.DownloadResumeOriginalQueryHandler",
            "Jobbliggaren.Application.Resumes.Queries.DownloadResumeFile.ResumeOriginalReader",
            "Jobbliggaren.Infrastructure.DependencyInjection",
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportOwnerSession",
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayRegistration",
            "Jobbliggaren.Infrastructure.Security.BinaryFieldOpener",
        ]);
    }

    // The warmer is the replay's only way to a key, and it cannot create one. A second caller would be
    // a second path that reads across owners.
    [Fact]
    public void ExistingDataKeyWarmer_IsUsedByTheReplaysOwnerSessionAndItsRegistration_AndByNothingElse()
    {
        DependantsOf(Warmer).ShouldBe(
        [
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportOwnerSession",
            "Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayRegistration",
        ]);
    }

    [Theory]
    [InlineData(ApplicationReplay)]
    [InlineData(InfrastructureReplay)]
    public void TheReplay_IsReachedFromTheMigrateModeAndFromNoHost(string replayNamespace)
    {
        var outside = DependantsOf(replayNamespace)
            .Where(type => !type.StartsWith(ApplicationReplay + ".", StringComparison.Ordinal)
                && !type.StartsWith(InfrastructureReplay + ".", StringComparison.Ordinal))
            .ToList();

        // No type of the Api, of the Worker, or of any other part of Application and Infrastructure:
        // the replay is not a job, not a hosted service, and has no endpoint.
        outside.ShouldAllBe(type => type.StartsWith("Jobbliggaren.Migrate.CvImportReplay", StringComparison.Ordinal));

        // The vacuity guard: the mode does reach it, so the sweep sees a dependency when there is one.
        outside.ShouldContain("Jobbliggaren.Migrate.CvImportReplayMode");
    }

    [Fact]
    public void TheReplaysTypes_AreNoHostedServiceAndNoMediatorMessageOrHandler()
    {
        var replayTypes = ProductionAssemblies.ReflectedTypes()
            .Where(type => type.Namespace is { } ns
                && (ns.StartsWith(ApplicationReplay, StringComparison.Ordinal)
                    || ns.StartsWith(InfrastructureReplay, StringComparison.Ordinal)))
            .ToList();

        replayTypes.ShouldNotBeEmpty();

        var offenders = replayTypes
            .Where(type => type.GetInterfaces().Any(i =>
                i.FullName is { } name
                && (name.StartsWith("Mediator.", StringComparison.Ordinal)
                    || name == "Microsoft.Extensions.Hosting.IHostedService")))
            .Select(type => type.FullName)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    // The replay's audit rows are written through a context without the field-encryption
    // interceptors. That is correct only while an audit row has no encrypted field.
    [Fact]
    public void AnAuditRow_HasNoEncryptedField()
    {
        EncryptedFieldRegistry.TryGetEncryptedProperties(typeof(AuditLogEntry), out _).ShouldBeFalse();
        EncryptedFieldRegistry.TryGetJsonSerializedFields(typeof(AuditLogEntry), out _).ShouldBeFalse();
    }

    // Migrate reaches the auditor only through the replay's audit trail in Infrastructure. A mode that
    // took the auditor itself could write an audit row from a scope that holds an owner's key.
    [Fact]
    public void Migrate_DoesNotUseTheSystemEventAuditorItself()
    {
        // The audit trail builds the concrete auditor, so the sweep names the type as well as its port.
        ProductionAssemblies.Migrate.ArchTypes()
            .That()
            .HaveDependencyOnAny(typeof(ISystemEventAuditor).FullName!, ConcreteAuditor)
            .GetTypes()
            .ShouldBeEmpty();

        // The vacuity guard for the sweep above: the same sweep finds the audit trail in Infrastructure.
        ProductionAssemblies.Infrastructure.ArchTypes()
            .That()
            .HaveDependencyOnAny(typeof(ISystemEventAuditor).FullName!, ConcreteAuditor)
            .GetTypes()
            .Select(DeclaringName)
            .ShouldContain("Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayAuditTrail");
    }

    private static List<string> DependantsOf(string typeOrNamespace) =>
        [.. ProductionAssemblies.All
            .SelectMany(assembly => assembly.ArchTypes().That().HaveDependencyOn(typeOrNamespace).GetTypes())
            .Select(DeclaringName)
            .Where(name => name != typeOrNamespace)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    private static string DeclaringName(Type type)
    {
        var outermost = type;
        while (outermost.DeclaringType is { } declaring)
            outermost = declaring;
        return outermost.FullName!;
    }
}
