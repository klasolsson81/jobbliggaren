using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister.Purge;

/// <summary>
/// The three decisions of the set operations (#2403, ADR 0198), DB-free: when an export writes the set,
/// when a deletion goes on, and when what a DELETE reported is not what was counted. The expected count
/// is the operator's, and it is exact: one row more or one row fewer refuses.
/// </summary>
public class CompanyRegisterSetGateTests
{
    private const int Expected = 8;

    [Fact]
    public void RefuseExport_GoesOn_WhenTheSelectedRowsAreExactlyTheExpectedCount_AndNoneIsActive()
    {
        CompanyRegisterSetGate.RefuseExport(selected: Expected, selectedActive: 0, Expected).ShouldBeNull();
    }

    [Theory]
    [InlineData(Expected + 1)]
    [InlineData(Expected - 1)]
    [InlineData(0)]
    public void RefuseExport_Refuses_WhenTheSelectedRowsDifferFromTheExpectedCount(int selected)
    {
        CompanyRegisterSetGate.RefuseExport(selected, selectedActive: 0, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
    }

    [Fact]
    public void RefuseExport_Refuses_WhenOneSelectedRowIsActive_AndTheCountMatches()
    {
        CompanyRegisterSetGate.RefuseExport(selected: Expected, selectedActive: 1, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.ActiveRowsInSelection);
    }

    [Fact]
    public void RefuseExport_NamesTheCount_BeforeTheActiveRows()
    {
        CompanyRegisterSetGate.RefuseExport(selected: Expected + 1, selectedActive: 1, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
    }

    // K10: "not synced after the cutoff" means "no later run delivered the row" only when a run later
    // than the cutoff exists.
    [Fact]
    public void RefuseExportCutoff_GoesOn_WhenTheCutoffIsEarlierThanTheLatestSync()
    {
        var latest = new DateTimeOffset(2026, 12, 15, 16, 29, 14, TimeSpan.Zero);

        CompanyRegisterSetGate.RefuseExportCutoff(latest.AddTicks(-10), latest).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(864_000_000_000)]
    public void RefuseExportCutoff_Refuses_WhenTheCutoffIsNotEarlierThanTheLatestSync(long ticksPastLatest)
    {
        var latest = new DateTimeOffset(2026, 12, 15, 16, 29, 14, TimeSpan.Zero);

        CompanyRegisterSetGate.RefuseExportCutoff(latest.AddTicks(ticksPastLatest), latest)
            .ShouldBe(CompanyRegisterSetRefusal.CutoffNotBeforeLatestSync);
    }

    [Fact]
    public void RefuseExportCutoff_Refuses_WhenTheTableHasNoSyncAtAll()
    {
        CompanyRegisterSetGate.RefuseExportCutoff(DateTimeOffset.MinValue, latestSyncedAt: null)
            .ShouldBe(CompanyRegisterSetRefusal.CutoffNotBeforeLatestSync);
    }

    [Fact]
    public void RefuseDelete_GoesOn_WhenTheMatchedRowsAreExactlyTheExpectedCount_AndNoneWasSyncedAfterTheCutoff()
    {
        CompanyRegisterSetGate.RefuseDelete(matched: Expected, syncedAfterCutoff: 0, Expected).ShouldBeNull();
    }

    [Theory]
    [InlineData(Expected + 1)]
    [InlineData(Expected - 1)]
    [InlineData(0)]
    public void RefuseDelete_Refuses_WhenTheMatchedRowsDifferFromTheExpectedCount(int matched)
    {
        CompanyRegisterSetGate.RefuseDelete(matched, syncedAfterCutoff: 0, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.CountDiffersFromExpected);
    }

    // A set row a later run fetched again is no longer a row of the dropped forms, and the count matching
    // does not make it one.
    [Theory]
    [InlineData(Expected)]
    [InlineData(Expected - 1)]
    public void RefuseDelete_Refuses_OnOneRowSyncedAfterTheCutoff_BeforeLookingAtTheCount(int matched)
    {
        CompanyRegisterSetGate.RefuseDelete(matched, syncedAfterCutoff: 1, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.RowsSyncedAfterCutoff);
    }

    [Fact]
    public void RefuseDeleted_GoesOn_WhenTheDeleteAffectedTheExpectedCount_AndItsStatusesAddUpToIt()
    {
        CompanyRegisterSetGate.RefuseDeleted(affected: Expected, active: 1, deregistered: Expected - 1, Expected)
            .ShouldBeNull();
    }

    [Theory]
    [InlineData(Expected + 1)]
    [InlineData(Expected - 1)]
    public void RefuseDeleted_Refuses_WhenTheDeleteAffectedOtherThanTheExpectedCount(int affected)
    {
        CompanyRegisterSetGate.RefuseDeleted(affected, active: 0, deregistered: affected, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.AffectedDiffersFromExpected);
    }

    [Theory]
    [InlineData(0, Expected - 1)]
    [InlineData(1, Expected)]
    public void RefuseDeleted_Refuses_WhenTheTwoStatusesDoNotAddUpToWhatWasAffected(int active, int deregistered)
    {
        CompanyRegisterSetGate.RefuseDeleted(affected: Expected, active, deregistered, Expected)
            .ShouldBe(CompanyRegisterSetRefusal.AffectedDiffersFromExpected);
    }
}
