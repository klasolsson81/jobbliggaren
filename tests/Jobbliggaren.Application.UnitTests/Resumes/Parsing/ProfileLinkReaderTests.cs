using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2356 (ADR 0215): what is read as a profile link, and what is left word for word.</summary>
public class ProfileLinkReaderTests
{
    private const string Mail = "testa@example.com";

    private static readonly CvParsingLexiconData Lexicon = CvParsingLexiconFixture.Load();
    private static readonly CvPlaceLexicon Places = CvPlaceLexiconLoader.Load();

    /// <param name="Links">The links that were read.</param>
    /// <param name="Rest">Each line without the items that are nothing but a stored link.</param>
    private sealed record Answer(IReadOnlyList<string> Links, IReadOnlyList<string> Rest);

    private static Answer Read(
        IReadOnlyList<string> preamble, bool hasHeadings = true, string? ownEmail = Mail,
        params IReadOnlyList<string>[] contactBlocks)
    {
        var reading = ProfileLinkReader.Read(preamble, contactBlocks, hasHeadings, ownEmail, Lexicon, Places);
        return new Answer(
            reading.Links, [.. preamble.Select((line, i) => ProfileLinkReader.WithoutStoredLinks(line, reading.ByLine[i]))]);
    }

    // ── Read, and gone from its line ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Testa Testsson | 070-174 06 05 | testa@example.com | LinkedIn: testa-testsson | Åkersberga",
        "LinkedIn: testa-testsson", "Testa Testsson | 070-174 06 05 | testa@example.com | Åkersberga")]
    [InlineData("testa@example.com | Åkersberga | LinkedIn: testa-testsson",
        "LinkedIn: testa-testsson", "testa@example.com | Åkersberga")]
    [InlineData("LinkedIn: testa-testsson | testa@example.com", "LinkedIn: testa-testsson", "testa@example.com")]
    [InlineData("testa@example.com | linkedin:testa_t", "linkedin:testa_t", "testa@example.com")]
    [InlineData("testa@example.com | LinkedIn: in/testa1", "LinkedIn: in/testa1", "testa@example.com")]
    [InlineData("testa@example.com linkedin.com/in/testa-testsson", "linkedin.com/in/testa-testsson",
        "testa@example.com linkedin.com/in/testa-testsson")]
    [InlineData("E-post: testa@example.com GitHub: testa-t Tel: 070-174 06 05",
        "GitHub: testa-t", "E-post: testa@example.com GitHub: testa-t Tel: 070-174 06 05")]
    [InlineData("testa@example.com · www.example.se · 070-174 06 05", "www.example.se",
        "testa@example.com · 070-174 06 05")]
    [InlineData("testa@example.com | example.se", "example.se", "testa@example.com")]
    [InlineData("testa@example.com | www.example.se/01", "www.example.se/01", "testa@example.com")]
    [InlineData("testa@example.com | https://testatestsson.vercel.app", "https://testatestsson.vercel.app", "testa@example.com")]
    // What LinkedIn's own PDF writes. The note keeps the item in the text.
    [InlineData("testa@example.com | www.linkedin.com/in/testatestsson (LinkedIn)", "www.linkedin.com/in/testatestsson",
        "testa@example.com | www.linkedin.com/in/testatestsson (LinkedIn)")]
    [InlineData("testa@example.com | LinkedIn profil: linkedin.com/in/testa", "LinkedIn profil: linkedin.com/in/testa",
        "testa@example.com")]
    [InlineData("testa@example.com | GitHub profile: testa-t", "GitHub profile: testa-t", "testa@example.com")]
    [InlineData("testa@example.com | Exempelgatan 1, 412 58 Göteborg, github.com/testa", "github.com/testa",
        "testa@example.com | Exempelgatan 1, 412 58 Göteborg")]
    [InlineData("testa@example.com | Webb: www.example.se | Åkersberga", "Webb: www.example.se",
        "testa@example.com | Åkersberga")]
    [InlineData("Testa Testsson, Åkersberga, testa@example.com, github.com/testa", "github.com/testa",
        "Testa Testsson, Åkersberga, testa@example.com")]
    [InlineData("Testa Testsson, github.com/testa | testa@example.com", "github.com/testa",
        "Testa Testsson | testa@example.com")]
    [InlineData("Systemutvecklare | testa@example.com | Portfolio: https://example.com/testa?s=1", "Portfolio: https://example.com/testa?s=1",
        "Systemutvecklare | testa@example.com")]
    public void ALink_IsReadWordForWord_AndTheRestOfTheLineIsKept(string line, string link, string rest)
    {
        var reading = Read([line]);

        reading.Links.ShouldBe([link]);
        reading.Rest.ShouldBe([rest]);
    }

    [Theory]
    [InlineData("https://www.linkedin.com/in/testa-testsson/", "https://www.linkedin.com/in/testa-testsson/")]
    [InlineData("se.linkedin.com/in/testa-testsson", "se.linkedin.com/in/testa-testsson")]
    [InlineData("• LinkedIn: linkedin.com/in/testa", "LinkedIn: linkedin.com/in/testa")]
    [InlineData("LinkedIn linkedin.com/in/testa", "LinkedIn linkedin.com/in/testa")]
    [InlineData("\uF0E1 linkedin.com/in/testa", "linkedin.com/in/testa")]
    [InlineData("\uF0E1linkedin.com/in/testa", "linkedin.com/in/testa")]
    [InlineData("Min hemsida: example.se", "Min hemsida: example.se")]
    [InlineData("Portfolio: www.example.se/arbeten", "Portfolio: www.example.se/arbeten")]
    public void ALinkOnALineOfItsOwn_IsRead_AndTheLineIsEmptyWithoutIt(string line, string link)
    {
        var reading = Read([Mail, line]);

        reading.Links.ShouldBe([link]);
        reading.Rest.ShouldBe([Mail, ""]);
    }

    // ── Left where it stood, to the letter ──────────────────────────────────────────────────────────

    [Theory]
    // Words after a label.
    [InlineData("Webb: HTML, CSS, JavaScript")]
    [InlineData("testa@example.com | Webb: HTML")]
    [InlineData("testa@example.com | Portfolio: bifogad")]
    [InlineData("testa@example.com | Portfolio: test-arbeten")]
    [InlineData("testa@example.com | GitHub test-driven")]
    [InlineData("testa@example.com | Webb: asp.net")]
    [InlineData("testa@example.com | LinkedIn: bifogad")]
    [InlineData("testa@example.com | LinkedIn: Testa Testsson")]
    [InlineData("testa@example.com | GitHub: 2021-2024")]
    [InlineData("LinkedIn")]
    [InlineData("LinkedIn:")]
    [InlineData("testa@example.com | GitHub: 2022-nutid")]
    [InlineData("testa@example.com | GitHub: CI-flöden")]
    [InlineData("testa@example.com | GitHub: SSH-nycklar")]
    [InlineData("testa@example.com | LinkedIn: på-begäran")]
    [InlineData("testa@example.com | LinkedIn: Anna-Karin")]
    // A sentence, or an item in one.
    [InlineData("Se mina projekt, www.example.se, för fler exempel.")]
    [InlineData("Se mina projekt, github.com/testa, för fler exempel")]
    [InlineData("Mejla testa@example.com, se www.example.se, eller ring 070-174 06 05")]
    [InlineData("Portfolio: se testa@example.com för exempel på mitt arbete.")]
    [InlineData("Läs mer på github.com/testa")]
    [InlineData("testa@example.com | Se mina projekt; www.example.se; för fler exempel")]
    [InlineData("Testare med vana av webb. | testa@example.com | github.com/testa")]
    [InlineData("testa@example.com | Exempel Konsult www.example.se")]
    // An e-mail address, a technology, another page of a service, another scheme.
    [InlineData("testa@example.com")]
    [InlineData("mailto:testa@example.com")]
    [InlineData("testa@example.com | ASP.NET")]
    [InlineData("testa@example.com | Node.js | ASP.NET/C#")]
    [InlineData("testa@example.com | https://testa@example.com/")]
    [InlineData("testa@example.com | example.com/testa%40example.com")]
    [InlineData("testa@example.com | https://www.linkedin.com/company/exempelbolaget")]
    [InlineData("testa@example.com | www.linkedin.com/in/")]
    [InlineData("testa@example.com | linkedin.com")]
    [InlineData("testa@example.com | ftp://example.com/testa")]
    [InlineData("testa@example.com | javascript:alert(1)")]
    [InlineData("testa@example.com | (github.com/testa)")]
    [InlineData("testa@example.com | linkedin.com/in/testa-")]
    [InlineData("testa@example.com | github.com/te\u200Bsta")]
    // Two addresses with a slash for a separator.
    [InlineData("testa@example.com | linkedin.com/in/testa/https://github.com/testa")]
    [InlineData("testa@example.com | linkedin.com/in/testa/www.example.se")]
    [InlineData("testa@example.com | www.example.se/linkedin.com/in/testa")]
    // Something else is glued on, in front or behind.
    [InlineData("testa@example.com | 070-000 00 00-www.example.se")]
    [InlineData("testa@example.com | 070-0000000-www.example.se")]
    [InlineData("testa@example.com | 070-000 00 00-linkedin.com/in/testa-testsson")]
    [InlineData("testa@example.com | 070-000 00 00-example.se")]
    [InlineData("testa@example.com | www.example.se/070-0000000")]
    [InlineData("testa@example.com | linkedin.com/in/testa-testsson/0700000000")]
    [InlineData("testa@example.com | www.example.se/+46700000000/")]
    [InlineData("testa@example.com | www.example.se/070-0000000/Åkersberga")]
    [InlineData("testa@example.com | www.example.se/070 000 00 00")]
    [InlineData("testa@example.com | Webb: www.example.se/070 000 00 00")]
    [InlineData("testa@example.com | linkedin.com/in/testa-testsson-www.example.se")]
    [InlineData("testa@example.com | linkedin.com/in/testa-testsson-github.com/testa")]
    [InlineData("testa@example.com | testa-www.example.se")]
    [InlineData("testa@example.com | testa-linkedin.com/in/testa-testsson")]
    [InlineData("testa@example.com | www.example.se (arbetsgivare)")]
    // An address cut in its host, or an e-mail address, with its second half beside it.
    [InlineData("testa@example.com | https://testatestsson.wordpre ss.com")]
    [InlineData("testa@example.com | https://www.testatestssonfot ografi.se")]
    [InlineData("testa@example.com | testatestssonfoto.wordpre ss.com")]
    [InlineData("testa@example.com | testa.testsson@student.exempel- skolan.se")]
    [InlineData("testa@example.com | testa.testsson@student.exempelsko lan.se")]
    [InlineData("testa@example.com | testa.testsson@mail.it- hogskolan.se")]
    [InlineData("testa@example.com-070-0000000 www.example.se")]
    // No line of the CV's own beside it.
    [InlineData("www.example.se")]
    [InlineData("linkedin.com/in/testa-testsson")]
    [InlineData("LinkedIn: testa-testsson")]
    [InlineData("Portfolio: www.example.se")]
    [InlineData("chef@example.org | linkedin.com/in/chef-chefsson")]
    [InlineData("Exempelbolaget AB | www.example.se")]
    // A page of a service with no name in its path.
    [InlineData("testa@example.com | github.com/?tab=repositories")]
    public void AnythingElse_StaysAsItStood(string line)
    {
        var reading = Read([line]);

        reading.Links.ShouldBeEmpty();
        reading.Rest.ShouldBe([line]);
    }

    // A personnummer in any form a reader of the address can read it. The write guard refuses the same ones
    // (ProfileLinkFieldTests).
    [Theory]
    [MemberData(nameof(ProfileLinkScanCases.WithAPersonnummer), MemberType = typeof(ProfileLinkScanCases))]
    public void ALinkWithAPersonnummer_StaysAsItStood(string link)
    {
        var line = $"{Mail} | {link}";
        var reading = Read([line]);

        reading.Links.ShouldBeEmpty();
        reading.Rest.ShouldBe([line]);
    }

    // ── Where a line stands ─────────────────────────────────────────────────────────────────────────

    // The contact part is the line with the CV's own address and the lines joined to it. Other text ends it.
    [Fact]
    public void OnTheLinesJoinedToTheOwnLine_LinksAreRead_AndNotBeyondOtherText()
    {
        var reading = Read(
        [
            "example.net/a", "Testare i ett team", "LinkedIn: testa-testsson", "Testa Testsson", "www.example.se", "", Mail,
            "Ort: Åkersberga", "Åkersberga | github.com/testa", "Telefon", "070-174 06 05", "example.org", "Testare", "example.com",
        ]);

        reading.Links.ShouldBe(["LinkedIn: testa-testsson", "www.example.se", "github.com/testa", "example.org"]);
        reading.Rest.ShouldBe(
        [
            "example.net/a", "Testare i ett team", "", "Testa Testsson", "", "", Mail,
            "Ort: Åkersberga", "Åkersberga", "Telefon", "070-174 06 05", "", "Testare", "example.com",
        ]);
    }

    // A date of birth is no phone number (#2556), and its line is still one of the contact lines.
    [Fact]
    public void ALinkBelowADateOfBirth_IsRead() =>
        Read([Mail, "Född: 02-03-1985", "linkedin.com/in/testa-t"]).Links.ShouldBe(["linkedin.com/in/testa-t"]);

    // A name below the own line, and another address, belong to somebody else.
    [Theory]
    [InlineData("Chef Chefsson")]
    [InlineData("chef@example.org")]
    [InlineData("Referens: chef@example.org")]
    public void AnotherPersonsLine_EndsTheContactPart(string line) =>
        Read([Mail, line, "linkedin.com/in/chef-chefsson"]).Links.ShouldBeEmpty();

    // Without an address of its own the CV's first line with a phone number or a postal address is its own line.
    [Fact]
    public void InACvWithoutAnAddress_TheFirstContactLineIsTheOwnLine()
    {
        Read(["Testa Testsson", "070-174 06 05", "github.com/testa", "Testare i ett team", "08-465 004 05", "github.com/exempelbolaget"],
            ownEmail: null).Links.ShouldBe(["github.com/testa"]);
        Read(["070-174 06 05"], ownEmail: null, contactBlocks: ["08-465 004 05", "github.com/exempelbolaget"]).Links.ShouldBeEmpty();
        Read(["070-174 06 05 | github.com/testa"], hasHeadings: false, ownEmail: null).Links.ShouldBeEmpty();
    }

    // The preamble is then the whole CV, and a link in it may be an employer's or a project's.
    [Fact]
    public void InACvWithoutHeadings_ALinkIsReadOnlyOnTheLineWithTheCvsOwnEmail()
    {
        string[] cv =
        [
            $"Testa Testsson | {Mail} | github.com/testa",
            "github.com/exempelbolaget",
            "Referens: chef@example.org | www.example.org",
        ];

        var reading = Read(cv, hasHeadings: false);

        reading.Links.ShouldBe(["github.com/testa"]);
        reading.Rest.ShouldBe([$"Testa Testsson | {Mail}", cv[1], cv[2]]);
    }

    // Each contact heading opens a block of its own, and only a block with the CV's own address is read.
    [Fact]
    public void UnderAContactHeading_OnlyTheBlockWithTheOwnAddress_IsRead()
    {
        Read(["Testa Testsson"], contactBlocks: [["www.example.se", Mail], ["linkedin.com/in/chef-chefsson"]]).Links
            .ShouldBe(["www.example.se"]);
    }

    // Half an address must not be saved as a whole one. What stands below decides, and when it cannot tell, the
    // link is left.
    [Theory]
    [InlineData("sson-12345", false)]
    [InlineData("sson-12345 | Provstad", false)]
    [InlineData("/projekt", false)]
    [InlineData("-sson-12345", false)]
    [InlineData("testare i ett team", false)]
    [InlineData("1990-05-12 Göteborg", false)]
    [InlineData("070-1740605", true)]
    [InlineData("070-174 06 05", true)]
    [InlineData(Mail, true)]
    [InlineData("tel: 070-174 06 05", true)]
    [InlineData("telefon:", true)]
    [InlineData("telefon:  ", true)]
    [InlineData("telefon", false)]
    [InlineData("Telefon", true)]
    [InlineData("(LinkedIn)", true)]
    [InlineData("github.com/testa", true)]
    [InlineData("- Truckkort", true)]
    [InlineData("• truckkort", true)]
    [InlineData("Åkersberga", true)]
    [InlineData("Testare i ett team", true)]
    [InlineData("", true)]
    public void ALinkThatMayGoOnOnTheLineBelow_IsLeft(string below, bool isRead)
    {
        const string address = "linkedin.com/in/testa-test";

        Read([$"{Mail} | {address}", below]).Links.Contains(address).ShouldBe(isRead);
    }

    [Theory]
    [InlineData("Portfolio/Testa", false)]
    [InlineData("Bokning", false)]
    [InlineData("portfolio", false)]
    [InlineData("Portfolio", false)]
    [InlineData("Telefon:", true)]
    [InlineData("070-174 06 05", true)]
    [InlineData("Åkersberga", true)]
    [InlineData("github.com/testa", true)]
    [InlineData("", true)]
    public void ALinkThatEndsItsLineInASlash_IsRead_OnlyAboveContactText(string below, bool isRead) =>
        Read([$"{Mail} | www.example.se/", below]).Links.Contains("www.example.se/").ShouldBe(isRead);

    // Nothing more is expected after the slash that ends the address of a person's page.
    [Theory]
    [InlineData("Telefon", true)]
    [InlineData("Testare i ett team", true)]
    [InlineData("telefon", false)]
    public void APersonsPageThatEndsInASlash_IsRead_AboveAnotherCaption(string below, bool isRead)
    {
        foreach (var link in new[] { "https://www.linkedin.com/in/testa-testsson/", "LinkedIn: linkedin.com/in/testa-testsson/" })
            Read([Mail, link, below]).Links.Contains(link).ShouldBe(isRead, link);
    }

    // An address that opens its line may be the second half of something, or the end of a sentence. It is read only
    // below a line that is whole in itself.
    [Theory]
    [InlineData("testa.testsson@", false)]
    [InlineData("testa.testsson@  ", false)]
    [InlineData("testa.testsson@exem", false)]
    [InlineData("https://testa-", false)]
    [InlineData("https://testatestsson.wordpre", false)]
    [InlineData("https://www.testatestssonfot", false)]
    [InlineData("testatestssonfoto", false)]
    [InlineData("E-post Testa.Testsson@", false)]
    [InlineData("Hemsida Testatestsson.Wordpre", false)]
    [InlineData("Hemsida Testatestssonfoto", false)]
    [InlineData("web-", false)]
    [InlineData("blogg.", false)]
    [InlineData("Ort: www.testa.exempel", false)]
    [InlineData("testatestssonfoto.wordpre", false)]
    [InlineData("exempel-", false)]
    [InlineData("exempel_", false)]
    [InlineData("testa.exempel.", false)]
    [InlineData("Webb: www.testa", false)]
    [InlineData("linkedin.com/in/", false)]
    [InlineData("www.testa.", false)]
    [InlineData("Jag bygger webbplatser åt föreningar, till exempel", false)]
    [InlineData("Jag har byggt webbplatser åt föreningar, Göteborg", false)]
    [InlineData("Mejla Testa.Testsson@", false)]
    [InlineData("070-174 06 05 | Några exempel:", false)]
    [InlineData("Undersköterska", false)]
    [InlineData("070-174 06 05 | GitHub", false)]
    [InlineData("070-174 06 05 | GitHub:", true)]
    [InlineData("", true)]
    [InlineData("Testa Testsson", true)]
    [InlineData("https://www.linkedin.com/in/testa/", true)]
    [InlineData("LinkedIn:", true)]
    [InlineData("070-174 06 05 | Åkersberga", true)]
    public void AnAddressThatOpensItsLine_IsRead_OnlyBelowAWholeLine(string above, bool isRead)
    {
        foreach (var address in new[] { "example.se", "www.example.se", "https://example.se", "github.com/testa" })
            Read([above, $"{address} | {Mail}"]).Links.Contains(address).ShouldBe(isRead, address);
    }

    // The CV's own e-mail address on the line above, whole and cut.
    [Theory]
    [InlineData("testa@example.org", "testa@example.org", true)]
    [InlineData("testa@example.pl", "testa@example.pl", true)]
    [InlineData("testa@example.ru", "testa@example.ru", true)]
    [InlineData("E-post: TESTA@EXAMPLE.SE", "TESTA@EXAMPLE.SE", true)]
    [InlineData("testa@example.com | GitHub:", "testa@example.com", true)]
    [InlineData("testa.testsson@student.exempel-", "testa.testsson@student.exempel", false)]
    [InlineData("testa.testsson@student.exempel.", "testa.testsson@student.exempel", false)]
    [InlineData("testa.testsson@student.exempelsko", "testa.testsson@student.exempelsko", false)]
    [InlineData("testa.testsson@mail.it-", "testa.testsson@mail.it", false)]
    public void AnAddressBelowTheOwnEmail_IsRead_OnlyWhenTheEmailIsWhole(string above, string ownEmail, bool isRead)
    {
        foreach (var address in new[] { "example.se", "www.example.se", "https://example.se", "github.com/testa" })
            Read([above, address], ownEmail: ownEmail).Links.Contains(address).ShouldBe(isRead, address);
    }

    // Without a colon a word such as "webbplats" can end the sentence that wraps into the line.
    [Theory]
    [InlineData("webbplats www.example.se", false)]
    [InlineData("webbplats: www.example.se", true)]
    [InlineData("GitHub github.com/testa", true)]
    public void AWordForASite_SaysWhereTheLinkBegins_OnlyWithAColon(string link, bool isRead) =>
        Read(["Jag har byggt föreningens nya", link, Mail]).Links.ShouldBe(isRead ? [link] : []);

    // Only the link beside the doubtful line is left.
    [Fact]
    public void TheOtherLinksOnTheLine_AreRead()
    {
        var reading = Read(["Undersköterska", $"example.se | github.com/testa | {Mail} | example.org | www.example.se/", "arbeten"]);

        reading.Links.ShouldBe(["github.com/testa", "example.org"]);
        reading.Rest[1].ShouldBe($"example.se | {Mail} | www.example.se/");
    }

    // The cut left a listed ending, so the two halves are two whole addresses as far as anyone can tell.
    [Fact]
    public void ACutThatLeavesAListedEnding_IsNotSeen() =>
        Read([Mail, "https://testa.me", "dicin.se"]).Links.ShouldBe(["https://testa.me", "dicin.se"]);

    // A label, and LinkedIn's address to a person, say themselves where they begin.
    [Theory]
    [InlineData("Undersköterska")]
    [InlineData("https://testatestsson.wordpre")]
    [InlineData("Jag bygger webbplatser åt föreningar, till exempel")]
    public void ALinkThatSaysWhereItBegins_IsRead_BelowAnyLine(string above)
    {
        foreach (var link in new[] { "Webb: example.se", "GitHub: testa-t", "GitHub github.com/testa", "www.linkedin.com/in/testa", "Webb linkedin.com/in/testa-t" })
            Read([above, $"{link} | {Mail}"]).Links.ShouldBe([link], link);
    }

    // ── Five, and each once ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheSameAddressTwice_IsOneLink_AndTheSixthStaysInTheText()
    {
        var reading = Read(
        [
            Mail, "https://www.github.com/testa/", "github.com/testa", "github.com/testa2", "github.com/testa3",
            "github.com/testa4", "github.com/testa5", "github.com/testa6",
        ]);

        reading.Links.ShouldBe(
            ["https://www.github.com/testa/", "github.com/testa2", "github.com/testa3", "github.com/testa4", "github.com/testa5"]);
        // The second form of an address is not stored word for word, so it stays too.
        reading.Rest.ShouldBe([Mail, "", "github.com/testa", "", "", "", "", "github.com/testa6"]);
    }

    [Fact]
    public void AddressesThatDifferInTheCaseOfThePath_AreTwoLinks_AndTheCaseOfTheHostIsNoDifference()
    {
        var reading = Read(["testa@example.com | example.se/A1 | example.se/a1 | EXAMPLE.se/A1"]);

        reading.Links.ShouldBe(["example.se/A1", "example.se/a1"]);
        reading.Rest.ShouldBe(["testa@example.com | EXAMPLE.se/A1"]);
    }

    // The same user name at two services is two links. Taken for one, the second would be cut and lost.
    [Fact]
    public void TheSameUserNameAtTwoServices_IsTwoLinks()
    {
        var reading = Read(["testa@example.com | LinkedIn: testa-testsson | GitHub: testa-testsson"]);

        reading.Links.ShouldBe(["LinkedIn: testa-testsson", "GitHub: testa-testsson"]);
        reading.Rest.ShouldBe(["testa@example.com"]);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void ALinkOverTheLimit_IsLeft_NotShortened(int over, bool isRead)
    {
        var address = "github.com/" + new string('a', PersonalInfo.MaxLinkLength - "github.com/".Length + over);

        Read([Mail, address]).Links.ShouldBe(isRead ? [address] : []);
    }

    // A CV may hold 200 000 characters on 10 000 lines, and the reader runs in the import. A line longer
    // than any contact line is left alone, so no line costs the square of its length.
    [Fact]
    public void AVeryLongLine_IsLeftAlone_AndManyLinesAreRead()
    {
        const string address = "github.com/testa,";
        var longest = Mail + "," + string.Concat(Enumerable.Repeat(address, (2_000 - Mail.Length - 1) / address.Length));

        Read([longest]).Links.ShouldBe(["github.com/testa"]);
        Read([longest + new string(' ', 2_001 - longest.Length)]).Links.ShouldBeEmpty();

        // And beside such a line: it says nothing about the lines next to it.
        var tooLong = new string('a', 2_001);
        Read([tooLong, "github.com/testa", Mail, "Exempelgatan 1", tooLong]).Links.ShouldBeEmpty();
        Read([Mail, "github.com/testa", tooLong]).Links.ShouldBeEmpty();
        Read([.. Enumerable.Range(0, 9_999).Select(i => $"github.com/testa{i}"), Mail]).Links.Count
            .ShouldBe(PersonalInfo.MaxLinks);
    }

    // ── The data file ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheShippedWords_AreLowerCase_AndNoLabelIsOnBothLists()
    {
        var words = ProfileLinkVocabulary.Shipped;

        words.Version.ShouldBe(3);
        words.ServiceLabels.Overlaps(words.SiteLabels).ShouldBeFalse();
        words.Captions.Overlaps(words.SiteLabels.Union(words.ServiceLabels)).ShouldBeFalse();
        string[] all = [.. words.ServiceLabels, .. words.SiteLabels, .. words.TopDomains, .. words.TopDomainsAfterWww, .. words.Captions,
            .. words.WordsForAnother, .. words.WordsBeforeAName, .. words.WordsAboutTheUser, .. words.StreetEndings, .. words.WordsBeforeAPlace, .. words.PersonalHeadings,
            .. words.Addresses.Select(a => a.Host + a.Path)];
        all.ShouldAllBe(word => word.Trim() == word && !word.Any(char.IsUpper) && !word.Contains(':'));
        words.TopDomains.ShouldNotContain("net"); // ASP.NET
        words.TopDomains.Overlaps(words.TopDomainsAfterWww).ShouldBeFalse();
    }
}
