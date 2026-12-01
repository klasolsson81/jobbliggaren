namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>A run's identity, fixed before anything is read.</summary>
public sealed record CvImportReplayRun(
    Guid RunId, DateTimeOffset StartedAt, DateTimeOffset Cutoff, StatedReleaseCommit Commit);

/// <summary>
/// The only thing that leaves a run: the run line is this record, and the end audit row carries it.
/// Its members are integers, enum names, timestamps, the stated commit and, for a failed run, one type
/// name. A further member is a change security-auditor reviews (ADR 0197).
///
/// <para><see cref="Totals"/> is present for a <see cref="CvImportReplayResult.Completed"/> run and for no
/// other. The three factories are the only constructors, so a failed or below-floor run cannot carry a
/// partial count that a later run could be subtracted from.</para>
/// </summary>
public sealed record CvImportReplayRecord
{
    private CvImportReplayRecord(
        Guid runId,
        DateTimeOffset startedAt,
        DateTimeOffset completedAt,
        DateTimeOffset cutoff,
        string? statedReleaseCommit,
        CvImportReplayResult result,
        string? failure,
        CvImportReplayTotals? totals)
    {
        RunId = runId;
        StartedAt = startedAt;
        CompletedAt = completedAt;
        Cutoff = cutoff;
        StatedReleaseCommit = statedReleaseCommit;
        Result = result;
        Failure = failure;
        Totals = totals;
    }

    public Guid RunId { get; }

    public DateTimeOffset StartedAt { get; }

    public DateTimeOffset CompletedAt { get; }

    public DateTimeOffset Cutoff { get; }

    /// <summary>Null only when the run was refused before a commit was accepted.</summary>
    public string? StatedReleaseCommit { get; }

    public CvImportReplayResult Result { get; }

    /// <summary>The full type name of the outermost exception of a failed run, and nothing else of it:
    /// no message, no stack, no inner exception.</summary>
    public string? Failure { get; }

    public CvImportReplayTotals? Totals { get; }

    public static CvImportReplayRecord Completed(
        CvImportReplayRun run, DateTimeOffset completedAt, CvImportReplayTotals totals)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(totals);

        return new(run.RunId, run.StartedAt, completedAt, run.Cutoff, run.Commit.Value,
            CvImportReplayResult.Completed, failure: null, totals);
    }

    public static CvImportReplayRecord BelowFloor(CvImportReplayRun run, DateTimeOffset completedAt)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new(run.RunId, run.StartedAt, completedAt, run.Cutoff, run.Commit.Value,
            CvImportReplayResult.BelowFloor, failure: null, totals: null);
    }

    public static CvImportReplayRecord Failed(
        CvImportReplayRun run, DateTimeOffset completedAt, Type failureType)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(failureType);

        return new(run.RunId, run.StartedAt, completedAt, run.Cutoff, run.Commit.Value,
            CvImportReplayResult.Failed, FailureName(failureType), totals: null);
    }

    /// <summary>A run that was refused before it had an identity: its input was not accepted, or its
    /// services could not be composed. Nothing was read.</summary>
    public static CvImportReplayRecord Refused(DateTimeOffset now, Type failureType)
    {
        ArgumentNullException.ThrowIfNull(failureType);

        return new(Guid.CreateVersion7(now), now, now, CvImportReplayPolicy.Cutoff, statedReleaseCommit: null,
            CvImportReplayResult.Failed, FailureName(failureType), totals: null);
    }

    private static string FailureName(Type failureType) => failureType.FullName ?? failureType.Name;
}
