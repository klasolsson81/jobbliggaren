using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Infrastructure.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Email;

/// <summary>The two senders without a provider take the periodic report without throwing (#1665).</summary>
public class ConsoleAndNullEmailSenderPeriodicReportTests
{
    private static PeriodicReportEmail SampleContent() => new(
        Matches: null,
        new FollowedCompanyReportContent(
            [new PeriodicReportAdItem("Backend-utvecklare", "Acme AB")], new PeriodicReportCount(1, 100)),
        CriterionAds: null);

    [Fact]
    public async Task NullEmailSender_SuppressesThePeriodicReport_WithoutThrowing()
    {
        var sut = new NullEmailSender(Substitute.For<ILogger<NullEmailSender>>());

        await Should.NotThrowAsync(() => sut.SendPeriodicReportEmailAsync(
            "user@example.com", SampleContent(), CancellationToken.None));
    }

    [Fact]
    public async Task ConsoleEmailSender_BuildsAndLogsThePeriodicReport_WithoutThrowing()
    {
        var options = Options.Create(new EmailOptions { BaseUrl = "https://jobbliggaren.se" });
        var sut = new ConsoleEmailSender(Substitute.For<ILogger<ConsoleEmailSender>>(), options);

        await Should.NotThrowAsync(() => sut.SendPeriodicReportEmailAsync(
            "user@example.com", SampleContent(), CancellationToken.None));
    }
}
