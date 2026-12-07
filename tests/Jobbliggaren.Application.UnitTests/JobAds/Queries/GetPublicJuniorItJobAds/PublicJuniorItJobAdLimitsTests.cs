using Jobbliggaren.Application.JobAds.Queries.GetPublicJuniorItJobAds;
using Jobbliggaren.Domain.JobAds;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJuniorItJobAds;

/// <summary>
/// The junior IT list's page size, depth cap and its two orders (ADR 0186). A concept id's length is the validator's
/// grammar since #2297 (<c>GetPublicJuniorItJobAdsQueryValidatorTests</c>).
/// </summary>
public class PublicJuniorItJobAdLimitsTests
{
    [Fact]
    public void PageSize_Is20() => PublicJuniorItJobAdLimits.PageSize.ShouldBe(20);

    [Fact]
    public void MaxPage_Is100() => PublicJuniorItJobAdLimits.MaxPage.ShouldBe(100);

    [Fact]
    public void Orders_AreNewestFirstAndSoonestDeadlineFirst_AndNothingElse() =>
        PublicJuniorItJobAdLimits.Orders.ShouldBe([JobAdSortBy.PublishedAtDesc, JobAdSortBy.ExpiresAtAsc]);
}
