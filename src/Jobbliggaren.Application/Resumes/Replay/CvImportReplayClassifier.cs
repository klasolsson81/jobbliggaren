using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// Reads an analysis down to the classes the replay counts. Pure, so every class is unit-tested without
/// a file.
/// </summary>
public static class CvImportReplayClassifier
{
    public static CvImportReplayFileOutcome Classify(CvImportAnalysisResult analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        var skillProposalsNonEmpty = analysis.SkillProposals.Count > 0;

        return new CvImportReplayFileOutcome(
            CvImportReplayFileStage.Processed,
            SkillsSectionOf(analysis, skillProposalsNonEmpty),
            skillProposalsNonEmpty,
            OccupationProposalsNonEmpty: analysis.OccupationCandidates.Count > 0,
            PersonnummerFoundNow: analysis.BodyPersonnummerMatches.Count > 0);
    }

    /// <summary>
    /// The comparison of one file, for skills or for occupations, or null for a file in neither of its two
    /// classes. It names no third class: how many files' stored proposals offered one is counted nowhere.
    /// </summary>
    public static CvImportReplayTransition? Transition(bool hasParseRow, bool storedOffered, bool offeredNow)
    {
        if (!hasParseRow)
            return CvImportReplayTransition.NoParseRow;

        return storedOffered && !offeredNow ? CvImportReplayTransition.NonEmptyToEmpty : null;
    }

    private static CvImportReplaySkillsSection SkillsSectionOf(
        CvImportAnalysisResult analysis, bool skillProposalsNonEmpty)
    {
        if (!analysis.Segmented)
            return CvImportReplaySkillsSection.NoUsableText;

        var level = SectionConfidenceLevel.NotFound;
        foreach (var section in analysis.Confidence.Sections)
        {
            if (section.Kind == ParsedSectionKind.Skills)
            {
                level = section.Level;
                break;
            }
        }

        return level switch
        {
            SectionConfidenceLevel.NotFound => CvImportReplaySkillsSection.NotFound,
            SectionConfidenceLevel.Degraded => CvImportReplaySkillsSection.Degraded,
            SectionConfidenceLevel.Confident => skillProposalsNonEmpty
                ? CvImportReplaySkillsSection.ReadResolved
                : CvImportReplaySkillsSection.ReadUnresolved,
            _ => throw new InvalidOperationException($"Unhandled section confidence level: {level}"),
        };
    }
}
