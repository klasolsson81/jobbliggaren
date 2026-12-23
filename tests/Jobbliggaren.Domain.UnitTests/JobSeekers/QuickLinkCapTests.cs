using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.RecentJobSearches;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// ADR 0188 (#2265) — at most six quick links, the junior link included (Klas, 2026-11-20 for three; 2026-12-15, #2424,
/// raised to six).
/// </summary>
public class QuickLinkCapTests
{
    [Fact]
    public void MaxTotal_IsSix()
    {
        QuickLinkCap.MaxTotal.ShouldBe(6);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(true, 4)]
    [InlineData(false, 0)]
    [InlineData(false, 5)]
    public void EnsureRoomForOne_BelowTheCap_Succeeds(bool juniorLinkOn, int markedSearches)
    {
        QuickLinkCap.EnsureRoomForOne(juniorLinkOn, markedSearches).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, 5)]
    [InlineData(false, 6)]
    [InlineData(true, 6)]
    [InlineData(false, 7)]
    public void EnsureRoomForOne_AtOrPastTheCap_IsAConflict(bool juniorLinkOn, int markedSearches)
    {
        var result = QuickLinkCap.EnsureRoomForOne(juniorLinkOn, markedSearches);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("QuickLink.MaxTotal");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
    }

    [Fact]
    public void EnsureRoomForOne_CountsTheJuniorLinkWhileItIsOn()
    {
        QuickLinkCap.EnsureRoomForOne(juniorLinkOn: false, markedSearches: 5).IsSuccess.ShouldBeTrue();
        QuickLinkCap.EnsureRoomForOne(juniorLinkOn: true, markedSearches: 5).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void EnsureRoomForOne_ANegativeCount_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => QuickLinkCap.EnsureRoomForOne(true, -1));
    }

    [Theory]
    [InlineData(new int[0], 1)]
    [InlineData(new[] { 1 }, 2)]
    [InlineData(new[] { 2 }, 1)]
    [InlineData(new[] { 1, 3 }, 2)]
    [InlineData(new[] { 3, 1 }, 2)]
    [InlineData(new[] { 1, 2, 3, 4, 5 }, 6)]
    public void FreeSlot_IsTheLowestSlotNoMarkedSearchHolds(int[] used, int expected)
    {
        QuickLinkCap.FreeSlot(used).ShouldBe(expected);
    }

    [Fact]
    public void FreeSlot_WhenEverySlotIsHeld_IsNull()
    {
        QuickLinkCap.FreeSlot([1, 2, 3, 4, 5, 6]).ShouldBeNull();
    }

    [Fact]
    public void MaxTotal_IsBelowTheRecentSearchCap_SoTheEvictionAlwaysHasAnUnmarkedRow()
    {
        QuickLinkCap.MaxTotal.ShouldBeLessThan(RecentJobSearch.MaxPerSeeker);
    }
}
