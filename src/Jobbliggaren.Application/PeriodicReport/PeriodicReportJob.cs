using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Notifications;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Application.PeriodicReport;

/// <summary>
/// Sends the periodic report (#1665, ADR 0211): one mail per recipient and period, with a section per source the
/// recipient has switched on. It runs every minute of the night window (<see cref="PeriodicReportSchedule"/>) and mails
/// as many as <see cref="MailPacingRule.PeriodicReport"/> admits, the recipient who has waited longest first. The
/// committed Pending rows are the queue, so whoever a run does not reach is taken by the next.
/// <para>
/// <b>Never twice for the same rows:</b> per recipient the rows are read, claimed (<c>Pending → Queued</c>) in one
/// save, mailed once and marked <c>Sent</c> in one save. A row whose send did not complete stays Queued and is never
/// mailed again; <c>StrandedMatchReaperJob</c> fails it later. This is the only claimer of Strong and Good rows, of
/// follow hits and of Branschbevakning hits, and it must run under its worker's lock: the hit tables have no concurrency
/// token. Top rows have a second claimer, <c>TopMatchMailDispatcher</c>, under another lock. There the row's status is the
/// token, and a claim that comes second fails the whole recipient, who is read again by the next run. A Top match that
/// dispatcher has sent is claimed by its <c>ReportedAt</c>, in the same save as the others, and listed once.
/// </para>
/// <para>
/// <b>Consent is each section's own.</b> Every section's gate is read when the recipients are chosen, again before the
/// claim, and once more directly before the mail is handed over. A section whose gate has closed is left out and the
/// others still go. The match section has a gate per grade, Top, Strong and Good, each read the same three times. The
/// mail shares an envelope and a save between the purposes, never a consent.
/// </para>
/// </summary>
public sealed partial class PeriodicReportJob(
    IAppDbContext db,
    IEmailSender emailSender,
    IUserAccountService userAccounts,
    IMatchProfileBuilder profileBuilder,
    IPerUserJobAdSearchQuery perUserSearch,
    HeldBackFollowers heldBack,
    ISwedishCalendar calendar,
    IDateTimeProvider clock,
    ILogger<PeriodicReportJob> logger)
{
    /// <summary>
    /// How old a row may be and still be mailed. An older one is left where it is. A row whose ad has ended is never
    /// claimed, so this is also what keeps it from being read for ever.
    /// </summary>
    public static readonly TimeSpan MaxRowAge = TimeSpan.FromDays(14);

    /// <summary>How long a run starts new recipients, below the one-minute schedule. A send already started may run past it.</summary>
    public static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(25);

    private readonly MatchReportSection _matches = new(db);
    private readonly FollowedCompanyReportSection _followed = new(db, profileBuilder, perUserSearch, heldBack);
    private readonly CriterionReportSection _criteria = new(db);

    /// <summary>Runs once. Returns the number of reports sent.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var started = clock.UtcNow;
        if (PeriodicReportSchedule.NightAt(started, calendar) is not { } night)
        {
            LogOutsideWindow(logger);
            return 0;
        }

        var recipients = await LoadRecipientsAsync(night, started, ct);
        if (recipients.Count == 0)
        {
            LogNothingDue(logger);
            return 0;
        }

        var pacing = new MailPacingRun(MailPacingRule.PeriodicReport);
        var sent = 0;
        foreach (var recipient in recipients)
        {
            ct.ThrowIfCancellationRequested();
            if (clock.UtcNow - started >= RunBudget)
            {
                LogBudgetSpent(logger, sent);
                break;
            }

            // Asked before the rows are read as well: a recipient mailed tonight may have rows left that the report
            // cannot show, and reading them again every minute would build a profile for nothing.
            if (pacing.IsTooSoon(recipient.LastReportAt, clock.UtcNow))
                continue;

            var outcome = Outcome.Nothing;
            try
            {
                outcome = await ReportToAsync(recipient, night, started, pacing, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One recipient's failure outside the send does not stop the others. A row deleted between the read
                // and the claim lands here: the whole claim is rolled back and the next run reads again.
                LogRecipientFailed(logger, ex, recipient.UserId);
            }
            finally
            {
                // One context serves the run. Rows a failed save left changed must not be saved with the next recipient's.
                db.ClearTracking();
            }

            if (outcome == Outcome.Sent)
                sent++;
            if (outcome is Outcome.RunFull or Outcome.SendFailed)
                break;
        }

        LogDone(logger, sent, recipients.Count, _followed.GradedRecipients);
        return sent;
    }

    private async Task<List<Recipient>> LoadRecipientsAsync(
        PeriodicReportNight night, DateTimeOffset now, CancellationToken ct)
    {
        var weeklyIsDue = night.WeeklyIsDue;
        IQueryable<Guid> Due(NotificationMailGate gate) => gate.Apply(db.JobSeekers)
            .Where(js => weeklyIsDue || js.Preferences.DigestCadence == DigestCadence.Daily)
            .Select(js => js.UserId);

        var strongDue = Due(NotificationMail.StrongMatchReport);
        var goodDue = Due(NotificationMail.GoodMatchReport);
        var topDue = Due(NotificationMail.TopMatchReport);
        var withMatches = (await _matches.UsersWithRows(now)
                .Where(userId => strongDue.Contains(userId) || goodDue.Contains(userId) || topDue.Contains(userId))
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();
        var followDue = Due(NotificationMail.FollowedCompany);
        var withFollowed = (await _followed.UsersWithRows(now)
                .Where(userId => followDue.Contains(userId))
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var criterionDue = Due(NotificationMail.CriterionAds);
        var withCriteria = (await _criteria.UsersWithRows(now)
                .Where(userId => criterionDue.Contains(userId))
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var userIds = withMatches.Union(withFollowed).Union(withCriteria).ToList();
        if (userIds.Count == 0)
            return [];

        // The last report is the newest of the sections' own times: each source keeps when it was mailed.
        var lastMatches = await _matches.LastSentAsync(userIds, ct);
        var lastFollowed = await _followed.LastSentAsync(userIds, ct);
        var lastCriteria = await _criteria.LastSentAsync(userIds, ct);

        return
        [
            .. userIds
                .Select(userId => new Recipient(
                    userId,
                    withMatches.Contains(userId),
                    withFollowed.Contains(userId),
                    withCriteria.Contains(userId),
                    Latest(
                        lastMatches.GetValueOrDefault(userId),
                        lastFollowed.GetValueOrDefault(userId),
                        lastCriteria.GetValueOrDefault(userId))))
                .OrderBy(recipient => recipient.LastReportAt ?? DateTimeOffset.MinValue)
                .ThenBy(recipient => recipient.UserId),
        ];
    }

    private async Task<Outcome> ReportToAsync(
        Recipient recipient, PeriodicReportNight night, DateTimeOffset now, MailPacingRun pacing, CancellationToken ct)
    {
        var userId = recipient.UserId;
        var sections = new Sections(
            recipient.HasMatches ? await _matches.ReadAsync(userId, now, recipient.LastReportAt, ct) : null,
            recipient.HasFollowed ? await _followed.ReadAsync(userId, night, now, ct) : null,
            recipient.HasCriteria ? await _criteria.ReadAsync(userId, now, ct) : null);
        if (!sections.HasNews)
            return Outcome.Nothing;

        // A Top match mailed before the choice was made causes no report, and stands in one that something else causes.
        if (!recipient.HasMatches)
        {
            sections = sections with
            {
                Matches = await _matches.ReadAsync(userId, now, recipient.LastReportAt, ct),
            };
        }

        // Asked only when there is something to send, since an admitted mail is counted at once.
        switch (pacing.Decide(recipient.LastReportAt, clock.UtcNow))
        {
            case MailPacingDecision.RunFull:
                LogRunFull(logger, pacing.Admitted);
                return Outcome.RunFull;
            case MailPacingDecision.RecipientTooSoon:
                return Outcome.Nothing;
        }

        sections = sections.Admitted(await ReadGatesAsync(userId, ct));
        if (!sections.HasNews)
            return Outcome.Nothing;

        sections.Claim(clock);
        await db.SaveChangesAsync(ct);

        var toEmail = await userAccounts.GetEmailAsync(userId, ct);
        if (string.IsNullOrWhiteSpace(toEmail))
        {
            LogNoEmail(logger, userId);
            return Outcome.Nothing;
        }

        // The withdrawal and deletion fence, read on the live row after the claim and before the hand-over. The
        // rows of a section that goes here stay Queued and are never mailed.
        sections = sections.Admitted(await ReadGatesAsync(userId, ct));
        if (!sections.HasNews)
        {
            LogMailClosed(logger, userId);
            return Outcome.Nothing;
        }

        var content = sections.Compose();
        try
        {
            await emailSender.SendPeriodicReportEmailAsync(toEmail, content, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The run ends here, so a provider outage costs one recipient a run and not everyone.
            LogSendFailed(logger, ex, userId);
            return Outcome.SendFailed;
        }

        sections.MarkSent(clock);
        await SaveSentAsync(ct);
        LogSent(logger, userId, content.Matches?.Total ?? 0, content.FollowedCompanies?.Count.Total ?? 0,
            content.CriterionAds?.Count.Total ?? 0);
        return Outcome.Sent;
    }

    /// <summary>
    /// Saves the sent marks without the rows that are gone. The user may delete a watch, or withdraw the matching
    /// consent, while the mail is handed over, and that takes claimed rows with it. The mail has left, so the other rows
    /// must still say so. Each turn lets go of at least one row, so it ends.
    /// </summary>
    private async Task SaveSentAsync(CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException ex) when (ex.Entries.Count > 0)
            {
                foreach (var gone in ex.Entries)
                    db.Detach(gone.Entity);
            }
        }
    }

    /// <summary>
    /// Every section's gate in one statement, through the JobSeeker query filter, so a deleted account opens none.
    /// </summary>
    private async Task<Gates> ReadGatesAsync(Guid userId, CancellationToken ct)
    {
        var topMatches = NotificationMail.TopMatchReport.Apply(db.JobSeekers);
        var strongMatches = NotificationMail.StrongMatchReport.Apply(db.JobSeekers);
        var goodMatches = NotificationMail.GoodMatchReport.Apply(db.JobSeekers);
        var followed = NotificationMail.FollowedCompany.Apply(db.JobSeekers);
        var criteria = NotificationMail.CriterionAds.Apply(db.JobSeekers);
        var read = await db.JobSeekers
            .Where(js => js.UserId == userId)
            .Select(js => new
            {
                TopMatches = topMatches.Any(open => open.UserId == js.UserId),
                js.Preferences.TopMatchReportMailAt,
                StrongMatches = strongMatches.Any(open => open.UserId == js.UserId),
                js.Preferences.StrongMatchReportMailAt,
                GoodMatches = goodMatches.Any(open => open.UserId == js.UserId),
                js.Preferences.GoodMatchReportMailAt,
                Followed = followed.Any(open => open.UserId == js.UserId),
                js.Preferences.FollowedCompanyNotificationConsentAt,
                Criteria = criteria.Any(open => open.UserId == js.UserId),
                js.Preferences.CriterionAdMailConsentAt,
            })
            .FirstOrDefaultAsync(ct);
        return read is null
            ? default
            : new Gates(
                read.TopMatches ? read.TopMatchReportMailAt : null,
                read.StrongMatches ? read.StrongMatchReportMailAt : null,
                read.GoodMatches ? read.GoodMatchReportMailAt : null,
                read.Followed ? read.FollowedCompanyNotificationConsentAt : null,
                read.Criteria ? read.CriterionAdMailConsentAt : null);
    }

    private static DateTimeOffset? Latest(params ReadOnlySpan<DateTimeOffset?> times)
    {
        DateTimeOffset? latest = null;
        foreach (var time in times)
        {
            if (latest is null || time > latest)
                latest = time;
        }

        return latest;
    }

    private enum Outcome
    {
        Nothing,
        Sent,
        SendFailed,
        RunFull,
    }

    /// <summary>
    /// <paramref name="TopSince"/>, <paramref name="StrongSince"/> and <paramref name="GoodSince"/> are when the open choice of those matches was made, and
    /// <paramref name="FollowedSince"/> and <paramref name="CriteriaSince"/> when the open consent to those ads was given.
    /// Each is null when its gate is closed.
    /// </summary>
    private readonly record struct Gates(
        DateTimeOffset? TopSince,
        DateTimeOffset? StrongSince,
        DateTimeOffset? GoodSince,
        DateTimeOffset? FollowedSince,
        DateTimeOffset? CriteriaSince);

    private sealed record Recipient(
        Guid UserId, bool HasMatches, bool HasFollowed, bool HasCriteria, DateTimeOffset? LastReportAt);

    /// <summary>
    /// The rows of the sections still in the mail. The content is composed from what is left when it is sent, so an ad
    /// two sections hold moves to the later one when the first is left out.
    /// </summary>
    private sealed record Sections(
        MatchReportRows? Matches, FollowedCompanyReportRows? Followed, CriterionReportRows? Criteria)
    {
        /// <summary>Whether there is anything new to report. Without it no mail goes.</summary>
        public bool HasNews => Matches is { HasNews: true } || Followed is not null || Criteria is not null;

        public Sections Admitted(Gates gates) => new(
            Matches?.Admitted(gates.TopSince, gates.StrongSince, gates.GoodSince),
            gates.FollowedSince is { } followed && followed == Followed?.ConsentAt ? Followed : null,
            gates.CriteriaSince is { } criteria && criteria == Criteria?.ConsentAt ? Criteria : null);

        public PeriodicReportEmail Compose()
        {
            var shown = new HashSet<JobAdId>(Matches?.AdIds ?? new HashSet<JobAdId>());
            var followed = Followed?.Compose(shown);
            shown.UnionWith(Followed?.AdIds ?? new HashSet<JobAdId>());
            return new PeriodicReportEmail(Matches?.Compose(), followed, Criteria?.Compose(shown));
        }

        public void Claim(IDateTimeProvider clock)
        {
            Matches?.Claim(clock);
            Followed?.MarkQueued();
            Criteria?.MarkQueued();
        }

        public void MarkSent(IDateTimeProvider clock)
        {
            Matches?.MarkSent(clock);
            Followed?.MarkSent(clock);
            Criteria?.MarkSent(clock);
        }
    }

    // Counts, and a user id only on a per-user event. Never a title, an employer, an address, or an ad id beside a user id.
    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: outside the night window, nothing is sent")]
    private static partial void LogOutsideWindow(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "PeriodicReportJob: no report is due")]
    private static partial void LogNothingDue(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: {Sent} reports sent, {Due} recipients had rows, {Graded} were graded")]
    private static partial void LogDone(ILogger logger, int sent, int due, int graded);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: report sent to user {UserId} with {Matches} matches, {Followed} followed companies' ads and {Criteria} Branschbevakning ads")]
    private static partial void LogSent(ILogger logger, Guid userId, int matches, int followed, int criteria);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: the run's cap of {Admitted} mails is reached; the rest wait for the next run")]
    private static partial void LogRunFull(ILogger logger, int admitted);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "PeriodicReportJob: the run budget is spent after {Sent} mails; the rest wait for the next run")]
    private static partial void LogBudgetSpent(ILogger logger, int sent);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: every section of user {UserId} closed after the claim; rows left Queued")]
    private static partial void LogMailClosed(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "PeriodicReportJob: user {UserId} has no account email; rows left Queued")]
    private static partial void LogNoEmail(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "PeriodicReportJob: the send for user {UserId} failed; its rows stay Queued and the run stops")]
    private static partial void LogSendFailed(ILogger logger, Exception ex, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "PeriodicReportJob: the report for user {UserId} failed and is isolated")]
    private static partial void LogRecipientFailed(ILogger logger, Exception ex, Guid userId);
}
