using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Matching.Jobs.BackgroundMatching;
using Jobbliggaren.Application.Matching.Queries.GetMyMatches;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// The report's match section: the recipient's Pending Top, Strong and Good matches, each grade only while its own gate is
/// open, one list per grade, and how many matches came besides (#1665, ADR 0211 D5). The Top list holds two kinds: the
/// matches this report is the first to mail, which it claims, and those the Toppmatch mail has sent since the last report,
/// a repetition that is read and never claimed.
/// </summary>
internal sealed class MatchReportSection(IAppDbContext db)
{
    /// <summary>
    /// The rows a report may claim, and the only place that decides it. Each grade needs its own gate open, and none
    /// waits for another. A Good or Top match must also have been stored after the recipient turned that choice on, so a
    /// late "on" never lists what was there before. A Top match the Toppmatch mail may still send is left to it: that is
    /// one it is on for, while both the match and the ad are younger than <c>DirectMailWindow</c>.
    /// Only an Active ad qualifies, an allow-list, because an erased ad's row survives with a blanked title (#842). An ad
    /// whose last day was yesterday is still Active at midnight, until <c>ExpireJobAdsJob</c> runs, so the date is read
    /// as well.
    /// </summary>
    private IQueryable<ListableMatch> Listable(DateTimeOffset now)
    {
        var strongOn = NotificationMail.StrongMatchReport.Apply(db.JobSeekers);
        var goodChosen = NotificationMail.GoodMatchReport.Apply(db.JobSeekers);
        var topChosen = NotificationMail.TopMatchReport.Apply(db.JobSeekers);
        var mailedDirectly = NotificationMail.TopMatch.Apply(db.JobSeekers);
        var directSince = now - TopMatchMailDispatcher.DirectMailWindow;
        return
            from match in db.UserJobAdMatches
            join ad in db.JobAds on match.JobAdId equals ad.Id
            where ((match.Grade == NotifiableMatchGrade.Strong
                    && strongOn.Any(seeker => seeker.UserId == match.UserId))
                   || (match.Grade == NotifiableMatchGrade.Good
                       && goodChosen.Any(seeker => seeker.UserId == match.UserId
                                                   && match.CreatedAt > seeker.Preferences.GoodMatchReportMailAt))
                   || (match.Grade == NotifiableMatchGrade.Top
                       && topChosen.Any(seeker => seeker.UserId == match.UserId
                                                  && match.CreatedAt > seeker.Preferences.TopMatchReportMailAt)
                       && (match.CreatedAt < directSince
                           || ad.CreatedAt < directSince
                           || !mailedDirectly.Any(seeker => seeker.UserId == match.UserId))))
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
        // Read before the rows. Were a choice turned off and on in between, the rows would answer to a later stamp than
        // this one, and Admitted leaves that grade's out.
        var goodSince = await NotificationMail.GoodMatchReport.Apply(db.JobSeekers)
            .Where(seeker => seeker.UserId == userId)
            .Select(seeker => seeker.Preferences.GoodMatchReportMailAt)
            .FirstOrDefaultAsync(ct);
        var topSince = await NotificationMail.TopMatchReport.Apply(db.JobSeekers)
            .Where(seeker => seeker.UserId == userId)
            .Select(seeker => seeker.Preferences.TopMatchReportMailAt)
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

        return await CompleteAsync(rows, topSince, goodSince, userId, now, lastReportAt, ct);
    }

    /// <summary>
    /// The section of a report that another source causes: the Top matches the Toppmatch mail has sent and the numbers
    /// beside them. Null when there is no such match. It claims nothing.
    /// </summary>
    public async Task<MatchReportRows?> ReadWithoutNewsAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var section = await CompleteAsync([], topSince: null, goodSince: null, userId, now, lastReportAt, ct);
        return section.IsEmpty ? null : section;
    }

    private async Task<MatchReportRows> CompleteAsync(
        IReadOnlyList<MatchReportRow> rows,
        DateTimeOffset? topSince,
        DateTimeOffset? goodSince,
        Guid userId,
        DateTimeOffset now,
        DateTimeOffset? lastReportAt,
        CancellationToken ct)
    {
        var since = await PeriodStartAsync(userId, now, lastReportAt, ct);
        return new MatchReportRows(
            rows,
            topSince,
            goodSince,
            await ReadMailedTopAsync(userId, now, since, ct),
            await ReadMatchesPageAsync(userId, ct),
            await ReadOthersAsync(userId, now, since, ct));
    }

    /// <summary>
    /// When the recipient's period began: at their last report, or one period back when there is none, and never further
    /// back than a row may be mailed.
    /// </summary>
    private async Task<DateTimeOffset> PeriodStartAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var since = lastReportAt
            ?? now.AddDays(await db.JobSeekers.AnyAsync(
                seeker => seeker.UserId == userId && seeker.Preferences.DigestCadence == DigestCadence.Daily, ct) ? -1 : -7);
        var oldest = now - PeriodicReportJob.MaxRowAge;
        return since < oldest ? oldest : since;
    }

    /// <summary>
    /// The Top matches the Toppmatch mail sent the recipient in the period, whether or not that mail is on now. Its own
    /// sends only: one an earlier report mailed is not listed again. Untracked, so nothing can change them.
    /// </summary>
    private async Task<List<MailedTopMatch>> ReadMailedTopAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset since, CancellationToken ct)
    {
        var open = NotificationMail.TopMatchReport.Apply(db.JobSeekers);
        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                      && match.Grade == NotifiableMatchGrade.Top
                      && match.SentAt > since
                      && !match.SentInReport
                      && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                      && open.Any(seeker => seeker.UserId == match.UserId)
                      && ad.Status == JobAdStatus.Active
                      && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
                select new MailedTopMatch(match.Id, match.JobAdId, match.CreatedAt, ad.Title, ad.Company.Name))
            .ToListAsync(ct);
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
    /// The Good and Top matches the recipient got in the period. A withheld row was never news to the reader and is not
    /// read.
    /// </summary>
    private async Task<List<OtherMatch>> ReadOthersAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset since, CancellationToken ct) =>
        await (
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

    /// <summary>
    /// When each user was last mailed a match in the report. A Top row may have been sent by the Toppmatch mail instead,
    /// whose time says nothing about the report.
    /// </summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.UserJobAdMatches
            .Where(match => (match.Grade != NotifiableMatchGrade.Top || match.SentInReport)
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

/// <summary>A Top match the Toppmatch mail has sent. It carries no row, so the report has nothing to claim or change.</summary>
internal sealed record MailedTopMatch(
    UserJobAdMatchId Id, JobAdId JobAdId, DateTimeOffset CreatedAt, string Title, string Company);

/// <summary>A Top or Good match the mail may count. One it lists is not counted a second time when it is composed.</summary>
internal sealed record OtherMatch(UserJobAdMatchId Id, NotifiableMatchGrade Grade);

/// <summary>
/// One recipient's match section: the rows the report claims, with the stamps the Top and the Good ones were read under,
/// and the Top matches it repeats. Only the first are news, so a section without them causes no report.
/// </summary>
internal sealed class MatchReportRows(
    IReadOnlyList<MatchReportRow> rows,
    DateTimeOffset? topSince,
    DateTimeOffset? goodSince,
    IReadOnlyList<MailedTopMatch> mailedTop,
    IReadOnlySet<UserJobAdMatchId> onThePage,
    IReadOnlyList<OtherMatch> others)
{
    public IReadOnlySet<JobAdId> AdIds { get; } =
        rows.Select(row => row.Match.JobAdId).Concat(mailedTop.Select(match => match.JobAdId)).ToHashSet();

    public bool HasNews => rows.Count > 0;

    public bool IsEmpty => rows.Count == 0 && mailedTop.Count == 0;

    /// <summary>
    /// The rows that may still go, grade by grade. A grade whose gate has closed is left out, and so are the Top and the
    /// Good rows to claim when that choice has been made anew since they were read. The Top matches already mailed do not
    /// answer to the stamp, so they stay while the choice is on. Null when nothing is left.
    /// </summary>
    public MatchReportRows? Admitted(DateTimeOffset? openTopSince, bool strongIsOpen, DateTimeOffset? openGoodSince)
    {
        var admitted = rows
            .Where(row => row.Match.Grade switch
            {
                NotifiableMatchGrade.Top => openTopSince is not null && openTopSince == topSince,
                NotifiableMatchGrade.Strong => strongIsOpen,
                NotifiableMatchGrade.Good => openGoodSince is not null && openGoodSince == goodSince,
                _ => false,
            })
            .ToList();
        var left = new MatchReportRows(
            admitted, topSince, goodSince, openTopSince is not null ? mailedTop : [], onThePage, others);
        return left.IsEmpty ? null : left;
    }

    public MatchReportContent Compose()
    {
        var top = TopList();
        var good = ListOf(NotifiableMatchGrade.Good);
        return new MatchReportContent(
            top,
            ListOf(NotifiableMatchGrade.Strong),
            good,
            CountOthers(topIsListed: top is not null, goodIsListed: good is not null));
    }

    /// <summary>
    /// The list of Top matches. Its number also covers the Top matches that are only counted, so the mail never gives two
    /// numbers for one grade, unless the matches page shows none of those. The number is exact while the reader can see
    /// every match behind it, in the mail or on that page. Otherwise the mail says "fler än" how many they can see.
    /// </summary>
    private MatchReportList? TopList()
    {
        var listed = TopMatches();
        if (listed.Count == 0)
            return null;

        var behindTheNumber = listed.Select(match => match.Id).ToHashSet();
        var onlyCounted = others
            .Where(match => match.Grade == NotifiableMatchGrade.Top && !behindTheNumber.Contains(match.Id))
            .Select(match => match.Id)
            .ToList();
        if (onlyCounted.Any(onThePage.Contains))
            behindTheNumber.UnionWith(onlyCounted);

        var inTheMail = listed.Take(PeriodicReportEmail.MaxItemsPerList).ToList();
        var seen = inTheMail.Select(match => match.Id).Concat(behindTheNumber.Where(onThePage.Contains)).ToHashSet();
        return new MatchReportList(
            [.. inTheMail.Select(match => new PeriodicReportAdItem(match.Title, match.Company))],
            new PeriodicReportCount(behindTheNumber.Count, seen.Count));
    }

    /// <summary>Both kinds of Top matches, newest first. The reader is not told them apart.</summary>
    private List<MailedTopMatch> TopMatches() =>
    [
        .. rows.Where(row => row.Match.Grade == NotifiableMatchGrade.Top)
            .Select(row => new MailedTopMatch(
                row.Match.Id, row.Match.JobAdId, row.Match.CreatedAt, row.Title, row.Company))
            .Concat(mailedTop)
            .OrderByDescending(match => match.CreatedAt)
            .ThenBy(match => match.Id.Value),
    ];

    /// <summary>
    /// The Top and the Good matches, each when the mail does not list any of that grade. Null when the matches page shows
    /// none.
    /// </summary>
    private OtherMatchCounts? CountOthers(bool topIsListed, bool goodIsListed)
    {
        var counted = others
            .Where(match => match.Grade == NotifiableMatchGrade.Top ? !topIsListed : !goodIsListed)
            .ToList();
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
        var matches = rows.Where(row => row.Match.Grade == grade).ToList();
        if (matches.Count == 0)
            return null;

        var shown = matches.Count(row => onThePage.Contains(row.Match.Id));
        return new MatchReportList(
            [
                .. matches.Take(PeriodicReportEmail.MaxItemsPerList)
                    .Select(row => new PeriodicReportAdItem(row.Title, row.Company)),
            ],
            new PeriodicReportCount(matches.Count, Math.Max(shown, PeriodicReportEmail.MaxItemsPerList)));
    }

    /// <summary>
    /// Claims every new row, shown or only counted, so the remainder never comes back in a later report. The Top matches
    /// already mailed are not among them.
    /// </summary>
    public void MarkQueued()
    {
        foreach (var row in rows)
            row.Match.MarkQueued();
    }

    public void MarkSent(IDateTimeProvider clock)
    {
        foreach (var row in rows)
            row.Match.MarkSentInReport(clock);
    }
}
