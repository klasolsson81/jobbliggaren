using Jobbliggaren.Application.Insights.Publication;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.Time;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>When a count is due, and that an empty taxonomy publishes nothing. The count itself is read on real Postgres in
/// <c>JobMarketPublicationReadTests</c>.</summary>
public class JobMarketPublicationSamplerTests
{
    [Theory]
    [InlineData("2026-12-24T04:09:59Z", "2026-12-23T04:10:00Z")]
    [InlineData("2026-12-24T04:10:00Z", "2026-12-24T04:10:00Z")]
    [InlineData("2026-12-24T23:59:59Z", "2026-12-24T04:10:00Z")]
    [InlineData("2027-01-01T01:00:00+01:00", "2026-12-31T04:10:00Z")]
    public void NewestDailyCount_IsTheLastTimeThatHasPassed(string now, string expected) =>
        JobMarketPublicationLimits.NewestDailyCount(Parse(now)).ShouldBe(Parse(expected));

    [Fact]
    public async Task Sample_WithoutATaxonomy_PublishesNothingAndReadsNoAd()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(InsightsTestData.Now);
        var taxonomy = Substitute.For<ITaxonomyReadModel>();
        taxonomy.GetTreeAsync(Arg.Any<CancellationToken>()).Returns(new TaxonomyTreeDto([], [], [], []));
        var sampler = new JobMarketPublicationSampler(
            scopes, clock, new SwedishCalendar(), taxonomy, NullLogger<JobMarketPublicationSampler>.Instance);

        await sampler.SampleAsync(TestContext.Current.CancellationToken);

        sampler.Current.ShouldBeNull();
        scopes.ReceivedCalls().ShouldBeEmpty();
    }

    private static DateTimeOffset Parse(string instant) =>
        DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);
}
