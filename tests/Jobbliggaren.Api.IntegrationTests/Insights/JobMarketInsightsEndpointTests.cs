using System.Net;
using System.Text.Json;
using Jobbliggaren.Api.Hosting;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Insights;

/// <summary>
/// The public job market figures on the real host, without a session (#2485, ADR 0211). The timer is taken out of the host so
/// the test drives the count itself. The shared database holds other classes' rows, so the numbers are asserted in
/// <c>JobMarketPublicationReadTests</c>.
/// </summary>
[Collection("Api")]
public sealed class JobMarketInsightsEndpointTests(ApiFactory factory)
{
    private const string Route = "/api/v1/insights/job-market";

    public static TheoryData<string> Figures => [.. JobMarketCsvFigures.All];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> WithoutTheTimer() =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Remove(services.Single(d => d.ServiceType == typeof(IHostedService)
                && d.ImplementationType == typeof(JobMarketInsightsService)))));

    [Fact]
    public async Task Before_the_first_count_the_figures_and_the_files_are_a_503_with_Retry_After_and_no_store()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();

        foreach (var address in new[] { Route, $"{Route}/csv/{JobMarketCsvFigures.NewAdsByWeek}" })
        {
            var response = await client.GetAsync(address, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            response.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromMinutes(5));
            response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task After_a_count_the_figures_have_the_shape_the_page_reads()
    {
        await using var host = await CountedAsync();
        using var client = host.CreateClient();

        var response = await client.GetAsync(Route, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.CacheControl.ShouldNotBeNull().Public.ShouldBeTrue();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = body.RootElement;
        root.EnumerateObject().Select(p => p.Name).ShouldBe(
            ["computedAt", "weeks", "period", "national", "regions", "unspecifiedRegion"]);
        root.GetProperty("computedAt").GetString().ShouldNotBeNull().ShouldEndWith("Z");
        root.GetProperty("weeks").GetArrayLength().ShouldBe(12);
        root.GetProperty("national").GetProperty("weekly").GetArrayLength().ShouldBe(12);
        root.GetProperty("regions").GetArrayLength().ShouldBe(21);
        root.GetProperty("regions").EnumerateArray().ShouldAllBe(r => r.GetProperty("weekly").GetArrayLength() == 12);
        root.GetProperty("national").GetProperty("weekly")[0].GetProperty("newAds").GetProperty("state").GetString()
            .ShouldBeOneOf("exact", "belowThreshold", "withheld");
    }

    [Theory]
    [MemberData(nameof(Figures))]
    public async Task After_a_count_every_figure_downloads_as_csv(string figure)
    {
        await using var host = await CountedAsync();
        using var client = host.CreateClient();

        var response = await client.GetAsync($"{Route}/csv/{figure}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType.ShouldNotBeNull().ToString().ShouldBe("text/csv; charset=utf-8");
        var disposition = response.Content.Headers.ContentDisposition.ShouldNotBeNull();
        disposition.DispositionType.ShouldBe("attachment");
        disposition.FileName.ShouldNotBeNull().ShouldStartWith($"jobbliggaren-{figure}-");
        (await response.Content.ReadAsByteArrayAsync(Ct))[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
    }

    [Fact]
    public async Task An_unknown_figure_is_a_404()
    {
        await using var host = WithoutTheTimer();
        using var client = host.CreateClient();

        (await client.GetAsync($"{Route}/csv/ads-by-employer", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public void Both_routes_are_anonymous_and_alone_on_their_own_rate_limit()
    {
        _ = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>() is { Count: > 0 } policies
                && policies[^1].PolicyName == RateLimitingExtensions.InsightsPublicReadPolicy)
            .ToList();

        routes.Select(e => e.RoutePattern.RawText!.TrimEnd('/')).ShouldBe([Route, $"{Route}/csv/{{figure}}"], ignoreOrder: true);
        routes.ShouldAllBe(e => e.Metadata.GetMetadata<IAuthorizeData>() == null);
        RateLimitingExtensions.InsightsPublicReadPolicy.ShouldBe("insights-public-read");
    }

    private async Task<WebApplicationFactory<Program>> CountedAsync()
    {
        var host = WithoutTheTimer();
        await host.Services.GetRequiredService<IJobMarketPublicationSampler>().SampleAsync(Ct);
        return host;
    }
}
