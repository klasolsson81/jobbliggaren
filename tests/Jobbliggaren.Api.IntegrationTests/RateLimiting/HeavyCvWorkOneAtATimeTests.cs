using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Jobbliggaren.Api.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.RateLimiting;

/// <summary>
/// #2535, #2538: one user's heavy CV requests run one at a time, whichever endpoint they go to. Read from
/// the host's own global limiter, the instance the middleware acquires from; the test holds every lease.
/// </summary>
[Collection("StrictRateLimit")]
public sealed class HeavyCvWorkOneAtATimeTests(StrictRateLimitApiFactory factory)
{
    private const string UploadedReview = "/api/v1/resumes/parsed/{id:guid}/review";

    private static readonly (string Method, string Route)[] Marked =
    [
        ("GET", UploadedReview),
        ("GET", "/api/v1/resumes/parsed/{id:guid}"),
        ("GET", "/api/v1/resumes/parsed/{id:guid}/render"),
        ("GET", "/api/v1/resumes/parsed/proposal-source"),
        ("GET", "/api/v1/resumes/{id:guid}"),
        ("GET", "/api/v1/resumes/{id:guid}/ats-text"),
        ("GET", "/api/v1/resumes/{id:guid}/render"),
        ("POST", "/api/v1/resumes/parsed/{id:guid}/discard"),
        ("DELETE", "/api/v1/resumes/{id:guid}"),
        ("DELETE", "/api/v1/resumes/{id:guid}/versions/{versionId:guid}"),
        ("GET", "/api/v1/resumes/parsed/{id:guid}/skills"),
        ("GET", "/api/v1/resumes/parsed/{id:guid}/section-suggestions"),
        ("GET", "/api/v1/resumes/{id:guid}/review"),
        ("PUT", "/api/v1/resumes/{id:guid}/review/findings/{criterionId}/status"),
        ("POST", "/api/v1/resumes/parsed/{id:guid}/promote"),
        ("PUT", "/api/v1/resumes/{id:guid}/master"),
        ("PUT", "/api/v1/resumes/{id:guid}/language"),
    ];

    private static readonly (string Method, string Route)[] Downloads =
    [
        ("GET", "/api/v1/resumes/{id:guid}/original"),
        ("GET", "/api/v1/resumes/parsed/{id:guid}/original"),
    ];

    private static readonly (string Method, string Route) Import = ("POST", "/api/v1/resumes/import");

    // These cost the same whatever the CV holds (#2538).
    private static readonly (string Method, string Route)[] NotMarked =
    [
        ("GET", "/api/v1/resumes/"),
        ("GET", "/api/v1/resumes/parsed/latest-pending"),
        ("GET", "/api/v1/resumes/parsed/{id:guid}/occupations"),
        ("POST", "/api/v1/resumes/"),
        ("PATCH", "/api/v1/resumes/{id:guid}"),
        ("PUT", "/api/v1/resumes/{id:guid}/set-as-primary"),
    ];

    private PartitionedRateLimiter<HttpContext> Limiter =>
        factory.Services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter.ShouldNotBeNull();

    [Fact]
    public async Task A_second_heavy_request_of_the_same_user_waits_on_every_endpoint_and_runs_when_the_first_is_done()
    {
        foreach (var (method, route) in Marked)
        {
            var user = Guid.NewGuid();
            var first = Limiter.AttemptAcquire(Request("GET", UploadedReview, user));
            first.IsAcquired.ShouldBeTrue();

            var second = Limiter.AcquireAsync(
                Request(method, route, user), cancellationToken: TestContext.Current.CancellationToken);
            second.IsCompleted.ShouldBeFalse($"{method} {route} must wait");

            first.Dispose();
            using var lease = await second;
            lease.IsAcquired.ShouldBeTrue($"{method} {route}");
        }
    }

    [Fact]
    public void The_other_endpoints_do_not_wait()
    {
        foreach (var (method, route) in NotMarked)
        {
            var user = Guid.NewGuid();
            using var review = Limiter.AttemptAcquire(Request("GET", UploadedReview, user));
            using var other = Limiter.AttemptAcquire(Request(method, route, user));

            review.IsAcquired.ShouldBeTrue();
            other.IsAcquired.ShouldBeTrue($"{method} {route}");
        }
    }

    // A new endpoint is measured and then named in one of the lists above.
    [Fact]
    public void Every_CV_endpoint_is_named_here() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1/resumes", StringComparison.Ordinal))
            .SelectMany(e => e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                .Select(method => (method, e.RoutePattern.RawText!)))
            .ShouldBe([.. Marked, .. Downloads, Import, .. NotMarked], ignoreOrder: true);

    [Fact]
    public async Task A_download_never_holds_up_a_page_and_a_third_download_waits()
    {
        var user = Guid.NewGuid();
        var first = Limiter.AttemptAcquire(Request(Downloads[0].Method, Downloads[0].Route, user));
        using var second = Limiter.AttemptAcquire(Request(Downloads[1].Method, Downloads[1].Route, user));
        first.IsAcquired.ShouldBeTrue();
        second.IsAcquired.ShouldBeTrue();

        using (var page = Limiter.AttemptAcquire(Request("GET", UploadedReview, user)))
        {
            page.IsAcquired.ShouldBeTrue();
        }

        var third = Limiter.AcquireAsync(
            Request(Downloads[0].Method, Downloads[0].Route, user), cancellationToken: TestContext.Current.CancellationToken);
        third.IsCompleted.ShouldBeFalse();

        first.Dispose();
        using var lease = await third;
        lease.IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public async Task An_import_never_holds_up_a_page_and_a_second_import_waits()
    {
        var user = Guid.NewGuid();
        var first = Limiter.AttemptAcquire(Request(Import.Method, Import.Route, user));
        first.IsAcquired.ShouldBeTrue();

        using (var page = Limiter.AttemptAcquire(Request("GET", UploadedReview, user)))
        {
            page.IsAcquired.ShouldBeTrue();
        }

        var second = Limiter.AcquireAsync(
            Request(Import.Method, Import.Route, user), cancellationToken: TestContext.Current.CancellationToken);
        second.IsCompleted.ShouldBeFalse();

        first.Dispose();
        using var lease = await second;
        lease.IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public void Another_user_does_not_wait()
    {
        using var first = Limiter.AttemptAcquire(Request("GET", UploadedReview, Guid.NewGuid()));
        using var other = Limiter.AttemptAcquire(Request("GET", UploadedReview, Guid.NewGuid()));

        other.IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public async Task A_full_queue_refuses_the_next_at_once()
    {
        var user = Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        using var first = Limiter.AttemptAcquire(Request("GET", UploadedReview, user));
        var waiting = Enumerable.Range(0, RateLimitingExtensions.HeavyCvRequestsWaitingPerUser)
            .Select(_ => Limiter.AcquireAsync(Request("GET", UploadedReview, user), cancellationToken: stop.Token).AsTask())
            .ToList();

        using (var refused = await Limiter.AcquireAsync(
            Request("GET", UploadedReview, user), cancellationToken: TestContext.Current.CancellationToken))
        {
            refused.IsAcquired.ShouldBeFalse();
        }

        // A caller that has gone away leaves the queue.
        await stop.CancelAsync();
        foreach (var request in waiting)
        {
            await Should.ThrowAsync<OperationCanceledException>(async () => (await request).Dispose());
        }
    }

    private DefaultHttpContext Request(string method, string route, Guid userId)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())])),
        };
        context.SetEndpoint(factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == route
                && e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Contains(method)));
        return context;
    }
}
