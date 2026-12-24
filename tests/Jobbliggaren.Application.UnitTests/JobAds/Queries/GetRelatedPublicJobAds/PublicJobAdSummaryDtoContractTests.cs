using System.Reflection;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetRelatedPublicJobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetRelatedPublicJobAds;

/// <summary>
/// Pins the related row's exact member set (ADR 0182): the public lists' row without the last publication day (#2513).
/// Every public instance property reaches an unauthenticated response, so the set is exhaustive rather than a list of
/// banned names.
/// </summary>
public class PublicJobAdSummaryDtoContractTests
{
    private static string[] PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name)];

    [Fact]
    public void PublicJobAdSummaryDto_SurfacesExactlyTheseProperties() =>
        PropertiesOf(typeof(PublicJobAdSummaryDto)).ShouldBe(
            ["Id", "Title", "CompanyName", "MunicipalityName", "RegionName", "PublishedAt"],
            ignoreOrder: true,
            "never the description or an excerpt, the link to Arbetsförmedlingen, a concept id, the org.nr or the raw "
            + "payload; any addition fires ADR 0166 D10 trigger 15 and is a decision for that ADR, not for this list.");

    [Fact]
    public void PublicJobAdSummaryDto_HasNoMemberThePublicListsRowLacks() =>
        PropertiesOf(typeof(PublicJobAdSummaryDto)).Except(PropertiesOf(typeof(PublicJobAdListRowDto))).ShouldBeEmpty();
}
