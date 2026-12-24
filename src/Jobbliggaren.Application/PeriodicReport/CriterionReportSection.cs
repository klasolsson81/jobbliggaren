using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewCriterionAds;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The report's section of new ads from the recipient's Branschbevakningar (#1665, ADR 0211 D6). It reads
/// <see cref="NewCriterionAdSet"/>, the set behind the app's own numbers, and keeps only what was found after the consent
/// this section rests on was given. It is ungraded: it builds no profile and says nothing about a match.
/// </summary>
internal sealed class CriterionReportSection(IAppDbContext db)
{
    /// <summary>
    /// Users with an unmailed hit found after their consent, on an Active ad, that they have not seen in the app. Those
    /// who have seen theirs are left out here, or every run of the night would read them again. A superset of the users
    /// <see cref="ReadAsync"/> has rows for: the outcome of the watch's last scan and the ads already mailed are applied
    /// there. The caller applies the gate.
    /// </summary>
    public IQueryable<Guid> UsersWithRows(DateTimeOffset now) =>
        from hit in db.CompanyWatchCriterionAdHits
        join seeker in db.JobSeekers on hit.UserId equals seeker.UserId
        join watch in db.CompanyWatchCriteria on hit.CompanyWatchCriterionId equals watch.Id
        join ad in db.JobAds on hit.JobAdId equals ad.Id
        where hit.NotificationStatus == CompanyWatchCriterionAdHitStatus.Pending
              && hit.CreatedAt >= now - PeriodicReportJob.MaxRowAge
              && hit.CreatedAt > seeker.Preferences.CriterionAdMailConsentAt
              && hit.CreatedAt > watch.CriteriaChangedAt
              && (watch.NewAdsSeenThrough == null || hit.CreatedAt > watch.NewAdsSeenThrough)
              && ad.Status == JobAdStatus.Active
              && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
        select hit.UserId;

    /// <summary>
    /// The rows this run may claim, each with the title and employer it would be listed with, in one read (#2118).
    /// Null when there is nothing to show or the section's gate has closed.
    /// </summary>
    public async Task<CriterionReportRows?> ReadAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var seekers = db.JobSeekers.Where(seeker => seeker.UserId == userId);
        var consentAt = await NotificationMail.CriterionAds.Apply(seekers)
            .Select(seeker => seeker.Preferences.CriterionAdMailConsentAt)
            .FirstOrDefaultAsync(ct);
        if (consentAt is not { } since)
            return null;

        // The bound is strict: what was found before the consent is never mailed, and the count below is of these rows.
        var hits = NewCriterionAdSet.NewHits(db, userId)
            .Where(hit => hit.NotificationStatus == CompanyWatchCriterionAdHitStatus.Pending
                          && hit.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                          && hit.CreatedAt > since);

        // One ad, one mail. A second watch may find an ad after the first one's hit was claimed, and an ad may already
        // have been mailed as a match or a followed company's ad. Those rows are read only while their own consent stands.
        var claimed = db.CompanyWatchCriterionAdHits
            .Where(other => other.UserId == userId
                            && (other.NotificationStatus == CompanyWatchCriterionAdHitStatus.Queued
                                || other.NotificationStatus == CompanyWatchCriterionAdHitStatus.Sent
                                || other.NotificationStatus == CompanyWatchCriterionAdHitStatus.Failed));
        hits = hits.Where(hit => !claimed.Any(other => other.JobAdId == hit.JobAdId));
        if (await seekers.Where(NotificationConsent.BackgroundMatch.Criteria).AnyAsync(ct))
        {
            var matches = db.UserJobAdMatches.Where(match => match.UserId == userId && match.SentAt != null);
            hits = hits.Where(hit => !matches.Any(match => match.JobAdId == hit.JobAdId));
        }

        if (await seekers.Where(NotificationConsent.FollowedCompany.Criteria).AnyAsync(ct))
        {
            var followed = db.FollowedCompanyAdHits.Where(other => other.UserId == userId && other.SentAt != null);
            hits = hits.Where(hit => !followed.Any(other => other.JobAdId == hit.JobAdId));
        }

        // AsTracking comes last because the shared set is a no-tracking query and the claim changes these rows.
        var rows = await (
                from hit in hits
                join ad in db.JobAds on hit.JobAdId equals ad.Id
                where ad.ExpiresAt == null || ad.ExpiresAt >= now
                orderby hit.CreatedAt descending, hit.Id
                select new CriterionReportRow(hit, ad.Title, ad.Company.Name))
            .AsTracking()
            .ToListAsync(ct);
        if (rows.Count == 0)
            return null;

        return new CriterionReportRows(rows, since, await APageIsCrowdedAsync(userId, rows, ct));
    }

    /// <summary>
    /// Whether one of the watches has more new hits than its page shows. The page takes the oldest first, so the ones
    /// in the mail may be missing from it. Asked only when the mail does not list every row itself.
    /// </summary>
    private async Task<bool> APageIsCrowdedAsync(Guid userId, List<CriterionReportRow> rows, CancellationToken ct) =>
        rows.Count > PeriodicReportEmail.MaxItemsPerSection
        && await NewCriterionAdSet.NewHits(db, userId)
            .GroupBy(hit => hit.CompanyWatchCriterionId)
            .Where(watch => watch.Count() > ListNewCriterionAdsQueryHandler.MaxRows)
            .Select(watch => watch.Key)
            .AnyAsync(ct);

    /// <summary>When each user was last mailed a Branschbevakning's ad.</summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.CompanyWatchCriterionAdHits
            .Where(hit => hit.SentAt != null && userIds.Contains(hit.UserId))
            .GroupBy(hit => hit.UserId)
            .Select(sent => new { UserId = sent.Key, Last = sent.Max(hit => hit.SentAt) })
            .ToDictionaryAsync(sent => sent.UserId, sent => sent.Last, ct);
}

internal sealed record CriterionReportRow(CompanyWatchCriterionAdHit Hit, string Title, string Company);

/// <summary>
/// One recipient's rows for the section, with the consent they were read under. At least one row. An ad two watches
/// found has two rows and is one ad to the reader, so the list and the count are per ad and the claim is per row.
/// </summary>
internal sealed class CriterionReportRows(
    IReadOnlyList<CriterionReportRow> rows, DateTimeOffset consentAt, bool aPageIsCrowded)
{
    /// <summary>
    /// The consent these rows were read under. A withdrawal and a new grant in the meantime give a later one, and
    /// nothing found before the grant that applies may be mailed.
    /// </summary>
    public DateTimeOffset ConsentAt => consentAt;

    /// <summary>The section without the ads the mail already shows above it, or null when none is left.</summary>
    public CriterionReportContent? Compose(IReadOnlySet<JobAdId> alreadyShown)
    {
        var ads = rows
            .Where(row => !alreadyShown.Contains(row.Hit.JobAdId))
            .DistinctBy(row => row.Hit.JobAdId)
            .ToList();
        if (ads.Count == 0)
            return null;

        return new CriterionReportContent(
            [.. ads.Take(PeriodicReportEmail.MaxItemsPerSection).Select(row => new PeriodicReportAdItem(row.Title, row.Company))],
            PeriodicReportCount.Of(ads.Count, ListNewCriterionAdsQueryHandler.MaxRows, aPageIsCrowded));
    }

    /// <summary>Claims every row, the ads another section shows included, so none of them comes back.</summary>
    public void MarkQueued()
    {
        foreach (var row in rows)
            row.Hit.MarkQueued();
    }

    public void MarkSent(IDateTimeProvider clock)
    {
        foreach (var row in rows)
            row.Hit.MarkSent(clock);
    }
}
