namespace Jobbliggaren.Infrastructure.CompanyRegister.Purge;

public enum CompanyRegisterSetOperation
{
    Export,
    Measure,
    Delete,
}

public enum CompanyRegisterSetResult
{
    Exported,
    Measured,
    Deleted,

    /// <summary>A condition of the operation did not hold. Nothing was written.</summary>
    Refused,

    /// <summary>Another session held the table. Nothing was written; the operation is run again.</summary>
    LockNotAvailable,

    Failed,
}

/// <summary>
/// What one run of a company-register set operation came to (ADR 0198). It is counts, timestamps and
/// fixed strings: never an organisation number, a name, a digest of either, a path or a host.
/// </summary>
public sealed record CompanyRegisterSetOutcome
{
    public required CompanyRegisterSetOperation Operation { get; init; }

    public required CompanyRegisterSetResult Result { get; init; }

    /// <summary>Absent only when the kind itself was the input that was refused.</summary>
    public CompanyRegisterSetKind? Kind { get; init; }

    /// <summary>One of <see cref="CompanyRegisterSetRefusal"/>'s constants.</summary>
    public string? Reason { get; init; }

    /// <summary>The name of the environment variable a refusal is about. A name, never a value.</summary>
    public string? Input { get; init; }

    public int? ExpectedCount { get; init; }

    public int? SetSize { get; init; }

    public int? BadLines { get; init; }

    public DateTimeOffset? Stamp { get; init; }

    /// <summary>Rows an export's selection found.</summary>
    public long? Selected { get; init; }

    public long? SelectedActive { get; init; }

    public DateTimeOffset? NotSyncedAfter { get; init; }

    public long? Matched { get; init; }

    public long? MatchedActive { get; init; }

    public long? MatchedDeregistered { get; init; }

    public long? SyncedAfterCutoff { get; init; }

    public DateTimeOffset? LatestSyncedAt { get; init; }

    public long? MemberRows { get; init; }

    /// <summary>Rows whose organisation number begins with 1 and is not in the set: the rows of the
    /// group a run still delivers. Measured for that kind only.</summary>
    public long? BeginningWith1OutsideSet { get; init; }

    public long? RowsDeleted { get; init; }

    public long? RowsDeletedActive { get; init; }

    public long? RowsDeletedDeregistered { get; init; }

    /// <summary>Whether the table's <c>last_vacuum</c> moved after the deletion. False does not undo
    /// a deletion: the rows are gone and their space is reclaimed by a later vacuum.</summary>
    public bool? Vacuumed { get; init; }

    public Guid? RunId { get; init; }

    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }

    public string? ErrorType { get; init; }
}

/// <summary>Why a set operation refused.</summary>
public static class CompanyRegisterSetRefusal
{
    public const string InvalidInput = "invalid-input";
    public const string SetFileMalformed = "set-file-malformed";
    public const string SetFileExists = "set-file-exists";
    public const string SetPathInsideARepository = "set-path-inside-a-repository";
    public const string CountDiffersFromExpected = "count-differs-from-expected";
    public const string ActiveRowsInSelection = "active-rows-in-selection";
    public const string CutoffNotBeforeLatestSync = "cutoff-not-before-latest-sync";
    public const string WrittenFileDiffersFromSelection = "written-file-differs-from-selection";
    public const string RowsSyncedAfterCutoff = "rows-synced-after-cutoff";
    public const string AffectedDiffersFromExpected = "affected-differs-from-expected";
}
