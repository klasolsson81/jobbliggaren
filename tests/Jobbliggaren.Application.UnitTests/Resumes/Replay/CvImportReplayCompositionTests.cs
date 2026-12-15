using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Jobbliggaren.Infrastructure.Security;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

// What the replay's container holds is the bound on what a replay can do, so it is pinned from both
// sides: it builds and resolves its runner, and the services that could create a key, write, audit from
// inside an owner's scope or log are not in it.
public class CvImportReplayCompositionTests
{
    private const string ConnectionString = "Host=localhost;Port=5432;Database=replay;Username=app;Password=invented";

    private static FieldEncryptionOptions MasterKey(string? provider = "Local", string? keyBase64 = null) => new()
    {
        Provider = provider!,
        LocalMasterKeyBase64 = keyBase64 ?? Convert.ToBase64String([.. Enumerable.Range(0, 32).Select(i => (byte)i)]),
        LocalMasterKeyId = "local-v1",
    };

    private static ServiceCollection Compose()
    {
        var services = new ServiceCollection();
        services.AddCvImportReplay(ConnectionString, MasterKey());
        return services;
    }

    [Fact]
    public void TheContainer_BuildsWithValidationAndResolvesTheRunner()
    {
        using var provider = Compose().BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        provider.GetRequiredService<CvImportReplayRunner>().ShouldNotBeNull();
    }

    // The replay's chain drops the same concepts as the import: it holds the loaded artefact, as the
    // hosts' module does (#2365, K3 (A)).
    [Fact]
    public void TheContainer_HoldsTheLoadedNeverProposedConcepts()
    {
        Compose().Single(descriptor => descriptor.ServiceType == typeof(INeverProposedSkillConcepts))
            .ImplementationInstance.ShouldBeOfType<NeverProposedSkillConcepts>()
            .Contains("43Qr_j5v_RHo").ShouldBeTrue();
    }

    // The replay's deriver reads occupation names by the same head rule as the import's (#2367).
    [Fact]
    public void TheContainer_HoldsTheLoadedOccupationHeadRule()
    {
        Compose().Single(descriptor => descriptor.ServiceType == typeof(OccupationNameHeadRule))
            .ImplementationInstance.ShouldBeOfType<OccupationNameHeadRule>()
            .HeadsOf("Exempelledare, exempeltjänst/Exempelchef: exempel/1:e Exempelskötare (inom exempel)/Föreståndare exempelcamping/stugby")
            .ShouldBe(["Exempelledare", "Exempelchef", "1:e Exempelskötare", "Föreståndare exempelcamping/stugby"]);
    }

    [Theory]
    [InlineData(typeof(IUserDataKeyStore))]          // the only way to CREATE a key
    [InlineData(typeof(IBinaryFieldSealer))]
    [InlineData(typeof(IAppDbContext))]              // no Application code reaches the database
    [InlineData(typeof(FieldEncryptionSaveChangesInterceptor))]
    [InlineData(typeof(FieldDecryptionMaterializationInterceptor))]
    [InlineData(typeof(ISystemEventAuditor))]        // no scope can write an audit row
    [InlineData(typeof(ICvImportReplayAuditTrail))]  // handed to the runner, never resolved
    [InlineData(typeof(Mediator.IMediator))]
    [InlineData(typeof(Mediator.ISender))]
    [InlineData(typeof(Mediator.IPublisher))]
    [InlineData(typeof(IHostedService))]
    [InlineData(typeof(ILoggerProvider))]
    public void TheContainer_DoesNotHold(Type service)
    {
        Compose().ShouldNotContain(descriptor => descriptor.ServiceType == service);
    }

    [Fact]
    public void TheContainer_HoldsNoOptionsValidator()
    {
        // Without a host no validator runs, so the registration validates by hand; a validator
        // registered here would be a check that never executes.
        Compose().ShouldNotContain(descriptor =>
            descriptor.ServiceType.IsGenericType
            && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IValidateOptions<>));
    }

    [Fact]
    public void TheOnlyLoggerFactory_IsTheOneThatWritesNothing()
    {
        var services = Compose();

        // AddDbContext adds logging with TryAdd, so the first registration is the one that resolves.
        services.First(descriptor => descriptor.ServiceType == typeof(ILoggerFactory))
            .ImplementationInstance.ShouldBeSameAs(NullLoggerFactory.Instance);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ILoggerFactory>().ShouldBeSameAs(NullLoggerFactory.Instance);
        provider.GetRequiredService<ILogger<CvImportReplayCompositionTests>>()
            .ShouldBeOfType<NullLogger<CvImportReplayCompositionTests>>();
    }

    [Fact]
    public void TheOneContext_ReadsThroughAReadOnlySessionWithoutInterceptors()
    {
        var services = Compose();
        services.Count(descriptor => descriptor.ServiceType == typeof(AppDbContext)).ShouldBe(1);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>();
        var core = options.FindExtension<CoreOptionsExtension>().ShouldNotBeNull();

        (core.Interceptors ?? []).ShouldBeEmpty();
        core.IsSensitiveDataLoggingEnabled.ShouldBeFalse();
        core.LoggerFactory.ShouldBeSameAs(NullLoggerFactory.Instance);

        var connection = new NpgsqlConnectionStringBuilder(
            scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.GetConnectionString());
        connection.Options.ShouldBe("-c default_transaction_read_only=on");
        connection.IncludeErrorDetail.ShouldBeFalse();
        // With GSS encryption tried first, the runtime prints a line on stderr in an image without the
        // Kerberos library: a second line beside the run's one.
        connection.GssEncryptionMode.ShouldBe(GssEncryptionMode.Disable);
    }

    [Fact]
    public void TheAuditRowsConnection_IsNotPooled_HasNoErrorDetail_AndDoesNotTryGssEncryption()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            CvImportReplayRegistration.AuditConnectionString(ConnectionString));

        connection.Pooling.ShouldBeFalse();
        connection.IncludeErrorDetail.ShouldBeFalse();
        connection.GssEncryptionMode.ShouldBe(GssEncryptionMode.Disable);
        // The rows are written, so this connection carries no read-only session.
        connection.Options.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void AConnectionStringThatAlreadyCarriesSessionOptions_IsRefused()
    {
        Should.Throw<InvalidOperationException>(() => new ServiceCollection().AddCvImportReplay(
            ConnectionString + ";Options=-c default_transaction_read_only=off", MasterKey()));
    }

    // With error detail on, a database error quotes the row it failed on. Neither of the replay's two
    // connections may carry it.
    [Fact]
    public void AConnectionStringThatEnablesErrorDetail_IsRefusedForTheReadAndForTheAuditRows()
    {
        var withErrorDetail = new NpgsqlConnectionStringBuilder(ConnectionString) { IncludeErrorDetail = true }
            .ConnectionString;

        Should.Throw<InvalidOperationException>(
            () => new ServiceCollection().AddCvImportReplay(withErrorDetail, MasterKey()));
        Should.Throw<InvalidOperationException>(() => CvImportReplayRegistration.CreateAuditTrail(withErrorDetail));
    }

    [Theory]
    [InlineData("Kms", null)]
    [InlineData("Local", "")]
    [InlineData("Local", "not-base64")]
    [InlineData("Local", "AAECAwQFBgc=")]
    public void AMasterKeyTheLocalProviderCannotUse_IsRefusedBeforeAnythingIsComposed(string provider, string? keyBase64)
    {
        var services = new ServiceCollection();

        Should.Throw<InvalidOperationException>(
            () => services.AddCvImportReplay(ConnectionString, MasterKey(provider, keyBase64)));
        services.ShouldBeEmpty();
    }
}
