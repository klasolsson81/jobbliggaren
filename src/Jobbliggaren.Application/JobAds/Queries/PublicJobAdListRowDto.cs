namespace Jobbliggaren.Application.JobAds.Queries;

/// <summary>
/// One row of the public lists, <c>/lediga-jobb</c> (ADR 0176 F5) and <c>/junior</c> (ADR 0186): what a job-seeker needs to
/// choose an ad, and nothing else. One type for both, so what a public list row may carry is decided once (#2513).
/// </summary>
/// <remarks>
/// Seven members, pinned by <c>PublicJobAdListRowDtoContractTests</c>; the last is the ad's last publication day, which the
/// lists can be sorted on. Never the description or an excerpt (a name in the running text), never the link to
/// Arbetsförmedlingen or its id, never a concept id, the org.nr or the raw payload. Kommun and län leave as names only, null
/// where the snapshot does not know the id.
/// </remarks>
public sealed record PublicJobAdListRowDto(
    Guid Id,
    string Title,
    string CompanyName,
    string? MunicipalityName,
    string? RegionName,
    DateTimeOffset PublishedAt,
    DateTimeOffset? ExpiresAt);
