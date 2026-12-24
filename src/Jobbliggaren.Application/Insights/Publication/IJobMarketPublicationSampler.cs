namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>Counts and publishes the job market figures when a new count is due. Called from the Api's hosted service.</summary>
public interface IJobMarketPublicationSampler
{
    Task SampleAsync(CancellationToken cancellationToken);
}
