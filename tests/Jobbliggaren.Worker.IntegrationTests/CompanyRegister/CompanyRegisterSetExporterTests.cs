using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Npgsql;
using Shouldly;
using static Jobbliggaren.Worker.IntegrationTests.CompanyRegister.CompanyRegisterSetLab;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// The export of a set file (#2403, ADR 0198; K10) against real Postgres. Of legal forms 21 and 22 it
/// writes exactly the rows that carry the stamp; of the estates, exactly the rows in group 1 not synced
/// after a cutoff that a later run exists past. Either only when they are the stated number and none of
/// them is Active, and never over a file that exists or under a checkout. It deletes nothing.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class CompanyRegisterSetExporterTests(WorkerTestFixture fixture) : IDisposable
{
    private readonly CompanyRegisterSetLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _lab.Dispose();

    private CompanyRegisterSetExporter Exporter() => new(_lab.ConnectionString);

    [Fact]
    public async Task Export_WritesExactlyTheRowsAtTheStamp_AsTheFormatWritesThem_AndDeletesNothing()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var path = _lab.PathFor("set");

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 5, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Exported);
        outcome.Operation.ShouldBe(CompanyRegisterSetOperation.Export);
        outcome.Reason.ShouldBeNull();
        outcome.SetSize.ShouldBe(5);
        outcome.Selected.ShouldBe(5);
        outcome.SelectedActive.ShouldBe(0);
        outcome.ExpectedCount.ShouldBe(5);
        outcome.Stamp.ShouldBe(T0);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.LegalForms21And22);
        outcome.NotSyncedAfter.ShouldBeNull();
        outcome.LatestSyncedAt.ShouldBeNull();

        var bytes = await File.ReadAllBytesAsync(path, Ct);
        bytes.ShouldBe(CompanyRegisterSet.FileEncoding.GetBytes(CompanyRegisterSet.Format(runs.Dropped)));
        bytes[..3].ShouldNotBe(new byte[] { 0xEF, 0xBB, 0xBF });
        bytes.ShouldNotContain((byte)'\r');
        CompanyRegisterSet.Read(path, size: 5, CompanyRegisterSetKind.LegalForms21And22).Set.ShouldNotBeNull().OrganizationNumbers
            .ShouldBe([.. runs.Dropped.Order(StringComparer.Ordinal)]);
        File.Exists(path + CompanyRegisterSetExporter.TemporarySuffix).ShouldBeFalse();

        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(4)]
    public async Task Export_Refuses_AndWritesNothing_WhenTheRowsAtTheStampAreNotTheExpectedCount(int expectedCount)
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.PathFor("set");

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
        outcome.Selected.ShouldBe(5);
        outcome.SetSize.ShouldBeNull();
        AssertNothingWritten(path);
    }

    // The stamp read before the later run completed: the rows at it are the first run's, and Active.
    [Fact]
    public async Task Export_Refuses_AndWritesNothing_WhenARowAtTheStampIsActive_EvenWhenTheCountMatches()
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedFirstRunAsync(OrgNrs(1, 5), OrgNrs(500_000, 3), Ct);
        var path = _lab.PathFor("set");

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 8, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.ActiveRowsInSelection);
        outcome.Selected.ShouldBe(8);
        outcome.SelectedActive.ShouldBe(8);
        AssertNothingWritten(path);
    }

    [Fact]
    public async Task Export_RefusesToReplaceAFileThatExists_AndLeavesIt()
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.PathFor("set");
        await File.WriteAllTextAsync(path, "an earlier file\n", Ct);

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 5, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileExists);
        outcome.Selected.ShouldBeNull();
        (await File.ReadAllTextAsync(path, Ct)).ShouldBe("an earlier file\n");
        File.Exists(path + CompanyRegisterSetExporter.TemporarySuffix).ShouldBeFalse();
    }

    // A temporary file left by a run that was stopped is not taken over or removed.
    [Fact]
    public async Task Export_Refuses_WhenItsTemporaryFileExists_AndLeavesIt()
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var path = _lab.PathFor("set");
        var temporary = path + CompanyRegisterSetExporter.TemporarySuffix;
        await File.WriteAllTextAsync(temporary, "a stopped run's file\n", Ct);

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 5, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileExists);
        File.Exists(path).ShouldBeFalse();
        (await File.ReadAllTextAsync(temporary, Ct)).ShouldBe("a stopped run's file\n");
    }

    // The set file is personal data and the repository is public. A worktree's marker is a file, a
    // clone's a directory.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Export_Refuses_WhenThePathIsUnderACheckout(bool markerIsADirectory)
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedTwoRunsAsync(dropped: 5, kept: 3, Ct);
        var checkout = _lab.PathFor("checkout");
        Directory.CreateDirectory(Path.Combine(checkout, "deep", "er"));
        if (markerIsADirectory)
            Directory.CreateDirectory(Path.Combine(checkout, ".git"));
        else
            await File.WriteAllTextAsync(Path.Combine(checkout, ".git"), "gitdir: elsewhere\n", Ct);
        var path = Path.Combine(checkout, "deep", "er", "set");

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 5, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetPathInsideARepository);
        outcome.Selected.ShouldBeNull();
        AssertNothingWritten(path);
    }

    [Fact]
    public async Task Export_RefusesAnExpectedCountBelowOne_BeforeItReadsAnything()
    {
        var path = _lab.PathFor("set");

        await Should.ThrowAsync<ArgumentOutOfRangeException>(() => Exporter().ExportStampedAsync(T0, expectedCount: 0, path, Ct));

        AssertNothingWritten(path);
    }

    // The export's session starts every transaction read-only, at the server: a write through it is
    // refused there, whatever statement a later change adds.
    [Fact]
    public async Task TheReadOnlySession_IsRefusedAWrite_ByTheServer()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 2, kept: 1, Ct);
        await using var connection = new NpgsqlConnection(CompanyRegisterSetSql.ReadOnlyConnectionString(_lab.ConnectionString));
        await connection.OpenAsync(Ct);

        await using (var show = new NpgsqlCommand("SHOW default_transaction_read_only;", connection))
            (await show.ExecuteScalarAsync(Ct)).ShouldBe("on");

        await using var write = new NpgsqlCommand(
            "UPDATE public.company_register SET status = 'Active' WHERE organization_number = @orgNr;", connection);
        write.Parameters.AddWithValue("orgNr", runs.Dropped[0]);
        var refused = await Should.ThrowAsync<PostgresException>(() => write.ExecuteNonQueryAsync(Ct));

        refused.SqlState.ShouldBe(PostgresErrorCodes.ReadOnlySqlTransaction);
        (await _lab.ReadRegisterAsync(Ct)).Single(row => row.OrganizationNumber == runs.Dropped[0]).Status
            .ShouldBe("Deregistered");
    }

    // K10: exactly the group-1 rows no later run delivered. Not the group-1 rows the later run
    // delivered, and no row of another group, though those are as old and as Deregistered.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ExportBeginningWith1_WritesExactlyTheGroup1RowsNotSyncedAfterTheCutoff(int daysPastT0)
    {
        await _lab.ResetAsync(Ct);
        var estates = BeginningWith1s(1, 4);
        var redelivered = BeginningWith1s(500_000, 3);
        var others = OrgNrs(1, 5);
        await _lab.SeedEstatesAsync(estates, redelivered, others, Ct);
        var before = await _lab.ReadRegisterAsync(Ct);
        var cutoff = T0.AddDays(daysPastT0);
        var path = _lab.PathFor("estates");

        var outcome = await Exporter().ExportBeginningWith1Async(cutoff, expectedCount: 4, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Exported);
        outcome.Reason.ShouldBeNull();
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.OrgNrBeginningWith1);
        outcome.NotSyncedAfter.ShouldBe(cutoff);
        outcome.Stamp.ShouldBeNull();
        outcome.LatestSyncedAt.ShouldBe(T1);
        outcome.Selected.ShouldBe(4);
        outcome.SelectedActive.ShouldBe(0);
        outcome.SetSize.ShouldBe(4);

        (await File.ReadAllBytesAsync(path, Ct))
            .ShouldBe(CompanyRegisterSet.FileEncoding.GetBytes(CompanyRegisterSet.Format(estates)));
        CompanyRegisterSet.Read(path, 4, CompanyRegisterSetKind.OrgNrBeginningWith1).Set.ShouldNotBeNull()
            .OrganizationNumbers.ShouldBe(estates);
        // The file of one kind is not a file of the other.
        CompanyRegisterSet.Read(path, 4, CompanyRegisterSetKind.LegalForms21And22).Set.ShouldBeNull();
        File.Exists(path + CompanyRegisterSetExporter.TemporarySuffix).ShouldBeFalse();
        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(3)]
    public async Task ExportBeginningWith1_Refuses_AndWritesNothing_WhenTheSelectionIsNotTheExpectedCount(int expectedCount)
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedEstatesAsync(BeginningWith1s(1, 4), BeginningWith1s(500_000, 3), OrgNrs(1, 5), Ct);
        var path = _lab.PathFor("estates");

        var outcome = await Exporter().ExportBeginningWith1Async(T0, expectedCount, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.OrgNrBeginningWith1);
        outcome.Selected.ShouldBe(4);
        outcome.SetSize.ShouldBeNull();
        AssertNothingWritten(path);
    }

    // An Active row in the selection refuses the export; it is never filtered out. The state is what a
    // run whose sweep was skipped leaves: its rows are stored at its stamp and nothing is Deregistered,
    // so a later stamp exists while the earlier rows are still Active.
    [Fact]
    public async Task ExportBeginningWith1_Refuses_AndWritesNothing_WhenARowInTheSelectionIsActive()
    {
        await _lab.ResetAsync(Ct);
        var deregistered = BeginningWith1s(1, 2);
        var active = BeginningWith1s(10, 3);
        var others = OrgNrs(1, 4);

        await _lab.UpsertAsync(deregistered, DroppedKommun, T0, Ct);
        await _lab.UpsertAsync(active, DroppedKommun, T0, Ct);
        await _lab.RunAsync(others, KeptKommun, T0, Ct);
        await _lab.UpsertAsync(active, DroppedKommun, T1, Ct);
        await _lab.RunAsync(others, KeptKommun, T1, Ct);

        // The actor: the sync skips the sweep of a run its source latched as truncated or errored, and
        // the run's rows stand.
        var truncated = new ScbSyncOutcome();
        truncated.MarkTruncatedOrErrored();
        ScbSweepGate.Decide(truncated, rowsUpserted: others.Length, rowsExcludedByFilter: 0, new ScbRegisterOptions(), null)
            .Apply.ShouldBeFalse();
        await _lab.UpsertAsync(others, KeptKommun, T2, Ct);

        var path = _lab.PathFor("estates");
        var outcome = await Exporter().ExportBeginningWith1Async(T1, expectedCount: 5, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.ActiveRowsInSelection);
        outcome.LatestSyncedAt.ShouldBe(T2);
        outcome.Selected.ShouldBe(5);
        outcome.SelectedActive.ShouldBe(3);
        AssertNothingWritten(path);
    }

    // K10: "not synced after the cutoff" says "no later run delivered it" only when a later run exists.
    // The refusal comes before the count, which is given wrong here as well.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(864_000_000_000)]
    public async Task ExportBeginningWith1_Refuses_WhenTheCutoffIsNotBeforeTheLatestSync(long ticksPastLatest)
    {
        await _lab.ResetAsync(Ct);
        await _lab.SeedEstatesAsync(BeginningWith1s(1, 4), BeginningWith1s(500_000, 3), OrgNrs(1, 5), Ct);
        var path = _lab.PathFor("estates");

        var outcome = await Exporter().ExportBeginningWith1Async(T1.AddTicks(ticksPastLatest), expectedCount: 99, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.CutoffNotBeforeLatestSync);
        outcome.LatestSyncedAt.ShouldBe(T1);
        outcome.Selected.ShouldBeNull();
        AssertNothingWritten(path);
    }

    [Fact]
    public async Task ExportBeginningWith1_Refuses_WhenTheTableIsEmpty()
    {
        await _lab.ResetAsync(Ct);
        var path = _lab.PathFor("estates");

        var outcome = await Exporter().ExportBeginningWith1Async(T0, expectedCount: 1, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.CutoffNotBeforeLatestSync);
        outcome.LatestSyncedAt.ShouldBeNull();
        AssertNothingWritten(path);
    }

    // The stamped export of forms 21 and 22 cannot carry a row of group 1 into its file: such a row at
    // the stamp refuses the file, which the kind's reader will not take.
    [Fact]
    public async Task ExportStamped_Refuses_AndWritesNothing_WhenARowAtTheStampIsInGroup1()
    {
        await _lab.ResetAsync(Ct);
        var forms = OrgNrs(1, 3);
        var estate = BeginningWith1s(1, 1);
        await _lab.UpsertAsync(forms, DroppedKommun, T0, Ct);
        await _lab.UpsertAsync(estate, DroppedKommun, T0, Ct);
        await _lab.RunAsync(OrgNrs(500_000, 2), KeptKommun, T0, Ct);
        await _lab.RunAsync(OrgNrs(500_000, 2), KeptKommun, T1, Ct);
        var path = _lab.PathFor("set");

        var outcome = await Exporter().ExportStampedAsync(T0, expectedCount: 4, path, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.BadLines.ShouldBe(1);
        AssertNothingWritten(path);
    }

    private static void AssertNothingWritten(string path)
    {
        File.Exists(path).ShouldBeFalse();
        File.Exists(path + CompanyRegisterSetExporter.TemporarySuffix).ShouldBeFalse();
    }
}
