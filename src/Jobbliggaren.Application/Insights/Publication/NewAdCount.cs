namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>
/// A true count of new ads, before the privacy floor. It never leaves the call that read it: not kept, logged or returned.
/// </summary>
/// <param name="Week">The index of the week in <see cref="InsightWeeks.NewestCompleteAt"/>.</param>
/// <param name="RegionConceptId">As stored on the ad: null or unknown to the taxonomy means no län.</param>
/// <param name="OccupationGroupConceptId">As stored on the ad: null or unknown to the taxonomy means no group.</param>
public sealed record NewAdCount(
    int Week, string? RegionConceptId, string? OccupationGroupConceptId, bool Remote, int Count);
