using Jobbliggaren.Application.Insights.Publication;

namespace Jobbliggaren.Api.Hosting;

/// <summary>
/// Keeps the public job market figures counted on <see cref="SamplerLoop"/> (ADR 0212): once when the API starts, so a
/// release answers as soon as the first count is done, then when a check finds that the daily count is due.
/// </summary>
public sealed partial class JobMarketInsightsService(
    IJobMarketPublicationSampler sampler,
    ILogger<JobMarketInsightsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await SamplerLoop.RunAsync(JobMarketPublicationLimits.CheckInterval, TickAsync, stoppingToken);

    internal Task TickAsync(CancellationToken stoppingToken) =>
        SamplerLoop.GuardAsync(
            sampler.SampleAsync, exception => LogTickFailed(logger, exception.GetType().Name), stoppingToken);

    [LoggerMessage(EventId = 6402, Level = LogLevel.Warning,
        Message = "JobMarketInsightsService: a count of the job market figures failed ({ExceptionType}); the previous publication is kept and the next check tries again.")]
    private static partial void LogTickFailed(ILogger logger, string exceptionType);
}
