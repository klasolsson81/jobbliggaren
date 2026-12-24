using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Listing;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2394 — the catalogue's filter as <c>/junior</c>'s port would run it: the shared SQL composition under the listed gate,
/// read per request. <see cref="CatalogueFilterParityTests"/> holds the snapshot's filter equal to it, and
/// <see cref="CatalogueFilterLatencyMeasurement"/> times the two against each other.
/// </summary>
internal static class CatalogueFilterInSql
{
    /// <summary>Six statements: the count, the page and the four option counts.</summary>
    public static async Task<ListedJobAdSelection> SelectAsync(
        AppDbContext db, PublicJobAdFilter filter, JobAdSortBy sortBy, DateTimeOffset now, int skip, int take, CancellationToken ct)
    {
        var criteria = filter.ToJuniorItCriteria() with { JuniorIt = false };
        var (listed, text) = await ListedAsync(db, criteria, now, ct);
        var byPlace = await UnderTheOtherAxesAsync(FacetDimension.Municipality);
        var byGroup = await UnderTheOtherAxesAsync(FacetDimension.OccupationGroup);
        var byEmployment = await UnderTheOtherAxesAsync(FacetDimension.EmploymentType);
        var byWorktime = await UnderTheOtherAxesAsync(FacetDimension.WorktimeExtent);

        var count = await listed.CountAsync(ct);
        var page = await JobAdSearchComposition.ApplySort(listed, sortBy, text)
            .Skip(skip).Take(take).Select(j => j.Id.Value).ToListAsync(ct);
        var places = await byPlace
            .GroupBy(j => new { j.MunicipalityConceptId, j.RegionConceptId, j.Remote })
            .Select(g => new { g.Key.MunicipalityConceptId, g.Key.RegionConceptId, g.Key.Remote, Count = g.Count() })
            .ToListAsync(ct);

        return new ListedJobAdSelection(count, page, new PublicJobAdOptionCounts(
            Municipalities: SumBy(places.Select(p => (p.MunicipalityConceptId, p.Count))),
            Regions: SumBy(places.Select(p => (p.RegionConceptId, p.Count))),
            Remote: places.Where(p => p.Remote).Sum(p => p.Count),
            OccupationGroups: await CountByAsync(byGroup.GroupBy(j => j.OccupationGroupConceptId), ct),
            EmploymentTypes: await CountByAsync(byEmployment.GroupBy(j => j.EmploymentTypeConceptId), ct),
            WorktimeExtents: await CountByAsync(byWorktime.GroupBy(j => j.WorktimeExtentConceptId), ct)));

        async Task<IQueryable<JobAd>> UnderTheOtherAxesAsync(FacetDimension own) =>
            (await ListedAsync(db, JobAdSearchComposition.ExcludeDimension(criteria, own), now, ct)).Ads;
    }

    private static async Task<(IQueryable<JobAd> Ads, ResolvedSearchText Text)> ListedAsync(
        AppDbContext db, JobAdFilterCriteria criteria, DateTimeOffset now, CancellationToken ct)
    {
        var resolver = SearchTextResolvers.ForJuniorList(
            db, Substitute.For<IJuniorFieldCatalog>(), Substitute.For<ITaxonomyLabelMatcher>());
        var resolved = await resolver.ResolveAsync(criteria, ct);
        return (JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), resolved, now), resolved.Text);
    }

    private static async Task<IReadOnlyList<PublicJobAdOptionCount>> CountByAsync(
        IQueryable<IGrouping<string?, JobAd>> groups, CancellationToken ct) =>
        SumBy((await groups.Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).Select(g => (g.Key, g.Count)));

    private static List<PublicJobAdOptionCount> SumBy(IEnumerable<(string? ConceptId, int Count)> rows) =>
        [.. rows.Where(r => r.ConceptId is not null)
            .GroupBy(r => r.ConceptId!, StringComparer.Ordinal)
            .Select(g => new PublicJobAdOptionCount(g.Key, g.Sum(r => r.Count)))];
}
