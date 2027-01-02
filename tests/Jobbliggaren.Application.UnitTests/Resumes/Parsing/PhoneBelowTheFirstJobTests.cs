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

    // Nothing but the number itself says that one was passed: no job, no period, no heading that is known, and no word or name
    // for another. With a date below it the digits are too many for a number.
    [Theory]
    [InlineData("Mobil: 0101019818")]
    [InlineData("Mobil: 0101019818\n1985-01-02")]
    public void Segment_ANumberTakenForAPersonnummer_CountsAsPassed(string number) =>
        Phone($"Testa Testsson\ntesta@example.org\n{number}\n\nExempel\n08-465 004 05").ShouldBeNull();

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
    // Right above the address and right below a school, the number may be the school's. Apart from it, it is the user's.
    [InlineData("Testa Testsson\nSäljare\n\nUtbildning\nExempelgymnasiet\n08-465 004 05\ntesta@example.org", null)]
    [InlineData("Testa Testsson\nSäljare\n\nUtbildning\nExempelgymnasiet\n\n08-465 004 05\ntesta@example.org", "08-465 004 05")]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nVan vid lagarbete.\n08-465 004 05\ntesta@example.org", null)]
    // Under the references a name and an address made of it are a referee's, and an address made of the user's name is the user's.
    [InlineData("Erfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nReferenser\nExempel AB\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nReferenser\nChef Chefsson\n\ntesta@example.org\n08-465 004 05", "08-465 004 05")]
    // A job at the user's own name, in a CV without an address.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTesta Testsson\n08-465 004 05\n2020 - 2022", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTesta Testsson\nTel: 08-465 004 05\n\nUtbildning\nExempelgymnasiet", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nUtbildning\nTesta Testsson\n08-465 004 05", null)]
    // Below the user's address: another person's address or name says that the number is another's, and a period or a year does not.
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n\nchef@example.com\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nA.Andersson\n08-465 004 05", null)]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n01-2020 - 02-2021\n08-465 004 05\nTel: 010-111 11 11", "010-111 11 11")]
    [InlineData("Testa Testsson\nSäljare\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n08-000 00 00 1985", "08-000 00 00")]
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
                "known heading, number below its address: 1440 × none, 1410 × the user's own",
                "known heading, number below another address: 2850 × none",
                "known heading, number above its address: 1599 × none, 1251 × the user's own",
                "known heading, number above another address: 2787 × none, 63 × the user's own",
                "unknown heading, number below another address: 2850 × none",
                "unknown heading, number above its address: 1789 × none, 1061 × the user's own",
                "unknown heading, number above another address: 2787 × none, 63 × the user's own",
                "no other number, its address: 1440 × none, 1410 × the user's own",
                "no other number, another address: 2850 × none",
                "no other number, name under the heading: 1866 × none, 984 × the user's own",
                "no other number, name and another address under the heading: 2850 × none",
                "last under references, below its address: 1488 × none, 1362 × the user's own",
                "last under references, above its address: 1769 × none, 1081 × the user's own",
                "last under an education, below its address: 1488 × none, 1362 × the user's own",
                "last under an education, above its address: 1785 × none, 1065 × the user's own",
                "last under an education, blank line, above its address: 1769 × none, 1081 × the user's own",
                "last under an education, below another address: 2850 × none",
                "last under an education, no address: 2850 × none",
            ]);

    [Theory]
    // A heading with a mark or spaces in it, over a job without a period.
    [InlineData("Säljare\n\n\u2022 Erfarenhet\nTestare\nKontoret\n08-465 004 05", null)]
    [InlineData("Säljare\n\nE R F A R E N H E T\nTestare\nKontoret\n08-465 004 05", null)]
    // Under another heading that the import knows: other words on the line, and another name above it.
    [InlineData("Säljare\n\nÖvrigt\nBra att veta\nChef Chefsson\n08-465 004 05", null)]
    [InlineData("Säljare\n\nKontakt Anna Andersson\n08-465 004 05", null)]
    // A word before another's name, and a company or somebody else on the line above.
    [InlineData("Säljare\nRing Anna på 08-465 004 05", null)]
    [InlineData("Säljare\nMin kontakt Anna Andersson på 08-465 004 05", null)]
    [InlineData("Säljare\nTel Anna Andersson 08-465 004 05", null)]
    [InlineData("Säljare\nExempel AB\n08-465 004 05", null)]
    [InlineData("Säljare, Exempel AB (Anna Andersson)\n08-465 004 05", null)]
    // The number may end in two places.
    [InlineData("08-000 00 00 1 2", null)]
    // The user's own name after such a word, or a title before a word for a phone number.
    [InlineData("Ring Testa på 070-000 00 00", "070-000 00 00")]
    [InlineData("Undersköterska Tel: 070-000 00 00", "070-000 00 00")]
    // Under a contact heading the words above that heading say nothing.
    [InlineData("Säljare\n\nProfil\nReferenser lämnas\n\nKontakt\n070-000 00 00", "070-000 00 00")]
    // A job with a period right below the user's own lines.
    [InlineData("070-000 00 00\nTestare på Kontoret\n2020 - 2022", "070-000 00 00")]
    [InlineData("Säljare\n\n070-000 00 00\nTestare på Kontoret\n2020 - 2022", "070-000 00 00")]
    // Other digits on the line.
    [InlineData("070-000 00 00 412 58 Göteborg", "070-000 00 00")]
    [InlineData("Lgh 0903 070-000 00 00", "070-000 00 00")]
    [InlineData("070-000 00 00 - 412 58 Göteborg", "070-000 00 00")]
    // Where a foreign number ends cannot be told.
    [InlineData("+47 00 00 00 00 412 58 Göteborg", null)]
    [InlineData("+47 000 00 000 412 58 Göteborg", null)]
    [InlineData("+47 00 00 00 00, 412 58 Göteborg", "+47 00 00 00 00")]
    [InlineData("+47 00 00 00 00", "+47 00 00 00 00")]
    [InlineData("412 58 Göteborg LinkedIn\ntesta-012345678", null)]
    public void Segment_ANumberAboveTheFirstJob_IsReadUnlessSomethingSaysThatItIsAnothers(string lines, string? expected) =>
        Phone($"Testa Testsson\n{lines}\n\nErfarenhet\nTestare, Exempel AB").ShouldBe(expected);

    [Theory]
    [InlineData("Kontaktperson:\nChef Chefsson\n08-465 004 05", null)]
    [InlineData("Närmast anhörig:\nAnna Testsson\n08-465 004 05", null)]
    [InlineData("Vårdnadshavare:\nAnna Testsson\n08-465 004 05", null)]
    [InlineData("Mamma: 08-465 004 05", null)]
    [InlineData("Kontakt: Chef Chefsson, 08-465 004 05", null)]
    [InlineData("Kontakt\nChef Chefsson\n08-465 004 05", null)]
    [InlineData("Säljare\nChef Chefsson, VD, 08-465 004 05", null)]
    [InlineData("Säljare\n\nChef Chefsson 08-465 004 05", null)]
    [InlineData("Säljare\n\n08-465 004 05 (Chef Chefsson)", null)]
    // Digits that cannot be read come first.
    [InlineData("Säljare\n02031985", null)]
    [InlineData("Säljare\nMobil: 070-111 11", null)]
    [InlineData("Säljare\n+47 00 00 00 00 0150 Oslo", null)]
    [InlineData("Säljare\n+358 40 000 0000 Helsingfors", "+358 40 000 0000")]
    // The user's own name, a title and a town beside the number.
    [InlineData("Testa Testsson 070-000 00 00", "070-000 00 00")]
    [InlineData("Software Engineer 070-000 00 00", "070-000 00 00")]
    [InlineData("070-000 00 00 Göteborg", "070-000 00 00")]
    [InlineData("Säljare\n070-000 00 00 Västra Frölunda", "070-000 00 00")]
    [InlineData("Säljare\n070-000 00 00 Dals Långed", "070-000 00 00")]
    [InlineData("Säljare\n070-000 00 00, 412 58 Mölnlycke Fabriker", "070-000 00 00")]
    [InlineData("Säljare\n070-000 00 00 412 58 Mölnlycke Fabriker", "070-000 00 00")]
    [InlineData("Säljare\nStora Exempelgatan, 070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare\nTestas Exempelgata 5, 412 58 Göteborg, 070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare\n08-465 004 05 | Chef Chefsson, VD", null)]
    [InlineData("Säljare\nChef Chefsson, Platschef\n08-465 004 05", null)]
    [InlineData("Säljare\nPlatschef: Chef Chefsson\n08-465 004 05", null)]
    [InlineData("Säljare\nChef Chefsson\nPlatschef\n08-465 004 05", null)]
    [InlineData("Testa Testsson, Säljare\n070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare\nTesta Testsson, Säljare\n070-000 00 00", "070-000 00 00")]
    [InlineData("Exempel AB, Säljare\n070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare på Exempel AB\n070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare\n070-000 00 00", "070-000 00 00")]
    [InlineData("Säljare\nFru Testa Testsson 070-000 00 00", "070-000 00 00")]
    [InlineData("Kontakt\nTesta Testsson\n070-000 00 00", "070-000 00 00")]
    public void Segment_ANumberAtTheTopBesideOrBelowAWord_IsReadUnlessItIsAnothers(string lines, string? expected) =>
        Phone($"Testa Testsson\n{lines}\n\nErfarenhet\nTestare, Exempel AB").ShouldBe(expected);

    // The first line is the user's, however its name is written.
    [Theory]
    [InlineData("Testa Testsson 070-000 00 00 LinkedIn: testa-testsson testa@example.se Åkersberga")]
    [InlineData("Testa Testsson \u2014 070-000 00 00 \u2014 testa@example.se \u2014 Åkersberga \u2014 www.example.se")]
    [InlineData("070-000 00 00 \u2013 linkedin.com/in/testa-0701740605 \u2013 Testa Testsson")]
    [InlineData("Testa Testsson - 070-000 00 00 - Portfolio: example.org")]
    public void Segment_ANumberOnTheFirstLine_IsTheUsers(string line) =>
        Phone($"{line}\n\nUndersköterska, Exempel AB\n2021 - 2024").ShouldBe("070-000 00 00");

    // No name stands at the top, so the contact lines at the end are read alone.
    [Theory]
    [InlineData("", "070-000 00 00", "070-000 00 00")]
    [InlineData("", "Närmast anhörig\nAnna Andersson\n08-465 004 05", null)]
    [InlineData("", "Referens: Anna Andersson\n08-465 004 05", null)]
    [InlineData("", "Kontaktperson\n08-465 004 05", null)]
    [InlineData("", "Chef Chefsson\n08-465 004 05", null)]
    [InlineData("", "Chef Chefsson\nPlatschef\n08-465 004 05", null)]
    [InlineData("", "Chef Chefsson\nExempelgatan 5, 412 58 Göteborg\n08-465 004 05", null)]
    [InlineData("", "Chef Chefsson, Platschef\n08-465 004 05", null)]
    [InlineData("", "Platschef Chef Chefsson\n08-465 004 05", null)]
    [InlineData("", "Handledare\n08-465 004 05", null)]
    [InlineData("", "Växel 08-465 004 05", null)]
    [InlineData("", "Växel\n08-465 004 05", null)]
    [InlineData("", "Referens\n08-465 004 05", null)]
    [InlineData("", "Närmast anhörig\nTelefon: 08-465 004 05", null)]
    [InlineData("", "08-465 004 05 Växel", null)]
    [InlineData("", "Telefon (växel): 08-465 004 05", null)]
    [InlineData("", "08-465 004 05\nChef Chefsson", "08-465 004 05")]
    [InlineData("", "Exempelgatan 5, 412 58 Göteborg\n070-000 00 00", "070-000 00 00")]
    [InlineData("", "Exempelgatan 5\n412 58 Göteborg\nMobil: 070-000 00 00", "070-000 00 00")]
    [InlineData("", "linkedin.com/in/testa-testsson | 070-000 00 00", "070-000 00 00")]
    [InlineData("", "02031985", null)]
    [InlineData("", "Mobil: 070-111 11", null)]
    [InlineData("Referens\n\n", "070-000 00 00", null)]
    [InlineData("Kontaktperson:\n", "070-000 00 00", null)]
    public void Segment_WithTheNameOnlyUnderTheContactHeadingAtTheEnd_TheSameRulesHold(string above, string below, string? expected) =>
        Phone($"Erfarenhet\nExempel AB, växel 08-465 004 05\n2019 - 2023\n\n{above}Kontakt\nTesta Testsson\ntesta@example.org\n{below}").ShouldBe(expected);

    // The last four stand where nothing says whose the number is.
    [Fact]
    public void InEveryLayoutWithAnothersNumberAtTheTop_ItIsReadOnlyWhereNothingSaysWhoseItIs() =>
        PhoneNumberLayouts.WithAnothersNumberAtTheTop().GroupBy(one => one.Name, one => one.Layout)
            .Select(cv => string.Join(", ", PhoneNumberLayouts.Counts(cv, Phone)))
            .ShouldBe([.. Enumerable.Repeat("66 × none", 18), "24 × another's, 42 × none", .. Enumerable.Repeat("30 × another's, 36 × none", 3)]);

    [Fact]
    public void InEveryLayoutWithOtherWordsAtTheTop_TheUsersOwnNumberIsRead() =>
        PhoneNumberLayouts.WithOtherWordsAtTheTop().GroupBy(one => one.Name, one => one.Layout)
            .Select(cv => $"{cv.Key.ReplaceLineEndings("/")}: {string.Join(", ", PhoneNumberLayouts.Counts(cv, Phone))}")
            .ShouldBe(
            [
                "Testa Testsson/Software Engineer/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Software Engineer | .../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Säljare på Exempel AB/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Göteborg .../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson//Profil/Van vid att arbeta i lag.//Kontakt/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson//Profil/Van vid att arbeta i lag.//.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson//Om mig/Jag har goda referenser från alla mina jobb som säljare.//.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Ring mig på .../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Tel Privat: .../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/KONTAKT OM MIG/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson, .../kattis85@example.org: 6 × none, 34 × the user's own",
                "T-testa TESTSSON 2/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson//Software Engineer/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Software Engineer, Exempel AB/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Projektledare, IT, Exempel AB/.../kattis85@example.org: 6 × none, 34 × the user's own",
                "Testa Testsson/Säljare, Exempel AB, Göteborg/.../kattis85@example.org: 6 × none, 34 × the user's own",
            ]);

    [Fact]
    public void Segment_TheUsersNameInAnotherFormOnTheFirstLine_IsNotAnothers() =>
        Phone("Testa Testsson, Säljare\n070-000 00 00\n\nKontakt\nTesta Maria Testsson\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB")
            .ShouldBe("070-000 00 00");

    // What stands near the number is no sign that it is another's: a workplace, a town, a licence, a title, the user's name in
    // another form, or a sentence.
    [Theory]
    [InlineData("Testa Testsson\nSäljare, Volvo Cars\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nVolvo Cars, Säljare\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nVolvo Cars\nMontör\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nProjektledare, Scrum Master\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n070-000 00 00 | Körkort B\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nContact Number: 070-000 00 00\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nExempel Två | 070-000 00 00\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\nKontakt\nVästra Frölunda\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\nPersonuppgifter\nTesta Maria Testsson\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\nProfil\nRing mig gärna på 070-000 00 00 om du vill veta mer.\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\nProfil\nSäljare 2015 - 2020 med ansvar för butiken.\n\nKontakt\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\nProfil\nVan vid lagarbete.\nKontakt\n070-000 00 00\nErfarenhet\nTestare, Exempel AB\n2020 - 2022")]
    [InlineData("Testa Testsson\nSäljare\n\nKontakt\nExempel Två | 070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n\n070-000 00 00 | Körkort B\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\ntesta@example.org\n070-000 00 00\n\nSpråk\nSvenska")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\n070-000 00 00\ntesta@example.org\n\nSpråk\nSvenska")]
    // A period beside the number and nothing else.
    [InlineData("Testa Testsson\n070-000 00 00 | 2019 - 2023\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    // Next to an address made of the user's name, also below a company.
    [InlineData("Testa Testsson\nExempel AB\n070-000 00 00\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    // Below the jobs.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nGöteborg, Sverige\n070-000 00 00\ntesta@example.org")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00\n\ntesta@example.org")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nTesta Testsson\n070-000 00 00")]
    [InlineData("TESTA\nTESTSSON\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00\ntesta@example.org")]
    [InlineData("Curriculum Vitae\nSäljare\nTesta Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00\ntesta@example.org")]
    [InlineData("Utbildning\nExempelgymnasiet\n2016 - 2019\n\nKontakt\n070-000 00 00\ntesta@example.org\n\nTesta Testsson\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonalia\n070-000 00 00\ntesta@example.org")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nSpråk\nSvenska\n\nTesta Testsson | 070-000 00 00 | testa@example.org")]
    [InlineData("Testa Testsson\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n070-000 00 00\ntesta@example.org")]
    [InlineData("CV\nSäljare\nGöteborg\n\nTesta Testsson\n070-000 00 00\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Säljare\nMontör\nTesta Testsson\n070-000 00 00\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nErfaren säljare som 2015 - 2020 ledde en butik i Göteborg.\n070-000 00 00\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n\nErfaren säljare som 2015 - 2020 ledde en butik i Göteborg.\n\nKontakt\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Kontakt\ntesta@example.org\n\nChef Chefsson\n\nTesta Testsson\n070-000 00 00\n\nErfarenhet\nTestare, Exempel AB")]
    // Under a heading that is about the user, with nothing of another's there. The lines that are tied to the user come first.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nkattis85@example.org\n070-000 00 00")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonlig information\nAdress: Exempelgatan 5, 412 58 Göteborg\nTelefon: 070-000 00 00")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonal details\nNationality: Swedish\n070-000 00 00")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n010-111 11 11\n\nSpråk\nSvenska\n\n070-000 00 00\ntesta@example.org")]
    public void Segment_WhereNothingSaysThatTheNumberIsAnothers_ItIsRead(string cv) => Phone(cv).ShouldBe("070-000 00 00");

    // Known limits: the user's own number is empty.
    [Theory]
    // Below the jobs nothing ties it to the user.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n070-000 00 00")]
    [InlineData("Testa Testsson\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n\nkattis85@example.org\n070-000 00 00")]
    [InlineData("Testa Testsson\n\nUtbildning\nExempelgymnasiet\n2016 - 2019\n\n070-000 00 00")]
    // Under a job in the middle of the CV an address with only the surname may be the employer's.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\n070-000 00 00\ntestsson@example.org\n\nSpråk\nSvenska")]
    // Below a workplace and a period, which is how a job is written, and digits that could also be a personnummer.
    [InlineData("Testa Testsson\nSäljare, Exempel Två\n2019 - 2023\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nTel: 0101019818\n\nErfarenhet\nTestare, Exempel AB")]
    // Below the user's second address, which may be a contact person's.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nkattis85@example.org\n070-000 00 00")]
    // Below a company, apart from an address made of the name.
    [InlineData("Testa Testsson\nExempel AB\n070-000 00 00\nkattis85@example.org\n\nErfarenhet\nTestare, Exempel AB")]
    public void Segment_WhereItCannotBeToldWhoseTheNumberIs_ItIsNotRead(string cv) => Phone(cv).ShouldBeNull();

    // Known limits: another's number is read.
    [Theory]
    // A name alone, among the user's own lines or in a sentence, and a first name.
    [InlineData("Testa Testsson\nSäljare\nChef Chefsson 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\n08-465 004 05 (Chef Chefsson)\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\nChef Chefsson\n08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nChef Chefsson, Platschef\n08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\nKontakta min chef Chef Chefsson på 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\nAnna 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\nSäljare\nContact person: Chef Chefsson\n08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    // The name below the number.
    [InlineData("Testa Testsson\nSäljare\n\n08-465 004 05\nChef Chefsson\n\nErfarenhet\nTestare, Exempel AB")]
    // A word that is no known one.
    [InlineData("Testa Testsson\nSäljare\n\nÖvrigt\nKontoret 08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    // A job under a heading that is not known, in a text without empty lines.
    [InlineData("Testa Testsson\nSäljare\ntesta@example.org\nKarriär\nTestare\n08-465 004 05\nProvade och skrev.\n2020 - 2022\nErfarenhet\nTestare, Exempel AB")]
    // Below the user's name and an address that may be the user's or another's.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nTesta Testsson\nchef@example.com\n08-465 004 05")]
    // A contact person last in a CV without the user's name at the top.
    [InlineData("Erfarenhet\nTestare, Exempel AB, växel 010-111 11 11\n2020 - 2022\n\nKontakt\nChef Chefsson\nchef@example.org\n08-465 004 05")]
    // A referee last in the CV who shares the user's first name, further above the address than is looked at.
    [InlineData("Testa Testsson\nlinkedin.com/in/testa-01234567\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nReferenser\nTesta Andersson\nEnhetschef\nExempel AB\nExempelgatan 1\n\ntesta@example.org\n08-465 004 05")]
    // Below a sentence about a job, under a heading that is not known.
    [InlineData("Testa Testsson\nSäljare\n\nKarriär\nJobbade 2015 - 2020 på Exempel AB och svarade i telefon.\n08-465 004 05\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\nTesta Testsson\ntesta@example.org\nPlatschef\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\nTesta Testsson\ntesta@example.org\n08-465 004 05, Platschef")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nNorra Kontoret\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n412 58 Göteborg Kontoret\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nOrt: Kontoret\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nArbetsplats 2\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nMedborgare: Andersson\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n08-465 004 05\nMamma")]
    // Under a heading that is about the user, where nothing names anybody.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nPlatschef\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nExempelgatan 5, 412 58 Göteborg\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nchef@example.com\n08-465 004 05")]
    public void Segment_WhereNoWordSaysThatTheNumberIsAnothers_ItIsRead(string cv) => Phone(cv).ShouldBe("08-465 004 05");

    // A person beside an address made of that name, one that the user shares with a relative or a workplace, and one named beside the heading.
    [Theory]
    [InlineData("Testa Testsson\n\nReferenser\nTesta Andersson\n\n08-465 004 05\ntesta@example.org\n\nSpråk\nSvenska")]
    [InlineData("Testa Testsson\nSäljare\n\nKontakt\nChef Chefsson 08-465 004 05\nchef.chefsson@example.com\n\nErfarenhet\nTestare, Exempel AB")]
    [InlineData("Testa Testsson\n\nErfarenhet\nChaufför, Testssons Åkeri\n2016 - 2019\ntestsson@example.org\n08-465 004 05\n\nSpråk\nSvenska")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt: Chef Chefsson\n08-465 004 05\ntesta@example.org")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\nAnna Testsson\ntestsson@example.org\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nChaufför, Testssons Åkeri\n2016 - 2019\ntestsson@example.org\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nUtbildning\nTestsson Skola\n2016 - 2019\n\ntestsson@example.org\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\nchef@example.com\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\ntesta@example.org\n08-465 004 05 Chef Chefsson")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\nTesta Testsson\ntesta@example.org\nChef Chefsson\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\nTesta Testsson\nChef Chefsson, Platschef\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\ntesta@example.org\n\nNärmaste chef: 08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\ntesta@example.org\nSambo: 08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2019-01 - 2021-12\n\nKontakt\nKontoret\n08-465 004 05\ntesta@example.org")]
    [InlineData("Testa Testsson\n\nErfarenhet\nChaufför på Testsson\n2016 - 2019\ntestsson@example.org\n08-465 004 05")]
    // Under a heading that is about the user, with something of another's anywhere there.
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nChef Chefsson\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05\nMamma")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05\nOrt: Växel")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nSambo: 08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\nKontoret\n08-465 004 05")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05\nGöteborg\nKontaktperson")]
    [InlineData("Testa Testsson\ntesta@example.org\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05\nGöteborg\nchef@example.com")]
    [InlineData("Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nPersonuppgifter\n08-465 004 05\n\nChef Chefsson")]
    public void Segment_AnothersNumberAmongTheUsersOwnLines_IsNotRead(string cv) => Phone(cv).ShouldBeNull();

    [Theory]
    [InlineData("070-555 2012")]
    [InlineData("07012 34567")]
    [InlineData("+46 70 555 2012")]
    [InlineData("08 555 2012")]
    public void Segment_AWholeNumberInOtherGroups_IsRead(string number) =>
        Phone($"Testa Testsson\n{number}\n\nErfarenhet\nTestare, Exempel AB").ShouldBe(number);

    private string? Phone(string cv) => _sut.Segment(cv).Content.Contact.Phone;

    // A detail about the user says nothing about whose the number is.
    [Theory]
    [InlineData("Körkort B")]
    [InlineData("B-körkort")]
    [InlineData("Nationalitet: Svensk")]
    [InlineData("Svensk medborgare")]
    [InlineData("Civilstånd: Gift")]
    [InlineData("Tillgänglig omgående")]
    [InlineData("LinkedIn: Testa Testsson")]
    [InlineData("Säljare och projektledare")]
    [InlineData("Contact Number:")]
    [InlineData("Hemadress")]
    [InlineData("Sverige")]
    [InlineData("Född: 1985")]
    [InlineData("Lgh 1101")]
    [InlineData("Adress: Exempelgatan 1")]
    [InlineData("Adress: Exempelgatan 1, 412 58 Göteborg")]
    [InlineData("Postadress: 412 58 Göteborg")]
    [InlineData("Box 12, 412 58 Göteborg")]
    [InlineData("Exempelgatan 5 412 58 Göteborg")]
    [InlineData("Ort: Exempelbo")]
    [InlineData("Exempelgatan 5 Lgh 1101, 412 58 Göteborg")]
    [InlineData("Norra Exempelvägen 12 B, lgh 1101")]
    [InlineData("Göteborg, Sverige")]
    public void Segment_BesideADetailAboutTheUser_TheNumberIsTheUsers(string detail)
    {
        Phone(Below($"Testa Testsson\n{detail}\n070-000 00 00\ntesta@example.org")).ShouldBe("070-000 00 00");
        Phone(Below($"testa@example.org\n{detail}\n070-000 00 00")).ShouldBe("070-000 00 00");
        Phone(Below($"070-000 00 00\n{detail}\ntesta@example.org")).ShouldBe("070-000 00 00");
    }

    // The last two are a limit: a workplace and a detail that the import does not know are also what stands above another's.
    [Theory]
    [InlineData("LinkedIn: Chef Chefsson")]
    [InlineData("Säljare och Chef Chefsson")]
    [InlineData("Körkort Chef Chefsson")]
    [InlineData("Volvo Cars")]
    [InlineData("2 barn")]
    [InlineData("Exempelbo 5, 412 58 Göteborg")]
    public void Segment_BesideAnythingElse_NoNumberIsRead(string line)
    {
        Phone(Below($"Testa Testsson\n{line}\n08-465 004 05\ntesta@example.org")).ShouldBeNull();
        Phone(Below($"testa@example.org\n{line}\n08-465 004 05")).ShouldBeNull();
    }

    // A sentence, or a word or a name on the number's own line, after it too. The user's number below is still read.
    [Theory]
    [InlineData("testa@example.org\nKontakta gärna min chef Chef Chefsson.\n08-465 004 05")]
    [InlineData("testa@example.org\nReferens är Chef Chefsson.\nTelefon: 08-465 004 05")]
    [InlineData("testa@example.org\nMin sambo svarar.\n08-465 004 05")]
    [InlineData("testa@example.org\n08-465 004 05, Mamma")]
    [InlineData("testa@example.org\n08-465 004 05 | Växel")]
    [InlineData("testa@example.org\n08-465 004 05; Närmaste chef")]
    [InlineData("testa@example.org\n08-465 004 05, Chef Chefsson, Platschef")]
    [InlineData("08-465 004 05, Sambo\ntesta@example.org")]
    [InlineData("Göteborg, Kontoret\n08-465 004 05\ntesta@example.org")]
    [InlineData("testa@example.org\nKontoret Storgatan 5\n08-465 004 05")]
    [InlineData("testa@example.org\nKontoret: Storgatan 5, 08-465 004 05")]
    [InlineData("testa@example.org\n\n08-465 004 05\nChef Chefsson")]
    [InlineData("testa@example.org\nKontoret Storgatan 5, 412 58 Göteborg\n08-465 004 05")]
    [InlineData("testa@example.org\nKontoret: 412 58 Göteborg\n08-465 004 05")]
    [InlineData("testa@example.org\nKontoret:Storgatan 5\n08-465 004 05")]
    [InlineData("Kontoret: Storgatan 5, 412 58 Göteborg\n08-465 004 05\ntesta@example.org")]
    [InlineData("08-465 004 05 | Kontoret Storgatan 5, 412 58 Göteborg\ntesta@example.org")]
    [InlineData("Kontoret\nStorgatan 5, 412 58 Göteborg\n08-465 004 05\ntesta@example.org")]
    [InlineData("Testa Testsson\nKontoret: Storgatan 5, 412 58 Göteborg\n08-465 004 05")]
    [InlineData("testa@example.org\nOrt: Kontoret Storgatan 5\n08-465 004 05")]
    [InlineData("testa@example.org\nSambo: Storgatan 5\n08-465 004 05")]
    [InlineData("08-465 004 05 | Exempelbolaget Storgatan 5\ntesta@example.org")]
    [InlineData("Avdelning 5\n08-465 004 05\ntesta@example.org")]
    [InlineData("Avdelning5\n08-465 004 05\ntesta@example.org")]
    public void Segment_WhereTheLinesHoldMoreThanContactDetails_NoNumberIsRead(string contact)
    {
        foreach (var name in (string[])["Testa Testsson\n", string.Empty])
        {
            Phone(Below(name + contact)).ShouldBeNull();
            Phone(Below(name + contact).Replace("2020 - 2022", "2019-01 - 2021-12", StringComparison.Ordinal)).ShouldBeNull();
        }
    }

    [Fact]
    public void Segment_WhereANameStandsBetweenTheUsersAddressAndTheNumber_NoNumberIsRead() =>
        Phone("Testa Testsson\n\ntesta@example.org\nChef Chefsson\n08-465 004 05\n\nErfarenhet\nTestare, Exempel AB").ShouldBeNull();

    private static string Below(string contact) =>
        $"Testa Testsson\n\nErfarenhet\nTestare, Exempel AB\n2020 - 2022\n\nKontakt\n{contact}";
}
