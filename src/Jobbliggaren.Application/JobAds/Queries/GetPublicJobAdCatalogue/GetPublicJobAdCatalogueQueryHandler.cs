using Jobbliggaren.Application.Common;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Listing;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;

/// <summary>
/// One page of the public catalogue (ADR 0176). Membership, order and count come from the listed-ad snapshot that also
/// serves the sitemap, under a filter (#2394) and in either order (#2513) too; each row's content is read now and classified again, so an ad that ended or was erased after
/// the snapshot's read is absent from its page at once and is never served from memory.
/// </summary>
public sealed class GetPublicJobAdCatalogueQueryHandler(
    IListedJobAdSnapshotReader reader, IAppDbContext db, ITaxonomyReadModel taxonomy, IDateTimeProvider clock)
    : IQueryHandler<GetPublicJobAdCatalogueQuery, PublicJobAdCataloguePage>
{
    public async ValueTask<PublicJobAdCataloguePage> Handle(
        GetPublicJobAdCatalogueQuery query, CancellationToken cancellationToken)
    {
        // Availability before the page range, so an outage never reads as a page that does not exist.
        var now = clock.UtcNow;
        var snapshot = reader.Current;
        if (snapshot is null || !snapshot.IsFreshAt(now))
            return new PublicJobAdCataloguePage.Unavailable();

        var filter = query.Filter;
        var vocabulary = PublicJobAdVocabulary.Of(
            await taxonomy.GetTreeAsync(cancellationToken),
            group => !OccupationGroupsWithoutPublicFilter.ConceptIds.Contains(group));
        if (!vocabulary.Admits(filter))
            return new PublicJobAdCataloguePage.NoSuchValue();

        const int pageSize = PublicJobAdCatalogueLimits.PageSize;
        var selection = snapshot.Select(filter, query.SortBy, now, (query.Page - 1) * pageSize, pageSize);
        var lastPage = Math.Max(1, (selection.Count + pageSize - 1) / pageSize);
        if (query.Page > lastPage)
            return new PublicJobAdCataloguePage.NoSuchPage();

        var options = vocabulary.Name(selection.Options, filter);
        var slice = selection.Ids;
        if (slice.Count == 0)
            return Available([], selection.Count, query.Page, options);

        // List<JobAdId>.Contains on the key, composed with the publication predicate, translates on Postgres:
        // PublicJobAdCatalogueReadTests (Testcontainers) is the oracle. A narrow row, never the entity, because
        // RawPayload carries the org.nr and the pre-scrub text.
        var typedIds = slice.Select(id => new JobAdId(id)).ToList();
        var rows = await db.JobAds
            .AsNoTracking()
            .Where(j => typedIds.Contains(j.Id))
            .Where(JobAdPublication.IsListed(now))
            .Select(j => new
            {
                Id = j.Id.Value,
                j.Title,
                CompanyName = j.Company.Name,
                j.MunicipalityConceptId,
                j.RegionConceptId,
                j.PublishedAt,
                j.ExpiresAt,
            })
            .ToListAsync(cancellationToken);

        var names = await PublicTaxonomyNames.ResolveAsync(
            taxonomy, rows.SelectMany(r => new[] { r.MunicipalityConceptId, r.RegionConceptId }), cancellationToken);

        // The snapshot's order, not the read's. A row the read did not return has ended or been erased since the
        // snapshot's read: it drops out, and nothing moves up to fill its place.
        var byId = rows.ToDictionary(r => r.Id);
        var items = slice
            .Where(byId.ContainsKey)
            .Select(id => byId[id])
            .Select(r => new PublicJobAdListRowDto(
                r.Id,
                r.Title,
                r.CompanyName,
                PublicTaxonomyNames.NameOf(names, r.MunicipalityConceptId),
                PublicTaxonomyNames.NameOf(names, r.RegionConceptId),
                r.PublishedAt,
                r.ExpiresAt))
            .ToList();

        return Available(items, selection.Count, query.Page, options);
    }

    private static PublicJobAdCataloguePage.Available Available(
        IReadOnlyList<PublicJobAdListRowDto> items, int count, int page, PublicJobAdOptionsDto options) =>
        new(new PagedResult<PublicJobAdListRowDto>(items, count, page, PublicJobAdCatalogueLimits.PageSize), options);
}
