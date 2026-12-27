using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

// Every value here is invented. The personnummer is the repo's synthetic one: it passes the date and
// Luhn gates and belongs to no one.
internal static class ReplayTestData
{
    public const string SyntheticPersonnummer = "811218-9876";

    public static StatedReleaseCommit Commit =>
        StatedReleaseCommit.TryParse("d93236624", out var commit)
            ? commit
            : throw new InvalidOperationException("The test commit must parse.");

    public static CvImportAnalysisResult Analysis(
        SectionConfidenceLevel? skillsLevel = SectionConfidenceLevel.Confident,
        int skillProposals = 0,
        bool proposalsFromReserve = false,
        int occupationCandidates = 0,
        bool segmented = true,
        string rawText = "Anna Andersson\nKompetenser\nC#",
        bool personnummerInText = false,
        CvExtractionStatus unread = CvExtractionStatus.NoTextLayer)
    {
        var sections = skillsLevel is { } level
            ? new List<SectionConfidence> { new(ParsedSectionKind.Skills, level, []) }
            : [];

        return new CvImportAnalysisResult(
            segmented
                ? new CvExtractionResult(rawText, CvExtractionStatus.Extracted, string.Empty, string.Empty)
                : new CvExtractionResult(string.Empty, unread, string.Empty, string.Empty),
            segmented,
            personnummerInText ? PersonnummerScanner.Scan(SyntheticPersonnummer) : [],
            ParsedResumeContent.Empty,
            ResumeLanguage.Sv,
            ParseConfidence.FromSections(sections),
            [.. Enumerable.Range(0, occupationCandidates).Select(i => new OccupationCandidate(
                $"group-{i}", $"Yrkesgrupp {i}", OccupationMatchKind.ExactOccupationName, $"Yrke {i}"))],
            [.. Enumerable.Range(0, skillProposals).Select(i => new ProposedSkill($"skill-{i}", $"Kompetens {i}"))],
            declaredSkillsProposed: skillProposals > 0 && !proposalsFromReserve,
            layout: CvLayoutMetrics.NotApplicable(1));
    }

    public static CvImportReplayWorkItem Item(
        JobSeekerId owner, bool hasParseRow = true, bool storedSkillsOffered = false, bool storedOccupationsOffered = false) =>
        new(ResumeFileId.New(), owner, "application/pdf", hasParseRow, storedSkillsOffered, storedOccupationsOffered);

    public static CvImportReplayFileOutcome Processed(
        CvImportReplaySkillsSection skills = CvImportReplaySkillsSection.ReadResolved,
        bool skillsNow = true,
        bool occupationsNow = true,
        bool personnummerNow = false) =>
        new(CvImportReplayFileStage.Processed, skills, skillsNow, occupationsNow, personnummerNow);

    public static CvImportReplayCohortAccounting Accounting(
        int eligible, int pnrFlagged = 0, int discarded = 0, int ownerMissing = 0, int ownerDeleting = 0) =>
        new(eligible + pnrFlagged + discarded + ownerMissing + ownerDeleting,
            pnrFlagged, discarded, ownerMissing, ownerDeleting, eligible);
}
