using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

/// <summary>
/// #2538: a JSON body that names or holds a CV is limited to what a CV needs. The limit is the server's own,
/// so the second test runs on Kestrel; the in-memory test server does not apply it.
/// </summary>
[Collection("Api")]
public class ResumeBodySizeTests(ApiFactory factory)
{
    private const long WholeCv = 4L * 1024 * 1024;
    private const long FewFields = 64L * 1024;

    [Fact]
    public void Every_JSON_body_has_its_limit()
    {
        _ = factory.CreateClient();

        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1/resumes", StringComparison.Ordinal)
                && e.Metadata.GetMetadata<IAcceptsMetadata>() is not null)
            .Select(e => (
                e.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0],
                e.RoutePattern.RawText!,
                e.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize))
            .ShouldBe(
                [
                    ("POST", "/api/v1/resumes/", FewFields),
                    ("PATCH", "/api/v1/resumes/{id:guid}", FewFields),
                    ("PUT", "/api/v1/resumes/{id:guid}/language", FewFields),
                    ("PUT", "/api/v1/resumes/{id:guid}/review/findings/{criterionId}/status", FewFields),
                    ("PUT", "/api/v1/resumes/{id:guid}/master", WholeCv),
                    ("POST", "/api/v1/resumes/parsed/{id:guid}/promote", WholeCv),
                ],
                ignoreOrder: true);
    }

    [Fact]
    public async Task A_larger_body_is_refused_and_one_within_the_limit_is_read()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = factory.WithWebHostBuilder(builder => builder.UseUrls("http://127.0.0.1:0"));
        host.UseKestrel(0);
        using var startup = host.CreateClient();
        var address = host.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>().ShouldNotBeNull().Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthTestHelpers.RegisterAndGetSessionIdAsync(
                factory, email: $"body-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct));

        (await StatusAsync(HttpMethod.Post, "", FewFields)).ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await StatusAsync(HttpMethod.Post, "", FewFields - 1024)).ShouldBe(HttpStatusCode.BadRequest);

        var master = $"/{Guid.NewGuid()}/master";
        (await StatusAsync(HttpMethod.Put, master, WholeCv)).ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await StatusAsync(HttpMethod.Put, master, WholeCv - 1024)).ShouldBe(HttpStatusCode.BadRequest);

        // The filler makes the body a little longer than asked for, never shorter.
        async Task<HttpStatusCode> StatusAsync(HttpMethod method, string path, long length)
        {
            using var request = new HttpRequestMessage(method, $"/api/v1/resumes{path}")
            {
                Content = JsonContent.Create(new { name = new string('a', (int)length) }),
            };
            using var response = await client.SendAsync(request, ct);
            return response.StatusCode;
        }
    }
}
