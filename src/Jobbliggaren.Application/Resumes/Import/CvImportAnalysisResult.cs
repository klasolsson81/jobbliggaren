using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Import;

/// <summary>
/// What <see cref="CvImportAnalysis"/> reads out of one CV file. It carries CV text, so it is a class
/// and not a record: a record's generated <c>ToString</c> would print every member.
/// </summary>
public sealed class CvImportAnalysisResult(
    CvExtractionResult extraction,
    bool segmented,
    IReadOnlyList<PersonnummerMatch> bodyPersonnummerMatches,
    ParsedResumeContent content,
    ResumeLanguage language,
    ParseConfidence confidence,
    IReadOnlyList<OccupationCandidate> occupationCandidates,
    IReadOnlyList<ProposedSkill> skillProposals,
    bool declaredSkillsProposed,
    CvLayoutMetrics layout)
{
    public CvExtractionResult Extraction { get; } = extraction;

    /// <summary>True when the extraction gave usable text and the chain segmented it. False when it
    /// recorded a failed confidence instead.</summary>
    public bool Segmented { get; } = segmented;

    /// <summary>Why the import refuses the text itself, or null. Nothing is derived from a refused text (#2556).</summary>
    public DomainError? Refusal { get; private init; }

    /// <summary>The personnummer the scan found in the file's own text, each as often as
    /// <see cref="CvPersonnummerScan"/> counts it, or else in the sections. A file name is not part of the
    /// analysis; the import scans it separately.</summary>
    public IReadOnlyList<PersonnummerMatch> BodyPersonnummerMatches { get; } = bodyPersonnummerMatches;

    /// <summary>One of them was found outside the text of the CV's own pages (#2556).</summary>
    public bool PersonnummerOutsideText { get; init; }

    public ParsedResumeContent Content { get; } = content;

    public ResumeLanguage Language { get; } = language;

    public ParseConfidence Confidence { get; } = confidence;

    public IReadOnlyList<OccupationCandidate> OccupationCandidates { get; } = occupationCandidates;

    public IReadOnlyList<ProposedSkill> SkillProposals { get; } = skillProposals;

    /// <summary>True when the proposals come from the CV's Skills section, false when there are none or
    /// they come from the reserve (ADR 0210). Read by the replay; the import stores no source.</summary>
    public bool DeclaredSkillsProposed { get; } = declaredSkillsProposed;

    /// <summary>The file's page geometry and size, read with the text. It carries no CV text.</summary>
    public CvLayoutMetrics Layout { get; } = layout;

    internal static CvImportAnalysisResult Refused(
        CvExtractionResult extraction,
        IReadOnlyList<PersonnummerMatch> bodyPersonnummerMatches,
        CvLayoutMetrics layout,
        DomainError refusal) =>
        new(extraction, segmented: false, bodyPersonnummerMatches, ParsedResumeContent.Empty, ResumeLanguage.Sv,
            ParseConfidence.Failed(ParseFallbackReason.ExtractionFailed), [], [], declaredSkillsProposed: false, layout)
        {
            Refusal = refusal,
        };

    public override string ToString() => nameof(CvImportAnalysisResult);
}
