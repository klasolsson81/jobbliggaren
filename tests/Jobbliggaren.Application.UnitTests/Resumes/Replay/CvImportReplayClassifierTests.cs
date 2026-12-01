using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Replay;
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

    [Fact]
    public void Classify_NoSkillsVerdictAtAll_IsNotFound()
    {
        var outcome = CvImportReplayClassifier.Classify(ReplayTestData.Analysis(skillsLevel: null));

        outcome.SkillsSection.ShouldBe(CvImportReplaySkillsSection.NotFound);
    }

    [Theory]
    [InlineData(CvExtractionStatus.NoTextLayer, "")]
    [InlineData(CvExtractionStatus.Empty, "")]
    [InlineData(CvExtractionStatus.Extracted, "   \n ")]
    public void Classify_NoUsableText_IsItsOwnClass(CvExtractionStatus status, string rawText)
    {
        var outcome = CvImportReplayClassifier.Classify(
            ReplayTestData.Analysis(skillsLevel: null, status: status, rawText: rawText));

        outcome.Stage.ShouldBe(CvImportReplayFileStage.Processed);
        outcome.SkillsSection.ShouldBe(CvImportReplaySkillsSection.NoUsableText);
        outcome.SkillProposalsNonEmpty.ShouldBeFalse();
        outcome.OccupationProposalsNonEmpty.ShouldBeFalse();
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

    [Theory]
    [InlineData(true, false, true, CvImportReplayTransition.EmptyToNonEmpty)]
    [InlineData(true, true, false, CvImportReplayTransition.NonEmptyToEmpty)]
    [InlineData(true, false, false, CvImportReplayTransition.StayedEmpty)]
    [InlineData(true, true, true, CvImportReplayTransition.StayedNonEmpty)]
    [InlineData(false, false, true, CvImportReplayTransition.NoParseRow)]
    [InlineData(false, true, false, CvImportReplayTransition.NoParseRow)]
    public void Transition_ComparesNowWithWhatTheImportStored(
        bool hasParseRow, bool atImport, bool now, CvImportReplayTransition expected)
    {
        CvImportReplayClassifier.Transition(hasParseRow, atImport, now).ShouldBe(expected);
    }

    [Fact]
    public void NotProcessed_RefusesTheProcessedStage()
    {
        Should.Throw<ArgumentException>(
            () => CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.Processed));
    }
}
