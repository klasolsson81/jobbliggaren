using System.Net;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Polly;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Pins the SCB population client's retry predicate (ADR 0091): the framework's transient handling
/// (5xx, 408, connection-level exceptions) with one exclusion, a 429, which is never retried. SCB has
/// said the key is over its quota, and another attempt only adds to the count.
/// </summary>
public class ScbRetryPolicyTests
{
    [Fact]
    public void ShouldRetry_ReturnsFalseForHttp429()
    {
        // The framework's IsTransient treats a 429 as retryable. ScbRetryPolicy does not.
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);

        ScbRetryPolicy.ShouldRetry(Outcome.FromResult(response)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]   // 503 → framework-transient → retry
    [InlineData(HttpStatusCode.InternalServerError, true)]  // 500 → framework-transient → retry
    [InlineData(HttpStatusCode.RequestTimeout, true)]       // 408 → framework-transient → retry
    [InlineData(HttpStatusCode.TooManyRequests, false)]     // 429 → the deliberate exclusion → fail fast
    [InlineData(HttpStatusCode.OK, false)]                  // 200 → success is not transient → no retry
    [InlineData(HttpStatusCode.Unauthorized, false)]        // 401 → the key was refused; another attempt changes nothing
    [InlineData(HttpStatusCode.Forbidden, false)]           // 403 → likewise
    public void ShouldRetry_MatchesFrameworkTransientHandling_ExceptItExcludes429(
        HttpStatusCode status,
        bool expectedRetry)
    {
        using var response = new HttpResponseMessage(status);

        ScbRetryPolicy.ShouldRetry(Outcome.FromResult(response)).ShouldBe(expectedRetry);
    }

    [Fact]
    public void ShouldRetry_ReturnsTrueForHttpRequestException_FrameworkTreatsItAsTransient()
    {
        // No Result on the outcome → the 429 guard passes (null != 429) and the framework classifies a
        // connection-level HttpRequestException as transient, so a genuine network blip is retried.
        var outcome = Outcome.FromException<HttpResponseMessage>(new HttpRequestException());

        ScbRetryPolicy.ShouldRetry(outcome).ShouldBeTrue();
    }
}
