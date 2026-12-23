using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes.Files;

namespace Jobbliggaren.Application.Resumes.Replay.Abstractions;

/// <summary>
/// The cohort of a run, read from plain columns before anything is decrypted: how many stored originals
/// there are at the series' cutoff (<see cref="CvImportReplayPolicy.Cutoff"/>), how many each exclusion takes, and the eligible files.
/// </summary>
public interface ICvImportReplayCohort
{
    Task<CvImportReplayCohortSnapshot> ReadAsync(CancellationToken cancellationToken);
}

public sealed record CvImportReplayCohortSnapshot(
    CvImportReplayCohortAccounting Accounting,
    IReadOnlyList<CvImportReplayWorkItem> WorkItems);

/// <summary>The exclusions are counted with precedence (personnummer-flagged, then a discarded parse,
/// then a missing owner, then a deleting owner), so with <see cref="Eligible"/> they add up to
/// <see cref="Cohort"/>.</summary>
public sealed record CvImportReplayCohortAccounting(
    int Cohort, int PnrFlagged, int DiscardedParse, int OwnerMissing, int OwnerDeleting, int Eligible);

/// <summary>
/// One eligible file: the two ids the run needs to find it, and what is stored beside it, as yes/no
/// values. The ids are used inside the process and are never printed, so this is a class whose
/// <c>ToString</c> shows none of them.
/// </summary>
public sealed class CvImportReplayWorkItem(
    ResumeFileId fileId,
    JobSeekerId ownerId,
    string contentType,
    bool hasParseRow,
    bool storedSkillsOffered,
    bool storedOccupationsOffered)
{
    public ResumeFileId FileId { get; } = fileId;

    public JobSeekerId OwnerId { get; } = ownerId;

    public string ContentType { get; } = contentType;

    public bool HasParseRow { get; } = hasParseRow;

    /// <summary>The stored skill proposals hold a concept that is not one of the never-proposed
    /// concepts: what the read of stored proposals offers from that row.</summary>
    public bool StoredSkillsOffered { get; } = storedSkillsOffered;

    /// <summary>The stored occupation proposals hold a group that is not one of the never-proposed
    /// groups.</summary>
    public bool StoredOccupationsOffered { get; } = storedOccupationsOffered;

    public override string ToString() => nameof(CvImportReplayWorkItem);
}
