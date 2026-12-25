using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.Companies.Abstractions;
using Jobbliggaren.Application.Companies.Queries.LookupCompany;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Abstractions;
using Jobbliggaren.Application.CompanyWatches.Queries.ListCompanyWatches;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2279 (ADR 0032) — from midnight after its last application day an ad is gone from /jobb and from every number
/// shown beside it, though it stays Active until <c>ExpireJobAdsJob</c> archives it in the morning. The clock is held
/// at the day's last second, the shape JobTech sends (23:59:59 Swedish time), and one second later.
/// </summary>
[Collection("Api")]
public sealed class JobAdLastApplicationDayTests(ApiFactory factory)
{
    private static readonly DateTimeOffset LastSecond = new(2026, 11, 6, 22, 59, 59, TimeSpan.Zero);

    private readonly MutableFakeDateTimeProvider _clock = new() { UtcNow = LastSecond };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EverySearchRead_ShowsTheAdOnItsLastDay_AndDropsItAtMidnight()
    {
        var group = $"grp_{Guid.NewGuid():N}"[..20];
        var lastDay = await ImportAsync(group, LastSecond);
        var later = await ImportAsync(group, LastSecond.AddDays(1));
        var noLastDay = await ImportAsync(group, null);
        var seeker = new JobSeekerId(Guid.NewGuid());

        (await ReadAsync(group, seeker)).ShouldAllBe(ids => ids.SetEquals(new[] { lastDay, later, noLastDay }));
        (await CountsAsync(group)).ShouldAllBe(count => count == 3);

        _clock.UtcNow = LastSecond.AddSeconds(1);

        (await ReadAsync(group, seeker)).ShouldAllBe(ids => ids.SetEquals(new[] { later, noLastDay }));
        (await CountsAsync(group)).ShouldAllBe(count => count == 2);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.JobAds.AsNoTracking().SingleAsync(j => j.Id == new JobAdId(lastDay), Ct)).Status
            .ShouldBe(JobAdStatus.Active, "the ad is hidden, not archived or deleted");
    }

    // JobAdPublication's source condition is not this gate's: POST /api/v1/job-ads creates an ad with no import.
    [Fact]
    public async Task AnAdThatWasNeverImported_IsStillListed()
    {
        var token = $"tok{Guid.NewGuid():N}"[..16];
        Guid id;
        using (var seed = factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            var ad = JobAd.Create($"{token} Kock", Company.Create("Exempel AB").Value, "Annonstext.",
                $"https://example.com/{token}", JobSource.Manual, LastSecond.AddDays(-5), LastSecond, _clock).Value;
            db.JobAds.Add(ad);
            await db.SaveChangesAsync(Ct);
            id = ad.Id.Value;
        }

        using var scope = factory.Services.CreateScope();
        var page = await Search(scope).SearchAsync(Page(Filter(q: token)), Ct);

        page.Items.Select(i => i.Id).ShouldBe([id]);
    }

    [Fact]
    public async Task TheNumbersBesideTheList_EqualTheListTheyLeadTo()
    {
        var group = $"grp_{Guid.NewGuid():N}"[..20];
        var orgNr = $"556{Random.Shared.Next(1_000_000, 9_999_999)}";
        var company = $"Sista{Guid.NewGuid():N}"[..17];
        await ImportAsync(group, LastSecond, orgNr, company);
        await ImportAsync(group, LastSecond.AddDays(1), orgNr, company);

        (await NumbersAsync(group, orgNr, company)).ShouldBe(new Numbers(2, 2, 2, 2, 2, 2, 2));

        _clock.UtcNow = LastSecond.AddSeconds(1);

        (await NumbersAsync(group, orgNr, company)).ShouldBe(new Numbers(1, 1, 1, 1, 1, 1, 1));
    }

    private sealed record Numbers(
        int List, int Suggested, int WatchActive, int? WatchMatching, int LookupActive, int? LookupMatching, int MatchingList);

    private async Task<Numbers> NumbersAsync(string group, string orgNr, string company)
    {
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var perUser = PerUser(scope);
        var userId = Guid.NewGuid();
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(userId);
        var profiles = Substitute.For<IMatchProfileBuilder>();
        profiles.BuildFullForSortAsync(Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(Profile(group));
        var registry = Substitute.For<ICompanyRegistry>();
        registry.LookupAsync(Arg.Any<OrganizationNumber>(), Arg.Any<CancellationToken>())
            .Returns(CompanyRegistryLookup.Found(new CompanyRegistryEntry(orgNr, company)));
        db.CompanyWatches.Add(CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, _clock).Value);
        await db.SaveChangesAsync(Ct);

        var list = await Search(scope).SearchAsync(Page(Filter(employer: orgNr)), Ct);
        var matching = await perUser.CountPerUserAsync(
            Filter(employer: orgNr), Profile(group), MatchGradeBands.GoodOrBetter, Ct);
        var suggested = await new EmployerDisambiguationQuery(db, _clock).SuggestActiveEmployersAsync(company, 10, Ct);
        var watch = (await new ListCompanyWatchesQueryHandler(
                db, user, profiles, perUser, sp.GetRequiredService<IProtectedIdentityTokenizer>(),
                sp.GetRequiredService<IBrandGroupProvider>(), sp.GetRequiredService<ICompanyRegisterNameReader>(), _clock)
            .Handle(new ListCompanyWatchesQuery(), Ct)).ShouldHaveSingleItem();
        var lookup = (await new LookupCompanyQueryHandler(db, user, registry, profiles, perUser, _clock)
            .Handle(new LookupCompanyQuery(orgNr), Ct)).Value;

        return new Numbers(
            list.TotalCount, suggested.ShouldHaveSingleItem().AdCount, watch.ActiveAdCount, watch.MatchingAdCount,
            lookup.ActiveAdCount, lookup.MatchingAdCount, matching);
    }

    // The list for a visitor's filter, under a match sort, and under the saved/applied filter.
    private async Task<IReadOnlyList<HashSet<Guid>>> ReadAsync(string group, JobSeekerId seeker)
    {
        using var scope = factory.Services.CreateScope();
        var perUser = PerUser(scope);
        var pages = new[]
        {
            await Search(scope).SearchAsync(Page(Filter(group)), Ct),
            await Search(scope).SearchAsync(Page(Filter(group)) with { SortBy = JobAdSortBy.ExpiresAtAsc }, Ct),
            await perUser.SearchPerUserAsync(Filter(group), Profile(group), MatchGradeBands.GoodOrBetter,
                JobAdSortBy.PublishedAtDesc, orderByMatchRank: true, JobAdStatusFilter.None, seeker, page: 1, pageSize: 20, Ct),
            await perUser.SearchByStatusAsync(Filter(group), seeker,
                new JobAdStatusFilter(SavedOnly: false, AppliedOnly: false, HideApplied: true),
                JobAdSortBy.PublishedAtDesc, page: 1, pageSize: 20, Ct),
        };
        pages.ShouldAllBe(p => p.TotalCount == p.Items.Count);
        return [.. pages.Select(p => p.Items.Select(i => i.Id).ToHashSet())];
    }

    private async Task<IReadOnlyList<int>> CountsAsync(string group)
    {
        using var scope = factory.Services.CreateScope();
        var search = Search(scope);
        var facets = await search.FacetCountsAsync(Filter(group), FacetDimension.OccupationGroup, Ct);
        return
        [
            await search.CountAsync(Filter(group), Ct),
            await search.CountNewSinceAsync(Filter(group), DateTimeOffset.MinValue, Ct),
            facets[group],
            await PerUser(scope).CountPerUserAsync(Filter(group), Profile(group), MatchGradeBands.GoodOrBetter, Ct),
        ];
    }

    private JobAdSearchQuery Search(IServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<AppDbContext>(), Resolver(scope));

    private PerUserJobAdSearchQuery PerUser(IServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<AppDbContext>(), Resolver(scope), Search(scope), _clock);

    private JobAdSearchTextResolver Resolver(IServiceScope scope) =>
        SearchTextResolvers.For(scope, Substitute.For<IOccupationSynonymExpander>(), _clock);

    private static FullCandidateMatchProfile Profile(string group) =>
        new(
            new CandidateMatchProfile(
                SsykGroupConceptIds: [group],
                PreferredRegionConceptIds: [],
                PreferredEmploymentTypeConceptIds: [],
                PreferredMunicipalityConceptIds: []),
            CvSkillConceptIds: []);

    private static JobAdSearchCriteria Page(JobAdFilterCriteria filter) =>
        new(filter, JobAdSortBy.PublishedAtDesc, Page: 1, PageSize: 20);

    private static JobAdFilterCriteria Filter(string? group = null, string? employer = null, string? q = null) =>
        new(
            OccupationGroup: group is null ? [] : [group],
            OccupationName: [],
            Municipality: [],
            Region: [],
            EmploymentType: [],
            WorktimeExtent: [],
            Employer: employer is null ? [] : [employer],
            Remote: false,
            JuniorIt: false,
            Q: q);

    private async Task<Guid> ImportAsync(
        string group, DateTimeOffset? expiresAt, string? orgNr = null, string company = "Exempel AB")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var externalId = $"lastday-{Guid.NewGuid():N}";
        var ad = JobAd.Import(
            title: "Kock",
            company: Company.Create(company).Value,
            description: "Annonstext.",
            url: $"https://example.com/jobs/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: $"{{\"id\":\"{externalId}\"}}",
            facets: TestFacets.From(occupationGroup: group, organizationNumber: orgNr),
            declaredContacts: [],
            publishedAt: LastSecond.AddDays(-5),
            expiresAt: expiresAt,
            clock: _clock,
            applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
        db.JobAds.Add(ad);
        await db.SaveChangesAsync(Ct);
        return ad.Id.Value;
    }
}
