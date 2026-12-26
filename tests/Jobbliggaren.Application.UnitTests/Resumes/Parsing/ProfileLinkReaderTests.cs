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

    private static ProfileLinkReader.Reading Read(
        IReadOnlyList<string> preamble, bool hasHeadings = true, IReadOnlyList<string>? contactBlock = null) =>
        ProfileLinkReader.Read(preamble, contactBlock ?? [], hasHeadings, Mail, Lexicon, Places);

    // ── Read, and cut from its line ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Testa Testsson | 070-174 06 05 | testa@example.com | LinkedIn: testa-testsson | Åkersberga",
        "LinkedIn: testa-testsson", "Testa Testsson | 070-174 06 05 | testa@example.com | Åkersberga")]
    [InlineData("testa@example.com | Åkersberga | LinkedIn: testa-testsson",
        "LinkedIn: testa-testsson", "testa@example.com | Åkersberga")]
    [InlineData("LinkedIn: testa-testsson | testa@example.com", "LinkedIn: testa-testsson", "testa@example.com")]
    [InlineData("testa@example.com | linkedin:testa_t", "linkedin:testa_t", "testa@example.com")]
    [InlineData("testa@example.com | LinkedIn: in/testa1", "LinkedIn: in/testa1", "testa@example.com")]
    [InlineData("testa@example.com linkedin.com/in/testa-testsson", "linkedin.com/in/testa-testsson", "testa@example.com")]
    [InlineData("E-post: testa@example.com GitHub: testa-t Tel: 070-174 06 05",
        "GitHub: testa-t", "E-post: testa@example.com  Tel: 070-174 06 05")]
    [InlineData("testa@example.com · www.example.se · 070-174 06 05", "www.example.se",
        "testa@example.com · 070-174 06 05")]
    [InlineData("testa@example.com | example.se", "example.se", "testa@example.com")]
    [InlineData("testa@example.com | Webb: www.example.se | Åkersberga", "Webb: www.example.se",
        "testa@example.com | Åkersberga")]
    [InlineData("Testa Testsson, Åkersberga, testa@example.com, github.com/testa", "github.com/testa",
        "Testa Testsson, Åkersberga, testa@example.com")]
    [InlineData("Testa Testsson, github.com/testa | testa@example.com", "github.com/testa",
        "Testa Testsson | testa@example.com")]
    [InlineData("Systemutvecklare | testa@example.com | Portfolio: https://example.com/testa?s=1", "Portfolio: https://example.com/testa?s=1",
        "Systemutvecklare | testa@example.com")]
    // On a line of its own: the address says itself that it is a profile, or its label does.
    [InlineData("https://www.linkedin.com/in/testa-testsson/", "https://www.linkedin.com/in/testa-testsson/", "")]
    [InlineData("se.linkedin.com/in/testa-testsson", "se.linkedin.com/in/testa-testsson", "")]
    [InlineData("• LinkedIn: linkedin.com/in/testa", "LinkedIn: linkedin.com/in/testa", "")]
    [InlineData("LinkedIn linkedin.com/in/testa", "LinkedIn linkedin.com/in/testa", "")]
    [InlineData("\uF0E1 linkedin.com/in/testa", "linkedin.com/in/testa", "")]
    [InlineData("\uF0E1linkedin.com/in/testa", "linkedin.com/in/testa", "")]
    [InlineData("Min hemsida: example.se", "Min hemsida: example.se", "")]
    [InlineData("Portfolio: www.example.se/arbeten", "Portfolio: www.example.se/arbeten", "")]
    public void ALink_IsReadWordForWord_AndTheRestOfTheLineIsKept(string line, string link, string rest)
    {
        var reading = Read([line]);

        reading.Links.ShouldBe([link]);
        reading.Preamble.ShouldBe([rest]);
    }

    // ── Left where it stood, to the letter ──────────────────────────────────────────────────────────

    [Theory]
    // Words after a label.
    [InlineData("Webb: HTML, CSS, JavaScript")]
    [InlineData("testa@example.com | Webb: HTML")]
    [InlineData("testa@example.com | Portfolio: bifogad")]
    [InlineData("testa@example.com | Portfolio: test-arbeten")]
    [InlineData("testa@example.com | LinkedIn: bifogad")]
    [InlineData("testa@example.com | LinkedIn: Testa Testsson")]
    [InlineData("testa@example.com | GitHub: 2021-2024")]
    [InlineData("LinkedIn")]
    [InlineData("LinkedIn:")]
    [InlineData("LinkedIn: testa-testsson")] // a user name far from any contact text
    // A sentence, or an item in one.
    [InlineData("Se mina projekt, www.example.se, för fler exempel.")]
    [InlineData("Se mina projekt, github.com/testa, för fler exempel")]
    [InlineData("Mejla testa@example.com, se www.example.se, eller ring 070-174 06 05")]
    [InlineData("Portfolio: se testa@example.com för exempel på mitt arbete.")]
    [InlineData("Läs mer på github.com/testa")]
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
    // An address that does not say whose it is, with no contact text beside it.
    [InlineData("www.example.se")]
    [InlineData("Exempelbolaget AB | www.example.se")]
    // A personnummer, plain or behind an escape.
    [InlineData("testa@example.com | LinkedIn: testa-811218-9876")]
    [InlineData("testa@example.com | https://example.com/811218%2D9876")]
    [InlineData("testa@example.com | https://example.com/811218%252D9876")]
    [InlineData("testa@example.com | LinkedIn: testa-1981-12-18-9876")]
    // A page of a service with no name in its path.
    [InlineData("testa@example.com | github.com/?tab=repositories")]
    public void AnythingElse_StaysAsItStood(string line)
    {
        var reading = Read([line]);

        reading.Links.ShouldBeEmpty();
        reading.Preamble.ShouldBe([line]);
    }

    // ── Where a line stands ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void OnTheLinesBesideContactText_AnAddressWithoutALabelAndAUserNameAreRead()
    {
        var reading = Read(["Testa Testsson", "LinkedIn: testa-testsson", "www.example.se", "", Mail, "example.org", "Testare", "example.com"]);

        reading.Links.ShouldBe(["LinkedIn: testa-testsson", "www.example.se", "example.org"]);
        reading.Preamble.ShouldBe(["Testa Testsson", "", "", "", Mail, "", "Testare", "example.com"]);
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
        reading.Preamble.ShouldBe([$"Testa Testsson | {Mail}", cv[1], cv[2]]);
    }

    [Fact]
    public void UnderAContactHeading_EveryLineIsContactText()
    {
        Read([], contactBlock: ["LinkedIn: testa-testsson", "Gata 1", "www.example.se"]).Links
            .ShouldBe(["LinkedIn: testa-testsson", "www.example.se"]);
    }

    // Half an address must not be saved as a whole one.
    [Theory]
    [InlineData("sson-12345", false)]
    [InlineData("/projekt", false)]
    [InlineData("070-174 06 05", true)]
    [InlineData("github.com/testa", true)]
    [InlineData("Åkersberga", true)]
    [InlineData("testare i ett team", true)]
    [InlineData("", true)]
    public void ALinkThatMayGoOnOnTheLineBelow_IsLeft(string below, bool isRead)
    {
        const string address = "linkedin.com/in/testa-test";

        Read([address, below]).Links.Contains(address).ShouldBe(isRead);
    }

    // ── Five, and each once ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheSameAddressTwice_IsOneLink_AndTheSixthStaysInTheText()
    {
        var reading = Read(
        [
            "https://www.github.com/testa/", "github.com/testa", "github.com/testa2", "github.com/testa3",
            "github.com/testa4", "github.com/testa5", "github.com/testa6",
        ]);

        reading.Links.ShouldBe(
            ["https://www.github.com/testa/", "github.com/testa2", "github.com/testa3", "github.com/testa4", "github.com/testa5"]);
        reading.Preamble.ShouldBe(["", "", "", "", "", "", "github.com/testa6"]);
    }

    [Fact]
    public void AddressesThatDifferInTheCaseOfThePath_AreTwoLinks_AndTheCaseOfTheHostIsNoDifference()
    {
        var reading = Read(["testa@example.com | example.se/A1 | example.se/a1 | EXAMPLE.se/A1"]);

        reading.Links.ShouldBe(["example.se/A1", "example.se/a1"]);
        reading.Preamble.ShouldBe(["testa@example.com"]);
    }

    // The same user name at two services is two links. Taken for one, the second would be cut and lost.
    [Fact]
    public void TheSameUserNameAtTwoServices_IsTwoLinks()
    {
        var reading = Read(["testa@example.com | LinkedIn: testa-testsson | GitHub: testa-testsson"]);

        reading.Links.ShouldBe(["LinkedIn: testa-testsson", "GitHub: testa-testsson"]);
        reading.Preamble.ShouldBe(["testa@example.com"]);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void ALinkOverTheLimit_IsLeft_NotShortened(int over, bool isRead)
    {
        var address = "github.com/" + new string('a', PersonalInfo.MaxLinkLength - "github.com/".Length + over);

        Read([address]).Links.ShouldBe(isRead ? [address] : []);
    }

    // Whatever the line is made of: every item that is no link is still there, in order, and a link is
    // either in the text or on the list.
    [Fact]
    public void NoTextIsEverLost_WhateverTheLineIsMadeOf()
    {
        string[] others =
        [
            "Testa Testsson", "Systemutvecklare", Mail, "070-174 06 05", "Åkersberga", "Gata 1", "123 45 Åkersberga",
            "Webb: HTML", "van vid webb.", "E-post:", "bifogad", "ASP.NET", "",
        ];
        string[] links =
        [
            "LinkedIn: testa-testsson", "github.com/testa", "www.example.se", "example.org", "Portfolio: https://example.com/a",
        ];
        string[] separators = [" | ", ", ", " · ", "; ", " • ", " "];
        var random = new Random(2356);
        var read = 0;

        for (var round = 0; round < 3_000; round++)
        {
            var items = Enumerable.Range(0, random.Next(1, 7))
                .Select(_ => random.Next(3) == 0 ? links[random.Next(links.Length)] : others[random.Next(others.Length)])
                .ToList();
            var line = string.Concat(items.Select((item, i) => i == 0 ? item : separators[random.Next(separators.Length)] + item));

            var reading = Read([line], hasHeadings: random.Next(2) == 0);
            read += reading.Links.Count;

            var rest = reading.Preamble.ShouldHaveSingleItem();
            var from = 0;
            foreach (var item in items.Where(item => !links.Contains(item)))
            {
                var at = rest.IndexOf(item, from, StringComparison.Ordinal);
                at.ShouldBeGreaterThanOrEqualTo(0, $"'{item}' is gone: '{line}' became '{rest}'");
                from = at + item.Length;
            }

            foreach (var item in items.Where(links.Contains))
                (rest.Contains(item, StringComparison.Ordinal) || reading.Links.Contains(item)).ShouldBeTrue(line);
        }

        read.ShouldBeGreaterThan(300); // the check is not empty
    }

    // A CV may hold 200 000 characters on 10 000 lines, and the reader runs in the import. A line longer
    // than any contact line is left alone, so no line costs the square of its length.
    [Fact]
    public void AVeryLongLine_IsLeftAlone_AndManyLinesAreRead()
    {
        var address = "github.com/testa,";
        var longest = string.Concat(Enumerable.Repeat(address, 2_000 / address.Length));

        Read([longest]).Links.ShouldBe(["github.com/testa"]);
        Read([longest + new string(' ', 2_001 - longest.Length)]).Links.ShouldBeEmpty();
        Read([.. Enumerable.Range(0, 9_999).Select(i => $"github.com/testa{i}"), Mail]).Links.Count
            .ShouldBe(PersonalInfo.MaxLinks);
    }

    // ── The data file ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheShippedWords_AreLowerCase_AndNoLabelIsOnBothLists()
    {
        var words = ProfileLinkVocabulary.Shipped;

        words.Version.ShouldBe(1);
        words.ServiceLabels.Overlaps(words.SiteLabels).ShouldBeFalse();
        string[] all = [.. words.ServiceLabels, .. words.SiteLabels, .. words.TopDomains, .. words.Addresses.Select(a => a.Host + a.Path)];
        all.ShouldAllBe(word => word.Trim() == word && !word.Any(char.IsUpper) && !word.Contains(':'));
        words.TopDomains.ShouldNotContain("net"); // ASP.NET
    }
}
