using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Shouldly;
using static Jobbliggaren.Worker.IntegrationTests.CompanyRegister.CompanyRegisterSetLab;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// The measurement of what a set file reaches (#2403, ADR 0198; K9, K11) against real Postgres: the
/// rows of the set by status, those synced after a stated cutoff, the latest sync in the table, the
/// member rows derived from the register, and for the estates' set the group-1 rows outside it. It
/// writes nothing.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class CompanyRegisterSetMeasurerTests(WorkerTestFixture fixture) : IDisposable
{
    private readonly CompanyRegisterSetLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _lab.Dispose();

    private const CompanyRegisterSetKind Forms = CompanyRegisterSetKind.LegalForms21And22;
    private const CompanyRegisterSetKind Estates = CompanyRegisterSetKind.OrgNrBeginningWith1;

    private CompanyRegisterSetMeasurer Measurer() => new(_lab.ConnectionString);

    [Fact]
    public async Task Measure_CountsTheSetByStatus_TheRowsSyncedAfterTheCutoff_TheLatestSync_AndTheMemberRows()
    {
        await _lab.ResetAsync(Ct);
        var dropped = OrgNrs(1, 4);
        var kept = OrgNrs(500_000, 3);
        // Member rows exist for the dropped rows while they are Active, and stay until the next
        // materialisation, which rebuilds from Active rows only.
        await _lab.SeedFirstRunAsync(dropped, kept, Ct);
        await _lab.SeedCriterionOverTheDroppedRowsAsync(Ct);
        await _lab.MaterialiseAsync(Ct);
        await _lab.RunAsync(kept, KeptKommun, T1, Ct);
        // The set: the four dropped rows, one row the later run fetched again, and one number the
        // register does not hold.
        string[] set = [.. dropped, kept[0], OrgNr(900_000)];
        var path = _lab.WriteSet("set", set);

        var outcome = await Measurer().MeasureAsync(Forms, path, size: 6, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Measured);
        outcome.Operation.ShouldBe(CompanyRegisterSetOperation.Measure);
        outcome.Reason.ShouldBeNull();
        outcome.SetSize.ShouldBe(6);
        outcome.Matched.ShouldBe(5);
        outcome.MatchedActive.ShouldBe(1);
        outcome.MatchedDeregistered.ShouldBe(4);
        outcome.SyncedAfterCutoff.ShouldBe(1);
        outcome.NotSyncedAfter.ShouldBe(T0);
        outcome.LatestSyncedAt.ShouldBe(T1);
        outcome.MemberRows.ShouldBe(4);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.LegalForms21And22);
        // K11: only the estates' measurement counts the group-1 rows outside the set.
        outcome.BeginningWith1OutsideSet.ShouldBeNull();
        (await _lab.CountWhereOrgNrInAsync("company_watch_criterion_members", dropped, Ct)).ShouldBe(4);
    }

    [Fact]
    public async Task Measure_WithoutACutoff_LeavesTheCutoffAndItsCountOut()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 3, kept: 2, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var outcome = await Measurer().MeasureAsync(Forms, path, size: 3, notSyncedAfter: null, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Measured);
        outcome.Matched.ShouldBe(3);
        outcome.MatchedDeregistered.ShouldBe(3);
        outcome.MatchedActive.ShouldBe(0);
        outcome.NotSyncedAfter.ShouldBeNull();
        outcome.SyncedAfterCutoff.ShouldBeNull();
        outcome.MemberRows.ShouldBe(0);
    }

    [Fact]
    public async Task Measure_OfAnEmptyRegister_HasNoLatestSync()
    {
        await _lab.ResetAsync(Ct);
        var path = _lab.WriteSet("set", OrgNrs(1, 2));

        var outcome = await Measurer().MeasureAsync(Forms, path, size: 2, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Measured);
        outcome.Matched.ShouldBe(0);
        outcome.SyncedAfterCutoff.ShouldBe(0);
        outcome.LatestSyncedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Measure_RefusesAMalformedFile_WithACountOfItsBadLines_AndCountsNothing()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 3, kept: 2, Ct);
        var path = _lab.PathFor("set");
        // Descending: the second line is the bad one.
        await File.WriteAllTextAsync(path, runs.Dropped[1] + "\n" + runs.Dropped[0] + "\n", Ct);

        var outcome = await Measurer().MeasureAsync(Forms, path, size: 2, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.BadLines.ShouldBe(1);
        outcome.Matched.ShouldBeNull();
        outcome.SetSize.ShouldBeNull();
    }

    [Fact]
    public async Task Measure_RefusesAFileWhoseLineCountIsNotTheStatedSize()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 3, kept: 2, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);

        var outcome = await Measurer().MeasureAsync(Forms, path, size: 4, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.Matched.ShouldBeNull();
    }

    [Fact]
    public async Task Measure_WritesNothing()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedTwoRunsAsync(dropped: 3, kept: 2, Ct);
        var path = _lab.WriteSet("set", runs.Dropped);
        var before = await _lab.ReadRegisterAsync(Ct);

        await Measurer().MeasureAsync(Forms, path, size: 3, notSyncedAfter: T0, Ct);

        (await _lab.ReadRegisterAsync(Ct)).ShouldBe(before);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).ShouldBeEmpty();
        (await File.ReadAllBytesAsync(path, Ct)).ShouldBe(
            CompanyRegisterSet.FileEncoding.GetBytes(CompanyRegisterSet.Format(runs.Dropped)));
    }

    // K11: the group-1 rows the set does not name are the ones the deletion leaves. Here those are the
    // rows the later run delivered.
    [Fact]
    public async Task Measure_OfTheEstatesSet_CountsTheGroup1RowsOutsideIt()
    {
        await _lab.ResetAsync(Ct);
        var estates = BeginningWith1s(1, 4);
        var redelivered = BeginningWith1s(500_000, 3);
        await _lab.SeedEstatesAsync(estates, redelivered, OrgNrs(1, 5), Ct);
        var path = _lab.WriteSet("estates", estates);

        var outcome = await Measurer().MeasureAsync(Estates, path, size: 4, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Measured);
        outcome.Kind.ShouldBe(CompanyRegisterSetKind.OrgNrBeginningWith1);
        outcome.Matched.ShouldBe(4);
        outcome.MatchedDeregistered.ShouldBe(4);
        outcome.SyncedAfterCutoff.ShouldBe(0);
        outcome.LatestSyncedAt.ShouldBe(T1);
        outcome.BeginningWith1OutsideSet.ShouldBe(3);
    }

    // K9: a file of the other kind is refused whole, before anything is counted.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Measure_RefusesAFileOfTheOtherKind(bool estatesFileGivenAsForms)
    {
        await _lab.ResetAsync(Ct);
        var estates = BeginningWith1s(1, 4);
        var others = OrgNrs(1, 5);
        await _lab.SeedEstatesAsync(estates, BeginningWith1s(500_000, 3), others, Ct);
        var path = estatesFileGivenAsForms ? _lab.WriteSet("set", estates) : _lab.WriteSet("set", others);

        var outcome = await Measurer().MeasureAsync(
            estatesFileGivenAsForms ? Forms : Estates, path, size: estatesFileGivenAsForms ? 4 : 5, notSyncedAfter: T0, Ct);

        outcome.Result.ShouldBe(CompanyRegisterSetResult.Refused);
        outcome.Reason.ShouldBe(CompanyRegisterSetRefusal.SetFileMalformed);
        outcome.BadLines.ShouldBe(estatesFileGivenAsForms ? 4 : 5);
        outcome.Kind.ShouldBe(estatesFileGivenAsForms ? CompanyRegisterSetKind.LegalForms21And22 : CompanyRegisterSetKind.OrgNrBeginningWith1);
        outcome.Matched.ShouldBeNull();
        outcome.BeginningWith1OutsideSet.ShouldBeNull();
    }
}
