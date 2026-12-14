using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Unit tests for the run recorder the SCB source writes and the orchestrator reads (ADR 0091). The
/// latch is what keeps the deregister sweep from running on a partial extract, so every cause is
/// pinned, and so is the fact that nothing clears it.
/// </summary>
public class ScbSyncOutcomeTests
{
    [Fact]
    public void ANewOutcome_IsCleanAndEmpty()
    {
        var outcome = new ScbSyncOutcome();

        outcome.TruncatedOrErrored.ShouldBeFalse();
        outcome.StoppedByStatusCode.ShouldBeNull();
        outcome.TotalRowsFetched.ShouldBe(0);
        outcome.PagesFetched.ShouldBe(0);
        outcome.LegalFormsCounted.ShouldBe(0);
        outcome.LegalFormsTraversed.ShouldBe(0);
        outcome.LegalForms.ShouldBeEmpty();
    }

    [Fact]
    public void AFormWhoseRowsEqualItsCount_ReconcilesAndLeavesTheRunClean()
    {
        var outcome = new ScbSyncOutcome();
        outcome.RecordLegalFormCounted("84", 7);
        outcome.RecordPageFetched("84", 5);
        outcome.RecordPageFetched("84", 2);

        outcome.RecordLegalFormTraversed("84").ShouldBeTrue();

        outcome.TruncatedOrErrored.ShouldBeFalse();
        outcome.ReconciliationGaps.ShouldBe(0);
        outcome.PagesFetched.ShouldBe(2);
        outcome.TotalRowsFetched.ShouldBe(7);
        outcome.LegalFormsTraversed.ShouldBe(1);
        outcome.LegalForms.ShouldBe([new ScbLegalFormTally("84", 7, 7)]);
    }

    [Theory]
    [InlineData(7, 6)] // a row short
    [InlineData(7, 8)] // a row over
    public void AFormWhoseRowsDifferFromItsCount_IsAGap_AndLatches(int count, int rows)
    {
        var outcome = new ScbSyncOutcome();
        outcome.RecordLegalFormCounted("84", count);
        outcome.RecordPageFetched("84", rows);

        outcome.RecordLegalFormTraversed("84").ShouldBeFalse();

        outcome.ReconciliationGaps.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public void AnEmptyForm_ReconcilesWithoutAPage()
    {
        var outcome = new ScbSyncOutcome();
        outcome.RecordLegalFormCounted("88", 0);

        outcome.RecordLegalFormTraversed("88").ShouldBeTrue();

        outcome.TruncatedOrErrored.ShouldBeFalse();
    }

    [Fact]
    public void LegalForms_AreReportedInTheOrderTheyWereCounted_ExcludedFormsIncluded()
    {
        var outcome = new ScbSyncOutcome();
        outcome.RecordLegalFormCounted("49", 600_000);
        outcome.RecordLegalFormCounted("10", 400_000);
        outcome.RecordLegalFormCounted("84", 21);

        outcome.LegalFormsCounted.ShouldBe(3);
        outcome.LegalForms.Select(form => form.Code).ShouldBe(["49", "10", "84"]);
        outcome.LegalForms.ShouldAllBe(form => form.RowsFetched == 0);
    }

    [Fact]
    public void AFormTraversedBeforeItWasCounted_IsAProgrammingError()
    {
        var outcome = new ScbSyncOutcome();

        Should.Throw<InvalidOperationException>(() => outcome.RecordPageFetched("84", 5));
        Should.Throw<InvalidOperationException>(() => outcome.RecordLegalFormTraversed("84"));
    }

    [Fact]
    public void AFailedForm_IsCounted_AndLatches()
    {
        var outcome = new ScbSyncOutcome();

        outcome.RecordLegalFormFailed();
        outcome.RecordLegalFormFailed();

        outcome.FailedLegalFormCount.ShouldBe(2);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public void AnUnreadableRow_IsCounted_AndLatches()
    {
        var outcome = new ScbSyncOutcome();

        outcome.RecordUnreadableRow();

        outcome.UnreadableRows.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public void AMisroutedRow_IsCounted_AndLatches()
    {
        var outcome = new ScbSyncOutcome();

        outcome.RecordMisroutedRow();

        outcome.MisroutedRows.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public void AStoppingStatus_IsKept_Latches_AndIsNotOverwrittenByALaterOne()
    {
        var outcome = new ScbSyncOutcome();

        outcome.RecordStoppedByStatus(401);
        outcome.RecordStoppedByStatus(429);

        outcome.StoppedByStatusCode.ShouldBe(401);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public void TheLatch_IsNeverClearedByLaterCleanWork()
    {
        var outcome = new ScbSyncOutcome();
        outcome.MarkTruncatedOrErrored();

        outcome.RecordLegalFormCounted("84", 5);
        outcome.RecordPageFetched("84", 5);
        outcome.RecordLegalFormTraversed("84").ShouldBeTrue();

        outcome.TruncatedOrErrored.ShouldBeTrue();
    }
}
