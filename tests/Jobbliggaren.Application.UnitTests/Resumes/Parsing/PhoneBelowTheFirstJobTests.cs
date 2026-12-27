using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: from the first job, education or reference on, a phone number is read only from the user's own contact lines. Any
/// other is an employer's, a school's or a referee's, also when it is the first in the CV.
/// </summary>
public class PhoneBelowTheFirstJobTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    [Theory]
    // The user has no number, or writes it in a way that is not read.
    [InlineData("")]
    [InlineData("070.000.00.00")]
    [InlineData("Mobil: 070/0000000")]
    [InlineData("070/000 00 00")]
    // It is taken for a personnummer.
    [InlineData("Mobil: 0101019818")]
    public void Segment_WithNoNumberOfTheUsersThatCanBeRead_ReadsNoOther(string number)
    {
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nErfarenhet\nTestare, Exempel AB, växel 08-465 004 05\n2020 - 2022").ShouldBeNull();
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nUtbildning\nExempelgymnasiet, 08-465 004 05").ShouldBeNull();
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nReferenser\nChef Chefsson, 08-465 004 05").ShouldBeNull();
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt: Chef Chefsson, 08-465 004 05").ShouldBeNull();
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nKarriär\nTestare, Exempel AB\n2020 - 2022\n\nReferens\nChef Chefsson, 08-465 004 05").ShouldBeNull();
    }

    // Nothing but the number itself says that one was passed: no job, no period and no heading that is known. With a date
    // below it the digits are too many for a number.
    [Theory]
    [InlineData("Mobil: 0101019818")]
    [InlineData("Mobil: 0101019818\n1985-01-02")]
    public void Segment_ANumberTakenForAPersonnummer_CountsAsPassed(string number) =>
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nReferens\nChef Chefsson, 08-465 004 05").ShouldBeNull();

    [Theory]
    // The user's own lines last in the CV, under a contact heading or none.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nExempel AB, växel 08-465 004 05\n2019 - 2023\n\nKontakt\n070-000 00 00\ntesta@example.org", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nExempel AB, växel 08-465 004 05\n2019 - 2023\n\nKontakt\ntesta@example.org\n070-000 00 00", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nExempel AB, växel 08-465 004 05\n2019 - 2023\n\nKontakt\ntesta@example.org\n070-222\n22 22", "070-222 22 22")]
    [InlineData("Testa Testsson\nSäljare\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\ntesta@example.org\n070-000 00 00", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare\n\nReferenser\nLämnas på begäran.\n\ntesta@example.org\n070-000 00 00", "070-000 00 00")]
    // The name stands only there.
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nTesta Testsson\ntesta@example.org\n070-000 00 00", "070-000 00 00")]
    // An address that is not made of the name does not say whose the lines are.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nkattis85@example.org\n070-000 00 00", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00\nkattis85@example.org", null)]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nTesta Testsson\nkattis85@example.org\n070-000 00 00", null)]
    // Right above the address, and right below other text, the number may belong to the text.
    [InlineData("Testa Testsson\nSäljare\n\nUtbildning\nExempelgymnasiet\n08-465 004 05\ntesta@example.org", null)]
    [InlineData("Testa Testsson\nSäljare\n\nUtbildning\nExempelgymnasiet\n\n08-465 004 05\ntesta@example.org", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nVan vid lagarbete.\n08-465 004 05\ntesta@example.org", null)]
    // Under the references a name and an address made of it are a referee's.
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nReferenser\nExempel AB\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nReferenser\nChef Chefsson\n\ntesta@example.org\n08-465 004 05", null)]
    // A job at the user's own name, in a CV without an address.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTesta Testsson\n08-465 004 05\n2020 - 2022", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTesta Testsson\nTel: 08-465 004 05\n\nUtbildning\nExempelgymnasiet", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nUtbildning\nTesta Testsson\n08-465 004 05", null)]
    // Below the user's address: another address, other text, a period, and a number with other digits beside it.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nchef@example.com\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nA.Andersson\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n01-2020 - 02-2021\n08-465 004 05\nTel: 010-111 11 11", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n08-000 00 00 1985", null)]
    public void Segment_BelowTheFirstJob_ReadsOnlyTheUsersOwnContactLines(string cv, string? expected) => Phone(cv).ShouldBe(expected);

    // The number may be a contact person's.
    [Theory]
    // No name at the top: a contact person above another job, below the references, or on the heading's own line.
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05\n\n2017 - 2019\nSäljare, Exempel Två AB")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05\n\nSäljare, Exempel Två AB\n2017 - 2019")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05\n\nUtbildning\nExempelgymnasiet")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nReferenser\nExempel AB\n\nSpråk\nSvenska\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt: Chef Chefsson\nchef@example.org\n08-465 004 05")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05\n1985")]
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05\n010-111 11 11")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05")]
    // The address of an employer, a school or a referee who shares one of the user's names.
    [InlineData("Testa Testsson\n\nErfarenhet\nVerkstaden i Göteborg\n\ntestsson@example.org\n08-465 004 05\n\nUtbildning\nExempelgymnasiet")]
    [InlineData("Testa Testsson\n\nErfarenhet\nVerkstaden i Göteborg\ntestsson@example.org\n08-465 004 05\n2020 - 2022")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\ntestsson@example.org\n08-465 004 05\n2017 - 2019\nSäljare, Exempel Två AB")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n\ntestsson@example.org\n08-465 004 05\n\nUtbildning\nExempelgymnasiet")]
    [InlineData("Testa Testsson\n\nReferenser\ntestsson@example.org\n08-465 004 05")]
    // The name stands after the number.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n08-465 004 05 Chef Chefsson")]
    // Under other headings above the first job.
    [InlineData("Testa Testsson\ntesta@example.org\n\nUppdrag\nKonsult hos Exempel AB, 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nProjekt\nExempel AB, 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nKurser\nExempel AB, 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nIdeellt engagemang\nExempelföreningen, 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    public void Segment_ANumberThatMayBeAContactPersons_IsNotRead(string cv) => Phone(cv).ShouldBeNull();

    [Theory]
    // After a number that cannot be read: a date without marks, half a number, and one more digit than a number has.
    [InlineData("+358 40 111 1111\n412 58 Hägersten\ntesta@example.org\n02031985", null)]
    [InlineData("+358 40 111 1111\n850312\nMobil: 070-111 11\ntesta@example.org", null)]
    // The second half of a number, with a gap or a bracket at the mark.
    [InlineData("070 / 000 00 00\ntesta@example.org", null)]
    [InlineData("070/ 000 00 00\ntesta@example.org", null)]
    [InlineData("(070)/000 00 00\ntesta@example.org", null)]
    [InlineData("070, 000 00 00\ntesta@example.org", null)]
    // The end of a user name, and a word for a phone number written the same way.
    [InlineData("testa@example.org\nLinkedIn\ntesta-012345678", null)]
    [InlineData("LinkedIn\ntesta-012345678 | 08-465 004 05", null)]
    [InlineData("Tel-070-000 00 00\ntesta@example.org", "070-000 00 00")]
    [InlineData("Tel.070-000 00 00\ntesta@example.org", "070-000 00 00")]
    // A whole number after a mark is one of its own.
    [InlineData("1990/070-000 00 00\ntesta@example.org", "070-000 00 00")]
    [InlineData("Exempelgatan 1, 070-000 00 00\ntesta@example.org", "070-000 00 00")]
    public void Segment_DigitsThatAreNoWholeNumber_AreNotRead(string lines, string? expected) =>
        Phone($"Testa Testsson\n{lines}\n\nReferenser\nChef Chefsson, 08-465 004 05").ShouldBe(expected);

    [Theory]
    // The first number may be cut off, so it is not read, and the next one stands in the same lines.
    [InlineData("Mobil: 070-000 00 00", "070-000 00 00")]
    // Written like the end of an address, and a name.
    [InlineData("A.Andersson\n08-465 004 05", null)]
    [InlineData("Anna Andersson\n08-465 004 05", null)]
    public void Segment_BelowAnOwnNumberThatIsNotRead_TheNextIsReadOnlyInTheSameLines(string below, string? expected) =>
        Phone($"Testa Testsson\ntesta@example.org\n+358 40 000 0000\n1985\n{below}").ShouldBe(expected);

    [Fact]
    public void InEveryLayoutWithNoNumberOfTheUsers_NoneIsRead() =>
        PhoneNumberLayouts.Counts(PhoneNumberLayouts.WithNoNumberOfTheUsers(), Phone).ShouldBe(["1650 × none"]);

    [Fact]
    public void InEveryLayoutWithTheContactLinesLast_TheCountsAreExact() =>
        PhoneNumberLayouts.WithTheContactLinesLast().GroupBy(one => one.Name, one => one.Layout)
            .Select(cv => $"{cv.Key}: {string.Join(", ", PhoneNumberLayouts.Counts(cv, Phone))}")
            .ShouldBe(
            [
                "known heading, number below its address: 1404 × none, 1446 × the user's own",
                "known heading, number below another address: 2850 × none",
                "known heading, number above its address: 2491 × none, 359 × the user's own",
                "known heading, number above another address: 2802 × none, 48 × the user's own",
                "unknown heading, number below another address: 2850 × none",
                "unknown heading, number above its address: 2809 × none, 41 × the user's own",
                "unknown heading, number above another address: 2809 × none, 41 × the user's own",
                "no other number, its address: 1404 × none, 1446 × the user's own",
                "no other number, another address: 2850 × none",
                "no other number, name under the heading: 1652 × none, 1198 × the user's own",
                "no other number, name and another address under the heading: 2850 × none",
                "last under references, below its address: 2850 × none",
                "last under references, above its address: 2850 × none",
                "last under an education, below its address: 1492 × none, 1358 × the user's own",
                "last under an education, above its address: 2809 × none, 41 × the user's own",
                "last under an education, blank line, above its address: 2809 × none, 41 × the user's own",
                "last under an education, below another address: 2850 × none",
                "last under an education, no address: 2850 × none",
            ]);

    private string? Phone(string cv) => _sut.Segment(cv).Content.Contact.Phone;
}
