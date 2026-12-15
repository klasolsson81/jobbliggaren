using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Scb;

/// <summary>
/// The retry predicate for the SCB population client (ADR 0198). It is the framework's transient
/// handling (<see cref="HttpClientResiliencePredicates.IsTransient"/>: 5xx, 408, timeouts,
/// <c>HttpRequestException</c>) with one deliberate exclusion: a 429 is never retried. SCB has said
/// the key is over its quota, and another attempt would only add a rejected call to the same count.
/// A 401 and a 403 are not transient to begin with. The client ends the whole run on any of the
/// three. The 429 rule was decided on 2026-07-05 for the certificate API and kept on 2026-12-14 for
/// the API-key API. Kept apart from the wiring in <c>AddScbCompanyRegister</c> so the decision is
/// testable on its own.
/// </summary>
internal static class ScbRetryPolicy
{
    /// <summary>True for a framework-transient failure other than a 429.</summary>
    public static bool ShouldRetry(Outcome<HttpResponseMessage> outcome) =>
        outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests
        && HttpClientResiliencePredicates.IsTransient(outcome);
}
