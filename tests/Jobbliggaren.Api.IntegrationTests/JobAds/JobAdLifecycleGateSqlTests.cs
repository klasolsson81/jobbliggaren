using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2297 — the shared filter's SQL under its lifecycle gate. Each expectation is the query written out by hand, with the
/// composition's own local names, so the comparison is byte for byte and never checks the composition against itself.
/// The Active gate's cases were pinned on the composition as it stood before the gate became a parameter, so they
/// prove that /jobb's statements did not move.
/// </summary>
/// <remarks>
/// The text arms are pinned elsewhere, by shape: <c>ListJobAdsExcludedTermsTests</c> holds the one status predicate and
/// the minus-word's <c>NOT EXISTS</c> over the unfiltered root, and <c>JobAdYrkePredicateSqlTests</c> holds the Yrke step.
/// </remarks>
[Collection("Api")]
public class JobAdLifecycleGateSqlTests(ApiFactory factory)
{
    private const string Stockholm = "AvNB_uwa_6n6";
    private const string StockholmsLan = "CifL_Rzy_Mku";
    private const string DataIt = "DJh5_yyF_hEM";
    private const string Employment = "PFZr_Syz_cUq";
    private const string Worktime = "6YE1_gAC_R2G";
    private const string OrganizationNumber = "5560000000";

    private readonly ApiFactory _factory = factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Active_NoAxis_ComposesTheGateAlone()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var actual = await ActiveAsync(scope, Criteria());

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .ToQueryString());
    }

    [Fact]
    public async Task Active_AKommunAlone_ComposesOneInOnTheKommunColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];

        var actual = await ActiveAsync(scope, Criteria(municipality: municipalityValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => municipalityValues.Contains(j.MunicipalityConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Active_ALanAlone_ComposesOneInOnTheLanColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await ActiveAsync(scope, Criteria(region: regionValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Active_AKommunAndALan_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await ActiveAsync(scope, Criteria(municipality: municipalityValues, region: regionValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => municipalityValues.Contains(j.MunicipalityConceptId) || regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Active_DistansAlone_ComposesTheRemoteColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var actual = await ActiveAsync(scope, Criteria(remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => j.Remote)
            .ToQueryString());
    }

    [Fact]
    public async Task Active_DistansAndAKommun_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];

        var actual = await ActiveAsync(scope, Criteria(municipality: municipalityValues, remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => j.Remote || municipalityValues.Contains(j.MunicipalityConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Active_DistansAndALan_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await ActiveAsync(scope, Criteria(region: regionValues, remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => j.Remote || regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Active_EveryAxisAndTheJuniorMembership_ComposeInTheirOrder()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> groupValues = [DataIt];
        IReadOnlyList<string> municipalityValues = [Stockholm];
        IReadOnlyList<string> regionValues = [StockholmsLan];
        IReadOnlyList<string> employmentTypeValues = [Employment];
        IReadOnlyList<string> worktimeExtentValues = [Worktime];
        IReadOnlyList<string> employerValues = [OrganizationNumber];
        var junior = await MembershipAsync(scope, db);

        var actual = await ActiveAsync(scope, Criteria(
            occupationGroup: groupValues,
            municipality: municipalityValues,
            region: regionValues,
            employmentType: employmentTypeValues,
            worktimeExtent: worktimeExtentValues,
            employer: employerValues,
            remote: true,
            juniorIt: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(j => j.Status == JobAdStatus.Active)
            .Where(j => groupValues.Contains(j.OccupationGroupConceptId))
            .Where(j => j.Remote
                || municipalityValues.Contains(j.MunicipalityConceptId)
                || regionValues.Contains(j.RegionConceptId))
            .Where(j => employmentTypeValues.Contains(j.EmploymentTypeConceptId))
            .Where(j => worktimeExtentValues.Contains(j.WorktimeExtentConceptId))
            .Where(j => employerValues.Contains(j.OrganizationNumber))
            .Where(junior)
            .ToQueryString());
    }

    private static async Task<string> ActiveAsync(IServiceScope scope, JobAdFilterCriteria criteria)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resolver = SearchTextResolvers.For(scope, Substitute.For<IOccupationSynonymExpander>());
        var resolved = await resolver.ResolveAsync(criteria, Ct);
        return JobAdSearchComposition.ApplyFilter(db.JobAds.AsNoTracking(), resolved).ToQueryString();
    }

    // The membership the resolver composes, built the same way: the enabled fields' groups over the stored assessments.
    private static async Task<System.Linq.Expressions.Expression<Func<JobAd, bool>>> MembershipAsync(
        IServiceScope scope, AppDbContext db)
    {
        var catalog = scope.ServiceProvider.GetRequiredService<IJuniorFieldCatalog>();
        return JuniorMembership.Of(db.JuniorAssessments, JuniorMembership.GroupsOf(await catalog.ResolveEnabledAsync(Ct)));
    }

    private static JobAdFilterCriteria Criteria(
        IReadOnlyList<string>? occupationGroup = null,
        IReadOnlyList<string>? municipality = null,
        IReadOnlyList<string>? region = null,
        IReadOnlyList<string>? employmentType = null,
        IReadOnlyList<string>? worktimeExtent = null,
        IReadOnlyList<string>? employer = null,
        bool remote = false,
        bool juniorIt = false) => new(
        OccupationGroup: occupationGroup ?? [],
        OccupationName: [],
        Municipality: municipality ?? [],
        Region: region ?? [],
        EmploymentType: employmentType ?? [],
        WorktimeExtent: worktimeExtent ?? [],
        Employer: employer ?? [],
        Remote: remote,
        JuniorIt: juniorIt,
        Q: null);
}
