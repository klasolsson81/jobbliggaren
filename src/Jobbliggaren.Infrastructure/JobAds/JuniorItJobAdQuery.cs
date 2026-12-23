using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Infrastructure.JobAds;

/// <summary>
/// <see cref="IJuniorItJobAdQuery"/> (ADR 0186, ADR 0187): the ads listed at <c>now</c> that <see cref="JuniorMembership"/>
/// admits, read per request. A narrow projection, never the entity, because <c>RawPayload</c> carries the pre-scrub text.
/// <para>
/// #2297 (ADR 0190 D1 item 3) — every read goes through <see cref="JobAdSearchComposition.ApplyListedFilter"/>, the filter
/// <c>/jobb</c> composes under the public lists' gate, and every criteria it composes comes from
/// <see cref="PublicJobAdFilter.ToJuniorItCriteria"/>, so no free text, employer or occupation name can reach it.
/// </para>
/// </summary>
internal sealed class JuniorItJobAdQuery(AppDbContext db, JobAdSearchTextResolver resolver) : IJuniorItJobAdQuery
{
    public async ValueTask<IReadOnlyList<JuniorItMunicipalityCount>> CountByMunicipalityAsync(
        DateTimeOffset now, PublicJobAdFilter filter, CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveAsync(filter.ToJuniorItCriteria(), cancellationToken);

        return await JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), resolved, now)
            .GroupBy(j => j.MunicipalityConceptId)
            .Select(g => new JuniorItMunicipalityCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
    }

    public async ValueTask<IReadOnlyList<JuniorItJobAdRow>> ReadPageAsync(
        DateTimeOffset now,
        PublicJobAdFilter filter,
        JobAdSortBy sortBy,
        int skip,
        int take,
        CancellationToken cancellationToken)
    {
        var resolved = await resolver.ResolveAsync(filter.ToJuniorItCriteria(), cancellationToken);

        var source = JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), resolved, now);

        return await JobAdSearchComposition.ApplySort(source, sortBy, resolved.Text)
            .Skip(skip)
            .Take(take)
            .Select(j => new JuniorItJobAdRow(
                j.Id.Value,
                j.Title,
                j.Company.Name,
                j.MunicipalityConceptId,
                j.RegionConceptId,
                j.PublishedAt,
                j.ExpiresAt))
            .ToListAsync(cancellationToken);
    }

    public async ValueTask<PublicJobAdOptionCounts> CountOptionsAsync(
        DateTimeOffset now, PublicJobAdFilter filter, CancellationToken cancellationToken)
    {
        var criteria = filter.ToJuniorItCriteria();
        var byPlace = await resolver.ResolveAsync(
            JobAdSearchComposition.ExcludeDimension(criteria, FacetDimension.Municipality), cancellationToken);
        var byGroup = await resolver.ResolveAsync(
            JobAdSearchComposition.ExcludeDimension(criteria, FacetDimension.OccupationGroup), cancellationToken);
        var byEmployment = await resolver.ResolveAsync(
            JobAdSearchComposition.ExcludeDimension(criteria, FacetDimension.EmploymentType), cancellationToken);
        var byWorktime = await resolver.ResolveAsync(
            JobAdSearchComposition.ExcludeDimension(criteria, FacetDimension.WorktimeExtent), cancellationToken);

        // Kommun, län and distans are one axis, so one statement counts all three; an ad without a kommun or a län still
        // counts for the other and for distans.
        var places = await JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), byPlace, now)
            .GroupBy(j => new { j.MunicipalityConceptId, j.RegionConceptId, j.Remote })
            .Select(g => new { g.Key.MunicipalityConceptId, g.Key.RegionConceptId, g.Key.Remote, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var groups = await JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), byGroup, now)
            .Where(j => j.OccupationGroupConceptId != null)
            .GroupBy(j => j.OccupationGroupConceptId!)
            .Select(g => new PublicJobAdOptionCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        var employmentTypes = await JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), byEmployment, now)
            .Where(j => j.EmploymentTypeConceptId != null)
            .GroupBy(j => j.EmploymentTypeConceptId!)
            .Select(g => new PublicJobAdOptionCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        var worktimeExtents = await JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), byWorktime, now)
            .Where(j => j.WorktimeExtentConceptId != null)
            .GroupBy(j => j.WorktimeExtentConceptId!)
            .Select(g => new PublicJobAdOptionCount(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        return new PublicJobAdOptionCounts(
            Municipalities: SumBy(places.Select(p => (p.MunicipalityConceptId, p.Count))),
            Regions: SumBy(places.Select(p => (p.RegionConceptId, p.Count))),
            Remote: places.Where(p => p.Remote).Sum(p => p.Count),
            OccupationGroups: groups,
            EmploymentTypes: employmentTypes,
            WorktimeExtents: worktimeExtents);
    }

    public async ValueTask<bool> MeetsFloorAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var whole = await resolver.ResolveAsync(PublicJobAdFilter.None.ToJuniorItCriteria(), cancellationToken);

        return await PublicListFloor.Outcome(JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), whole, now))
            .AnyAsync(cancellationToken);
    }

    private static List<PublicJobAdOptionCount> SumBy(IEnumerable<(string? ConceptId, int Count)> rows) =>
        rows.Where(r => r.ConceptId is not null)
            .GroupBy(r => r.ConceptId!, StringComparer.Ordinal)
            .Select(g => new PublicJobAdOptionCount(g.Key, g.Sum(r => r.Count)))
            .ToList();
}
