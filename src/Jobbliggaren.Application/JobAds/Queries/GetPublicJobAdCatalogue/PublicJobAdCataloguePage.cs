using Jobbliggaren.Application.Common;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;

/// <summary>
/// What the catalogue query answers (ADR 0176). A closed union, so the endpoint maps it by type: besides a page there are
/// three answers that are not a page, a page past the end and a value the list offers no option for (both 404), and a
/// snapshot that is not fresh enough to answer (503). None is an <c>ErrorKind</c>: no rule about the request failed.
/// </summary>
public abstract record PublicJobAdCataloguePage
{
    private PublicJobAdCataloguePage()
    {
    }

    /// <summary>
    /// One page in the order asked for, and what the visitor can choose on each axis, each option counted under the other axes
    /// only. A list without an ad has an available and empty page 1, a measured zero.
    /// </summary>
    public sealed record Available(PagedResult<PublicJobAdListRowDto> Rows, PublicJobAdOptionsDto Options)
        : PublicJobAdCataloguePage;

    /// <summary>The snapshot is fresh, and the page lies past its last page.</summary>
    public sealed record NoSuchPage : PublicJobAdCataloguePage;

    /// <summary>
    /// #2394 — a chosen value names no kommun, län or code in the taxonomy, or an occupation group the list offers no
    /// filter for (<see cref="Publication.OccupationGroupsWithoutPublicFilter"/>). Decided before any ad is read.
    /// </summary>
    public sealed record NoSuchValue : PublicJobAdCataloguePage;

    /// <summary>No read has succeeded yet, or the newest snapshot is outside its bound.</summary>
    public sealed record Unavailable : PublicJobAdCataloguePage;
}
