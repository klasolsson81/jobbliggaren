using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Matching.Queries;
using Jobbliggaren.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Application.Matching.Jobs.EndedAdMatchRetention;

/// <summary>
/// #2138 (ADR 0208, Amendment 2026-12-23) — deletes every stored background match whose ad is no longer active, nightly
/// (GDPR Art. 5(1)(e)). No surface shows such a match, so keeping it serves no purpose. The period stated in the
/// privacy policy rests on this job and its schedule.
/// <para>
/// <b>The ad's status decides, never the row's age.</b> An ad never returns to active: <c>JobAd</c> is born active and
/// every transition leads away from it, also when the source sends the ad again. So a deleted row cannot be missed
/// later, and the scan cannot create it anew and mail the ad a second time.
/// </para>
/// <para>
/// <b>A <see cref="NotificationStatus.Queued"/> row waits.</b> A mail job holds it: the row is claimed and committed,
/// the mail is being sent, and the save that marks it sent would fail on a missing row and leave the recipient's other
/// rows Queued as well. The row is Sent moments later, or <c>StrandedMatchReaperJob</c> marks it Failed after 48 hours,
/// and the next run deletes it.
/// </para>
/// <para>
/// One set-based delete, so it is safe to run twice and a missed night is made up by the next. Logs a count only.
/// </para>
/// </summary>
public sealed partial class EndedAdMatchRetentionJob(
    IAppDbContext db,
    ILogger<EndedAdMatchRetentionJob> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var deleted = await NewMatchSet.MatchesWhoseAdLeftActive(db)
            .Where(m => m.NotificationStatus != NotificationStatus.Queued)
            .ExecuteDeleteAsync(cancellationToken);

        LogDeleted(deleted);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "EndedAdMatchRetentionJob: deleted {Count} matches whose ad has ended")]
    private partial void LogDeleted(int count);
}
