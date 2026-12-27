using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyWatches;

/// <summary>
/// One Active ad per register company. Only a company with an Active ad is a member of a Branschbevakning
/// (ADR 0216), so a test about any other property of the member set gives every company it seeds an ad, the
/// ones it expects to be left out included: then the property under test is what leaves them out.
///
/// <para>
/// Bulk-inserted for convenience. The state, an Active ad that carries an org.nr, is the one the ingest writes
/// through <c>JobAd.Import</c>. It is dated before every clock the tests run on, so that no scan window reaches it.
/// </para>
/// </summary>
internal static class MemberAds
{
    /// <summary>Gives every register company whose org.nr starts with <paramref name="orgNrPrefix"/>, and
    /// which has no ad yet, one Active ad.</summary>
    internal static async Task SeedOnePerCompanyAsync(
        IServiceProvider services, CancellationToken ct, string orgNrPrefix = "")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO job_ads (
                id, title, company_name, description, url, source, external_source, external_id,
                raw_payload, status, published_at, expires_at, created_at, remote, organization_number)
            SELECT gen_random_uuid(), 'Roll', r.company_name, 'beskrivning',
                   'https://example.com/jobs/' || r.organization_number, 'Platsbanken', 'Platsbanken',
                   'member-ad-' || r.organization_number, jsonb_build_object(), 'Active',
                   '2026-01-01T00:00:00Z', now() + interval '60 days', '2026-01-01T00:00:00Z', false,
                   r.organization_number
            FROM company_register r
            WHERE r.organization_number LIKE {0} || '%'
              AND NOT EXISTS (SELECT 1 FROM job_ads j WHERE j.organization_number = r.organization_number);
            """,
            [orgNrPrefix], ct);
    }

    /// <summary>Removes every ad that carries an org.nr. The test classes share a database and use the same made-up
    /// org.nr, so an ad another class left behind would decide who is a member here.</summary>
    internal static async Task DeleteAsync(IServiceProvider services, CancellationToken ct)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM job_ads WHERE organization_number IS NOT NULL;", ct);
    }
}
