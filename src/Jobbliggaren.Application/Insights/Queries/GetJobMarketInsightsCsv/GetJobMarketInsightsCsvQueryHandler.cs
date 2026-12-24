using Jobbliggaren.Application.Insights.Common;
using Mediator;

namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;

public sealed class GetJobMarketInsightsCsvQueryHandler(IJobMarketPublicationReader publications)
    : IQueryHandler<GetJobMarketInsightsCsvQuery, JobMarketCsvAnswer>
{
    public ValueTask<JobMarketCsvAnswer> Handle(
        GetJobMarketInsightsCsvQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Answer(query.Figure));

    private JobMarketCsvAnswer Answer(string figure)
    {
        if (!JobMarketCsvFigures.All.Contains(figure))
            return new JobMarketCsvAnswer.NoSuchFigure();

        if (publications.Current is not { } publication)
            return new JobMarketCsvAnswer.Unavailable();

        var newestWeek = JobMarketCsv.Name(publication.Insights.Weeks[^1]);
        return new JobMarketCsvAnswer.Available(
            JobMarketCsv.Render(figure, publication), $"jobbliggaren-{figure}-{newestWeek}.csv");
    }
}
