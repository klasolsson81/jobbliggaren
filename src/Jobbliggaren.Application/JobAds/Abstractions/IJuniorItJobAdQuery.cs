using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Application.JobAds.Abstractions;

/// <summary>
/// The listed junior IT ads behind <c>/junior</c> (ADR 0186). It returns raw rows with concept ids; the handler names the
/// options and shapes the public answer.
/// </summary>
/// <remarks>
/// Every member reads the ads listed at <c>now</c> (<c>JobAdPublication.IsListed</c>) that <c>JuniorMembership</c>
/// admits. The caller passes one <c>now</c> to all of them, so the count, the page, the options and the floor describe one
/// moment. #2297 — a <see cref="PublicJobAdFilter"/> narrows the count, the page and the options through the filter
/// <c>/jobb</c> composes; the floor is the whole list's and takes none.
/// </remarks>
public interface IJuniorItJobAdQuery
{
    /// <summary>
    /// The number of listed junior IT ads per kommun that <paramref name="filter"/> admits. Ads without a kommun are one
    /// row with a <see langword="null"/> id, so the rows sum to the filtered list's total.
    /// </summary>
    ValueTask<IReadOnlyList<JuniorItMunicipalityCount>> CountByMunicipalityAsync(
        DateTimeOffset now, PublicJobAdFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// One page of the listed junior IT ads that <paramref name="filter"/> admits, ordered by <paramref name="sortBy"/>
    /// with the id as the last key.
    /// </summary>
    ValueTask<IReadOnlyList<JuniorItJobAdRow>> ReadPageAsync(
        DateTimeOffset now,
        PublicJobAdFilter filter,
        JobAdSortBy sortBy,
        int skip,
        int take,
        CancellationToken cancellationToken);

    /// <summary>
    /// The ads behind each option of each axis. An axis is counted under every other axis of <paramref name="filter"/>
    /// and never its own, as <c>/jobb</c>'s facets are; kommun, län and distans are one place axis.
    /// </summary>
    ValueTask<JuniorItOptionCounts> CountOptionsAsync(
        DateTimeOffset now, PublicJobAdFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the whole list, unfiltered, meets <see cref="PublicListFloor"/> at <paramref name="now"/>. Only the outcome
    /// leaves the database, never a count per employer.
    /// </summary>
    ValueTask<bool> MeetsFloorAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed record JuniorItMunicipalityCount(string? MunicipalityConceptId, int Count);

public sealed record JuniorItJobAdRow(
    Guid Id,
    string Title,
    string CompanyName,
    string? MunicipalityConceptId,
    string? RegionConceptId,
    DateTimeOffset PublishedAt,
    DateTimeOffset? ExpiresAt);

/// <summary>
/// The option counts of <see cref="IJuniorItJobAdQuery.CountOptionsAsync"/>. An ad with no value on an axis adds to no
/// option of it; <see cref="Remote"/> is the number of distans ads under the other axes.
/// </summary>
public sealed record JuniorItOptionCounts(
    IReadOnlyList<JuniorItOptionCount> Municipalities,
    IReadOnlyList<JuniorItOptionCount> Regions,
    int Remote,
    IReadOnlyList<JuniorItOptionCount> OccupationGroups,
    IReadOnlyList<JuniorItOptionCount> EmploymentTypes,
    IReadOnlyList<JuniorItOptionCount> WorktimeExtents);

public sealed record JuniorItOptionCount(string ConceptId, int Count);
