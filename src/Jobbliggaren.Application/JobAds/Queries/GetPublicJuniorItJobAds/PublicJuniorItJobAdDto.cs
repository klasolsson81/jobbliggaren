namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// One row of the junior IT list (ADR 0186): the catalogue row's six members and the ad's last publication day, which
/// the list sorts on. A flat record of its own, never a widened <c>PublicJobAdSummaryDto</c>, whose six members
/// ADR 0176 pins. <c>PublicJuniorItJobAdDtoContractTests</c> pins these seven.
/// </summary>
public sealed record PublicJuniorItJobAdDto(
    Guid Id,
    string Title,
    string CompanyName,
    string? MunicipalityName,
    string? RegionName,
    DateTimeOffset PublishedAt,
    DateTimeOffset? ExpiresAt);

/// <summary>
/// #2297 — the options of the list's six axes. Kommun, län and distans are one place axis, so each of the three is counted
/// without any place chosen; <see cref="Remote"/> is the number of distans ads.
/// </summary>
public sealed record PublicJuniorItOptionsDto(
    IReadOnlyList<PublicJuniorItOptionDto> Municipalities,
    IReadOnlyList<PublicJuniorItOptionDto> Regions,
    IReadOnlyList<PublicJuniorItOptionDto> OccupationGroups,
    IReadOnlyList<PublicJuniorItOptionDto> EmploymentTypes,
    IReadOnlyList<PublicJuniorItOptionDto> WorktimeExtents,
    int Remote);

/// <summary>
/// One option: a taxonomy concept, its name, and the listed junior IT ads behind it. A chosen value that no ad carries
/// is still an option, with a count of 0.
/// </summary>
public sealed record PublicJuniorItOptionDto(string ConceptId, string Name, int Count);
