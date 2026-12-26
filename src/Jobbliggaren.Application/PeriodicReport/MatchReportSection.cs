using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The report's match section: the recipient's Pending Strong matches (#1665, ADR 0211 D5), and how many Good and Top
/// ones came besides. Good is listed in the app only, and Top is mailed by <c>TopMatchMailDispatcher</c>, the only
/// claimer of Top rows.
/// </summary>
internal sealed class MatchReportSection(IAppDbContext db)
{
    /// <summary>Users with a row <see cref="ReadAsync"/> would return. The caller applies the gate.</summary>
    public IQueryable<Guid> UsersWithRows(DateTimeOffset now) =>
        from match in db.UserJobAdMatches
        join ad in db.JobAds on match.JobAdId equals ad.Id
        where match.Grade == NotifiableMatchGrade.Strong
              && match.NotificationStatus == NotificationStatus.Pending
              && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
              && ad.Status == JobAdStatus.Active
              && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
        select match.UserId;

    /// <summary>
    /// The rows this run may claim, each with the title and employer it would be listed with, in one read. The matching
    /// run writes rows while this job runs, so a claim set and a display set read separately could disagree (#2118).
    /// The rows are tracked: the claim changes them. Only an Active ad qualifies, an allow-list, because an erased
    /// ad's row survives with a blanked title (#842). An ad whose last day was yesterday is still Active at midnight,
    /// until <c>ExpireJobAdsJob</c> runs, so the date is read as well.
    /// </summary>
    public async Task<MatchReportRows?> ReadAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var rows = await (
                from match in db.UserJobAdMatches
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                      && match.Grade == NotifiableMatchGrade.Strong
                      && match.NotificationStatus == NotificationStatus.Pending
                      && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                      && ad.Status == JobAdStatus.Active
                      && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
                orderby match.CreatedAt descending, match.Id
                select new MatchReportRow(match, ad.Title, ad.Company.Name))
            .ToListAsync(ct);

        return rows.Count == 0
            ? null
            : new MatchReportRows(
                rows, await PageIsCrowdedAsync(userId, rows, ct), await CountOthersAsync(userId, now, lastReportAt, ct));
    }

    /// <summary>
    /// The Good and Top matches the recipient got since their last report, or since one period back when there is none,
    /// and never further back than a row may be mailed. A withheld row was never news to the reader and is not counted.
    /// Read in the matches page's order, so the limit is how many of them that page shows. Null when it shows none.
    /// </summary>
    private async Task<OtherMatchCounts?> CountOthersAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var since = lastReportAt
            ?? now.AddDays(await db.JobSeekers.AnyAsync(
                seeker => seeker.UserId == userId && seeker.Preferences.DigestCadence == DigestCadence.Daily, ct) ? -1 : -7);
        if (since < now - PeriodicReportJob.MaxRowAge)
            since = now - PeriodicReportJob.MaxRowAge;

        var onThePage = await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId && match.CreatedAt > since && ad.Status == JobAdStatus.Active
                orderby match.CreatedAt descending, match.Id
                select new
                {
                    match.Grade,
                    Counts = match.Grade != NotifiableMatchGrade.Strong
                             && match.NotificationStatus != NotificationStatus.Withheld
                             && (ad.ExpiresAt == null || ad.ExpiresAt >= now),
                })
            .ToListAsync(ct);

        var limit = onThePage.Take(GetMyMatchesQueryHandler.MaxItems).Count(row => row.Counts);
        return limit == 0
            ? null
            : new OtherMatchCounts(
                onThePage.Count(row => row.Counts && row.Grade == NotifiableMatchGrade.Good),
                onThePage.Count(row => row.Counts && row.Grade == NotifiableMatchGrade.Top),
                limit);
    }

    /// <summary>
    /// Whether the matches page has to leave out some of these rows. It shows the newest matches of every grade, so Good
    /// ones can push a Strong one off it. Asked only when the mail does not list every row itself.
    /// </summary>
    private async Task<bool> PageIsCrowdedAsync(Guid userId, List<MatchReportRow> rows, CancellationToken ct)
    {
        if (rows.Count <= PeriodicReportEmail.MaxItemsPerSection)
            return false;

        var oldest = rows[^1].Match.CreatedAt;
        var shownDownToOldest = await (
                from match in db.UserJobAdMatches
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId && match.CreatedAt >= oldest && ad.Status == JobAdStatus.Active
                select match.Id)
            .CountAsync(ct);
        return shownDownToOldest > GetMyMatchesQueryHandler.MaxItems;
    }

    /// <summary>When each user was last mailed a Strong match. A Top row's time is the Toppmatch mail's, not the report's.</summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.UserJobAdMatches
            .Where(match => match.Grade == NotifiableMatchGrade.Strong
                            && match.SentAt != null
                            && userIds.Contains(match.UserId))
            .GroupBy(match => match.UserId)
            .Select(sent => new { UserId = sent.Key, Last = sent.Max(match => match.SentAt) })
            .ToDictionaryAsync(sent => sent.UserId, sent => sent.Last, ct);
}

internal sealed record MatchReportRow(UserJobAdMatch Match, string Title, string Company);

/// <summary>One recipient's rows for the match section. At least one row.</summary>
internal sealed class MatchReportRows(IReadOnlyList<MatchReportRow> rows, bool pageIsCrowded, OtherMatchCounts? others)
{
    public IReadOnlySet<JobAdId> AdIds { get; } = rows.Select(row => row.Match.JobAdId).ToHashSet();

    public MatchReportContent Compose() => new(
        [.. rows.Take(PeriodicReportEmail.MaxItemsPerSection).Select(row => new PeriodicReportAdItem(row.Title, row.Company))],
        PeriodicReportCount.Of(rows.Count, GetMyMatchesQueryHandler.MaxItems, pageIsCrowded),
        others);

    /// <summary>Claims every row, shown or only counted, so the remainder never comes back in a later report.</summary>
    public void MarkQueued()
    {
        foreach (var row in rows)
            row.Match.MarkQueued();
    }

    public void MarkSent(IDateTimeProvider clock)
    {
        foreach (var row in rows)
            row.Match.MarkSent(clock);
    }
}
