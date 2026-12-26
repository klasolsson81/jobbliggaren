using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.Resumes;

/// <summary>#2356: the one check for a personnummer in a link. The personnummer is the published test number.</summary>
public class ProfileLinkScanTests
{
    [Fact]
    public void AMatch_HoldsNothingOfTheLink_AndSaysWhatKindItIs()
    {
        var match = ProfileLinkScan.FindPersonnummer("https://example.com/811218%2D9876").ShouldHaveSingleItem();

        match.Kind.ShouldBe(PersonnummerKind.Personnummer);
        match.Masked.ShouldAllBe(c => c == '*');
    }

    [Theory]
    [InlineData("linkedin.com/in/testa-testsson-12345678")]
    [InlineData("LinkedIn: testa-0701740605")]
    [InlineData("https://example.com/811218a9876")] // a letter between
    [InlineData("https://example.com/811218-9875")] // the check digit is wrong
    [InlineData("https://example.com/1198112189876")] // one longer number
    [InlineData("https://example.com/2024/05/12")]
    [InlineData("")]
    public void OtherNumbers_AreNoPersonnummer(string link) => ProfileLinkScan.FindPersonnummer(link).ShouldBeEmpty();

    // The deepest nesting a link within the limit has room for is followed to its end.
    [Fact]
    public void AnEscapeOfAnEscape_IsFollowedToItsEnd()
    {
        const string start = "https://example.com/811218%";
        var escapes = string.Concat(Enumerable.Repeat("25", (PersonalInfo.MaxLinkLength - start.Length - 6) / 2));
        var link = $"{start}{escapes}2D9876";

        link.Length.ShouldBeLessThanOrEqualTo(PersonalInfo.MaxLinkLength);
        ProfileLinkScan.FindPersonnummer(link).Count.ShouldBe(1);
    }

    // A safety net. The reader and the validators refuse a longer link before they ask.
    [Fact]
    public void ALinkOverTheLimit_IsDecodedOnce()
    {
        ProfileLinkScan.Readings("%" + string.Concat(Enumerable.Repeat("25", 500_000))).Count().ShouldBe(2);
    }
}
