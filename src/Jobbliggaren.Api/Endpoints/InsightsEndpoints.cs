using System.Diagnostics;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Insights.Queries.GetJobMarketInsights;
using Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;
using Mediator;

namespace Jobbliggaren.Api.Endpoints;

/// <summary>
/// The public job market figures (#2485, ADR 0212), as JSON for the page and as CSV files. Anonymous by omitting
/// <c>RequireAuthorization</c>. Both read the finished publication from memory and never the database.
/// </summary>
public static class InsightsEndpoints
{
    // The API counts when it starts, so a missing publication is normally there within minutes.
    private const string RetryAfterSeconds = "300";

    // The figures change once a day.
    private const string PublicCache = "public, max-age=300";

    private const string CsvContentType = "text/csv; charset=utf-8";

    public static void MapInsightsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/insights/job-market")
            .WithTags("Insights")
            .RequireRateLimiting(RateLimitingExtensions.InsightsPublicReadPolicy);

        group.MapGet("", async (IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var insights = await mediator.Send(new GetJobMarketInsightsQuery(), ct);
            if (insights is null)
                return Unavailable(http);

            http.Response.Headers.CacheControl = PublicCache;
            return Results.Ok(insights);
        });

        group.MapGet("/csv/{figure}", async (string figure, IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var answer = await mediator.Send(new GetJobMarketInsightsCsvQuery(figure), ct);
            switch (answer)
            {
                case JobMarketCsvAnswer.Available available:
                    http.Response.Headers.CacheControl = PublicCache;
                    return Results.File(available.Content.ToArray(), CsvContentType, available.FileName);
                case JobMarketCsvAnswer.NoSuchFigure:
                    return Results.NotFound();
                case JobMarketCsvAnswer.Unavailable:
                    return Unavailable(http);
                default:
                    throw new UnreachableException($"Unmapped CSV answer {answer.GetType().Name}.");
            }
        });
    }

    // Never a 404 and never zeros: the figures exist, and a crawler must come back for them.
    private static IResult Unavailable(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds;
        http.Response.Headers.CacheControl = "no-store";
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}
