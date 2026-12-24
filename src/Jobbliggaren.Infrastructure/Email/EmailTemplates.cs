using Jobbliggaren.Application.Common.Abstractions;

namespace Jobbliggaren.Infrastructure.Email;

/// <summary>
/// Svenska email-templates per civic-utility-ton (1177/Digg-stil — sakliga,
/// inga utropstecken, ingen "hej och välkommen!"-ton). Templates är immutable strings —
/// flytta till resource-filer först när vi har 5+ flerspråkiga templates.
///
/// <para>
/// <b>Two parts of one message (#183, 2026-08-12).</b> Every template renders both halves of a
/// <c>multipart/alternative</c> mail: <c>PlainTextBody</c> remains the fallback, and <c>HtmlBody</c>
/// renders the SAME copy through
/// <see cref="EmailHtml"/>. They live in the same method on purpose — a template whose two parts
/// are edited in separate files drifts, and a divergence here is not cosmetic: the Art. 30 entry's
/// Datakategori is written against the message content, so an HTML part carrying a data field the
/// text part does not is a register change (security-auditor 2026-08-12).
/// </para>
///
/// <para>
/// <b>What the HTML part carries beyond the text part, exhaustively</b> — the list is kept complete
/// because the Art. 30 Datakategori argument rests on it, and an earlier version of it was measured
/// short by two reviewers: the <c>&lt;title&gt;</c>, the preheader, the visible <c>&lt;h1&gt;</c>,
/// the wordmark set as text in the footer, and the tagline under it. The first
/// three repeat the subject or a sentence already in the body; NONE of the five is a personal data
/// field, which is the test that matters. Raw URLs become labelled links. The sign-off is rendered by
/// <c>EmailHtml.SignOff</c> and keeps BOTH of the text part's lines ("Vänliga hälsningar," /
/// "Jobbliggaren") in one paragraph — an earlier version dropped the second line on the theory that
/// the footer wordmark replaced it, which left a comma-terminated line ending nothing on the far side
/// of a visual divider (design-reviewer Major 2, 2026-08-12).
/// </para>
///
/// <para>
/// <b>Do not put a remote resource in either part.</b> The register's retention entry rests on this
/// code emitting none; see <see cref="EmailHtml"/> for the full ground and the pin.
/// </para>
/// </summary>
internal static partial class EmailTemplates
{
    public sealed record EmailContent(string Subject, string PlainTextBody, string HtmlBody);

    /// <summary>
    /// The address the security notices tell people to write to. <b>Not <c>/hjalpcenter</c>, which is
    /// where they pointed until 2026-08-12:</b> that page exists and stays, but it is a HUB that links
    /// onward to <c>/kontakt</c>, and these three mails reach someone who may have just lost access to
    /// the account. A hub is one step too many there, and a <c>mailto:</c> works from any client even
    /// when the person cannot sign in (Klas-beslut 2026-08-12).
    /// <para>
    /// "kontakt" rather than "support": a support address promises a desk with response times that a
    /// free one-person service does not have, and this same address answers the privacy policy's
    /// controller-contact duty (Art. 13(1)(b)), where "support@" reads wrong. It is the word the site
    /// already uses — the page is <c>/kontakt</c> and the footer link says Kontakt.
    /// </para>
    /// <para>
    /// <b>The published copy carries the same address, and that is pinned.</b> The web app states it
    /// in <c>messages/{sv,en}/content-legal.json</c>, so the address has two homes across the stack
    /// and no way to keep them equal by construction;
    /// <c>ContactAddressMatchesPublishedContactTests</c> asserts the mirror, the same move the palette
    /// mirror makes for the colour literals.
    /// </para>
    /// </summary>
    internal const string ContactAddress = "kontakt@jobbliggaren.se";

    /// <summary>
    /// ADR 0080 Vag 4 PR-4, ADR 0161 — Toppmatch-mejlet. Icke-PII (jobbtitlar +
    /// företag + grad-LABELS, aldrig en siffra/procent). En OBLIGATORISK inställnings-/
    /// avregistreringslänk (GDPR Art. 7(3)) byggs ur <paramref name="baseUrl"/>. Ingen
    /// mottagar-adress, inget CV-innehåll i body:n.
    /// </summary>
    public static EmailContent MatchNotification(
        string baseUrl, MatchNotificationEmail content)
    {
        var trimmed = baseUrl.TrimEnd('/');
        var settingsLink = $"{trimmed}/mina-sidor/notiser";
        var single = content.Items.Count == 1;

        // A single match opens its ad (#2094); a list opens the matches page.
        var (actionLink, actionLabel) = single
            ? ($"{trimmed}/jobb/{content.Items[0].JobAdId:D}", "Öppna annonsen")
            : ($"{trimmed}/matchningar", "Öppna dina matchningar");

        // Komma-separator (INTE em-dash) — em-dash är förbjudet i svensk UI-copy (e-postkroppen är användarvänd
        // copy). A mail bundling several Top matches (ADR 0161) names the grade in its subject, not per line.
        var lines = content.Items
            .Select(item => single
                ? $"{item.JobTitle}, {item.CompanyName} ({item.GradeLabel})"
                : $"{item.JobTitle}, {item.CompanyName}")
            .ToList();
        var plainLines = single ? lines[0] : string.Join(Environment.NewLine, lines.Select(line => "- " + line));

        var subject = single ? "Ny toppmatchning på Jobbliggaren" : "Nya toppmatchningar på Jobbliggaren";

        // Row 14 of ADR 0144 Decision 4, as security-auditor signed it for this mail (#2107, #2413): the reason names
        // matching as the user's act, the e-mail consent and this mail's switch as states (a consent the #2413
        // migration carried over was never switched on by hand).
        return new EmailContent(
            Subject: subject,
            PlainTextBody: $"""
                {plainLines}

                {actionLabel}:
                {actionLink}

                Du får detta för att du har slagit på bevakningen av nya annonser och för att både e-postnotiser och
                ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen i dina inställningar:
                {settingsLink}

                Vänliga hälsningar,
                Jobbliggaren
                """,
            HtmlBody: EmailHtml.Document(
                title: subject,
                // The matches themselves are also the inbox preview (Klas-krav "informationen först").
                preheader: string.Join("; ", lines),
                body: (single ? EmailHtml.P(lines[0]) : EmailHtml.List(lines))
                    + EmailHtml.Button(actionLink, actionLabel)
                    + EmailHtml.LinkParagraph(
                        "Du får detta för att du har slagit på bevakningen av nya annonser och för att både "
                        + "e-postnotiser och ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen:",
                        settingsLink,
                        "Ändra dina inställningar")
                    + EmailHtml.SignOff()));
    }

    /// <summary>
    /// #679 (CTO-bind #4) — "your email address was changed" security notice to the OLD address after
    /// a completed change. No token, no link to the new address, does not reveal the new address -
    /// only a factual notice plus the contact address, and NO site link at all (see the port doc on
    /// <c>IEmailSender.SendEmailChangedNotificationAsync</c> for why that is a property and not a
    /// gap). Civic tone: no exclamation marks, no em-dash.
    /// </summary>
    public static EmailContent EmailChangedNotification()
    {
        // No baseUrl parameter, and that is the signature telling the truth rather than a
        // simplification: this template stopped carrying a site link on 2026-08-12 when the help-centre
        // route became the contact address, so a parameter kept "in case" would be dead weight that
        // reads as a link the mail does not have.
        const string subject = "Din e-postadress har ändrats";

        return new EmailContent(
            Subject: subject,
            PlainTextBody: $"""
                Om det var du som gjorde ändringen behöver du inte göra något.

                Om du inte känner igen ändringen kan någon annan ha fått tillgång till ditt
                konto. Hör av dig till oss så hjälper vi dig:
                {ContactAddress}

                Vänliga hälsningar,
                Jobbliggaren
                """,
            HtmlBody: EmailHtml.Document(
                title: subject,
                preheader: "Om det var du som gjorde ändringen behöver du inte göra något.",
                body: EmailHtml.P("Om det var du som gjorde ändringen behöver du inte göra något.")
                    + EmailHtml.LinkParagraph(
                        "Om du inte känner igen ändringen kan någon annan ha fått tillgång till "
                        + "ditt konto. Hör av dig till oss så hjälper vi dig:",
                        $"mailto:{ContactAddress}",
                        ContactAddress)
                    + EmailHtml.SignOff()));
    }

    /// <summary>
    /// #1975 (ADR 0153) — told to an account's CURRENT address when an administrator starts a change of it, while the
    /// change still waits, so that its holder can object (NIST SP 800-63B-4 §4.6). The properties of
    /// <see cref="EmailChangedNotification"/>: no code, no site link and never the new address, none of which this
    /// template is handed. Both instants are the pending change's own, in Swedish time.
    /// </summary>
    public static EmailContent AccountEmailChangeRequestedNotification(
        DateTimeOffset completableFrom, DateTimeOffset expiresAt)
    {
        const string subject = "Begäran om att byta e-postadress på ditt konto";
        var from = SwedishTime(completableFrom);
        var until = SwedishTime(expiresAt);

        return new EmailContent(
            Subject: subject,
            PlainTextBody: $"""
                En administratör på Jobbliggaren har begärt att e-postadressen för ditt
                konto byts.

                Bytet kan göras tidigast {from}, och bara med koden som har
                skickats till den nya adressen. Koden gäller till {until}.

                Om du har bett oss om bytet behöver du inte göra något.

                Om du inte känner igen begäran, skriv till oss så snart du kan:
                {ContactAddress}

                Vänliga hälsningar,
                Jobbliggaren
                """,
            HtmlBody: EmailHtml.Document(
                title: subject,
                preheader: $"Bytet kan göras tidigast {from}.",
                body: EmailHtml.P(
                        "En administratör på Jobbliggaren har begärt att e-postadressen för ditt konto byts.")
                    + EmailHtml.P(
                        $"Bytet kan göras tidigast {from}, och bara med koden som har skickats till den nya "
                        + $"adressen. Koden gäller till {until}.")
                    + EmailHtml.P("Om du har bett oss om bytet behöver du inte göra något.")
                    + EmailHtml.LinkParagraph(
                        "Om du inte känner igen begäran, skriv till oss så snart du kan:",
                        $"mailto:{ContactAddress}",
                        ContactAddress)
                    + EmailHtml.SignOff()));
    }
}
