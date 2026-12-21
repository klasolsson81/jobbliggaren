using System.Threading.RateLimiting;
using Jobbliggaren.Infrastructure;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// The pace of the calls to SCB. SCB allows five calls per second for each key and answers a key
/// over it with 429, which ends the run. The limiter must therefore never let calls leave together,
/// whatever its average rate is.
/// </summary>
public class ScbRegisterPacingTests
{
    private const int ScbCallsPerSecond = 5;

    [Fact]
    public void ThePace_HoldsOnePermit_SoASecondCallCannotLeaveWithTheFirst()
    {
        using var limiter = new TokenBucketRateLimiter(DependencyInjection.ScbRegisterPacing());

        using var first = limiter.AttemptAcquire();
        using var second = limiter.AttemptAcquire();

        first.IsAcquired.ShouldBeTrue();
        second.IsAcquired.ShouldBeFalse();
    }

    [Fact]
    public void ThePace_StaysInsideScbsQuota_InAnySecond_AndInsideSixCallsInAnyTen()
    {
        var pace = DependencyInjection.ScbRegisterPacing();

        // The most calls a window can hold: the permits in the bucket when it opens, plus what
        // every refill inside it adds.
        int MostCallsWithin(TimeSpan window) =>
            pace.TokenLimit
            + ((int)Math.Ceiling(window / pace.ReplenishmentPeriod) * pace.TokensPerPeriod);

        MostCallsWithin(TimeSpan.FromSeconds(1)).ShouldBeLessThan(ScbCallsPerSecond);
        MostCallsWithin(TimeSpan.FromSeconds(10)).ShouldBeLessThanOrEqualTo(6);
    }

    [Fact]
    public void APacedCall_Waits_AndIsNotRejected()
    {
        var pace = DependencyInjection.ScbRegisterPacing();

        // A run is a few hundred calls issued one at a time, so one waiter is all a run needs; the
        // queue must still be there, or the second call would fail instead of waiting.
        pace.QueueLimit.ShouldBeGreaterThan(0);
        pace.AutoReplenishment.ShouldBeTrue();
    }
}
