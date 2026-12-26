using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2356 (ADR 0215): the profile links through the whole parse, and where the rest of the text went.</summary>
public class ProfileLinkImportTests
{
    private const string Job = "Erfarenhet\nTestare, Exempelbolaget AB\n2021 – 2024\nwww.exempelbolaget.se";
    private const string Link = "linkedin.com/in/testa-testsson";

    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private ParsedResumeContent Parse(string top) => _sut.Segment($"{top}\n\n{Job}").Content;

    // The issue's own row, with the link before the place, after it, and on a line of its own.
    [Theory]
    [InlineData("Testa Testsson | 070-000 00 00 | testa@example.com | LinkedIn: testa-testsson | Åkersberga")]
    [InlineData("Testa Testsson | 070-000 00 00 | testa@example.com | Åkersberga | LinkedIn: testa-testsson")]
    [InlineData("Testa Testsson\n070-000 00 00\ntesta@example.com\nLinkedIn: testa-testsson\nÅkersberga")]
    public void ALinkInTheContactPart_IsRead_WhereverItStands(string top)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBe(["LinkedIn: testa-testsson"]);
        content.Contact.FullName.ShouldBe("Testa Testsson");
        content.Contact.Location.ShouldBe("Åkersberga");
        content.Contact.Phone.ShouldBe("070-000 00 00");
        content.Preamble.ShouldBeNull();
    }

    // #2556: a period is no phone number, and beside a link it is still a detail of the contact part.
    [Theory]
    [InlineData("Testa Testsson\ntesta@example.se | " + Link + "\n01-2020 \u2013 02-2021")]
    [InlineData("Testa Testsson\ntesta@example.se\n01 2020 - 02 2021\n" + Link)]
    [InlineData("Testa Testsson\ntesta@example.se\nFödd: 02-03-1985\n" + Link)]
    public void ALinkBesideAPeriodOrADate_IsRead(string top) => Parse(top).Contact.Links.ShouldBe([Link]);

    // ── A link that is read moves nothing else ──────────────────────────────────────────────────────

    // An item that holds other words too stays whole in the unsorted text, and so does all the text above it:
    // the contact block ends where it ended before the link was read.
    [Theory]
    [InlineData("Testa Testsson\nUndersköterska med tio års erfarenhet av äldrevård.\ntesta@example.se 070-000 00 00 " + Link)]
    [InlineData("Testa Testsson\nUndersköterska\ntesta@example.se - " + Link)]
    public void TextAboveARowWithoutSeparators_Survives(string top)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBe([Link]);
        content.Preamble.ShouldBe(top);
        content.Contact.FullName.ShouldBe("Testa Testsson");
    }

    [Fact]
    public void InACvWithoutHeadings_TheTextAboveTheContactRow_Survives()
    {
        const string cv = "Testa Testsson\nJag har arbetat med test i tio år.\ntesta@example.se " + Link;

        var content = _sut.Segment(cv).Content;

        content.Contact.Links.ShouldBe([Link]);
        content.Preamble.ShouldBe(cv);
    }

    // The town reaches no field here, as before the link was read. It must then still be in the text.
    [Theory]
    [InlineData("412 58 Göteborg – " + Link)]
    [InlineData("412 58 Göteborg - " + Link)]
    [InlineData("412 58 Göteborg 070-000 00 00 " + Link)]
    [InlineData("412 58 Göteborg - 070-000 00 00 - " + Link)]
    [InlineData("412 58 Göteborg " + Link)]
    public void ATownInTheSameItemAsALink_StaysInTheText(string row)
    {
        var content = Parse($"Testa Testsson\ntesta@example.se\n{row}");

        content.Contact.Links.ShouldBe([Link]);
        content.Contact.Location.ShouldBeNull();
        content.Preamble.ShouldBe(row);
    }

    // Two numbers with a link between them are not one phone number, and neither is lost.
    [Theory]
    [InlineData("070-000 00 00 linkedin.com/in/testa 1990", "070-000 00 00")]
    [InlineData("040101 linkedin.com/in/testa 2384", null)]
    [InlineData("412 58 linkedin.com/in/testa Göteborg", null)]
    public void ALinkBetweenTwoNumbers_IsLeft_AndSoAreTheNumbers(string item, string? phone)
    {
        var content = Parse($"Testa Testsson\ntesta@example.com | {item}");

        content.Contact.Links.ShouldBeEmpty();
        content.Contact.Phone.ShouldBe(phone);
        content.Preamble.ShouldBe(item);
    }

    [Theory]
    [InlineData("070-000 00 00", "070-000 00 00\nlinkedin.com/in/testa\n412 58 Göteborg")]
    [InlineData("+46 70 000 00 00", "+46 70 000 00 00\nlinkedin.com/in/testa\n412 58 Göteborg")]
    public void ALinkBetweenAPhoneNumberAndAPostalAddress_IsRead_AndBothReachTheirFields(string phone, string contact)
    {
        var content = Parse($"Testa Testsson\ntesta@example.com\n{contact}");

        content.Contact.Links.ShouldBe(["linkedin.com/in/testa"]);
        content.Contact.Phone.ShouldBe(phone);
        content.Contact.Location.ShouldBe("Göteborg");
        content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void ALoneWordAboveALink_IsNoStackedName_AndTheTownIsStillThePlace()
    {
        var content = Parse($"Länkar\n{Link}\nGöteborg\ntesta@example.se");

        content.Contact.Links.ShouldBe([Link]);
        content.Contact.Location.ShouldBe("Göteborg");
    }

    // The digits of a link are no phone number (#2556), and the number beside it is still found.
    [Theory]
    [InlineData("linkedin.com/in/testa-0701740605", "08-465 004 05")]
    [InlineData("linkedin.com/in/testa-0701740605", null)]
    [InlineData("LinkedIn: testa-0701740605", "08-465 004 05")]
    [InlineData("LinkedIn: testa-0701740605", null)]
    [InlineData("GitHub profil: testa-0701740605", null)]
    [InlineData("LinkedIn: in/testa-0701740605", null)]
    [InlineData("LinkedIn  profil: testa-0701740605", null)]
    [InlineData("LinkedIn:     testa-0701740605", null)]
    public void TheDigitsOfALink_AreNoPhoneNumber(string link, string? number)
    {
        var contact = Parse($"Testa Testsson\n{link} | testa@example.com\n{number}").Contact;

        contact.Links.ShouldBe([link]);
        contact.Phone.ShouldBe(number);
    }

    // A number written right after an address and a slash is the user's number, and the two are no link.
    [Theory]
    [InlineData("testa@example.se\nwww.example.se/070-0000000", "070-0000000")]
    [InlineData("testa@example.se | linkedin.com/in/testa-testsson/0700000000", "0700000000")]
    [InlineData("testa@example.se\n070-0000000-www.example.se", "070-0000000")]
    public void ANumberGluedToAnAddress_IsThePhoneNumber_AndNoLinkIsRead(string top, string phone)
    {
        var contact = Parse(top).Contact;

        contact.Phone.ShouldBe(phone);
        contact.Links.ShouldBeEmpty();
    }

    [Fact]
    public void ASecondLabelForTheSameAddress_StaysInTheText()
    {
        var content = Parse("testa@example.se | 070-000 00 00\nWebb: www.example.se\nBlogg: https://example.se/");

        content.Contact.Links.ShouldBe(["Webb: www.example.se"]);
        content.Preamble.ShouldBe("Blogg: https://example.se/");
    }

    // The text above a link line is kept, whether the link is read or not.
    [Theory]
    [InlineData("Testare med vana av webb.\nTrivs i team.\ngithub.com/testa", "", "Testare med vana av webb.\nTrivs i team.\ngithub.com/testa")]
    [InlineData("testa@example.com\ngithub.com/testa\nTestare med vana av webb", "github.com/testa", "Testare med vana av webb")]
    [InlineData("testa@example.com | github.com/testa\nTestare med vana av webb", "github.com/testa", "Testare med vana av webb")]
    public void ProseBesideALink_Survives(string top, string link, string preamble)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBe(link.Length == 0 ? [] : [link]);
        content.Preamble.ShouldBe(preamble);
    }

    // ── Not the user's own link, and not a link ─────────────────────────────────────────────────────

    // Nothing is read, and the text is where it would have been without a reader.
    [Theory]
    // Words, and a sentence, on one line or two.
    [InlineData("testa@example.com\nWebb: HTML, CSS, JavaScript")]
    [InlineData("testa@example.com\nPortfolio: bifogad")]
    [InlineData("testa@example.com\nSe mina projekt, www.example.se, för fler exempel.")]
    [InlineData("testa@example.se\nFler exempel på min webb finns på\ngithub.com/testa\noch jag berättar gärna mer.")]
    [InlineData("testa@example.se\n\nUnder 2022 byggde jag bokningen hos Exempel AB,\ngithub.com/exempelbolaget/bokning\nsom i dag används av 200 personer.")]
    // An employer's site in a job under a heading the lexicon does not know, and a page in a list of tools.
    [InlineData("testa@example.se | 070-000 00 00\n\nErfarenheter\nSystemutvecklare, Exempel AB\n2019 - 2023\nWebb: www.exempelbolaget.se\ngithub.com/exempelbolaget")]
    [InlineData("testa@example.se | 070-000 00 00\n\nTestare i ett team\ngithub.com/orgs/exempelbolaget")]
    [InlineData("Kontakt\ntesta@example.se\n070-000 00 00\n\nVERKTYG\nNode.js\nSocket.io\nMonday.com\nDraw.io")]
    // The second half of an address that was broken over two lines.
    [InlineData("Kontakt\ntesta.testsson@exempel-\nbolaget.se\n070-000 00 00")]
    [InlineData("Kontakt\ntesta.testsson@\nexample.com\n070-000 00 00")]
    [InlineData("Testa Testsson\ntesta.testsson@exem\npel.se\n070-000 00 00")]
    [InlineData("Testa Testsson\nwww.testatests\nson.se\n070-000 00 00")]
    [InlineData("Kontakt\ntesta@example.se\n070-000 00 00\nhttps://testa-\ntestsson.se")]
    [InlineData("Kontakt\ntesta.testsson@student.exempel-\nskolan.se\n070-000 00 00")]
    [InlineData("Kontakt\ntesta.testsson@student.exempelsko\nlan.se\n070-000 00 00")]
    [InlineData("Kontakt\ntesta.testsson@student.exempel- skolan.se\n070-000 00 00")]
    [InlineData("Kontakt\ntesta@example.se\nhttps://testatestsson.wordpre\nss.com\n070-000 00 00")]
    [InlineData("Kontakt\ntesta@example.se\nhttps://www.testatestssonfot\nografi.se\n070-000 00 00")]
    [InlineData("Kontakt\ntestatestssonfoto.wordpre\nss.com\ntesta@example.se\n070-000 00 00")]
    // An address at the end of a sentence, above the contact row.
    [InlineData("Testa Testsson\nJag bygger webbplatser åt föreningar, till exempel\nwww.exempelforeningen.se\ntesta@example.se | 070-000 00 00")]
    // The first half.
    [InlineData("Kontakt\ntesta@example.se\nlinkedin.com/in/testa\n-testsson-12345")]
    [InlineData("testa@example.se | 070-000 00 00 | www.example.se/\narbeten/bokning | Provstad")]
    [InlineData("testa@example.se | www.example.se/\nPortfolio/Testa")]
    [InlineData("Kontakt\ntesta@example.se\nhttps://testatestsson.wixsite.com/\nportfolio\n070-000 00 00")]
    [InlineData("testa@example.se | linkedin.com/in/testa-test\nsson-12345 | Provstad")]
    [InlineData("testa@example.se | https://example.se/811218\n-9876")]
    public void NothingIsRead_AndNothingMoves(string top)
    {
        var cv = $"{top}\n\n{Job}";
        var content = _sut.Segment(cv).Content;
        var before = new HeadingDrivenResumeSegmenter(CvParsingLexiconFixture.Load(), CvPlaceLexiconLoader.Load())
        {
            ReadsProfileLinks = false,
        }.Segment(cv).Content;

        content.Contact.Links.ShouldBeEmpty();
        (content.Contact with { Links = [] }).ShouldBe(before.Contact with { Links = [] });
        content.Preamble.ShouldBe(before.Preamble);
    }

    // "Referenser" is a section of its own, and a contact heading inside it opens a contact block that is not
    // the user's. The user's own block holds the CV's own address.
    [Fact]
    public void ARefereesContactLines_AreNotRead()
    {
        const string referee =
            "\n\nReferenser\nChef Chefsson, Exempel AB\nKontaktuppgifter:\nchef@example.org\nlinkedin.com/in/chef-chefsson\nwww.example.org";

        Parse($"Testa Testsson\ntesta@example.se | {Link}\n\n{Job}{referee}").Contact.Links.ShouldBe([Link]);
        Parse($"Testa Testsson\n\nKontakt\ntesta@example.se\n{Link}\n\n{Job}{referee}").Contact.Links.ShouldBe([Link]);
        Parse($"Testa Testsson\ntesta@example.se\n\n{Job}\n\nReferenser\nChef Chefsson\nKontakt: linkedin.com/in/chef-chefsson")
            .Contact.Links.ShouldBeEmpty();
    }

    // A side column names each detail on a line of its own, and holds the street above the town.
    [Fact]
    public void AContactBlockWithCaptionsAndAStreet_IsReadToItsEnd()
    {
        Parse("Testa Testsson\n\nKontakt\nE-post\ntesta@example.se\nTelefon\n070-000 00 00\nAdress\nExempelgatan 1\n412 58 Göteborg\n\nLinkedIn\n" + Link)
            .Contact.Links.ShouldBe([Link]);
    }

    [Fact]
    public void WithoutAHeading_OnlyTheRowWithTheCvsOwnMail_IsRead()
    {
        var content = _sut.Segment(
            "Testa Testsson\ntesta@example.com | github.com/testa\nJobbade med github.com/exempelbolaget i fem år").Content;

        content.Contact.Links.ShouldBe(["github.com/testa"]);
        content.Preamble.ShouldBe("Jobbade med github.com/exempelbolaget i fem år");
    }

    // ── Written limits (ADR 0215, "Known and accepted") ─────────────────────────────────────────────

    // A name that can be a word, a product written like an address, and a company's page at a service that
    // keeps a person's page right under its host.
    [Theory]
    [InlineData("testa@example.se | GitHub: open-source", "GitHub: open-source")]
    [InlineData("testa@example.se | 070-000 00 00 | Node.js | Socket.io", "Socket.io")]
    [InlineData("testa@example.se\nMonday.com", "Monday.com")]
    [InlineData("testa@example.se\ngithub.com/orgs/exempelbolaget", "github.com/orgs/exempelbolaget")]
    [InlineData("testa@example.se | www.exempelbolaget.se", "www.exempelbolaget.se")]
    [InlineData("testa@example.se\n\nPORTFOLIO\nwww.exempelbutiken.se", "www.exempelbutiken.se")]
    [InlineData("testa@example.se | www.example.se/Göteborg", "www.example.se/Göteborg")]
    public void WhatIsReadAlthoughItMayNotBeTheUsersLink(string top, string link) =>
        Parse(top).Contact.Links.ShouldBe([link]);

    // The only e-mail address in the CV is the referee's, and the import takes it as the CV's own.
    [Fact]
    public void ARefereesLink_FollowsARefereesAddress_ThatIsTheOnlyOneInTheCv()
    {
        var contact = Parse($"Testa Testsson\n070-000 00 00\n\n{Job}\n\nReferenser\nChef Chefsson\nKontakt:\nchef@example.org\nlinkedin.com/in/chef-chefsson").Contact;

        contact.Email.ShouldBe("chef@example.org");
        contact.Links.ShouldBe(["linkedin.com/in/chef-chefsson"]);
    }

    // The user's own link with other text between it and the row with the address, or in one item with the
    // name, is left where it stood.
    [Theory]
    [InlineData("Testa Testsson\ngithub.com/testa\nLegitimerad undersköterska\ntesta@example.se")]
    [InlineData("Testa Testsson github.com/testa\ntesta@example.se")]
    [InlineData("testa@example.se\nGöteborg, Sverige\ngithub.com/testa")]
    [InlineData("testa@example.se\ntesta@example.org\ngithub.com/testa")]
    [InlineData("testa@example.se | LinkedIn testa-testsson")]
    [InlineData("testa@example.se | Portfolio: testatestsson.vercel.app")]
    // Below the contact row itself, when that row holds more than the reader takes for whole contact details.
    [InlineData("Testa Testsson\nTelefon: 070-000 00 00   E-post: testa@example.se\nwww.example.se")]
    [InlineData("Testa Testsson\n\uF0E0 testa@example.se\n\uF09B github.com/testa")]
    [InlineData("Testa Testsson\n070-000 00 00 / testa@example.se\ngithub.com/testa")]
    [InlineData("Testa Testsson testa@example.se\nwww.example.se")]
    public void WhatIsLeftAlthoughItIsTheUsersLink(string top) => Parse(top).Contact.Links.ShouldBeEmpty();
}
