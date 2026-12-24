namespace Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;

/// <summary>The figures that can be downloaded, by the name in the address.</summary>
public static class JobMarketCsvFigures
{
    public const string NewAdsByWeek = "new-ads-by-week";
    public const string NewAdsByRegionAndWeek = "new-ads-by-region-and-week";
    public const string NewAdsByRegionAndOccupationGroup = "new-ads-by-region-and-occupation-group";
    public const string RemoteShareByWeek = "remote-share-by-week";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        NewAdsByWeek,
        NewAdsByRegionAndWeek,
        NewAdsByRegionAndOccupationGroup,
        RemoteShareByWeek,
    };
}
