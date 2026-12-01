namespace Jobbliggaren.Application.Resumes.Replay.Abstractions;

/// <summary>
/// Checks, before a run starts, that the instrument can measure: the seeded taxonomy is the one this
/// release embeds and the indexes the chain reads are loaded. A taxonomy that is empty or of another
/// version would turn every file's proposals empty, and the run would report a regression that is the
/// instrument's own fault. It reads reference data only.
/// </summary>
public interface ICvImportReplayPreflight
{
    /// <summary>Throws when the instrument is not ready.</summary>
    Task EnsureReadyAsync(CancellationToken cancellationToken);
}
