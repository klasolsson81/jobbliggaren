using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// The two orders every public list offers (ADR 0176, ADR 0186; #2513), as on <c>/jobb</c>: newest first, the default, or
/// the soonest last publication day first, with the ads that have none last.
/// </summary>
public static class PublicJobAdListOrders
{
    public const string NotOffered = "Listan kan sorteras på publiceringsdatum eller sista ansökningsdag.";

    public static readonly IReadOnlyList<JobAdSortBy> All = [JobAdSortBy.PublishedAtDesc, JobAdSortBy.ExpiresAtAsc];
}
