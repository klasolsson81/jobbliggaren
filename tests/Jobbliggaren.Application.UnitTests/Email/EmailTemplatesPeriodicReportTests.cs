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
        [.. Enumerable.Range(1, Math.Min(count, PeriodicReportEmail.MaxItemsPerList))
            .Select(i => new PeriodicReportAdItem($"{prefix} {i}", $"{prefix}bolag {i}"))];

    private static MatchReportList List(string prefix, int count) =>
        new(Items(prefix, count), new PeriodicReportCount(count, 50));

    private static MatchReportContent Matches(int strong) => new(Top: null, List("Match", strong), Good: null);

    private static MatchReportContent GoodOnly(int good) => new(Top: null, Strong: null, List("Bra", good));

    private static MatchReportContent WithTop(int top, MatchReportList? strong = null, MatchReportList? good = null) =>
        new(List("Topp", top), strong, good);

    private static FollowedCompanyReportContent Followed(int count, FollowedCompanyFilterSummary? filters = null) =>
        new(Items("Följd", count), new PeriodicReportCount(count, 100), filters);

    private static CriterionReportContent Criteria(int count) =>
        new(Items("Bransch", count), new PeriodicReportCount(count, 100));

    private static EmailTemplates.EmailContent Render(
        MatchReportContent? matches,
        FollowedCompanyReportContent? followed,
        string baseUrl = BaseUrl,
        CriterionReportContent? criteria = null) =>
        EmailTemplates.PeriodicReport(baseUrl, new PeriodicReportEmail(matches, followed, criteria));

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

    // #1665, K9, K11, K12: the section, its link without an id, and SCB's source last in it.
    [Fact]
    public void PeriodicReport_EverySection_PutsTheBranschbevakningarLast_WithTheirSourceAtTheEnd()
    {
        var mail = Render(Matches(1), Followed(1), criteria: Criteria(12));

        foreach (var part in Parts(mail))
        {
            string[] inOrder =
            [
                "Öppna nya annonser", "12 nya annonser från dina branschbevakningar", "Bransch 1, Branschbolag 1",
                "Och 2 till.", "Öppna dina branschbevakningar", "Källa: SCB, egen bearbetning.", "Du får rapporten",
            ];
            var positions = inOrder.Select(text => part.LastIndexOf(text, StringComparison.Ordinal)).ToList();
            positions.ShouldAllBe(position => position >= 0);
            positions.ShouldBe(positions.Order());
            Regex.Count(part, "Källa: SCB").ShouldBe(1);
        }

        mail.HtmlBody.ShouldContain($"href=\"{BaseUrl}/foretag/branschbevakningar\"");
        MailText.PlainParagraphs(mail.PlainTextBody)
            .ShouldContain($"Öppna dina branschbevakningar: {BaseUrl}/foretag/branschbevakningar");
        mail.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal).ShouldNotContain("\n\n\n");
    }

    [Fact]
    public void PeriodicReport_BranschbevakningarOnly_LeavesNoTraceOfTheOtherSections()
    {
        foreach (var part in Parts(Render(matches: null, followed: null, criteria: Criteria(2))))
        {
            part.ShouldContain("2 nya annonser från dina branschbevakningar");
            part.ShouldNotContain("atchning");
            part.ShouldNotContain("följer");
            part.ShouldNotContain("bevakning av nya annonser");
        }
    }

    [Fact]
    public void PeriodicReport_WithoutBranschbevakningar_LeavesNoTraceOfThem()
    {
        foreach (var part in Parts(Render(Matches(2), Followed(2, BothFilters))))
        {
            part.ShouldNotContain("ransch");
            part.ShouldNotContain("SCB");
        }
    }

    [Theory]
    [InlineData(1, "1 ny annons från dina branschbevakningar")]
    [InlineData(100, "100 nya annonser från dina branschbevakningar")]
    [InlineData(101, "Fler än 100 nya annonser från dina branschbevakningar")]
    public void PeriodicReport_BranschbevakningCount_IsExactUpToWhatThePageShows(int count, string heading)
    {
        var mail = Render(matches: null, followed: null, criteria: Criteria(count));

        MailText.PlainParagraphs(mail.PlainTextBody)[0].ShouldStartWith(heading + " ");
        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading(heading, isFirst: true).ToString());
    }

    // #1665 (ADR 0211, Amendment 2026-12-26): Good matches are listed like the Strong ones, under a heading of their own.
    [Fact]
    public void PeriodicReport_GoodMatchesOnly_AreListedUnderTheirOwnCount_WithNoWordOfTheOtherGrades()
    {
        var mail = Render(GoodOnly(7), followed: null);

        foreach (var part in Parts(mail))
        {
            string[] inOrder = ["7 nya bra matchningar", "Bra 1, Brabolag 1", "Bra 7, Brabolag 7", $"{BaseUrl}/matchningar"];
            var positions = inOrder.Select(text => part.LastIndexOf(text, StringComparison.Ordinal)).ToList();
            positions.ShouldAllBe(position => position >= 0);
            positions.ShouldBe(positions.Order());
            part.ShouldNotContain("stark", Case.Insensitive);
            part.ShouldNotContain("toppmatchning", Case.Insensitive);
        }

        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading("7 nya bra matchningar", isFirst: true).ToString());
        mail.HtmlBody.ShouldContain($">7 nya bra matchningar{EmailHtml.PreheaderFiller}</div>");
    }

    [Fact]
    public void PeriodicReport_StrongAndGoodMatches_AreAListEach_StrongFirst_WithOneLink()
    {
        var mail = Render(new MatchReportContent(null, List("Match", 12), List("Bra", 15), new OtherMatchCounts(0, 3, 3)), Followed(1));

        foreach (var part in Parts(mail))
        {
            string[] inOrder =
            [
                "12 nya starka matchningar", "Match 10, Matchbolag 10", "Och 2 till.", "15 nya bra matchningar",
                "Bra 10, Brabolag 10", "Och 5 till.", "Du har också fått 3 toppmatchningar.", "Öppna dina matchningar",
                "1 ny annons från företag du följer",
            ];
            var positions = inOrder.Select(text => part.LastIndexOf(text, StringComparison.Ordinal)).ToList();
            positions.ShouldAllBe(position => position >= 0);
            positions.ShouldBe(positions.Order());
            Regex.Count(part, "Öppna dina matchningar").ShouldBe(1);
        }

        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading("15 nya bra matchningar", isFirst: false).ToString());
        var text = mail.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal);
        text.ShouldNotContain("\n\n\n");
        text.ShouldContain("\n\nOch 2 till.\n\n15 nya bra matchningar\n- Bra 1, Brabolag 1\n");
    }

    // A list that shows all its rows has no "Och N till." before the next heading, so the blank line is the heading's own.
    [Fact]
    public void PeriodicReport_TheTextPart_KeepsABlankLineBetweenTwoShortLists()
    {
        var text = Render(new MatchReportContent(null, List("Match", 1), List("Bra", 1)), followed: null)
            .PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal);

        text.ShouldStartWith(
            "1 ny stark matchning\n- Match 1, Matchbolag 1\n\n1 ny bra matchning\n- Bra 1, Brabolag 1\n\nÖppna dina matchningar:\n");
    }

    // #1665: the Top matches stand first. Some may have been mailed before, so the heading never calls them new.
    [Fact]
    public void PeriodicReport_TheTopMatches_AreTheFirstList_WithOneLinkForTheSection()
    {
        var mail = Render(WithTop(12, List("Match", 1), List("Bra", 1)), Followed(1));

        foreach (var part in Parts(mail))
        {
            string[] inOrder =
            [
                "12 toppmatchningar", "Topp 1, Toppbolag 1", "Topp 10, Toppbolag 10",
                "Och 2 till.", "1 ny stark matchning", "1 ny bra matchning", "Öppna dina matchningar",
                "1 ny annons från företag du följer",
            ];
            var positions = inOrder.Select(text => part.LastIndexOf(text, StringComparison.Ordinal)).ToList();
            positions.ShouldAllBe(position => position >= 0);
            positions.ShouldBe(positions.Order());
            Regex.Count(part, "Öppna dina matchningar").ShouldBe(1);
            part.ShouldNotContain("redan");
            part.ShouldNotContain("nya toppmatchningar");
        }

        mail.HtmlBody.ShouldContain(
            EmailHtml.SectionHeading("12 toppmatchningar", isFirst: true).ToString());
        mail.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal).ShouldNotContain("\n\n\n");
    }

    [Theory]
    [InlineData(1, "1 toppmatchning")]
    [InlineData(50, "50 toppmatchningar")]
    [InlineData(51, "Fler än 50 toppmatchningar")]
    public void PeriodicReport_TopCount_IsExactUpToWhatThePageShows_AndNeverSaysNew(int count, string heading)
    {
        var mail = Render(WithTop(count), Followed(1));

        MailText.PlainParagraphs(mail.PlainTextBody)[0].ShouldStartWith(heading + " ");
        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading(heading, isFirst: true).ToString());
    }

    // The Top list's number covers matches the list may not name, so "Och N till." may stand under fewer than ten. The
    // line at the end then counts Good ones alone.
    [Theory]
    [InlineData(4, 5, 5, "5 toppmatchningar", "Och 1 till.")]
    [InlineData(10, 16, 16, "16 toppmatchningar", "Och 6 till.")]
    [InlineData(3, 54, 53, "Fler än 53 toppmatchningar", null)]
    public void PeriodicReport_TheTopNumber_IsOneNumber_AndTheLineUnderTheListIsWhatTheListLeavesOut(
        int listed, int total, int limit, string heading, string? remainder)
    {
        var top = new MatchReportList(Items("Topp", listed), new PeriodicReportCount(total, limit));
        var mail = Render(new MatchReportContent(top, null, null, new OtherMatchCounts(7, 0, 7)), followed: null);

        mail.HtmlBody.ShouldContain(EmailHtml.SectionHeading(heading, isFirst: true).ToString());
        foreach (var part in Parts(mail))
        {
            part.ShouldContain(heading);
            Regex.Matches(part, @"Och \d+ till\.").Select(match => match.Value)
                .ShouldBe(remainder is null ? [] : [remainder]);
            part.ShouldContain("Du har också fått 7 bra matchningar.");
        }
    }

    // What the mail does not list is a number beside the lists: Top and Good, each when the mail has no list of it. Each
    // grade is named only when it is counted.
    [Theory]
    [InlineData(0, 1, 1, "Du har också fått 1 toppmatchning.")]
    [InlineData(0, 3, 3, "Du har också fått 3 toppmatchningar.")]
    [InlineData(0, 4, 3, "Du har också fått fler än 3 toppmatchningar.")]
    [InlineData(0, 2, 1, "Du har också fått fler än 1 toppmatchning.")]
    [InlineData(1, 0, 1, "Du har också fått 1 bra matchning.")]
    [InlineData(7, 0, 7, "Du har också fått 7 bra matchningar.")]
    [InlineData(60, 0, 45, "Du har också fått fler än 45 bra matchningar.")]
    [InlineData(1, 1, 2, "Du har också fått 1 bra matchning och 1 toppmatchning.")]
    [InlineData(7, 2, 9, "Du har också fått 7 bra matchningar och 2 toppmatchningar.")]
    [InlineData(60, 2, 40, "Du har också fått fler än 40 bra matchningar och toppmatchningar.")]
    public void PeriodicReport_TheMatchesThatAreNotListed_AreOneSentenceBeforeTheLink(
        int good, int top, int limit, string sentence)
    {
        var mail = Render(Matches(12) with { Others = new OtherMatchCounts(good, top, limit) }, followed: null);

        foreach (var part in Parts(mail))
        {
            var at = part.IndexOf(sentence, StringComparison.Ordinal);
            at.ShouldBeGreaterThan(part.IndexOf("Och 2 till.", StringComparison.Ordinal));
            at.ShouldBeLessThan(part.LastIndexOf("Öppna dina matchningar", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void PeriodicReport_WithoutOtherMatches_SaysNothingAboutThem()
    {
        foreach (var part in Parts(Render(Matches(2), followed: null)))
            part.ShouldNotContain("också fått");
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
    [InlineData(1, "1 ny bra matchning")]
    [InlineData(50, "50 nya bra matchningar")]
    [InlineData(51, "Fler än 50 nya bra matchningar")]
    public void PeriodicReport_GoodMatchCount_IsExactUpToWhatThePageShows(int count, string heading)
    {
        var mail = Render(GoodOnly(count), followed: null);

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

    // The footer as security-auditor signed it (#1665, T6): the report's switch, and those of the parts in this mail and no other.
    [Theory]
    [InlineData(true, true, false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar” och ”Företag du följer”")]
    [InlineData(true, false, false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser och ”Starka matchningar”")]
    [InlineData(false, true, false, "e-postnotiser, ”Rapporten” och ”Företag du följer”")]
    [InlineData(true, true, true, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar”, ”Företag du följer” och ”Branschbevakningar”")]
    [InlineData(true, false, true, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar” och ”Branschbevakningar”")]
    [InlineData(false, true, true, "e-postnotiser, ”Rapporten”, ”Företag du följer” och ”Branschbevakningar”")]
    [InlineData(false, false, true, "e-postnotiser, ”Rapporten” och ”Branschbevakningar”")]
    public void PeriodicReport_TheReason_NamesTheSwitchesOfTheSectionsInThisMail(
        bool matches, bool follow, bool criteria, string switches)
    {
        var mail = Render(
            matches ? Matches(1) : null, follow ? Followed(1) : null, criteria: criteria ? Criteria(1) : null);
        var reason = $"Du får rapporten för att det här är på hos dig: {switches}. "
            + "Du kan ändra hur ofta den kommer, eller stänga av den helt eller delvis";

        MailText.PlainParagraphs(mail.PlainTextBody)
            .ShouldContain($"{reason}, i dina inställningar: {BaseUrl}/mina-sidor/notiser");
        MailText.HtmlParagraphs(mail.HtmlBody).ShouldContain($"{reason}: Ändra dina inställningar");
        mail.HtmlBody.ShouldContain($"href=\"{BaseUrl}/mina-sidor/notiser\"");
    }

    // #1665: each grade's switch is named only when the mail lists that grade.
    [Theory]
    [InlineData(false, false, false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser och ”Bra matchningar”")]
    [InlineData(true, false, false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar” och ”Bra matchningar”")]
    [InlineData(true, true, false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar”, ”Bra matchningar” och ”Företag du följer”")]
    [InlineData(false, false, true, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Bra matchningar” och ”Branschbevakningar”")]
    [InlineData(true, true, true, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Starka matchningar”, ”Bra matchningar”, ”Företag du följer” och ”Branschbevakningar”")]
    public void PeriodicReport_WithGoodMatchesListed_TheReasonNamesTheSwitchOfEachGradeListed(
        bool strong, bool follow, bool criteria, string switches)
    {
        var mail = Render(
            new MatchReportContent(null, strong ? List("Match", 1) : null, List("Bra", 1)),
            follow ? Followed(1) : null,
            criteria: criteria ? Criteria(1) : null);

        MailText.PlainParagraphs(mail.PlainTextBody).ShouldContain(paragraph =>
            paragraph.StartsWith($"Du får rapporten för att det här är på hos dig: {switches}. ", StringComparison.Ordinal));
        MailText.HtmlParagraphs(mail.HtmlBody).ShouldContain(paragraph =>
            paragraph.StartsWith($"Du får rapporten för att det här är på hos dig: {switches}. ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Toppmatchningar” och ”Företag du följer”")]
    [InlineData(true, "e-postnotiser, ”Rapporten”, bevakning av nya annonser, ”Toppmatchningar”, ”Bra matchningar” och ”Företag du följer”")]
    public void PeriodicReport_WithTopMatchesListed_TheReasonNamesTheirSwitchInTheReport(bool good, string switches)
    {
        var mail = Render(WithTop(1, good: good ? List("Bra", 1) : null), Followed(1));

        MailText.PlainParagraphs(mail.PlainTextBody).ShouldContain(paragraph =>
            paragraph.StartsWith($"Du får rapporten för att det här är på hos dig: {switches}. ", StringComparison.Ordinal));
        MailText.HtmlParagraphs(mail.HtmlBody).ShouldContain(paragraph =>
            paragraph.StartsWith($"Du får rapporten för att det här är på hos dig: {switches}. ", StringComparison.Ordinal));
    }

    [Fact]
    public void PeriodicReport_TopMatchesOnlyCounted_DoesNotNameTheirSwitch()
    {
        foreach (var part in Parts(Render(Matches(1) with { Others = new OtherMatchCounts(0, 4, 4) }, followed: null)))
            part.ShouldNotContain("”Toppmatchningar”");
    }

    [Fact]
    public void PeriodicReport_GoodMatchesOnlyCounted_DoesNotNameTheirSwitch()
    {
        foreach (var part in Parts(Render(Matches(1) with { Others = new OtherMatchCounts(4, 0, 4) }, followed: null)))
            part.ShouldNotContain("”Bra matchningar”");
    }

    // The subject and the inbox preview may show on a lock screen.
    [Fact]
    public void PeriodicReport_SubjectAndPreview_CarryCountsAndNoAd()
    {
        var mail = Render(
            WithTop(2, List("Match", 3), List("Bra", 5)), Followed(2, BothFilters), criteria: Criteria(4));

        MailSubject.ShouldCarryNoCodeLinkOrToken(mail);
        mail.HtmlBody.ShouldContain(
            $">2 toppmatchningar, 3 nya starka matchningar, 5 nya bra matchningar, 2 nya annonser från företag du följer, 4 nya annonser från dina branschbevakningar{EmailHtml.PreheaderFiller}</div>");
        mail.Subject.ShouldBe("Din rapport från Jobbliggaren");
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
