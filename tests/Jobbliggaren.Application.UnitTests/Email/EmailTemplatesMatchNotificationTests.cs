using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Infrastructure.Email;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

/// <summary>
/// ADR 0080 Vag 4 PR-4a — locks the invariants of <see cref="EmailTemplates.MatchNotification"/>
/// (Infrastructure-internal, reachable via InternalsVisibleTo). These tests are NOT RED-first;
/// the production template already compiles. They pin the GDPR + civic-tone + Goodhart
/// invariants so a future edit cannot silently regress them.
///
/// The single load-bearing invariant: the settings link (<c>{baseUrl}/mina-sidor/notiser</c>, the page
/// where the e-mails are switched off; the consent itself lives on Matchning since #2402)
/// is ALWAYS present in EVERY rendered body, regardless of item count. The
/// body must never carry PII (a recipient address, a personnummer, a score) — only public
/// ad fields + grade labels.
/// </summary>
public class EmailTemplatesMatchNotificationTests
{
    private const string BaseUrl = "https://jobbliggaren.se";

    private static readonly Guid AdId = Guid.Parse("0b7f3c1e-5a2d-4e8f-9c61-2d4a8e7b3f10");

    private static MatchNotificationItem Item(
        string title = "Backend-utvecklare",
        string company = "Acme AB",
        string grade = "Toppmatch",
        Guid? jobAdId = null) => new(jobAdId ?? AdId, title, company, grade);

    private static MatchNotificationEmail Direct(
        params MatchNotificationItem[] items) =>
        new(items);

    // --- Mandatory settings link, where the e-mails are switched off (HARD INVARIANT) ---

    [Fact]
    public void MatchNotification_ShouldAlwaysContainSettingsLink_ForDirectKind()
    {
        var content = Direct(Item());

        var email = EmailTemplates.MatchNotification(BaseUrl, content);

        email.PlainTextBody.ShouldContain($"{BaseUrl}/mina-sidor/notiser");
        email.HtmlBody.ShouldContain($"href=\"{BaseUrl}/mina-sidor/notiser\"");
    }

    [Theory]
    [InlineData("https://jobbliggaren.se/")]
    [InlineData("https://jobbliggaren.se")]
    public void MatchNotification_ShouldNotDoubleSlashSettingsLink_WhenBaseUrlHasTrailingSlash(string baseUrl)
    {
        var email = EmailTemplates.MatchNotification(baseUrl, Direct(Item()));

        email.PlainTextBody.ShouldContain("https://jobbliggaren.se/mina-sidor/notiser");
        email.PlainTextBody.ShouldNotContain("se//mina-sidor");
    }

    // --- Row 14 of ADR 0144 Decision 4, as security-auditor signed it for this mail (#2107, V6; #2413 "både") ---
    // The plain part is hard-wrapped, so both parts are compared paragraph by paragraph with whitespace
    // collapsed (MailText); the words and the punctuation stay verbatim.

    private const string DirectReasonPlain =
        "Du får detta för att du har slagit på bevakningen av nya annonser och för att både e-postnotiser och "
        + "”Toppmatchningar via e-post” är på. Du kan stänga av mejlen i dina inställningar:";

    private const string DirectReasonHtml =
        "Du får detta för att du har slagit på bevakningen av nya annonser och för att både e-postnotiser och "
        + "”Toppmatchningar via e-post” är på. Du kan stänga av mejlen:";

    private const string SettingsLinkText = "Ändra dina inställningar";

    [Fact]
    public void MatchNotification_ForADirectMail_CarriesTheSignedReasonVerbatimInBothParts()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, Direct(Item()));

        MailText.PlainParagraphs(email.PlainTextBody)
            .ShouldContain($"{DirectReasonPlain} {BaseUrl}/mina-sidor/notiser");
        MailText.HtmlParagraphs(email.HtmlBody).ShouldContain($"{DirectReasonHtml} {SettingsLinkText}");
        email.HtmlBody.ShouldContain(
            EmailHtml.LinkParagraph(DirectReasonHtml, $"{BaseUrl}/mina-sidor/notiser", SettingsLinkText).ToString());
    }

    // No cadence applies to a Toppmatch mail, so it never offers to change how often it comes.
    [Fact]
    public void MatchNotification_ForADirectMail_NeverMentionsHowOften()
    {
        foreach (var email in new[]
                 {
                     EmailTemplates.MatchNotification(BaseUrl, Direct(Item())),
                     EmailTemplates.MatchNotification(BaseUrl, BundledDirect()),
                 })
        {
            MailText.Unwrapped(email.PlainTextBody).ShouldNotContain("hur ofta");
            MailText.Unwrapped(email.HtmlBody).ShouldNotContain("hur ofta");
        }
    }

    [Fact]
    public void MatchNotification_QuotesTheSwitchLabelWithU201DOnBothSidesInBothParts()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, Direct(Item()));

        var reasons = new[]
        {
            MailText.PlainParagraphs(email.PlainTextBody).Single(paragraph => paragraph.StartsWith("Du får detta", StringComparison.Ordinal)),
            MailText.HtmlParagraphs(email.HtmlBody).Single(paragraph => paragraph.StartsWith("Du får detta", StringComparison.Ordinal)),
        };
        foreach (var reason in reasons)
        {
            reason.ShouldContain("\u201DToppmatchningar via e-post\u201D");
            string.Concat(reason.Where(IsQuotationMark)).ShouldBe("\u201D\u201D");
        }
    }

    private static bool IsQuotationMark(char c) => c is '"' or '\u201C' or '\u201D' or '\u201E' or '\u00AB' or '\u00BB';

    // --- The action link: one match opens its ad (#2094) ---

    [Fact]
    public void MatchNotification_ForADirectMatch_LinksItsAdInBothParts()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, Direct(Item()));

        email.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal)
            .ShouldContain($"Öppna annonsen:\n{BaseUrl}/jobb/{AdId:D}");
        email.HtmlBody.ShouldContain($"href=\"{BaseUrl}/jobb/{AdId:D}\"");
        email.HtmlBody.ShouldContain(">Öppna annonsen<");
        email.PlainTextBody.ShouldNotContain($"{BaseUrl}/matchningar");
        email.HtmlBody.ShouldNotContain($"{BaseUrl}/matchningar");
    }

    [Fact]
    public void MatchNotification_ForADirectMatch_LeadsTheBodyAndThePreviewWithTheMatchItself()
    {
        // A direct mail with one match leads with the match: its first line and its preheader, with no
        // intro repeating the subject (design-reviewer, #1825 form round, Major 3).
        const string Line = "Systemutvecklare, Volvo Cars (Toppmatch)";
        var email = EmailTemplates.MatchNotification(BaseUrl, Direct(Item("Systemutvecklare", "Volvo Cars", "Toppmatch")));

        email.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')[0].ShouldBe(Line);
        email.HtmlBody.ShouldContain(">" + Line + EmailHtml.PreheaderFiller + "</div>");
        email.HtmlBody.Split(Line).Length.ShouldBe(3, "the line is both the preheader and the first paragraph");
        email.HtmlBody[email.HtmlBody.IndexOf("<p ", StringComparison.Ordinal)..].ShouldStartWith(EmailHtml.P(Line).ToString());
        email.PlainTextBody.ShouldNotContain("Bakgrundsmatchningen");
        email.HtmlBody.ShouldNotContain("Bakgrundsmatchningen");
        email.HtmlBody.ShouldNotContain("<ul");
    }

    // --- A direct mail bundling several Top matches of one run (ADR 0161) ---

    [Fact]
    public void MatchNotification_ShouldCarryNoLinkOrAdIdInTheSubject()
    {
        foreach (var content in new[]
                 {
                     Direct(Item()),
                     BundledDirect(),
                 })
        {
            MailSubject.ShouldCarryNoCodeLinkOrToken(EmailTemplates.MatchNotification(BaseUrl, content), AdId.ToString());
        }
    }

    private static MatchNotificationEmail BundledDirect() =>
        Direct(
            Item("Systemutvecklare", "Volvo Cars", "Toppmatch"),
            Item("Backend-utvecklare", "Acme AB", "Toppmatch", Guid.Parse("5c2e8d41-7b3a-4f9e-a1d6-3e8b2c7f4a90")));

    private const string BundledFirst = "Systemutvecklare, Volvo Cars";
    private const string BundledSecond = "Backend-utvecklare, Acme AB";

    [Fact]
    public void MatchNotification_ForABundledDirectMail_UsesThePluralSubject()
    {
        EmailTemplates.MatchNotification(BaseUrl, BundledDirect()).Subject
            .ShouldBe("Nya toppmatchningar på Jobbliggaren");
    }

    [Fact]
    public void MatchNotification_ForABundledDirectMail_OpensWithTheItemsAsBullets_WithNoLeadAndNoGradePerLine()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, BundledDirect());

        email.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal)
            .ShouldStartWith($"- {BundledFirst}\n- {BundledSecond}\n");
        var list = email.HtmlBody.IndexOf("<ul", StringComparison.Ordinal);
        list.ShouldBeLessThan(email.HtmlBody.IndexOf("<p ", StringComparison.Ordinal));
        email.HtmlBody[list..].ShouldStartWith(EmailHtml.List([BundledFirst, BundledSecond]).ToString());
        email.PlainTextBody.ShouldNotContain("(Toppmatch)");
        email.HtmlBody.ShouldNotContain("(Toppmatch)");
    }

    [Fact]
    public void MatchNotification_ForABundledDirectMail_PreviewsTheItemsSeparatedBySemicolons()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, BundledDirect());

        email.HtmlBody.ShouldContain($">{BundledFirst}; {BundledSecond}{EmailHtml.PreheaderFiller}</div>");
    }

    [Fact]
    public void MatchNotification_ForABundledDirectMail_LinksTheMatchesListAndNoSingleAd()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, BundledDirect());

        email.PlainTextBody.Replace("\r\n", "\n", StringComparison.Ordinal)
            .ShouldContain($"Öppna dina matchningar:\n{BaseUrl}/matchningar");
        email.HtmlBody.ShouldContain($"href=\"{BaseUrl}/matchningar\"");
        email.HtmlBody.ShouldContain(">Öppna dina matchningar<");
        email.PlainTextBody.ShouldNotContain($"{BaseUrl}/jobb/");
        email.HtmlBody.ShouldNotContain($"{BaseUrl}/jobb/");
    }

    // --- Subject line ---

    [Fact]
    public void MatchNotification_ShouldUseDirectSubject_WhenKindIsDirect()
    {
        var email = EmailTemplates.MatchNotification(BaseUrl, Direct(Item()));

        email.Subject.ShouldBe("Ny toppmatchning på Jobbliggaren");
    }

    // --- PII / civic-tone negative invariants ---

    [Fact]
    public void MatchNotification_ShouldNotContainEmailAddress_WhenRendered()
    {
        // The recipient address is passed separately to the sender and must never reach the body.
        var content = Direct(Item());

        var email = EmailTemplates.MatchNotification(BaseUrl, content);

        email.PlainTextBody.ShouldNotContain("@");
        email.Subject.ShouldNotContain("@");
    }

    [Fact]
    public void MatchNotification_ShouldNotContainExclamationMark_WhenRendered()
    {
        // Civic tone (CLAUDE.md §10) — no exclamation marks anywhere in the copy.
        var content = BundledDirect();

        var email = EmailTemplates.MatchNotification(BaseUrl, content);

        email.Subject.ShouldNotContain("!");
        email.PlainTextBody.ShouldNotContain("!");
    }

    [Fact]
    public void MatchNotification_ShouldNotContainEmDash_WhenRendered()
    {
        // Em-dash (U+2014) är förbjudet i svensk UI-copy (feedback_no_em_dash_in_ui_copy,
        // ESLint-spärrat på FE #138). E-postkroppen ÄR användarvänd copy → item-raden
        // använder komma, aldrig em-dash. Negativ regressionsvakt (code-review 2026-06-24).
        var content = BundledDirect();

        var email = EmailTemplates.MatchNotification(BaseUrl, content);

        email.Subject.ShouldNotContain("—");
        email.PlainTextBody.ShouldNotContain("—");
    }

    [Fact]
    public void MatchNotification_ShouldNotContainPercentOrScoreDigitsBeyondCounts_WhenRendered()
    {
        // Goodhart (ADR 0071/0080): grade is a named LABEL, never a number/percent. A "%" sign would indicate a leaked score and must never appear.
        var content = BundledDirect();

        var email = EmailTemplates.MatchNotification(BaseUrl, content);

        email.PlainTextBody.ShouldNotContain("%");
    }
}
