using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;
using Mediator;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// One page of the open junior IT list at <c>/junior</c> (ADR 0186), narrowed by a <see cref="PublicJobAdFilter"/>
/// (#2297). Deliberately not an <c>IAuthenticatedRequest</c>: it is answered for anyone. The page size is a constant
/// (<see cref="PublicJuniorItJobAdLimits.PageSize"/>).
/// </summary>
public sealed record GetPublicJuniorItJobAdsQuery(PublicJobAdFilter Filter, JobAdSortBy SortBy, int Page)
    : IQuery<PublicJuniorItJobAdsPage>;
