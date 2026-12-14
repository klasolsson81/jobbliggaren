using Jobbliggaren.Application.Resumes.Replay.Abstractions;

namespace Jobbliggaren.Application.Resumes.Replay;

/// <summary>
/// The totals of a completed run. Every member is an explicit integer, never a dictionary keyed by a
/// class, so the test that pins this type's members pins the set of classes too.
/// </summary>
public sealed record CvImportReplayTotals(
    int Cohort,
    int ExcludedPnrFlagged,
    int ExcludedDiscardedParse,
    int ExcludedOwnerMissing,
    int ExcludedOwnerDeleting,
    int Eligible,
    int Processed,
    int SkippedNoKey,
    int FailedOpen,
    int FailedAnalysis,
    int FailedTimedOut,
    int PersonnummerFoundNowCleanAtImport,
    CvImportReplaySkillsSectionCounts SkillsSection,
    int SkillProposalsEmpty,
    int SkillProposalsNonEmpty,
    int OccupationProposalsEmpty,
    int OccupationProposalsNonEmpty,
    CvImportReplaySkillTransitionCounts SkillTransitions,
    CvImportReplayTransitionCounts OccupationTransitions)
{
    /// <summary>
    /// Counts the files' outcomes. A skipped file (its owner has no key) is passed as null. It throws
    /// when a partition does not add up, so a miscounted run fails instead of reporting.
    /// </summary>
    public static CvImportReplayTotals From(
        CvImportReplayCohortAccounting accounting,
        IReadOnlyList<(CvImportReplayWorkItem Item, CvImportReplayFileOutcome? Outcome)> files)
    {
        ArgumentNullException.ThrowIfNull(accounting);
        ArgumentNullException.ThrowIfNull(files);

        int processed = 0, skippedNoKey = 0, failedOpen = 0, failedAnalysis = 0, timedOut = 0, pnrNow = 0;
        int noUsableText = 0, notFound = 0, degraded = 0, readUnresolved = 0, readResolved = 0;
        int skillsNonEmpty = 0, occupationsNonEmpty = 0;
        int skillsNonEmptyToEmpty = 0, skillsNoParseRow = 0;
        var occupationTransitions = new int[5];

        foreach (var (item, outcome) in files)
        {
            if (outcome is not { } o)
            {
                skippedNoKey++;
                continue;
            }

            switch (o.Stage)
            {
                case CvImportReplayFileStage.FailedOpen: failedOpen++; continue;
                case CvImportReplayFileStage.FailedAnalysis: failedAnalysis++; continue;
                case CvImportReplayFileStage.TimedOut: timedOut++; continue;
                case CvImportReplayFileStage.Processed: processed++; break;
                default: throw new InvalidOperationException($"Unhandled file stage: {o.Stage}");
            }

            switch (o.SkillsSection)
            {
                case CvImportReplaySkillsSection.NoUsableText: noUsableText++; break;
                case CvImportReplaySkillsSection.NotFound: notFound++; break;
                case CvImportReplaySkillsSection.Degraded: degraded++; break;
                case CvImportReplaySkillsSection.ReadUnresolved: readUnresolved++; break;
                case CvImportReplaySkillsSection.ReadResolved: readResolved++; break;
                default: throw new InvalidOperationException($"Unhandled skills section class: {o.SkillsSection}");
            }

            if (o.SkillProposalsNonEmpty) skillsNonEmpty++;
            if (o.OccupationProposalsNonEmpty) occupationsNonEmpty++;
            if (o.PersonnummerFoundNow) pnrNow++;

            var skillTransition = CvImportReplayClassifier.SkillTransition(
                item.HasParseRow, item.StoredSkillsOffered, o.SkillProposalsNonEmpty);
            switch (skillTransition)
            {
                case CvImportReplaySkillTransition.NonEmptyToEmpty: skillsNonEmptyToEmpty++; break;
                case CvImportReplaySkillTransition.NoParseRow: skillsNoParseRow++; break;
                case null: break;
                default: throw new InvalidOperationException($"Unhandled skill transition: {skillTransition}");
            }

            occupationTransitions[(int)CvImportReplayClassifier.Transition(
                item.HasParseRow, item.OccupationsNonEmptyAtImport, o.OccupationProposalsNonEmpty)]++;
        }

        var totals = new CvImportReplayTotals(
            accounting.Cohort,
            accounting.PnrFlagged,
            accounting.DiscardedParse,
            accounting.OwnerMissing,
            accounting.OwnerDeleting,
            accounting.Eligible,
            processed,
            skippedNoKey,
            failedOpen,
            failedAnalysis,
            timedOut,
            pnrNow,
            new CvImportReplaySkillsSectionCounts(noUsableText, notFound, degraded, readUnresolved, readResolved),
            SkillProposalsEmpty: processed - skillsNonEmpty,
            SkillProposalsNonEmpty: skillsNonEmpty,
            OccupationProposalsEmpty: processed - occupationsNonEmpty,
            OccupationProposalsNonEmpty: occupationsNonEmpty,
            new CvImportReplaySkillTransitionCounts(skillsNonEmptyToEmpty, skillsNoParseRow),
            CvImportReplayTransitionCounts.From(occupationTransitions));

        if (totals.Eligible != processed + skippedNoKey + failedOpen + failedAnalysis + timedOut)
            throw new InvalidOperationException("The eligible files do not add up to their stages.");

        return totals;
    }
}

public sealed record CvImportReplaySkillsSectionCounts(
    int NoUsableText, int NotFound, int Degraded, int ReadUnresolved, int ReadResolved);

/// <summary>
/// The skills comparison carries these two counts and no other (security-auditor, 2026-12-14, ADR 0197
/// D6).
/// </summary>
public sealed record CvImportReplaySkillTransitionCounts(int NonEmptyToEmpty, int NoParseRow);

public sealed record CvImportReplayTransitionCounts(
    int EmptyToNonEmpty, int NonEmptyToEmpty, int StayedEmpty, int StayedNonEmpty, int NoParseRow)
{
    internal static CvImportReplayTransitionCounts From(int[] byTransition) => new(
        byTransition[(int)CvImportReplayTransition.EmptyToNonEmpty],
        byTransition[(int)CvImportReplayTransition.NonEmptyToEmpty],
        byTransition[(int)CvImportReplayTransition.StayedEmpty],
        byTransition[(int)CvImportReplayTransition.StayedNonEmpty],
        byTransition[(int)CvImportReplayTransition.NoParseRow]);
}
