using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Time;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// Runs <see cref="PeriodicReportJob"/> on the fixture's real database at a chosen time. The worker itself reads the
/// real clock, so outside 00:00-01:59 it sends nothing.
/// </summary>
internal static class PeriodicReportRig
{
    /// <summary>Monday 2026-06-01 00:30 in Sweden: a night on which Daily and Weekly recipients are both due.</summary>
    public static readonly DateTimeOffset MondayNight = new(2026, 5, 31, 22, 30, 0, TimeSpan.Zero);

    /// <summary>00:30 in Sweden on the first Monday after <paramref name="after"/>.</summary>
    public static DateTimeOffset MondayNightAfter(DateTimeOffset after)
    {
        var sweden = TimeZoneInfo.FindSystemTimeZoneById(SwedishCalendar.ZoneId);
        var local = TimeZoneInfo.ConvertTime(after, sweden).Date.AddMinutes(30);
        do
        {
            local = local.AddDays(1);
        }
        while (local.DayOfWeek != DayOfWeek.Monday);

        return new DateTimeOffset(local, sweden.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>
    /// The collection shares one database, and the queue is every unmailed row in it. A run takes five recipients, so
    /// rows another class left would decide who is reached.
    /// </summary>
    public static async ValueTask EmptyTheQueueAsync(WorkerTestFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.UserJobAdMatches.ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.FollowedCompanyAdHits.IgnoreQueryFilters().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        await db.CompanyWatchCriterionAdHits.ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }

    public static async Task<int> RunAsync(
        WorkerTestFixture fixture,
        IEmailSender sender,
        DateTimeOffset at,
        CancellationToken ct,
        Func<IMatchProfileBuilder, IMatchProfileBuilder>? profileBuilder = null,
        Func<IPerUserJobAdSearchQuery, IPerUserJobAdSearchQuery>? perUserSearch = null)
    {
        using var scope = fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        return await RunAsync(sp, sp.GetRequiredService<IAppDbContext>(), sender, at, ct, profileBuilder, perUserSearch);
    }

    public static Task<int> RunAsync(
        IServiceProvider sp,
        IAppDbContext db,
        IEmailSender sender,
        DateTimeOffset at,
        CancellationToken ct,
        Func<IMatchProfileBuilder, IMatchProfileBuilder>? profileBuilder = null,
        Func<IPerUserJobAdSearchQuery, IPerUserJobAdSearchQuery>? perUserSearch = null)
    {
        var builder = sp.GetRequiredService<IMatchProfileBuilder>();
        var search = sp.GetRequiredService<IPerUserJobAdSearchQuery>();
        return new PeriodicReportJob(
                db,
                sender,
                sp.GetRequiredService<IUserAccountService>(),
                profileBuilder?.Invoke(builder) ?? builder,
                perUserSearch?.Invoke(search) ?? search,
                sp.GetRequiredService<HeldBackFollowers>(),
                sp.GetRequiredService<ISwedishCalendar>(),
                new FixedClock(at),
                NullLogger<PeriodicReportJob>.Instance)
            .RunAsync(ct);
    }

    /// <summary>The reports handed to the sender for one address, in order.</summary>
    public static List<PeriodicReportEmail> ReportsTo(IEmailSender sender, string email) =>
    [
        .. sender.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IEmailSender.SendPeriodicReportEmailAsync)
                           && (string?)call.GetArguments()[0] == email)
            .Select(call => (PeriodicReportEmail)call.GetArguments()[1]!),
    ];

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
