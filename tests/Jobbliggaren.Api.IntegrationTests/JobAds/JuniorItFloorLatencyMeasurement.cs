using System.Diagnostics;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.JobAds.Junior;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2293 (ADR 0166, the Amendment 2026-11-22; ADR 0064, rule (d)) — the junior list's floor for indexing on
/// <see cref="JuniorLatencyCorpus"/>, with an organisation number on its employers.
/// </summary>
/// <remarks>
/// <para>
/// <b>The pin:</b> every scan of <c>job_ads</c> in the floor's statement goes through
/// <c>ix_job_ads_occupation_group_concept_id</c>, and none is a sequential scan. That is what bounds the statement's cost
/// by the enabled field's ads rather than by the corpus (ADR 0064, the amendment for #2293, b2).
/// </para>
/// <para>
/// <b>The observation</b> on #2297's r2 corpus (<see cref="JuniorCorpusShape.R2"/>): the
/// handler's seven statements on the default view and on each of <see cref="JuniorLatencyCorpus.CandidateViewsAsync"/>'s
/// views, the option counts alone, the floor's statement alone, the database time one address can spend at the list's
/// bucket on the costliest of them, the corpus's listed ads in the field, and the costliest view's seven plans, all
/// written to the test output for ADR 0190's Measurements. The figures are a developer machine's.
/// </para>
/// </remarks>
[Collection("JobAdBrowsePlan")]
[Trait("Category", "SmokeTest")]
public class JuniorItFloorLatencyMeasurement(JobAdBrowsePlanFixture fixture, ITestOutputHelper output)
{
    private const string IndexName = "ix_job_ads_occupation_group_concept_id";

    private readonly JobAdBrowsePlanFixture _fixture = fixture;
    private readonly ITestOutputHelper _output = output;

    [Fact]
    public async Task TheFloorStatement_ScansJobAdsOnlyThroughTheOccupationGroupIndex()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = _fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (catalog, taxonomy, _) = await SeedAsync(db, ct);

        CapturedCommand floor;
        using (var capture = new CommandCapture(db))
        {
            await new JuniorItJobAdQuery(db, SearchTextResolvers.ForJuniorList(db, catalog, taxonomy))
                .MeetsFloorAsync(DateTimeOffset.UtcNow, ct);
            floor = capture.Commands.ShouldHaveSingleItem();
        }

        var scans = await JobAdsScansAsync(db, floor, ct);
        scans.ShouldNotBeEmpty("The captured statement reads no job_ads: it is not the floor's.");
        scans.Where(scan => scan != IndexName).ShouldBeEmpty(
            $"A scan of job_ads in the floor's statement does not go through {IndexName}: its cost is no longer bounded by "
            + "the field." + Environment.NewLine + string.Join(Environment.NewLine, scans));
    }

    [Fact]
    public async Task JuniorItFloor_LatencyAgainstAdr0045ClassA()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = _fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeding = Stopwatch.StartNew();
        var (catalog, taxonomy, groups) = await SeedAsync(db, ct);
        _output.WriteLine($"Seeded {JuniorCorpusShape.R2.TotalRows:N0} ads in {seeding.Elapsed.TotalSeconds:F0} s.");

        var clock = new MutableFakeDateTimeProvider { UtcNow = DateTimeOffset.UtcNow };
        var port = new JuniorItJobAdQuery(db, SearchTextResolvers.ForJuniorList(db, catalog, taxonomy));
        var handler = new GetPublicJuniorItJobAdsQueryHandler(port, taxonomy, catalog, clock);
        var defaultView = new GetPublicJuniorItJobAdsQuery(PublicJobAdFilter.None, JobAdSortBy.PublishedAtDesc, 1);

        var page = (await handler.Handle(defaultView, ct)).ShouldBeOfType<PublicJuniorItJobAdsPage.Available>();
        page.Rows.TotalCount.ShouldBeGreaterThan(0, "a floor over nothing times nothing");
        page.FloorHolds.ShouldBeTrue("the corpus clears the floor, so its statement is evaluated whole");
        var inField = await db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(clock.UtcNow))
            .Where(JuniorMembership.InFields(groups))
            .CountAsync(ct);
        var inFieldAnyStatus = await db.JobAds.AsNoTracking().Where(JuniorMembership.InFields(groups)).CountAsync(ct);
        var assessments = await db.JuniorAssessments.AsNoTracking().CountAsync(ct);

        var timed = new List<(JuniorItView View, double P50, double P95)>();
        foreach (var view in await JuniorLatencyCorpus.CandidateViewsAsync(handler, ct))
        {
            var (p50, p95) = await JuniorLatencyCorpus.MeasureAsync(() => handler.Handle(view.Query, ct).AsTask(), ct);
            timed.Add((view, p50, p95));
        }

        var costliest = timed.MaxBy(t => t.P95);

        // The two answers that stop early (security-auditor's Q8 (a)): a value the vocabulary does not hold, before any
        // statement, and the page after the narrowest view's last, after its count.
        var noSuchValue = defaultView with { Filter = PublicJobAdFilter.None with { Municipality = "zzzz_zzz_zzz" } };
        (await handler.Handle(noSuchValue, ct)).ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchValue>();
        var narrowest = timed.Select(t => t.View).MinBy(v => v.Total)!;
        var pastTheEnd = narrowest.Query with
        {
            Page = (narrowest.Total + PublicJuniorItJobAdLimits.PageSize - 1) / PublicJuniorItJobAdLimits.PageSize + 1,
        };
        (await handler.Handle(pastTheEnd, ct)).ShouldBeOfType<PublicJuniorItJobAdsPage.NoSuchPage>();
        var (noSuchValueP50, noSuchValueP95) = await JuniorLatencyCorpus.MeasureAsync(
            () => handler.Handle(noSuchValue, ct).AsTask(), ct);
        var (pastTheEndP50, pastTheEndP95) = await JuniorLatencyCorpus.MeasureAsync(
            () => handler.Handle(pastTheEnd, ct).AsTask(), ct);
        var (defaultP50, defaultP95) = await JuniorLatencyCorpus.MeasureAsync(() => handler.Handle(defaultView, ct).AsTask(), ct);
        var (optionsP50, optionsP95) = await JuniorLatencyCorpus.MeasureAsync(
            () => port.CountOptionsAsync(clock.UtcNow, PublicJobAdFilter.None, ct).AsTask(), ct);
        var (floorP50, floorP95) = await JuniorLatencyCorpus.MeasureAsync(
            () => port.MeetsFloorAsync(clock.UtcNow, ct).AsTask(), ct);
        var bucket = new Jobbliggaren.Api.RateLimiting.RateLimitingOptions().PublicJobAdJuniorIt;
        var perMinute = bucket.PermitLimit * 60.0 / bucket.WindowSeconds;

        _output.WriteLine($"corpus: {inFieldAnyStatus} ads in the field of any status, {assessments} assessment rows, "
            + $"{inField} listed ads in the field, {page.Rows.TotalCount} listed juniors");
        _output.WriteLine($"{"default view, seven statements",-52} p50 {defaultP50,6:F1} ms  p95 {defaultP95,6:F1} ms");
        foreach (var (view, p50, p95) in timed)
            _output.WriteLine($"{view.Label + $" ({view.Total} ads)",-52} p50 {p50,6:F1} ms  p95 {p95,6:F1} ms");
        _output.WriteLine($"{"an unknown kommun, no statement",-52} p50 {noSuchValueP50,6:F1} ms  p95 {noSuchValueP95,6:F1} ms");
        _output.WriteLine($"{$"page {pastTheEnd.Page} of the narrowest view, past its end",-52} p50 {pastTheEndP50,6:F1} ms  "
            + $"p95 {pastTheEndP95,6:F1} ms");
        _output.WriteLine($"{"the options alone, no axis",-52} p50 {optionsP50,6:F1} ms  p95 {optionsP95,6:F1} ms");
        _output.WriteLine($"{"the floor alone",-52} p50 {floorP50,6:F1} ms  p95 {floorP95,6:F1} ms");
        _output.WriteLine($"the costliest path: {costliest.View.Label}.");
        _output.WriteLine($"one address at {perMinute:F0} a minute: {costliest.P95 * perMinute:F0} ms of database time a minute at the "
            + $"costliest path's p95, {defaultP95 * perMinute:F0} ms at the default view's, of which the options are "
            + $"{optionsP95 * perMinute:F0} ms and the floor {floorP95 * perMinute:F0} ms.");

        IReadOnlyList<CapturedCommand> sent;
        using (var capture = new CommandCapture(db))
        {
            await handler.Handle(costliest.View.Query, ct);
            sent = capture.Commands;
        }

        sent.Count.ShouldBe(7, "the count, the page, the four option counts and the floor");
        string[] labels =
        [
            "the count", $"the page ({costliest.View.Label})", "the places", "the occupation groups",
            "the employment types", "the worktime extents", "the floor",
        ];
        foreach (var (label, statement) in labels.Zip(sent))
        {
            _output.WriteLine($"EXPLAIN (ANALYZE, BUFFERS), {label}, as sent:");
            foreach (var line in await LatencyMeasurementTools.ExplainAsync(db, statement, ct))
                _output.WriteLine(line);
        }

        var noAxis = timed.Select(t => t.View).Single(v => v.Label.StartsWith("no axis,", StringComparison.Ordinal));
        IReadOnlyList<CapturedCommand> pinned;
        using (var capture = new CommandCapture(db))
        {
            await handler.Handle(noAxis.Query, ct);
            pinned = capture.Commands;
        }

        pinned.Count.ShouldBe(7, "the count, the page, the four option counts and the floor");
        labels[1] = $"the page ({noAxis.Label})";
        foreach (var (label, statement) in labels.Zip(pinned))
        {
            var scans = await JobAdsScansAsync(db, statement, ct);
            scans.ShouldNotBeEmpty($"{label} reads no job_ads.");
            scans.Where(scan => scan != IndexName).ShouldBeEmpty(
                $"A scan of job_ads in {label} does not go through {IndexName}." + Environment.NewLine
                + string.Join(Environment.NewLine, scans));
        }
    }

    private async Task<(JuniorFieldResolver Catalog, TaxonomyReadModel Taxonomy, IReadOnlyCollection<string> Groups)> SeedAsync(
        AppDbContext db, CancellationToken ct)
    {
        var corpus = await JuniorLatencyCorpus.SeedJuniorListAsync(
            _fixture.Services, db, withOrganisationNumbers: true, JuniorCorpusShape.R2, ct);
        return (corpus.Catalog, corpus.Taxonomy, corpus.Groups);
    }

    // Every node of the plan that reads job_ads, named by the index it reads through, or by its node type when it reads none.
    private static async Task<List<string>> JobAdsScansAsync(AppDbContext db, CapturedCommand statement, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await using var explain = new NpgsqlCommand(
                "EXPLAIN (FORMAT JSON) " + statement.Sql, (NpgsqlConnection)db.Database.GetDbConnection());
            explain.Parameters.AddRange(statement.Parameters.Select(p => p.Clone()).ToArray());
            using var plan = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(ct))!);
            var scans = new List<string>();
            Walk(plan.RootElement[0].GetProperty("Plan"), scans);
            return scans;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static void Walk(JsonElement node, List<string> scans)
    {
        if (node.TryGetProperty("Relation Name", out var relation) && relation.GetString() == "job_ads")
            scans.Add(AccessPath(node));
        if (node.TryGetProperty("Plans", out var children))
            foreach (var child in children.EnumerateArray())
                Walk(child, scans);
    }

    private static string AccessPath(JsonElement node) => node.GetProperty("Node Type").GetString() switch
    {
        "Index Scan" or "Index Only Scan" => node.GetProperty("Index Name").GetString()!,
        "Bitmap Heap Scan" => string.Join(" + ", BitmapIndexes(node).Distinct()),
        var other => other!,
    };

    private static IEnumerable<string> BitmapIndexes(JsonElement node)
    {
        if (node.GetProperty("Node Type").GetString() == "Bitmap Index Scan")
            yield return node.GetProperty("Index Name").GetString()!;
        if (node.TryGetProperty("Plans", out var children))
            foreach (var child in children.EnumerateArray())
                foreach (var index in BitmapIndexes(child))
                    yield return index;
    }
}
