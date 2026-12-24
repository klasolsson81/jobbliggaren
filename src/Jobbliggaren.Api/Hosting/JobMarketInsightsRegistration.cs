using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;

namespace Jobbliggaren.Api.Hosting;

/// <summary>
/// Composes the public job market figures into the API and only the API (ADR 0212), as
/// <see cref="ListedJobAdSnapshotRegistration"/> does for the listed ads. Call it after <c>AddInfrastructure</c>: hosted
/// services start in order, and the taxonomy must be seeded before the first count reads it.
/// </summary>
internal static class JobMarketInsightsRegistration
{
    public static IServiceCollection AddJobMarketInsights(this IServiceCollection services)
    {
        services.AddSingleton<JobMarketPublicationSampler>();
        services.AddSingleton<IJobMarketPublicationReader>(sp => sp.GetRequiredService<JobMarketPublicationSampler>());
        services.AddSingleton<IJobMarketPublicationSampler>(sp => sp.GetRequiredService<JobMarketPublicationSampler>());
        services.AddHostedService<JobMarketInsightsService>();
        return services;
    }
}
