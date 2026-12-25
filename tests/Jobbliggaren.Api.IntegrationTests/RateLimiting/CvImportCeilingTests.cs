using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using Jobbliggaren.Api.Hosting;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.RateLimiting;

/// <summary>
/// #2554: every user's CV imports together. The first tests read the host's own global limiter, the instance the
/// middleware acquires from, and hold the leases that other users' imports hold in production.
/// </summary>
[Collection("StrictRateLimit")]
public sealed class CvImportCeilingTests(StrictRateLimitApiFactory factory)
{
    private const string Import = "/api/v1/resumes/import";
    private const string Review = "/api/v1/resumes/{id:guid}/review";

    private static readonly RateLimitingOptions.CvImportCeilingOptions Production = new RateLimitingOptions().CvImportCeiling;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private PartitionedRateLimiter<HttpContext> Limiter =>
        factory.Services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter.ShouldNotBeNull();

    [Fact]
    public async Task An_import_over_the_ceiling_waits_whoever_sends_it_and_runs_when_a_place_is_free()
    {
        var held = TakeEveryPlace();
        try
        {
            var next = Limiter.AcquireAsync(Request(Import, Guid.NewGuid()), cancellationToken: Ct);
            next.IsCompleted.ShouldBeFalse();

            using (var other = Limiter.AttemptAcquire(Request(Review, Guid.NewGuid())))
                other.IsAcquired.ShouldBeTrue("only imports are counted");

            held[0].Dispose();
            using var lease = await next;
            lease.IsAcquired.ShouldBeTrue();
        }
        finally
        {
            held.ForEach(lease => lease.Dispose());
        }
    }

    [Fact]
    public async Task An_import_that_finds_no_place_in_time_is_answered_that_the_server_is_busy_and_nothing_is_saved()
    {
        var session = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            factory, $"ceiling-{Guid.NewGuid():N}@jobbliggaren.test", ct: Ct);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session);
        var before = await UploadsAsync();

        var held = TakeEveryPlace();
        try
        {
            using var file = new ByteArrayContent("%PDF-1.7"u8.ToArray());
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            using var form = new MultipartFormDataContent { { file, "file", "cv.pdf" } };

            var response = await client.PostAsync(Import, form, Ct);

            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            problem.GetProperty("title").GetString().ShouldBe("Resume.ServerBusy");
        }
        finally
        {
            held.ForEach(lease => lease.Dispose());
        }

        (await UploadsAsync()).ShouldBe(before);
    }

    [Fact]
    public async Task A_users_second_import_waits_in_the_users_own_line_and_takes_no_place()
    {
        using var limiter = Ceiling(atOnce: 2, present: 10, TimeSpan.FromSeconds(30));
        var user = Guid.NewGuid();
        using var first = await limiter.AcquireAsync(Request(Import, user), cancellationToken: Ct);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var second = limiter.AcquireAsync(Request(Import, user), cancellationToken: stop.Token);
        second.IsCompleted.ShouldBeFalse();

        using (var another = limiter.AttemptAcquire(Request(Import, Guid.NewGuid())))
            another.IsAcquired.ShouldBeTrue();

        await stop.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(async () => await second);
    }

    [Fact]
    public async Task An_import_is_turned_away_when_the_wait_has_passed()
    {
        using var limiter = Ceiling(atOnce: 1, present: 10, TimeSpan.FromMilliseconds(50));
        using var held = limiter.AttemptAcquire(Request(Import, Guid.NewGuid()));
        var user = Guid.NewGuid();

        using (var refused = await limiter.AcquireAsync(Request(Import, user), cancellationToken: Ct))
        {
            refused.IsAcquired.ShouldBeFalse();
            CvImportCeiling.Refused(refused).ShouldBeTrue();
        }

        // It left the line and the user's own line behind it.
        held.Dispose();
        using var again = limiter.AttemptAcquire(Request(Import, user));
        again.IsAcquired.ShouldBeTrue();
    }

    [Fact]
    public async Task Imports_over_the_number_that_may_be_present_are_turned_away_at_once_and_those_that_wait_count()
    {
        using var limiter = Ceiling(atOnce: 1, present: 3, TimeSpan.FromSeconds(30));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var user = Guid.NewGuid();
        using var first = limiter.AttemptAcquire(Request(Import, user));
        var inOwnLine = limiter.AcquireAsync(Request(Import, user), cancellationToken: stop.Token).AsTask();
        var forAPlace = limiter.AcquireAsync(Request(Import, Guid.NewGuid()), cancellationToken: stop.Token).AsTask();

        var fourth = limiter.AcquireAsync(Request(Import, Guid.NewGuid()), cancellationToken: Ct);
        fourth.IsCompleted.ShouldBeTrue();
        using (var refused = await fourth)
            CvImportCeiling.Refused(refused).ShouldBeTrue();

        // A caller that has gone away leaves its line, and is not told that the server is busy.
        await stop.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => inOwnLine);
        await Should.ThrowAsync<OperationCanceledException>(() => forAPlace);
        using var fifth = limiter.AcquireAsync(Request(Import, Guid.NewGuid()), cancellationToken: Ct).AsTask();
        fifth.IsCompleted.ShouldBeFalse("there is room to wait again");
        first.Dispose();
        (await fifth).Dispose();
    }

    [Fact]
    public void The_numbers_keep_their_relations()
    {
        Production.AtOnce.ShouldBe(PdfReaderLimits.ReadersAtOnce, "an import in memory never waits for a reader");
        Production.Present.ShouldBeGreaterThan(
            HeavyCvWorkMetadata.Import.AtOnce + RateLimitingExtensions.HeavyCvRequestsWaitingPerUser,
            "one user cannot take them all");
        // The edge ends a body after 10 seconds, the wait included, and an answer after 30.
        var wait = TimeSpan.FromMilliseconds(Production.WaitMilliseconds);
        wait.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(3));
        (wait + PdfReaderLimits.Deadline).ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void A_connection_holds_little_of_a_body_nobody_has_read()
    {
        factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits.MaxRequestBufferSize
            .ShouldBe(UnreadBodies.BytesPerConnection);

        // A size of its own is what stops the kernel from growing it. Linux reports twice what was asked for.
        using var socket = factory.Services.GetRequiredService<IOptions<SocketTransportOptions>>().Value
            .CreateBoundListenSocket(new IPEndPoint(IPAddress.Loopback, 0));
        socket.ReceiveBufferSize.ShouldBeInRange(UnreadBodies.BytesPerConnection, 2 * UnreadBodies.BytesPerConnection);
    }

    private List<RateLimitLease> TakeEveryPlace()
    {
        var held = Enumerable.Range(0, Production.AtOnce)
            .Select(_ => Limiter.AttemptAcquire(Request(Import, Guid.NewGuid())))
            .ToList();
        held.ShouldAllBe(lease => lease.IsAcquired);
        return held;
    }

    private static PartitionedRateLimiter<HttpContext> Ceiling(int atOnce, int present, TimeSpan wait) =>
        CvImportCeiling.Around(
            PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetConcurrencyLimiter(
                context.User.FindFirstValue(JwtRegisteredClaimNames.Sub)!,
                _ => new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 16 })),
            new() { AtOnce = atOnce, Present = present, WaitMilliseconds = (int)wait.TotalMilliseconds });

    private async Task<int> UploadsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ParsedResumes.IgnoreQueryFilters().CountAsync(Ct);
    }

    private DefaultHttpContext Request(string route, Guid userId)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())])),
        };
        context.SetEndpoint(factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText == route));
        return context;
    }
}
