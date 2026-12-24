using System.Text.Json.Serialization;

namespace Jobbliggaren.Application.Insights.Common;

/// <summary>
/// The public job market figures (#2485, ADR 0211), as <c>GET /api/v1/insights/job-market</c> answers them. Every count
/// has passed the privacy floor. The web page is written against this shape.
/// </summary>
/// <param name="ComputedAt">When the counts were read, in UTC and whole seconds.</param>
/// <param name="Weeks">The newest complete ISO weeks, oldest first.</param>
/// <param name="Period">The newest closed block of four of those weeks, taken together. It is not always the last four.</param>
/// <param name="UnspecifiedRegion">Ads without a län, or with one the taxonomy does not know.</param>
public sealed record JobMarketInsightsDto(
    DateTime ComputedAt,
    IReadOnlyList<InsightWeekDto> Weeks,
    InsightPeriodDto Period,
    NationalInsightsDto National,
    IReadOnlyList<RegionInsightsDto> Regions,
    UnspecifiedRegionInsightsDto UnspecifiedRegion);

public sealed record InsightWeekDto(int IsoYear, int IsoWeek, DateOnly StartDate, DateOnly EndDate);

public sealed record InsightPeriodDto(DateOnly StartDate, DateOnly EndDate, int WeekCount);

/// <param name="Weekly">Aligned with <see cref="JobMarketInsightsDto.Weeks"/>.</param>
/// <param name="TopOccupationGroups">Published counts only, most ads first.</param>
public sealed record NationalInsightsDto(
    IReadOnlyList<NationalCountsDto> Weekly,
    NationalCountsDto Period,
    IReadOnlyList<OccupationGroupInsightDto> TopOccupationGroups);

public sealed record NationalCountsDto(InsightCellDto NewAds, InsightCellDto RemoteAds);

public sealed record RegionInsightsDto(
    string ConceptId,
    string Name,
    IReadOnlyList<InsightCellDto> Weekly,
    InsightCellDto Period,
    IReadOnlyList<OccupationGroupInsightDto> TopOccupationGroups);

public sealed record UnspecifiedRegionInsightsDto(IReadOnlyList<InsightCellDto> Weekly, InsightCellDto Period);

/// <param name="HasPublicFilter">Whether the public catalogue can be filtered on the group. The page links only those.</param>
public sealed record OccupationGroupInsightDto(string ConceptId, string Name, int NewAds, bool HasPublicFilter);

/// <summary>One count, or why it is not shown. A hidden cell carries no value at all.</summary>
public sealed record InsightCellDto
{
    private InsightCellDto(CellState state, int? value)
    {
        State = state;
        Value = value;
    }

    public CellState State { get; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Value { get; }

    public static InsightCellDto Of(CellState state, int count) => new(state, state == CellState.Exact ? count : null);
}
