namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd;

/// <summary>
/// What a listed ad says it requires and what it calls a merit (#2484, ADR 0214): exact, unshortened pieces of the
/// ad's own <c>Description</c>, in the order the ad states them. One list may be empty, never both.
/// </summary>
public sealed record PublicJobAdRequirementQuotesDto(IReadOnlyList<string> Required, IReadOnlyList<string> Merits);
