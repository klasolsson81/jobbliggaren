using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>#2356 (ADR 0215): the profile links through the whole parse.</summary>
public class ProfileLinkImportTests
{
    private const string Job = "Experience\nQA Engineer — Exempelbolaget AB\n2021 – 2024\nwww.exempelbolaget.se";

    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    private ParsedResumeContent Parse(string top) => _sut.Segment($"{top}\n\n{Job}").Content;

    // The issue's own row, with the link before the place, after it, and on a line of its own.
    [Theory]
    [InlineData("Testa Testsson | 070-174 06 05 | testa@example.com | LinkedIn: testa-testsson | Åkersberga")]
    [InlineData("Testa Testsson | 070-174 06 05 | testa@example.com | Åkersberga | LinkedIn: testa-testsson")]
    [InlineData("Testa Testsson\n070-174 06 05\ntesta@example.com\nLinkedIn: testa-testsson\nÅkersberga")]
    public void ALinkInTheContactPart_IsRead_WhereverItStands(string top)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBe(["LinkedIn: testa-testsson"]);
        content.Contact.FullName.ShouldBe("Testa Testsson");
        content.Contact.Location.ShouldBe("Åkersberga");
        content.Contact.Phone.ShouldBe("070-174 06 05");
        content.Preamble.ShouldBeNull();
    }

    // A link is no contact text: it does not end the contact block, so the prose above it survives.
    [Theory]
    [InlineData("Testare med vana av webb.\nTrivs i team.\ngithub.com/testa", "Testare med vana av webb.\nTrivs i team.")]
    [InlineData("testa@example.com\nTestare med vana av webb\ngithub.com/testa", "Testare med vana av webb")]
    public void ProseAboveALink_Survives(string top, string preamble)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBe(["github.com/testa"]);
        content.Preamble.ShouldBe(preamble);
    }

    // Text that is no link is still where it was.
    [Theory]
    [InlineData("testa@example.com\nWebb: HTML, CSS, JavaScript")]
    [InlineData("testa@example.com\nPortfolio: bifogad")]
    [InlineData("testa@example.com\nSe mina projekt, www.example.se, för fler exempel.")]
    public void TextThatIsNoLink_StaysInThePreamble(string top)
    {
        var content = Parse(top);

        content.Contact.Links.ShouldBeEmpty();
        content.Preamble.ShouldBe(top.Split('\n')[1]);
    }

    [Fact]
    public void TheDigitsOfAnAddress_AreNoPhoneNumber()
    {
        var content = Parse("linkedin.com/in/testa-0701740605 | testa@example.com\n08-465 004 05");

        content.Contact.Links.ShouldBe(["linkedin.com/in/testa-0701740605"]);
        content.Contact.Phone.ShouldBe("08-465 004 05");
    }

    // The digits on each side of a link are two numbers, also when the link is taken out between them.
    [Theory]
    [InlineData("070-174 06 05", "070-174 06 05\nlinkedin.com/in/testa\n412 58 Göteborg")]
    [InlineData("+46 70 174 06 05", "+46 70 174 06 05\nlinkedin.com/in/testa\n412 58 Göteborg")]
    [InlineData("070-174 06 05", "070-174 06 05\nlinkedin.com/in/testa\n1990-05-12 Göteborg")]
    [InlineData(null, "testa@example.com | 040101 linkedin.com/in/testa 2384")]
    public void ALinkBetweenDigits_DoesNotJoinThemToOnePhoneNumber(string? phone, string contact)
    {
        var content = Parse($"Testa Testsson\n{contact}");

        content.Contact.Links.ShouldBe(["linkedin.com/in/testa"]);
        content.Contact.Phone.ShouldBe(phone);
    }

    // The address is cut from the unsorted text as contact text, so its town has to reach the place field.
    [Fact]
    public void ALinkRightAfterAPostalAddress_DoesNotHideTheTown()
    {
        var content = Parse("Testa Testsson | testa@example.com | 412 58 Göteborg linkedin.com/in/testa");

        content.Contact.Links.ShouldBe(["linkedin.com/in/testa"]);
        content.Contact.Location.ShouldBe("Göteborg");
        content.Preamble.ShouldBeNull();
    }

    [Fact]
    public void ALinkUnderAContactHeading_IsRead_AndOneUnderAJobIsNot()
    {
        Parse("Testa Testsson\n\nKontakt\ntesta@example.com\nwww.example.se")
            .Contact.Links.ShouldBe(["www.example.se"]);
    }

    [Fact]
    public void WithoutAHeading_OnlyTheRowWithTheCvsOwnMail_IsRead()
    {
        var content = _sut.Segment(
            "Testa Testsson\ntesta@example.com | github.com/testa\nJobbade med github.com/exempelbolaget i fem år").Content;

        content.Contact.Links.ShouldBe(["github.com/testa"]);
        content.Preamble.ShouldNotBeNull().ShouldContain("github.com/exempelbolaget");
    }
}
