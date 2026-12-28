namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// #1665 — which of the two consents that work only through the periodic report were withdrawn with the report or the
/// e-mail consent: mail about followed companies and mail about Branschbevakningar.
/// </summary>
public readonly record struct WatchMailConsentsWithdrawn(bool FollowedCompany, bool CriterionAd);
