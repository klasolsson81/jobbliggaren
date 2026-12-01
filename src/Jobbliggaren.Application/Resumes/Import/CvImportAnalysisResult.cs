using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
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
    IReadOnlyList<ProposedSkill> skillProposals)
{
    public CvExtractionResult Extraction { get; } = extraction;

    /// <summary>True when the extraction gave usable text and the chain segmented it. False when it
    /// recorded a failed confidence instead.</summary>
    public bool Segmented { get; } = segmented;

    /// <summary>The personnummer the scan found in the file's own text. A file name is not part of the
    /// analysis; the import scans it separately.</summary>
    public IReadOnlyList<PersonnummerMatch> BodyPersonnummerMatches { get; } = bodyPersonnummerMatches;

    public ParsedResumeContent Content { get; } = content;

    public ResumeLanguage Language { get; } = language;

    public ParseConfidence Confidence { get; } = confidence;

    public IReadOnlyList<OccupationCandidate> OccupationCandidates { get; } = occupationCandidates;

    public IReadOnlyList<ProposedSkill> SkillProposals { get; } = skillProposals;

    public override string ToString() => nameof(CvImportAnalysisResult);
}
