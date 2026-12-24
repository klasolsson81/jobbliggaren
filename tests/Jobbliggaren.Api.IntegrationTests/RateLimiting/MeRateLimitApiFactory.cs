using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Security;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace Jobbliggaren.Api.IntegrationTests.RateLimiting;

/// <summary>
/// Dedikerad factory för MeRateLimitTests (Pre-4 STEG 5 — TD-87 + TD-92).
/// Behöver:
/// - Aggressiva limits (3/60s) på de tre nya "me"-policyerna (MeListRead,
///   JobAdStatusBatch, MeWrite) för test-snabbhet — annars krävs 40-60+
///   sekventiella anrop för att trigga 429.
///
/// Egen Postgres + Redis Testcontainer (cold-start ~16s) — acceptabelt för
/// isolerat test-flöde. Speglar ListReadRateLimitApiFactory exakt.
/// </summary>
public sealed class MeRateLimitApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();
    private readonly RedisBoundaryFixture _redisBoundary = new();

    private string _postgresCs = string.Empty;
    private string _redisCs = string.Empty;
    private RedisTestEnvironment? _redisEnvironment;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();
            services.AddDbContext<AppDbContext>(options =>
                options
                    .UseNpgsql(_postgresCs,
                        npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
                    .UseSnakeCaseNamingConvention()
                    .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));

            services.RemoveAll<DbContextOptions<AppIdentityDbContext>>();
            services.RemoveAll<AppIdentityDbContext>();
            services.AddDbContext<AppIdentityDbContext>(options =>
                options.UseNpgsql(_postgresCs, npgsql =>
                {
                    npgsql.MigrationsAssembly(typeof(AppIdentityDbContext).Assembly.FullName);
                    npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "identity");
                }).ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));

        });
    }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redisBoundary.InitializeAsync().AsTask());

        _postgresCs = _postgres.GetConnectionString();
        _redisCs = _redisBoundary.OptionsFor(_redisBoundary.Persistent, RedisBoundaryFixture.ApiPersistent).ToString(true);

        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", _postgresCs);
        _redisEnvironment = new RedisTestEnvironment(_redisCs, _redisBoundary.OptionsFor(_redisBoundary.Volatile, RedisBoundaryFixture.ApiVolatile).ToString(true));

        // De tre nya "me"-policyerna aggressiva för test-snabbhet (TD-87 + TD-92).
        // MeListRead: GET /api/v1/me/profile m.fl. — partition UserId (claim "sub").
        Environment.SetEnvironmentVariable("RateLimiting__MeListRead__PermitLimit", "3");
        Environment.SetEnvironmentVariable("RateLimiting__MeListRead__WindowSeconds", "60");
        // JobAdStatusBatch: POST /api/v1/me/job-ad-status — dual partition
        // (sub→user:-bucket, annars→ip:-bucket). TD-87 kritisk anonym-skydds-yta.
        Environment.SetEnvironmentVariable("RateLimiting__JobAdStatusBatch__PermitLimit", "3");
        Environment.SetEnvironmentVariable("RateLimiting__JobAdStatusBatch__WindowSeconds", "60");
        // MeWrite: POST/DELETE saved-job-ads + DELETE recent-searches —
        // partition UserId (claim "sub").
        Environment.SetEnvironmentVariable("RateLimiting__MeWrite__PermitLimit", "3");
        Environment.SetEnvironmentVariable("RateLimiting__MeWrite__WindowSeconds", "60");
        Environment.SetEnvironmentVariable("RateLimiting__ResumeReview__PermitLimit", "2");
        Environment.SetEnvironmentVariable("RateLimiting__ResumeReview__WindowSeconds", "60");

        using var scope = Services.CreateScope();
        // F6 P4 — pg_trgm krävs av F6P4aJobAdTrigramIndexes (se ApiFactory).
        var appDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await appDb.Database.ExecuteSqlRawAsync("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
        await appDb.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<AppIdentityDbContext>().Database.MigrateAsync();
    }

    public new async ValueTask DisposeAsync()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", null);
        _redisEnvironment?.Dispose();
        Environment.SetEnvironmentVariable("RateLimiting__MeListRead__PermitLimit", null);
        Environment.SetEnvironmentVariable("RateLimiting__MeListRead__WindowSeconds", null);
        Environment.SetEnvironmentVariable("RateLimiting__JobAdStatusBatch__PermitLimit", null);
        Environment.SetEnvironmentVariable("RateLimiting__JobAdStatusBatch__WindowSeconds", null);
        Environment.SetEnvironmentVariable("RateLimiting__MeWrite__PermitLimit", null);
        Environment.SetEnvironmentVariable("RateLimiting__MeWrite__WindowSeconds", null);
        Environment.SetEnvironmentVariable("RateLimiting__ResumeReview__PermitLimit", null);
        Environment.SetEnvironmentVariable("RateLimiting__ResumeReview__WindowSeconds", null);

        await Task.WhenAll(_postgres.StopAsync(), _redisBoundary.DisposeAsync().AsTask());
        await base.DisposeAsync();
    }
}

[CollectionDefinition("MeRateLimit")]
public sealed class MeRateLimitFixtureGroup : ICollectionFixture<MeRateLimitApiFactory>;
