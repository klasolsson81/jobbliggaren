namespace Jobbliggaren.Application.Insights.Common;

/// <summary>
/// Everything that is published about the job market, and the only form of it that leaves the count: the figures as the page
/// reads them, and every published count per län and occupation group for the CSV file. Nothing unsuppressed is in it.
/// </summary>
/// <param name="OccupationGroupCounts">The whole country first, then the län in Swedish order; most ads first in each.</param>
public sealed record JobMarketPublication(
    JobMarketInsightsDto Insights,
    IReadOnlyList<OccupationGroupCountDto> OccupationGroupCounts);

/// <param name="RegionConceptId"><see langword="null"/> for the whole country.</param>
public sealed record OccupationGroupCountDto(
    string? RegionConceptId,
    string? RegionName,
    string OccupationGroupConceptId,
    string OccupationGroupName,
    int NewAds);
