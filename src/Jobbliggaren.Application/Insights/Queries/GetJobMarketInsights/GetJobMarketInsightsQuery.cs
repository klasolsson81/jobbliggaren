using Jobbliggaren.Application.Insights.Common;
using Mediator;

namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsights;

/// <summary>
/// The published job market figures (ADR 0212). Deliberately not an <c>IAuthenticatedRequest</c>: anyone may read them.
/// <see langword="null"/> when nothing is published, which the endpoint answers with a 503, never with zeros.
/// </summary>
public sealed record GetJobMarketInsightsQuery : IQuery<JobMarketInsightsDto?>;
