using System.Globalization;
using System.Text;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Application.Insights.Queries.GetJobMarketInsightsCsv;
using NSubstitute;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Insights.InsightsTestData;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>The CSV files as bytes (ADR 0212), read through the handler that serves them.</summary>
public class JobMarketCsvTests
{
    private const int NewestWeek = 11;

    public static TheoryData<string> Figures => [.. JobMarketCsvFigures.All];

    [Theory]
    [MemberData(nameof(Figures))]
    public async Task EveryFile_OpensInASwedishSpreadsheet(string figure)
    {
        var file = await FileAsync(figure, PublishedFloorTests.RandomPublication(new Random(1), out _));

        file.FileName.ShouldBe($"jobbliggaren-{figure}-2026-W51.csv");
        var bytes = file.Content.ToArray();
        bytes[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        text.ShouldEndWith("\r\n");
        text.Replace("\r\n", string.Empty, StringComparison.Ordinal).ShouldNotContain('\n');
        Rows(file).Select(r => r.Count).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ByWeek_NamesTheWeekTheNumberAndHowItIsReported()
    {
        var rows = Rows(await FileAsync(JobMarketCsvFigures.NewAdsByWeek, Publish(
        [
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 1234),
            new NewAdCount(NewestWeek - 1, "l-stockholm", "g-lakare", Remote: false, 4),
        ])));

        rows.Count.ShouldBe(13);
        rows[0].Values.ShouldBe(["vecka", "vecka_start", "vecka_slut", "nya_annonser", "redovisning"]);
        rows[1].Values.ShouldBe(["2026-W40", "2026-09-28", "2026-10-04", "", "färre än 10"]);
        rows[11].Values.ShouldBe(["2026-W50", "2026-12-07", "2026-12-13", "", "färre än 10"]);
        rows[12].Values[0].ShouldBe("2026-W51");
    }

    [Fact]
    public async Task ByRegionAndWeek_ListsEveryLanAndTheAdsWithoutOne()
    {
        var rows = Rows(await FileAsync(JobMarketCsvFigures.NewAdsByRegionAndWeek, Publish(
        [
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 50),
            new NewAdCount(NewestWeek, null, "g-lakare", Remote: false, 20),
        ])));

        rows[0].Values.ShouldBe(["vecka", "vecka_start", "vecka_slut", "lan", "nya_annonser", "redovisning"]);
        rows.Skip(1).Select(r => r.Values[3]).Distinct()
            .ShouldBe(["Gävleborgs län", "Stockholms län", "Örebro län", "Inget län angivet"]);
        rows.Count.ShouldBe(1 + 4 * 12);
        rows[24].Values.ShouldBe(["2026-W51", "2026-12-14", "2026-12-20", "Stockholms län", "50", "exakt"]);
        rows[^1].Values.ShouldBe(["2026-W51", "2026-12-14", "2026-12-20", "Inget län angivet", "20", "exakt"]);
    }

    [Fact]
    public async Task ByRegionAndOccupationGroup_ListsPublishedCountsOnly_AndQuotesANameThatNeedsIt()
    {
        var taxonomy = TaxonomyOf(
            [("l-1", "Stockholms län")], [("g-1", "Kockar; \"kallskänkor\""), ("g-2", "Läkare"), ("g-3", "Åkare")]);
        var publication = JobMarketPublicationBuilder.Build(Now, Weeks,
        [
            new NewAdCount(NewestWeek, "l-1", "g-1", Remote: false, 75),
            new NewAdCount(NewestWeek, "l-1", "g-2", Remote: false, 30),
        ], taxonomy);

        var file = await FileAsync(JobMarketCsvFigures.NewAdsByRegionAndOccupationGroup, publication);

        Encoding.UTF8.GetString(file.Content.Span).ShouldContain(";g-1;\"Kockar; \"\"kallskänkor\"\"\";75\r\n");
        Rows(file).Select(r => r.Values).ShouldBe(
        [
            ["period_start", "period_slut", "lan_id", "lan", "yrkesgrupp_id", "yrkesgrupp", "nya_annonser"],
            ["2026-11-23", "2026-12-20", "", "Hela landet", "g-1", "Kockar; \"kallskänkor\"", "75"],
            ["2026-11-23", "2026-12-20", "", "Hela landet", "g-2", "Läkare", "30"],
            ["2026-11-23", "2026-12-20", "l-1", "Stockholms län", "g-1", "Kockar; \"kallskänkor\"", "75"],
            ["2026-11-23", "2026-12-20", "l-1", "Stockholms län", "g-2", "Läkare", "30"],
        ]);
    }

    [Fact]
    public async Task RemoteShare_IsWrittenWithADecimalComma_AndOnlyFromTwoPublishedNumbers()
    {
        var rows = Rows(await FileAsync(JobMarketCsvFigures.RemoteShareByWeek, Publish(
        [
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: false, 988),
            new NewAdCount(NewestWeek, "l-stockholm", "g-lakare", Remote: true, 246),
            new NewAdCount(NewestWeek - 5, "l-stockholm", "g-lakare", Remote: false, 1000),
        ])));

        rows[0].Values.ShouldBe(
        [
            "vecka", "vecka_start", "vecka_slut", "nya_annonser", "nya_annonser_redovisning", "distansannonser",
            "distansannonser_redovisning", "andel_distans_procent",
        ]);
        rows[12].Values[3..].ShouldBe(["1234", "exakt", "246", "exakt", "19,9"]);
        rows[7].Values[3..].ShouldBe(["1000", "exakt", "", "färre än 10", ""]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task EveryFile_HoldsTheFloor_AndSaysWhatThePageSays(int seed)
    {
        var publication = PublishedFloorTests.RandomPublication(new Random(seed), out _);
        var insights = publication.Insights;

        var weeks = Rows(await FileAsync(JobMarketCsvFigures.NewAdsByWeek, publication)).Skip(1).ToList();
        weeks.Select(r => r.Values[3..5]).ShouldBe(insights.National.Weekly.Select(w => Reported(w.NewAds)));

        var regions = Rows(await FileAsync(JobMarketCsvFigures.NewAdsByRegionAndWeek, publication)).Skip(1).ToList();
        regions.Select(r => r.Values[4..6]).ShouldBe(
            insights.Regions.SelectMany(r => r.Weekly).Concat(insights.UnspecifiedRegion.Weekly).Select(Reported));

        var remote = Rows(await FileAsync(JobMarketCsvFigures.RemoteShareByWeek, publication)).Skip(1).ToList();
        remote.Select(r => r.Values[5..7]).ShouldBe(insights.National.Weekly.Select(w => Reported(w.RemoteAds)));
        remote.ShouldAllBe(r => r.Values[7].Length == 0 || (r.Values[4] == "exakt" && r.Values[6] == "exakt"));

        var groups = Rows(await FileAsync(JobMarketCsvFigures.NewAdsByRegionAndOccupationGroup, publication)).Skip(1).ToList();
        groups.Count.ShouldBe(publication.OccupationGroupCounts.Count);

        // Read on its own terms: every count in any file is at least ten, and a hidden one leaves its field empty.
        string[] numbers =
        [
            .. weeks.Select(r => r.Values[3]), .. regions.Select(r => r.Values[4]), .. remote.Select(r => r.Values[3]),
            .. remote.Select(r => r.Values[5]), .. groups.Select(r => r.Values[6]),
        ];
        numbers.Where(n => n.Length > 0).ShouldAllBe(n => int.Parse(n, CultureInfo.InvariantCulture) >= 10);
        numbers.ShouldContain(string.Empty, "the table must hide something for this test to say anything");
    }

    [Fact]
    public async Task AnUnknownFigure_IsNoFigure_AlsoWhenNothingIsPublished() =>
        (await AnswerAsync("job-ads", published: null)).ShouldBeOfType<JobMarketCsvAnswer.NoSuchFigure>();

    [Fact]
    public async Task NothingPublished_IsUnavailable() =>
        (await AnswerAsync(JobMarketCsvFigures.NewAdsByWeek, published: null))
            .ShouldBeOfType<JobMarketCsvAnswer.Unavailable>();

    private static string[] Reported(InsightCellDto cell) => cell.State switch
    {
        CellState.Exact => [cell.Value!.Value.ToString(CultureInfo.InvariantCulture), "exakt"],
        CellState.BelowThreshold => ["", "färre än 10"],
        _ => ["", "visas inte"],
    };

    private static async Task<JobMarketCsvAnswer.Available> FileAsync(string figure, JobMarketPublication publication) =>
        (await AnswerAsync(figure, publication)).ShouldBeOfType<JobMarketCsvAnswer.Available>();

    private static async Task<JobMarketCsvAnswer> AnswerAsync(string figure, JobMarketPublication? published)
    {
        var reader = Substitute.For<IJobMarketPublicationReader>();
        reader.Current.Returns(published);
        return await new GetJobMarketInsightsCsvQueryHandler(reader)
            .Handle(new GetJobMarketInsightsCsvQuery(figure), TestContext.Current.CancellationToken);
    }

    private static List<Row> Rows(JobMarketCsvAnswer.Available file) =>
        [.. Encoding.UTF8.GetString(file.Content.Span[3..])
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(line => new Row([.. Fields(line)]))];

    private static IEnumerable<string> Fields(string line)
    {
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"')
            {
                field.Append('"');
                i++;
            }
            else if (line[i] == '"')
            {
                quoted = !quoted;
            }
            else if (line[i] == ';' && !quoted)
            {
                yield return field.ToString();
                field.Clear();
            }
            else
            {
                field.Append(line[i]);
            }
        }

        yield return field.ToString();
    }

    private sealed record Row(string[] Values)
    {
        public int Count => Values.Length;
    }
}
