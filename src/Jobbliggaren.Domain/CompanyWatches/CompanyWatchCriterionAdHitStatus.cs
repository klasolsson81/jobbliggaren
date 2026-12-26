using System.Text.Json.Serialization;

namespace Jobbliggaren.Domain.CompanyWatches;

/// <summary>
/// #1665 — the mail state of a <see cref="CompanyWatchCriterionAdHit"/>, so that no ad is mailed twice. The transitions
/// are one-way and guarded in the aggregate. It says nothing about the hit itself: every in-app surface shows a hit
/// whatever its state. An enum of its own and not <see cref="FollowedCompanyAdHitStatus"/>, for the reason given there.
/// Stored by name.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CompanyWatchCriterionAdHitStatus
{
    /// <summary>Written by the scan and not mailed. Whether it may be mailed is decided by the consent and the age floor.</summary>
    Pending,

    /// <summary>Claimed by the report; delivery in flight.</summary>
    Queued,

    /// <summary>The report that lists or counts the hit was delivered.</summary>
    Sent,

    /// <summary>Terminal. The send never completed, and the reaper moved the row here. Never sent again.</summary>
    Failed,

    /// <summary>
    /// Terminal from birth: shown in the app, never mailed. The database default, so it is the state of every row written
    /// before the column existed and of every row an older image writes after a rollback. No code path writes it.
    /// </summary>
    Withheld,
}
