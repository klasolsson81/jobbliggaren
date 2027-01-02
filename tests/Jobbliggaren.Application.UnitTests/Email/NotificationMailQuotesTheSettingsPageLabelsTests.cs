using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Infrastructure.Email;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

public class NotificationMailQuotesTheSettingsPageLabelsTests
{
    private const string BaseUrl = "https://jobbliggaren.se";

    private static readonly Regex Quoted = new("”(?<label>[^”]*)”", RegexOptions.CultureInvariant);

    // F-V9 (#2413), ADR 0217: the keys of every label a mail quotes, one per mail it carries. The watch is named in the
    // state form, unquoted, since its own label stands on another page.
    public static TheoryData<string, string[]> MailsAndTheLabelKeysTheyQuote => new()
    {
        { "MatchNotification", ["mailChoices.topDirect"] },
        {
            "PeriodicReport",
            [
                "mailChoices.top", "mailChoices.strong", "mailChoices.good", "mailChoices.follow", "mailChoices.criterion",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(MailsAndTheLabelKeysTheyQuote))]
    public void EveryLabelTheMailQuotes_IsASwitchLabelInTheSvSettingsCatalogue(string mail, string[] labelKeys)
    {
        var content = Render(mail);
        var labels = labelKeys.Select(SvSettingsValue).ToList();

        QuotedLabels(content.PlainTextBody).ShouldBe(labels, ignoreOrder: true);
        QuotedLabels(WebUtility.HtmlDecode(content.HtmlBody)).ShouldBe(labels, ignoreOrder: true);
    }

    [Theory]
    [MemberData(nameof(MailsAndTheLabelKeysTheyQuote))]
    public void EveryMailAboutMatches_NamesTheWatch_AndNeverQuotesItsSwitchLabel(string mail, string[] labelKeys)
    {
        var content = Render(mail);
        var watchLabel = SvSettingsValue("backgroundMatch.toggleLabel");

        labelKeys.ShouldNotContain("backgroundMatch.toggleLabel");
        foreach (var body in new[] { content.PlainTextBody, WebUtility.HtmlDecode(content.HtmlBody) })
        {
            QuotedLabels(body).ShouldNotContain(watchLabel);
            MailText.Unwrapped(body).ShouldContain("av nya annonser");
        }
    }

    private static List<string> QuotedLabels(string body) =>
        Quoted.Matches(body).Select(match => match.Groups["label"].Value).Distinct(StringComparer.Ordinal).ToList();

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

    private static string SvSettingsValue(string key)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(SvSettingsPath()));
        var node = document.RootElement;
        foreach (var part in key.Split('.'))
            node = node.GetProperty(part);
        return node.GetString().ShouldNotBeNull();
    }

    private static string SvSettingsPath()
    {
        var relative = Path.Combine("web", "jobbliggaren-web", "messages", "sv", "settings.json");
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not find {relative} by walking up from {AppContext.BaseDirectory}.");
    }
}
