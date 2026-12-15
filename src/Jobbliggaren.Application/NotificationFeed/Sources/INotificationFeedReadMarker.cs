using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Application.NotificationFeed.Sources;

/// <summary>
/// The write side of one bell source (#2130, ADR 0168; #2151, ADR 0169): marking its rows read, and taking them out,
/// IN THE BELL. A source implements both this and <see cref="INotificationFeedSource"/>, so the way a row is counted,
/// listed and marked lives in one class and a new source adds one class, not a switch in a handler.
///
/// <para>
/// <b>What a mark is.</b> It sets the source row's own bell flags (<c>ReadInNotificationFeed</c>, and for a dismissal
/// <c>DismissedFromNotificationFeed</c> with it) and nothing else: never a
/// watermark (<c>LastSeenMatchesAt</c>, <c>LastSeenFollowedAdsAt</c>, a criterion's <c>NewAdsSeenThrough</c>), never
/// <c>SeenAt</c>, <c>NotificationStatus</c> or <c>SentAt</c>, never <c>job_seekers</c> or a criterion. No member ever clears either flag. So a mark cannot change what Översikt or the list pages show, and the
/// writer-replay guard (<c>JobSeekerWriterReplayGuardTests</c>) holds: no handler that calls a mark ever calls a
/// <c>JobSeeker</c> mutator. Every member is owner-scoped by <see cref="NotificationFeedMarkContext.UserId"/> and
/// idempotent: a row already in the state the member writes, missing or foreign changes nothing, and the caller answers 204 for all of them
/// and reveals nothing (IDOR).
/// </para>
///
/// <para>
/// <b>The gate.</b> A mark on a source whose rows were produced under a consent applies that consent in the same
/// statement as the write (an <c>EXISTS</c> over the user's <c>JobSeeker</c>, not a read before it), so no mark
/// writes a match row while the consent is withdrawn. The four marks do <b>not</b> apply the user's switches for the
/// bell or the type: the backlog mark runs while a switch is still off, and a mark under the type's own gate would
/// always do nothing. <see cref="DismissThroughAsync"/> is the one deliberate exception (#2402, security V41): it
/// applies the source's whole <c>NotificationFeedGate</c>, switches included, because it clears what the bell could
/// list, and a source the user has switched off lists nothing. A mark that the gate refuses is the same no-op as any
/// other, never an error.
/// </para>
/// </summary>
internal interface INotificationFeedReadMarker
{
    NotificationFeedSourceKind Kind { get; }

    /// <summary>
    /// ONE notification read: the row of <paramref name="jobAdId"/>, which for a source with several rows per ad is
    /// every row of that ad. A click calls this on every source, because the ad is the notification (#2158). The follow
    /// source loads its few rows and marks them through the aggregate, committed by the unit of work; the match source
    /// writes in one statement that carries the consent; the Branschbevakning source writes in one statement with no
    /// consent, because its rows can be purged between a load and the save (ADR 0175 D8).
    /// </summary>
    Task MarkRowAsync(NotificationFeedMarkContext context, JobAdId jobAdId, CancellationToken cancellationToken);

    /// <summary>
    /// #2151 — the X: takes ONE notification out of the bell, which for a source with several rows per ad is every row
    /// of that ad, and is called on every source (#2158). Sets the dismissed flag AND the read flag (a dismissed row is a read row, held by a CHECK), so the
    /// token, the count, <see cref="MarkThroughAsync"/> and <see cref="MarkBacklogAsync"/> need no knowledge of it, and
    /// only the source's own window statement leaves dismissed rows out. It works on a row already read: filtering on
    /// <c>!ReadInNotificationFeed</c> here, as <see cref="MarkRowAsync"/> does, would make the X do nothing on exactly
    /// the rows the user most wants gone. The same gate and the same no-op as a mark; nothing is deleted.
    /// </summary>
    Task DismissRowAsync(NotificationFeedMarkContext context, JobAdId jobAdId, CancellationToken cancellationToken);

    /// <summary>
    /// "Markera alla som lästa": every row that is new since the source's watermark, not yet read, and no newer than
    /// <paramref name="through"/>, the token the source returned. A row that arrived after the token is neither
    /// counted nor marked, so it stays unread for the next read (I4). Set-based, because the counted set is not
    /// bounded by the 20 rows on screen. Reads the watermark; never moves it. For a Branschbevakning the watermark is each
    /// criterion's own, read through <c>NewCriterionAdSet.NewHits</c>.
    /// </summary>
    Task MarkThroughAsync(NotificationFeedMarkContext context, DateTimeOffset through, CancellationToken cancellationToken);

    /// <summary>
    /// What arrived while the bell kept it hidden, marked read: every row created after the EARLIEST stamp that is set
    /// now and hides the row (#2402). The candidates are the whole bell's stamp, the type's own stamp and, for a match
    /// below Top, the grade floor's. Run when one of them is switched back ON and BEFORE its stamp is cleared, so
    /// switching on does not flood the bell with the period it was hidden. A stamp keeps its first value while it is
    /// set, so the hidden period that is still running began at the earliest one; an earlier period was marked when its
    /// own stamp was cleared. Reads the stamps itself; no stamp set is a no-op, and <c>null</c> never means "since
    /// forever". Rows from before the stamp are untouched: they were notifications before the switch-off and stay as
    /// they were.
    /// </summary>
    Task MarkBacklogAsync(NotificationFeedMarkContext context, CancellationToken cancellationToken);

    /// <summary>
    /// #2402 — "Rensa alla" for this source: takes every row the bell could list for it out of the bell, read or not.
    /// One set-based statement, owner-scoped, setting the dismissed flag AND the read flag (the CHECK) on every row that
    /// is not dismissed yet and is no newer than the bound, under the source's whole <c>NotificationFeedGate</c> in the
    /// same statement (the consent for a match, security V40) and, for a match, the grade floor. That is the deliberate
    /// departure from "a mark never applies the switches" above (security V41): a source the user has switched off
    /// listed nothing and gave the client no bound, so clearing it would act on rows the user never saw.
    /// <para>
    /// <b>The bound</b> is <paramref name="through"/>, the token the client last read for the source, so a row that
    /// arrived after that read stays. With <c>null</c> (nothing new when the client read), the match and follow sources
    /// use their watermark, read inside the same statement, because their list is bounded by <c>token ?? watermark</c>;
    /// the Branschbevakning source lists nothing without a token and does nothing. Never the server's clock: a
    /// producer's batch stamped before the read but committed after it would be cleared unseen.
    /// </para>
    /// <para>
    /// Not applied: the precedence between sources (a held row is cleared too, ADR 0173 D5'), the follow source's
    /// inclusion rule (a mark has no grading port, security V10), and, for the match and follow sources, the ad's
    /// lifecycle (they read no ad). The Branschbevakning source composes <c>NewCriterionAdSet.NewHits</c> and inherits
    /// its Active gate, as its <c>MarkThroughAsync</c> does. No lower bound for the match and follow sources: their lists
    /// have no horizon.
    /// </para>
    /// </summary>
    Task DismissThroughAsync(NotificationFeedMarkContext context, DateTimeOffset? through, CancellationToken cancellationToken);
}

/// <summary>
/// What a mark needs for one request. No grading ports on purpose: a mark never decides what matches or ranks, so
/// its inputs cannot become inputs to matching, grading or sorting (security V10).
/// </summary>
internal sealed record NotificationFeedMarkContext(IAppDbContext Db, Guid UserId);
