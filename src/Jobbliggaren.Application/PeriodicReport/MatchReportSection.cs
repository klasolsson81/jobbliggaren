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
/// open, one list per grade, and how many matches came besides (#1665, ADR 0211 D5). First stand the Top matches a
/// Toppmatch mail has sent since the last report: a repetition, read and never claimed, since
/// <c>TopMatchMailDispatcher</c> is the only claimer of Top rows.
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

        return await CompleteAsync(rows, goodSince, userId, now, lastReportAt, ct);
    }

    /// <summary>
    /// The section of a report that another source causes: the mailed Top matches and the numbers beside them. Null when
    /// there is no such Top match. It claims nothing.
    /// </summary>
    public async Task<MatchReportRows?> ReadWithoutNewsAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset? lastReportAt, CancellationToken ct)
    {
        var section = await CompleteAsync([], goodSince: null, userId, now, lastReportAt, ct);
        return section.IsEmpty ? null : section;
    }

    private async Task<MatchReportRows> CompleteAsync(
        IReadOnlyList<MatchReportRow> rows,
        DateTimeOffset? goodSince,
        Guid userId,
        DateTimeOffset now,
        DateTimeOffset? lastReportAt,
        CancellationToken ct)
    {
        var since = await PeriodStartAsync(userId, now, lastReportAt, ct);
        return new MatchReportRows(
            rows,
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
    /// The Top matches a Toppmatch mail sent the recipient in the period, newest first. <c>SentAt</c> decides and not
    /// <c>CreatedAt</c>: a Top match that no mail has named is only ever a number here. Untracked, so nothing can change it.
    /// </summary>
    private async Task<List<MailedTopMatch>> ReadMailedTopAsync(
        Guid userId, DateTimeOffset now, DateTimeOffset since, CancellationToken ct)
    {
        var open = NotificationMail.MailedTopMatchReport.Apply(db.JobSeekers);
        return await (
                from match in db.UserJobAdMatches.AsNoTracking()
                join ad in db.JobAds on match.JobAdId equals ad.Id
                where match.UserId == userId
                      && match.Grade == NotifiableMatchGrade.Top
                      && match.SentAt > since
                      && match.CreatedAt >= now - PeriodicReportJob.MaxRowAge
                      && open.Any(seeker => seeker.UserId == match.UserId)
                      && ad.Status == JobAdStatus.Active
                      && (ad.ExpiresAt == null || ad.ExpiresAt >= now)
                orderby match.CreatedAt descending, match.Id
                select new MailedTopMatch(match.Id, match.JobAdId, ad.Title, ad.Company.Name))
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

/// <summary>A Top match a Toppmatch mail has sent. It carries no row, so the report has nothing to claim or change.</summary>
internal sealed record MailedTopMatch(UserJobAdMatchId Id, JobAdId JobAdId, string Title, string Company);

/// <summary>A match of a grade that may be only counted. The ones the mail lists are taken out when it is composed.</summary>
internal sealed record OtherMatch(UserJobAdMatchId Id, NotifiableMatchGrade Grade);

/// <summary>
/// One recipient's match section: the rows the report claims, with the stamp the Good ones were read under, and the Top
/// matches it repeats. Only the first are news, so a section without them causes no report.
/// </summary>
internal sealed class MatchReportRows(
    IReadOnlyList<MatchReportRow> rows,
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
    /// The rows that may still go, grade by grade. A grade whose gate has closed is left out, and so are the Good ones
    /// when that choice has been made anew since the rows were read. Null when nothing is left.
    /// </summary>
    public MatchReportRows? Admitted(bool mailedTopIsOpen, bool strongIsOpen, DateTimeOffset? openGoodSince)
    {
        var goodIsOpen = openGoodSince is not null && openGoodSince == goodSince;
        var admitted = rows
            .Where(row => row.Match.Grade == NotifiableMatchGrade.Strong ? strongIsOpen : goodIsOpen)
            .ToList();
        var left = new MatchReportRows(admitted, goodSince, mailedTopIsOpen ? mailedTop : [], onThePage, others);
        return left.IsEmpty ? null : left;
    }

    public MatchReportContent Compose()
    {
        var good = ListOf(NotifiableMatchGrade.Good);
        return new MatchReportContent(
            ListOf([.. mailedTop.Select(match => (match.Id, match.Title, match.Company))]),
            ListOf(NotifiableMatchGrade.Strong),
            good,
            CountOthers(goodIsListed: good is not null));
    }

    /// <summary>
    /// The Top matches the first list does not stand for, and the Good ones when the mail does not list any. Null when the
    /// matches page shows none.
    /// </summary>
    private OtherMatchCounts? CountOthers(bool goodIsListed)
    {
        var listedTop = mailedTop.Select(match => match.Id).ToHashSet();
        var counted = others
            .Where(match => match.Grade == NotifiableMatchGrade.Top ? !listedTop.Contains(match.Id) : !goodIsListed)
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
    private MatchReportList? ListOf(IReadOnlyList<(UserJobAdMatchId Id, string Title, string Company)> matches)
    {
        if (matches.Count == 0)
            return null;

        var shown = matches.Count(match => onThePage.Contains(match.Id));
        return new MatchReportList(
            [
                .. matches.Take(PeriodicReportEmail.MaxItemsPerList)
                    .Select(match => new PeriodicReportAdItem(match.Title, match.Company)),
            ],
            new PeriodicReportCount(matches.Count, Math.Max(shown, PeriodicReportEmail.MaxItemsPerList)));
    }

    private MatchReportList? ListOf(NotifiableMatchGrade grade) => ListOf(
        [.. rows.Where(row => row.Match.Grade == grade).Select(row => (row.Match.Id, row.Title, row.Company))]);

    /// <summary>
    /// Claims every new row, shown or only counted, so the remainder never comes back in a later report. The mailed Top
    /// matches are not among them.
    /// </summary>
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
