using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Infrastructure.Email;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

/// <summary>#1665 (ADR 0211): the periodic report's two parts, for each combination of sections.</summary>
public class EmailTemplatesPeriodicReportTests
{
    private const string BaseUrl = "https://jobbliggaren.se";
    private const string MatchHeading = "nya starka matchningar";
    private const string FollowHeading = "annonser från företag du följer";
    private const string Disclosure = "Några annonser kan saknas";

    private static readonly FollowedCompanyFilterSummary BothFilters = new(OnlyMatchedActive: true, LocationFilterActive: true);

    private static List<PeriodicReportAdItem> Items(string prefix, int count) =>
        [.. Enumerable.Range(1, Math.Min(count, PeriodicReportEmail.MaxItemsPerSection))
            .Select(i => new PeriodicReportAdItem($"{prefix} {i}", $"{prefix}bolag {i}"))];

    private static MatchReportContent Matches(int count) => new(Items("Match", count), new PeriodicReportCount(count, 50));

    private static FollowedCompanyReportContent Followed(int count, FollowedCompanyFilterSummary? filters = null) =>
        new(Items("Följd", count), new PeriodicReportCount(count, 100), filters);

    private static EmailTemplates.EmailContent Render(
        MatchReportContent? matches, FollowedCompanyReportContent? followed, string baseUrl = BaseUrl) =>
        EmailTemplates.PeriodicReport(baseUrl, new PeriodicReportEmail(matches, followed));

    private static string[] Parts(EmailTemplates.EmailContent mail) =>
        [MailText.Unwrapped(mail.PlainTextBody), MailText.Unwrapped(mail.HtmlBody)];

    [Fact]
    public void PeriodicReport_BothSections_ListsEachUnderItsCountWithItsOwnLink()
    {
        var mail = Render(Matches(3), Followed(2));

        mail.Subject.ShouldBe("Din rapport från Jobbliggaren");
        foreach (var part in Parts(mail))
        {
            string[] inOrder =
            [
                "3 nya starka matchningar", "Match 1, Matchbolag 1", "Match 3, Matchbolag 3", $"{BaseUrl}/matchningar",
                "2 nya annonser från företag du följer", "Följd 1, Följdbolag 1", "Följd 2, Följdbolag 2",
                $"{BaseUrl}/foretag/bevakade/nya", $"{BaseUrl}/mina-sidor/notiser",
            ];
            var positions = inOrder.Select(text => part.LastIndexOf(text, StringComparison.Ordinal)).ToList();
            positions.ShouldAllBe(position => position >= 0);
            positions.ShouldBe(positions.Order());
        }

        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading("3 nya starka matchningar", isFirst: true).ToString());
        mail.HtmlBody.ShouldContain(
            EmailHtml.SectionHeading("2 nya annonser från företag du följer", isFirst: false).ToString());
        mail.HtmlBody.ShouldContain(">Öppna dina matchningar<");
        mail.HtmlBody.ShouldContain(">Öppna nya annonser<");
    }

    [Fact]
    public void PeriodicReport_MatchesOnly_LeavesNoTraceOfTheOtherSection()
    {
        foreach (var part in Parts(Render(Matches(2), followed: null)))
        {
            part.ShouldContain(MatchHeading);
            part.ShouldNotContain("följer");
            part.ShouldNotContain("/foretag");
            part.ShouldNotContain("Nya annonser via e-post");
        }
    }

    [Fact]
    public void PeriodicReport_FollowedCompaniesOnly_LeavesNoTraceOfTheOtherSection()
    {
        foreach (var part in Parts(Render(matches: null, Followed(2))))
        {
            part.ShouldContain(FollowHeading);
            part.ShouldNotContain("matchning");
            part.ShouldNotContain("Matchningar");
            part.ShouldNotContain("bevakning av nya annonser");
        }
    }

    [Theory]
    [InlineData(1, "1 ny stark matchning")]
    [InlineData(50, "50 nya starka matchningar")]
    [InlineData(51, "Fler än 50 nya starka matchningar")]
    public void PeriodicReport_MatchCount_IsExactUpToWhatThePageShows(int count, string heading)
    {
        var mail = Render(Matches(count), followed: null);

        MailText.PlainParagraphs(mail.PlainTextBody)[0].ShouldStartWith(heading + " ");
        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading(heading, isFirst: true).ToString());
    }

    [Theory]
    [InlineData(1, "1 ny annons från företag du följer")]
    [InlineData(100, "100 nya annonser från företag du följer")]
    [InlineData(101, "Fler än 100 nya annonser från företag du följer")]
    public void PeriodicReport_FollowCount_IsExactUpToWhatThePageShows(int count, string heading)
    {
        var mail = Render(matches: null, Followed(count));

        MailText.PlainParagraphs(mail.PlainTextBody)[0].ShouldStartWith(heading + " ");
        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading(heading, isFirst: true).ToString());
    }

    [Theory]
    [InlineData(10, null)]
    [InlineData(11, "Och 1 till.")]
    [InlineData(50, "Och 40 till.")]
    [InlineData(51, null)] // the heading says "Fler än 50", so an exact remainder would contradict it
    public void PeriodicReport_AboveTheCap_SaysHowManyMore(int count, string? line)
    {
        foreach (var part in Parts(Render(Matches(count), followed: null)))
        {
            if (line is null)
                Regex.IsMatch(part, @"[Oo]ch \d+ till\.").ShouldBeFalse();
            else
                part.ShouldContain(line);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PeriodicReport_AFilterIsActive_DisclosesItOnceWithoutNamingIt(bool onlyMatched, bool location)
    {
        var mail = Render(matches: null, Followed(12, new FollowedCompanyFilterSummary(onlyMatched, location)));

        foreach (var part in Parts(mail))
        {
            Regex.Count(part, Disclosure).ShouldBe(1);
            part.ShouldNotContain("matchande");
            part.ShouldNotContain("ortsfilter");
            var more = part.IndexOf("Och 2 till.", StringComparison.Ordinal);
            var disclosure = part.IndexOf(Disclosure, StringComparison.Ordinal);
            var action = part.LastIndexOf("Öppna nya annonser", StringComparison.Ordinal);
            more.ShouldBeGreaterThan(-1);
            disclosure.ShouldBeGreaterThan(more);
            action.ShouldBeGreaterThan(disclosure);
        }

        mail.HtmlBody.ShouldContain($"href=\"{BaseUrl}/foretag\"");
        MailText.PlainParagraphs(mail.PlainTextBody).ShouldContain(paragraph =>
            paragraph.StartsWith(Disclosure, StringComparison.Ordinal)
            && paragraph.EndsWith($"{BaseUrl}/foretag", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PeriodicReport_NoActiveFilter_DisclosesNothing(bool emptySummary)
    {
        var mail = Render(Matches(1), Followed(1, emptySummary ? new FollowedCompanyFilterSummary(false, false) : null));

        foreach (var part in Parts(mail))
            part.ShouldNotContain(Disclosure);
        mail.HtmlBody.ShouldNotContain($"href=\"{BaseUrl}/foretag\"");
    }

    // The footer as security-auditor signed it (#1665, T6): the switches of the sections in this mail and no other.
    [Theory]
    [InlineData(true, true, "e-postnotiser, bevakning av nya annonser, ”Matchningar i rapporten” och ”Nya annonser via e-post” för företag du följer")]
    [InlineData(true, false, "e-postnotiser, bevakning av nya annonser och ”Matchningar i rapporten”")]
    [InlineData(false, true, "e-postnotiser och ”Nya annonser via e-post” för företag du följer")]
    public void PeriodicReport_TheReason_NamesTheSwitchesOfTheSectionsInThisMail(bool matches, bool follow, string switches)
    {
        var mail = Render(matches ? Matches(1) : null, follow ? Followed(1) : null);
        var reason = $"Du får rapporten för att det här är på hos dig: {switches}. "
            + "Du kan ändra hur ofta den kommer, eller stänga av den helt eller delvis";

        MailText.PlainParagraphs(mail.PlainTextBody)
            .ShouldContain($"{reason}, i dina inställningar: {BaseUrl}/mina-sidor/notiser");
        MailText.HtmlParagraphs(mail.HtmlBody).ShouldContain($"{reason}: Ändra dina inställningar");
        mail.HtmlBody.ShouldContain($"href=\"{BaseUrl}/mina-sidor/notiser\"");
    }

    // The subject and the inbox preview may show on a lock screen.
    [Fact]
    public void PeriodicReport_SubjectAndPreview_CarryCountsAndNoAd()
    {
        var mail = Render(Matches(3), Followed(2, BothFilters));

        MailSubject.ShouldCarryNoCodeLinkOrToken(mail);
        mail.HtmlBody.ShouldContain(
            $">3 nya starka matchningar, 2 nya annonser från företag du följer{EmailHtml.PreheaderFiller}</div>");
        mail.Subject.ShouldNotContain("Match 1");
    }

    [Fact]
    public void PeriodicReport_TheTextPart_SeparatesEveryParagraphWithOneBlankLine()
    {
        var text = Render(Matches(12), Followed(12, BothFilters)).PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal);

        text.ShouldNotContain("\n\n\n");
        text.ShouldContain("\n\nOch 2 till.\n\n");
        text.ShouldContain("\n\n" + Disclosure);
        text.ShouldStartWith("12 nya starka matchningar\n- Match 1, Matchbolag 1\n");
    }

    [Fact]
    public void PeriodicReport_CarriesNoGradeNumberAddressOrShouting()
    {
        var mail = Render(Matches(12), Followed(12, BothFilters));

        foreach (var text in new[] { mail.Subject, mail.PlainTextBody })
        {
            text.ShouldNotContain("!");
            text.ShouldNotContain("—");
            text.ShouldNotContain("@");
            text.ShouldNotContain("%");
        }

        MailText.Unwrapped(mail.PlainTextBody).ShouldNotContain("Slå på");
        MailText.Unwrapped(mail.HtmlBody).ShouldNotContain("Slå på");
    }

    [Fact]
    public void PeriodicReport_BaseUrlWithATrailingSlash_GivesNoDoubleSlash()
    {
        var mail = Render(Matches(1), Followed(1, BothFilters), BaseUrl + "/");

        mail.PlainTextBody.ShouldNotContain("se//");
        mail.HtmlBody.ShouldNotContain("se//");
    }
}
