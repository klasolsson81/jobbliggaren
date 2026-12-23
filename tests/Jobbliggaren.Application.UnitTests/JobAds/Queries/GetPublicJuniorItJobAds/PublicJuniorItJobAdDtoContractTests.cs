using System.Reflection;
using Jobbliggaren.Application.Common;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Queries;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.JobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// Pins the junior IT list's answer (ADR 0186) and its question (#2297). Every public instance property of the answer
/// reaches an unauthenticated response, so each set is exhaustive rather than a list of banned names.
/// </summary>
public class PublicJuniorItJobAdDtoContractTests
{
    private static readonly string[] RowProperties =
        ["Id", "Title", "CompanyName", "MunicipalityName", "RegionName", "PublishedAt", "ExpiresAt"];

    private static readonly string[] OptionProperties = ["ConceptId", "Name", "Count"];

    private static readonly string[] OptionsProperties =
        ["Municipalities", "Regions", "OccupationGroups", "EmploymentTypes", "WorktimeExtents", "Remote"];

    private static string[] PropertiesOf(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Order(StringComparer.Ordinal)];

    private static Type TypeOf(Type owner, string property) => owner.GetProperty(property)!.PropertyType;

    [Fact]
    public void PublicJuniorItJobAdDto_SurfacesExactlyTheseSevenProperties() =>
        PropertiesOf(typeof(PublicJuniorItJobAdDto)).ShouldBe(
            [.. RowProperties.Order(StringComparer.Ordinal)],
            "never the description or an excerpt, the link to Arbetsförmedlingen, a concept id, the org.nr or the raw "
            + "payload.");

    [Fact]
    public void PublicJuniorItOptionDto_SurfacesExactlyTheseThreeProperties()
    {
        PropertiesOf(typeof(PublicJobAdOptionDto)).ShouldBe([.. OptionProperties.Order(StringComparer.Ordinal)]);
        TypeOf(typeof(PublicJobAdOptionDto), "ConceptId").ShouldBe(typeof(string));
        TypeOf(typeof(PublicJobAdOptionDto), "Name").ShouldBe(typeof(string));
        TypeOf(typeof(PublicJobAdOptionDto), "Count").ShouldBe(typeof(int));
    }

    [Fact]
    public void PublicJuniorItOptionsDto_IsTheFiveAxesOptionsAndTheRemoteCount_AndNothingElse()
    {
        PropertiesOf(typeof(PublicJobAdOptionsDto)).ShouldBe(
            [.. OptionsProperties.Order(StringComparer.Ordinal)],
            "never an option keyed by employer, an occupation name or a free-text term.");

        foreach (var axis in OptionsProperties.Where(p => p != "Remote"))
            TypeOf(typeof(PublicJobAdOptionsDto), axis).ShouldBe(typeof(IReadOnlyList<PublicJobAdOptionDto>));

        TypeOf(typeof(PublicJobAdOptionsDto), "Remote").ShouldBe(typeof(int));
    }

    [Fact]
    public void Available_IsThePageTheOptionsAndTheFloorsOutcome_AndNothingElse()
    {
        PropertiesOf(typeof(PublicJuniorItJobAdsPage.Available)).ShouldBe(["FloorHolds", "Options", "Rows"]);

        TypeOf(typeof(PublicJuniorItJobAdsPage.Available), "Rows").ShouldBe(typeof(PagedResult<PublicJuniorItJobAdDto>));
        TypeOf(typeof(PublicJuniorItJobAdsPage.Available), "Options").ShouldBe(typeof(PublicJobAdOptionsDto));
        TypeOf(typeof(PublicJuniorItJobAdsPage.Available), "FloorHolds")
            .ShouldBe(typeof(bool), "only the floor's outcome reaches the wire, never a count per employer");
    }

    [Fact]
    public void PublicJuniorItJobAdsPage_HasThreeArms_APageAPagePastTheEndAndAValueNotOffered() =>
        typeof(PublicJuniorItJobAdsPage).GetNestedTypes()
            .Where(t => t.IsSubclassOf(typeof(PublicJuniorItJobAdsPage)))
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["Available", "NoSuchPage", "NoSuchValue"]);

    [Fact]
    public void GetPublicJuniorItJobAdsQuery_TakesTheFilterTheOrderAndThePage_AndNothingElse()
    {
        var properties = typeof(GetPublicJuniorItJobAdsQuery)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .ToDictionary(p => p.Name, p => p.PropertyType, StringComparer.Ordinal);

        properties.Keys.Order(StringComparer.Ordinal).ShouldBe(["Filter", "Page", "SortBy"]);
        properties["Filter"].ShouldBe(typeof(PublicJobAdFilter));
        properties["SortBy"].ShouldBe(typeof(JobAdSortBy));
        properties["Page"].ShouldBe(typeof(int));
    }

    [Fact]
    public void GetPublicJuniorItJobAdsQuery_IsAnsweredForAnyone()
    {
        typeof(GetPublicJuniorItJobAdsQuery).IsAssignableTo(typeof(IAuthenticatedRequest)).ShouldBeFalse();
    }
}
