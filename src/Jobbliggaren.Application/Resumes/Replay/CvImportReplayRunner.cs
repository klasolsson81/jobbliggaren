using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// One run of the counts-only replay of the CV import (#2365, ADR 0197): every stored original at the
/// cutoff is read through the current release's import chain, and the run reports totals per outcome
/// class and nothing per file. Its purpose is to find and correct faults in the CV import.
///
/// <para>The order is the design: the instrument is checked, the start row is written, and only then is
/// a table with personal data read. Owners are replayed one at a time, each in a scope of its own. The
/// end row is written after the last scope has closed and before the caller prints anything.</para>
/// </summary>
public sealed class CvImportReplayRunner(
    ICvImportReplayPreflight preflight,
    ICvImportReplayCohort cohort,
    ICvImportReplayOwnerReplayer replayer,
    IDateTimeProvider clock)
{
    public async Task<CvImportReplayRecord> RunAsync(
        StatedReleaseCommit commit, ICvImportReplayAuditTrail auditTrail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commit);
        ArgumentNullException.ThrowIfNull(auditTrail);

        var startedAt = clock.UtcNow;
        var run = new CvImportReplayRun(
            Guid.CreateVersion7(startedAt), startedAt, CvImportReplayPolicy.Cutoff, commit);

        var startRowWritten = false;
        CvImportReplayRecord record;
        try
        {
            if (run.Cutoff > run.StartedAt)
                throw new InvalidOperationException("The cutoff lies after the run's start.");

            await preflight.EnsureReadyAsync(cancellationToken);

            await auditTrail.RecordStartedAsync(
                new CvImportReplayStarted(run.RunId, run.StartedAt, run.Cutoff, run.Commit.Value),
                cancellationToken);
            startRowWritten = true;

            record = await ReplayCohortAsync(run, cancellationToken);
        }
        // Every failure of a run ends as one Failed record that names the exception's type and nothing
        // else of it. The exception itself may quote a file, so it is never rethrown past this method.
        catch (Exception ex)
        {
            record = CvImportReplayRecord.Failed(run, clock.UtcNow, ex.GetType());
        }

        if (!startRowWritten)
            return record;

        try
        {
            using var endRowLimit = new CancellationTokenSource(CvImportReplayPolicy.EndRowWriteLimit);
            await auditTrail.RecordCompletedAsync(
                new CvImportReplayCompleted(run.RunId, record.CompletedAt, record), endRowLimit.Token);
        }
        // Totals whose end row could not be written are not reported: the run's durable record comes
        // first.
        catch (Exception ex)
        {
            record = CvImportReplayRecord.Failed(run, clock.UtcNow, ex.GetType());
        }

        return record;
    }

    private async Task<CvImportReplayRecord> ReplayCohortAsync(
        CvImportReplayRun run, CancellationToken cancellationToken)
    {
        var snapshot = await cohort.ReadAsync(run.Cutoff, cancellationToken);
        var accounting = snapshot.Accounting;
        var items = snapshot.WorkItems;

        if (accounting.Eligible != items.Count
            || accounting.Cohort != accounting.PnrFlagged + accounting.DiscardedParse
                + accounting.OwnerMissing + accounting.OwnerDeleting + accounting.Eligible)
        {
            throw new InvalidOperationException("The cohort does not add up to its exclusions and its eligible files.");
        }

        if (accounting.Eligible < CvImportReplayPolicy.Floor)
            return CvImportReplayRecord.BelowFloor(run, clock.UtcNow);

        var files = new List<(CvImportReplayWorkItem Item, CvImportReplayFileOutcome? Outcome)>(items.Count);
        foreach (var (owner, ownerItems) in GroupByOwner(items))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await replayer.ReplayOwnerAsync(owner, ownerItems, cancellationToken);
            if (!result.KeyFound)
            {
                files.AddRange(ownerItems.Select(item => (item, (CvImportReplayFileOutcome?)null)));
                continue;
            }

            if (result.Outcomes.Count != ownerItems.Count)
                throw new InvalidOperationException("An owner's outcomes do not match the owner's files.");

            for (var i = 0; i < ownerItems.Count; i++)
                files.Add((ownerItems[i], result.Outcomes[i]));
        }

        var totals = CvImportReplayTotals.From(accounting, files);

        // The floor again, on the files that reached an outcome class: the classes describe those files.
        return totals.Processed < CvImportReplayPolicy.Floor
            ? CvImportReplayRecord.BelowFloor(run, clock.UtcNow)
            : CvImportReplayRecord.Completed(run, clock.UtcNow, totals);
    }

    // Keeps the work list's order and never interleaves two owners: one owner's files are consecutive.
    private static List<(JobSeekerId Owner, List<CvImportReplayWorkItem> Items)> GroupByOwner(
        IReadOnlyList<CvImportReplayWorkItem> items)
    {
        var groups = new List<(JobSeekerId Owner, List<CvImportReplayWorkItem> Items)>();
        var index = new Dictionary<JobSeekerId, int>();
        foreach (var item in items)
        {
            if (!index.TryGetValue(item.OwnerId, out var at))
            {
                at = groups.Count;
                index[item.OwnerId] = at;
                groups.Add((item.OwnerId, []));
            }

            groups[at].Items.Add(item);
        }

        return groups;
    }
}
