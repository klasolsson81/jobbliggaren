using System.Reflection;
using System.Text.Json;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Resumes.Replay;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

// The auditor stores a system event as JSON of every public property of its type, so the two events'
// property sets are what reaches audit_log. Both are pinned exactly.
public class CvImportReplayAuditEventShapeTests
{
    private static readonly CvImportReplayRun Run = new(
        Guid.CreateVersion7(), CvImportReplayPolicy.Cutoff.AddDays(1), CvImportReplayPolicy.Cutoff, ReplayTestData.Commit);

    [Fact]
    public void Started_HasExactlyTheseProperties()
    {
        Properties(typeof(CvImportReplayStarted)).ShouldBe(
        [
            "AggregateId:Guid", "AggregateType:String", "Cutoff:DateTimeOffset", "EventType:String",
            "OccurredAt:DateTimeOffset", "StatedReleaseCommit:String",
        ]);
    }

    [Fact]
    public void Completed_HasExactlyTheseProperties()
    {
        Properties(typeof(CvImportReplayCompleted)).ShouldBe(
        [
            "AggregateId:Guid", "AggregateType:String", "EventType:String", "OccurredAt:DateTimeOffset",
            "Record:CvImportReplayRecord",
        ]);
    }

    // The auditor skips a second row with the same event type and aggregate id, so the two rows of one
    // run must differ in event type.
    [Fact]
    public void TheTwoEvents_ShareTheRunAsAggregateAndDifferInEventType()
    {
        var started = new CvImportReplayStarted(Run.RunId, Run.StartedAt, Run.Cutoff, Run.Commit.Value);
        var completed = new CvImportReplayCompleted(
            Run.RunId, Run.StartedAt, CvImportReplayRecord.BelowFloor(Run, Run.StartedAt));

        started.EventType.ShouldBe("System.CvImportReplayStarted");
        completed.EventType.ShouldBe("System.CvImportReplayCompleted");
        started.AggregateType.ShouldBe(completed.AggregateType);
        started.AggregateId.ShouldBe(completed.AggregateId);
        ((SystemAuditEvent)started).ShouldNotBeNull();
    }

    [Fact]
    public void TheStoredPayload_OfARunWithoutTotals_HasNoneAndNamesItsResult()
    {
        var completed = new CvImportReplayCompleted(
            Run.RunId, Run.StartedAt, CvImportReplayRecord.Failed(Run, Run.StartedAt, typeof(TimeoutException)));

        // As SystemEventAuditor serialises it.
        using var payload = JsonDocument.Parse(JsonSerializer.Serialize(completed, completed.GetType()));
        var record = payload.RootElement.GetProperty("Record");

        record.GetProperty("Result").GetString().ShouldBe("Failed");
        record.GetProperty("Failure").GetString().ShouldBe("System.TimeoutException");
        record.GetProperty("Totals").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static List<string> Properties(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .Select(p => $"{p.Name}:{p.PropertyType.Name}")
            .Order(StringComparer.Ordinal)];
}
