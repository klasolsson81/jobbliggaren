using Jobbliggaren.Infrastructure.CompanyRegister.Purge;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Shouldly;
using static Jobbliggaren.Worker.IntegrationTests.CompanyRegister.CompanyRegisterSetLab;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// The two sets on one table, in the order the procedure runs them in dev (#2403, ADR 0198 Amendment
/// 2026-12-15 point 6 and (2)): export, measure, delete and measure the rows of legal forms 21 and 22,
/// then the same for the estates. The second set's export runs on the table the first deletion left,
/// and afterwards the table holds exactly the rows of neither set.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public sealed class CompanyRegisterSetDevOrderTests(WorkerTestFixture fixture) : IDisposable
{
    private readonly CompanyRegisterSetLab _lab = new(fixture);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _lab.Dispose();

    [Fact]
    public async Task TheFormsSetThenTheEstatesSet_LeaveExactlyTheRowsOfNeither()
    {
        await _lab.ResetAsync(Ct);
        var runs = await _lab.SeedThreeRunsAsync(forms: 5, estates: 4, redelivered: 3, kept: 2, Ct);
        var exporter = new CompanyRegisterSetExporter(_lab.ConnectionString);
        var measurer = new CompanyRegisterSetMeasurer(_lab.ConnectionString);
        var deleter = new CompanyRegisterSetDeleter(_lab.ConnectionString);
        var formsPath = _lab.PathFor("forms");
        var estatesPath = _lab.PathFor("estates");
        const CompanyRegisterSetKind forms = CompanyRegisterSetKind.LegalForms21And22;
        const CompanyRegisterSetKind estates = CompanyRegisterSetKind.OrgNrBeginningWith1;

        // Legal forms 21 and 22: the rows that still carry the stamp of the last run that fetched them.
        var exportedForms = await exporter.ExportStampedAsync(T1, expectedCount: 5, formsPath, Ct);
        exportedForms.Result.ShouldBe(CompanyRegisterSetResult.Exported);
        CompanyRegisterSet.Read(formsPath, 5, forms).Set.ShouldNotBeNull().OrganizationNumbers.ShouldBe(runs.Forms);

        var formsBefore = await measurer.MeasureAsync(forms, formsPath, 5, T1, Ct);
        formsBefore.Matched.ShouldBe(5);
        formsBefore.MatchedDeregistered.ShouldBe(5);
        formsBefore.SyncedAfterCutoff.ShouldBe(0);
        formsBefore.BeginningWith1OutsideSet.ShouldBeNull();

        var deletedForms = await deleter.DeleteAsync(forms, formsPath, 5, expectedCount: 5, T1, Ct);
        deletedForms.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        deletedForms.RowsDeleted.ShouldBe(5);

        (await measurer.MeasureAsync(forms, formsPath, 5, T1, Ct)).Matched.ShouldBe(0);

        // The estates: the group-1 rows no later run delivered.
        var exportedEstates = await exporter.ExportBeginningWith1Async(T1, expectedCount: 4, estatesPath, Ct);
        exportedEstates.Result.ShouldBe(CompanyRegisterSetResult.Exported);
        exportedEstates.LatestSyncedAt.ShouldBe(T2);
        CompanyRegisterSet.Read(estatesPath, 4, estates).Set.ShouldNotBeNull().OrganizationNumbers.ShouldBe(runs.Estates);

        var estatesBefore = await measurer.MeasureAsync(estates, estatesPath, 4, T1, Ct);
        estatesBefore.Matched.ShouldBe(4);
        estatesBefore.MatchedDeregistered.ShouldBe(4);
        estatesBefore.SyncedAfterCutoff.ShouldBe(0);
        estatesBefore.BeginningWith1OutsideSet.ShouldBe(runs.Redelivered.Length);

        var deletedEstates = await deleter.DeleteAsync(estates, estatesPath, 4, expectedCount: 4, T1, Ct);
        deletedEstates.Result.ShouldBe(CompanyRegisterSetResult.Deleted);
        deletedEstates.RowsDeleted.ShouldBe(4);

        var estatesAfter = await measurer.MeasureAsync(estates, estatesPath, 4, T1, Ct);
        estatesAfter.Matched.ShouldBe(0);
        estatesAfter.BeginningWith1OutsideSet.ShouldBe(runs.Redelivered.Length);

        // Exactly the rows of neither set are left, each as the last run left it.
        var left = await _lab.ReadRegisterAsync(Ct);
        left.Select(row => row.OrganizationNumber).ShouldBe([.. runs.Redelivered, .. runs.Kept]);
        left.ShouldAllBe(row => row.Status == "Active" && row.SyncedAt == T2);
        (await _lab.ReadDeletionAuditRowsAsync(Ct)).Count.ShouldBe(2);
    }
}
