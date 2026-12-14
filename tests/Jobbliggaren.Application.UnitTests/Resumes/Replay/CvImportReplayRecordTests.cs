using System.Reflection;
using System.Text.Json;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

// What a run may carry out is this record and nothing else, so its members are pinned exactly. A new
// member fails here first, and it is a change security-auditor reviews (ADR 0197).
public class CvImportReplayRecordTests
{
    private static readonly CvImportReplayRun Run = new(
        Guid.CreateVersion7(), CvImportReplayPolicy.Cutoff.AddDays(1), CvImportReplayPolicy.Cutoff, ReplayTestData.Commit);

    private static readonly DateTimeOffset CompletedAt = Run.StartedAt.AddMinutes(3);

    [Fact]
    public void Record_HasExactlyTheseMembers()
    {
        Members(typeof(CvImportReplayRecord)).ShouldBe(
        [
            "CompletedAt:DateTimeOffset",
            "Cutoff:DateTimeOffset",
            "Failure:String",
            "Result:CvImportReplayResult",
            "RunId:Guid",
            "StartedAt:DateTimeOffset",
            "StatedReleaseCommit:String",
            "Totals:CvImportReplayTotals",
        ]);
    }

    [Fact]
    public void Totals_AreIntegersAndThreeGroupsOfIntegersAndNothingElse()
    {
        Members(typeof(CvImportReplayTotals)).ShouldBe(
        [
            "Cohort:Int32",
            "Eligible:Int32",
            "ExcludedDiscardedParse:Int32",
            "ExcludedOwnerDeleting:Int32",
            "ExcludedOwnerMissing:Int32",
            "ExcludedPnrFlagged:Int32",
            "FailedAnalysis:Int32",
            "FailedOpen:Int32",
            "FailedTimedOut:Int32",
            "OccupationProposalsEmpty:Int32",
            "OccupationProposalsNonEmpty:Int32",
            "OccupationTransitions:CvImportReplayTransitionCounts",
            "PersonnummerFoundNowCleanAtImport:Int32",
            "Processed:Int32",
            "SkillProposalsEmpty:Int32",
            "SkillProposalsNonEmpty:Int32",
            "SkillTransitions:CvImportReplaySkillTransitionCounts",
            "SkillsSection:CvImportReplaySkillsSectionCounts",
            "SkippedNoKey:Int32",
        ]);
        Members(typeof(CvImportReplaySkillsSectionCounts)).ShouldBe(
            ["Degraded:Int32", "NoUsableText:Int32", "NotFound:Int32", "ReadResolved:Int32", "ReadUnresolved:Int32"]);
        Members(typeof(CvImportReplayTransitionCounts)).ShouldBe(
        [
            "EmptyToNonEmpty:Int32", "NoParseRow:Int32", "NonEmptyToEmpty:Int32", "StayedEmpty:Int32",
            "StayedNonEmpty:Int32",
        ]);
        Members(typeof(CvImportReplaySkillTransitionCounts)).ShouldBe(["NoParseRow:Int32", "NonEmptyToEmpty:Int32"]);
    }

    // What is stored for skills reaches the totals through NonEmptyToEmpty and through no other member
    // (security-auditor's P1, 2026-12-14). The member pins above cannot see an existing member given a
    // new meaning; this does.
    [Fact]
    public void Totals_TheStoredSkillsSide_ReachesNonEmptyToEmptyAndNothingElse()
    {
        var owner = JobSeekerId.New();
        bool[] yesNo = [false, true];
        var shapes =
            (from hasParseRow in yesNo
             from skillsNow in yesNo
             from occupationsAtImport in yesNo
             from occupationsNow in yesNo
             select (hasParseRow, skillsNow, occupationsAtImport, occupationsNow)).ToList();

        CvImportReplayTotals TotalsWith(bool storedSkillsOffered) => CvImportReplayTotals.From(
            ReplayTestData.Accounting(shapes.Count),
            [.. shapes.Select(s => (
                ReplayTestData.Item(owner, s.hasParseRow, storedSkillsOffered && s.hasParseRow, s.occupationsAtImport),
                (CvImportReplayFileOutcome?)ReplayTestData.Processed(
                    s.skillsNow ? CvImportReplaySkillsSection.ReadResolved : CvImportReplaySkillsSection.NotFound,
                    s.skillsNow,
                    s.occupationsNow)))]);

        var offeredNowhere = TotalsWith(storedSkillsOffered: false);
        var offeredEverywhere = TotalsWith(storedSkillsOffered: true);

        offeredNowhere.SkillTransitions.NonEmptyToEmpty.ShouldBe(0);
        offeredEverywhere.ShouldBe(offeredNowhere with
        {
            SkillTransitions = offeredNowhere.SkillTransitions with
            {
                NonEmptyToEmpty = shapes.Count(s => s.hasParseRow && !s.skillsNow),
            },
        });
    }

    // The regression Klas's rule exists to catch, in each class a file without skill proposals can read
    // as: the count does not depend on what the section now reads.
    [Theory]
    [InlineData(CvImportReplaySkillsSection.NoUsableText)]
    [InlineData(CvImportReplaySkillsSection.NotFound)]
    [InlineData(CvImportReplaySkillsSection.Degraded)]
    [InlineData(CvImportReplaySkillsSection.ReadUnresolved)]
    public void Totals_AStoredOfferAndNoProposalNow_IsNonEmptyToEmpty_WhicheverSectionTheFileNowReads(
        CvImportReplaySkillsSection section)
    {
        var files = new (CvImportReplayWorkItem, CvImportReplayFileOutcome?)[]
        {
            (ReplayTestData.Item(JobSeekerId.New(), hasParseRow: true, storedSkillsOffered: true),
                ReplayTestData.Processed(section, skillsNow: false)),
        };

        CvImportReplayTotals.From(ReplayTestData.Accounting(1), files).SkillTransitions
            .ShouldBe(new CvImportReplaySkillTransitionCounts(NonEmptyToEmpty: 1, NoParseRow: 0));
    }

    // One count per class: a class without a count, or a count without a class, fails here.
    [Fact]
    public void EveryClassHasItsCount()
    {
        Enum.GetNames<CvImportReplaySkillsSection>().Order(StringComparer.Ordinal)
            .ShouldBe(Names(typeof(CvImportReplaySkillsSectionCounts)));
        Enum.GetNames<CvImportReplayTransition>().Order(StringComparer.Ordinal)
            .ShouldBe(Names(typeof(CvImportReplayTransitionCounts)));
        Enum.GetNames<CvImportReplaySkillTransition>().Order(StringComparer.Ordinal)
            .ShouldBe(Names(typeof(CvImportReplaySkillTransitionCounts)));
        Enum.GetNames<CvImportReplayFileStage>().ShouldBe(["Processed", "FailedOpen", "FailedAnalysis", "TimedOut"]);
        Enum.GetNames<CvImportReplayResult>().ShouldBe(["Completed", "BelowFloor", "Failed"]);
    }

    [Fact]
    public void OnlyACompletedRunCarriesTotals()
    {
        var totals = CvImportReplayTotals.From(ReplayTestData.Accounting(0), []);

        CvImportReplayRecord.Completed(Run, CompletedAt, totals).Totals.ShouldBe(totals);
        CvImportReplayRecord.BelowFloor(Run, CompletedAt).Totals.ShouldBeNull();
        CvImportReplayRecord.Failed(Run, CompletedAt, typeof(TimeoutException)).Totals.ShouldBeNull();
        CvImportReplayRecord.Refused(CompletedAt, typeof(FormatException)).Totals.ShouldBeNull();

        typeof(CvImportReplayRecord).GetConstructors(BindingFlags.Public | BindingFlags.Instance).ShouldBeEmpty();
    }

    [Fact]
    public void AFailedRun_NamesTheExceptionTypeAndCarriesNothingElseOfIt()
    {
        var failed = CvImportReplayRecord.Failed(Run, CompletedAt, typeof(InvalidDataException));

        failed.Result.ShouldBe(CvImportReplayResult.Failed);
        failed.Failure.ShouldBe("System.IO.InvalidDataException");
        failed.StatedReleaseCommit.ShouldBe(ReplayTestData.Commit.Value);
    }

    [Fact]
    public void ARefusedRun_HasNoCommitAndTheSeriesCutoff()
    {
        var refused = CvImportReplayRecord.Refused(CompletedAt, typeof(FormatException));

        refused.Result.ShouldBe(CvImportReplayResult.Failed);
        refused.Failure.ShouldBe("System.FormatException");
        refused.StatedReleaseCommit.ShouldBeNull();
        refused.Cutoff.ShouldBe(CvImportReplayPolicy.Cutoff);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): the runner builds the totals only after its own count
    // check, with one entry per eligible file. Asserts only that totals that do not add up are refused.
    [Fact]
    public void Totals_ThatDoNotAddUp_AreRefused()
    {
        var owner = JobSeekerId.New();
        var files = new (CvImportReplayWorkItem, CvImportReplayFileOutcome?)[]
        {
            (ReplayTestData.Item(owner), ReplayTestData.Processed()),
        };

        Should.Throw<InvalidOperationException>(
            () => CvImportReplayTotals.From(ReplayTestData.Accounting(eligible: 2), files));
    }

    [Fact]
    public void TheRunLine_IsOneLineOfJsonWithTheResultByName()
    {
        var owner = JobSeekerId.New();
        var files = Enumerable.Range(0, 10)
            .Select(_ => (ReplayTestData.Item(owner), (CvImportReplayFileOutcome?)ReplayTestData.Processed()))
            .ToList();
        var record = CvImportReplayRecord.Completed(
            Run, CompletedAt, CvImportReplayTotals.From(ReplayTestData.Accounting(10), files));

        var line = CvImportReplayLine.Format(record);

        line.ShouldStartWith(CvImportReplayLine.Prefix);
        line.ShouldNotContain("\n");
        line.ShouldNotContain("\r");
        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        var root = json.RootElement;
        root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ShouldBe(
            ["completedAt", "cutoff", "failure", "result", "runId", "startedAt", "statedReleaseCommit", "totals"]);
        root.GetProperty("result").GetString().ShouldBe("Completed");
        root.GetProperty("failure").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("statedReleaseCommit").GetString().ShouldBe("d93236624");
        root.GetProperty("totals").GetProperty("processed").GetInt32().ShouldBe(10);
        Keys(root.GetProperty("totals").GetProperty("skillTransitions")).ShouldBe(["noParseRow", "nonEmptyToEmpty"]);
        Keys(root.GetProperty("totals").GetProperty("occupationTransitions")).ShouldBe(
            ["emptyToNonEmpty", "noParseRow", "nonEmptyToEmpty", "stayedEmpty", "stayedNonEmpty"]);
        root.GetProperty("totals").GetProperty("skillsSection").GetProperty("readResolved").GetInt32().ShouldBe(10);
    }

    [Fact]
    public void TheRunLine_OfARunWithoutTotals_SaysSo()
    {
        var line = CvImportReplayLine.Format(CvImportReplayRecord.BelowFloor(Run, CompletedAt));

        using var json = JsonDocument.Parse(line[CvImportReplayLine.Prefix.Length..]);
        json.RootElement.GetProperty("result").GetString().ShouldBe("BelowFloor");
        json.RootElement.GetProperty("totals").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    // The two types that hold CV text or ids never print them, whoever interpolates them into a message.
    [Fact]
    public void TheTypesThatHoldTextOrIds_PrintNeither()
    {
        const string sentinel = "SENTINEL-CV-TEXT-7731";
        var analysis = ReplayTestData.Analysis(rawText: sentinel);
        var item = ReplayTestData.Item(JobSeekerId.New());

        analysis.ToString().ShouldBe(nameof(CvImportAnalysisResult));
        $"{analysis}".ShouldNotContain(sentinel);
        item.ToString().ShouldBe(nameof(CvImportReplayWorkItem));
        $"{item}".ShouldNotContain(item.FileId.Value.ToString());
        $"{item}".ShouldNotContain(item.OwnerId.Value.ToString());
    }

    private static List<string> Keys(JsonElement element) =>
        [.. element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static List<string> Members(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .Select(p => $"{p.Name}:{(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType).Name}")
            .Order(StringComparer.Ordinal)];

    private static List<string> Names(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name != "EqualityContract")
            .Select(p => p.Name)
            .Order(StringComparer.Ordinal)];
}
