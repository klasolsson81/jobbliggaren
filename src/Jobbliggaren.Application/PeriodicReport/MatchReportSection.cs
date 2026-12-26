using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The report's match section: the recipient's Pending Strong and Good matches, each grade only while its own gate is
/// open, one list per grade, and how many matches came besides (#1665, ADR 0211 D5). Top is mailed by
/// <c>TopMatchMailDispatcher</c>, the only claimer of Top rows.
/// </summary>
internal sealed class MatchReportSection(IAppDbContext db)
{
    /// <summary>
    /// The rows a report may list, and the only place that decides it. Each grade needs its own gate open, and neither
    /// waits for the other. A Good match must also have been stored after the recipient turned the choice on, so a late
    /// "on" never lists what was there before.
    /// Only an Active ad qualifies, an allow-list, because an erased ad's row survives with a blanked title (#842). An ad
    /// whose last day was yesterday is still Active at midnight, until <c>ExpireJobAdsJob</c> runs, so the date is read
    /// as well.
    /// </summary>
    private IQueryable<ListableMatch> Listable(DateTimeOffset now)
    {
        var strongOn = NotificationMail.StrongMatchReport.Apply(db.JobSeekers);
        var goodChosen = NotificationMail.GoodMatchReport.Apply(db.JobSeekers);
        return
            from match in db.UserJobAdMatches
            join ad in db.JobAds on match.JobAdId equals ad.Id
            where ((match.Grade == NotifiableMatchGrade.Strong
                    && strongOn.Any(seeker => seeker.UserId == match.UserId))
                   || (match.Grade == NotifiableMatchGrade.Good
                       && goodChosen.Any(seeker => seeker.UserId == match.UserId
                                                   && match.CreatedAt > seeker.Preferences.GoodMatchReportMailAt)))
                  && match.NotificationStatus == NotificationStatus.Pending
                  && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                  && ad.Status == JobAdStatus.Active
                  && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
            select new ListableMatch { Match = match, Ad = ad };
    }

    /// <summary>
    /// Users with a row a report may list. A superset of the users <see cref="ReadAsync"/> has rows for: the ads already
    /// mailed are left out there. The caller applies the cadence.
    /// </summary>
    public IQueryable<Guid> UsersWithRows(DateTimeOffset now) => Listable(now).Select(row => row.Match.UserId);

    /// <summary>
    /// The rows this run may claim, each with the title and employer it would be listed with, in one read. The matching
    /// run writes rows while this job runs, so a claim set and a display set read separately could disagree (#2118).
    /// The rows are tracked: the claim changes them.
    /// </summary>
    public async Task<MatchReportRows?> ReadAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        // Read before the rows. Were the choice turned off and on in between, the rows would answer to a later stamp than
        // this one, and Admitted leaves the Good ones out.
        var goodSince = await NotificationMail.GoodMatchReport.Apply(db.JobSeekers)
            .Where(seeker => seeker.UserId == userId)
            .Select(seeker => seeker.Preferences.GoodMatchReportMailAt)
            .FirstOrDefaultAsync(ct);

        var rows = await Listable(now)
            .Where(row => row.Match.UserId == userId)
            .OrderByDescending(row => row.Match.CreatedAt).ThenBy(row => row.Match.Id)
            .Select(row => new MatchReportRow(row.Match, row.Ad.Title, row.Ad.Company.Name))
            .ToListAsync(ct);
        if (rows.Count == 0)
            return null;

        // Left Pending: the ad has been mailed, this match of it has not.
        var alreadyMailed = await AdsMailedFromWatches.ReadAsync(db, userId, ct);
        rows.RemoveAll(row => alreadyMailed.Contains(row.Match.JobAdId));
        if (rows.Count == 0)
            return null;

        var onThePage = await ReadMatchesPageAsync(userId, ct);
        return new MatchReportRows(
            rows, goodSince, onThePage, await ReadOthersAsync(userId, now, lastReportAt, ct));
    }

    /// <summary>
    /// The matches <c>/matchningar</c> shows, by that page's own predicate, order and cap. It shows the newest of every
    /// grade, so one grade can push another off it, and no number in the mail may count past what is left (ADR 0120).
    /// </summary>
    private async Task<IReadOnlySet<UserJobAdMatchId>> ReadMatchesPageAsync(Guid userId, CancellationToken ct) =>
        (await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId && ad.Status == JobAdStatus.Active
                orderby match.CreatedAt descending, match.Id
                select match.Id)
            .Take(GetMyMatchesQueryHandler.MaxItems)
            .ToListAsync(ct))
        .ToHashSet();

    /// <summary>
    /// The Good and Top matches the recipient got since their last report, or since one period back when there is none,
    /// and never further back than a row may be mailed. A withheld row was never news to the reader and is not read.
    /// </summary>
    private async Task<List<OtherMatch>> ReadOthersAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var since = lastReportAt
            ?? now.AddDays(await db.JobSeekers.AnyAsync(
                seeker => seeker.UserId == userId && seeker.Preferences.DigestCadence == DigestCadence.Daily, ct) ? -1 : -7);
        if (since < now - PeriodicReportJob.MaxRowAge)
            since = now - PeriodicReportJob.MaxRowAge;

        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                      && match.Grade != NotifiableMatchGrade.Strong
                      && match.NotificationStatus != NotificationStatus.Withheld
                      && match.CreatedAt > since
                      && ad.Status == JobAdStatus.Active
                      && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
                select new OtherMatch(match.Id, match.Grade))
            .ToListAsync(ct);
    }

    /// <summary>
    /// When each user was last mailed a match in the report. A Top row's time is the Toppmatch mail's, not the report's.
    /// </summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.UserJobAdMatches
            .Where(match => (match.Grade == NotifiableMatchGrade.Strong || match.Grade == NotifiableMatchGrade.Good)
                            && match.SentAt != null
                            && userIds.Contains(match.UserId))
            .GroupBy(match => match.UserId)
            .Select(sent => new { UserId = sent.Key, Last = sent.Max(match => match.SentAt) })
            .ToDictionaryAsync(sent => sent.UserId, sent => sent.Last, ct);
}

/// <summary>A match a report may list, and its ad.</summary>
internal sealed class ListableMatch
{
    public required UserJobAdMatch Match { get; init; }

    public required JobAd Ad { get; init; }
}

internal sealed record MatchReportRow(UserJobAdMatch Match, string Title, string Company);

/// <summary>A match the report does not list, for its number only.</summary>
internal sealed record OtherMatch(UserJobAdMatchId Id, NotifiableMatchGrade Grade);

/// <summary>
/// One recipient's rows for the match section, with the stamp the Good ones were read under. At least one row.
/// </summary>
internal sealed class MatchReportRows(
    IReadOnlyList<MatchReportRow> rows,
    DateTimeOffset? goodSince,
    IReadOnlySet<UserJobAdMatchId> onThePage,
    IReadOnlyList<OtherMatch> others)
{
    public IReadOnlySet<JobAdId> AdIds { get; } = rows.Select(row => row.Match.JobAdId).ToHashSet();

    /// <summary>
    /// The rows that may still go, grade by grade. A grade whose gate has closed is left out, and so are the Good ones
    /// when that choice has been made anew since the rows were read. Null when nothing is left.
    /// </summary>
    public MatchReportRows? Admitted(bool strongIsOpen, DateTimeOffset? openGoodSince)
    {
        var goodIsOpen = openGoodSince is not null && openGoodSince == goodSince;
        var admitted = rows
            .Where(row => row.Match.Grade == NotifiableMatchGrade.Strong ? strongIsOpen : goodIsOpen)
            .ToList();
        return admitted.Count == rows.Count ? this
            : admitted.Count == 0 ? null
            : new MatchReportRows(admitted, goodSince, onThePage, others);
    }

    public MatchReportContent Compose()
    {
        var good = ListOf(NotifiableMatchGrade.Good);
        return new MatchReportContent(ListOf(NotifiableMatchGrade.Strong), good, CountOthers(goodIsListed: good is not null));
    }

    /// <summary>The Top matches, and the Good ones when the mail does not list any. Null when the matches page shows none.</summary>
    private OtherMatchCounts? CountOthers(bool goodIsListed)
    {
        var counted = others.Where(match => !goodIsListed || match.Grade == NotifiableMatchGrade.Top).ToList();
        var shown = counted.Count(match => onThePage.Contains(match.Id));
        return shown == 0
            ? null
            : new OtherMatchCounts(
                counted.Count(match => match.Grade == NotifiableMatchGrade.Good),
                counted.Count(match => match.Grade == NotifiableMatchGrade.Top),
                shown);
    }

    /// <summary>
    /// One grade's list. Its number is exact while the matches page shows every row of it, or the mail itself lists them
    /// all. Otherwise the mail says "fler än" the number the reader can see.
    /// </summary>
    private MatchReportList? ListOf(NotifiableMatchGrade grade)
    {
        var ofGrade = rows.Where(row => row.Match.Grade == grade).ToList();
        if (ofGrade.Count == 0)
            return null;

        var shown = ofGrade.Count(row => onThePage.Contains(row.Match.Id));
        return new MatchReportList(
            [
                .. ofGrade.Take(PeriodicReportEmail.MaxItemsPerList)
                    .Select(row => new PeriodicReportAdItem(row.Title, row.Company)),
            ],
            new PeriodicReportCount(ofGrade.Count, Math.Max(shown, PeriodicReportEmail.MaxItemsPerList)));
    }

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
