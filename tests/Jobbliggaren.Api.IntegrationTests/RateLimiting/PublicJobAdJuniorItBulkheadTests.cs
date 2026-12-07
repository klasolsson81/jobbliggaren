using System.Net;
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
/// #2297 — the open junior IT list's route bulkhead, read from the host's own global limiter, the instance the
/// middleware acquires from, on a host with the production numbers. Every lease is held by the test, so the bound is
/// exact: the route admits <see cref="RateLimitingOptions.PublicJobAdJuniorItBulkhead"/>'s permits across addresses,
/// refuses the next at once, admits again when one is released, and leaves the catalogue's route unlimited.
/// </summary>
[Collection("StrictRateLimit")]
public sealed class PublicJobAdJuniorItBulkheadTests(StrictRateLimitApiFactory factory)
{
    private const string JuniorRoute = "/api/v1/public/job-ads/junior";
    private const string CatalogueRoute = "/api/v1/public/job-ads/catalogue";

    [Fact]
    public async Task The_junior_route_admits_its_permits_across_addresses_refuses_the_next_and_admits_again_on_release()
    {
        var permits = new RateLimitingOptions().PublicJobAdJuniorItBulkhead.PermitLimit;
        var limiter = factory.Services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter
            .ShouldNotBeNull();
        var address = 0;
        DefaultHttpContext Junior() => RequestTo(JuniorRoute, ++address);

        var held = new List<RateLimitLease>();
        try
        {
            for (var permit = 0; permit < permits; permit++)
            {
                var lease = limiter.AttemptAcquire(Junior());
                held.Add(lease);
                lease.IsAcquired.ShouldBeTrue($"permit {permit + 1} of {permits}");
            }

            using (var refused = limiter.AttemptAcquire(Junior()))
                refused.IsAcquired.ShouldBeFalse();

            // The middleware acquires asynchronously, where a queue would wait for a permit.
            var waited = limiter.AcquireAsync(Junior(), cancellationToken: TestContext.Current.CancellationToken);
            waited.IsCompleted.ShouldBeTrue();
            using (var refused = await waited)
                refused.IsAcquired.ShouldBeFalse();

            for (var call = 0; call <= permits; call++)
            {
                using var catalogue = limiter.AttemptAcquire(RequestTo(CatalogueRoute, ++address));
                catalogue.IsAcquired.ShouldBeTrue($"catalogue call {call + 1}");
            }

            held[0].Dispose();
            held.RemoveAt(0);
            var next = limiter.AttemptAcquire(Junior());
            held.Add(next);
            next.IsAcquired.ShouldBeTrue();
        }
        finally
        {
            foreach (var lease in held)
                lease.Dispose();
        }
    }

    private DefaultHttpContext RequestTo(string route, int address)
    {
        var endpoint = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == route);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = new IPAddress([192, 0, 2, (byte)address]);
        context.SetEndpoint(endpoint);
        return context;
    }
}
