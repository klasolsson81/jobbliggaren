using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2565 — the number beside a filter choice on /jobb is the number of ads the list shows when that choice is picked, also
/// under the view choices ("Dölj ansökta", "Visa bara matchade", grades, related occupations). Held over HTTP against real
/// Postgres: every option of every dimension is compared with the list's own <c>totalCount</c>.
/// <para>
/// Each test has its own user, employer number and search word, so the ads of other tests in the shared database never
/// count. The employer is the isolation key because it is never a counted dimension.
/// </para>
/// </summary>
[Collection("Api")]
public class FacetCountsFollowTheViewTests(ApiFactory factory)
{
    // Real taxonomy ids. Both edges are in the committed snapshots the host seeds at start: VCpu is related to 13md
    // (occupation-substitutability.json), and the two replaced names end in the current ones (occupation-name-lineage.json).
    private const string ExactGroup = "13md_uyV_BNG";
    private const string RelatedGroup = "VCpu_5EN_bBt";
    private const string OtherGroup = "eQ4M_CNm_ozj";
    private const string OperationsTechnician = "tJQK_eGb_V9R";
    private const string ReplacedOperationsManager = "GRLx_b9q_zqN";
    private const string ItTechnician = "AF1L_wVt_xmK";
    private const string ReplacedItTechnician = "tdCZ_6Pn_VzT";
    private const string NetworkTechnician = "Nkbd_wa9_TZF";
    private const string OtherName = "RJCC_bMr_vpU";
    private const string Stockholm = "AvNB_uwa_6n6";
    private const string StockholmRegion = "CifL_Rzy_Mku";
    private const string Malmo = "oYPt_yRA_Smm";
    private const string SkaneRegion = "CaRE_1nn_cSU";
    private const string Permanent = "kpPX_CNN_gDU";
    private const string Substitute = "gro4_cWF_6D7";
    private const string FullTime = "6YE1_gAC_R2G";
    private const string PartTime = "947z_JGS_Uk2";

    // Every value an ad is seeded with, and one no ad has.
    private static readonly Dictionary<FacetDimension, string[]> Options = new()
    {
        [FacetDimension.OccupationGroup] = [ExactGroup, RelatedGroup, OtherGroup, "MYAz_x9m_2LJ"],
        [FacetDimension.OccupationName] = [OperationsTechnician, ItTechnician, NetworkTechnician, OtherName, "Lxas_8K9_W1o"],
        [FacetDimension.Municipality] = [Stockholm, Malmo, "1gEC_kvM_TXK"],
        [FacetDimension.Region] = [StockholmRegion, SkaneRegion, "DQZd_uYs_oKb"],
        [FacetDimension.EmploymentType] = [Permanent, Substitute, "sTu5_NBQ_udq"],
        [FacetDimension.WorktimeExtent] = [FullTime, PartTime, "unse_edW_xt1"],
    };

    // The filters a dimension's own counts leave out: Ort and Yrke are each one dimension in several granularities.
    private static readonly Dictionary<FacetDimension, string[]> OwnFilters = new()
    {
        [FacetDimension.OccupationGroup] = ["occupationGroup", "occupationName"],
        [FacetDimension.OccupationName] = ["occupationGroup", "occupationName"],
        [FacetDimension.Municipality] = ["municipality", "region", "remote"],
        [FacetDimension.Region] = ["municipality", "region", "remote"],
        [FacetDimension.EmploymentType] = ["employmentType"],
        [FacetDimension.WorktimeExtent] = ["worktimeExtent"],
    };

    private readonly ApiFactory _factory = factory;

    private sealed record SeededAd(
        string Group,
        string Name,
        string? Municipality,
        string? Region,
        string EmploymentType,
        string WorktimeExtent,
        bool HasWord,
        bool Saved = false,
        bool Applied = false,
        bool Remote = false);

    // For a user who stated ExactGroup, the municipality Stockholm and Permanent.
    private static readonly SeededAd[] Ads =
    [
        // Strong: the occupation, the place and the form of employment all match.
        new(ExactGroup, OperationsTechnician, Stockholm, StockholmRegion, Permanent, FullTime, HasWord: true),
        new(ExactGroup, ReplacedOperationsManager, Stockholm, StockholmRegion, Permanent, PartTime, HasWord: true, Applied: true),
        new(ExactGroup, OperationsTechnician, null, null, Permanent, FullTime, HasWord: false, Remote: true),
        // Good: only the county is given, and it contains Stockholm, so the place is neither met nor contradicted.
        new(ExactGroup, ItTechnician, null, StockholmRegion, Permanent, FullTime, HasWord: true),
        new(ExactGroup, ReplacedItTechnician, null, StockholmRegion, Permanent, PartTime, HasWord: false, Saved: true, Applied: true),
        // Basic: the place, or the form of employment, contradicts.
        new(ExactGroup, OperationsTechnician, Malmo, SkaneRegion, Permanent, FullTime, HasWord: true, Saved: true),
        new(ExactGroup, ItTechnician, Stockholm, StockholmRegion, Substitute, PartTime, HasWord: false),
        // Related, and only when related occupations are asked for.
        new(RelatedGroup, NetworkTechnician, Stockholm, StockholmRegion, Permanent, FullTime, HasWord: true),
        new(RelatedGroup, NetworkTechnician, Malmo, SkaneRegion, Substitute, PartTime, HasWord: false, Applied: true),
        // No grade.
        new(OtherGroup, OtherName, Stockholm, StockholmRegion, Permanent, FullTime, HasWord: true),
        new(OtherGroup, OtherName, Malmo, SkaneRegion, Substitute, PartTime, HasWord: true, Saved: true),
        new(OtherGroup, OtherName, Stockholm, StockholmRegion, Substitute, PartTime, HasWord: false, Applied: true),
    ];

    /// <summary>The view choices, and how many of <see cref="Ads"/> each leaves in the list.</summary>
    public static TheoryData<string, int> Views => new()
    {
        { "hideApplied=true", 8 },
        { "appliedOnly=true", 4 },
        { "savedOnly=true", 3 },
        { "savedOnly=true&hideApplied=true", 2 },
        { "savedOnly=true&appliedOnly=true", 6 },
        { "onlyMatched=true", 7 },
        { "onlyMatched=true&includeRelated=true", 9 },
        { "matchGrades=Strong", 3 },
        { "matchGrades=Good&matchGrades=Strong", 5 },
        { "matchGrades=Basic&onlyMatched=true", 2 },
        { "matchGrades=Related&includeRelated=true", 2 },
        { "hideApplied=true&matchGrades=Good&matchGrades=Strong", 3 },
        { "hideApplied=true&onlyMatched=true&includeRelated=true", 6 },
    };

    [Theory]
    [MemberData(nameof(Views))]
    public async Task EveryCount_IsTheListsTotalWithThatOptionPicked(string view, int adsInTheList)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(ct);
        await StateOccupationAsync(client, ct);
        var run = NewRun();
        await SeedAsync(client, run, ct);
        var employer = $"employer={run.Employer}";

        (await ListTotalAsync(client, $"{employer}&{view}", ct)).ShouldBe(adsInTheList);

        string[] searches =
        [
            employer,
            $"q={run.Word}",
            $"{employer}&municipality={Stockholm}&region={SkaneRegion}&occupationGroup={ExactGroup}"
                + $"&occupationName={NetworkTechnician}&employmentType={Permanent}&worktimeExtent={FullTime}&remote=true",
        ];
        foreach (var dimension in Options.Keys)
        {
            var inView = await AssertCountsMatchTheListAsync(client, dimension, searches[0], view, ct);
            foreach (var search in searches[1..])
                await AssertCountsMatchTheListAsync(client, dimension, search, view, ct);

            // The view removed ads in this dimension; otherwise the comparison above would hold without it.
            var withoutView = await CountsAsync(client, dimension, employer, ct);
            inView.Values.Sum().ShouldBeGreaterThan(0);
            inView.Values.Sum().ShouldBeLessThan(withoutView.Values.Sum(), $"{dimension} under {view}");
        }
    }

    // Permanent and the occupation are stated as in the other tests. With the whole county, every permanent ad in it is Strong,
    // and so is the remote one. With only Distans no place is met or contradicted, so every permanent ad is Good.
    [Theory]
    [InlineData(StockholmRegion, false, "matchGrades=Strong", 5)]
    [InlineData(null, true, "matchGrades=Good", 6)]
    public async Task WithACountyOrOnlyDistansStated_TheCountsAreGradedAsTheList(
        string? county, bool distans, string view, int adsInTheList)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(ct);
        await StateOccupationAsync(client, new(county is null ? [] : [county], [], PreferredRemote: distans), ct);
        var run = NewRun();
        await SeedAsync(client, run, ct);
        var employer = $"employer={run.Employer}";

        (await ListTotalAsync(client, $"{employer}&{view}", ct)).ShouldBe(adsInTheList);
        foreach (var dimension in Options.Keys)
            await AssertCountsMatchTheListAsync(client, dimension, employer, view, ct);
    }

    [Fact]
    public async Task ASortByMatch_NarrowsNothing_SoTheCountsWithoutAViewStillMatchTheList()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(ct);
        await StateOccupationAsync(client, ct);
        var run = NewRun();
        await SeedAsync(client, run, ct);
        var employer = $"employer={run.Employer}";

        var counts = await CountsAsync(client, FacetDimension.OccupationGroup, employer, ct);

        foreach (var option in Options[FacetDimension.OccupationGroup])
        {
            (await ListTotalAsync(client, $"{employer}&occupationGroup={option}&sortBy=MatchDesc", ct))
                .ShouldBe(counts.GetValueOrDefault(option), option);
        }
    }

    [Fact]
    public async Task AnotherUsersApplicationsAndSavedAds_NeverChangeMyCounts()
    {
        var ct = TestContext.Current.CancellationToken;
        using var me = await SignInAsync(ct);
        using var other = await SignInAsync(ct);
        var run = NewRun();
        var ids = await SeedAsync(me, run, ct);
        var hidden = $"employer={run.Employer}&hideApplied=true";
        var saved = $"employer={run.Employer}&savedOnly=true";
        var hiddenBefore = await CountsAsync(me, FacetDimension.Municipality, hidden, ct);
        var savedBefore = await CountsAsync(me, FacetDimension.Municipality, saved, ct);

        foreach (var id in ids)
        {
            await ApplyAsync(other, id, ct);
            await SaveAsync(other, id, ct);
        }

        (await CountsAsync(me, FacetDimension.Municipality, hidden, ct)).ShouldBe(hiddenBefore, ignoreOrder: true);
        (await CountsAsync(me, FacetDimension.Municipality, saved, ct)).ShouldBe(savedBefore, ignoreOrder: true);
        hiddenBefore.ShouldNotBeEmpty();
        savedBefore.ShouldNotBeEmpty();
        // The same request answers each user with their own ads: the other one has applied to them all.
        (await CountsAsync(other, FacetDimension.Municipality, hidden, ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("matchGrades=Strong")]
    [InlineData("onlyMatched=true&includeRelated=true")]
    public async Task WithoutAStatedOccupation_TheMatchChoicesAreInert_InTheCountsAsInTheList(string view)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(ct);
        var run = NewRun();
        await SeedAsync(client, run, ct);
        var employer = $"employer={run.Employer}";
        // A status choice still narrows, on its own.
        var withStatus = $"{view}&hideApplied=true";
        (await ListTotalAsync(client, $"{employer}&{withStatus}", ct)).ShouldBe(8);

        foreach (var dimension in Options.Keys)
        {
            (await CountsAsync(client, dimension, $"{employer}&{view}", ct))
                .ShouldBe(await CountsAsync(client, dimension, employer, ct), ignoreOrder: true);
            await AssertCountsMatchTheListAsync(client, dimension, employer, view, ct);
            await AssertCountsMatchTheListAsync(client, dimension, employer, withStatus, ct);
        }
    }

    [Theory]
    [InlineData("matchGrades=Top")]
    [InlineData("matchGrades=NotAGrade")]
    [InlineData("matchGrades=Basic&matchGrades=Related&matchGrades=Good&matchGrades=Strong&matchGrades=Good")]
    [InlineData("appliedOnly=true&hideApplied=true")]
    public async Task AViewTheListRefuses_IsRefusedByTheCountsToo(string view)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(ct);

        var counts = await client.GetAsync($"/api/v1/job-ads/facet-counts?dimension=Municipality&{view}", ct);
        var list = await client.GetAsync($"/api/v1/job-ads?{view}", ct);

        counts.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        list.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<Dictionary<string, int>> AssertCountsMatchTheListAsync(
        HttpClient client, FacetDimension dimension, string search, string view, CancellationToken ct)
    {
        var counts = await CountsAsync(client, dimension, $"{search}&{view}", ct);
        counts.Keys.ShouldBeSubsetOf(Options[dimension], "an option this test does not compare");

        var others = string.Join('&', search.Split('&').Where(part => !OwnFilters[dimension].Contains(part.Split('=')[0])));
        var parameter = char.ToLowerInvariant(dimension.ToString()[0]) + dimension.ToString()[1..];
        foreach (var option in Options[dimension])
        {
            var total = await ListTotalAsync(client, $"{others}&{parameter}={option}&{view}", ct);
            counts.GetValueOrDefault(option).ShouldBe(total, $"{dimension} {option} under {search} with {view}");
        }

        return counts;
    }

    private static async Task<Dictionary<string, int>> CountsAsync(
        HttpClient client, FacetDimension dimension, string query, CancellationToken ct)
    {
        var response = await client.GetAsync($"/api/v1/job-ads/facet-counts?dimension={dimension}&{query}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, query);
        return (await response.Content.ReadFromJsonAsync<Dictionary<string, int>>(ct))!;
    }

    private static async Task<int> ListTotalAsync(HttpClient client, string query, CancellationToken ct)
    {
        var response = await client.GetAsync($"/api/v1/job-ads?pageSize=1&{query}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, query);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("totalCount").GetInt32();
    }

    private async Task<HttpClient> SignInAsync(CancellationToken ct)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", await AuthTestHelpers.RegisterAndGetSessionIdAsync(_factory, ct: ct));
        return client;
    }

    private static Task StateOccupationAsync(HttpClient client, CancellationToken ct) =>
        StateOccupationAsync(client, new([], [Stockholm], PreferredRemote: false), ct);

    private static async Task StateOccupationAsync(HttpClient client, LocationsPartInput locations, CancellationToken ct)
    {
        var response = await client.PatchAsJsonAsync(
            "/api/v1/me/match-preferences",
            new UpdateMatchPreferencesCommand(
                Occupations: new([ExactGroup]),
                Locations: locations,
                EmploymentTypes: new([Permanent])),
            ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static async Task ApplyAsync(HttpClient client, Guid jobAdId, CancellationToken ct) =>
        (await client.PostAsync($"/api/v1/applications/from-job-ad/{jobAdId}", null, ct)).EnsureSuccessStatusCode();

    private static async Task SaveAsync(HttpClient client, Guid jobAdId, CancellationToken ct) =>
        (await client.PostAsync($"/api/v1/me/saved-job-ads/{jobAdId}", null, ct)).EnsureSuccessStatusCode();

    private sealed record Run(string Employer, string Word);

    // A third digit of 2 or more keeps the number a company's, never one that reads as a personnummer. The word is letters
    // only, so the search parser and the Swedish stemmer both keep it whole.
    private static Run NewRun() => new(
        "55" + Random.Shared.Next(20_000_000, 99_999_999),
        "xq" + string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)('b' + Convert.ToInt32(c.ToString(), 16)))));

    private async Task<IReadOnlyList<Guid>> SeedAsync(HttpClient client, Run run, CancellationToken ct)
    {
        var ids = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
            foreach (var ad in Ads)
            {
                var externalId = $"ext-{Guid.NewGuid():N}";
                var rawPayload = JsonSerializer.Serialize(new
                {
                    id = externalId,
                    employer = new { name = "Test Company AB", organization_number = run.Employer },
                    occupation = new { concept_id = ad.Name },
                    occupation_group = new { concept_id = ad.Group },
                    workplace_address = new { municipality_concept_id = ad.Municipality, region_concept_id = ad.Region },
                    employment_type = new { concept_id = ad.EmploymentType },
                    working_hours_type = new { concept_id = ad.WorktimeExtent },
                });
                var jobAd = JobAd.Import(
                    title: ad.HasWord ? $"Annons {run.Word}" : "Annons",
                    company: Company.Create("Test Company AB").Value,
                    description: "beskrivning",
                    url: $"https://example.com/jobs/{externalId}",
                    external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
                    rawPayload: rawPayload,
                    facets: TestFacets.FromPayload(rawPayload, ad.Remote ? true : null),
                    publishedAt: clock.UtcNow.AddDays(-1),
                    expiresAt: clock.UtcNow.AddDays(30),
                    clock: clock, declaredContacts: [], applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
                db.JobAds.Add(jobAd);
                ids.Add(jobAd.Id.Value);
            }

            await db.SaveChangesAsync(ct);
        }

        foreach (var (ad, id) in Ads.Zip(ids))
        {
            if (ad.Applied)
                await ApplyAsync(client, id, ct);
            if (ad.Saved)
                await SaveAsync(client, id, ct);
        }

        return ids;
    }
}
