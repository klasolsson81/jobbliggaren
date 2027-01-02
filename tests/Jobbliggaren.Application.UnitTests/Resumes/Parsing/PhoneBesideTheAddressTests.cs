using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2556: a phone number right above a line that opens with digits. They may be the rest of it, or something else.</summary>
public class PhoneBesideTheAddressTests
{
    private const string Jobs = "\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nReferenser\nChef Chefsson, 08-465 004 05";

    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    // Nothing but digits beside the address may be the rest of the number, so the first half is not taken for a whole one.
    [Theory]
    [InlineData("Testa Testsson\n+358 40 000\n0000 | testa@example.se")]
    [InlineData("Testa Testsson\n+358 40 000\n 0000 | testa@example.se")]
    [InlineData("Testa Testsson\n+358 40 000\n- 0000 | testa@example.se")]
    [InlineData("Testa Testsson\n08-222 222\n22 | testa@example.se")]
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n+358 40 000\n0000 | testa@example.se")]
    // A known limit: nor is a whole number from another country read above such an item.
    [InlineData("Testa Testsson\n+358 40 000 0000\n1985 | testa@example.se")]
    public void Segment_AboveNothingButDigitsBesideTheAddress_ReadsNoNumber(string cv) => Phone(cv + Jobs).ShouldBeNull();

    // Digits with something else after them are no rest of a number.
    [Theory]
    [InlineData("+48 000 000 000", "412 58 Göteborg, Sverige")]
    [InlineData("+48 000 000 000", "412 58 Göteborg | B-körkort")]
    [InlineData("+48 000 000 000", "412 58 Göteborg")]
    [InlineData("+47 000 00 000", "0150 Oslo")]
    [InlineData("+47 000 00 000", "38 år")]
    [InlineData("+358 40 000 0000", "5 års erfarenhet")]
    [InlineData("+358 40 000 0000", "08-465 004 05 | Referens")]
    [InlineData("08-000 00 00", "3D-grafiker")]
    [InlineData("08-000 00 00", "2 barn")]
    [InlineData("08-000 000", "12 B Exempelgatan")]
    [InlineData("+46 8 000 00 00", "3D-grafiker")]
    public void Segment_AboveAnItemThatOpensWithDigits_ReadsTheNumber(string number, string item)
    {
        Phone($"Testa Testsson\n{number}\n{item} | testa@example.se{Jobs}").ShouldBe(number);
        Phone($"Testa Testsson\nlinkedin.com/in/testa-01234567\n{number}\n{item} | testa@example.se{Jobs}").ShouldBe(number);
    }

    [Theory]
    [InlineData("Testa Testsson\n08-000 00 00\n3D-artist | testa@example.se", "08-000 00 00")]
    [InlineData("Testa Testsson\nlinkedin.com/in/testa-01234567\n08-000 00 00\n3D-artist | testa@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-000 00 00")]
    // A postal address on a line of its own, in a place that is known. "Privat" is none.
    [InlineData("Testa Testsson\n+48 000 000 000\n412 58 Göteborg\ntesta@example.se" + Jobs, "+48 000 000 000")]
    [InlineData("Testa Testsson\n+358 40 000\n222 22 Privat\ntesta@example.se" + Jobs, null)]
    // The user's number is not read, and the referee's is not read instead.
    [InlineData("Testa Testsson\n+358 40 000 0000\n1985\ntesta@example.se" + Jobs, null)]
    [InlineData("Testa Testsson\n+358 40 000 0000\n0150 Oslo\ntesta@example.se" + Jobs, null)]
    [InlineData("Testa Testsson\n+48 000 000 000\n412 58\ntesta@example.se" + Jobs, null)]
    [InlineData("Testa Testsson\ntesta@example.se\n070-000 00 00 08-000 00 00" + Jobs, null)]
    // Known limits: the rest has seven digits, or a bracket before it.
    [InlineData("Testa Testsson\n+49 170 000\n2222222 | testa@example.se", "+49 170 000")]
    [InlineData("Testa Testsson\n+358 40 000\n(0000 | testa@example.se", "+358 40 000")]
    public void Segment_AboveALineThatOpensWithDigits(string cv, string? expected) => Phone(cv).ShouldBe(expected);

    [Fact]
    public void AboveWhatStandsBesideTheAddress_TheCountsAreExact() =>
        PhoneNumberLayouts.Counts(PhoneNumberLayouts.AboveWhatStandsBesideTheAddress(), Phone)
            .ShouldBe(["1124 × none", "1156 × the user's own"]);

    private string? Phone(string cv) => _sut.Segment(cv).Content.Contact.Phone;
}
