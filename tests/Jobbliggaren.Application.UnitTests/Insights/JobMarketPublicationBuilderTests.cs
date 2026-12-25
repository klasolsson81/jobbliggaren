using System.Text.Json;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Insights.InsightsTestData;

namespace Jobbliggaren.Application.UnitTests.Insights;

public class JobMarketPublicationBuilderTests
{
    private const int NewestWeek = 11;
    private const int LastWeekBeforeThePeriod = 7;

    private static readonly InsightCellDto Hidden = InsightCellDto.Of(CellState.BelowThreshold, 0);

    private static InsightCellDto Exact(int count) => InsightCellDto.Of(CellState.Exact, count);

    [Fact]
    public void Build_CountsEachSurface_FromTheSameAds()
    {
        var publication = Publish(
        [
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 100),
            new NewAdCount(NewestWeek, "l-stockholm", "g-systemutvecklare", Remote: true, 40),
            new NewAdCount(NewestWeek - 1, "l-stockholm", "g-lakare", Remote: false, 200),
            new NewAdCount(NewestWeek, "l-orebro", "g-lakare", Remote: false, 30),
            new NewAdCount(LastWeekBeforeThePeriod, "l-stockholm", "g-lakare", Remote: false, 1000),
        ]);

        var insights = publication.Insights;
        insights.Period.ShouldBe(new InsightPeriodDto(new DateOnly(2026, 11, 23), new DateOnly(2026, 12, 20), 4));
        insights.National.Weekly[NewestWeek].ShouldBe(new NationalCountsDto(Exact(170), Exact(40)));
        insights.National.Weekly[LastWeekBeforeThePeriod].ShouldBe(new NationalCountsDto(Exact(1000), Hidden));
        insights.National.Period.ShouldBe(new NationalCountsDto(Exact(370), Exact(40)));

        insights.Regions.Select(r => r.Name).ShouldBe(["Gävleborgs län", "Stockholms län", "Örebro län"]);
        var stockholm = insights.Regions[1];
        stockholm.Weekly[NewestWeek].ShouldBe(Exact(140));
        stockholm.Period.ShouldBe(Exact(340));
        stockholm.TopOccupationGroups.ShouldBe(
        [
            new OccupationGroupInsightDto("g-lakare", "Läkare", 300, true),
            new OccupationGroupInsightDto("g-systemutvecklare", "Systemutvecklare", 40, true),
        ]);
        insights.National.TopOccupationGroups[0].ShouldBe(new OccupationGroupInsightDto("g-lakare", "Läkare", 330, true));
    }

    [Fact]
    public void Build_AnUnknownOrMissingLan_IsCountedAsNoLan_AndAnUnknownGroupIsNamedNowhere()
    {
        var publication = Publish(
        [
            new NewAdCount(NewestWeek, null, "g-lakare", Remote: false, 20),
            new NewAdCount(NewestWeek, "l-utgatt", "g-lakare", Remote: false, 15),
            new NewAdCount(NewestWeek, "l-stockholm", "g-utgatt", Remote: false, 50),
            new NewAdCount(NewestWeek, "l-stockholm", null, Remote: false, 60),
        ]);

        publication.Insights.UnspecifiedRegion.Weekly[NewestWeek].ShouldBe(Exact(35));
        publication.Insights.UnspecifiedRegion.Period.ShouldBe(Exact(35));
        publication.Insights.National.Period.NewAds.ShouldBe(Exact(145));
        publication.OccupationGroupCounts.ShouldBe([new OccupationGroupCountDto(null, null, "g-lakare", "Läkare", 35)]);
    }

    [Fact]
    public void Build_AGroupWithoutAPublicFilter_IsPublishedAndMarked()
    {
        var publication = Publish([new NewAdCount(NewestWeek, "l-stockholm", "sq3e_WVv_Fjd", Remote: false, 75)]);

        publication.Insights.National.TopOccupationGroups.ShouldBe(
            [new OccupationGroupInsightDto("sq3e_WVv_Fjd", "Personliga assistenter", 75, false)]);
    }

    [Fact]
    public void Build_GroupsWithTheSameCount_StandInSwedishOrder()
    {
        var publication = Publish(
        [
            new NewAdCount(NewestWeek, "l-stockholm", "g-akare", Remote: false, 50),
            new NewAdCount(NewestWeek, "l-stockholm", "g-systemutvecklare", Remote: false, 50),
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 50),
        ]);

        publication.Insights.National.TopOccupationGroups.Select(g => g.Name)
            .ShouldBe(["Läkare", "Systemutvecklare", "Åkare"]);
    }

    [Fact]
    public void Build_MoreThanTenGroups_AreCutInTheListButNotInTheFile()
    {
        var taxonomy = TaxonomyOf(
            [("l-1", "Stockholms län")], [.. Enumerable.Range(1, 14).Select(i => ($"g-{i:D2}", $"Grupp {i:D2}"))]);
        var counts = Enumerable.Range(1, 14)
            .Select(i => new NewAdCount(NewestWeek, "l-1", $"g-{i:D2}", Remote: false, 100 * i));

        var publication = JobMarketPublicationBuilder.Build(Now, Weeks, counts, taxonomy);

        publication.Insights.National.TopOccupationGroups.Select(g => g.NewAds)
            .ShouldBe([1400, 1300, 1200, 1100, 1000, 900, 800, 700, 600, 500]);
        publication.OccupationGroupCounts.Count(c => c.RegionConceptId is null).ShouldBe(14);
        publication.OccupationGroupCounts.Count(c => c.RegionConceptId == "l-1").ShouldBe(14);
    }

    [Fact]
    public void Build_NoAds_PublishesNoNumber()
    {
        var publication = Publish([]);

        publication.Insights.National.Weekly.ShouldAllBe(w => w == new NationalCountsDto(Hidden, Hidden));
        publication.Insights.Regions.Count.ShouldBe(3);
        publication.OccupationGroupCounts.ShouldBeEmpty();
    }

    [Fact]
    public void Build_TheWire_CarriesAStateAndAValueOnlyWhenExact()
    {
        var publication = Publish([new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 1234)]);

        var json = JsonSerializer.SerializeToElement(publication.Insights, JsonSerializerOptions.Web);

        json.GetProperty("computedAt").GetRawText().ShouldBe("\"2026-12-24T03:40:12Z\"");
        json.GetProperty("weeks")[0].GetRawText().ShouldBe(
            """{"isoYear":2026,"isoWeek":40,"startDate":"2026-09-28","endDate":"2026-10-04"}""");
        json.GetProperty("period").GetRawText().ShouldBe(
            """{"startDate":"2026-11-23","endDate":"2026-12-20","weekCount":4}""");
        json.GetProperty("national").GetProperty("weekly")[NewestWeek].GetRawText().ShouldBe(
            """{"newAds":{"state":"exact","value":1234},"remoteAds":{"state":"belowThreshold"}}""");
        json.GetProperty("national").GetProperty("topOccupationGroups")[0].GetRawText().ShouldBe(
            """{"conceptId":"g-lakare","name":"L\u00E4kare","newAds":1234,"hasPublicFilter":true}""");
        json.GetProperty("regions")[1].EnumerateObject().Select(p => p.Name).ShouldBe(
            ["conceptId", "name", "weekly", "period", "topOccupationGroups"]);
        json.GetProperty("unspecifiedRegion").EnumerateObject().Select(p => p.Name).ShouldBe(["weekly", "period"]);
        JsonSerializer.Serialize(InsightCellDto.Of(CellState.Withheld, 14), JsonSerializerOptions.Web)
            .ShouldBe("""{"state":"withheld"}""");
    }
}
