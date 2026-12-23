using Jobbliggaren.Application.Common;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Domain.Common;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// One page of the open junior IT list (ADR 0186). Membership is decided per request from the ads listed now, so an ad
/// that closes, is removed, expires or is erased is absent from the next read with nothing done by hand. #2297 — a chosen
/// value the list does not offer is answered before any ad is read.
/// </summary>
public sealed class GetPublicJuniorItJobAdsQueryHandler(
    IJuniorItJobAdQuery juniorIt, ITaxonomyReadModel taxonomy, IJuniorFieldCatalog juniorFields, IDateTimeProvider clock)
    : IQueryHandler<GetPublicJuniorItJobAdsQuery, PublicJuniorItJobAdsPage>
{
    public async ValueTask<PublicJuniorItJobAdsPage> Handle(
        GetPublicJuniorItJobAdsQuery query, CancellationToken cancellationToken)
    {
        var filter = query.Filter;
        var juniorGroups = JuniorMembership.GroupsOf(await juniorFields.ResolveEnabledAsync(cancellationToken));
        var vocabulary = PublicJobAdVocabulary.Of(await taxonomy.GetTreeAsync(cancellationToken), juniorGroups.Contains);

        if (!vocabulary.Admits(filter))
            return new PublicJuniorItJobAdsPage.NoSuchValue();

        // One instant for every read, so the count, the page, the options and the floor describe the same list.
        var now = clock.UtcNow;
        var total = (await juniorIt.CountByMunicipalityAsync(now, filter, cancellationToken)).Sum(c => c.Count);

        const int pageSize = PublicJuniorItJobAdLimits.PageSize;
        var lastPage = Math.Max(1, (total + pageSize - 1) / pageSize);
        if (query.Page > lastPage)
            return new PublicJuniorItJobAdsPage.NoSuchPage();

        var rows = total == 0
            ? []
            : await juniorIt.ReadPageAsync(
                now, filter, query.SortBy, (query.Page - 1) * pageSize, pageSize, cancellationToken);

        var names = await PublicTaxonomyNames.ResolveAsync(
            taxonomy, rows.SelectMany(r => new[] { r.MunicipalityConceptId, r.RegionConceptId }), cancellationToken);

        var items = rows
            .Select(r => new PublicJuniorItJobAdDto(
                r.Id,
                r.Title,
                r.CompanyName,
                PublicTaxonomyNames.NameOf(names, r.MunicipalityConceptId),
                PublicTaxonomyNames.NameOf(names, r.RegionConceptId),
                r.PublishedAt,
                r.ExpiresAt))
            .ToList();

        var options = vocabulary.Name(await juniorIt.CountOptionsAsync(now, filter, cancellationToken), filter);

        var floorHolds = await juniorIt.MeetsFloorAsync(now, cancellationToken);

        return new PublicJuniorItJobAdsPage.Available(
            new PagedResult<PublicJuniorItJobAdDto>(items, total, query.Page, pageSize), options, floorHolds);
    }
}
