namespace Jobbliggaren.Application.JobAds.Requirements;

/// <summary>
/// #2484 — what an ad says it requires and what it says is a merit, as exact pieces of its own text in the order the ad
/// states them.
/// </summary>
public sealed record JobAdRequirementQuotes(IReadOnlyList<string> Required, IReadOnlyList<string> Merits)
{
    public static readonly JobAdRequirementQuotes None = new([], []);

    public bool IsEmpty => Required.Count == 0 && Merits.Count == 0;
}
