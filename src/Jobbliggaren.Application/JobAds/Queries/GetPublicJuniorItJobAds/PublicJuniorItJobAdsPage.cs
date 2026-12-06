using Jobbliggaren.Application.Common;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// What the junior IT list answers (ADR 0186): a page, a page past the list's end, or a value the list has no option for.
/// The last two are a 404. A closed union, so the endpoint maps it by type. There is no unavailable arm: the list is read
/// from the database per request, never from the listed-ad snapshot.
/// </summary>
public abstract record PublicJuniorItJobAdsPage
{
    private PublicJuniorItJobAdsPage()
    {
    }

    /// <param name="Rows">The page. <c>TotalCount</c> is the size of the list the filter admits.</param>
    /// <param name="Options">What the visitor can choose on each axis, each option counted under the other axes only.</param>
    /// <param name="FloorHolds">Whether the whole, unfiltered list meets <see cref="Publication.PublicListFloor"/> at the
    /// read's instant. It is the same for every filter, order and page; which view may be indexed is the web's rule.</param>
    public sealed record Available(
        PagedResult<PublicJuniorItJobAdDto> Rows,
        PublicJuniorItOptionsDto Options,
        bool FloorHolds) : PublicJuniorItJobAdsPage;

    /// <summary>The page lies past the list's last page.</summary>
    public sealed record NoSuchPage : PublicJuniorItJobAdsPage;

    /// <summary>
    /// #2297 — a chosen value names no kommun or län in the taxonomy, no occupation group of the enabled junior field, or
    /// no employment type or worktime extent the taxonomy codes. Decided before any ad is read.
    /// </summary>
    public sealed record NoSuchValue : PublicJuniorItJobAdsPage;
}
