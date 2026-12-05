using System.Text.Json;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

public class CvImportReplayRunnerTests
{
    private const string Sentinel = "SENTINEL-CV-TEXT-7731";

    private static readonly DateTimeOffset AfterCutoff = CvImportReplayPolicy.Cutoff.AddDays(1);

    private readonly List<string> _journal = [];

    [Fact]
    public async Task Run_Completed_ChecksTheInstrumentThenWritesTheStartRowThenReadsAndEndsWithTheEndRow()
    {
        var ownerA = JobSeekerId.New();
        var ownerB = JobSeekerId.New();
        var items = Items(ownerA, 6).Concat(Items(ownerB, 6)).ToList();
        var auditTrail = new FakeAuditTrail(_journal);

        var record = await Runner(items).RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        _journal.ShouldBe(["preflight", "started", "cohort", "owner:6", "owner:6", "completed"]);
        auditTrail.Started.ShouldHaveSingleItem().AggregateId.ShouldBe(record.RunId);
        auditTrail.Completed.ShouldHaveSingleItem().Record.ShouldBe(record);
    }

    // security-auditor's bound for the pre-flight: a run that only read reference data and failed needs
    // no audit row, and it must not have reached a table with personal data or keys.
    [Fact]
    public async Task Run_TheInstrumentIsNotReady_ReadsNoCohortAndWritesNoAuditRow()
    {
        var auditTrail = new FakeAuditTrail(_journal);
        var runner = Runner(Items(JobSeekerId.New(), 12), preflightFailure: new InvalidOperationException(Sentinel));

        var record = await runner.RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.InvalidOperationException");
        record.Totals.ShouldBeNull();
        _journal.ShouldBe(["preflight"]);
        auditTrail.Started.ShouldBeEmpty();
        auditTrail.Completed.ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_TheStartRowCannotBeWritten_ReadsNothing()
    {
        var auditTrail = new FakeAuditTrail(_journal) { StartFailure = new TimeoutException(Sentinel) };

        var record = await Runner(Items(JobSeekerId.New(), 12))
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.TimeoutException");
        _journal.ShouldBe(["preflight", "started"]);
        auditTrail.Completed.ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_TheCutoffLiesAfterTheRunsStart_ReadsAndWritesNothing()
    {
        var auditTrail = new FakeAuditTrail(_journal);
        var runner = Runner(Items(JobSeekerId.New(), 12), now: CvImportReplayPolicy.Cutoff.AddSeconds(-1));

        var record = await runner.RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Totals.ShouldBeNull();
        _journal.ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_FewerEligibleFilesThanTheFloor_OpensNoFileAndReportsNoTotal()
    {
        var auditTrail = new FakeAuditTrail(_journal);
        var items = Items(JobSeekerId.New(), CvImportReplayPolicy.Floor - 1);

        var record = await Runner(items, accounting: ReplayTestData.Accounting(items.Count, pnrFlagged: 40))
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.BelowFloor);
        record.Totals.ShouldBeNull();
        record.Failure.ShouldBeNull();
        _journal.ShouldBe(["preflight", "started", "cohort", "completed"]);
        auditTrail.Completed.ShouldHaveSingleItem().Record.Totals.ShouldBeNull();
    }

    [Fact]
    public async Task Run_FewerFilesThanTheFloorReachAnOutcome_ReportsNoTotal()
    {
        var auditTrail = new FakeAuditTrail(_journal);
        var items = Items(JobSeekerId.New(), CvImportReplayPolicy.Floor + 2);
        var outcomes = items
            .Select((_, i) => i < CvImportReplayPolicy.Floor - 1
                ? ReplayTestData.Processed()
                : CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedOpen))
            .ToList();

        var record = await Runner(items, answer: (_, _) => new CvImportReplayOwnerResult(true, outcomes))
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.BelowFloor);
        record.Totals.ShouldBeNull();
        auditTrail.Completed.ShouldHaveSingleItem().Record.Totals.ShouldBeNull();
    }

    [Fact]
    public async Task Run_Completed_CountsEveryClassAndEveryTransition()
    {
        var owner = JobSeekerId.New();
        var keyless = JobSeekerId.New();
        var files = new (CvImportReplayWorkItem Item, CvImportReplayFileOutcome Outcome)[]
        {
            // Empty at import, read and resolved now: the fix this instrument exists to see.
            (ReplayTestData.Item(owner, skillsAtImport: false, occupationsAtImport: false),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, skillsNow: true, occupationsNow: true)),
            (ReplayTestData.Item(owner, skillsAtImport: false, occupationsAtImport: true),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, skillsNow: true, occupationsNow: true)),
            // Non-empty at import, empty now: the regression.
            (ReplayTestData.Item(owner, skillsAtImport: true, occupationsAtImport: true),
                ReplayTestData.Processed(CvImportReplaySkillsSection.NotFound, skillsNow: false, occupationsNow: false)),
            (ReplayTestData.Item(owner, skillsAtImport: true, occupationsAtImport: true),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, skillsNow: true, occupationsNow: true)),
            (ReplayTestData.Item(owner, skillsAtImport: true, occupationsAtImport: false),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, skillsNow: true, occupationsNow: false)),
            (ReplayTestData.Item(owner), ReplayTestData.Processed(CvImportReplaySkillsSection.NotFound, false, false)),
            (ReplayTestData.Item(owner), ReplayTestData.Processed(CvImportReplaySkillsSection.Degraded, false, true)),
            (ReplayTestData.Item(owner), ReplayTestData.Processed(CvImportReplaySkillsSection.Degraded, false, false)),
            (ReplayTestData.Item(owner), ReplayTestData.Processed(CvImportReplaySkillsSection.ReadUnresolved, false, false)),
            (ReplayTestData.Item(owner), ReplayTestData.Processed(CvImportReplaySkillsSection.NoUsableText, false, false)),
            // Found now in a file stored as clean: the actor is a later release's extractor
            // (CvImportReplayClassifierTests.Classify_APersonnummerInTheText_IsCountedAsFoundNow).
            (ReplayTestData.Item(owner, hasParseRow: false),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, true, true, personnummerNow: true)),
            (ReplayTestData.Item(owner, hasParseRow: false),
                ReplayTestData.Processed(CvImportReplaySkillsSection.ReadResolved, true, false)),
            (ReplayTestData.Item(owner), CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedOpen)),
            (ReplayTestData.Item(owner), CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedAnalysis)),
            (ReplayTestData.Item(owner), CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.FailedAnalysis)),
            (ReplayTestData.Item(owner), CvImportReplayFileOutcome.NotProcessed(CvImportReplayFileStage.TimedOut)),
        };
        var items = files.Select(f => f.Item).Concat(Items(keyless, 3)).ToList();
        var accounting = ReplayTestData.Accounting(items.Count, pnrFlagged: 4, discarded: 3, ownerMissing: 2, ownerDeleting: 1);

        var record = await Runner(
                items,
                accounting,
                answer: (o, _) => o == keyless
                    ? new CvImportReplayOwnerResult(false, [])
                    : new CvImportReplayOwnerResult(true, [.. files.Select(f => f.Outcome)]))
            .RunAsync(ReplayTestData.Commit, new FakeAuditTrail(_journal), CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals.ShouldBe(new CvImportReplayTotals(
            Cohort: 29,
            ExcludedPnrFlagged: 4,
            ExcludedDiscardedParse: 3,
            ExcludedOwnerMissing: 2,
            ExcludedOwnerDeleting: 1,
            Eligible: 19,
            Processed: 12,
            SkippedNoKey: 3,
            FailedOpen: 1,
            FailedAnalysis: 2,
            FailedTimedOut: 1,
            PersonnummerFoundNowCleanAtImport: 1,
            SkillsSection: new CvImportReplaySkillsSectionCounts(
                NoUsableText: 1, NotFound: 2, Degraded: 2, ReadUnresolved: 1, ReadResolved: 6),
            SkillProposalsEmpty: 6,
            SkillProposalsNonEmpty: 6,
            OccupationProposalsEmpty: 7,
            OccupationProposalsNonEmpty: 5,
            SkillTransitions: new CvImportReplayTransitionCounts(
                EmptyToNonEmpty: 2, NonEmptyToEmpty: 1, StayedEmpty: 5, StayedNonEmpty: 2, NoParseRow: 2),
            OccupationTransitions: new CvImportReplayTransitionCounts(
                EmptyToNonEmpty: 2, NonEmptyToEmpty: 1, StayedEmpty: 5, StayedNonEmpty: 2, NoParseRow: 2)));
    }

    [Fact]
    public async Task Run_OneOwnersFilesAreNeverSplitOverTwoCalls()
    {
        var ownerA = JobSeekerId.New();
        var ownerB = JobSeekerId.New();
        var items = Items(ownerA, 4).Concat(Items(ownerB, 5)).Concat(Items(ownerA, 3)).ToList();
        var owners = new List<JobSeekerId>();

        await Runner(items, answer: (o, ownerItems) =>
            {
                owners.Add(o);
                return new CvImportReplayOwnerResult(true, [.. ownerItems.Select(_ => ReplayTestData.Processed())]);
            })
            .RunAsync(ReplayTestData.Commit, new FakeAuditTrail(_journal), CancellationToken.None);

        owners.ShouldBe([ownerA, ownerB]);
        _journal.ShouldBe(["preflight", "started", "cohort", "owner:7", "owner:5", "completed"]);
    }

    [Fact]
    public async Task Run_AFailureThatQuotesAFile_LeavesAsItsTypeNameAndNothingElse()
    {
        var auditTrail = new FakeAuditTrail(_journal);
        var failure = new QuotingException(Sentinel, new FormatException(Sentinel));
        failure.Data[Sentinel] = Sentinel;

        var record = await Runner(Items(JobSeekerId.New(), 12), answer: (_, _) => throw failure)
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe(typeof(QuotingException).FullName);
        record.Totals.ShouldBeNull();
        CvImportReplayLine.Format(record).ShouldNotContain(Sentinel);

        // The auditor stores the event as JSON of its public properties.
        var completed = auditTrail.Completed.ShouldHaveSingleItem();
        JsonSerializer.Serialize(completed, completed.GetType()).ShouldNotContain(Sentinel);
        completed.Record.Failure.ShouldBe(typeof(QuotingException).FullName);
    }

    [Fact]
    public async Task Run_TheEndRowCannotBeWritten_ReportsNoTotal()
    {
        var auditTrail = new FakeAuditTrail(_journal) { EndFailure = new TimeoutException(Sentinel) };

        var record = await Runner(Items(JobSeekerId.New(), 12))
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.TimeoutException");
        record.Totals.ShouldBeNull();
    }

    // The actor is a database that does not answer the end row's write.
    [Fact]
    public async Task Run_TheEndRowWriteDoesNotReturn_FailsWhenItsOwnLimitIsUp()
    {
        var auditTrail = new FakeAuditTrail(_journal) { EndRowNeverReturns = true };

        var record = await Runner(Items(JobSeekerId.New(), 12))
            .RunAsync(ReplayTestData.Commit, auditTrail, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(30), CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Totals.ShouldBeNull();
    }

    [Fact]
    public async Task Run_StoppedBetweenTwoOwners_StillWritesTheEndRowUnderItsOwnLimit()
    {
        using var stop = new CancellationTokenSource();
        var auditTrail = new FakeAuditTrail(_journal);
        var items = Items(JobSeekerId.New(), 6).Concat(Items(JobSeekerId.New(), 6)).ToList();

        var record = await Runner(items, answer: (_, ownerItems) =>
            {
                stop.Cancel();
                return new CvImportReplayOwnerResult(true, [.. ownerItems.Select(_ => ReplayTestData.Processed())]);
            })
            .RunAsync(ReplayTestData.Commit, auditTrail, stop.Token);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.OperationCanceledException");
        record.Totals.ShouldBeNull();
        _journal.ShouldBe(["preflight", "started", "cohort", "owner:6", "completed"]);
        auditTrail.EndRowTokenWasCancelled.ShouldBe(false);
        auditTrail.EndRowTokenCanBeCancelled.ShouldBe(true);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): CvImportReplayCohort counts every row under exactly
    // one class and takes the eligible count from the work list's own length. Asserts only that a run
    // stops if the accounting ever does not add up.
    [Theory]
    // The exclusions and the eligible files do not add up to the cohort.
    [InlineData(20, 12)]
    // The eligible count is not the number of files in the work list.
    [InlineData(15, 11)]
    public async Task Run_TheCohortDoesNotAddUp_FailsBeforeAnyFileIsOpened(int cohort, int eligible)
    {
        var items = Items(JobSeekerId.New(), 12);

        var record = await Runner(items, accounting: new CvImportReplayCohortAccounting(cohort, 1, 1, 1, 1, eligible))
            .RunAsync(ReplayTestData.Commit, new FakeAuditTrail(_journal), CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.InvalidOperationException");
        _journal.ShouldBe(["preflight", "started", "cohort", "completed"]);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): CvImportOwnerReplayer answers with one outcome per
    // file, or with no key and no outcome at all. Asserts only that a run stops on any other answer.
    [Fact]
    public async Task Run_AnOwnersOutcomesDoNotMatchTheOwnersFiles_Fails()
    {
        var record = await Runner(
                Items(JobSeekerId.New(), 12),
                answer: (_, _) => new CvImportReplayOwnerResult(true, [ReplayTestData.Processed()]))
            .RunAsync(ReplayTestData.Commit, new FakeAuditTrail(_journal), CancellationToken.None);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Totals.ShouldBeNull();
    }

    private static List<CvImportReplayWorkItem> Items(JobSeekerId owner, int count) =>
        [.. Enumerable.Range(0, count).Select(_ => ReplayTestData.Item(owner))];

    private CvImportReplayRunner Runner(
        List<CvImportReplayWorkItem> items,
        CvImportReplayCohortAccounting? accounting = null,
        Func<JobSeekerId, IReadOnlyList<CvImportReplayWorkItem>, CvImportReplayOwnerResult>? answer = null,
        Exception? preflightFailure = null,
        DateTimeOffset? now = null) =>
        new(
            new FakePreflight(_journal, preflightFailure),
            new FakeCohort(_journal, new CvImportReplayCohortSnapshot(
                accounting ?? ReplayTestData.Accounting(items.Count), items)),
            new FakeReplayer(_journal, answer ?? ((_, ownerItems) =>
                new CvImportReplayOwnerResult(true, [.. ownerItems.Select(_ => ReplayTestData.Processed())]))),
            new FakeDateTimeProvider(now ?? AfterCutoff));

    private sealed class QuotingException(string message, Exception inner) : Exception(message, inner);

    private sealed class FakePreflight(List<string> journal, Exception? failure) : ICvImportReplayPreflight
    {
        public Task EnsureReadyAsync(CancellationToken cancellationToken)
        {
            journal.Add("preflight");
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
    }

    private sealed class FakeCohort(List<string> journal, CvImportReplayCohortSnapshot snapshot) : ICvImportReplayCohort
    {
        public Task<CvImportReplayCohortSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            journal.Add("cohort");
            return Task.FromResult(snapshot);
        }
    }

    private sealed class FakeReplayer(
        List<string> journal,
        Func<JobSeekerId, IReadOnlyList<CvImportReplayWorkItem>, CvImportReplayOwnerResult> answer)
        : ICvImportReplayOwnerReplayer
    {
        public Task<CvImportReplayOwnerResult> ReplayOwnerAsync(
            JobSeekerId owner, IReadOnlyList<CvImportReplayWorkItem> items, CancellationToken cancellationToken)
        {
            journal.Add($"owner:{items.Count}");
            return Task.FromResult(answer(owner, items));
        }
    }

    private sealed class FakeAuditTrail(List<string> journal) : ICvImportReplayAuditTrail
    {
        public List<CvImportReplayStarted> Started { get; } = [];

        public List<CvImportReplayCompleted> Completed { get; } = [];

        public Exception? StartFailure { get; init; }

        public Exception? EndFailure { get; init; }

        public bool EndRowNeverReturns { get; init; }

        public bool? EndRowTokenWasCancelled { get; private set; }

        public bool? EndRowTokenCanBeCancelled { get; private set; }

        public Task RecordStartedAsync(CvImportReplayStarted started, CancellationToken cancellationToken)
        {
            journal.Add("started");
            if (StartFailure is not null)
                return Task.FromException(StartFailure);

            Started.Add(started);
            return Task.CompletedTask;
        }

        public Task RecordCompletedAsync(CvImportReplayCompleted completed, CancellationToken cancellationToken)
        {
            journal.Add("completed");
            EndRowTokenWasCancelled = cancellationToken.IsCancellationRequested;
            EndRowTokenCanBeCancelled = cancellationToken.CanBeCanceled;
            if (EndFailure is not null)
                return Task.FromException(EndFailure);
            if (EndRowNeverReturns)
                return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

            Completed.Add(completed);
            return Task.CompletedTask;
        }
    }
}
