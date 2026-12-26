using System.Text;
using Jobbliggaren.Application.Common.Abstractions;

namespace Jobbliggaren.Infrastructure.Email;

internal static partial class EmailTemplates
{
    private const string PeriodicReportSubject = "Din rapport från Jobbliggaren";

    /// <summary>
    /// The disclosure that the reader's own filters may hold ads back, in one sentence for both kinds of filter
    /// (Klas-beslut 2026-08-12). It names no place and no filter: the summary covers all of the reader's followed
    /// companies, so naming one filter would be false as soon as another company has a different one.
    /// </summary>
    private const string FilterDisclosureSentence =
        "Några annonser kan saknas: du har filter på ett eller flera av företagen du följer.";

    /// <summary>The link text in the HTML part, and the line above the bare address in the text part.</summary>
    private const string FilterDisclosureAction = "Ändra filtren under Företag";

    /// <summary>
    /// SCB's data chose the ads of the Branschbevakning section, so its source stands last in that section and in no
    /// other (ADR 0175 D13).
    /// </summary>
    private const string CriterionSource = "Källa: SCB, egen bearbetning.";

    /// <summary>
    /// The periodic report (#1665, ADR 0211). Each section leads with its count as the heading, then lists its ads and
    /// links to the page that shows them all. A null section leaves no trace in either part, and nothing here invites
    /// the reader to switch anything on. Subject and inbox preview carry counts at most, never a title or an employer:
    /// the mail may show on a lock screen.
    /// </summary>
    public static EmailContent PeriodicReport(string baseUrl, PeriodicReportEmail content)
    {
        var trimmed = baseUrl.TrimEnd('/');
        var settingsLink = $"{trimmed}/mina-sidor/notiser";

        var headings = new List<string>();
        var plain = new StringBuilder();
        var html = Markup.Empty;

        if (content.Matches is { } matches)
        {
            var heading = CountHeading(
                matches.Count, "1 ny stark matchning", "nya starka matchningar");
            headings.Add(heading);
            AppendSection(
                heading, matches.Items, matches.Count,
                matches.Others is { } others ? OtherMatches(others) : null, disclosureLink: null,
                $"{trimmed}/matchningar", "Öppna dina matchningar");
        }

        if (content.FollowedCompanies is { } followed)
        {
            var heading = CountHeading(
                followed.Count, "1 ny annons från företag du följer", "nya annonser från företag du följer");
            headings.Add(heading);
            AppendSection(
                heading, followed.Items, followed.Count, note: null,
                followed.FilterSummary is { OnlyMatchedActive: true } or { LocationFilterActive: true }
                    ? $"{trimmed}/foretag"
                    : null,
                $"{trimmed}/foretag/bevakade/nya", "Öppna nya annonser");
        }

        if (content.CriterionAds is { } criteria)
        {
            var heading = CountHeading(
                criteria.Count, "1 ny annons från dina branschbevakningar", "nya annonser från dina branschbevakningar");
            headings.Add(heading);
            AppendSection(
                heading, criteria.Items, criteria.Count, note: null, disclosureLink: null,
                $"{trimmed}/foretag/branschbevakningar", "Öppna dina branschbevakningar");
            plain.AppendLine(CriterionSource).AppendLine();
            html += EmailHtml.P(CriterionSource);
        }

        // Row 14 of ADR 0144 Decision 4, as security-auditor signed it for the report (#1665, T6).
        var reason = $"Du får rapporten för att det här är på hos dig: {SwitchesThatAreOn(content)}. "
            + "Du kan ändra hur ofta den kommer, eller stänga av den helt eller delvis";

        return new EmailContent(
            Subject: PeriodicReportSubject,
            PlainTextBody: $"""
                {plain.ToString().TrimEnd()}

                {reason}, i dina inställningar:
                {settingsLink}

                Vänliga hälsningar,
                Jobbliggaren
                """,
            HtmlBody: EmailHtml.Document(
                title: PeriodicReportSubject,
                preheader: string.Join(", ", headings),
                body: html
                    + EmailHtml.LinkParagraph($"{reason}:", settingsLink, "Ändra dina inställningar")
                    + EmailHtml.SignOff()));

        // Both parts of a section are written together, so they cannot come to say different things.
        void AppendSection(
            string heading,
            IReadOnlyList<PeriodicReportAdItem> items,
            PeriodicReportCount count,
            string? note,
            string? disclosureLink,
            string actionLink,
            string actionLabel)
        {
            var lines = items.Select(item => $"{item.JobTitle}, {item.CompanyName}").ToList();
            var isFirst = plain.Length == 0;
            plain.AppendLine(heading);
            foreach (var line in lines)
                plain.Append("- ").AppendLine(line);
            html += EmailHtml.SectionHeading(heading, isFirst) + EmailHtml.List(lines);

            // Above the limit the heading already says "fler än", and an exact remainder would promise rows the page
            // cannot show.
            var remaining = count.Total - items.Count;
            if (remaining > 0 && !count.IsAboveLimit)
            {
                var more = $"Och {remaining} till.";
                plain.AppendLine().AppendLine(more);
                html += EmailHtml.P(more);
            }

            if (note is not null)
            {
                plain.AppendLine().AppendLine(note);
                html += EmailHtml.P(note);
            }

            if (disclosureLink is not null)
            {
                plain.AppendLine().AppendLine(FilterDisclosureSentence)
                    .Append(FilterDisclosureAction).AppendLine(":").AppendLine(disclosureLink);
                html += EmailHtml.LinkParagraph(FilterDisclosureSentence, disclosureLink, FilterDisclosureAction);
            }

            plain.AppendLine().Append(actionLabel).AppendLine(":").AppendLine(actionLink).AppendLine();
            html += EmailHtml.Button(actionLink, actionLabel);
        }
    }

    private static string CountHeading(PeriodicReportCount count, string one, string many) =>
        count.IsAboveLimit ? $"Fler än {count.Limit} {many}"
        : count.Total == 1 ? one
        : $"{count.Total} {many}";

    /// <summary>
    /// How many Good and Top matches came besides the Strong ones above: numbers only, and one of them left out when it
    /// is zero. Above what the matches page can show, the two are one number without a split.
    /// </summary>
    private static string OtherMatches(OtherMatchCounts others)
    {
        if (others.IsAboveLimit)
            return $"Du har också fått fler än {others.Limit} bra matchningar och toppmatchningar.";

        var good = others.Good == 1 ? "1 bra matchning" : $"{others.Good} bra matchningar";
        var top = others.Top == 1 ? "1 toppmatchning" : $"{others.Top} toppmatchningar";
        return others switch
        {
            { Top: 0 } => $"Du har också fått {good}.",
            { Good: 0 } => $"Du har också fått {top}.",
            _ => $"Du har också fått {good} och {top}.",
        };
    }

    /// <summary>
    /// The e-mail consent and the switch of each section in this mail, and no other, so the reader knows which one to
    /// turn off. A name in quotation marks is a switch label on the settings page.
    /// </summary>
    private static string SwitchesThatAreOn(PeriodicReportEmail content)
    {
        var switches = new List<string> { "e-postnotiser" };
        if (content.Matches is not null)
        {
            switches.Add("bevakning av nya annonser");
            switches.Add("”Matchningar i rapporten”");
        }

        if (content.FollowedCompanies is not null)
            switches.Add("”Nya annonser via e-post” för företag du följer");

        if (content.CriterionAds is not null)
            switches.Add("”Branschbevakningar via e-post”");

        return $"{string.Join(", ", switches.SkipLast(1))} och {switches[^1]}";
    }
}
