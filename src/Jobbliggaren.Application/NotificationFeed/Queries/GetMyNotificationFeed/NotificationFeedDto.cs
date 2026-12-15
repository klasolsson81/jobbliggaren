using Jobbliggaren.Domain.Matching;

namespace Jobbliggaren.Application.NotificationFeed.Queries.GetMyNotificationFeed;

/// <summary>
/// The bell's payload (#1666). <see cref="Sources"/> carries one entry per source; the client's unread
/// total is their sum, and it renders no number at all when any entry's count is <c>null</c> (ADR 0120).
/// <see cref="Settings"/> is always present (#2402); while the user has the whole bell off, it is the only thing the
/// payload carries, with no item and no source.
/// </summary>
public sealed record NotificationFeedDto(
    IReadOnlyList<NotificationFeedItemDto> Items,
    IReadOnlyList<NotificationFeedSourceDto> Sources,
    NotificationFeedSettingsDto Settings)
{
    /// <summary>No user, or no account behind it: nothing reaches the bell, and every switch reads off.</summary>
    public static NotificationFeedDto Empty { get; } = Off(NotificationFeedSettingsDto.None);

    /// <summary>The explicit off state: the user's switches, and nothing else.</summary>
    public static NotificationFeedDto Off(NotificationFeedSettingsDto settings) => new([], [], settings);
}

/// <summary>
/// #2402 — the bell's switches as the user set them, for the panel's settings view: derived on/off values, never a
/// stamp (security V34). <see cref="Matches"/> and <see cref="NonTopMatches"/> are <c>null</c> while the user has not
/// given the background-match consent, which those rows are produced under: the bell offers no switch for a type the
/// user has not consented to. <see cref="NonTopMatches"/> <c>true</c> means Good and Strong matches reach the bell.
/// </summary>
public sealed record NotificationFeedSettingsDto(
    bool Enabled,
    bool? Matches,
    bool? NonTopMatches,
    bool FollowedCompanyAds,
    bool CompanyWatchCriterionAds)
{
    /// <summary>No account to hold a switch: everything off, and no match switch.</summary>
    public static NotificationFeedSettingsDto None { get; } = new(false, null, null, false, false);
}

/// <summary>
/// One notification: an ad, under the source that holds it (#2158). <see cref="Grade"/> is the stored match
/// grade on a <see cref="NotificationFeedSourceKind.Match"/> row and <c>null</c> otherwise. Carries no external
/// URL, organisation number, watch, evidence, score or delivery state: the row links to
/// <c>/jobb/{JobAdId}</c> and names its reason.
/// </summary>
public sealed record NotificationFeedItemDto(
    NotificationFeedSourceKind Kind,
    Guid JobAdId,
    string Title,
    string CompanyName,
    DateTimeOffset OccurredAt,
    bool IsUnread,
    NotifiableMatchGrade? Grade);

/// <summary>
/// One source's unread state. <see cref="UnreadCount"/> is exact, or <c>null</c> when the source
/// refused to count past its bound (ADR 0120 clause 5). <see cref="AcknowledgedThrough"/> is the token: the
/// newest timestamp among the rows new since the source's watermark, whether or not they are read in the bell or
/// held by another source (so a row read one by one never strands the rest) — the value "Markera alla som lästa"
/// sends back to the source's read-through endpoint unchanged (#2130) — and <c>null</c> when nothing is new since
/// the watermark.
/// </summary>
public sealed record NotificationFeedSourceDto(
    NotificationFeedSourceKind Kind,
    int? UnreadCount,
    DateTimeOffset? AcknowledgedThrough);
