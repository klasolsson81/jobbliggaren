namespace Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds;

/// <summary>
/// The related section's rows (ADR 0182): an envelope with one member, so the answer can grow without breaking a client
/// the way a top-level array cannot. The rows are the six-member <see cref="PublicJobAdSummaryDto"/>.
/// <c>RelatedPublicJobAdsDtoContractTests</c> pins both.
/// </summary>
public sealed record RelatedPublicJobAdsDto(IReadOnlyList<PublicJobAdSummaryDto> Items);
