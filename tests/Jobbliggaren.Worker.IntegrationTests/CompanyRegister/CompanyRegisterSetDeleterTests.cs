using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shouldly;
using static Jobbliggaren.Worker.IntegrationTests.CompanyRegister.CompanyRegisterSetLab;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// The deletion of the rows a set file names (#2403, ADR 0198; K9, K12) against real Postgres. It
/// deletes exactly the set's rows that were not synced after the cutoff, only when they are the stated
/// number, with its one audit row, whose ground is the kind's, in the same transaction, and nothing
/// anywhere else. Every refusal leaves the table and <c>audit_log</c> as they were.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class CompanyRegisterSetDeleterTests(WorkerTestFixture fixture) : IDisposable
{
    private readonly CompanyRegisterSetLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _lab.Dispose();

    private const CompanyRegisterSetKind Forms = CompanyRegisterSetKind.LegalForms21And22;
    private const CompanyRegisterSetKind Estates = CompanyRegisterSetKind.OrgNrBeginningWith1;

    private CompanyRegisterSetDeleter Deleter() => new(_lab.ConnectionString);

    // The run id is random and now and then has ten digits in a row itself, so it is taken out first.
    private static bool HasTenDigitsInARow(string payload, Guid runId)
    {
        payload.ShouldContain(runId.ToString());
        return Regex.IsMatch(payload.Replace(runId.ToString(), string.Empty, StringComparison.Ordinal), "[0-9]{10}");
    }

    [Fact]
    public async Task Delete_DeletesExactlyTheSet_AndKeepsEveryOtherRow()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var keptBefore = (await _lab.ReadRegisterAsync(Ct)).Where(row => runs.Kept.Contains(row.OrganizationNumber)).ToList();
        var path = _lab.WriteSet("set", runs.Dropped);

        var outcome = await Deleter().DeleteAsync(Forms, path, size: 5, expectedCount: 5, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        outcome.Operation.ShouldBe(CompanyRegisterSetOperation.Delete);
        outcome.Reason.ShouldBeNull();
        outcome.SetSize.ShouldBe(5);
        outcome.ExpectedCount.ShouldBe(5);
        outcome.Matched.ShouldBe(5);
        outcome.SyncedAfterCutoff.ShouldBe(0);
        outcome.RowsDeleted.ShouldBe(5);
        outcome.RowsDeletedActive.ShouldBe(0);
        outcome.RowsDeletedDeregistered.ShouldBe(5);
        outcome.NotSyncedAfter.ShouldBe(T0);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.LegalForms21And22);
        outcome.RunId.ShouldNotBeNull().ShouldNotBe(Guid.Empty);
        outcome.StartedAt.ShouldNotBeNull();
        outcome.CompletedAt.ShouldNotBeNull();

        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(keptBefore);
    }

    [Fact]
    public async Task Delete_WritesOneAuditRow_WithTheExactCounts_AndNoOrganizationNumber()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        // A cutoff at the later run's stamp reaches a row that run fetched, which is Active: the two
        // status counts are each other's complement, and both are reached.
        string[] set = [.. runs.Dropped, runs.Kept[0]];
        var path = _lab.WriteSet("set", set);

        var outcome = await Deleter().DeleteAsync(Forms, path, size: 6, expectedCount: 6, notSyncedAfter: T1, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        outcome.RowsDeletedActive.ShouldBe(1);
        outcome.RowsDeletedDeregistered.ShouldBe(5);

        var row = (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldHaveSingleItem();
        row.AggregateType.ShouldBe("System.CompanyRegisterRowsDeletion");
        row.AggregateId.ShouldBe(outcome.RunId!.Value);
        row.CorrelationId.ShouldBe(outcome.RunId.Value);
        row.UserId.ShouldBeNull();

        using var payload = JsonDocument.Parse(row.Payload);
        var json = payload.RootElement;
        json.GetProperty("RowsDeleted").GetInt32().ShouldBe(6);
        json.GetProperty("RowsDeletedActive").GetInt32().ShouldBe(1);
        json.GetProperty("RowsDeletedDeregistered").GetInt32().ShouldBe(5);
        json.GetProperty("ExpectedCount").GetInt32().ShouldBe(6);
        json.GetProperty("SetSize").GetInt32().ShouldBe(6);
        json.GetProperty("NotSyncedAfter").GetDateTimeOffset().ShouldBe(T1);
        json.GetProperty("Selector").GetString().ShouldBe("organization-number-set-not-synced-after-cutoff");
        json.GetProperty("Ground").GetString().ShouldBe(CompanyRegisterRowsDeleted.GroundLegalForms21And22);
        json.GetProperty("EventType").GetString().ShouldBe(DeletedEventType);
        foreach (var orgNr in set)
            row.Payload.ShouldNotContain(orgNr);
        HasTenDigitsInARow(row.Payload, outcome.RunId.Value).ShouldBeFalse();
    }

    [Fact]
    public async Task ASecondRun_IsRefused_DeletesNothing_AndWritesNoSecondAuditRow()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);
        (await Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct)).Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        var after = await _lab.ReadRegisterAsync(Ct);

        var second = await Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct);

        second.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        second.Reason.ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
        second.Matched.ShouldBe(0);
        second.RowsDeleted.ShouldBeNull();
        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(after);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(4)]
    public async Task Delete_Refuses_DeletesNothing_AndWritesNoAuditRow_WhenTheExpectedCountIsOneOff(int expectedCount)
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var outcome = await Deleter().DeleteAsync(Forms, path, 5, expectedCount, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
        outcome.Matched.ShouldBe(5);
        await AssertNothingChangedAsync(before);
    }

    // A later run fetched one of the set's companies again: it is not a row of the dropped forms any
    // longer, and a matching count does not make it one.
    [Fact]
    public async Task Delete_Refuses_DeletesNothing_WhenARowOfTheSetWasSyncedAfterTheCutoff()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        await _lab.UpsertAsync([runs.Dropped[2]], DroppedKommun, T2, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var outcome = await Deleter().DeleteAsync(Forms, path, 5, expectedCount: 5, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.RowsSyncedAfterCutoff);
        outcome.Matched.ShouldBe(5);
        outcome.SyncedAfterCutoff.ShouldBe(1);
        await AssertNothingChangedAsync(before);
    }

    // The deletion takes any file in the set's format, not only one the export wrote against this
    // table. The set's size and the expected count are two numbers, and the count is what decides.
    [Fact]
    public async Task Delete_DeletesTheMatchedRows_WhenTheSetNamesANumberTheRegisterDoesNotHold()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.WriteSet("set", [.. runs.Dropped, OrgNr(900_002)]);

        var outcome = await Deleter().DeleteAsync(Forms, path, size: 6, expectedCount: 5, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        outcome.SetSize.ShouldBe(6);
        outcome.Matched.ShouldBe(5);
        outcome.RowsDeleted.ShouldBe(5);
        (await _lab.CountWhereOrgNrInAsync("company_register", runs.Dropped, Ct)).ShouldBe(0);
        (await _lab.CountWhereOrgNrInAsync("company_register", runs.Kept, Ct)).ShouldBe(3);
        var payload = (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldHaveSingleItem().Payload;
        using var json = JsonDocument.Parse(payload);
        json.RootElement.GetProperty("SetSize").GetInt32().ShouldBe(6);
        json.RootElement.GetProperty("RowsDeleted").GetInt32().ShouldBe(5);
    }

    [Fact]
    public async Task Delete_RefusesAMalformedFile_AndDeletesNothing()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 3, kept: 2, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.PathFor("set");
        await File.WriteAllTextAsync(path, string.Join("\r\n", runs.Dropped) + "\r\n", Ct);

        var outcome = await Deleter().DeleteAsync(Forms, path, 3, 3, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.BadLines.ShouldBe(3);
        outcome.Matched.ShouldBeNull();
        await AssertNothingChangedAsync(before);
    }

    [Fact]
    public async Task Delete_RefusesAnExpectedCountBelowOne()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => Deleter().DeleteAsync(Forms, path, 5, expectedCount: 0, T0, Ct));

        await AssertNothingChangedAsync(before);
    }

    // The database refuses the audit row, and the auditor production builds has to pass that on.
    [Fact]
    public async Task AFailedAuditWrite_Propagates_AndTheDeletionIsRolledBack()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        await _lab.ExecuteAsync("""
            CREATE FUNCTION public.refuse_audit_row() RETURNS trigger LANGUAGE plpgsql AS
            $f$ BEGIN RAISE EXCEPTION 'refused by the test'; END $f$;
            CREATE TRIGGER refuse_audit_row BEFORE INSERT ON public.audit_log
            FOR EACH ROW EXECUTE FUNCTION public.refuse_audit_row();
            """, Ct);
        try
        {
            await Should.ThrowAsync<DbUpdateException>(() => Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct));
        }
        finally
        {
            await _lab.ExecuteAsync("DROP FUNCTION public.refuse_audit_row() CASCADE;", CancellationToken.None);
        }

        await AssertNothingChangedAsync(before);
    }

    // The trigger runs at COMMIT and refuses only when it sees the audit row, so the row was written by
    // then; that it is gone afterwards shows it was written in the deletion's own transaction.
    [Fact]
    public async Task AFailedCommit_LeavesNeitherTheDeletionNorItsAuditRow()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        await _lab.ExecuteAsync($"""
            CREATE FUNCTION public.refuse_commit() RETURNS trigger LANGUAGE plpgsql AS
            $f$ BEGIN
                IF EXISTS (SELECT 1 FROM public.audit_log WHERE event_type = '{CompanyRegisterSetLab.DeletedEventType}') THEN
                    RAISE EXCEPTION 'refused by the test';
                END IF;
                RETURN NULL;
            END $f$;
            CREATE CONSTRAINT TRIGGER refuse_commit AFTER DELETE ON public.company_register
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.refuse_commit();
            """, Ct);
        try
        {
            await Should.ThrowAsync<PostgresException>(() => Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct));
        }
        finally
        {
            await _lab.ExecuteAsync("DROP FUNCTION public.refuse_commit() CASCADE;", CancellationToken.None);
        }

        await AssertNothingChangedAsync(before);
    }

    // Program.cs cancels the run's token at Ctrl-C and at process exit.
    [Fact]
    public async Task ACancellationAfterTheAuditWrite_DoesNotStopTheCommit_AndTheOutcomeSaysDeleted()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var deleter = new CompanyRegisterSetDeleter(
            _lab.ConnectionString,
            new DateTimeProvider(),
            (_, _, _) => cts.CancelAsync());

        var outcome = await deleter.DeleteAsync(Forms, path, 5, 5, T0, cts.Token);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        (await _lab.CountWhereOrgNrInAsync("company_register", runs.Dropped, Ct)).ShouldBe(0);
    }

    // DECLARED UNREACHABLE: the table lock excludes every other writer between the count and the
    // DELETE, and no migration puts a trigger on the register. The trigger here keeps one row from being
    // deleted, and this asserts only that the deletion then degrades safely: it refuses and nothing it
    // did is committed.
    [Fact]
    public async Task ADeleteThatAffectsOtherThanWasCounted_IsRolledBack_AndWritesNoAuditRow()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);
        var deleter = new CompanyRegisterSetDeleter(
            _lab.ConnectionString,
            new DateTimeProvider(),
            (_, _, _) => throw new InvalidOperationException("Not reached: the deletion refuses first."));

        CompanyRegisterSetOutcome outcome;
        await _lab.ExecuteAsync($"""
            CREATE FUNCTION public.keep_one_row() RETURNS trigger LANGUAGE plpgsql AS
            $f$ BEGIN IF OLD.organization_number = '{runs.Dropped[0]}' THEN RETURN NULL; END IF; RETURN OLD; END $f$;
            CREATE TRIGGER keep_one_row BEFORE DELETE ON public.company_register
            FOR EACH ROW EXECUTE FUNCTION public.keep_one_row();
            """, Ct);
        try
        {
            outcome = await deleter.DeleteAsync(Forms, path, 5, 5, T0, Ct);
        }
        finally
        {
            await _lab.ExecuteAsync("DROP FUNCTION public.keep_one_row() CASCADE;", CancellationToken.None);
        }

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.AffectedDiffersFromExpected);
        outcome.Matched.ShouldBe(5);
        outcome.RowsDeleted.ShouldBeNull();
        await AssertNothingChangedAsync(before);
    }

    // A sync holds ROW EXCLUSIVE while it upserts. The deletion does not queue behind it.
    [Fact]
    public async Task Delete_EndsAtOnce_WithLockNotAvailable_WhileAWriterHoldsTheTable()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        CompanyRegisterSetOutcome outcome;
        await using (var holder = await _lab.OpenAsync(Ct))
        await using (var held = await holder.BeginTransactionAsync(Ct))
        {
            await using (var @lock = new NpgsqlCommand("LOCK TABLE public.company_register IN ROW EXCLUSIVE MODE;", holder, held))
                await @lock.ExecuteNonQueryAsync(Ct);

            outcome = await Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct);

            await held.RollbackAsync(Ct);
        }

        outcome.Result.ShouldBe(CompanyRegisterSetResult.LockNotAvailable);
        outcome.Matched.ShouldBeNull();
        outcome.RowsDeleted.ShouldBeNull();
        await AssertNothingChangedAsync(before);
    }

    [Fact]
    public async Task Delete_VacuumsTheTable_AfterTheCommit()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);
        var lastVacuumBefore = await _lab.LastVacuumAsync(Ct);

        var outcome = await Deleter().DeleteAsync(Forms, path, 5, 5, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        outcome.Vacuumed.ShouldBe(true);
        var lastVacuumAfter = await _lab.LastVacuumAsync(Ct);
        lastVacuumAfter.ShouldNotBeNull();
        if (lastVacuumBefore is { } earlier)
            lastVacuumAfter.Value.ShouldBeGreaterThan(earlier);
    }

    // K7: the deletion touches company_register and audit_log and nothing else. The member rows derived
    // from the register belong to the materialisation, and a follow is the user's.
    [Fact]
    public async Task Delete_LeavesTheMemberRowsAndTheFollows_ToTheirOwners()
    {
        await _lab.ResetAsync(Ct);
        var dropped = OrgNrs(1, 4);
        var kept = OrgNrs(500_000, 2);
        await _lab.SeedFirstRunAsync(dropped, kept, Ct);
        await _lab.SeedCriterionOverTheDroppedRowsAsync(Ct);
        await _lab.MaterialiseAsync(Ct);
        await _lab.FollowAsync(dropped[1], Ct);
        await _lab.RunAsync(kept, KeptKommun, T1, Ct);
        var membersBefore = await _lab.CountWhereOrgNrInAsync("company_watch_criterion_members", dropped, Ct);
        var followsBefore = await _lab.CountWhereOrgNrInAsync("company_watches", dropped, Ct);
        membersBefore.ShouldBe(4);
        followsBefore.ShouldBe(1);
        var path = _lab.WriteSet("set", dropped);

        var outcome = await Deleter().DeleteAsync(Forms, path, 4, 4, T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        (await _lab.CountWhereOrgNrInAsync("company_watch_criterion_members", dropped, Ct)).ShouldBe(membersBefore);
        (await _lab.CountWhereOrgNrInAsync("company_watches", dropped, Ct)).ShouldBe(followsBefore);
    }

    // K12: the audit row's ground is the kind's, and only the kind's.
    [Fact]
    public async Task Delete_OfTheEstatesSet_WritesItsAuditRowWithTheEstatesGround()
    {
        await _lab.ResetAsync(Ct);
        var estates = BeginningWith1s(1, 4);
        var redelivered = BeginningWith1s(500_000, 3);
        var others = OrgNrs(1, 5);
        await _lab.SeedEstatesAsync(estates, redelivered, others, Ct);
        var path = _lab.WriteSet("estates", estates);

        var outcome = await Deleter().DeleteAsync(Estates, path, size: 4, expectedCount: 4, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.OrgNrBeginningWith1);
        outcome.RowsDeleted.ShouldBe(4);
        (await _lab.CountWhereOrgNrInAsync("company_register", estates, Ct)).ShouldBe(0);
        (await _lab.CountWhereOrgNrInAsync("company_register", redelivered, Ct)).ShouldBe(3);
        (await _lab.CountWhereOrgNrInAsync("company_register", others, Ct)).ShouldBe(5);

        var row = (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldHaveSingleItem();
        row.AggregateId.ShouldBe(outcome.RunId!.Value);
        using var payload = JsonDocument.Parse(row.Payload);
        payload.RootElement.GetProperty("Ground").GetString().ShouldBe(CompanyRegisterRowsDeleted.GroundOrgNrBeginningWith1);
        payload.RootElement.GetProperty("Selector").GetString().ShouldBe(CompanyRegisterRowsDeleted.SelectorName);
        payload.RootElement.GetProperty("RowsDeleted").GetInt32().ShouldBe(4);
        foreach (var orgNr in estates)
            row.Payload.ShouldNotContain(orgNr);
        HasTenDigitsInARow(row.Payload, outcome.RunId.Value).ShouldBeFalse();
    }

    // K12: one audit row per deletion. Two deletions of two sets are two rows, each with its own run.
    [Fact]
    public async Task TwoDeletionsOfTwoSets_WriteTwoAuditRows_WithTheirOwnRunsAndGrounds()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedThreeRunsAsync(forms: 4, estates: 3, redelivered: 2, kept: 2, Ct);

        var forms = await Deleter().DeleteAsync(
            Forms, _lab.WriteSet("forms", runs.Forms), size: 4, expectedCount: 4, notSyncedAfter: T1, Ct);
        var estates = await Deleter().DeleteAsync(
            Estates, _lab.WriteSet("estates", runs.Estates), size: 3, expectedCount: 3, notSyncedAfter: T1, Ct);

        forms.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        estates.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        forms.RunId.ShouldNotBe(estates.RunId);

        var rows = await _lab.ReadDeletionAuditRowsAsync(Ct);
        rows.Count.ShouldBe(2);
        rows.Select(row => row.AggregateId).ShouldBe([forms.RunId!.Value, estates.RunId!.Value], ignoreOrder: true);
        rows.Select(row => row.AggregateId).Distinct().Count().ShouldBe(2);
        Ground(rows.Single(row => row.AggregateId == forms.RunId)).ShouldBe(CompanyRegisterRowsDeleted.GroundLegalForms21And22);
        Ground(rows.Single(row => row.AggregateId == estates.RunId)).ShouldBe(CompanyRegisterRowsDeleted.GroundOrgNrBeginningWith1);
    }

    // K9: a file of the other kind is refused whole, and nothing is written.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_RefusesAFileOfTheOtherKind_AndWritesNothing(bool estatesFileGivenAsForms)
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedThreeRunsAsync(forms: 4, estates: 3, redelivered: 2, kept: 2, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var (kind, file) = estatesFileGivenAsForms ? (Forms, runs.Estates) : (Estates, runs.Forms);
        var path = _lab.WriteSet("set", file);

        var outcome = await Deleter().DeleteAsync(kind, path, file.Length, file.Length, T1, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.BadLines.ShouldBe(file.Length);
        outcome.Matched.ShouldBeNull();
        outcome.RowsDeleted.ShouldBeNull();
        await AssertNothingChangedAsync(before);
    }

    private static string? Ground(AuditRow row)
    {
        using var payload = JsonDocument.Parse(row.Payload);
        return payload.RootElement.GetProperty("Ground").GetString();
    }

    private async Task AssertNothingChangedAsync(IReadOnlyList<RegisterRow> before)
    {
        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldBeEmpty();
    }
}
