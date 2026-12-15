using System.Diagnostics;
using System.Net;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// The resilience pipeline <c>AddScbCompanyRegister</c> registers, exercised through the named
/// <see cref="HttpClient"/> the container builds. Only the primary handler and the clock the retry
/// waits on are replaced. The rate limiter is the production one, process-wide and on real time, so
/// these tests take a few seconds and assert lower bounds only.
/// </summary>
public class ScbRegisterPipelineTests
{
    private const string ClientName = nameof(IScbCompanyRegisterSource);

    private static (ServiceProvider Provider, RecordedWaits Clock) Build(HttpMessageHandler handler)
    {
        var clock = new RecordedWaits();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddScbCompanyRegister(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ScbRegister:Enabled"] = "true",
                ["ScbRegister:ApiKey"] = "test-key-test-key-test-key",
            })
            .Build());
        services.AddHttpClient(ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return (services.BuildServiceProvider(), clock);
    }

    [Fact]
    public async Task AServerErrorOnEveryAttempt_IsRetriedThreeTimes_AndComesBackAsTheAnswer_CallAfterCall()
    {
        var sent = new List<long>();
        using var handler = new ScbRecordingHandler(_ =>
        {
            sent.Add(Stopwatch.GetTimestamp());
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        });
        var (provider, clock) = Build(handler);
        await using var _ = provider;
        var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        // Two calls in a row. Eight failures within seconds of each other: a circuit breaker in the
        // pipeline would answer the second call with an exception instead of SCB's status.
        using var first = await http.GetAsync("api-info", TestContext.Current.CancellationToken);
        using var second = await http.GetAsync("api-info", TestContext.Current.CancellationToken);

        first.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        second.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        handler.Requests.Count.ShouldBe(8);

        // Fixed waits, no jitter.
        TimeSpan[] backoff = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];
        clock.Waits.ShouldBe([.. backoff, .. backoff]);

        // The limiter paces calls, not attempts: the four attempts of one call are not spread over
        // its two-second periods.
        Stopwatch.GetElapsedTime(sent[0], sent[3]).ShouldBeLessThan(TimeSpan.FromSeconds(1.5));
    }

    [Fact]
    public async Task CallsThroughThePipeline_ArePaced_ByTheRegisteredLimiter()
    {
        var sent = new List<long>();
        using var handler = new ScbRecordingHandler(_ =>
        {
            sent.Add(Stopwatch.GetTimestamp());
            return ScbRecordingHandler.Json("{}");
        });
        var (provider, _) = Build(handler);
        await using var __ = provider;
        var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(ClientName);

        for (var i = 0; i < 3; i++)
        {
            using var response = await http.GetAsync("api-info", TestContext.Current.CancellationToken);
        }

        // One permit, one back every two seconds. The first call may find a permit waiting; the
        // second and third each need a new one, a full period apart. Other tests share the limiter
        // and can only make the gap longer.
        Stopwatch.GetElapsedTime(sent[0], sent[2]).ShouldBeGreaterThan(TimeSpan.FromSeconds(1.8));
    }

    /// <summary>A clock whose timers fire at once and that keeps the wait each one was asked for.</summary>
    private sealed class RecordedWaits : TimeProvider
    {
        private readonly List<TimeSpan> _waits = [];

        public IReadOnlyList<TimeSpan> Waits
        {
            get
            {
                lock (_waits)
                    return [.. _waits];
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (_waits)
                _waits.Add(dueTime);
            ThreadPool.QueueUserWorkItem(_ => callback(state));
            return new Fired();
        }

        private sealed class Fired : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
