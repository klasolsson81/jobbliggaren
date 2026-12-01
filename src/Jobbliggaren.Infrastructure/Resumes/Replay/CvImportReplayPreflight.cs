using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// The instrument check of the replay (#2365, ADR 0197). It reads the taxonomy's two reference tables
/// and no table that holds personal data or keys, so it runs before the start row.
///
/// <para>The occupation index loads lazily from <c>taxonomy_concepts</c>. Left to the first file, an
/// empty or foreign taxonomy would give every file no occupation proposal, and the run would report a
/// regression of the import that is a fault of the instrument.</para>
/// </summary>
internal sealed class CvImportReplayPreflight(
    IServiceScopeFactory scopes,
    OccupationNameIndex occupations,
    SkillTaxonomyIndex skills) : ICvImportReplayPreflight
{
    public async Task EnsureReadyAsync(CancellationToken cancellationToken)
    {
        var embedded = TaxonomySnapshotSeeder.CompositeVersion(
            TaxonomySnapshotSeeder.LoadSnapshot(),
            TaxonomySnapshotSeeder.LoadKlass2(),
            TaxonomySnapshotSeeder.LoadSubstitutability());

        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var seeded = await db.Set<TaxonomySnapshotMeta>()
                .AsNoTracking()
                .Select(m => m.TaxonomyVersion)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!string.Equals(seeded, embedded, StringComparison.Ordinal))
                throw new InvalidOperationException("The seeded taxonomy is not the one this release embeds.");

            if (!await db.Set<TaxonomyConcept>().AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("The taxonomy holds no concept.");
        }

        // Both indexes are built here, before the start row and outside any file's time limit.
        await occupations.GetAsync(cancellationToken).ConfigureAwait(false);
        _ = skills.ResolveLabels([]);
    }
}
