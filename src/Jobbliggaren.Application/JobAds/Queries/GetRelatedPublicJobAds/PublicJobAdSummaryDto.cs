namespace Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds;

/// <summary>
/// One row of the related section under a public job page (ADR 0182): what a job-seeker needs to choose an ad, and nothing
/// else.
/// </summary>
/// <remarks>
/// Six members, pinned by <c>PublicJobAdSummaryDtoContractTests</c>: the public lists' row (<c>PublicJobAdListRowDto</c>)
/// without the last publication day, which the section neither shows nor orders by (#2513). Never the description or an
/// excerpt (a name in the running text), never the link to Arbetsförmedlingen or its id, never a concept id, the org.nr or
/// the raw payload. Kommun and län leave as names only, null where the snapshot does not know the id.
/// </remarks>
public sealed record PublicJobAdSummaryDto(
    Guid Id,
    string Title,
    string CompanyName,
    string? MunicipalityName,
    string? RegionName,
    DateTimeOffset PublishedAt);
