using Jobbliggaren.Application.Common.Auditing;

namespace Jobbliggaren.Application.Resumes.Replay;

// The two rows that bracket a run (ADR 0197, ADR 0035 amendment). They are two event types because the
// auditor skips a second row with the same event type and aggregate id. The payload of a system audit
// event is every public property of its type, so CvImportReplayAuditEventShapeTests pins both sets.

/// <summary>Written and committed before any stored original is read. If it cannot be written, the run
/// reads nothing.</summary>
public sealed record CvImportReplayStarted(
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    DateTimeOffset Cutoff,
    string StatedReleaseCommit)
    : SystemAuditEvent(EventTypeName, AggregateTypeName, AggregateId, OccurredAt)
{
    public const string EventTypeName = "System.CvImportReplayStarted";
    public const string AggregateTypeName = "System.CvImportReplay";
}

/// <summary>Written after the last owner's scope is closed, for a completed, a below-floor and a failed
/// run alike, and before the run line is printed.</summary>
public sealed record CvImportReplayCompleted(
    Guid AggregateId,
    DateTimeOffset OccurredAt,
    CvImportReplayRecord Record)
    : SystemAuditEvent(EventTypeName, CvImportReplayStarted.AggregateTypeName, AggregateId, OccurredAt)
{
    public const string EventTypeName = "System.CvImportReplayCompleted";
}
