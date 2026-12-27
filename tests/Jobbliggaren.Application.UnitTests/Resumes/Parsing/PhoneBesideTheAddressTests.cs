using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2556: a phone number that is broken right above the address's own line, with the rest of it on that line.</summary>
public class PhoneBesideTheAddressTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    // The number above the address's own line goes on in it, before the address. Half a number is never read.
    [Theory]
    [InlineData("Testa Testsson\n+358 40 000\n0000 | testa@example.se", null)]
    [InlineData("Testa Testsson\n08-222 222\n22 | testa@example.se", null)]
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n+358 40 000\n0000 | testa@example.se", null)]
    [InlineData("Testa Testsson\nlinkedin.com/in/testa-01234567\n+358 40 000 0000\n08-465 004 05 | Referens | testa@example.se", "+358 40 000 0000")]
    public void Segment_ANumberThatGoesOnBesideTheAddress_IsNotCutInTwo(string cv, string? expected) =>
        _sut.Segment(cv).Content.Contact.Phone.ShouldBe(expected);
}
