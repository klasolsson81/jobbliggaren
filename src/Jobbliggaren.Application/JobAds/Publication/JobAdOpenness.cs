using System.Linq.Expressions;
using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// #2279 (ADR 0032) — an ad a signed-in user can still apply for: Active, and its last application day has not
/// passed. <c>/jobb</c>'s list and every number shown beside it read this one expression, so they agree from
/// midnight, hours before <c>ExpireJobAdsJob</c> archives the ad.
/// </summary>
/// <remarks>
/// <para>
/// <b>The deadline boundary is the archiver's</b>, as <see cref="JobAdPublication"/>'s is: the job archives
/// <c>ExpiresAt &lt; now</c>, so an ad is still open at the instant <c>ExpiresAt == now</c>.
/// </para>
/// <para>
/// <b>It carries no source condition.</b> <see cref="JobAdPublication.IsListed"/> decides what may be published to
/// anyone and admits one source; a signed-in user also sees ads that were never imported.
/// </para>
/// <para>
/// <b>Reads only.</b> A write or a delete keyed on this would act on an ad whose last day the source can still
/// extend. Those stay on <see cref="JobAdStatus.Active"/>.
/// </para>
/// </remarks>
public static class JobAdOpenness
{
    public static Expression<Func<JobAd, bool>> IsOpen(DateTimeOffset now) =>
        j => j.Status == JobAdStatus.Active
             && (j.ExpiresAt == null || j.ExpiresAt >= now);
}
