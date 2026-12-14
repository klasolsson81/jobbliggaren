using System.ComponentModel.DataAnnotations;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// #560 (ADR 0091) — unit tests for the deregister-sweep safety gate. The invariant "a partial or
/// under-floor run must NEVER flip the untouched majority to Deregistered" is the sweep's whole point;
/// it is pinned here DB-free (parity the JobTech snapshot floor-guard).
/// </summary>
public class ScbSweepGateTests
{
    private static ScbRegisterOptions Options(int floorAbsolute = 500_000, double relativeRatio = 0.80) =>
        new() { FloorAbsolute = floorAbsolute, FloorRelativeRatio = relativeRatio };

    private static ScbSyncOutcome Outcome(int fetched, bool truncated = false)
    {
        var outcome = new ScbSyncOutcome();
        outcome.RecordFetched(fetched);
        if (truncated)
            outcome.MarkTruncatedOrErrored();
        return outcome;
    }

    [Fact]
    public void Decide_Skips_WhenTruncatedOrErrored_EvenAboveFloors()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(1_000_000, truncated: true), rowsUpserted: 1_000_000, Options(),
            maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("truncated-or-errored");
    }

    [Fact]
    public void Decide_Skips_WhenPersistedRowsAreBelowAbsoluteFloor()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(400_000), rowsUpserted: 400_000, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-absolute-floor");
    }

    [Fact]
    public void Decide_Skips_WhenPersistedRowsAreBelowRelativeFloor()
    {
        // Persisted 600k clears the absolute floor but is < 0.80 × prior 1M = 800k.
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(600_000), rowsUpserted: 600_000,
            Options(floorAbsolute: 500_000, relativeRatio: 0.80), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-relative-floor");
    }

    [Fact]
    public void Decide_Skips_WhenTheWholeRegisterWasFetchedAndNothingWasPersisted()
    {
        // The run the fetched-rows floor let through: every row reached the client, the ingest filter
        // dropped all of them, and nothing moved synced_at — so the sweep would have deregistered the
        // entire register. No prior baseline, so the absolute floor is the only one standing.
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(1_170_000), rowsUpserted: 0, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-absolute-floor");
    }

    [Fact]
    public void Decide_Skips_WhenFetchedClearsTheRelativeFloorButPersistedDoesNot()
    {
        // Fetched 1.17M ≥ 0.80 × 1M; persisted 600k is not. The floor reads the persisted count.
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(1_170_000), rowsUpserted: 600_000,
            Options(floorAbsolute: 500_000, relativeRatio: 0.80), maxObservedUpserted: 1_000_000);

        apply.ShouldBeFalse();
        reason.ShouldBe("below-relative-floor");
    }

    [Fact]
    public void Decide_Applies_OnFirstCleanRun_NoPriorBaseline()
    {
        // No prior audit row → maxObservedUpserted null → only the absolute floor applies.
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(1_000_000), rowsUpserted: 1_000_000, Options(floorAbsolute: 500_000),
            maxObservedUpserted: null);

        apply.ShouldBeTrue();
        reason.ShouldBeNull();
    }

    [Fact]
    public void Decide_Applies_WhenCleanAndAboveBothFloors()
    {
        var (apply, reason) = ScbSweepGate.Decide(
            Outcome(950_000), rowsUpserted: 950_000,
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
