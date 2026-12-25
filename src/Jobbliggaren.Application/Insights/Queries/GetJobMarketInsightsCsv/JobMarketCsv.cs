using System.Diagnostics;
using System.Globalization;
using System.Text;
using Jobbliggaren.Application.Insights.Common;

namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;

/// <summary>
/// Writes a published figure as a CSV file a Swedish spreadsheet opens directly: UTF-8 with a byte order mark, semicolons,
/// decimal comma, CRLF and RFC 4180 quoting. It reads the same publication as the page, so it can hold nothing the floor hid.
/// </summary>
internal static class JobMarketCsv
{
    private const string Separator = ";";
    // The names the page /insikter uses for the same rows.
    private const string WholeCountry = "Hela landet";
    private const string NoRegion = "Inget län angivet";

    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    public static byte[] Render(string figure, JobMarketPublication publication)
    {
        var insights = publication.Insights;
        var rows = figure switch
        {
            JobMarketCsvFigures.NewAdsByWeek => ByWeek(insights),
            JobMarketCsvFigures.NewAdsByRegionAndWeek => ByRegionAndWeek(insights),
            JobMarketCsvFigures.NewAdsByRegionAndOccupationGroup => ByRegionAndOccupationGroup(publication),
            JobMarketCsvFigures.RemoteShareByWeek => RemoteShareByWeek(insights),
            _ => throw new UnreachableException("The handler admits known figures only."),
        };

        var text = new StringBuilder();
        foreach (var row in rows)
            text.AppendJoin(Separator, row.Select(Quote)).Append("\r\n");

        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    /// <summary>The week as ISO 8601 writes it: <c>2026-W51</c>.</summary>
    public static string Name(InsightWeekDto week) =>
        string.Create(CultureInfo.InvariantCulture, $"{week.IsoYear:D4}-W{week.IsoWeek:D2}");

    private static IEnumerable<string[]> ByWeek(JobMarketInsightsDto insights)
    {
        yield return ["vecka", "vecka_start", "vecka_slut", "nya_annonser", "redovisning"];
        for (var w = 0; w < insights.Weeks.Count; w++)
            yield return [.. Dates(insights.Weeks[w]), .. Cell(insights.National.Weekly[w].NewAds)];
    }

    private static IEnumerable<string[]> ByRegionAndWeek(JobMarketInsightsDto insights)
    {
        yield return ["vecka", "vecka_start", "vecka_slut", "lan", "nya_annonser", "redovisning"];
        foreach (var region in insights.Regions)
        {
            for (var w = 0; w < insights.Weeks.Count; w++)
                yield return [.. Dates(insights.Weeks[w]), region.Name, .. Cell(region.Weekly[w])];
        }

        for (var w = 0; w < insights.Weeks.Count; w++)
            yield return [.. Dates(insights.Weeks[w]), NoRegion, .. Cell(insights.UnspecifiedRegion.Weekly[w])];
    }

    // Every row is a published number, so there is no column for how it is reported.
    private static IEnumerable<string[]> ByRegionAndOccupationGroup(JobMarketPublication publication)
    {
        yield return ["period_start", "period_slut", "lan_id", "lan", "yrkesgrupp_id", "yrkesgrupp", "nya_annonser"];
        var period = publication.Insights.Period;
        foreach (var count in publication.OccupationGroupCounts)
        {
            yield return
            [
                Date(period.StartDate),
                Date(period.EndDate),
                count.RegionConceptId ?? string.Empty,
                count.RegionName ?? WholeCountry,
                count.OccupationGroupConceptId,
                count.OccupationGroupName,
                Number(count.NewAds),
            ];
        }
    }

    // The share is of two published numbers, and it is left out when either of them is.
    private static IEnumerable<string[]> RemoteShareByWeek(JobMarketInsightsDto insights)
    {
        yield return
        [
            "vecka", "vecka_start", "vecka_slut", "nya_annonser", "nya_annonser_redovisning", "distansannonser",
            "distansannonser_redovisning", "andel_distans_procent",
        ];
        for (var w = 0; w < insights.Weeks.Count; w++)
        {
            var (all, remote) = insights.National.Weekly[w];
            var share = all.Value is { } whole && remote.Value is { } part
                ? Math.Round(100m * part / whole, 1, MidpointRounding.AwayFromZero).ToString("0.0", Swedish)
                : string.Empty;
            yield return [.. Dates(insights.Weeks[w]), .. Cell(all), .. Cell(remote), share];
        }
    }

    private static string[] Dates(InsightWeekDto week) => [Name(week), Date(week.StartDate), Date(week.EndDate)];

    private static string[] Cell(InsightCellDto cell) => cell.State switch
    {
        CellState.Exact => [Number(cell.Value!.Value), "exakt"],
        CellState.BelowThreshold => [string.Empty, "färre än 10"],
        CellState.Withheld => [string.Empty, "visas inte"],
        _ => throw new UnreachableException($"Unmapped cell state {cell.State}."),
    };

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string field) =>
        field.AsSpan().ContainsAny(";\"\r\n") ? $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : field;
}
