using System.Net;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Tests on the client exactly as <c>AddScbCompanyRegister</c> builds it: where the key goes, that it
/// reaches no log, that a refusal to start names the setting and never the value, and that a redirect
/// is not followed. Only the primary handler is replaced, so the default headers and the resilience
/// pipeline are the production ones.
///
/// <para>
/// The pipeline's rate limiter is process-wide, so these tests make one SCB call each. The traversal
/// itself is tested on a client built by hand (<c>ScbCompanyRegisterClientTraversalTests</c>), and
/// the pipeline's pace and retries in <c>ScbRegisterPipelineTests</c>.
/// </para>
/// </summary>
public class ScbCompanyRegisterRegistrationTests
{
    // A test value. It has the shape of a key and is no key.
    private const string Key = "test-key-test-key-test-key";

    private const string ClientName = nameof(IScbCompanyRegisterSource);

    // SCB's own answer to a request without a key, recorded 2026-12-14 (GET /v1/api-info).
    private const string Unauthorized =
        """{"type":"https://httpstatuses.com/401","title":"Unauthorized","status":401,"detail":"Invalid or missing API key.","instance":"/v1/api-info","traceId":"80000fc2-0002-d700-b63f-84710c7967bb"}""";

    private static ServiceProvider Build(
        HttpMessageHandler? handler = null, ScbCapturedLogs? logs = null,
        params (string Key, string? Value)[] settings)
    {
        var values = new Dictionary<string, string?>
        {
            ["ScbRegister:Enabled"] = "true",
            ["ScbRegister:ApiKey"] = Key,
        };
        foreach (var (key, value) in settings)
            values[key] = value;

        var services = new ServiceCollection();
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            if (logs is not null)
                builder.AddProvider(logs);
        });
        services.AddScbCompanyRegister(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        if (handler is not null)
            services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private static async Task<ScbSyncOutcome> RunAsync(IServiceProvider provider)
    {
        var outcome = new ScbSyncOutcome();
        var source = provider.GetRequiredService<IScbCompanyRegisterSource>();
        await foreach (var _ in source.StreamLegalEntitiesAsync(outcome, TestContext.Current.CancellationToken))
        {
        }

        return outcome;
    }

    [Fact]
    public void Disabled_RegistersTheNullSource_AndNeedsNoKey()
    {
        using var provider = Build(settings: [("ScbRegister:Enabled", "false"), ("ScbRegister:ApiKey", null)]);

        provider.GetRequiredService<IScbCompanyRegisterSource>().ShouldBeOfType<NullScbCompanyRegisterSource>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Enabled_WithoutAKey_RefusesToRegister_AndNamesTheSetting(string? key)
    {
        var refusal = Should.Throw<InvalidOperationException>(() => Build(settings: [("ScbRegister:ApiKey", key)]));

        refusal.Message.ShouldContain("ScbRegister:ApiKey");
        refusal.Message.ShouldContain("ScbRegister__ApiKey_FILE");
    }

    [Theory]
    [InlineData("first-line-Zx81\nsecond-line-Qp47")]
    [InlineData("two-words-Zx81 Qp47")]
    public void Enabled_WithAMalformedKey_RefusesToRegister_AndNeverRepeatsTheValue(string key)
    {
        var refusal = Should.Throw<InvalidOperationException>(() => Build(settings: [("ScbRegister:ApiKey", key)]));

        refusal.Message.ShouldContain("ScbRegister:ApiKey");
        refusal.ToString().ShouldNotContain("Zx81");
        refusal.ToString().ShouldNotContain("Qp47");
    }

    [Theory]
    [InlineData("http://apiafr.scb.se/v1/")]
    [InlineData("https://apiafr.scb.se.example.org/v1/")]
    [InlineData("https://privateapi.scb.se/nv0101/v1/sokpavar/")]
    public void Enabled_WithABaseUrlOffScbsHost_RefusesToRegister(string baseUrl)
    {
        var refusal = Should.Throw<InvalidOperationException>(() => Build(settings: [("ScbRegister:BaseUrl", baseUrl)]));

        refusal.Message.ShouldContain("ScbRegister:BaseUrl");
        refusal.ToString().ShouldNotContain(Key);
    }

    [Fact]
    public void ThePrimaryHandler_FollowsNoRedirect_AndKeepsThePlatformsCertificateValidation()
    {
        using var provider = Build();
        var builder = provider.GetRequiredService<HttpMessageHandlerBuilder>();
        builder.Name = ClientName;
        var factoryOptions = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(ClientName);
        foreach (var configure in factoryOptions.HttpMessageHandlerBuilderActions)
            configure(builder);

        var primary = builder.PrimaryHandler.ShouldBeOfType<SocketsHttpHandler>();
        primary.AllowAutoRedirect.ShouldBeFalse();
        primary.SslOptions.RemoteCertificateValidationCallback.ShouldBeNull();
        primary.SslOptions.ClientCertificates.ShouldBeNull();
    }

    [Fact]
    public async Task TheKey_TravelsInOneHeader_AndReachesNoLog_EvenAtTrace()
    {
        using var handler = new ScbRecordingHandler(_ =>
            ScbRecordingHandler.Problem(HttpStatusCode.Unauthorized, Unauthorized));
        using var logs = new ScbCapturedLogs();
        await using var provider = Build(handler, logs);

        var outcome = await RunAsync(provider);

        // SCB refused the key: the run stops on the spot.
        outcome.StoppedByStatusCode.ShouldBe(401);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.Uri.ShouldBe(new Uri("https://apiafr.scb.se/v1/api-info"));

        // In the header SCB reads it from, once, and nowhere else in the request.
        request.Headers.Where(header => header.Key == ScbCompanyRegisterClient.ApiKeyHeaderName)
            .ShouldHaveSingleItem().Value.ShouldBe(Key);
        request.Headers.Where(header => header.Key != ScbCompanyRegisterClient.ApiKeyHeaderName)
            .ShouldAllBe(header => !header.Value.Contains(Key));
        request.Uri.AbsoluteUri.ShouldNotContain(Key);

        // In no log line, by any route, at any level. The factory's own loggers, which write request
        // headers at Trace, are not there at all.
        logs.Entries.ShouldNotBeEmpty();
        logs.Everything.ShouldNotContain(Key);
        logs.Entries.ShouldNotContain(entry =>
            entry.Category.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal));

        // A 401 is logged as its status and nothing from its body.
        logs.Everything.ShouldContain("401");
        logs.Everything.ShouldNotContain("Invalid or missing API key");
        logs.Everything.ShouldNotContain("traceId");
    }

    [Fact]
    public async Task AnErrorBodyThatRepeatsTheKey_IsLoggedWithTheKeyCutOut()
    {
        // SCB echoing a request header in a problem document is not something its contract shows. If it
        // ever does, the reason this build logs for a refused call must not carry the key.
        using var handler = new ScbRecordingHandler(_ => ScbRecordingHandler.Problem(
            HttpStatusCode.BadRequest,
            $$"""{"title":"Bad Request","status":400,"detail":"Unexpected header X-API-Key: {{Key}}"}"""));
        using var logs = new ScbCapturedLogs();
        await using var provider = Build(handler, logs);

        var outcome = await RunAsync(provider);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        outcome.StoppedByStatusCode.ShouldBeNull();
        handler.Requests.ShouldHaveSingleItem();
        logs.Everything.ShouldContain("Unexpected header");
        logs.Everything.ShouldContain(ScbCompanyRegisterClient.RedactedKey);
        logs.Everything.ShouldNotContain(Key);
    }

    [Fact]
    public async Task ARedirectAnswer_IsARefusal_AndEndsTheRunWithoutASecondRequest()
    {
        using var handler = new ScbRecordingHandler(_ =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://example.org/v1/api-info");
            return redirect;
        });
        await using var provider = Build(handler);

        var outcome = await RunAsync(provider);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests.ShouldHaveSingleItem().Uri.Host.ShouldBe(ScbRegisterOptions.ApiHost);
    }

    [Fact]
    public async Task A429_IsSentOnce_ThroughTheProductionPipeline_AndStopsTheRun()
    {
        using var handler = new ScbRecordingHandler(_ =>
        {
            var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            refusal.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return refusal;
        });
        await using var provider = Build(handler);

        var outcome = await RunAsync(provider);

        handler.Requests.ShouldHaveSingleItem();
        outcome.StoppedByStatusCode.ShouldBe(429);
    }
}
