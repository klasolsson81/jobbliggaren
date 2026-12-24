namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// The ads behind each option of a public list, by concept id. An axis is counted under every other axis of the filter and
/// never its own; kommun, län and distans are one axis. An ad with no value on an axis adds to no option of it;
/// <see cref="Remote"/> is the number of distans ads under the other axes.
/// </summary>
public sealed record PublicJobAdOptionCounts(
    IReadOnlyList<PublicJobAdOptionCount> Municipalities,
    IReadOnlyList<PublicJobAdOptionCount> Regions,
    int Remote,
    IReadOnlyList<PublicJobAdOptionCount> OccupationGroups,
    IReadOnlyList<PublicJobAdOptionCount> EmploymentTypes,
    IReadOnlyList<PublicJobAdOptionCount> WorktimeExtents);

public sealed record PublicJobAdOptionCount(string ConceptId, int Count);
