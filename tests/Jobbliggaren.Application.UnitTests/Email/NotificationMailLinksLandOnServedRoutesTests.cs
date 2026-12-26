using System.Net;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Infrastructure.Email;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

/// <summary>
/// #1740 (security-auditor Minor 7): every link the two notification mails build lands on a page the web
/// app serves.
///
/// <para>
/// The mails carry the link to the page where they are switched off, <c>{baseUrl}/mina-sidor/notiser</c>. The template
/// tests pin that literal and the web app pins its own routes, but nothing joined the two: renaming the page would break
/// that link in every mail sent afterwards, with every suite green. The web app's route guard reads
/// only its own <c>src/</c>, so it cannot see this producer. Same move as
/// <see cref="ContactAddressMatchesPublishedContactTests"/>: a C# test reads the web app's files.
/// </para>
///
/// <para>
/// "Served" means a <c>page.tsx</c> under <c>src/app/(app)/</c> whose URL is the link's path. Route groups
/// add no URL segment, and parallel-route slots (<c>@modal</c>) and private folders serve no URL of their own.
/// A dynamic segment (<c>[id]</c>) serves a segment that parses as a GUID, the one dynamic value the templates
/// write, so the direct match mail's <c>/jobb/{id}</c> lands on <c>(app)/jobb/[id]/page.tsx</c> (#2094).
/// A retired path that only answers with a 308 has no page, so a link to one fails here as well.
/// </para>
/// </summary>
public class NotificationMailLinksLandOnServedRoutesTests
{
    private const string BaseUrl = "https://jobbliggaren.se";

    private static readonly Regex HtmlLink = new(
        "href=\"(?<url>[^\"]+)\"", RegexOptions.CultureInvariant);

    private static readonly Regex TextLink = new(
        Regex.Escape(BaseUrl) + @"[^\s""<]*", RegexOptions.CultureInvariant);

    public static TheoryData<string> Mails =>
        new() { "MatchNotification", "PeriodicReport" };

    [Theory]
    [MemberData(nameof(Mails))]
    public void EveryLinkInTheMail_IsAPageTheWebAppServes(string mail)
    {
        var served = ServedAppRoutes();
        var paths = LinkPaths(Render(mail));

        paths.ShouldNotBeEmpty(
            $"{mail} rendered no link to {BaseUrl}, so the sweep below would pass on nothing.");
        foreach (var path in paths)
        {
            IsServed(path, served).ShouldBeTrue(
                $"{mail} links to {BaseUrl}{path}, and no page.tsx under web/jobbliggaren-web/src/app/(app)/ "
                + "serves that path. A mail already sent keeps its link, so a renamed page needs a permanent "
                + "redirect as well as the new link.");
        }
    }

    /// <summary>
    /// The test above follows only the link the templates build today, so once the link moves, nothing
    /// else holds the old path (security-auditor, #1891 row 14).
    /// </summary>
    public static TheoryData<string> PathsSentMailsCarry =>
        new() { "/mina-sidor", "/mina-sidor/notiser", "/matchningar", "/jobb", "/foretag", "/foretag/bevakade/nya", "/foretag/branschbevakningar" };

    [Theory]
    [MemberData(nameof(PathsSentMailsCarry))]
    public void EveryPathASentMailCarries_StaysAPageTheWebAppServes(string path)
    {
        IsServed(path, ServedAppRoutes()).ShouldBeTrue(
            $"Mails already sent link to {BaseUrl}{path}, and no page.tsx under "
            + "web/jobbliggaren-web/src/app/(app)/ serves that path.");
    }

    /// <summary>
    /// Every mail in the form that renders every link it can carry: a match mail with one ad links it, and
    /// the report links to <c>/foretag</c> only from its filter disclosure, so every section and the summary are set.
    /// </summary>
    private static EmailTemplates.EmailContent Render(string mail) => mail switch
    {
        "MatchNotification" => EmailTemplates.MatchNotification(
            BaseUrl,
            new MatchNotificationEmail(
                Items: [new MatchNotificationItem(
                    Guid.Parse("0b7f3c1e-5a2d-4e8f-9c61-2d4a8e7b3f10"), "Backend-utvecklare", "Acme AB", "Toppmatch")])),
        "PeriodicReport" => EmailTemplates.PeriodicReport(
            BaseUrl,
            new PeriodicReportEmail(
                new MatchReportContent(
                    new MatchReportList(
                        [new PeriodicReportAdItem("Undersköterska", "Epsilon AB")], new PeriodicReportCount(1, 10)),
                    new MatchReportList(
                        [new PeriodicReportAdItem("Backend-utvecklare", "Acme AB")], new PeriodicReportCount(1, 10)),
                    new MatchReportList(
                        [new PeriodicReportAdItem("Systemutvecklare", "Delta AB")], new PeriodicReportCount(1, 10))),
                new FollowedCompanyReportContent(
                    [new PeriodicReportAdItem("Frontend-utvecklare", "Beta AB")],
                    new PeriodicReportCount(1, 100),
                    new FollowedCompanyFilterSummary(OnlyMatchedActive: true, LocationFilterActive: true)),
                new CriterionReportContent(
                    [new PeriodicReportAdItem("Snickare", "Gamma AB")], new PeriodicReportCount(1, 100)))),
        _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, "no such mail in this test"),
    };

    /// <summary>The path of every link to <see cref="BaseUrl"/> in either body, without query or fragment.</summary>
    private static HashSet<string> LinkPaths(EmailTemplates.EmailContent content)
    {
        var urls = HtmlLink.Matches(content.HtmlBody)
            .Select(m => WebUtility.HtmlDecode(m.Groups["url"].Value))
            .Concat(TextLink.Matches(content.PlainTextBody).Select(m => m.Value))
            .Where(url => url.StartsWith(BaseUrl + "/", StringComparison.Ordinal));

        return urls
            .Select(url => url[BaseUrl.Length..].Split('?', '#')[0])
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// True when a served route matches <paramref name="path"/> segment by segment, a <c>[param]</c> segment
    /// matching only a GUID, so a static path is never served by a dynamic sibling at the same depth. A catch-all
    /// (<c>[...param]</c>) is not served under <c>(app)</c> and is not modelled.
    /// </summary>
    private static bool IsServed(string path, HashSet<string> served)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return served.Any(route =>
        {
            var routeSegments = route.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return routeSegments.Length == segments.Length
                && routeSegments.Zip(segments).All(pair =>
                    pair.First == pair.Second
                    || (pair.First.StartsWith('[') && pair.First.EndsWith(']')
                        && Guid.TryParseExact(pair.Second, "D", out _)));
        });
    }

    /// <summary>The URL of every <c>page.tsx</c> under <c>src/app/(app)/</c>.</summary>
    private static HashSet<string> ServedAppRoutes()
    {
        var app = Path.Combine(FindWebApp(), "src", "app", "(app)");
        Directory.Exists(app).ShouldBeTrue($"expected the authenticated route group at {app}");

        var served = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in Directory.EnumerateFiles(app, "page.tsx", SearchOption.AllDirectories))
        {
            var segments = Path.GetRelativePath(app, Path.GetDirectoryName(page)!)
                .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
                .Where(s => s != ".")
                .ToList();

            if (segments.Any(s => s.StartsWith('@') || s.StartsWith('_'))) continue;

            served.Add("/" + string.Join('/', segments.Where(s => !s.StartsWith('('))));
        }

        return served;
    }

    private static string FindWebApp()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "web", "jobbliggaren-web");
            if (Directory.Exists(Path.Combine(candidate, "src", "app"))) return candidate;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not find web/jobbliggaren-web/src/app by walking up from {AppContext.BaseDirectory}. "
            + "This test reads the web app's routes and needs the repo checkout to be present.");
    }
}
