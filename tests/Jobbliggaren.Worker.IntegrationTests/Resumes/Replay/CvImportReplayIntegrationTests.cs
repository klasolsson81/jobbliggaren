using System.Security.Cryptography;
using System.Text.Json;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.Resumes.Replay;
using Jobbliggaren.Application.Resumes.Replay.Abstractions;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Jobbliggaren.Infrastructure.Security;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Resumes.Replay;

/// <summary>
/// The counts-only replay of the CV import (#2365, ADR 0197) against real Postgres, with the container
/// the Migrate mode composes and originals written by the real import (see <see cref="CvImportReplayLab"/>).
/// What the unit tests cannot show is here: the SQL's cohort and exclusions, one scope and one key per
/// owner, the unchanged owner-bound opener, the read-only session, and the two audit rows.
/// </summary>
[Collection(CvImportReplayFixtureGroup.Name)]
[Trait("Category", "SmokeTest")]
public sealed class CvImportReplayIntegrationTests(WorkerTestFixture fixture) : IAsyncDisposable
{
    private readonly CvImportReplayLab _lab = new(fixture);
    private readonly OpenJournal _journal = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _lab.DisposeAsync();

    [Fact]
    public async Task Run_ReportsEachFilesClassAndComparesItWithWhatTheImportStored()
    {
        await _lab.ResetAsync(Ct);
        var first = await _lab.SeedOwnerAsync(Ct);
        var second = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < 6; i++)
            await _lab.ImportAsync(first, CvImportReplayLab.CvWithSkills, Ct);
        // No skills section, so the reserve (ADR 0210) gives these their proposals.
        for (var i = 0; i < 3; i++)
            await _lab.ImportAsync(second, CvImportReplayLab.CvWithoutSkills, Ct);
        await _lab.ImportAsync(second, CvImportReplayLab.CvWithOnlyANeverProposedSkill, Ct);
        // Read and unresolved like the one above, with a proposal from the reserve.
        await _lab.ImportAsync(second, CvImportReplayLab.CvWithOnlyANeverProposedSkillAndOneInItsDegree, Ct);
        await _lab.ImportAsync(second, CvImportReplayLab.CvWithSkills, Ct);
        // Uploaded after the cutoff, so outside the series' cohort.
        await _lab.ImportAsync(second, CvImportReplayLab.CvWithSkills, Ct, uploadedAt: CvImportReplayPolicy.Cutoff.AddHours(1));

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Failure.ShouldBeNull();
        // The same release imported and replays, so no transition moves: what a file proposed, it proposes.
        record.Totals.ShouldBe(new CvImportReplayTotals(
            Cohort: 12,
            ExcludedPnrFlagged: 0,
            ExcludedDiscardedParse: 0,
            ExcludedOwnerMissing: 0,
            ExcludedOwnerDeleting: 0,
            Eligible: 12,
            Processed: 12,
            SkippedNoKey: 0,
            FailedOpen: 0,
            FailedAnalysis: 0,
            FailedTimedOut: 0,
            PersonnummerFoundNowCleanAtImport: 0,
            SkillsSection: new CvImportReplaySkillsSectionCounts(
                NoUsableText: 0, NotFound: 3, Degraded: 0, ReadUnresolved: 2, ReadResolved: 7),
            SkillProposalsEmpty: 1,
            SkillProposalsNonEmpty: 11,
            OccupationProposalsEmpty: 0,
            OccupationProposalsNonEmpty: 12,
            SkillTransitions: new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 0),
            OccupationTransitions: new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 0)));
        _journal.Opens.Count.ShouldBe(12);
        // The replay's own buffer of each decrypted file is zeroed once the file is done.
        _journal.Plaintexts.Count.ShouldBe(12);
        _journal.Plaintexts.ShouldAllBe(buffer => buffer.Length > 0 && buffer.All(b => b == 0));
    }

    [Fact]
    public async Task Run_ReplaysEachOwnerInAScopeOfItsOwnThatHoldsThatOwnersKeyAndNoOther()
    {
        await _lab.ResetAsync(Ct);
        var first = await _lab.SeedOwnerAsync(Ct);
        var second = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < 6; i++)
        {
            await _lab.ImportAsync(first, CvImportReplayLab.CvWithSkills, Ct);
            await _lab.ImportAsync(second, CvImportReplayLab.CvWithSkills, Ct);
        }

        _journal.Owners.AddRange([first.Id, second.Id]);
        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        var byOwner = _journal.Opens.GroupBy(open => open.Owner).ToList();
        byOwner.Count.ShouldBe(2);
        byOwner.ShouldAllBe(group => group.Count() == 6);
        // One cache per owner, and never the same one for both.
        byOwner.ShouldAllBe(group => group.Select(open => open.Cache).Distinct().Count() == 1);
        byOwner.Select(group => group.First().Cache).Distinct().Count().ShouldBe(2);
        // At every open the scope's cache held this owner's key, no other owner's, and every other
        // owner's cache had already been disposed with its key zeroed.
        _journal.Opens.ShouldAllBe(open => open.HeldOwnKey && !open.HeldAnotherOwnersKey && open.OtherCachesZeroed);
        // One owner's files are consecutive: the run changes owner once and never returns to one.
        var order = _journal.Opens.Select(open => open.Owner).ToList();
        order.Zip(order.Skip(1)).Count(pair => pair.First != pair.Second).ShouldBe(1);
        // And after the run the last cache is disposed too.
        _journal.Opens.Select(open => open.Cache).Distinct().ShouldAllBe(cache => cache.LastDisposedBuffersAllZeroed);
    }

    [Fact]
    public async Task Run_CountsTheExcludedFilesAndOpensNoneOfThem()
    {
        await _lab.ResetAsync(Ct);
        var eligible = await SeedTenEligibleAsync();
        var flagged = await _lab.SeedOwnerAsync(Ct);
        var deleting = await _lab.SeedOwnerAsync(Ct);
        // A personnummer-flagged original is stored only on the user's acknowledge, which is a consent
        // to storing it and to nothing else.
        await _lab.ImportAsync(flagged, CvImportReplayLab.CvWithPersonnummer, Ct, acknowledgePersonnummer: true);
        await _lab.ImportAsync(deleting, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ImportAsync(deleting, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.SoftDeleteOwnerAsync(deleting.Id, Ct);
        (await _lab.CountAsync("resume_files WHERE pnr_flagged", Ct)).ShouldBe(1);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.Cohort.ShouldBe(13);
        record.Totals.ExcludedPnrFlagged.ShouldBe(1);
        record.Totals.ExcludedOwnerDeleting.ShouldBe(2);
        record.Totals.Eligible.ShouldBe(10);
        record.Totals.Processed.ShouldBe(10);
        await OpenedNoneOfAsync(flagged.Id, deleting.Id);
        _journal.Opens.ShouldAllBe(open => open.Owner == eligible.Id);
    }

    // DECLARED UNREACHABLE. Since CV-pivot 5b the discard handler deletes the original in the same
    // transaction that discards the parse (pinned by DiscardParsedResumeCommandHandlerTests.
    // Handle_DiscardWithCoupledOriginal_HardDeletesTheFileInSameUnitOfWork), so no current writer leaves
    // an original beside a discarded parse; the actor that did was the discard before that cascade. The
    // row is therefore written by hand, and this asserts only that the read side degrades safely.
    [Fact]
    public async Task Run_AnOriginalBesideADiscardedParse_IsExcludedAndNeverOpened()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var owner = await _lab.SeedOwnerAsync(Ct);
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ExecuteAsync(
            "UPDATE parsed_resumes SET status = 'Discarded', deleted_at = now() WHERE id = {0}", Ct, parsed.Value);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Totals!.ExcludedDiscardedParse.ShouldBe(1);
        record.Totals.Eligible.ShouldBe(10);
        await OpenedNoneOfAsync(owner.Id);
    }

    // DECLARED UNREACHABLE. AccountHardDeleter removes an owner's keys, files and owner row in one
    // transaction, so neither "files without the owner's key" nor "files without the owner's row" is a
    // state a current writer leaves. Both rows are deleted by hand, and this asserts only that the read
    // side degrades safely: nothing is opened, and no key is created for the owner who has none.
    [Fact]
    public async Task Run_FilesWhoseOwnerHasNoKeyOrNoRow_AreNotOpenedAndGetNoKey()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var keyless = await _lab.SeedOwnerAsync(Ct);
        var rowless = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(keyless, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ImportAsync(keyless, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ImportAsync(rowless, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ExecuteAsync("DELETE FROM user_data_keys WHERE job_seeker_id = {0}", Ct, keyless.Id.Value);
        await _lab.ExecuteAsync("DELETE FROM job_seekers WHERE id = {0}", Ct, rowless.Id.Value);
        var keysBefore = await _lab.CountAsync("user_data_keys", Ct);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.SkippedNoKey.ShouldBe(2);
        record.Totals.ExcludedOwnerMissing.ShouldBe(1);
        record.Totals.Eligible.ShouldBe(12);
        record.Totals.Processed.ShouldBe(10);
        await OpenedNoneOfAsync(keyless.Id, rowless.Id);
        (await _lab.CountAsync("user_data_keys", Ct)).ShouldBe(keysBefore);
    }

    // The promoted arm of ParsedResumeRetentionJob deletes a promoted parse row after thirty days and
    // keeps the original. The promotion is written by hand, dated at the upload; the row is deleted by
    // the real job, run as if thirty-one days had passed since.
    [Fact]
    public async Task Run_AnOriginalWhoseParseRowTheRetentionSweepRemoved_IsReplayedWithNothingToCompareWith()
    {
        await _lab.ResetAsync(Ct);
        var owner = await SeedTenEligibleAsync();
        var parsed = await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ExecuteAsync(
            "UPDATE parsed_resumes SET status = 'Promoted', deleted_at = {1} WHERE id = {0}",
            Ct, parsed.Value, CvImportReplayLab.BeforeCutoff);
        await _lab.RunRetentionSweepAsync(CvImportReplayLab.BeforeCutoff.AddDays(31), Ct);
        (await _lab.CountAsync("parsed_resumes", Ct)).ShouldBe(10);
        (await _lab.CountAsync("resume_files", Ct)).ShouldBe(11);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Totals!.Processed.ShouldBe(11);
        record.Totals.SkillTransitions.ShouldBe(new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 1));
        record.Totals.OccupationTransitions.ShouldBe(new CvImportReplayTransitionCounts(NonEmptyToEmpty: 0, NoParseRow: 1));
    }

    [Fact]
    public async Task Run_AFileWhoseOwnerAsksForDeletionAfterTheCohortWasRead_IsNotOpened()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var leaving = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(leaving, CvImportReplayLab.CvWithSkills, Ct);

        // The owner asks for deletion between the cohort read and the read of the file's bytes.
        await using var replay = Replay(services => services.Decorate<ICvImportReplayCohort>(
            (inner, _) => new CohortThen(inner, () => _lab.SoftDeleteOwnerAsync(leaving.Id, Ct))));
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.Eligible.ShouldBe(11);
        record.Totals.FailedOpen.ShouldBe(1);
        record.Totals.Processed.ShouldBe(10);
        await OpenedNoneOfAsync(leaving.Id);
    }

    [Fact]
    public async Task Run_UnderAnotherMasterKey_OpensNothingAndCreatesNoKey()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var keysBefore = await _lab.CountAsync("user_data_keys", Ct);
        var otherKey = new FieldEncryptionOptions
        {
            Provider = "Local",
            LocalMasterKeyBase64 = Convert.ToBase64String([.. Enumerable.Range(60, 32).Select(i => (byte)i)]),
            LocalMasterKeyId = "local-v1",
        };

        await using var replay = new ServiceCollection()
            .AddCvImportReplayWith(_lab.ConnectionString, otherKey, _journal)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var record = await _lab.RunAsync(replay, Ct);

        // Every file is counted as not opened, so no file reached an outcome and no total is reported.
        record.Result.ShouldBe(CvImportReplayResult.BelowFloor);
        record.Totals.ShouldBeNull();
        _journal.Opens.ShouldBeEmpty();
        (await _lab.CountAsync("user_data_keys", Ct)).ShouldBe(keysBefore);
    }

    [Fact]
    public async Task Run_FewerEligibleFilesThanTheFloor_OpensNothing()
    {
        await _lab.ResetAsync(Ct);
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor - 1; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.BelowFloor);
        record.Totals.ShouldBeNull();
        _journal.Opens.ShouldBeEmpty();
        var audit = await _lab.ReplayAuditRowsAsync(Ct);
        audit.Select(row => row.EventType).ShouldBe(
            [CvImportReplayStarted.EventTypeName, CvImportReplayCompleted.EventTypeName]);
        using var payload = JsonDocument.Parse(audit[1].Payload);
        payload.RootElement.GetProperty("Record").GetProperty("Result").GetString().ShouldBe("BelowFloor");
        payload.RootElement.GetProperty("Record").GetProperty("Totals").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Run_WritesAStartRowAndAnEndRowThatCarriesTheRecord()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var rowsBefore = await _lab.CountAsync("audit_log", Ct);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        var audit = await _lab.ReplayAuditRowsAsync(Ct);
        audit.Select(row => row.EventType).ShouldBe(
            [CvImportReplayStarted.EventTypeName, CvImportReplayCompleted.EventTypeName]);
        using var started = JsonDocument.Parse(audit[0].Payload);
        started.RootElement.GetProperty("AggregateId").GetGuid().ShouldBe(record.RunId);
        started.RootElement.GetProperty("StatedReleaseCommit").GetString().ShouldBe("d93236624");
        using var completed = JsonDocument.Parse(audit[1].Payload);
        var stored = completed.RootElement.GetProperty("Record");
        stored.GetProperty("Result").GetString().ShouldBe("Completed");
        stored.GetProperty("Totals").GetProperty("Processed").GetInt32().ShouldBe(10);
        // No per-user row under any aggregate type: the run adds two rows to the whole table.
        (await _lab.CountAsync("audit_log", Ct)).ShouldBe(rowsBefore + 2);
        audit.ShouldAllBe(row => !row.Payload.Contains(CvImportReplayLab.Sentinel, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Run_WhenTheChainThrowsWhatItRead_NoneOfItIsPrintedOrStored()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        QuotingSkillResolver? resolver = null;
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var (originalOut, originalError) = (Console.Out, Console.Error);

        CvImportReplayRecord record;
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            await using var replay = Replay(services => services
                .Decorate<ISkillResolver>((inner, _) => resolver = new QuotingSkillResolver(inner)));
            record = await _lab.RunAsync(replay, Ct);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        // Every file failed in the chain, so none reached an outcome.
        record.Result.ShouldBe(CvImportReplayResult.BelowFloor);
        // What each file gave the resolver did carry the sentinel, so its absence below means something.
        resolver.ShouldNotBeNull().TextsWithTheSentinel.ShouldBe(10);
        _journal.Opens.Count.ShouldBe(10);
        _journal.Plaintexts.ShouldAllBe(buffer => buffer.All(b => b == 0));
        var everything = string.Join(
            '\n',
            [CvImportReplayLine.Format(record), stdout.ToString(), stderr.ToString(),
                .. (await _lab.ReplayAuditRowsAsync(Ct)).Select(row => row.Payload)]);
        everything.ShouldNotContain(CvImportReplayLab.Sentinel);
        everything.ShouldNotContain(CvImportReplayLab.SyntheticPersonnummer);
        everything.ShouldNotContain(nameof(QuotingSkillResolver));
    }

    [Fact]
    public async Task TheContextAnOwnersScopeResolves_RefusesAWrite()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        await using var replay = Replay();
        await using var scope = replay.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Reads work on this session, and it is the one registration of the context in the container.
        (await db.ResumeFiles.CountAsync(Ct)).ShouldBe(10);

        var refused = await Should.ThrowAsync<PostgresException>(
            () => db.Database.ExecuteSqlRawAsync("UPDATE resume_files SET byte_size = byte_size", Ct));
        refused.SqlState.ShouldBe(PostgresErrorCodes.ReadOnlySqlTransaction);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): UserDataKeyStore writes only its current key version
    // and refuses to read any other, so no writer leaves this row; the version is changed by hand.
    // Asserts only how the replay counts a key that exists and does not open.
    [Fact]
    public async Task Run_AnOwnerWhoseKeyExistsAndDoesNotOpen_IsCountedAsNotOpenedAndNeverAsWithoutAKey()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var locked = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(locked, CvImportReplayLab.CvWithSkills, Ct);
        await _lab.ExecuteAsync("UPDATE user_data_keys SET dek_version = 2 WHERE job_seeker_id = {0}", Ct, locked.Id.Value);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.FailedOpen.ShouldBe(1);
        record.Totals.SkippedNoKey.ShouldBe(0);
        record.Totals.Processed.ShouldBe(10);
        await OpenedNoneOfAsync(locked.Id);
    }

    // #2538: a PDF is read in a process of its own, so an ordinary file needs time for that to start.
    private static readonly TimeSpan LongerThanAFileTakes = TimeSpan.FromSeconds(10);

    // The actor is the clock: the per-file limit fires while the extractor is still reading, and the
    // extractor surfaces that as a cancellation (ICvFileReader).
    [Fact]
    public async Task Run_AFileThatOutlastsThePerFileLimit_IsCountedAsTimedOut_AndTheRunGoesOn()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var slow = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(slow, CvImportReplayLab.CvWithoutSkills, Ct);

        await using var replay = Replay(services => services
            .WithPerFileLimit(LongerThanAFileTakes)
            .Decorate<ICvFileReader>((inner, _) => new ReaderOn(
                inner,
                CvImportReplayLab.CvWithoutSkills,
                token =>
                {
                    token.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
                    token.ThrowIfCancellationRequested();
                })));
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.FailedTimedOut.ShouldBe(1);
        record.Totals.FailedAnalysis.ShouldBe(0);
        record.Totals.Processed.ShouldBe(10);
    }

    // The actor is the clock again, and the extractor has a callback on the token it was handed.
    //
    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): no callback the chain registers on that token is known
    // to throw. Asserts only that one that did would be run in a task, not on the timer's thread, and
    // that the file is still counted as timed out. The callback throws only where it runs in a task: on
    // the timer's thread nothing would catch it and the test host would die.
    [Fact]
    public async Task Run_ACallbackOnTheLimitsTokenThatThrows_IsRunInATask_AndTheFileIsCountedAsTimedOut()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var slow = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(slow, CvImportReplayLab.CvWithoutSkills, Ct);
        bool? callbackRanInATask = null;

        await using var replay = Replay(services => services
            .WithPerFileLimit(LongerThanAFileTakes)
            .Decorate<ICvFileReader>((inner, _) => new ReaderOn(
                inner,
                CvImportReplayLab.CvWithoutSkills,
                token =>
                {
                    using var callbackRan = new ManualResetEventSlim();
                    using var registration = token.Register(() =>
                    {
                        var inATask = Task.CurrentId is not null;
                        callbackRanInATask = inATask;
                        callbackRan.Set();
                        if (inATask)
                            throw new InvalidOperationException("A cancellation callback of the chain threw.");
                    });

                    token.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
                    callbackRan.Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
                    token.ThrowIfCancellationRequested();
                })));
        var record = await _lab.RunAsync(replay, Ct);

        callbackRanInATask.ShouldBe(true);
        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.FailedTimedOut.ShouldBe(1);
        record.Totals.FailedAnalysis.ShouldBe(0);
        record.Totals.Processed.ShouldBe(10);
    }

    // The actor is the run's stop: the mode cancels the run's source through CvImportReplayCancellation
    // (Ctrl+C, exit, SIGTERM) while a file is read.
    [Fact]
    public async Task Run_StoppedWhileAFileIsRead_CancelsThatFilesToken_AndTheRunFails()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var slow = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(slow, CvImportReplayLab.CvWithoutSkills, Ct);
        using var stop = new CancellationTokenSource();
        bool? fileTokenCancelled = null;

        void StopTheRunAndWaitOn(CancellationToken token)
        {
            _ = CvImportReplayCancellation.CancelQuietlyAsync(stop);
            fileTokenCancelled = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
            token.ThrowIfCancellationRequested();
        }

        await using var replay = Replay(services => services
            .WithPerFileLimit(TimeSpan.FromMinutes(5))
            .Decorate<ICvFileReader>((inner, _) => new ReaderOn(
                inner, CvImportReplayLab.CvWithoutSkills, StopTheRunAndWaitOn)));
        var record = await _lab.RunAsync(replay, stop.Token);

        fileTokenCancelled.ShouldBe(true);
        record.Result.ShouldBe(CvImportReplayResult.Failed);
    }

    // DECLARED UNREACHABLE (AGENTS.md §5 Tests): the chain cancels only on the token it is handed, so
    // no component raises a cancellation while neither the limit nor the run has asked for one. Asserts
    // only that such a file is counted as a failed analysis, never as timed out, and that the run goes on.
    [Fact]
    public async Task Run_ACancellationNeitherTheLimitNorTheRunAskedFor_IsCountedAsAFailedAnalysis()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var stray = await _lab.SeedOwnerAsync(Ct);
        await _lab.ImportAsync(stray, CvImportReplayLab.CvWithoutSkills, Ct);

        await using var replay = Replay(services => services.Decorate<ICvFileReader>((inner, _) => new ReaderOn(
            inner, CvImportReplayLab.CvWithoutSkills, _ => throw new OperationCanceledException())));
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        record.Totals!.FailedAnalysis.ShouldBe(1);
        record.Totals.FailedTimedOut.ShouldBe(0);
        record.Totals.Processed.ShouldBe(10);
    }

    // The actor is another release's seeder: the database holds the taxonomy of the release that seeded
    // it, and this one embeds another. The version is written by hand in that seeder's place.
    [Fact]
    public async Task Run_WhenTheSeededTaxonomyIsAnotherReleases_FailsBeforeItsStartRow()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        await _lab.ExecuteAsync("UPDATE taxonomy_snapshot_meta SET taxonomy_version = 'another-release'", Ct);

        await using var replay = Replay();
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Failed);
        record.Failure.ShouldBe("System.InvalidOperationException");
        record.Totals.ShouldBeNull();
        (await _lab.ReplayAuditRowsAsync(Ct)).ShouldBeEmpty();
        _journal.Opens.ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_TheConnectionThatWritesTheAuditRows_IsClosedWhileTheOwnersAreReplayed()
    {
        await _lab.ResetAsync(Ct);
        await SeedTenEligibleAsync();
        var writers = -1;
        // After the start row and before the first owner: the cohort has just been read.
        await using var replay = Replay(services => services.Decorate<ICvImportReplayCohort>(
            (inner, _) => new CohortThen(inner, async () =>
            {
                for (var attempt = 0; attempt < 20 && writers != 0; attempt++)
                {
                    writers = await _lab.CountAsync(
                        "pg_stat_activity WHERE application_name = 'jbl-cv-import-replay-audit'", Ct);
                    if (writers != 0)
                        await Task.Delay(100, Ct);
                }
            })));
        var record = await _lab.RunAsync(replay, Ct);

        record.Result.ShouldBe(CvImportReplayResult.Completed);
        writers.ShouldBe(0);
    }

    private async Task<(Guid UserId, JobSeekerId Id)> SeedTenEligibleAsync()
    {
        var owner = await _lab.SeedOwnerAsync(Ct);
        for (var i = 0; i < CvImportReplayPolicy.Floor; i++)
            await _lab.ImportAsync(owner, CvImportReplayLab.CvWithSkills, Ct);
        return owner;
    }

    private ServiceProvider Replay(Action<IServiceCollection>? overrides = null) =>
        _lab.BuildReplay(services =>
        {
            services.RecordOpens(_journal);
            overrides?.Invoke(services);
        });

    private async Task OpenedNoneOfAsync(params JobSeekerId[] owners)
    {
        foreach (var owner in owners)
        {
            _journal.Opens.ShouldNotContain(open => open.Owner == owner);
            foreach (var content in await _lab.SealedContentOfAsync(owner, Ct))
                _journal.Opens.ShouldNotContain(open => open.SealedContent.SequenceEqual(content));
        }
    }

    private sealed class CohortThen(ICvImportReplayCohort inner, Func<Task> afterwards) : ICvImportReplayCohort
    {
        public async Task<CvImportReplayCohortSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            var snapshot = await inner.ReadAsync(cancellationToken);
            await afterwards();
            return snapshot;
        }
    }

    // The real reader on every file but one. On that file the test says what happens first.
    private sealed class ReaderOn(ICvFileReader inner, byte[] file, Action<CancellationToken> first)
        : ICvFileReader
    {
        public ValueTask<CvFileReading> ReadAsync(ReadOnlyMemory<byte> fileBytes, CvFileKind kind, CancellationToken cancellationToken)
        {
            if (fileBytes.Span.SequenceEqual(file))
                first(cancellationToken);

            return inner.ReadAsync(fileBytes, kind, cancellationToken);
        }
    }

    // Throws what a careless resolver would: the skills it was given, in its message, in an inner exception and in its
    // data. The reader is no such place: its host throws fixed messages only.
    private sealed class QuotingSkillResolver(ISkillResolver inner) : ISkillResolver
    {
        private int _textsWithTheSentinel;

        public int TextsWithTheSentinel => _textsWithTheSentinel;

        public IReadOnlyList<ResolvedSkill> ResolveDetailed(IEnumerable<string> freeTextSkills, CancellationToken cancellationToken)
        {
            var skills = string.Join(' ', freeTextSkills);
            if (skills.Contains(CvImportReplayLab.Sentinel, StringComparison.Ordinal))
                Interlocked.Increment(ref _textsWithTheSentinel);

            var quoted = $"{skills} {CvImportReplayLab.SyntheticPersonnummer}";
            var failure = new InvalidDataException(quoted, new FormatException(quoted));
            failure.Data[quoted] = quoted;
            throw failure;
        }

        public IReadOnlyList<ResolvedSkill> ResolveReserve(IEnumerable<string> lines, CancellationToken cancellationToken) =>
            inner.ResolveReserve(lines, cancellationToken);

        public IReadOnlyList<ResolvedSkill> Search(string query, CancellationToken cancellationToken) =>
            inner.Search(query, cancellationToken);

        public IReadOnlyList<ResolvedSkill> ResolveLabels(IEnumerable<string> conceptIds, CancellationToken cancellationToken) =>
            inner.ResolveLabels(conceptIds, cancellationToken);

        public IReadOnlyList<ResolvedSkillGroup> GroupConceptIds(IEnumerable<string> conceptIds, CancellationToken cancellationToken) =>
            inner.GroupConceptIds(conceptIds, cancellationToken);
    }
}

internal sealed class OpenJournal
{
    public List<JobSeekerId> Owners { get; } = [];

    public List<OpenRecord> Opens { get; } = [];

    /// <summary>The very buffers the opener handed to the replay, kept by reference.</summary>
    public List<byte[]> Plaintexts { get; } = [];
}

internal sealed record OpenRecord(
    JobSeekerId Owner,
    ScopedUserDataKeyCache Cache,
    byte[] SealedContent,
    bool HeldOwnKey,
    bool HeldAnotherOwnersKey,
    bool OtherCachesZeroed);

/// <summary>
/// Records every open the replay makes and what the scope's key cache held at that moment, then opens
/// through the real, unchanged <see cref="BinaryFieldOpener"/>.
/// </summary>
internal sealed class RecordingOpener(
    BinaryFieldOpener inner,
    ScopedUserDataKeyCache cache,
    ICurrentDataOwner currentOwner,
    OpenJournal journal) : IBinaryFieldOpener
{
    public byte[] Open(ReadOnlyMemory<byte> sealedContent)
    {
        var owner = currentOwner.JobSeekerId!.Value;
        journal.Opens.Add(new OpenRecord(
            owner,
            cache,
            sealedContent.ToArray(),
            HeldOwnKey: cache.TryPeekCachedDek(owner, out _),
            HeldAnotherOwnersKey: journal.Owners.Any(other => other != owner && cache.TryPeekCachedDek(other, out _)),
            OtherCachesZeroed: journal.Opens.Select(open => open.Cache).Where(other => !ReferenceEquals(other, cache))
                .Distinct().All(other => other.LastDisposedBuffersAllZeroed)));

        var plaintext = inner.Open(sealedContent);
        journal.Plaintexts.Add(plaintext);
        return plaintext;
    }
}

internal static class CvImportReplayTestRegistration
{
    internal static IServiceCollection RecordOpens(this IServiceCollection services, OpenJournal journal)
    {
        services.AddSingleton(journal);
        services.AddScoped<BinaryFieldOpener>();
        services.AddScoped<IBinaryFieldOpener, RecordingOpener>();
        return services;
    }

    internal static IServiceCollection AddCvImportReplayWith(
        this IServiceCollection services, string connectionString, FieldEncryptionOptions fieldEncryption, OpenJournal journal) =>
        Jobbliggaren.Infrastructure.Resumes.Replay.CvImportReplayRegistration
            .AddCvImportReplay(services, connectionString, fieldEncryption)
            .RecordOpens(journal);

    /// <summary>The owner session with a shorter per-file limit, wired as the container wires it.</summary>
    internal static IServiceCollection WithPerFileLimit(this IServiceCollection services, TimeSpan limit) =>
        services.AddScoped(provider => new CvImportOwnerSession(
            provider.GetRequiredService<AppDbContext>(),
            provider.GetRequiredService<ICurrentDataOwner>(),
            provider.GetRequiredService<ExistingDataKeyWarmer>(),
            provider.GetRequiredService<IBinaryFieldOpener>(),
            provider.GetRequiredService<CvImportAnalysis>(),
            limit));

    /// <summary>Wraps the last registration of <typeparamref name="TService"/> in a decorator.</summary>
    internal static IServiceCollection Decorate<TService>(
        this IServiceCollection services, Func<TService, IServiceProvider, TService> decorate)
        where TService : class
    {
        var inner = services.Last(descriptor => descriptor.ServiceType == typeof(TService));
        services.Remove(inner);
        services.Add(new ServiceDescriptor(
            typeof(TService),
            provider => decorate(
                (TService)ActivatorUtilities.CreateInstance(provider, inner.ImplementationType!), provider),
            inner.Lifetime));
        return services;
    }
}
