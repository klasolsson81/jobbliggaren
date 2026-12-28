using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries;
using Jobbliggaren.Application.CompanyWatches.Queries.ListNewFollowedCompanyAds;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The report's section of new ads from followed companies (#1665, ADR 0211 D4). It reads
/// <see cref="NewFollowedCompanyAdSet"/>, the set behind the page it links to, and keeps only what was found after the
/// consent this section rests on was given. It leaves out what the recipient has opened in the app (#453) or been mailed
/// as a match. It shows no grade: an "endast matchade" watch decides only
/// whether an ad is included.
/// </summary>
internal sealed class FollowedCompanyReportSection(
    IAppDbContext db,
    IMatchProfileBuilder profileBuilder,
    IPerUserJobAdSearchQuery perUserSearch,
    HeldBackFollowers heldBack)
{
    /// <summary>How many recipients' ads this instance graded. Read in the run's log line.</summary>
    public int GradedRecipients { get; private set; }

    /// <summary>
    /// Users with an unmailed hit found after their consent, on an Active ad through a watch they still follow. A superset of the users
    /// <see cref="ReadAsync"/> has rows for: the watermark and the grade filter are applied there. The caller applies
    /// the gate.
    /// </summary>
    public IQueryable<Guid> UsersWithRows(DateTimeOffset now) =>
        from hit in db.FollowedCompanyAdHits
        join seeker in db.JobSeekers on hit.UserId equals seeker.UserId
        join watch in db.CompanyWatches on hit.CompanyWatchId equals watch.Id
        join ad in db.JobAds on hit.JobAdId equals ad.Id
        where hit.NotificationStatus == FollowedCompanyAdHitStatus.Pending
              && hit.SeenAt == null
              && hit.CreatedAt >= now - PeriodicReportJob.MaxRowAge
              && hit.CreatedAt > seeker.Preferences.FollowedCompanyNotificationConsentAt
              && watch.UserId == hit.UserId
              && ad.Status == JobAdStatus.Active
              && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
        select hit.UserId;

    /// <summary>
    /// The rows this run may claim, each with the title and employer it would be listed with, in one read (#2118).
    /// Null when there is nothing to show or the section's gate has closed.
    /// </summary>
    public async Task<FollowedCompanyReportRows?> ReadAsync(
        Guid userId, PeriodicReportNight night, DateTimeOffset now, CancellationToken ct)
    {
        var consentAt = await NotificationMail.FollowedCompany.Apply(db.JobSeekers)
            .Where(seeker => seeker.UserId == userId)
            .Select(seeker => seeker.Preferences.FollowedCompanyNotificationConsentAt)
            .FirstOrDefaultAsync(ct);
        if (consentAt is not { } since)
            return null;

        var scope = await NewFollowedCompanyAdSet.LoadScopeAsync(db, userId, ct);
        if (scope is null)
            return null;

        // One ad, one mail: an ad already mailed as a match is not mailed again as a followed company's ad. The match
        // rows are read only while the matching consent stands.
        var matching = db.JobSeekers.Where(NotificationConsent.BackgroundMatch.Criteria);
        var mailedAsMatch = db.UserJobAdMatches
            .Where(match => match.UserId == userId
                            && match.SentAt != null
                            && matching.Any(seeker => seeker.UserId == match.UserId))
            .Select(match => match.JobAdId);

        // The bound is strict: what was found before the consent is never mailed, and the count below is of these rows.
        // AsTracking comes last because the shared set is a no-tracking query and the claim changes these rows.
        var read = await (
                from hit in NewFollowedCompanyAdSet.NewHits(db, userId, scope.LastSeen)
                where hit.NotificationStatus == FollowedCompanyAdHitStatus.Pending
                      && hit.SeenAt == null
                      && hit.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                      && hit.CreatedAt > since
                      && !mailedAsMatch.Any(id => id == hit.JobAdId)
                join ad in db.JobAds on hit.JobAdId equals ad.Id
                where ad.ExpiresAt == null || ad.ExpiresAt >= now
                orderby hit.CreatedAt descending, hit.Id
                select new FollowedCompanyReportRow(hit, ad.Title, ad.Company.Name))
            .AsTracking()
            .ToListAsync(ct);
        // The newest hit comes first, so it says whether anything has arrived since these rows were graded out.
        if (read.Count == 0 || heldBack.Contains(night.Day, userId, read[0].Hit.CreatedAt))
            return null;

        var hits = read
            .Select(row => new NewFollowedCompanyAdSet.Hit(row.Hit.JobAdId, row.Hit.CompanyWatchId, row.Hit.CreatedAt))
            .ToList();
        var toGrade = NewFollowedCompanyAdSet.GradeCandidates(hits, scope.GradeWatchIds);
        IReadOnlySet<JobAdId> matchingAds = toGrade.ToHashSet();
        var onlyMatchedActive = false;

        // Asked of the recipient's watches, not of the hits: a watch that held back every ad is still disclosed.
        if (scope.GradeWatchIds.Count > 0)
        {
            // The profile is built from the CV, so the gate is read again first (ADR 0164 V1).
            if (!await NotificationMail.FollowedCompany.Apply(db.JobSeekers).AnyAsync(js => js.UserId == userId, ct))
                return null;

            // Without a stated occupation the filter does nothing: every ad is shown and no filter is disclosed.
            var profile = await profileBuilder.BuildFullForUserIdAsync(userId, ct);
            onlyMatchedActive = profile.Fast.SsykGroupConceptIds.Count > 0;
            if (onlyMatchedActive && toGrade.Count > 0)
            {
                matchingAds = await perUserSearch.FilterToMatchingAsync(profile, toGrade, ct);
                GradedRecipients++;
            }
        }

        // A graded-out ad stays Pending: the profile may change before the row ages out.
        var included = NewFollowedCompanyAdSet.CollapseToAds(hits, scope.GradeWatchIds, matchingAds);
        var rows = read.Where(row => included.Contains(row.Hit.JobAdId)).ToList();
        if (rows.Count == 0)
        {
            heldBack.Add(night.Day, userId, read[0].Hit.CreatedAt);
            return null;
        }

        // The page shows the oldest unread hits first and counts hits, not ads, so earlier ones can fill it. Asked only
        // when the mail does not list every row itself.
        var pageIsCrowded = rows.Count > PeriodicReportEmail.MaxItemsPerList
            && await NewFollowedCompanyAdSet.NewHits(db, userId, scope.LastSeen).CountAsync(ct)
                > ListNewFollowedCompanyAdsQueryHandler.MaxRows;

        return new FollowedCompanyReportRows(
            rows,
            since,
            pageIsCrowded,
            onlyMatchedActive || scope.HasLocationFilter
                ? new FollowedCompanyFilterSummary(onlyMatchedActive, scope.HasLocationFilter)
                : null);
    }

    /// <summary>When each user was last mailed a followed company's ad.</summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.FollowedCompanyAdHits
            .Where(hit => hit.SentAt != null && userIds.Contains(hit.UserId))
            .GroupBy(hit => hit.UserId)
            .Select(sent => new { UserId = sent.Key, Last = sent.Max(hit => hit.SentAt) })
            .ToDictionaryAsync(sent => sent.UserId, sent => sent.Last, ct);
}

internal sealed record FollowedCompanyReportRow(FollowedCompanyAdHit Hit, string Title, string Company);

/// <summary>
/// One recipient's rows for the section, with the consent they were read under. At least one row. An ad reached through two watches has two rows and is one
/// ad to the reader (#1576), so the list and the count are per ad and the claim is per row.
/// </summary>
internal sealed class FollowedCompanyReportRows(
    IReadOnlyList<FollowedCompanyReportRow> rows,
    DateTimeOffset consentAt,
    bool pageIsCrowded,
    FollowedCompanyFilterSummary? filterSummary)
{
    /// <summary>
    /// The consent these rows were read under. A withdrawal and a new grant in the meantime give a later one, and
    /// nothing found before the grant that applies may be mailed.
    /// </summary>
    public DateTimeOffset ConsentAt => consentAt;

    public IReadOnlySet<JobAdId> AdIds { get; } = rows.Select(row => row.Hit.JobAdId).ToHashSet();

    /// <summary>The section without the ads the mail already lists above it, or null when none is left.</summary>
    public FollowedCompanyReportContent? Compose(IReadOnlySet<JobAdId> alreadyShown)
    {
        var ads = rows
            .Where(row => !alreadyShown.Contains(row.Hit.JobAdId))
            .DistinctBy(row => row.Hit.JobAdId)
            .ToList();
        if (ads.Count == 0)
            return null;

        return new FollowedCompanyReportContent(
            [.. ads.Take(PeriodicReportEmail.MaxItemsPerList).Select(row => new PeriodicReportAdItem(row.Title, row.Company))],
            PeriodicReportCount.Of(ads.Count, ListNewFollowedCompanyAdsQueryHandler.MaxRows, pageIsCrowded),
            filterSummary);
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
