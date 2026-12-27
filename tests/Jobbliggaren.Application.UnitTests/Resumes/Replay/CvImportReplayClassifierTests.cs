using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

public class CvImportReplayClassifierTests
{
    [Theory]
    [InlineData(SectionConfidenceLevel.NotFound, 0, CvImportReplaySkillsSection.NotFound)]
    [InlineData(SectionConfidenceLevel.Degraded, 0, CvImportReplaySkillsSection.Degraded)]
    [InlineData(SectionConfidenceLevel.Confident, 0, CvImportReplaySkillsSection.ReadUnresolved)]
    [InlineData(SectionConfidenceLevel.Confident, 3, CvImportReplaySkillsSection.ReadResolved)]
    public void Classify_ExtractedText_ReadsTheSkillsSectionFromItsLevelAndItsProposals(
        SectionConfidenceLevel level, int skillProposals, CvImportReplaySkillsSection expected)
    {
        var outcome = CvImportReplayClassifier.Classify(
            ReplayTestData.Analysis(skillsLevel: level, skillProposals: skillProposals));

        outcome.Stage.ShouldBe(CvImportReplayFileStage.Processed);
        outcome.SkillsSection.ShouldBe(expected);
        outcome.SkillProposalsNonEmpty.ShouldBe(skillProposals > 0);
    }

    // The reserve's proposals (ADR 0210) count as what the import proposes, and never as what the declared
    // section resolved.
    [Theory]
    [InlineData(SectionConfidenceLevel.NotFound, CvImportReplaySkillsSection.NotFound)]
    [InlineData(SectionConfidenceLevel.Degraded, CvImportReplaySkillsSection.Degraded)]
    [InlineData(SectionConfidenceLevel.Confident, CvImportReplaySkillsSection.ReadUnresolved)]
    public void Classify_ProposalsFromTheReserve_DoNotMakeTheSectionResolved(
        SectionConfidenceLevel level, CvImportReplaySkillsSection expected)
    {
        var outcome = CvImportReplayClassifier.Classify(
            ReplayTestData.Analysis(skillsLevel: level, skillProposals: 3, proposalsFromReserve: true));

        outcome.SkillsSection.ShouldBe(expected);
        outcome.SkillProposalsNonEmpty.ShouldBeTrue();
    }

    [Fact]
    public void Classify_NoSkillsVerdictAtAll_IsNotFound()
    {
        var outcome = CvImportReplayClassifier.Classify(ReplayTestData.Analysis(skillsLevel: null));

        outcome.SkillsSection.ShouldBe(CvImportReplaySkillsSection.NotFound);
    }

    [Fact]
    public void Classify_AnAnalysisTheChainDidNotSegment_IsNoUsableText()
    {
        var outcome = CvImportReplayClassifier.Classify(ReplayTestData.Analysis(skillsLevel: null, segmented: false));

        outcome.Stage.ShouldBe(CvImportReplayFileStage.Processed);
        outcome.SkillsSection.ShouldBe(CvImportReplaySkillsSection.NoUsableText);
        outcome.SkillProposalsNonEmpty.ShouldBeFalse();
        outcome.OccupationProposalsNonEmpty.ShouldBeFalse();
    }

    // #2556: the import stores nothing of these, so counting them as files without usable text would read as a section
    // this release lost.
    [Theory]
    [InlineData(CvExtractionStatus.TimedOut, CvImportReplayFileStage.TimedOut)]
    [InlineData(CvExtractionStatus.ReaderStopped, CvImportReplayFileStage.FailedAnalysis)]
    [InlineData(CvExtractionStatus.TooManyPages, CvImportReplayFileStage.FailedAnalysis)]
    [InlineData(CvExtractionStatus.TooDemanding, CvImportReplayFileStage.FailedAnalysis)]
    public void Classify_AFileTheImportRefuses_IsNotProcessed(CvExtractionStatus status, CvImportReplayFileStage expected)
    {
        var outcome = CvImportReplayClassifier.Classify(
            ReplayTestData.Analysis(skillsLevel: null, segmented: false, unread: status));

        outcome.ShouldBe(CvImportReplayFileOutcome.NotProcessed(expected));
    }

    [Fact]
    public void Classify_ATextLongerThanACvMayBe_IsNotProcessed()
    {
        var refused = CvImportAnalysisResult.Refused(
            new CvExtractionResult("Anna", CvExtractionStatus.Extracted, string.Empty, string.Empty),
            [],
            CvLayoutMetrics.NotApplicable(1),
            DomainError.Validation("Resume.TooLong", "CV:t är för långt."));

        CvImportReplayClassifier.Classify(refused)
            .ShouldBe(CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedAnalysis));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    public void Classify_OccupationCandidates_AreEmptyOrNot(int candidates, bool expected)
    {
        var outcome = CvImportReplayClassifier.Classify(ReplayTestData.Analysis(occupationCandidates: candidates));

        outcome.OccupationProposalsNonEmpty.ShouldBe(expected);
    }

    // The actor is a later release's extractor: within one release the import and the replay read the
    // same text, so a file stored as clean cannot be flagged by the replay of the same release.
    [Fact]
    public void Classify_APersonnummerInTheText_IsCountedAsFoundNow()
    {
        CvImportReplayClassifier.Classify(ReplayTestData.Analysis(personnummerInText: true))
            .PersonnummerFoundNow.ShouldBeTrue();
        CvImportReplayClassifier.Classify(ReplayTestData.Analysis(personnummerInText: false))
            .PersonnummerFoundNow.ShouldBeFalse();
    }

    // A comparison names two classes and leaves every other file unclassified: the stored side reaches
    // the totals through NonEmptyToEmpty only (security-auditor, 2026-12-14, ADR 0197 D6).
    [Theory]
    [InlineData(true, true, false, CvImportReplayTransition.NonEmptyToEmpty)]
    [InlineData(true, true, true, null)]
    [InlineData(true, false, true, null)]
    [InlineData(true, false, false, null)]
    [InlineData(false, false, true, CvImportReplayTransition.NoParseRow)]
    [InlineData(false, false, false, CvImportReplayTransition.NoParseRow)]
    public void Transition_NamesALostOfferAndAMissingParseRow_AndNothingElse(
        bool hasParseRow, bool storedOffered, bool offeredNow, CvImportReplayTransition? expected)
    {
        CvImportReplayClassifier.Transition(hasParseRow, storedOffered, offeredNow).ShouldBe(expected);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): no caller passes Processed. Asserts only that the
    // factory refuses it.
    [Fact]
    public void NotProcessed_RefusesTheProcessedStage()
    {
        Should.Throw<ArgumentException>(
            () => CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.Processed));
    }
}
