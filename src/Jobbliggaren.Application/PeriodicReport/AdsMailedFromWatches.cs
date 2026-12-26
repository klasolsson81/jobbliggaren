using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// One ad, one mail, seen from the matches (#1665, ADR 0211 D4): the ads the report has already mailed a user as a followed
/// company's or a Branschbevakning's. A match can be stored after that mail, since a first consent to matching reads seven
/// days back. Both senders of a match ask here, the report and <c>TopMatchMailDispatcher</c>.
/// <para>
/// An ad the report has stamped as sent counts as mailed, whether the mail named it or only counted it past the ten it
/// lists: the stored row does not tell the two apart. Its later match is then shown in the app only.
/// </para>
/// </summary>
internal static class AdsMailedFromWatches
{
    /// <summary>
    /// Those of the user's Pending matches' ads that have been mailed. Each source's rows are read only while its own
    /// consent stands.
    /// </summary>
    public static async Task<IReadOnlySet<JobAdId>> ReadAsync(IAppDbContext db, Guid userId, CancellationToken ct)
    {
        var seekers = db.JobSeekers.Where(seeker => seeker.UserId == userId);
        var pending = db.UserJobAdMatches
            .Where(match => match.UserId == userId && match.NotificationStatus == NotificationStatus.Pending);
        var mailed = new HashSet<JobAdId>();

        if (await seekers.Where(NotificationConsent.FollowedCompany.Criteria).AnyAsync(ct))
        {
            mailed.UnionWith(await db.FollowedCompanyAdHits
                .Where(hit => hit.UserId == userId && hit.SentAt != null
                              && pending.Any(match => match.JobAdId == hit.JobAdId))
                .Select(hit => hit.JobAdId)
                .ToListAsync(ct));
        }

        if (await seekers.Where(NotificationConsent.CriterionAdMail.Criteria).AnyAsync(ct))
        {
            mailed.UnionWith(await db.CompanyWatchCriterionAdHits
                .Where(hit => hit.UserId == userId && hit.SentAt != null
                              && pending.Any(match => match.JobAdId == hit.JobAdId))
                .Select(hit => hit.JobAdId)
                .ToListAsync(ct));
        }

        return mailed;
    }
}
