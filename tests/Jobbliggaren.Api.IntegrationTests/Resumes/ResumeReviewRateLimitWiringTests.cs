using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

/// <summary>
/// #2535, #2538: the routes that read or review a whole CV on request carry a policy sized for it, read
/// from the built endpoint graph.
/// </summary>
[Collection("Api")]
public class ResumeReviewRateLimitWiringTests(ApiFactory factory)
{
    [Theory]
    [InlineData("GET", "/api/v1/resumes/parsed/{id:guid}/review", RateLimitingExtensions.ResumeReviewPolicy)]
    [InlineData("GET", "/api/v1/resumes/{id:guid}/review", RateLimitingExtensions.ResumeReviewPolicy)]
    [InlineData("GET", "/api/v1/resumes/parsed/{id:guid}/section-suggestions", RateLimitingExtensions.ResumeReviewPolicy)]
    [InlineData("PUT", "/api/v1/resumes/{id:guid}/master", RateLimitingExtensions.ResumeImportPolicy)]
    public void Route_CarriesItsPolicy(string method, string pattern, string policy)
    {
        _ = factory.CreateClient();

        var route = factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText == pattern
                && (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) ?? false))
            .ToList()
            .ShouldHaveSingleItem();

        route.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName.ShouldBe(policy);
    }
}
