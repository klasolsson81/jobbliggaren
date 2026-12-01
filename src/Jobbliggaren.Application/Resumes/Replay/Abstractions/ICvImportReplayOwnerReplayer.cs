using Jobbliggaren.Domain.JobSeekers;

namespace Jobbliggaren.Application.Resumes.Replay.Abstractions;

/// <summary>
/// Replays one owner's files. Each call opens a scope of its own that holds that owner's key and no
/// other, and has closed it when the returned task completes. Only classes and yes/no values cross this
/// port; no byte and no text of a file does.
/// </summary>
public interface ICvImportReplayOwnerReplayer
{
    Task<CvImportReplayOwnerResult> ReplayOwnerAsync(
        JobSeekerId owner, IReadOnlyList<CvImportReplayWorkItem> items, CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="KeyFound"/> is false when the owner has no key row; nothing was opened and
/// <see cref="Outcomes"/> is empty. Otherwise <see cref="Outcomes"/> holds one outcome per item, in the
/// items' order.
/// </summary>
public sealed record CvImportReplayOwnerResult(bool KeyFound, IReadOnlyList<CvImportReplayFileOutcome> Outcomes);
