using System.ComponentModel.DataAnnotations;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// Unit tests for the deregister-sweep safety gate (ADR 0091). The invariant "a run that cannot vouch
/// for the whole register must NEVER flip the untouched majority to Deregistered" is the sweep's whole
/// point; it is pinned here DB-free.
/// </summary>
public class ScbSweepGateTests
{
    private static ScbRegisterOptions Options(int floorAbsolute = 500_000, double relativeRatio = 0.80) =>
        new() { FloorAbsolute = floorAbsolute, FloorRelativeRatio = relativeRatio };

    private static ScbSyncOutcome Clean() => new();

    private static ScbSyncOutcome Truncated()
    {
        var outcome = new ScbSyncOutcome();
        outcome.MarkTruncatedOrErrored();
        return outcome;
    }

    [Fact]
    public void Decide_Skips_WhenTruncatedOrErrored_EvenAboveFloors()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Truncated(), rowsUpserted: 1_000_000, rowsExcludedByFilter: 0, Options(),
            maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("truncated-or-errored");
    }

    [Theory]
    [InlineData(401, "source-stopped-401")]
    [InlineData(403, "source-stopped-403")]
    [InlineData(429, "source-stopped-429")]
    public void Decide_Skips_WithTheStatusInTheReason_WhenScbStoppedTheRun(int statusCode, string expected)
    {
        // A lapsed key must be readable from the audit row on its own, not folded into the reason
        // every other incomplete run gives.
        var outcome = new ScbSyncOutcome();
        outcome.RecordStoppedByStatus(statusCode);

        var (apply, reason) = ScbSweepGate.Decide(
            outcome, rowsUpserted: 1_000_000, rowsExcludedByFilter: 0, Options(),
            maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe(expected);
    }

    [Fact]
    public void MaxFilterExclusions_IsZero_AsTheMeasuredDevRunSetIt()
    {
        // ADR 0198, Measured values: the filter dropped no row in the run of 2026-12-15. Raising the
        // constant is a reviewed change, and this is where it shows.
        ScbSweepGate.MaxFilterExclusions.ShouldBe(0);
    }

    [Fact]
    public void Decide_NamesTruncation_BeforeTheFilter()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Truncated(), rowsUpserted: 1_000_000, rowsExcludedByFilter: ScbSweepGate.MaxFilterExclusions + 1,
            Options(), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("truncated-or-errored");
    }

    [Fact]
    public void Decide_NamesTheFilter_BeforeTheAbsoluteFloor()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 0, rowsExcludedByFilter: ScbSweepGate.MaxFilterExclusions + 1,
            Options(), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("filter-exclusions-above-threshold");
    }

    [Fact]
    public void Decide_Applies_WhenTheFilterDroppedExactlyTheThreshold()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 1_000_000, rowsExcludedByFilter: ScbSweepGate.MaxFilterExclusions,
            Options(), maxObservedUpserted: null);

        apply.ShouldBeTrue();
        reason.ShouldBeNull();
    }

    [Fact]
    public void Decide_Skips_WhenTheFilterDroppedOneRowMoreThanTheThreshold_EvenAboveBothFloors()
    {
        // The run the floors cannot see: the filter drops part of the register, what is left still
        // clears both floors, and the dropped rows' earlier records would be deregistered.
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 1_000_000, rowsExcludedByFilter: ScbSweepGate.MaxFilterExclusions + 1,
            Options(), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("filter-exclusions-above-threshold");
    }

    [Fact]
    public void Decide_Skips_WhenPersistedRowsAreBelowAbsoluteFloor()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 400_000, rowsExcludedByFilter: 0, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-absolute-floor");
    }

    [Fact]
    public void Decide_Skips_WhenPersistedRowsAreBelowRelativeFloor()
    {
        // Persisted 600k clears the absolute floor but is < 0.80 × prior 1M = 800k.
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 600_000, rowsExcludedByFilter: 0,
            Options(floorAbsolute: 500_000, relativeRatio: 0.80), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-relative-floor");
    }

    [Fact]
    public void Decide_Skips_WhenNothingWasPersisted_AndNoBaselineExists()
    {
        // No prior baseline, so the absolute floor is the only one standing.
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 0, rowsExcludedByFilter: 0, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-absolute-floor");
    }

    [Fact]
    public void Decide_Applies_OnFirstCleanRun_NoPriorBaseline()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 1_000_000, rowsExcludedByFilter: 0, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeTrue();
        reason.ShouldBeNull();
    }

    [Fact]
    public void Decide_Applies_WhenCleanAndAboveBothFloors()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Clean(), rowsUpserted: 950_000, rowsExcludedByFilter: 0,
            Options(floorAbsolute: 500_000, relativeRatio: 0.80), maxObservedUpserted: 1_000_000);

        apply.ShouldBeTrue();
        reason.ShouldBeNull();
    }

    [Fact]
    public void Options_RejectAZeroAbsoluteFloor()
    {
        // With a floor of 0 and no baseline, 0 persisted rows is not below the floor and the sweep
        // would apply. AddScbCompanyRegister validates these annotations at start.
        var options = Options(floorAbsolute: 0);
        var results = new List<ValidationResult>();

        var valid = Validator.TryValidateObject(
            options, new ValidationContext(options), results, validateAllProperties: true);

        valid.ShouldBeFalse();
        results.ShouldContain(r => r.MemberNames.Contains(nameof(ScbRegisterOptions.FloorAbsolute)));
    }
}
