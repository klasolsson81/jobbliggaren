using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the user's own role at a company, right below the name, is read as the user's title. The numbers between it and
/// an address made of the name at the top are then taken for the user's. Any other line that names a company may open
/// another's lines.
/// </summary>
public class PhoneBelowATitleTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    // The two numbers are too long together, so nothing is read from them but what the user's own lines say.
    [Theory]
    [InlineData("Säljare på Exempel AB")]
    [InlineData("Säljare hos Exempel AB")]
    [InlineData("Säljare i Exempel AB")]
    [InlineData("Säljare, Exempel AB")]
    [InlineData("SÄLJARE, EXEMPEL AB")]
    [InlineData("Projektledare – Exempel AB")]
    [InlineData("Senior säljare på Exempel AB")]
    [InlineData("Säljare, Exempel AB, Göteborg")]
    [InlineData("Säljare på Exempel Bygg och Anläggning AB")]
    [InlineData("Säljare, AB Exempel")]
    [InlineData("Undersköterska, Exempels kommun")]
    [InlineData("Säljare, Region Skåne")]
    [InlineData("Säljare, Region Jämtland Härjedalen")]
    [InlineData("Säljare på Region Kalmar län")]
    public void Segment_BelowTheUsersOwnRoleAtACompany_ReadsTheUsersNumber(string title) =>
        Phone($"Testa Testsson\n{title}\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05")
            .ShouldBe("070-000 00 00");

    // The number may be the other's, and then the referee's further down is not the user's either.
    [Theory]
    // No role that the import knows opens the line. A title written like a name is not known from one.
    [InlineData("Exempel Bygg och Anläggning AB")]
    [InlineData("Software Engineer")]
    [InlineData("Art Director på Exempel AB")]
    // Another person's name.
    [InlineData("Säljare Anna Andersson på Exempel AB")]
    [InlineData("Säljare nu Anna Andersson på Exempel AB")]
    [InlineData("Säljare hos Anna Andersson, Exempel AB")]
    [InlineData("Säljare, Exempel AB (Anna Andersson)")]
    [InlineData("Säljare, Anna, Exempel AB")]
    [InlineData("Säljare: Anna Andersson, Exempel AB")]
    // A word for a contact, or for what stands below, in any casing.
    [InlineData("Säljare, kontakt Anna Andersson, Exempel AB")]
    [InlineData("Säljare, kontakt Anna Andersson Exempel AB")]
    [InlineData("Säljare | Kontakt Anna Andersson Exempel AB")]
    [InlineData("SÄLJARE | KONTAKT ANNA ANDERSSON EXEMPEL AB")]
    [InlineData("Säljare – Kontaktperson Anna Andersson Exempel AB")]
    [InlineData("Säljare, Tel Anna Andersson Exempel AB")]
    // Another word in lower case beside the name of the company, first or inside it.
    [InlineData("Säljare, ref Anna Andersson Exempel AB")]
    [InlineData("Säljare, Exempel ring Anna AB")]
    // A role of its own in front of the company.
    [InlineData("Säljare, Konsultchef Anna Andersson Exempel AB")]
    [InlineData("Säljare – Konsultchef Exempel Bemanning AB")]
    // The part goes on after the name of the organisation.
    [InlineData("Undersköterska, Region Skåne växel")]
    [InlineData("Säljare, Region Skåne Anna Andersson")]
    [InlineData("Säljare, Region Skåne Anna Andersson tel")]
    [InlineData("Säljare, Region Skåne, ring Anna")]
    [InlineData("Säljare, Region Skåne ring Anna")]
    [InlineData("Säljare, Region Skåne ref Anna")]
    [InlineData("Säljare, Region Kalmar län Anna")]
    [InlineData("Säljare, AB Exempel Anna Andersson tel")]
    // Known limits: names of organisations that are not known as a whole.
    [InlineData("Säljare, AB Exempel Bygg")]
    [InlineData("Säljare, Exempel AB (publ)")]
    [InlineData("Säljare, Exempel ekonomisk förening")]
    [InlineData("Undersköterska, Exempels kommun, Socialförvaltningen")]
    public void Segment_BelowAnyOtherLineThatNamesSomeone_ReadsNoNumber(string title) =>
        Phone($"Testa Testsson\n{title}\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05")
            .ShouldBeNull();

    // Known limits: the form of the line does not say that another person stands in it. The first number is then taken.
    [Theory]
    [InlineData("Säljare, Anna Andersson Exempel AB")]
    [InlineData("Säljare, Ref Anna Andersson Exempel AB")]
    [InlineData("Säljare, Att Anna Andersson Exempel AB")]
    [InlineData("Säljare, C/o Anna Andersson Exempel AB")]
    // First names that are places too.
    [InlineData("Säljare, Exempel AB, Åsa")]
    [InlineData("Säljare, Nora, Exempel AB")]
    public void Segment_BelowATitleWithAnotherWrittenAsACompanyOrAPlace_ReadsTheFirstNumber(string title) =>
        Phone($"Testa Testsson\n{title}\n08-465 004 05\n070-000 00 00\ntesta@example.se").ShouldBe("08-465 004 05");

    [Theory]
    // An address that does not say whose it is.
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n08-465 004 05\n070-000 00 00\nhej@example.org\n\nProfil\nVan vid lagarbete.", null)]
    // The user's name does not stand right above the line, which may open a referee's lines.
    [InlineData("Testa Testsson\nSystemutvecklare\nSäljare på Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nlinkedin.com/in/testa-01234567\nKarriär\nReferenspersoner\nSäljare på Exempel AB\n08-465 004 05\ntesta@example.se\n070-000 00 00", null)]
    // Below a contact heading the role is as easily an agency's.
    [InlineData("Testa Testsson\nKontakt\nKonsultchef, Exempel Bemanning AB\n08-465 004 05\n070-000 00 00\ntesta@example.se", null)]
    [InlineData("Testa Testsson\nSäljare, Exempel AB\n\nKontakt\n070-000 00 00\n08-000 00 00\ntesta@example.se", "070-000 00 00")]
    public void Segment_ReadsTheRoleAsTheUsersOnlyBetweenTheNameAndAnAddressMadeOfIt(string cv, string? expected) =>
        Phone(cv).ShouldBe(expected);

    [Theory]
    [InlineData("Säljare på Exempel AB")]
    [InlineData("Målare i Exempelstad AB")]
    public void Segment_ANumberNamedAsAMobileNumberBelowTheAddress_IsKept(string title) =>
        Phone($"Testa Testsson\n{title}\n08-465 004 05\n010-111 11 11\ntesta@example.se\nMob: 070-000 00 00").ShouldBe("070-000 00 00");

    [Fact]
    public void Segment_ANumberNamedAsAMobileNumberWithoutAColon_IsKept() =>
        Phone("Testa Testsson\nSäljare på Exempel AB\n08-465 004 05\n010-111 11 11\ntesta@example.se\nMob 070-000 00 00").ShouldBe("070-000 00 00");

    // Known limits: nothing says that a number without a label below the title is the company's, or the name at the top an
    // agent's. The first of them is read, also where another number was read before. So it is below a title without a company.
    [Theory]
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n08-465 004 05\n010-111 11 11\ntesta@example.se\nPrivat: 070-000 00 00")]
    [InlineData("Testa Testsson\nMålare i Exempelstad AB\n08-465 004 05\n010-111 11 11\ntesta@example.se\nPrivat: 070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare\n08-465 004 05\n010-111 11 11\ntesta@example.se\nPrivat: 070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare, Exempel AB\nExempelgatan 1, 412 58 Göteborg\n08-465 004 05\n070-000 00 00\ntesta@example.se")]
    [InlineData("Testa Testsson\nSäljare, Exempel AB\n412 58 Göteborg\ntesta@example.se\n08-465 004 05\n070-000 00 00")]
    [InlineData("Anna Andersson\nKonsultchef, Exempel Bemanning AB\n08-465 004 05\n010-111 11 11\nanna.andersson@example.se\n\nTesta Testsson\nSäljare\n070-000 00 00\ntesta@example.se")]
    public void Segment_ANumberWithoutALabelBelowTheTitle_IsTakenForTheUsers(string cv) => Phone(cv).ShouldBe("08-465 004 05");

    // No referee's number is read. How the rules before this one read the same layouts was counted outside this repository.
    [Fact]
    public void InEveryLayoutWithACompanyInTheTitle_TheCountsAreExact() =>
        PhoneNumberLayouts.Counts(PhoneNumberLayouts.BelowATitleWithACompany(), Phone)
            .ShouldBe(["1770 × no number of the CV", "76260 × none", "27420 × the user's own"]);

    // Another's number is read where a word or a plus sign stands between the two, so that the first one is whole by itself.
    [Fact]
    public void InEveryLayoutWithAnotherInTheTitle_TheCountsAreExact() =>
        PhoneNumberLayouts.Counts(PhoneNumberLayouts.BelowATitleWithAnother(), Phone)
            .ShouldBe(["300 × another's", "300 × none"]);

    private string? Phone(string cv) => _sut.Segment(cv).Content.Contact.Phone;
}
