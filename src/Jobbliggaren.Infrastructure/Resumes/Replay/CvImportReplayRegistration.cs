using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Import;
using Jobbliggaren.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// The whole container of the counts-only replay of the CV import (#2365, ADR 0197). It is composed
/// from nothing and never from a host's module, so what a replay can do is what is listed here.
///
/// <para>What is absent is the design: no <c>IUserDataKeyStore</c> (the only way to create a key), no
/// sealer, no <c>IAppDbContext</c>, no field-encryption interceptor, no auditor, no Mediator, no hosted
/// service, and no logger provider (CvImportReplayCompositionTests). The one context reads through a
/// session that starts every transaction read-only. That setting is a guard against an accidental
/// write, not a boundary: the role itself may write.</para>
/// </summary>
public static class CvImportReplayRegistration
{
    internal const string ReadOnlySession = "-c default_transaction_read_only=on";

    public static IServiceCollection AddCvImportReplay(
        this IServiceCollection services, string appConnectionString, FieldEncryptionOptions fieldEncryption)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(fieldEncryption);

        var readOnlyConnectionString = ReadOnlyConnectionString(appConnectionString);
        EnsureValid(fieldEncryption);

        // First, so that nothing registered below can bring a logger provider in.
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(readOnlyConnectionString)
            .UseSnakeCaseNamingConvention()
            .UseLoggerFactory(NullLoggerFactory.Instance));

        // Constructed here: a master key the provider refuses stops the run before its start row.
        services.AddSingleton<IDataKeyProvider>(new LocalDataKeyProvider(
            Options.Create(fieldEncryption), NullLogger<LocalDataKeyProvider>.Instance));
        services.AddSingleton<IBinaryFieldEncryptor, BinaryFieldEncryptor>();
        services.AddScoped<ScopedUserDataKeyCache>();
        services.AddScoped<ICurrentDataOwner, CurrentDataOwner>();
        services.AddScoped<IBinaryFieldOpener, BinaryFieldOpener>();
        services.AddScoped<ExistingDataKeyWarmer>();

        services.AddCvParsing();
        services.AddTextAnalysis();
        services.AddCvImportChain();
        services.AddSingleton<CvImportAnalysis>();

        services.AddSingleton<ICvImportReplayPreflight, CvImportReplayPreflight>();
        services.AddSingleton<ICvImportReplayCohort, CvImportReplayCohort>();
        services.AddSingleton<ICvImportReplayOwnerReplayer, CvImportOwnerReplayer>();
        services.AddScoped<CvImportOwnerSession>();
        services.AddSingleton<CvImportReplayRunner>();

        return services;
    }

    /// <summary>The writer of a run's two audit rows. Deliberately not a service: see
    /// <see cref="ICvImportReplayAuditTrail"/>.</summary>
    public static ICvImportReplayAuditTrail CreateAuditTrail(string appConnectionString) =>
        new CvImportReplayAuditTrail(AuditConnectionString(appConnectionString));

    internal static string AuditConnectionString(string appConnectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(appConnectionString)
        {
            // Not pooled: the connection that may write is closed when its one row is written.
            Pooling = false,
            ApplicationName = "jbl-cv-import-replay-audit",
            GssEncryptionMode = GssEncryptionMode.Disable,
        };
        RefuseErrorDetail(builder);

        return builder.ConnectionString;
    }

    internal static string ReadOnlyConnectionString(string appConnectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(appConnectionString);
        if (!string.IsNullOrEmpty(builder.Options))
            throw new InvalidOperationException("The connection string already carries session options.");

        RefuseErrorDetail(builder);

        builder.Options = ReadOnlySession;
        builder.ApplicationName = "jbl-cv-import-replay";
        // Npgsql otherwise tries GSS encryption first, and on an image without the Kerberos library the
        // runtime prints that it could not load it, on stderr and outside every logger. Measured in the
        // service's container on 2026-12-01.
        builder.GssEncryptionMode = GssEncryptionMode.Disable;
        return builder.ConnectionString;
    }

    // With error detail on, a database error quotes the row it failed on.
    private static void RefuseErrorDetail(NpgsqlConnectionStringBuilder builder)
    {
        if (builder.IncludeErrorDetail)
            throw new InvalidOperationException("The connection string enables error detail.");
    }

    // The checks AddPersistence makes for a host, made here by hand: without a host no options
    // validator runs.
    private static void EnsureValid(FieldEncryptionOptions fieldEncryption)
    {
        if (!string.IsNullOrWhiteSpace(fieldEncryption.Provider)
            && !string.Equals(
                fieldEncryption.Provider, FieldEncryptionOptions.LocalProvider, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The field-encryption provider is not the local one.");
        }

        if (new FieldEncryptionOptionsValidator().Validate(name: null, fieldEncryption).Failed)
            throw new InvalidOperationException("The field-encryption master key is not usable.");
    }
}
