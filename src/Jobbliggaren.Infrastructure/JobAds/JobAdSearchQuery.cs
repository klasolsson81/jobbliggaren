using Jobbliggaren.Application.Common;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Infrastructure.JobAds;

/// <summary>
/// ADR 0062 — <see cref="IJobAdSearchQuery"/>-implementation. Hela
/// sök-kompositionen (ssyk/region-filter, q-FTS-hybrid, ts_rank-relevans,
/// sortering, paginering, projektion) bor här eftersom PostgreSQL
/// full-text-search-LINQ (<c>websearch_to_tsquery</c> / <c>@@</c> /
/// <c>ts_rank</c>) ligger i Npgsql-assemblyn som arch-testet förbjuder i
/// Application.
/// <para>
/// ADR 0039 Beslut 1 (SPOT) — <see cref="JobAdSearchComposition.ApplyFilter"/> är den ENDA
/// filter-vägen; <c>ListJobAds</c> + <c>RunSavedSearch</c> (via
/// <see cref="SearchAsync"/>) och <c>ListRecentSearches</c> (via
/// <see cref="CountAsync"/>) delar den och kan aldrig divergera.
/// Behaviour-preserving flytt av den tidigare
/// <c>Jobbliggaren.Application.JobAds.Queries.JobAdSearch</c>-modulen (Fowler
/// 2018 — Move Function); befintliga ListJobAds-/RunSavedSearch-tester +
/// FTS-integrationstester är regressions-grind.
/// </para>
/// </summary>
internal sealed class JobAdSearchQuery(
    AppDbContext db,
    JobAdSearchTextResolver textResolver) : IJobAdSearchQuery
{
    public async ValueTask<PagedResult<JobAdDto>> SearchAsync(
        JobAdSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var filter = await textResolver.ResolveAsync(criteria.Filter, cancellationToken);
        var baseQuery = JobAdSearchComposition.ApplyFilter(db.JobAds.AsNoTracking(), filter);

        // Separat count-query (CLAUDE.md §3.6). Filter appliceras före count så
        // totalen reflekterar filtrerad mängd, inte hela korpusen. TD-94 —
        // samma bitmap-plan-tvång som CountAsync/FacetCountsAsync: denna count
        // är ListJobAdsQuery:s fritext-totalCount (TD-94:s headline-konsument)
        // och lider av identisk TOAST-detoast-seqscan. #744 — hygienen gatas på q:
        // utan fritext finns ingen detoast att undvika. Den efterföljande items-
        // queryn (ts_rank-ordering + paginering) körs UTANFÖR transaktionen och
        // utan GUC (enable_seqscan=off vore fel för ts_rank-vägen) — utom med
        // minus-ord (#2143, BitmapPlanCount.ReadWithExclusionPlanAsync).
        var totalCount = await BitmapPlanCount.CountWithBitmapPlanAsync(
            db, filter.Text,
            baseQuery.CountAsync, cancellationToken);

        // ADR 0079 STEG 5 — sorten bor nu i den delade JobAdSearchComposition (SPOT),
        // så den per-användar-vägen kan återbruka samma rena sort under grad-filter.
        var ordered = JobAdSearchComposition.ApplySort(baseQuery, criteria.SortBy, filter.Text);

        var pageQuery = ordered
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(JobAdSearchComposition.ToDto());
        var items = await BitmapPlanCount.ReadWithExclusionPlanAsync(
            db, filter.Text, pageQuery.ToListAsync, cancellationToken);

        return new PagedResult<JobAdDto>(items, totalCount, criteria.Page, criteria.PageSize);
    }

    public async ValueTask<int> CountAsync(
        JobAdFilterCriteria criteria, CancellationToken cancellationToken)
    {
        // Ren count — ingen sortering, paginering eller projektion. Samma
        // ApplyFilter-väg som SearchAsync (SPOT). ADR 0060 Beslut 4 N+1
        // capped vid 20.
        var filter = await textResolver.ResolveAsync(criteria, cancellationToken);
        var query = JobAdSearchComposition.ApplyFilter(db.JobAds.AsNoTracking(), filter);
        return await BitmapPlanCount.CountWithBitmapPlanAsync(
            db, filter.Text,
            query.CountAsync, cancellationToken);
    }

    // #312 (ADR 0115) — antal AKTIVA annonser som matchar `criteria` OCH ingesterats
    // efter `since` (en sparad söknings ResultsSeenAt-watermark). Återanvänder
    // ApplyFilter-SPOT:en (ADR 0039 Beslut 1 — Status=Active-allow-list +
    // synonym-expansion + filter-paritet; en rå db.JobAds-fönsterfråga skulle tappa
    // både synonymerna → falska negativ OCH #864-Active-livscykelgrinden) och lägger
    // CreatedAt > since-fönstret ovanpå. Fönstret smalnar mängden hårt, men ett
    // q-fritext-kriterium de-TOAST:ar fortfarande search_vector → samma bitmap-plan-
    // tvång som CountAsync (TD-94), #744-gatad på q (ingen fritext → ingen detoast att
    // undvika). Watermark-driven, ej #293/#306:s fasta fönster.
    public async ValueTask<int> CountNewSinceAsync(
        JobAdFilterCriteria criteria, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var filter = await textResolver.ResolveAsync(criteria, cancellationToken);
        var query = JobAdSearchComposition
            .ApplyFilter(db.JobAds.AsNoTracking(), filter)
            .Where(j => j.CreatedAt > since);
        return await BitmapPlanCount.CountWithBitmapPlanAsync(
            db, filter.Text,
            query.CountAsync, cancellationToken);
    }

    // ADR 0067 Beslut 4 (Fas D1) — per-option facet-counts.
    public async ValueTask<IReadOnlyDictionary<string, int>> FacetCountsAsync(
        JobAdFilterCriteria criteria, FacetDimension dimension,
        CancellationToken cancellationToken)
    {
        // Facett-exkludering: töm den facetterade dimensionens egen lista (tom =
        // inget filter, befintlig JobAdFilterCriteria-semantik) så counten
        // reflekterar alla ANDRA aktiva filter men inte X självt — annars fel
        // siffror vs Platsbanken. SPOT bevarad: ApplyFilter är fortsatt enda
        // filter-vägen (ingen ApplyFilterExcept-duplikat, ADR 0039 Beslut 1 /
        // ADR 0067 Beslut 4).
        var faceted = await textResolver.ResolveAsync(
            JobAdSearchComposition.ExcludeDimension(criteria, dimension), cancellationToken);
        return await JobAdFacetGrouping.CountAsync(
            db, textResolver,
            JobAdSearchComposition.ApplyFilter(db.JobAds.AsNoTracking(), faceted),
            faceted.Text, dimension, cancellationToken);
    }
}
