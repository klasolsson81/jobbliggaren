namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// The options of a public list's six axes (#2297, #2394). Kommun, län and distans are one place axis, so each of the
/// three is counted without any place chosen; <see cref="Remote"/> is the number of distans ads.
/// </summary>
public sealed record PublicJobAdOptionsDto(
    IReadOnlyList<PublicJobAdOptionDto> Municipalities,
    IReadOnlyList<PublicJobAdOptionDto> Regions,
    IReadOnlyList<PublicJobAdOptionDto> OccupationGroups,
    IReadOnlyList<PublicJobAdOptionDto> EmploymentTypes,
    IReadOnlyList<PublicJobAdOptionDto> WorktimeExtents,
    int Remote);

/// <summary>
/// One option: a taxonomy concept, its name, and the list's ads behind it. A chosen value that no ad carries is still an
/// option, with a count of 0.
/// </summary>
public sealed record PublicJobAdOptionDto(string ConceptId, string Name, int Count);
