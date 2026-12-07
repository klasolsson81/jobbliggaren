using Jobbliggaren.Application.JobAds.Abstractions;

namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// #2297 (ADR 0190 D1 item 3) — what a visitor may narrow a public list by: one value on each of six axes. It has no
/// free text, no employer and no occupation name, and the one way from it to the shared filter,
/// <see cref="ToJuniorItCriteria"/>, passes those empty.
/// </summary>
/// <param name="Remote">The distans flag. Like <see cref="JobAdFilterCriteria.Remote"/> it widens the place axes
/// rather than narrowing them.</param>
public sealed record PublicJobAdFilter(
    string? Municipality,
    string? Region,
    bool Remote,
    string? OccupationGroup,
    string? EmploymentType,
    string? WorktimeExtent)
{
    /// <summary>No axis chosen: the whole list.</summary>
    public static PublicJobAdFilter None { get; } = new(
        Municipality: null, Region: null, Remote: false, OccupationGroup: null, EmploymentType: null, WorktimeExtent: null);

    /// <summary>The junior IT list's criteria for this filter.</summary>
    public JobAdFilterCriteria ToJuniorItCriteria() => new(
        OccupationGroup: One(OccupationGroup),
        OccupationName: [],
        Municipality: One(Municipality),
        Region: One(Region),
        EmploymentType: One(EmploymentType),
        WorktimeExtent: One(WorktimeExtent),
        Employer: [],
        Remote: Remote,
        JuniorIt: true,
        Q: null);

    private static IReadOnlyList<string> One(string? value) => value is null ? [] : [value];
}
