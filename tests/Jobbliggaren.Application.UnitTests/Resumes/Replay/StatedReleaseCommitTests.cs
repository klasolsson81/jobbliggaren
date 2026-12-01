using Jobbliggaren.Application.Resumes.Replay;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

public class StatedReleaseCommitTests
{
    [Theory]
    [InlineData("d932366", "d932366")]
    [InlineData("D93236624", "d93236624")]
    [InlineData("  d93236624\n", "d93236624")]
    [InlineData("d93236624f16229f9abdad935316fa05c7d4bf6d", "d93236624f16229f9abdad935316fa05c7d4bf6d")]
    public void TryParse_SevenToFortyHexCharacters_IsKeptInLowerCase(string raw, string expected)
    {
        StatedReleaseCommit.TryParse(raw, out var commit).ShouldBeTrue();

        commit!.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("d93236")]
    [InlineData("d93236624f16229f9abdad935316fa05c7d4bf6d5")]
    [InlineData("d9323662g")]
    [InlineData("d932 3662")]
    [InlineData("d9323662\nd9323662")]
    [InlineData("d93236624; rm -rf /")]
    [InlineData("１２３４５６７")]
    public void TryParse_AnythingElse_IsRefused(string? raw)
    {
        StatedReleaseCommit.TryParse(raw, out var commit).ShouldBeFalse();

        commit.ShouldBeNull();
    }
}
