using Jobbliggaren.Application.Insights.Common;
using Mediator;

namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsights;

public sealed class GetJobMarketInsightsQueryHandler(IJobMarketPublicationReader publications)
    : IQueryHandler<GetJobMarketInsightsQuery, JobMarketInsightsDto?>
{
    public ValueTask<JobMarketInsightsDto?> Handle(
        GetJobMarketInsightsQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(publications.Current?.Insights);
}
