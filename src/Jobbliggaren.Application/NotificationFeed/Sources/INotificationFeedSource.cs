using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;

namespace Jobbliggaren.Application.NotificationFeed.Sources;

/// <summary>
/// One reason the bell can ring (#1666, ADR 0162). A source answers, under the single definition its own context
/// already owns, three things for one user: the exact unread count, the token that bounds that count, and its rows.
///
/// <para>
/// <b>The contract every source keeps:</b>
/// <list type="bullet">
/// <item>it reads EXISTING rows only — the bell has no store of its own and writes nothing on a read
///   (ADR 0018 amendment 2026-10-10: a write on a GET is a CSRF surface). Its only state is the flag a click writes
///   on the source's own rows (<see cref="INotificationFeedReadMarker"/>), never on a GET;</item>
/// <item>"new" is its context's own watermark and predicate, composed, never restated; UNREAD is new AND not
///   read in the bell, and a row and the count beside it are decided by that one predicate;</item>
/// <item>the token is the newest row of the WATERMARK-NEW set, read FIRST, whether or not a row is read in the bell;
///   the count and the list are bounded by it;</item>
/// <item>the rows are its NEWEST UNREAD rows, up to the cap, on every path, plus its newest rows to fill, each row
///   once; the merge never has to guess whether an unread row was left out. Its rows are the rows its own definition
///   lists: a match or a followed ad behind its watermark is a read row, while a Branschbevakning lists only its new set,
///   so a hit acknowledged on its criterion's page leaves the bell (ADR 0175 D6);</item>
/// <item>an ad is ONE notification (#2158, ADR 0173): where two sources can name one ad, the source without precedence
///   leaves out every ad the other holds, under the other's gate, inside its own count and list statements and before
///   any <c>Take</c>, never in its token. A match outranks a followed company's ad, which outranks a Branschbevakning's
///   (ADR 0175 D8); <see cref="NotificationFeedSourceKind"/>'s order is that precedence, and no source reads a lower
///   one;</item>
/// <item>it is read under the legal ground its rows were produced under (a consent-produced source is
///   gated on that consent at read time), and only while the user's switch for the whole bell and the user's own
///   switch for the type are both on (#2402); the match source also keeps a match below Top out while the user has
///   asked for Top matches only;</item>
/// <item>it is stateless: one instance serves every request, and anything per request travels in
///   <see cref="NotificationFeedReadContext"/>.</item>
/// </list>
/// A new source is a new
/// data flow into a per-user surface — security-auditor reviews it before it ships.
/// </para>
/// </summary>
internal interface INotificationFeedSource
{
    NotificationFeedSourceKind Kind { get; }

    Task<NotificationSourceRead> ReadAsync(NotificationFeedReadContext context, CancellationToken cancellationToken);
}

/// <summary>Everything a source may need for one request, passed in so no source holds state.</summary>
internal sealed record NotificationFeedReadContext(
    IAppDbContext Db,
    Guid UserId,
    int MaxItems,
    IMatchProfileBuilder ProfileBuilder,
    IPerUserJobAdSearchQuery PerUserSearch);

/// <summary>
/// One source's answer. <see cref="Horizon"/> is set when the source read a WINDOW of rows that it
/// filters after reading: rows at or before it may be missing from <see cref="Items"/>, so the merge
/// shows no READ row that old from any source. An unread row is never cut by it: it is selected because
/// it is unread. <c>null</c> when <see cref="Items"/> is exactly the source's newest rows.
/// </summary>
internal sealed record NotificationSourceRead(
    NotificationFeedSourceKind Kind,
    int? UnreadCount,
    DateTimeOffset? AcknowledgedThrough,
    IReadOnlyList<NotificationFeedItemDto> Items,
    DateTimeOffset? Horizon)
{
    /// <summary>A source with nothing to say for this user: no rows, nothing unread, nothing to acknowledge.</summary>
    public static NotificationSourceRead Nothing(NotificationFeedSourceKind kind) =>
        new(kind, 0, null, [], null);
}
