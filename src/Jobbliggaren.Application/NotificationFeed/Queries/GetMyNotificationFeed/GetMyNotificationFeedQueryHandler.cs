using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.NotificationFeed.Sources;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;

/// <summary>
/// The notification bell (#1666): a union of <see cref="NotificationFeedSources.All"/>, under the user's switches.
/// Owner-scoped through <see cref="ICurrentUser"/>; no authenticated user gives an empty feed. This query writes
/// nothing — a notification is marked read through the mark commands (#2130), never by a read.
///
/// <para>
/// The first statement reads the user's switches by key (#2402). While the whole bell is off, that is the only
/// statement: the answer is the switches and nothing else, and no source runs (security V32). Otherwise each source
/// still applies its own gate, the bell's switch included, in its own first statement: the settings read decides what
/// the panel's settings view shows, never what a source reads.
/// </para>
///
/// <para>
/// The sources run one after another because they share one scoped <see cref="IAppDbContext"/>, which
/// is not safe for concurrent use. The merge selects every unread row first, up to the cap, and fills the
/// rest with the newest read rows above the newest horizon a windowed source reported (see
/// <see cref="NotificationSourceRead.Horizon"/>), so no read row can take the place of an unread one. The
/// selection is shown newest first, ties broken by kind and then ad id.
/// </para>
/// </summary>
public sealed class GetMyNotificationFeedQueryHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IMatchProfileBuilder profileBuilder,
    IPerUserJobAdSearchQuery perUserSearch)
    : IQueryHandler<GetMyNotificationFeedQuery, NotificationFeedDto>
{
    /// <summary>
    /// The rows the panel shows. The full lists live on <c>/matchningar</c>, <c>/foretag/bevakade/nya</c> and each
    /// Branschbevakning's <c>/foretag/branschbevakningar/[id]/nya</c>.
    /// </summary>
    public const int MaxItems = 20;

    public async ValueTask<NotificationFeedDto> Handle(
        GetMyNotificationFeedQuery query, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
            return NotificationFeedDto.Empty;

        var matchConsent = db.JobSeekers.Where(NotificationConsent.BackgroundMatch.Criteria);
        var switches = await db.JobSeekers
            .Where(js => js.UserId == userId)
            .Select(js => new
            {
                Enabled = js.Preferences.NotificationFeedOffAt == null,
                MatchConsent = matchConsent.Any(c => c.UserId == js.UserId),
                Matches = js.Preferences.NotificationFeedMatchesOffAt == null,
                NonTopMatches = js.Preferences.NotificationFeedNonTopMatchesOffAt == null,
                FollowedCompanyAds = js.Preferences.NotificationFeedFollowedAdsOffAt == null,
                CompanyWatchCriterionAds = js.Preferences.NotificationFeedCriterionAdsOffAt == null,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (switches is null)
            return NotificationFeedDto.Empty;

        var settings = new NotificationFeedSettingsDto(
            switches.Enabled,
            switches.MatchConsent ? switches.Matches : null,
            switches.MatchConsent ? switches.NonTopMatches : null,
            switches.FollowedCompanyAds,
            switches.CompanyWatchCriterionAds);
        if (!settings.Enabled)
            return NotificationFeedDto.Off(settings);

        var context = new NotificationFeedReadContext(db, userId, MaxItems, profileBuilder, perUserSearch);

        var reads = new List<NotificationSourceRead>(NotificationFeedSources.All.Count);
        foreach (var source in NotificationFeedSources.All)
            reads.Add(await source.ReadAsync(context, cancellationToken));

        return Merge(reads, MaxItems, settings);
    }

    internal static NotificationFeedDto Merge(
        IReadOnlyList<NotificationSourceRead> reads, int maxItems, NotificationFeedSettingsDto settings)
    {
        var horizon = reads.Max(r => r.Horizon);
        var all = reads.SelectMany(r => r.Items).ToList();

        // A row is selected BECAUSE it is unread, so the horizon never cuts one: the badge counts it, and
        // the panel has no other way to reach it. Read rows only fill what is left, and only where every
        // source has read them without a gap (above the newest horizon).
        var unread = ByTime(all.Where(i => i.IsUnread)).Take(maxItems).ToList();
        var read = ByTime(all.Where(i => !i.IsUnread && (horizon is not { } cut || i.OccurredAt > cut)))
            .Take(maxItems - unread.Count);

        var items = ByTime(unread.Concat(read)).ToList();

        var sources = reads
            .Select(r => new NotificationFeedSourceDto(r.Kind, r.UnreadCount, r.AcknowledgedThrough))
            .ToList();

        return new NotificationFeedDto(items, sources, settings);
    }

    /// <summary>Newest first, ties broken by kind and then ad id: a row never moves when its read state changes.</summary>
    private static IOrderedEnumerable<NotificationFeedItemDto> ByTime(IEnumerable<NotificationFeedItemDto> items) =>
        items.OrderByDescending(i => i.OccurredAt).ThenBy(i => i.Kind).ThenBy(i => i.JobAdId);
}
