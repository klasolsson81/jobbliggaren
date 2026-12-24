using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>
/// Counts the new ads of the newest complete weeks, applies the privacy floor and holds the result in memory (#2485, ADR
/// 0212). The true counts live in one call of <see cref="SampleAsync"/> alone: they are not kept, logged or returned.
/// </summary>
/// <remarks>
/// <para>
/// <b>What the read may touch</b> is the floor's sixth condition: the import source, <c>PublishedAt</c>, the län, the
/// occupation group and <c>Remote</c>, all of which <c>JobAd.Erase()</c> and <c>JobAd.Archive()</c> keep. It never reads
/// <c>Status</c> or <c>ExpiresAt</c>, so no published number changes when an ad ends or is erased, and none can tell that
/// it did. A row is never deleted from the table.
/// </para>
/// <para>
/// <b>Lifetime: singleton,</b> composed by the Api alone and called one tick at a time from its hosted service. It opens one
/// scope per count because <see cref="IAppDbContext"/> is scoped. A count that fails publishes nothing, so the previous
/// publication keeps its own time and ages out at <see cref="JobMarketPublicationLimits.MaxAge"/>.
/// </para>
/// </remarks>
public sealed partial class JobMarketPublicationSampler(
    IServiceScopeFactory scopes,
    IDateTimeProvider clock,
    ISwedishCalendar calendar,
    ITaxonomyReadModel taxonomy,
    ILogger<JobMarketPublicationSampler> logger) : IJobMarketPublicationReader, IJobMarketPublicationSampler
{
    private JobMarketPublication? _published;

    public JobMarketPublication? Current => ServedAt(clock.UtcNow);

    /// <summary>
    /// Counts when nothing can be served, when a new week has closed, or when the daily count has not been made. Otherwise
    /// it does nothing.
    /// </summary>
    public async Task SampleAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var weeks = InsightWeeks.NewestCompleteAt(now, calendar);
        if (ServedAt(now) is { } published
            && published.Insights.Weeks[^1] == weeks[^1]
            && published.Insights.ComputedAt >= JobMarketPublicationLimits.NewestDailyCount(now))
        {
            return;
        }

        var tree = await taxonomy.GetTreeAsync(cancellationToken).ConfigureAwait(false);
        if (tree.Regions.Count == 0)
        {
            // Without the taxonomy every ad would be published as one without a län.
            LogNoTaxonomy(logger);
            return;
        }

        var counts = new List<NewAdCount>();
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            for (var week = 0; week < weeks.Count; week++)
                counts.AddRange(await CountAsync(db, week, weeks[week], cancellationToken).ConfigureAwait(false));
        }

        var publication = JobMarketPublicationBuilder.Build(now, weeks, counts, tree);
        Volatile.Write(ref _published, publication);

        LogPublished(logger, weeks.Count, publication.OccupationGroupCounts.Count);
    }

    // Both edges: with the upper one alone, a clock that stepped back would keep old figures alive.
    private JobMarketPublication? ServedAt(DateTimeOffset now) =>
        Volatile.Read(ref _published) is { } published
        && now - published.Insights.ComputedAt <= JobMarketPublicationLimits.MaxAge
        && published.Insights.ComputedAt <= now + JobMarketPublicationLimits.FutureTolerance
            ? published
            : null;

    private async Task<IReadOnlyList<NewAdCount>> CountAsync(
        IAppDbContext db, int week, InsightWeekDto dates, CancellationToken cancellationToken)
    {
        var start = calendar.DayWindow(dates.StartDate).Start;
        var end = calendar.DayWindow(dates.EndDate).End;

        return await db.JobAds
            .AsNoTracking()
            .Where(j => j.External != null && j.External.Source == JobAdPublication.PublishedSource)
            .Where(j => j.PublishedAt >= start && j.PublishedAt < end)
            .GroupBy(j => new { j.RegionConceptId, j.OccupationGroupConceptId, j.Remote })
            .Select(g => new NewAdCount(
                week, g.Key.RegionConceptId, g.Key.OccupationGroupConceptId, g.Key.Remote, g.Count()))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Both numbers are properties of the publication, which is public. No count of ads is logged.
    [LoggerMessage(EventId = 5911, Level = LogLevel.Information,
        Message = "JobMarketPublicationSampler: published figures for {WeekCount} weeks, with {OccupationGroupCells} published occupation-group counts.")]
    private static partial void LogPublished(ILogger logger, int weekCount, int occupationGroupCells);

    [LoggerMessage(EventId = 5912, Level = LogLevel.Warning,
        Message = "JobMarketPublicationSampler: the taxonomy is empty, so no job market figures were published.")]
    private static partial void LogNoTaxonomy(ILogger logger);
}
