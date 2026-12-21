using Shouldly;

namespace Jobbliggaren.Migrate.UnitTests;

/// <summary>
/// The one text form of a <c>synced_at</c> value (#2403, ADR 0198): six fractional digits, the
/// column's whole precision, and an explicit offset. A stamp printed on one run's line and given back in
/// the next run's variable must be the same instant, so every other shape is refused rather than read.
/// </summary>
public class CompanyRegisterSetTimeTests
{
    // 07:16:09.399899 UTC: a value with all six fractional digits in use.
    private static readonly DateTimeOffset Stamp =
        new DateTimeOffset(2026, 12, 15, 7, 16, 9, TimeSpan.Zero).AddTicks(3_998_990);

    [Fact]
    public void ToText_WritesSixFractionalDigitsAndTheOffset()
    {
        CompanyRegisterSetTime.ToText(Stamp).ShouldBe("2026-12-15T07:16:09.399899+00:00");
    }

    [Fact]
    public void ToText_ThenTryParse_IsTheSameInstant_ToTheMicrosecond()
    {
        CompanyRegisterSetTime.TryParse(CompanyRegisterSetTime.ToText(Stamp), out var read).ShouldBeTrue();

        read.UtcTicks.ShouldBe(Stamp.UtcTicks);
        read.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void ToText_WritesTheInstantInUtc_WhateverItsOffset()
    {
        var local = Stamp.ToOffset(TimeSpan.FromHours(1));

        var text = CompanyRegisterSetTime.ToText(local);

        text.ShouldBe("2026-12-15T07:16:09.399899+00:00");
        CompanyRegisterSetTime.TryParse(text, out var read).ShouldBeTrue();
        read.UtcTicks.ShouldBe(local.UtcTicks);
    }

    [Fact]
    public void TryParse_ReadsAnotherOffset_AsTheInstantItNames()
    {
        CompanyRegisterSetTime.TryParse("2026-12-15T08:16:09.399899+01:00", out var read).ShouldBeTrue();

        read.UtcTicks.ShouldBe(Stamp.UtcTicks);
    }

    [Theory]
    [InlineData("2026-12-15T07:16:09+00:00")]
    [InlineData("2026-12-15T07:16:09.399899Z")]
    [InlineData("2026-12-15")]
    [InlineData("2026-12-15T07:16:09.399899")]
    [InlineData("2026-12-15T07:16:09.39989+00:00")]
    [InlineData("2026-12-15T07:16:09.3998990+00:00")]
    [InlineData("2026-12-15 07:16:09.399899+00:00")]
    [InlineData(" 2026-12-15T07:16:09.399899+00:00")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParse_RefusesEveryOtherShape(string? text)
    {
        CompanyRegisterSetTime.TryParse(text, out _).ShouldBeFalse();
    }
}
