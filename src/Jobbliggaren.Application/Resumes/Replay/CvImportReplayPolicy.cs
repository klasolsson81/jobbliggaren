namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// The constants of the counts-only replay of the CV import (#2365, ADR 0197). They are code, so a
/// change to any of them is a reviewed change.
/// </summary>
public static class CvImportReplayPolicy
{
    /// <summary>
    /// The one cohort every run of the series reads: the originals captured at or before this instant,
    /// which is before release 1722 carried the first #2365 fix. It is not an input. Two runs with
    /// different cutoffs could be subtracted to one upload's outcome.
    /// </summary>
    public static readonly DateTimeOffset Cutoff = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Fewer files than this, eligible or reaching an outcome, and the run reports no total at all.
    /// Chosen, not derived; the controller may move it.
    /// </summary>
    public const int Floor = 10;

    /// <summary>
    /// The time one file gets. Reading and segmenting it happen in the reader process, which is ended at its own, shorter
    /// deadline and when this one fires (#2556). What follows honours the token cooperatively.
    /// </summary>
    public static readonly TimeSpan PerFileLimit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The end row is written under its own limit and never under the run's token, which is already
    /// cancelled when a run is stopped.
    /// </summary>
    public static readonly TimeSpan EndRowWriteLimit = TimeSpan.FromSeconds(5);
}
