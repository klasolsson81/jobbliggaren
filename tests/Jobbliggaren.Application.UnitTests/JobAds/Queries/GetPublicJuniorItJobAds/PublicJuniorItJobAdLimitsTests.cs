using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// The junior IT list's page size and depth cap (ADR 0186). A concept id's length is the validator's
/// grammar since #2297 (<c>GetPublicJuniorItJobAdsQueryValidatorTests</c>).
/// </summary>
public class PublicJuniorItJobAdLimitsTests
{
    [Fact]
    public void PageSize_Is20() => PublicJuniorItJobAdLimits.PageSize.ShouldBe(20);

    [Fact]
    public void MaxPage_Is100() => PublicJuniorItJobAdLimits.MaxPage.ShouldBe(100);
}
