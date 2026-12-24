namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>The junior IT list's page size and its depth cap (ADR 0186).</summary>
public static class PublicJuniorItJobAdLimits
{
    public const int PageSize = 20;

    /// <summary>Bounds the URL space, not the list: a page past the list's end is a 404 before this is reached.</summary>
    public const int MaxPage = 100;
}
