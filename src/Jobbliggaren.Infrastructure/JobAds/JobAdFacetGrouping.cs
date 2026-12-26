using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Infrastructure.JobAds;

/// <summary>
/// The grouping behind the per-option facet counts (ADR 0067 Beslut 4), shared by <see cref="JobAdSearchQuery"/> and
/// <see cref="PerUserJobAdSearchQuery"/> (#2565). The caller owns which ads are counted, and must have resolved their
/// filter with <see cref="JobAdSearchComposition.ExcludeDimension"/> for the same dimension.
/// </summary>
internal static class JobAdFacetGrouping
{
    public static async Task<IReadOnlyDictionary<string, int>> CountAsync(
        AppDbContext db,
        JobAdSearchTextResolver textResolver,
        IQueryable<JobAd> ads,
        ResolvedSearchText text,
        FacetDimension dimension,
        CancellationToken cancellationToken)
    {
        // #2199 — an occupation-name's count is not one column's: an ad coded with a replaced name
        // counts for the name that replaced it, sometimes only within the ad's group. So the ads are
        // counted per (name, group) and the resolver folds the pairs with the lineage the filter
        // expands picks with.
        if (dimension == FacetDimension.OccupationName)
        {
            var pairQuery = ads
                .Where(j => j.OccupationNameConceptId != null)
                .GroupBy(j => new { j.OccupationNameConceptId, j.OccupationGroupConceptId })
                .Select(g => new { Name = g.Key.OccupationNameConceptId!, Group = g.Key.OccupationGroupConceptId, Count = g.Count() });
            var pairs = await BitmapPlanCount.CountWithBitmapPlanAsync(
                db, text,
                ct => pairQuery.ToListAsync(ct), cancellationToken);

            return textResolver.CountOccupationNames(
                pairs.Select(p => new OccupationNamePairCount(p.Name, p.Group, p.Count)));
        }

        var column = ShadowColumn(dimension);

        // GROUP BY shadow-column → concept-id-count. GROUP BY-translation ligger i
        // Npgsql-assemblyn ⊂ Infrastructure (ADR 0062 Beslut 4 provider-assembly-
        // axel). NULL-shadow exkluderas (annons utan värde på dimensionen) →
        // ingen null-nyckel; predikatet matchar partial-indexet WHERE col IS NOT NULL.
        var groupedQuery = ads
            .Where(j => EF.Property<string?>(j, column) != null)
            .GroupBy(j => EF.Property<string?>(j, column))
            .Select(g => new { ConceptId = g.Key!, Count = g.Count() });

        // TD-94 (CTO-utvidgning 2026-06-13) — facet-counten kör samma
        // ApplyFilter-q-väg och lider av samma TOAST-detoast-seqscan vid
        // fritext. Samma bitmap-plan-tvång som CountAsync. #744 — gatad på q
        // (ExcludeDimension bevarar Q; den tömmer bara dimensions-listor).
        var grouped = await BitmapPlanCount.CountWithBitmapPlanAsync(
            db, text,
            ct => groupedQuery.ToListAsync(ct), cancellationToken);

        return grouped.ToDictionary(x => x.ConceptId, x => x.Count, StringComparer.Ordinal);
    }

    // FacetDimension → facett-kolumn (kolumnnamn är Infrastructure-hemlighet;
    // läcker aldrig till Application). Äger GroupBy-nyckelns kolumn, INTE filter-
    // predikatet (det äger ApplyFilter) — olika ansvar, samma kolumn-konstant.
    private static string ShadowColumn(FacetDimension dimension) => dimension switch
    {
        FacetDimension.OccupationGroup => "OccupationGroupConceptId",
        FacetDimension.Municipality => "MunicipalityConceptId",
        FacetDimension.Region => "RegionConceptId",
        // ADR 0067 Beslut 6 (Fas B2) — Klass 2 STORED-kolumner.
        FacetDimension.EmploymentType => "EmploymentTypeConceptId",
        FacetDimension.WorktimeExtent => "WorktimeExtentConceptId",
        FacetDimension.OccupationName => throw new ArgumentOutOfRangeException(
            nameof(dimension), dimension, "OccupationName counts are folded from (name, group) pairs, never one column."),
        _ => throw new ArgumentOutOfRangeException(
            nameof(dimension), dimension, "Unknown FacetDimension — enum out of sync with ApplyFilter."),
    };
}
