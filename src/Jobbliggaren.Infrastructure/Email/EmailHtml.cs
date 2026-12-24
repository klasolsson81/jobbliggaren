using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;

namespace Jobbliggaren.Infrastructure.Email;

/// <summary>
/// Already-encoded markup, so that a body cannot be assembled from raw strings by accident.
/// <para>
/// <b>What the compiler actually enforces, stated exactly — because the two previous versions of this
/// paragraph both claimed more than they held.</b> <see cref="EmailHtml.Document"/> takes
/// <see cref="Markup"/>, so no caller outside this file can hand it a <see cref="string"/>: THAT
/// boundary — between <c>EmailTemplates</c> and <c>EmailHtml</c> — is closed by the type system, and
/// it is the boundary that matters, since it is where template authors work. <b>Inside the assembly
/// the type guarantees nothing</b>: a positional <c>record struct</c> has a public primary
/// constructor, so <c>new Markup(rawHtml)</c> compiles anywhere in Infrastructure and in the test
/// assemblies reached by <c>InternalsVisibleTo</c>. What holds is therefore a GREPPABLE convention
/// with a small audit surface, not a compiler guarantee: <c>Markup</c> is constructed only in this
/// file, and every interpolation in those constructions passes through
/// <see cref="EmailHtml.Encode"/>.
/// <b>The audit surface is found by TYPE, never by constructor spelling.</b> All of them use
/// target-typed <c>new(...)</c>, so a search for <c>new Markup(</c> matches none of them and would
/// report a clean repo while missing every site it claims to cover. The measurement that bears the
/// claim is a type-name search — <c>grep -rl "Markup" src/ --include=*.cs</c>, which finds
/// this file and the template files, which reach the list only through <c>Markup.Empty</c> and
/// construct nothing. (Across <c>tests/</c> the
/// count rises without meaning anything: those hits are the <c>liveMarkup</c> identifier and a test
/// name, not the type.)
/// <b>What that search does NOT close, named rather than left implied:</b> a target-typed
/// <c>new(...)</c> passed straight into <c>Document</c> or <c>operator +</c> mentions no type at all,
/// so a new file could construct a <see cref="Markup"/> without containing the word once. The search
/// bounds which files NAME the type; it does not enumerate construction. Closing that would take a
/// structural check over call sites rather than a command, and it is not written
/// (code-reviewer, 2026-08-12 — the previous two versions of this passage each claimed a coverage
/// their measurement did not have, and this one states its own reach instead).
/// </para>
/// <para>
/// The history is the point. v1 had <c>Document</c> take a raw <see cref="string"/> body while the
/// doc claimed nothing reached the buffer unencoded — a seam a caller opened by passing an argument,
/// needing no overload (dotnet-architect Viktigt 1 / code-reviewer Major 1). v2 introduced this type
/// and claimed the compiler now enforced it, which three reviewers independently measured false
/// (code-reviewer Major 1 again, security-auditor Minor, dotnet-architect Nice-to-have). Both times
/// the code was safe and the SENTENCE was not, which is the exact defect class this PR is about.
/// </para>
/// </summary>
internal readonly record struct Markup(string Value)
{
    public static Markup Empty => new(string.Empty);

    public static Markup operator +(Markup left, Markup right) => new(left.Value + right.Value);

    public override string ToString() => Value;
}

/// <summary>
/// The HTML half of every template in <see cref="EmailTemplates"/> (#183, 2026-08-12). Renders the
/// shell and the primitives; the copy itself stays in <see cref="EmailTemplates"/> beside the plain
/// text it mirrors, so the two parts of a <c>multipart/alternative</c> message cannot drift apart in
/// separate files.
///
/// <para>
/// <b>ZERO REMOTE RESOURCES, AND THAT IS A GDPR CONTROL RATHER THAN A STYLE CHOICE.</b> The Art. 30
/// entry "Utgående transaktionell e-post" states as MEASURED FACT that the processor's
/// recipient-level open/click metrics do not arise for us. <b>Which processor, and what its
/// retention is, lives in the register and NOT here</b> — this sentence named SES's 60-day
/// recipient-level metrics until #183 moved transactional mail to Scaleway, and a mechanism comment
/// that carries a processor's identity goes stale the moment the processor changes. The register is
/// the one home for that fact; re-measuring it against Scaleway before any flip is E3's obligation
/// (security-auditor condition 1, 2026-08-12), and nothing here may assert a Scaleway number nobody
/// has measured. Until 2026-08-12 the ground rested partly on "the body is
/// Body.Text with no HTML part", which this file falsifies. The replacement ground is this file's
/// property: nothing here makes the recipient's client issue a network request, and no absolute URL
/// IN LIVE MARKUP names a host outside <c>EmailOptions.BaseUrl</c>. The qualification is load-bearing
/// and was missing here after it was added to the runbook — encoded ad text can legitimately contain
/// an off-host URL as inert characters, which this file's own injection test asserts
/// (<c>ShouldContain("evil.example")</c>), so the unqualified sentence is false of a document the
/// suite deliberately produces. A remote resource here is a tracking capability
/// regardless of provider — the recipient's client fetches it and the host learns an IP address and
/// an open time, which under EDPB Guidelines 2/2023 on Art. 5(3) ePrivacy needs consent our copy
/// never asks for. <b>The exact forbidden set is the detector's own arrays in
/// <c>RemoteResourceDetector</c>, not this paragraph</b> — a rule with three prose homes is three
/// homes to revise (dotnet-architect Nice-to-have 4). Adding a remote resource falsifies the
/// register, so re-measure the register BEFORE such a change ships, never after (security-auditor
/// 2026-08-12, condition 1).
/// </para>
///
/// <para>
/// <b>Encoding is load-bearing, and now structural.</b> Job titles and company names reach these
/// templates from JobTech ad data, which is third-party text this codebase does not author —
/// <c>PlatsbankenJobSource</c> puts <c>hit.Employer?.Name?.Trim()</c> straight into
/// <c>CompanyName</c>, and the payload sanitizer never runs on it. Unencoded, a crafted company name
/// would inject markup into a mail we sign with our own DKIM, including the very <c>&lt;img&gt;</c>
/// the paragraph above forbids. Every interpolation in the <c>Markup</c> constructions below
/// passes through <see cref="Encode"/>; they are the whole audit surface, and
/// <see cref="Markup"/> explains why that is a convention rather than a compiler guarantee.
/// </para>
///
/// <para>
/// <b>Client compatibility (Klas-krav: no "does this look odd, click here").</b> Table layout, inline
/// CSS only, 600px maximum, no flexbox and no grid, no <c>&lt;style&gt;</c> block at all — so nothing
/// about the layout depends on CSS a client may strip. Outlook on Windows renders with the Word
/// engine and is the binding constraint. Word honours <c>bgcolor</c> on a <c>&lt;td&gt;</c> but
/// ignores BOTH <c>display:inline-block</c> and <c>padding</c> on an inline <c>&lt;a&gt;</c>, so a
/// one-cell table alone paints the fill and leaves the label jammed against its edges.
/// <b>Each engine therefore gets exactly one padding, and neither gets two:</b> the anchor carries
/// real <c>padding</c> for every other client, and the cell carries <c>mso-padding-alt</c>, which
/// only Word reads. Moving the padding to the cell for everyone was the first repair and it was
/// wrong in a way worth recording — it fixed Word and shrank the CLICKABLE area to the label's own
/// box in every client, so the affordance became ~2.3x the target on the primary action of SIX of the
/// eight mails, and a mail is read mostly on a phone (design-reviewer, 2026-08-12, correcting her own
/// prescription). <c>EmailChangedNotification</c> has never had a button, and
/// <c>PasswordChangedNotice</c> lost its own later the same day. <c>mso-padding-alt</c> is the accepted form and needs no VML.
/// <c>border-radius</c> is ignored in Word too and buttons degrade to square, which is acceptable.
/// The card is fluid up to 600px, so a phone lays it out at its own width instead of shrinking a
/// fixed one; Word ignores <c>max-width</c>, so a 600px table inside <c>&lt;!--[if mso]&gt;</c>
/// comments holds the width there (design-reviewer, #1825's form round, 2026-09-24).
/// </para>
///
/// <para>
/// <b>Design-system deviations live in DESIGN.md § E-post, not here.</b> Email cannot read
/// <c>--jp-*</c> custom properties, cannot load a webfont without making a remote request, and cannot
/// use the app's type scale as written. Those three deviations are ratified there; this file names
/// the source token per literal so a token edit can find its copy, and
/// <c>EmailPaletteMirrorsDesignTokensTests</c> pins the mirror against <c>globals.css</c> so it
/// cannot rot silently (design-reviewer Blocker 1 + Minor 1, 2026-08-12).
/// </para>
/// </summary>
internal static class EmailHtml
{
    // ---- palette: DESIGN.md token values, copied because email cannot read custom properties.
    // Pinned against globals.css by EmailPaletteMirrorsDesignTokensTests. ----

    /// <summary><c>--jp-canvas</c> — the page substrate behind the card.</summary>
    internal const string Canvas = "#F4F6FA";

    /// <summary><c>--jp-surface</c> — the card itself ("paper").</summary>
    internal const string Surface = "#FFFFFF";

    /// <summary><c>--jp-border</c> — the card outline. Depth comes from borders, never shadow.</summary>
    internal const string Border = "#C9D2E0";

    /// <summary><c>--jp-border-soft</c> — the footer divider.</summary>
    internal const string BorderSoft = "#E3E8F0";

    /// <summary><c>--jp-navy-800</c>, which <c>--jp-heading-2</c> resolves to — the mail title.</summary>
    internal const string Heading = "#0A2647";

    /// <summary>
    /// <c>--jp-ink-1</c> — body text AND footer text. Deliberately the only text colour besides the
    /// title and links: Klas-direktiv "ingen grå text", so no <c>--jp-ink-2</c>/<c>-3</c> tier
    /// appears here even where an app surface would use one.
    /// </summary>
    internal const string Ink = "#0C1A2E";

    /// <summary><c>--jp-accent-800</c> — button fill and link text. Never dark-shifted.</summary>
    internal const string Accent = "#15603F";

    /// <summary>
    /// System fonts. The app's Source Sans 3 is a webfont, a webfont is a remote request, and the
    /// GDPR ground above forbids one — so this is mandated, not preferred. It IS a real deviation
    /// rather than a technicality: the design skill's rule reads "never Inter/Roboto/Arial/system-ui
    /// as primary", and <c>-apple-system</c> is system-ui, so the rule bites and the deviation is
    /// ratified in DESIGN.md § E-post instead of argued away here (code-reviewer Major 2,
    /// 2026-08-12 — the earlier note cited DESIGN.md, where the rule does not live, and dropped the
    /// one clause that applies). Word skips the first two entries and lands on Segoe UI.
    /// </summary>
    private const string FontStack =
        "-apple-system,BlinkMacSystemFont,'Segoe UI',Helvetica,Arial,sans-serif";

    private const string BodyStyle =
        $"margin:0 0 14px 0;font-family:{FontStack};font-size:16px;line-height:1.55;color:{Ink};";

    /// <summary>The section rung, DESIGN.md §11.5 point 3: between the mail's title and its body text.</summary>
    private const string SectionHeadingStyle =
        $"font-family:{FontStack};font-size:18px;line-height:1.35;font-weight:700;color:{Heading};";

    /// <summary>
    /// The code rung, DESIGN.md §11.5 point 3; <c>tabular-nums</c> because the digits are read and typed
    /// (DESIGN.md §4).
    /// </summary>
    private const string CodeStyle =
        $"margin:0 0 18px 0;font-family:{FontStack};font-size:28px;line-height:1.2;font-weight:700;"
        + $"font-variant-numeric:tabular-nums;letter-spacing:0.08em;color:{Ink};";

    /// <summary>
    /// The footer line under the wordmark, DESIGN.md §11.5 point 3: the tagline of DESIGN.md §11, as the
    /// web app publishes it in <c>messages/sv/landing.json</c> (<c>brand.tagline</c>).
    /// <c>EmailFooterTaglineMirrorsBrandTaglineTests</c> pins the copy against that file.
    /// </summary>
    internal const string Tagline = "Den svenska jobbansökningshanteraren";

    /// <summary>
    /// Zero-width filler after the preheader. Without it Gmail runs the preview text straight into
    /// the first visible line, which here is the <c>&lt;h1&gt;</c> — identical to the subject — so
    /// the inbox preview repeats the subject back at itself (design-reviewer Minor 3, 2026-08-12).
    /// </summary>
    internal static readonly string PreheaderFiller =
        string.Join("\n", Enumerable.Repeat(string.Concat(Enumerable.Repeat("&#847;&zwnj;&nbsp;", 10)), 9));

    /// <summary>
    /// Wraps a rendered body in the shell.
    /// <para>
    /// <b>What the shell introduces that the plain-text part has no counterpart for</b>, named
    /// exhaustively because the Art. 30 Datakategori argument rests on the list being complete
    /// (design-reviewer and security-auditor both measured the earlier list as short): the
    /// <c>&lt;title&gt;</c>, the <paramref name="preheader"/>, the visible <c>&lt;h1&gt;</c>, the
    /// wordmark set as text in the footer, and the tagline under it. The first three carry no
    /// information that is not already in the subject or the body; none of the five is a personal
    /// data field, which is the test that matters for the register.
    /// </para>
    /// </summary>
    /// <param name="title">Visible heading and document title. Encoded here.</param>
    /// <param name="preheader">Inbox preview text. Encoded here.</param>
    /// <param name="body">Body markup from the primitives below. <see cref="Markup"/>, not
    /// <see cref="string"/>, so this parameter cannot be a raw-markup seam.</param>
    public static string Document(string title, string preheader, Markup body) =>
        $"""
        <!DOCTYPE html>
        <html lang="sv">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <meta name="color-scheme" content="light">
        <meta name="supported-color-schemes" content="light">
        <title>{Encode(title)}</title>
        </head>
        <body style="margin:0;padding:0;background-color:{Canvas};">
        <div style="display:none;max-height:0;max-width:0;overflow:hidden;opacity:0;font-size:1px;line-height:1px;color:{Canvas};">{Encode(preheader)}{PreheaderFiller}</div>
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="{Canvas}" style="background-color:{Canvas};">
        <tr><td align="center" style="padding:24px 12px;">
        <!--[if mso]><table role="presentation" width="600" align="center" cellpadding="0" cellspacing="0" border="0"><tr><td><![endif]-->
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" bgcolor="{Surface}" style="width:100%;max-width:600px;margin:0 auto;background-color:{Surface};border:1px solid {Border};border-radius:6px;overflow-wrap:anywhere;word-break:break-word;">
        <tr><td height="4" bgcolor="{Accent}" style="height:4px;line-height:4px;font-size:4px;background-color:{Accent};">&nbsp;</td></tr>
        <tr><td style="padding:28px 32px 0 32px;">
        <h1 style="margin:0 0 16px 0;font-family:{FontStack};font-size:22px;line-height:1.3;font-weight:700;color:{Heading};">{Encode(title)}</h1>
        </td></tr>
        <tr><td style="padding:0 32px 4px 32px;">
        {body}
        </td></tr>
        <tr><td style="padding:8px 32px 0 32px;">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"><tr><td height="1" bgcolor="{BorderSoft}" style="height:1px;line-height:1px;font-size:1px;background-color:{BorderSoft};">&nbsp;</td></tr></table>
        </td></tr>
        <tr><td style="padding:18px 32px 26px 32px;">
        <div style="margin:0;font-family:{FontStack};font-size:16px;line-height:1.3;font-weight:700;color:{Ink};">Jobbliggaren</div>
        <div style="margin:4px 0 0 0;font-family:{FontStack};font-size:14px;line-height:1.5;color:{Ink};">{Encode(Tagline)}</div>
        </td></tr>
        </table>
        <!--[if mso]></td></tr></table><![endif]-->
        </td></tr>
        </table>
        </body>
        </html>
        """;

    /// <summary>A body paragraph. The text is encoded.</summary>
    public static Markup P(string text) =>
        new($"""<p style="{BodyStyle}">{Encode(text)}</p>""");

    /// <summary>
    /// The heading of one section in a mail with several, under the title's <c>&lt;h1&gt;</c>. A later section stands
    /// further from the button above it than that button does from its own list. The text is encoded.
    /// </summary>
    public static Markup SectionHeading(string text, bool isFirst) =>
        new($"""<h2 style="margin:{(isFirst ? 12 : 32)}px 0 10px 0;{SectionHeadingStyle}">{Encode(text)}</h2>""");

    /// <summary>
    /// Text a person typed (#2069): one paragraph per block between blank lines, a line break per line
    /// inside a block. Each line is encoded before the breaks join them, so a typed tag stays text. No
    /// <c>white-space:pre-wrap</c>: the Word engine in Outlook does not honour it.
    /// </summary>
    public static Markup Paragraphs(string text)
    {
        var html = new StringBuilder();
        var block = new List<string>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n').Append(string.Empty))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                block.Add(Encode(line.Trim()));
                continue;
            }

            if (block.Count == 0)
                continue;
            html.Append(CultureInfo.InvariantCulture, $"""<p style="{BodyStyle}">{string.Join("<br>", block)}</p>""");
            block.Clear();
        }

        return new(html.ToString());
    }

    /// <summary>
    /// The sign-off, both lines in one paragraph exactly as the plain-text part sets them
    /// ("Vänliga hälsningar," / "Jobbliggaren"). They were split across the footer divider before,
    /// which left a comma-terminated line ending nothing (design-reviewer Major 2, 2026-08-12). The
    /// footer wordmark stays: it is brand chrome carrying the tagline, not the sign-off.
    /// </summary>
    public static Markup SignOff() =>
        new($"""<p style="{BodyStyle}">Vänliga hälsningar,<br>Jobbliggaren</p>""");

    /// <summary>A one-time code, in a paragraph of its own at the code rung. The text is encoded.</summary>
    public static Markup Code(string text) =>
        new($"""<p style="{CodeStyle}">{Encode(text)}</p>""");

    /// <summary>
    /// The call to action. The anchor carries the real <c>padding</c> and the cell carries
    /// <c>mso-padding-alt</c>, so each engine gets exactly one — see the type-level note on the Word
    /// engine. (This sentence said the opposite until 2026-08-12: it described the first repair,
    /// which put padding on the cell for everyone and collapsed the click target. It is the third
    /// home of the padding rule and the one that was left behind — code-reviewer raised it as an
    /// ungraded observation because the delta had not touched the line.) <paramref name="href"/> is a same-origin URL built by the caller from
    /// <c>EmailOptions.BaseUrl</c>; encoding it for attribute context is what turns the query
    /// string's <c>&amp;</c> into <c>&amp;amp;</c>.
    /// </summary>
    public static Markup Button(string href, string label) =>
        new($"""
        <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:0 0 18px 0;"><tr>
        <td bgcolor="{Accent}" style="background-color:{Accent};border-radius:6px;mso-padding-alt:12px 22px;">
        <a href="{Encode(href)}" style="display:inline-block;padding:12px 22px;mso-padding-alt:0;font-family:{FontStack};font-size:16px;line-height:19px;font-weight:600;color:{Surface};text-decoration:none;">{Encode(label)}</a>
        </td></tr></table>
        """);

    /// <summary>
    /// A paragraph ending in an inline link: a route that must be reachable without competing with the
    /// call to action (settings, the contact address). Underlined rather than colour-only, so the link is
    /// not identified by colour alone (WCAG 1.4.1). Both parts encoded.
    /// </summary>
    public static Markup LinkParagraph(string leadingText, string href, string linkText) =>
        new($"""
        <p style="{BodyStyle}">{Encode(leadingText)} <a href="{Encode(href)}" style="color:{Accent};text-decoration:underline;">{Encode(linkText)}</a></p>
        """);

    /// <summary>
    /// The ad list. <paramref name="items"/> carries third-party ad text (job title, company name),
    /// which is why every row goes through <see cref="Encode"/> — see the type-level note.
    /// </summary>
    public static Markup List(IEnumerable<string> items)
    {
        var rows = new StringBuilder();
        foreach (var item in items)
        {
            // An interpolation of an already-built fragment, as in Paragraphs. It is a local
            // StringBuilder whose every contribution was encoded one line above, never a parameter,
            // so it is not a seam a caller can reach.
            rows.Append(
                CultureInfo.InvariantCulture,
                $"""<li style="margin:0 0 6px 0;font-family:{FontStack};font-size:16px;line-height:1.5;color:{Ink};">{Encode(item)}</li>""");
        }

        return new($"""<ul style="margin:0 0 14px 0;padding:0 0 0 20px;">{rows}</ul>""");
    }

    /// <summary>
    /// The sole <see cref="string"/>-to-<see cref="Markup"/> conversion, and therefore the only way
    /// text reaches a document. Escapes every character that is dangerous in the two contexts used
    /// here — element text and double-quoted attribute values — so <c>&lt;</c>, <c>&gt;</c>,
    /// <c>&amp;</c>, <c>"</c> and <c>'</c> can never close a tag or an attribute.
    /// <para>
    /// <b><see cref="UnicodeRanges.All"/> is deliberate, and it is not a relaxation of the escaping.</b>
    /// The default encoder (like <see cref="WebUtility.HtmlEncode"/>) also rewrites every non-ASCII
    /// character as a numeric reference, so "så annonser" ships as "s&amp;#229; annonser". That
    /// renders correctly, and it still cost something real: the HTML part's copy stops being
    /// comparable to the plain-text part's, which is the parity property this codebase asserts in
    /// tests and greps for in review. Widening the allowed range changes which characters are left
    /// ALONE, never which are escaped — the HTML-sensitive set above is escaped either way — and it
    /// is the framework's documented approach for non-English content. CLAUDE.md §10 ("åäö must
    /// survive serialization") is met literally rather than through an entity.
    /// </para>
    /// </summary>
    private static string Encode(string value) => Encoder.Encode(value);

    private static readonly HtmlEncoder Encoder = HtmlEncoder.Create(UnicodeRanges.All);
}
