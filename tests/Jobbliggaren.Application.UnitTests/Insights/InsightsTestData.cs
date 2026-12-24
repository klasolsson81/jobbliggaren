using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Infrastructure.Time;

namespace Jobbliggaren.Application.UnitTests.Insights;

internal static class InsightsTestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 24, 3, 40, 12, 345, TimeSpan.Zero);

    public static readonly IReadOnlyList<InsightWeekDto> Weeks = InsightWeeks.NewestCompleteAt(Now, new SwedishCalendar());

    /// <summary>Three län, listed out of Swedish order, and a few occupation groups in two fields.</summary>
    public static readonly TaxonomyTreeDto Taxonomy = TaxonomyOf(
        [("l-orebro", "Örebro län"), ("l-stockholm", "Stockholms län"), ("l-gavle", "Gävleborgs län")],
        [("g-lakare", "Läkare"), ("sq3e_WVv_Fjd", "Personliga assistenter"), ("g-systemutvecklare", "Systemutvecklare"),
         ("g-akare", "Åkare")]);

    public static TaxonomyTreeDto TaxonomyOf(
        IEnumerable<(string Id, string Name)> regions, IReadOnlyList<(string Id, string Name)> groups) => new(
        [.. regions.Select(r => new TaxonomyRegionDto(r.Id, r.Name, []))],
        [
            new TaxonomyOccupationFieldDto("f-1", "Ett", [],
                [.. groups.Take(2).Select(g => new TaxonomyOccupationGroupDto(g.Id, g.Name))]),
            new TaxonomyOccupationFieldDto("f-2", "Två", [],
                [.. groups.Skip(2).Select(g => new TaxonomyOccupationGroupDto(g.Id, g.Name))]),
        ],
        [],
        []);

    public static JobMarketPublication Publish(IEnumerable<NewAdCount> counts) =>
        JobMarketPublicationBuilder.Build(Now, Weeks, counts, Taxonomy);
}
