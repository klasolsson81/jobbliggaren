using System.Net;
using System.Text;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// How the SCB client behaves when SCB does not answer as its contract says. None of these states is
/// one this build has seen SCB produce; each is declared as "SCB answers otherwise", and what is
/// asserted is only that the run degrades safely: it stops or latches, and it logs nothing it should
/// not.
/// </summary>
public class ScbCompanyRegisterClientFailureTests
{
    private const string Key = "test-key-test-key-test-key";

    private static (ScbCompanyRegisterClient Client, ScbCapturedLogs Logs) Client(HttpMessageHandler handler)
    {
        var logs = new ScbCapturedLogs();
        var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://apiafr.scb.se/v1/") };
        return (new ScbCompanyRegisterClient(
            http, Options.Create(new ScbRegisterOptions { Enabled = true, ApiKey = Key }),
            factory.CreateLogger<ScbCompanyRegisterClient>()), logs);
    }

    private static async Task<ScbSyncOutcome> RunAsync(ScbCompanyRegisterClient client)
    {
        var outcome = new ScbSyncOutcome();
        await foreach (var _ in client.StreamLegalEntitiesAsync(outcome, TestContext.Current.CancellationToken))
        {
        }

        return outcome;
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task AStoppingStatus_EndsTheRunOnTheSpot_AndIsRecordedAsItself(HttpStatusCode status)
    {
        using var handler = new ScbRecordingHandler(_ => new HttpResponseMessage(status));
        var (client, _) = Client(handler);

        var outcome = await RunAsync(client);

        outcome.StoppedByStatusCode.ShouldBe((int)status);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A429_LogsRetryAfterAsANumberOfSeconds_AndNothingFromTheBody()
    {
        using var handler = new ScbRecordingHandler(_ =>
        {
            var response = ScbRecordingHandler.Problem(
                HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests","detail":"quota-detail-text"}""");
            response.Headers.TryAddWithoutValidation("Retry-After", "37");
            return response;
        });
        var (client, logs) = Client(handler);

        await RunAsync(client);

        logs.Everything.ShouldContain("429");
        logs.Everything.ShouldContain("37");
        logs.Everything.ShouldNotContain("quota-detail-text");
    }

    [Fact]
    public async Task ARetryAfterThatIsNotSeconds_IsNotLogged()
    {
        using var handler = new ScbRecordingHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.TryAddWithoutValidation("Retry-After", "soon-ish-marker");
            return response;
        });
        var (client, logs) = Client(handler);

        var outcome = await RunAsync(client);

        outcome.StoppedByStatusCode.ShouldBe(429);
        logs.Everything.ShouldNotContain("soon-ish-marker");
    }

    [Fact]
    public async Task AnAnswerOverItsByteCap_IsNeverParsed_AndLatchesTheRun()
    {
        // The dataset-date answer is a few hundred bytes. One that is larger than the cap for small
        // answers is something else, possibly a page of rows on the wrong path.
        var oversized = "{\"apiNamn\":\"" + new string('x', ScbCompanyRegisterClient.MaxSmallResponseBytes) + "\"}";
        using var handler = new ScbRecordingHandler(_ => ScbRecordingHandler.Json(oversized));
        var (client, logs) = Client(handler);

        var outcome = await RunAsync(client);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        outcome.StoppedByStatusCode.ShouldBeNull();
        handler.Requests.ShouldHaveSingleItem();
        logs.Everything.ShouldContain(nameof(ScbResponseTooLargeException));
        logs.Everything.ShouldNotContain("xxxxxxxx");
    }

    [Fact]
    public async Task AnAnswerThatIsNotTheDocumentedJson_Latches_AndItsTextIsNotLogged()
    {
        using var handler = new ScbRecordingHandler(_ =>
            ScbRecordingHandler.Json("""{"apiNamn": "marker-in-body", "senasteUppdateringsDatum": 20261214}"""));
        var (client, logs) = Client(handler);

        var outcome = await RunAsync(client);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests.ShouldHaveSingleItem();
        logs.Everything.ShouldContain("JsonException");
        logs.Everything.ShouldNotContain("marker-in-body");
        logs.Everything.ShouldNotContain("20261214");
    }

    [Fact]
    public async Task ADatasetDateAnswerWithNoDate_Latches_AndRequestsNothingMore()
    {
        using var handler = new ScbRecordingHandler(_ => ScbRecordingHandler.Json("""{"apiNamn":"x"}"""));
        var (client, _) = Client(handler);

        var outcome = await RunAsync(client);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests.ShouldHaveSingleItem();
    }

    private static HttpResponseMessage Refusal(string body) =>
        new(HttpStatusCode.BadRequest) { Content = new StringContent(body, Encoding.UTF8, "application/problem+json") };

    [Fact]
    public async Task ReadReason_ReturnsTheBodyOnOneLine()
    {
        using var response = Refusal("line one\r\nline two\ttabbed\u2028separated\u2029again");

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, Key, TestContext.Current.CancellationToken);

        reason.ShouldBe("line one  line two tabbed separated again");
    }

    [Fact]
    public async Task ReadReason_ClipsALongBody_AndSaysSo()
    {
        using var response = Refusal(new string('a', 900));

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, Key, TestContext.Current.CancellationToken);

        reason.ShouldBe(new string('a', 500) + "…");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \r\n\t ")]
    public async Task ReadReason_NamesAnEmptyBody(string body)
    {
        using var response = Refusal(body);

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, Key, TestContext.Current.CancellationToken);

        reason.ShouldBe("(empty body)");
    }

    [Fact]
    public async Task ReadReason_CutsOutEveryOccurrenceOfTheKey()
    {
        using var response = Refusal($"got {Key} and again {Key}.");

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, Key, TestContext.Current.CancellationToken);

        reason.ShouldBe($"got {ScbCompanyRegisterClient.RedactedKey} and again {ScbCompanyRegisterClient.RedactedKey}.");
    }

    [Fact]
    public async Task ReadReason_CutsOutAKeyTheByteCapSplit()
    {
        // The body is read 2 048 bytes deep: ten whole keys of 200 characters, then the first 48
        // characters of an eleventh. An exact-match scrub alone would leave those 48 in the reason.
        var longKey = string.Concat(Enumerable.Range(0, 50).Select(i => $"{i:D3}-"));
        var body = string.Concat(Enumerable.Repeat(longKey, 11)) + " trailing";
        using var response = Refusal(body);

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, longKey, TestContext.Current.CancellationToken);

        reason.ShouldBe(string.Concat(Enumerable.Repeat(ScbCompanyRegisterClient.RedactedKey, 10)) + "…");
    }

    [Fact]
    public async Task ReadReason_WithNoKeyConfigured_StillReturnsTheBody()
    {
        using var response = Refusal("plain refusal");

        var reason = await ScbCompanyRegisterClient.ReadReasonAsync(
            response, apiKey: null, TestContext.Current.CancellationToken);

        reason.ShouldBe("plain refusal");
    }

    [Fact]
    public async Task TheCappedStream_YieldsABodyUpToItsCap_AndThrowsOnTheReadThatPassesIt()
    {
        var bytes = Encoding.UTF8.GetBytes(new string('x', 100));

        await using (var within = new ScbCappedReadStream(new MemoryStream(bytes), maxBytes: 100))
        {
            using var copy = new MemoryStream();
            await within.CopyToAsync(copy, TestContext.Current.CancellationToken);
            copy.Length.ShouldBe(100);
        }

        await using var over = new ScbCappedReadStream(new MemoryStream(bytes), maxBytes: 99);
        await Should.ThrowAsync<ScbResponseTooLargeException>(async () =>
            await over.CopyToAsync(Stream.Null, TestContext.Current.CancellationToken));
    }
}
