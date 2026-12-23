using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;

/// <summary>
/// One page of the public catalogue (ADR 0176), narrowed by a <see cref="PublicJobAdFilter"/> (#2394), in
/// one of <see cref="PublicJobAdListOrders"/> (#2513). Deliberately not an
/// <c>IAuthenticatedRequest</c>: it is answered for anyone. The page size is a constant, not an input
/// (<see cref="PublicJobAdCatalogueLimits.PageSize"/>).
/// </summary>
public sealed record GetPublicJobAdCatalogueQuery(PublicJobAdFilter Filter, JobAdSortBy SortBy, int Page)
    : IQuery<PublicJobAdCataloguePage>;
