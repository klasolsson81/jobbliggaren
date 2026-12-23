using System.Diagnostics;
using System.Text;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.JobAds;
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

/// <summary>The junior list's collaborators over a seeded corpus, as the host registers them: one of each.</summary>
internal sealed record JuniorListCorpus(
    JuniorFieldResolver Catalog, TaxonomyReadModel Taxonomy, IReadOnlyCollection<string> Groups);

/// <summary>One view of the junior list, at the page a measurement times it on, with the view's total.</summary>
internal sealed record JuniorItView(string Label, GetPublicJuniorItJobAdsQuery Query, int Total);

/// <summary>
/// How many ads the corpus holds, and how it fills the three axes ADR 0188 R1's corpus leaves empty: distans, the
/// employment type and the worktime extent. Each axis is drawn by weight, an empty weight list leaving the column empty.
/// </summary>
internal sealed record JuniorCorpusShape(
    int TotalRows,
    (int Remote, int Of) RemoteShare,
    IReadOnlyList<(string? ConceptId, int Weight)> EmploymentTypes,
    IReadOnlyList<(string? ConceptId, int Weight)> WorktimeExtents)
{
    /// <summary>ADR 0188 R1's corpus, row for row: 40 000 ads, none remote, no employment type and no worktime extent.</summary>
    public static JuniorCorpusShape AdrR1 { get; } = new(40_000, (0, 1), [], []);

    /// <summary>
    /// #2297's r2 corpus. The box's counts-only reading of 2026-12-06, 20:17–20:36 UTC, held 13 781 ads of any status in
    /// the Data/IT field's groups; the corpus puts a third of its ads in the field and allows half as many again, so
    /// 13 781 × 1,5 × 3 rows. The three axes take the shares of the box's 2 553 listed ads in the field at that reading.
    /// </summary>
    public static JuniorCorpusShape R2 { get; } = new(
        TotalRows: 62_015,
        RemoteShare: (87, 2_553),
        EmploymentTypes:
        [
            ("PFZr_Syz_cUq", 1_811), ("kpPX_CNN_gDU", 500), ("sTu5_NBQ_udq", 190), ("1paU_aCR_nGn", 51), ("Jh8f_q9J_pbJ", 1),
        ],
        WorktimeExtents: [("6YE1_gAC_R2G", 2_451), ("947z_JGS_Uk2", 56), (null, 46)]);
}

/// <summary>
/// The corpus and the timing the junior list's latency measurements share (<see cref="JuniorItCountLatencyMeasurement"/>,
/// <see cref="JuniorItFloorLatencyMeasurement"/>, <see cref="JuniorItBurstMeasurement"/>): TRUNCATE-and-own, bulk-seed,
/// then VACUUM (ANALYZE) both tables, in <see cref="JuniorItFilterLatencyMeasurement"/>'s shape. Each ad also gets a kommun
/// and its län from the snapshot (none for one in twenty), and one in ten a deadline that has passed. The axes a
/// <see cref="JuniorCorpusShape"/> adds are drawn from a generator of their own, so every other column of every row is
/// the same whatever the shape.
/// </summary>
internal static class JuniorLatencyCorpus
{
    private const int Iterations = 30;

    /// <summary>
    /// The taxonomy snapshot, the Data/IT field's catalog and <see cref="SeedAsync"/> with the snapshot's own groups and
    /// places, for the measurements that time the public list's handler.
    /// </summary>
    public static async Task<JuniorListCorpus> SeedJuniorListAsync(
        IServiceProvider services, AppDbContext db, bool withOrganisationNumbers, JuniorCorpusShape shape, CancellationToken ct)
    {
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Test");
        await new TaxonomySnapshotSeeder(scopeFactory, environment, NullLogger<TaxonomySnapshotSeeder>.Instance)
            .StartAsync(ct);

        var taxonomy = new TaxonomyReadModel(scopeFactory);
        var catalog = new JuniorFieldResolver([JuniorRuleSetLoader.LoadDataIt()], taxonomy);
        var fields = await catalog.ResolveEnabledAsync(ct);
        var itGroups = JuniorMembership.GroupsOf(fields).Order(StringComparer.Ordinal).ToList();
        var tree = await taxonomy.GetTreeAsync(ct);
        var otherGroups = tree.OccupationFields
            .SelectMany(f => f.OccupationGroups).Select(g => g.ConceptId)
            .Where(g => !itGroups.Contains(g)).ToList();
        var places = tree.Regions
            .SelectMany(r => r.Municipalities.Select(m => (Region: r.ConceptId, Municipality: m.ConceptId)))
            .ToList();

        await SeedAsync(db, new JuniorFieldClassifier(fields), itGroups, otherGroups, places, withOrganisationNumbers, shape, ct);
        return new JuniorListCorpus(catalog, taxonomy, JuniorMembership.GroupsOf(fields));
    }

    /// <summary>
    /// The views the costliest path is the most expensive of (dotnet-architect on #2297's plan): no axis, every axis at
    /// its widest value, and each axis alone at its widest value, each in the deadline order at its deepest page. An
    /// axis's widest value is the default view's option with the most ads, the lower concept id on a tie.
    /// </summary>
    public static async Task<IReadOnlyList<JuniorItView>> CandidateViewsAsync(
        GetPublicJuniorItJobAdsQueryHandler handler, CancellationToken ct)
    {
        var options = (await handler.Handle(
                new GetPublicJuniorItJobAdsQuery(PublicJobAdFilter.None, JobAdSortBy.PublishedAtDesc, 1), ct))
            .ShouldBeOfType<PublicJuniorItJobAdsPage.Available>().Options;
        options.Remote.ShouldBeGreaterThan(0, "the corpus has remote juniors, or the distans view times nothing");
        var kommun = Widest(options.Municipalities);
        var lan = Widest(options.Regions);
        var group = Widest(options.OccupationGroups);
        var employment = Widest(options.EmploymentTypes);
        var worktime = Widest(options.WorktimeExtents);

        var none = PublicJobAdFilter.None;
        (string Label, PublicJobAdFilter Filter)[] filters =
        [
            ("no axis", none),
            ("every axis", new PublicJobAdFilter(kommun, lan, Remote: true, group, employment, worktime)),
            ("kommun", none with { Municipality = kommun }),
            ("län", none with { Region = lan }),
            ("distans", none with { Remote = true }),
            ("yrkesgrupp", none with { OccupationGroup = group }),
            ("anställningsform", none with { EmploymentType = employment }),
            ("omfattning", none with { WorktimeExtent = worktime }),
        ];

        var views = new List<JuniorItView>(filters.Length);
        foreach (var (label, filter) in filters)
        {
            var total = (await handler.Handle(new GetPublicJuniorItJobAdsQuery(filter, JobAdSortBy.ExpiresAtAsc, 1), ct))
                .ShouldBeOfType<PublicJuniorItJobAdsPage.Available>().Rows.TotalCount;
            total.ShouldBeGreaterThan(0, $"the view '{label}' finds ads, or it times six statements instead of seven");
            var deepest = Math.Clamp(
                (total + PublicJuniorItJobAdLimits.PageSize - 1) / PublicJuniorItJobAdLimits.PageSize,
                1,
                PublicJuniorItJobAdLimits.MaxPage);
            views.Add(new JuniorItView(
                $"{label}, deadline order, page {deepest}",
                new GetPublicJuniorItJobAdsQuery(filter, JobAdSortBy.ExpiresAtAsc, deepest),
                total));
        }

        return views;
    }

    /// <param name="withOrganisationNumbers">Gives each of the corpus's 997 employers one synthetic organisation number,
    /// with none on one ad in a hundred, as the importer leaves a blank number (ADR 0182 R5). The count's measurement
    /// reads no number, so it seeds none.</param>
    public static async Task<Dictionary<JuniorVerdict, int>> SeedAsync(
        AppDbContext db,
        JuniorFieldClassifier classifier,
        List<string> itGroups,
        List<string> otherGroups,
        List<(string Region, string Municipality)> places,
        bool withOrganisationNumbers,
        JuniorCorpusShape shape,
        CancellationToken ct)
    {
        db.Database.SetCommandTimeout(600);
        await db.Database.ExecuteSqlRawAsync("TRUNCATE job_ads CASCADE;", ct);

        var totalRows = shape.TotalRows;
        var random = new Random(2265);
        var axes = new Random(2297);
        var ids = new Guid[totalRows];
        var groups = new string[totalRows];
        var titles = new string[totalRows];
        var descriptions = new string[totalRows];
        var externalIds = new string[totalRows];
        var regions = new string?[totalRows];
        var municipalities = new string?[totalRows];
        var expired = new bool[totalRows];
        var remote = new bool[totalRows];
        var employmentTypes = new string?[totalRows];
        var worktimeExtents = new string?[totalRows];
        var assessed = new List<(Guid Id, JuniorClassification Classification)>();
        for (var i = 0; i < totalRows; i++)
        {
            remote[i] = axes.Next(shape.RemoteShare.Of) < shape.RemoteShare.Remote;
            employmentTypes[i] = Draw(axes, shape.EmploymentTypes);
            worktimeExtents[i] = Draw(axes, shape.WorktimeExtents);

            var inField = random.NextDouble() < 1.0 / 3;
            ids[i] = Guid.NewGuid();
            groups[i] = inField
                ? itGroups[random.Next(itGroups.Count)]
                : otherGroups[random.Next(otherGroups.Count)];
            var roll = random.NextDouble();
            var noun = i % 3 == 0 ? "utvecklare" : "medarbetare";
            titles[i] = roll < 0.2 ? $"Junior {noun} {i}"
                : roll < 0.25 ? $"Trainee {noun} {i}"
                : roll < 0.3 ? $"Student {noun} {i}"
                : $"System{noun} {i}";
            descriptions[i] = $"Beskrivning av tjänsten nummer {i}";
            externalIds[i] = $"lat-{i}";
            if (random.NextDouble() >= 0.05)
            {
                var place = places[random.Next(places.Count)];
                regions[i] = place.Region;
                municipalities[i] = place.Municipality;
            }
            expired[i] = random.NextDouble() < 0.1;
            if (classifier.Classify(groups[i], new JuniorClassificationInput(externalIds[i], titles[i], descriptions[i], null))
                is { } classification)
                assessed.Add((ids[i], classification));
        }

        var organisationNumber = withOrganisationNumbers
            ? "CASE WHEN u.i % 100 = 0 THEN NULL ELSE '556' || lpad((u.i % 997)::text, 7, '0') END"
            : "NULL";

        await using (var connection = new NpgsqlConnection(db.Database.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var insert = new NpgsqlCommand(
                "INSERT INTO job_ads "
                + "(id, title, description, url, published_at, created_at, expires_at, status, source, company_name, remote, "
                + "occupation_group_concept_id, region_concept_id, municipality_concept_id, external_source, external_id, "
                + "organization_number, employment_type_concept_id, worktime_extent_concept_id) "
                + "SELECT u.id, u.title, u.description, "
                + "'https://example.com/jobb/' || u.i, "
                + "now() - (((u.i * 7919) % " + totalRows + ") || ' minutes')::interval, now(), "
                + "CASE WHEN u.expired THEN now() - interval '1 day' ELSE NULL END, "
                + "CASE WHEN u.i % 5 = 0 THEN 'Archived' ELSE 'Active' END, 'Platsbanken', "
                + "'Arbetsgivare ' || (u.i % 997) || ' AB', u.remote, u.grp, u.region, u.municipality, 'Platsbanken', u.ext, "
                + organisationNumber + ", u.employment, u.worktime "
                + "FROM unnest(@rowIds, @groups, @titles, @descriptions, @ids, @regions, @municipalities, @expired, "
                + "@remote, @employmentTypes, @worktimeExtents) "
                + "WITH ORDINALITY AS u(id, grp, title, description, ext, region, municipality, expired, remote, employment, "
                + "worktime, i);",
                connection)
            {
                CommandTimeout = 600,
            };
            insert.Parameters.AddWithValue("rowIds", ids);
            insert.Parameters.AddWithValue("groups", groups);
            insert.Parameters.AddWithValue("titles", titles);
            insert.Parameters.AddWithValue("descriptions", descriptions);
            insert.Parameters.AddWithValue("ids", externalIds);
            insert.Parameters.AddWithValue("regions", regions);
            insert.Parameters.AddWithValue("municipalities", municipalities);
            insert.Parameters.AddWithValue("expired", expired);
            insert.Parameters.AddWithValue("remote", remote);
            insert.Parameters.AddWithValue("employmentTypes", employmentTypes);
            insert.Parameters.AddWithValue("worktimeExtents", worktimeExtents);
            await insert.ExecuteNonQueryAsync(ct);

            await using var assess = new NpgsqlCommand(
                "INSERT INTO job_ad_junior_assessments "
                + "(job_ad_id, verdict, rule_id, rule_set_version, classified_fingerprint, classified_at) "
                + "SELECT a.id, a.verdict, a.rule, a.version, NULL, now() "
                + "FROM unnest(@assessedIds, @verdicts, @rules, @versions) AS a(id, verdict, rule, version);",
                connection)
            {
                CommandTimeout = 600,
            };
            assess.Parameters.AddWithValue("assessedIds", assessed.Select(a => a.Id).ToArray());
            assess.Parameters.AddWithValue("verdicts", assessed.Select(a => a.Classification.Verdict.ToString()).ToArray());
            assess.Parameters.AddWithValue("rules", assessed.Select(a => a.Classification.RuleId).ToArray());
            assess.Parameters.AddWithValue("versions", assessed.Select(a => a.Classification.RuleSetVersion).ToArray());
            await assess.ExecuteNonQueryAsync(ct);
        }

        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) job_ads;", ct);
        await db.Database.ExecuteSqlRawAsync("VACUUM (ANALYZE) job_ad_junior_assessments;", ct);
        return assessed.GroupBy(a => a.Classification.Verdict).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>Three warm-up calls, then the median and the 95th percentile over thirty timed ones, in milliseconds.</summary>
    public static async Task<(double P50, double P95)> MeasureAsync(Func<Task> call, CancellationToken ct)
    {
        for (var i = 0; i < 3; i++)
            await call();

        var samples = new List<double>(Iterations);
        for (var i = 0; i < Iterations; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            await call();
            sw.Stop();
            samples.Add(sw.Elapsed.TotalMilliseconds);
        }

        samples.Sort();
        return (Percentile(samples, 0.50), Percentile(samples, 0.95));
    }

    /// <summary>The statement as EF sends it, under <c>EXPLAIN (ANALYZE, BUFFERS)</c>.</summary>
    public static async Task<string> ExplainAsync<T>(AppDbContext db, IQueryable<T> query, string label, CancellationToken ct)
    {
        await using var command = query.CreateDbCommand();
        command.CommandText = "EXPLAIN (ANALYZE, BUFFERS) " + command.CommandText;
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            var plan = new StringBuilder($"EXPLAIN (ANALYZE, BUFFERS), {label}:\n");
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                plan.AppendLine(reader.GetString(0));
            return plan.ToString();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>The 95th percentile of <paramref name="samples"/>, in the order <see cref="MeasureAsync"/> takes it.</summary>
    public static double P95(IEnumerable<double> samples) => Percentile([.. samples.Order()], 0.95);

    private static double Percentile(List<double> sorted, double p) =>
        sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];

    private static string Widest(IReadOnlyList<PublicJobAdOptionDto> options)
    {
        options.ShouldNotBeEmpty("an axis with no option has no widest value");
        return options.OrderByDescending(o => o.Count).ThenBy(o => o.ConceptId, StringComparer.Ordinal).First().ConceptId;
    }

    private static string? Draw(Random random, IReadOnlyList<(string? ConceptId, int Weight)> weights)
    {
        if (weights.Count == 0)
            return null;

        var roll = random.Next(weights.Sum(w => w.Weight));
        foreach (var (conceptId, weight) in weights)
        {
            if (roll < weight)
                return conceptId;
            roll -= weight;
        }

        throw new UnreachableException();
    }
}
