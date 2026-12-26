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
    /// links to the page that shows them all. The match section has one such list per grade, Top before Strong before Good,
    /// and one link. A listed Top match has been mailed before, so its heading says that and never "ny". A null section leaves no trace in either part, and nothing here invites the reader to switch anything on.
    /// Subject and inbox preview carry counts at most, never a title or an employer: the mail may show on a lock screen.
    /// </summary>
    public static EmailContent PeriodicReport(string baseUrl, PeriodicReportEmail content)
    {
        var trimmed = baseUrl.TrimEnd('/');
        var settingsLink = $"{trimmed}/mina-sidor/notiser";

        var headings = new List<string>();
        var plain = new StringBuilder();
        var html = Markup.Empty;
        var followsAList = false;

        if (content.Matches is { } matches)
        {
            if (matches.MailedTop is { } mailedTop)
            {
                AppendList(
                    CountHeading(
                        mailedTop.Count, "1 toppmatchning som vi redan har mejlat dig",
                        "toppmatchningar som vi redan har mejlat dig"),
                    mailedTop.Items, mailedTop.Count);
            }

            if (matches.Strong is { } strong)
                AppendList(CountHeading(strong.Count, "1 ny stark matchning", "nya starka matchningar"), strong.Items, strong.Count);
            if (matches.Good is { } good)
                AppendList(CountHeading(good.Count, "1 ny bra matchning", "nya bra matchningar"), good.Items, good.Count);
            if (matches.Others is { } others)
                AppendParagraph(OtherMatches(others, topIsListed: matches.MailedTop is not null));
            AppendAction($"{trimmed}/matchningar", "Öppna dina matchningar");
        }

        if (content.FollowedCompanies is { } followed)
        {
            AppendList(
                CountHeading(
                    followed.Count, "1 ny annons från företag du följer", "nya annonser från företag du följer"),
                followed.Items, followed.Count);
            if (followed.FilterSummary is { OnlyMatchedActive: true } or { LocationFilterActive: true })
            {
                var filtersLink = $"{trimmed}/foretag";
                plain.AppendLine().AppendLine(FilterDisclosureSentence)
                    .Append(FilterDisclosureAction).AppendLine(":").AppendLine(filtersLink);
                html += EmailHtml.LinkParagraph(FilterDisclosureSentence, filtersLink, FilterDisclosureAction);
            }

            AppendAction($"{trimmed}/foretag/bevakade/nya", "Öppna nya annonser");
        }

        if (content.CriterionAds is { } criteria)
        {
            AppendList(
                CountHeading(
                    criteria.Count, "1 ny annons från dina branschbevakningar", "nya annonser från dina branschbevakningar"),
                criteria.Items, criteria.Count);
            AppendAction($"{trimmed}/foretag/branschbevakningar", "Öppna dina branschbevakningar");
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

        // Both parts of the mail are written together, so they cannot come to say different things.
        void AppendList(string heading, IReadOnlyList<PeriodicReportAdItem> items, PeriodicReportCount count)
        {
            headings.Add(heading);
            var lines = items.Select(item => $"{item.JobTitle}, {item.CompanyName}").ToList();
            var isFirst = plain.Length == 0;
            if (followsAList)
                plain.AppendLine();
            plain.AppendLine(heading);
            foreach (var line in lines)
                plain.Append("- ").AppendLine(line);
            html += EmailHtml.SectionHeading(heading, isFirst) + EmailHtml.List(lines);

            // Above the limit the heading already says "fler än", and an exact remainder would promise rows the page
            // cannot show.
            var remaining = count.Total - items.Count;
            if (remaining > 0 && !count.IsAboveLimit)
                AppendParagraph($"Och {remaining} till.");
            followsAList = true;
        }

        void AppendParagraph(string text)
        {
            plain.AppendLine().AppendLine(text);
            html += EmailHtml.P(text);
        }

        void AppendAction(string link, string label)
        {
            plain.AppendLine().Append(label).AppendLine(":").AppendLine(link).AppendLine();
            html += EmailHtml.Button(link, label);
            followsAList = false;
        }
    }

    private static string CountHeading(PeriodicReportCount count, string one, string many) =>
        count.IsAboveLimit ? $"Fler än {count.Limit} {many}"
        : count.Total == 1 ? one
        : $"{count.Total} {many}";

    /// <summary>
    /// How many matches came besides the listed ones, as numbers only. Each grade is named only when it is counted here.
    /// Top matches counted beside a list of others are that many more ("till").
    /// </summary>
    private static string OtherMatches(OtherMatchCounts others, bool topIsListed)
    {
        var end = topIsListed && others.Top > 0 ? " till." : ".";
        if (others.IsAboveLimit)
        {
            var grades = others switch
            {
                { Top: 0 } => others.Limit == 1 ? "bra matchning" : "bra matchningar",
                { Good: 0 } => others.Limit == 1 ? "toppmatchning" : "toppmatchningar",
                _ => "bra matchningar och toppmatchningar",
            };
            return $"Du har också fått fler än {others.Limit} {grades}{end}";
        }

        var good = others.Good == 1 ? "1 bra matchning" : $"{others.Good} bra matchningar";
        var top = others.Top == 1 ? "1 toppmatchning" : $"{others.Top} toppmatchningar";
        return others switch
        {
            { Top: 0 } => $"Du har också fått {good}.",
            { Good: 0 } => $"Du har också fått {top}{end}",
            _ => $"Du har också fått {good} och {top}{end}",
        };
    }

    /// <summary>
    /// The e-mail consent, the report and the switch of each part of this mail, and no other, so the reader knows which one to
    /// turn off. A name in quotation marks is a switch label on the settings page.
    /// </summary>
    private static string SwitchesThatAreOn(PeriodicReportEmail content)
    {
        var switches = new List<string> { "e-postnotiser", "”Rapporten”" };
        if (content.Matches is not null)
        {
            switches.Add("bevakning av nya annonser");
            if (content.Matches.MailedTop is not null)
                switches.Add("”Toppmatchningar via e-post”");
            if (content.Matches.Strong is not null)
                switches.Add("”Starka matchningar”");
            if (content.Matches.Good is not null)
                switches.Add("”Bra matchningar”");
        }

        if (content.FollowedCompanies is not null)
            switches.Add("”Företag du följer”");

        if (content.CriterionAds is not null)
            switches.Add("”Branschbevakningar”");

        return $"{string.Join(", ", switches.SkipLast(1))} och {switches[^1]}";
    }
}
