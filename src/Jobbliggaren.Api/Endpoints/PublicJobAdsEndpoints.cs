using System.Diagnostics;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetListedJobAdIds;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds;
using Jobbliggaren.Domain.JobAds;
using Mediator;

namespace Jobbliggaren.Api.Endpoints;

/// <summary>
/// The anonymous reads of job ads: one ad (ADR 0160), the ids of one job-sitemap part (ADR 0174), one page of the
/// public catalogue (ADR 0176), the related ads under one ad's page (ADR 0182) and one page of the open junior IT list
/// (ADR 0186). Their own group, outside the
/// authenticated <c>/api/v1/job-ads</c>: anonymous by omitting <c>RequireAuthorization</c>, each with its own
/// IP-partitioned policy.
/// </summary>
public static class PublicJobAdsEndpoints
{
    /// <summary>The snapshot is read every five minutes, so a minute is a short, honest wait.</summary>
    private const string SnapshotRetryAfterSeconds = "60";

    public static void MapPublicJobAdsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/public/job-ads").WithTags("PublicJobAds");

        group.MapGet("/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(new GetPublicJobAdQuery(id), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error.ToProblemResult();
            })
            .RequireRateLimiting(RateLimitingExtensions.PublicJobAdReadPolicy);

        // The id alone: the group, the places and the order are read from the anchor's row, never from the request.
        // Every anchor that is not listed is the same 404, so this route tells strictly less than the detail above.
        group.MapGet("/{id:guid}/related", async (Guid id, IMediator mediator, CancellationToken ct) =>
            {
                var result = await mediator.Send(new GetRelatedPublicJobAdsQuery(id), ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error.ToProblemResult();
            })
            .RequireRateLimiting(RateLimitingExtensions.PublicJobAdRelatedPolicy);

        // A 503 is the availability axis, which the ErrorKind union does not model (AGENTS.md §3, like the 401 arm):
        // the snapshot is missing or outside its bound, and a crawler must retry rather than read a removal.
        group.MapGet("/listed-ids", async (int part, int parts, HttpContext http, IMediator mediator, CancellationToken ct) =>
            {
                var answer = await mediator.Send(new GetListedJobAdIdsQuery(part, parts), ct);
                switch (answer)
                {
                    case ListedJobAdPart.Available available:
                        return Results.Ok(new ListedJobAdIdsDto(available.Ids));
                    case ListedJobAdPart.Unavailable:
                        http.Response.Headers.RetryAfter = SnapshotRetryAfterSeconds;
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                    default:
                        throw new UnreachableException($"Unmapped listed-ids answer {answer.GetType().Name}.");
                }
            })
            .RequireRateLimiting(RateLimitingExtensions.PublicJobAdListedIdsPolicy);

        // A page past the end is a 404: the list moves, and a crawler must drop that address. So is a value the list offers
        // no option for (#2394); neither body names what was sent. A snapshot outside its bound is the availability axis's
        // 503, as for the sitemap.
        group.MapGet("/catalogue", async (
                int page, string? municipality, string? region, string? occupationGroup, string? employmentType,
                string? worktimeExtent, HttpContext http, IMediator mediator, CancellationToken ct, bool remote = false,
                JobAdSortBy sortBy = JobAdSortBy.PublishedAtDesc) =>
            {
                var filter = new PublicJobAdFilter(
                    Municipality: municipality,
                    Region: region,
                    Remote: remote,
                    OccupationGroup: occupationGroup,
                    EmploymentType: employmentType,
                    WorktimeExtent: worktimeExtent);
                var answer = await mediator.Send(new GetPublicJobAdCatalogueQuery(filter, sortBy, page), ct);
                switch (answer)
                {
                    case PublicJobAdCataloguePage.Available available:
                        return Results.Ok(available);
                    case PublicJobAdCataloguePage.NoSuchPage:
                    case PublicJobAdCataloguePage.NoSuchValue:
                        return Results.NotFound();
                    case PublicJobAdCataloguePage.Unavailable:
                        http.Response.Headers.RetryAfter = SnapshotRetryAfterSeconds;
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                    default:
                        throw new UnreachableException($"Unmapped catalogue answer {answer.GetType().Name}.");
                }
            })
            .RequireRateLimiting(RateLimitingExtensions.PublicJobAdCataloguePolicy);

        // A page past the end is a 404, as in the catalogue, and so is a value the list offers no option for (#2297); neither
        // body names what was sent. There is no 503: the list is read per request, never from the snapshot. A value, sort
        // or page the validator refuses is the pipeline's 400.
        group.MapGet("/junior", async (
                string? municipality, string? region, string? occupationGroup, string? employmentType,
                string? worktimeExtent, IMediator mediator, CancellationToken ct, bool remote = false,
                JobAdSortBy sortBy = JobAdSortBy.PublishedAtDesc, int page = 1) =>
            {
                var filter = new PublicJobAdFilter(
                    Municipality: municipality,
                    Region: region,
                    Remote: remote,
                    OccupationGroup: occupationGroup,
                    EmploymentType: employmentType,
                    WorktimeExtent: worktimeExtent);
                var answer = await mediator.Send(new GetPublicJuniorItJobAdsQuery(filter, sortBy, page), ct);
                return answer switch
                {
                    PublicJuniorItJobAdsPage.Available available => Results.Ok(available),
                    PublicJuniorItJobAdsPage.NoSuchPage => Results.NotFound(),
                    PublicJuniorItJobAdsPage.NoSuchValue => Results.NotFound(),
                    _ => throw new UnreachableException($"Unmapped junior IT answer {answer.GetType().Name}."),
                };
            })
            .RequireRateLimiting(RateLimitingExtensions.PublicJobAdJuniorItPolicy);
    }
}
