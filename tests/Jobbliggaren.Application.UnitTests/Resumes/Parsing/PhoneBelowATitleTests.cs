using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the user's own role at a company, right below the name, is the user's title. The numbers between it and an
/// address made of the user's name are the user's. Any other line that names a company may open another's lines.
/// </summary>
public class PhoneBelowATitleTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    [Theory]
    // A referee's number was read here: the two numbers are too long together.
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare hos Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare i Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare, Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nProjektledare – Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSenior säljare på Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare, Exempel AB, Göteborg\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare, Region Skåne\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    [InlineData("Testa Testsson\nSäljare på Exempel Bygg och Anläggning AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "070-000 00 00")]
    // No role opens the line, or another person's name stands in it. A title written like a name is not known from one.
    [InlineData("Testa Testsson\nExempel Bygg och Anläggning AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    [InlineData("Testa Testsson\nSäljare Anna Andersson på Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    [InlineData("Testa Testsson\nSäljare hos Anna Andersson, Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    [InlineData("Testa Testsson\nSäljare, Exempel AB (Anna Andersson)\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    [InlineData("Testa Testsson\nSoftware Engineer\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    [InlineData("Testa Testsson\nArt Director på Exempel AB\n070-000 00 00\n08-000 00 00\ntesta@example.se\n\nReferenser\nChef Chefsson, 08-465 004 05", "08-465 004 05")]
    // Something else than the company and its place stands after the role, and it may say whose the number is.
    [InlineData("Testa Testsson\nSäljare, kontakt Anna Andersson, Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare, kontakt Anna Andersson Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare, Kontakt: Anna Andersson Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare: Anna Andersson, Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare, Anna, Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare, Region Skåne Anna Andersson\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nSäljare, Region Skåne, ring Anna\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    // An address that does not say whose it is.
    [InlineData("Testa Testsson\nSäljare på Exempel AB\n08-465 004 05\n070-000 00 00\nhej@example.org\n\nProfil\nVan vid lagarbete.", null)]
    // The user's name does not stand right above the line, which may open a referee's lines.
    [InlineData("Testa Testsson\nSystemutvecklare\nSäljare på Exempel AB\n08-465 004 05\n070-000 00 00\ntesta@example.se\n\nProfil\nVan vid lagarbete.", null)]
    [InlineData("Testa Testsson\nlinkedin.com/in/testa-01234567\nKarriär\nReferenspersoner\nSäljare på Exempel AB\n08-465 004 05\ntesta@example.se\n070-000 00 00", null)]
    // A known limit: a company whose name opens with a role. Its number is taken for the user's.
    [InlineData("Testa Testsson\nMålare i Exempelstad AB\n08-465 004 05\n010-111 11 11\ntesta@example.se\nMob: 070-000 00 00", "08-465 004 05")]
    public void Segment_BelowALineThatNamesACompany_ReadsTheUsersNumberOnlyBelowTheUsersOwnRole(string cv, string? expected) =>
        _sut.Segment(cv).Content.Contact.Phone.ShouldBe(expected);

    // On main before this rule the same layouts gave the user's own number in 27,070 and none in 76,520. The 1,860 are
    // the digits of a user name, or a number with other digits beside it on the row, as before.
    [Fact]
    public void InEveryLayoutWithACompanyInTheTitle_TheCountsAreExact()
    {
        var counts = PhoneNumberLayouts.BelowATitleWithACompany().AsParallel()
            .Select(cv => Kind(cv, _sut.Segment(cv.Text).Content.Contact.Phone))
            .GroupBy(kind => kind).OrderBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => $"{kind.Count()} × {kind.Key}").ToList();

        counts.ShouldBe(["1860 × no number of the CV", "75350 × none", "28240 × the user's own"]);
    }

    private static string Kind(PhoneNumberLayouts.Layout cv, string? phone) => phone switch
    {
        null => "none",
        PhoneNumberLayouts.RefereesNumber => "another's",
        _ when cv.OwnNumbers.Contains(phone) => "the user's own",
        _ => "no number of the CV",
    };
}
