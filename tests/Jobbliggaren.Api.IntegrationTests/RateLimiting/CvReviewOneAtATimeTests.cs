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
/// #2535: one user's CV reviews run one at a time, whichever endpoint runs them. Read from the host's own
/// global limiter, the instance the middleware acquires from; the test holds every lease.
/// </summary>
[Collection("StrictRateLimit")]
public sealed class CvReviewOneAtATimeTests(StrictRateLimitApiFactory factory)
{
    private const string UploadedReview = "/api/v1/resumes/parsed/{id:guid}/review";

    private static readonly (string Method, string Route)[] Marked =
    [
        ("GET", UploadedReview),
        ("GET", "/api/v1/resumes/{id:guid}/review"),
        ("PUT", "/api/v1/resumes/{id:guid}/review/findings/{criterionId}/status"),
        ("POST", "/api/v1/resumes/parsed/{id:guid}/promote"),
        ("PUT", "/api/v1/resumes/{id:guid}/master"),
        ("PUT", "/api/v1/resumes/{id:guid}/language"),
    ];

    private PartitionedRateLimiter<HttpContext> Limiter =>
        factory.Services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter.ShouldNotBeNull();

    [Fact]
    public async Task A_second_review_of_the_same_user_waits_on_every_endpoint_and_runs_when_the_first_is_done()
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
        var waiting = Enumerable.Range(0, RateLimitingExtensions.CvReviewsWaitingPerUser)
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
