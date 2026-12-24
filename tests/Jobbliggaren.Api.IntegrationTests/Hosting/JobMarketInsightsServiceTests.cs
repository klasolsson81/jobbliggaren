using Jobbliggaren.Api.Hosting;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Hosting;

/// <summary>
/// The job market figures' composition and hosted service (ADR 0211): one singleton serves the reader and the tick, a failing
/// count cannot stop the API, and its log line names the failure's type alone. The loop is <c>SamplerLoopTests</c>'.
/// </summary>
public sealed class JobMarketInsightsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void AddJobMarketInsights_TheSampler_IsOneSingleton_AndTheServiceIsHosted()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IDateTimeProvider>());
        services.AddSingleton(Substitute.For<ISwedishCalendar>());
        services.AddSingleton(Substitute.For<ITaxonomyReadModel>());
        services.AddJobMarketInsights();
        using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        var sampler = provider.GetRequiredService<JobMarketPublicationSampler>();

        provider.GetRequiredService<IJobMarketPublicationReader>().ShouldBeSameAs(sampler);
        provider.GetRequiredService<IJobMarketPublicationSampler>().ShouldBeSameAs(sampler);
        provider.GetServices<IHostedService>().OfType<JobMarketInsightsService>().ShouldHaveSingleItem();
        sampler.Current.ShouldBeNull("nothing is known before the first count");
    }

    [Fact]
    public async Task Service_AFailingFirstCount_RunsAtOnceAndNeverFaultsTheHost()
    {
        var counted = new TaskCompletionSource();
        var sampler = Substitute.For<IJobMarketPublicationSampler>();
        sampler.SampleAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            counted.TrySetResult();
            return Task.FromException(new InvalidOperationException("boom"));
        });
        using var service = new JobMarketInsightsService(sampler, Substitute.For<ILogger<JobMarketInsightsService>>());

        await service.StartAsync(Ct);
        await counted.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await service.StopAsync(Ct);

        service.ExecuteTask.ShouldNotBeNull().IsFaulted.ShouldBeFalse("a faulted ExecuteAsync stops the whole API host");
    }

    [Fact]
    public async Task Tick_AFailure_IsLoggedByItsTypeAlone()
    {
        var sampler = Substitute.For<IJobMarketPublicationSampler>();
        sampler.SampleAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("Host=db;Password=hunter2")));
        var logger = new SinkLogger();
        using var service = new JobMarketInsightsService(sampler, logger);

        await service.TickAsync(Ct);

        var (level, message, exception) = logger.Lines.ShouldHaveSingleItem();
        level.ShouldBe(LogLevel.Warning);
        message.ShouldContain("InvalidOperationException");
        message.ShouldNotContain("hunter2");
        exception.ShouldBeNull("a sink writes the exception's message too");
    }

    private sealed class SinkLogger : ILogger<JobMarketInsightsService>
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add((logLevel, formatter(state, exception), exception));
    }
}
