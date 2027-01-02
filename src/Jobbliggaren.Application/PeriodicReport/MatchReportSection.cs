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
/// matches this report is the first to mail, and those the Toppmatch mail has sent and no report has listed. Both are
/// claimed before the mail is handed over, and each match is listed once.
/// </summary>
internal sealed class MatchReportSection(IAppDbContext db)
{
    /// <summary>
    /// The rows a report may be the first to mail, and the only place that decides it. Each grade needs its own gate open, and none
    /// waits for another. A match must also have been stored after the recipient turned that choice on, so a
    /// late "on" never lists what was there before. A Top match the Toppmatch mail may still send is left to it: that is
    /// one stored after that mail was turned on, while both the match and the ad are younger than <c>DirectMailWindow</c>.
    /// Only an Active ad qualifies, an allow-list, because an erased ad's row survives with a blanked title (#842). An ad
    /// whose last day was yesterday is still Active at midnight, until <c>ExpireJobAdsJob</c> runs, so the date is read
    /// as well.
    /// </summary>
    private IQueryable<ListableMatch> Listable(DateTimeOffset now)
    {
        var strongChosen = NotificationMail.StrongMatchReport.Apply(db.JobSeekers);
        var goodChosen = NotificationMail.GoodMatchReport.Apply(db.JobSeekers);
        var topChosen = NotificationMail.TopMatchReport.Apply(db.JobSeekers);
        var mailedDirectly = NotificationMail.TopMatch.Apply(db.JobSeekers);
        var directSince = now - TopMatchMailDispatcher.DirectMailWindow;
        return
            from match in db.UserJobAdMatches
            join ad in db.JobAds on match.JobAdId equals ad.Id
            where ((match.Grade == NotifiableMatchGrade.Strong
                    && strongChosen.Any(seeker => seeker.UserId == match.UserId
                                                  && match.CreatedAt > seeker.Preferences.StrongMatchReportMailAt))
                   || (match.Grade == NotifiableMatchGrade.Good
                       && goodChosen.Any(seeker => seeker.UserId == match.UserId
                                                   && match.CreatedAt > seeker.Preferences.GoodMatchReportMailAt))
                   || (match.Grade == NotifiableMatchGrade.Top
                       && topChosen.Any(seeker => seeker.UserId == match.UserId
                                                  && match.CreatedAt > seeker.Preferences.TopMatchReportMailAt)
                       && (match.CreatedAt < directSince
                           || ad.CreatedAt < directSince
                           || !mailedDirectly.Any(seeker => seeker.UserId == match.UserId
                                                            && match.CreatedAt > seeker.Preferences.TopMatchMailAt))))
                  && match.NotificationStatus == NotificationStatus.Pending
                  && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                  && ad.Status == JobAdStatus.Active
                  && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
            select new ListableMatch { Match = match, Ad = ad };
    }

    /// <summary>
    /// The Top matches the Toppmatch mail has sent and no report has listed, whether or not that mail is on now. The same
    /// bounds on the row and the ad as <see cref="Listable"/>.
    /// </summary>
    private IQueryable<ListableMatch> MailedTop(DateTimeOffset now) =>
        from match in db.UserJobAdMatches
        join ad in db.JobAds on match.JobAdId equals ad.Id
        where match.Grade == NotifiableMatchGrade.Top
              && match.NotificationStatus == NotificationStatus.Sent
              && match.ReportedAt == null
              && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
              && ad.Status == JobAdStatus.Active
              && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
        select new ListableMatch { Match = match, Ad = ad };

    /// <summary>
    /// Users with a row that may cause a report. A Top match already mailed is one only when it was mailed after the
    /// recipient turned the choice on, so that turning it on starts no send of what was mailed before. A superset of the
    /// users <see cref="ReadAsync"/> has news for: the ads already mailed from a watch are left out there. The caller
    /// applies the cadence.
    /// </summary>
    public IQueryable<Guid> UsersWithRows(DateTimeOffset now)
    {
        var topChosen = NotificationMail.TopMatchReport.Apply(db.JobSeekers);
        return Listable(now).Select(row => row.Match.UserId)
            .Concat(MailedTop(now)
                .Where(row => topChosen.Any(seeker => seeker.UserId == row.Match.UserId
                                                      && row.Match.SentAt > seeker.Preferences.TopMatchReportMailAt))
                .Select(row => row.Match.UserId));
    }

    /// <summary>
    /// The rows this run may claim, each with the title and employer it would be listed with. The matching run and the
    /// Toppmatch mail write rows while this job runs, so a claim set and a display set read separately could disagree
    /// (#2118). The rows are tracked: the claim changes them. Null when there is nothing to list. The rows need not be
    /// news: a Top match mailed before the choice was made is listed only beside something that is.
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
        var strongSince = await NotificationMail.StrongMatchReport.Apply(db.JobSeekers)
            .Where(seeker => seeker.UserId == userId)
            .Select(seeker => seeker.Preferences.StrongMatchReportMailAt)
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
        if (rows.Count > 0)
        {
            // Left Pending: the ad has been mailed, this match of it has not.
            var alreadyMailed = await AdsMailedFromWatches.ReadAsync(db, userId, ct);
            rows.RemoveAll(row => alreadyMailed.Contains(row.Match.JobAdId));
        }

        var since = await PeriodStartAsync(userId, now, lastReportAt, ct);
        var mailedTop = topSince is { } chosenAt ? await ReadMailedTopAsync(userId, now, since, chosenAt, ct) : [];
        if (rows.Count == 0 && mailedTop.Count == 0)
            return null;

        return new MatchReportRows(
            rows,
            topSince,
            strongSince,
            goodSince,
            since,
            mailedTop,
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
    /// The recipient's Top matches the Toppmatch mail has sent and no report has listed. One mailed after the choice was
    /// made is listed whenever that was, so a mail that goes while a report is handed over stands in the next one. One
    /// mailed before it is listed only when it was mailed in the period. <see cref="MatchReportRows.Admitted"/> asks the
    /// same again when the choice has been made anew.
    /// </summary>
    private async Task<List<MatchReportRow>> ReadMailedTopAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset since, DateTimeOffset chosenAt, CancellationToken ct) =>
        await MailedTop(now)
            .Where(row => row.Match.UserId == userId && (row.Match.SentAt > chosenAt || row.Match.SentAt > since))
            .Select(row => new MatchReportRow(row.Match, row.Ad.Title, row.Ad.Company.Name))
            .ToListAsync(ct);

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
    /// When each user's last report with a match in it was. A Top row may have been sent by the Toppmatch mail, so its own
    /// time says nothing about the report and the time it was listed does. The other grades only the report sends, and
    /// their rows may be older than <c>ReportedAt</c>.
    /// </summary>
    public Task<Dictionary<Guid, DateTimeOffset?>> LastSentAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.UserJobAdMatches
            .Where(match => userIds.Contains(match.UserId))
            .Select(match => new
            {
                match.UserId,
                At = match.Grade == NotifiableMatchGrade.Top ? match.ReportedAt : match.SentAt,
            })
            .Where(report => report.At != null)
            .GroupBy(report => report.UserId)
            .Select(reports => new { UserId = reports.Key, Last = reports.Max(report => report.At) })
            .ToDictionaryAsync(sent => sent.UserId, sent => sent.Last, ct);
}

/// <summary>A match a report may list, and its ad.</summary>
internal sealed class ListableMatch
{
    public required UserJobAdMatch Match { get; init; }

    public required JobAd Ad { get; init; }
}

internal sealed record MatchReportRow(UserJobAdMatch Match, string Title, string Company);

/// <summary>A Top or Good match the mail may count. One it lists is not counted a second time when it is composed.</summary>
internal sealed record OtherMatch(UserJobAdMatchId Id, NotifiableMatchGrade Grade);

/// <summary>
/// One recipient's match section: the rows the report is the first to mail, with the stamp each grade was read under, and the Top matches the Toppmatch mail has sent, with when the recipient's period began.
/// </summary>
internal sealed class MatchReportRows(
    IReadOnlyList<MatchReportRow> rows,
    DateTimeOffset? topSince,
    DateTimeOffset? strongSince,
    DateTimeOffset? goodSince,
    DateTimeOffset periodStart,
    IReadOnlyList<MatchReportRow> mailedTop,
    IReadOnlySet<UserJobAdMatchId> onThePage,
    IReadOnlyList<OtherMatch> others)
{
    public IReadOnlySet<JobAdId> AdIds { get; } =
        rows.Concat(mailedTop).Select(row => row.Match.JobAdId).ToHashSet();

    /// <summary>
    /// Whether the section may cause a report: a row no mail has sent, or a Top match mailed after the choice was made. One
    /// mailed before it stands only in a report that something else causes, and a match that is only counted causes none.
    /// </summary>
    public bool HasNews => rows.Count > 0 || mailedTop.Any(row => row.Match.SentAt > topSince);

    /// <summary>
    /// The rows that may still go, grade by grade. A grade whose gate has closed is left out, and so are its
    /// rows no mail has sent when that choice has been made anew since they were read. The Top matches already mailed
    /// are then judged by the new choice: they stay if they were mailed in the period, and are no longer news. Null when
    /// nothing is left.
    /// </summary>
    public MatchReportRows? Admitted(
        DateTimeOffset? openTopSince, DateTimeOffset? openStrongSince, DateTimeOffset? openGoodSince)
    {
        var admitted = rows
            .Where(row => row.Match.Grade switch
            {
                NotifiableMatchGrade.Top => openTopSince is not null && openTopSince == topSince,
                NotifiableMatchGrade.Strong => openStrongSince is not null && openStrongSince == strongSince,
                NotifiableMatchGrade.Good => openGoodSince is not null && openGoodSince == goodSince,
                _ => false,
            })
            .ToList();
        var repeated = openTopSince is null
            ? []
            : mailedTop.Where(row => row.Match.SentAt > openTopSince || row.Match.SentAt > periodStart).ToList();
        return admitted.Count == 0 && repeated.Count == 0
            ? null
            : new MatchReportRows(admitted, openTopSince, strongSince, goodSince, periodStart, repeated, onThePage, others);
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

        var behindTheNumber = listed.Select(row => row.Match.Id).ToHashSet();
        var onlyCounted = others
            .Where(match => match.Grade == NotifiableMatchGrade.Top && !behindTheNumber.Contains(match.Id))
            .Select(match => match.Id)
            .ToList();
        if (onlyCounted.Any(onThePage.Contains))
            behindTheNumber.UnionWith(onlyCounted);

        var inTheMail = listed.Take(PeriodicReportEmail.MaxItemsPerList).ToList();
        var seen = inTheMail.Select(row => row.Match.Id).Concat(behindTheNumber.Where(onThePage.Contains)).ToHashSet();
        return new MatchReportList(
            [.. inTheMail.Select(row => new PeriodicReportAdItem(row.Title, row.Company))],
            new PeriodicReportCount(behindTheNumber.Count, seen.Count));
    }

    /// <summary>Both kinds of Top matches, newest first. The reader is not told them apart.</summary>
    private List<MatchReportRow> TopMatches() =>
    [
        .. rows.Where(row => row.Match.Grade == NotifiableMatchGrade.Top)
            .Concat(mailedTop)
            .OrderByDescending(row => row.Match.CreatedAt)
            .ThenBy(row => row.Match.Id.Value),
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
    /// Claims every row, named in the mail or in its list's number, so the remainder never comes back in a later report. A
    /// Top match already mailed is claimed by saying when it was listed. That is saved before the hand-over with the others,
    /// so a report that fails, or a crash after it has left, never lists the match twice.
    /// </summary>
    public void Claim(IDateTimeProvider clock)
    {
        foreach (var row in rows)
            row.Match.MarkQueued();
        foreach (var row in mailedTop)
            row.Match.MarkListedInReport(clock);
    }

    public void MarkSent(IDateTimeProvider clock)
    {
        foreach (var row in rows)
            row.Match.MarkSentInReport(clock);
    }
}
