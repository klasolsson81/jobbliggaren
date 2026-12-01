namespace Jobbliggaren.Application.Resumes.Replay.Abstractions;

/// <summary>
/// Writes the two audit rows of a run. It is handed to the runner as an argument and is never a service
/// of the replay's own container, so no owner's scope can reach a connection that may write.
/// </summary>
public interface ICvImportReplayAuditTrail
{
    Task RecordStartedAsync(CvImportReplayStarted started, CancellationToken cancellationToken);

    Task RecordCompletedAsync(CvImportReplayCompleted completed, CancellationToken cancellationToken);
}
