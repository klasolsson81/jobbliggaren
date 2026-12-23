using System.Reflection;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAdCatalogue;
using Jobbliggaren.Domain.JobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries;

/// <summary>
/// Pins what the public lists' row carries (ADR 0176 F5, ADR 0186; #2513) and what the catalogue can be asked. Every
/// public instance property of the row reaches an unauthenticated response that lists the whole corpus, so the set is
/// exhaustive rather than a list of banned names.
/// </summary>
public class PublicJobAdListRowDtoContractTests
{
    private static string[] PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name)];

    [Fact]
    public void PublicJobAdListRowDto_SurfacesExactlyTheseSevenProperties() =>
        PropertiesOf(typeof(PublicJobAdListRowDto)).ShouldBe(
            ["Id", "Title", "CompanyName", "MunicipalityName", "RegionName", "PublishedAt", "ExpiresAt"],
            ignoreOrder: true,
            "never the description or an excerpt, the link to Arbetsförmedlingen, a concept id, the org.nr or the raw "
            + "payload; any addition fires ADR 0166 D10 trigger 10 and is a decision for that ADR, not for this list.");

    [Fact]
    public void GetPublicJobAdCatalogueQuery_TakesTheFilterTheOrderAndThePage_AndIsAnsweredForAnyone()
    {
        PropertiesOf(typeof(GetPublicJobAdCatalogueQuery)).ShouldBe(["Filter", "SortBy", "Page"], ignoreOrder: true);
        typeof(GetPublicJobAdCatalogueQuery).IsAssignableTo(typeof(IAuthenticatedRequest)).ShouldBeFalse();
    }

    [Fact]
    public void Orders_AreNewestFirstAndSoonestLastDayFirst_AndNothingElse() =>
        PublicJobAdListOrders.All.ShouldBe([JobAdSortBy.PublishedAtDesc, JobAdSortBy.ExpiresAtAsc]);
}
