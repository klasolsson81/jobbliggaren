using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Application.JobAds.Publication;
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
/// The open gate is /jobb's (#2279): Active, and the last application day not passed.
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

    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private readonly ApiFactory _factory = factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_NoAxis_ComposesTheGateAlone()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var actual = await OpenAsync(scope, Criteria());

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_AKommunAlone_ComposesOneInOnTheKommunColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];

        var actual = await OpenAsync(scope, Criteria(municipality: municipalityValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => municipalityValues.Contains(j.MunicipalityConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_ALanAlone_ComposesOneInOnTheLanColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await OpenAsync(scope, Criteria(region: regionValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_AKommunAndALan_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await OpenAsync(scope, Criteria(municipality: municipalityValues, region: regionValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => municipalityValues.Contains(j.MunicipalityConceptId) || regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_DistansAlone_ComposesTheRemoteColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var actual = await OpenAsync(scope, Criteria(remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => j.Remote)
            .ToQueryString());
    }

    [Fact]
    public async Task Open_DistansAndAKommun_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];

        var actual = await OpenAsync(scope, Criteria(municipality: municipalityValues, remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => j.Remote || municipalityValues.Contains(j.MunicipalityConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_DistansAndALan_ComposeTheirUnion()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> regionValues = [StockholmsLan];

        var actual = await OpenAsync(scope, Criteria(region: regionValues, remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
            .Where(j => j.Remote || regionValues.Contains(j.RegionConceptId))
            .ToQueryString());
    }

    [Fact]
    public async Task Open_EveryAxisAndTheJuniorMembership_ComposeInTheirOrder()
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

        var actual = await OpenAsync(scope, Criteria(
            occupationGroup: groupValues,
            municipality: municipalityValues,
            region: regionValues,
            employmentType: employmentTypeValues,
            worktimeExtent: worktimeExtentValues,
            employer: employerValues,
            remote: true,
            juniorIt: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(Open(Now))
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

    // ---- The listed gate, over the shape the public list sends: the six axes, one value each, and the junior membership.

    [Fact]
    public async Task Listed_NoAxis_ComposesTheGateAndTheMembership()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria());

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_AKommun_ComposesOneInOnTheKommunColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> municipalityValues = [Stockholm];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(municipality: municipalityValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => municipalityValues.Contains(j.MunicipalityConceptId))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_ALan_ComposesOneInOnTheLanColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> regionValues = [StockholmsLan];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(region: regionValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => regionValues.Contains(j.RegionConceptId))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_Distans_ComposesTheRemoteColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => j.Remote)
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_AYrkesgrupp_ComposesOneInOnTheGroupColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> groupValues = [DataIt];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(occupationGroup: groupValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => groupValues.Contains(j.OccupationGroupConceptId))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_AnAnstallningsform_ComposesOneInOnItsColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> employmentTypeValues = [Employment];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(employmentType: employmentTypeValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => employmentTypeValues.Contains(j.EmploymentTypeConceptId))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_AnOmfattning_ComposesOneInOnItsColumn()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> worktimeExtentValues = [Worktime];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(worktimeExtent: worktimeExtentValues));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => worktimeExtentValues.Contains(j.WorktimeExtentConceptId))
            .Where(junior)
            .ToQueryString());
    }

    [Fact]
    public async Task Listed_EverySixAxes_ComposeInTheirOrder()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        IReadOnlyList<string> groupValues = [DataIt];
        IReadOnlyList<string> municipalityValues = [Stockholm];
        IReadOnlyList<string> regionValues = [StockholmsLan];
        IReadOnlyList<string> employmentTypeValues = [Employment];
        IReadOnlyList<string> worktimeExtentValues = [Worktime];
        var junior = await MembershipAsync(scope, db);

        var actual = await ListedAsync(scope, PublicCriteria(
            occupationGroup: groupValues,
            municipality: municipalityValues,
            region: regionValues,
            employmentType: employmentTypeValues,
            worktimeExtent: worktimeExtentValues,
            remote: true));

        actual.ShouldBe(db.JobAds.AsNoTracking()
            .Where(JobAdPublication.IsListed(Now))
            .Where(j => groupValues.Contains(j.OccupationGroupConceptId))
            .Where(j => j.Remote
                || municipalityValues.Contains(j.MunicipalityConceptId)
                || regionValues.Contains(j.RegionConceptId))
            .Where(j => employmentTypeValues.Contains(j.EmploymentTypeConceptId))
            .Where(j => worktimeExtentValues.Contains(j.WorktimeExtentConceptId))
            .Where(junior)
            .ToQueryString());
    }

    private static async Task<string> ListedAsync(IServiceScope scope, JobAdFilterCriteria criteria)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resolver = SearchTextResolvers.For(scope, Substitute.For<IOccupationSynonymExpander>());
        var resolved = await resolver.ResolveAsync(criteria, Ct);
        return JobAdSearchComposition.ApplyListedFilter(db.JobAds.AsNoTracking(), resolved, Now).ToQueryString();
    }

    // Built by the public list's one mapper, one value per axis.
    private static JobAdFilterCriteria PublicCriteria(
        IReadOnlyList<string>? occupationGroup = null,
        IReadOnlyList<string>? municipality = null,
        IReadOnlyList<string>? region = null,
        IReadOnlyList<string>? employmentType = null,
        IReadOnlyList<string>? worktimeExtent = null,
        bool remote = false) =>
        new PublicJobAdFilter(
            Municipality: municipality?.Single(),
            Region: region?.Single(),
            Remote: remote,
            OccupationGroup: occupationGroup?.Single(),
            EmploymentType: employmentType?.Single(),
            WorktimeExtent: worktimeExtent?.Single()).ToJuniorItCriteria();

    // Written out, not read from JobAdOpenness, so the comparison is against the predicate and not against itself.
    private static System.Linq.Expressions.Expression<Func<JobAd, bool>> Open(DateTimeOffset now) =>
        j => j.Status == JobAdStatus.Active && (j.ExpiresAt == null || j.ExpiresAt >= now);

    private static async Task<string> OpenAsync(IServiceScope scope, JobAdFilterCriteria criteria)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var resolver = SearchTextResolvers.For(
            scope, Substitute.For<IOccupationSynonymExpander>(), new MutableFakeDateTimeProvider { UtcNow = Now });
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
