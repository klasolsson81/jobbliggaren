using System.Text.Json.Serialization;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// How a run ended. Written by name, in the run line and in the audit payload alike: a reordered enum
/// must not change what a stored value means between releases.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CvImportReplayResult>))]
public enum CvImportReplayResult
{
    /// <summary>The run reached its totals.</summary>
    Completed,

    /// <summary>Fewer than <see cref="CvImportReplayPolicy.Floor"/> files were eligible, or reached an
    /// outcome. No total is reported.</summary>
    BelowFloor,

    /// <summary>The run did not reach its totals. No total is reported.</summary>
    Failed,
}

/// <summary>How far one eligible file got.</summary>
public enum CvImportReplayFileStage
{
    /// <summary>The chain ran and the file has an outcome class.</summary>
    Processed,

    /// <summary>Not opened: no longer eligible when its bytes were read, or its envelope or its owner's
    /// key did not open.</summary>
    FailedOpen,

    /// <summary>Opened, and the chain threw.</summary>
    FailedAnalysis,

    /// <summary>Opened, and the chain did not finish within <see cref="CvImportReplayPolicy.PerFileLimit"/>.</summary>
    TimedOut,
}

/// <summary>What the chain read of the skills section. The five members partition the processed files.</summary>
public enum CvImportReplaySkillsSection
{
    /// <summary>The extraction gave no usable text, so nothing was segmented.</summary>
    NoUsableText,

    /// <summary>No skills heading was read.</summary>
    NotFound,

    /// <summary>A skills heading was read and its block gave nothing well-formed.</summary>
    Degraded,

    /// <summary>A Skills section with entries, none of which resolves to a concept that may be proposed.</summary>
    ReadUnresolved,

    /// <summary>A Skills section with entries, at least one of which resolves to a concept that may be proposed.</summary>
    ReadResolved,
}

/// <summary>The occupation proposals now, against the list the import stored.</summary>
public enum CvImportReplayTransition
{
    EmptyToNonEmpty,
    NonEmptyToEmpty,
    StayedEmpty,
    StayedNonEmpty,

    /// <summary>The import's parse row is gone, so there is nothing to compare with.</summary>
    NoParseRow,
}

/// <summary>
/// The two classes the skills comparison reports (security-auditor, 2026-12-14, ADR 0197 D6). A file
/// in neither is not classified.
/// </summary>
public enum CvImportReplaySkillTransition
{
    /// <summary>The stored proposals offered a skill, and the chain proposes none now.</summary>
    NonEmptyToEmpty,

    /// <summary>The import's parse row is gone, so there is nothing to compare with.</summary>
    NoParseRow,
}

/// <summary>
/// Everything one file contributes to a run: where it stopped, and for a processed file four values
/// that are each a class or a yes/no. Nothing of the file's content is in it.
/// </summary>
public readonly record struct CvImportReplayFileOutcome(
    CvImportReplayFileStage Stage,
    CvImportReplaySkillsSection SkillsSection,
    bool SkillProposalsNonEmpty,
    bool OccupationProposalsNonEmpty,
    bool PersonnummerFoundNow)
{
    public static CvImportReplayFileOutcome NotProcessed(CvImportReplayFileStage stage)
    {
        if (stage == CvImportReplayFileStage.Processed)
            throw new ArgumentException("A processed file carries its outcome.", nameof(stage));

        return new CvImportReplayFileOutcome(stage, default, false, false, false);
    }
}
