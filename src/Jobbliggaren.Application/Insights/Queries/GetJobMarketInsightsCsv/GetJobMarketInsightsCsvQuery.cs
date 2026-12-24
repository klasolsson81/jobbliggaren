using Mediator;

namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;

/// <summary>One published figure as a CSV file (ADR 0212), open to anyone like the figures themselves.</summary>
/// <param name="Figure">One of <see cref="JobMarketCsvFigures"/>.</param>
public sealed record GetJobMarketInsightsCsvQuery(string Figure) : IQuery<JobMarketCsvAnswer>;
