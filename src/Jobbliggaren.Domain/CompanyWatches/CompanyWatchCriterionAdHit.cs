using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Domain.CompanyWatches;

/// <summary>
/// ADR 0175 D5 (#1663) — one new Active ad from a company a user's Branschbevakning
/// (<see cref="CompanyWatchCriterion"/>) matches. Written by the nightly scan, one row per
/// (criterion, ad); the UNIQUE key on that pair is the scan's idempotency backstop.
///
/// <para>
/// <b>A sibling of <see cref="FollowedCompanyAdHit"/>, not a reuse of its table</b> (ADR 0175 D5): the follow
/// digest's pending set and the follow source's marks have no watch join, so criterion rows there would be
/// mailed and marked as follow hits.
/// </para>
///
/// <para>
/// <b>The row is an ungraded fact under Art. 6(1)(b)</b> (ADR 0175 D4). It carries no organisation number, no
/// grade, no score and no <c>SeenAt</c>; whether an ad matches the user is computed at read
/// time. <see cref="JobAdId"/> is held by identity (no FK); the criterion is a real FK with
/// <c>ON DELETE CASCADE</c>, modelled in EF so the Art. 17 delete orders the hits before their criterion.
/// </para>
///
/// <para>
/// <b>The mail state</b> (#1665). <see cref="NotificationStatus"/> and <see cref="SentAt"/> say whether the periodic report
/// has carried the hit, so an ad is never mailed twice. They are not a consent: the user's Branschbevakning mail consent
/// decides whether a <see cref="CompanyWatchCriterionAdHitStatus.Pending"/> hit may be mailed at all.
/// </para>
///
/// <para>
/// <b>The bell's two flags.</b> They are created false. Their only writers are the Branschbevakning bell source's
/// set-based statements (ADR 0175 D8), each triggered by the user in the bell or by their own switch: a click, the X,
/// "Markera alla" and the backlog mark when the switch is turned back on. The scan, the purge and every other path write
/// neither, and a system writer of either is Blocker class (ADR 0169 V20). The type therefore has no method for them, the
/// same departure from explicit state transitions that <c>UserJobAdMatch</c> makes (ADR 0169 D1'): a tracked hit can be
/// purged between a load and the save. The CHECK (dismissed implies read) and a source-scan writer guard compensate.
/// </para>
/// </summary>
public sealed class CompanyWatchCriterionAdHit : AggregateRoot<CompanyWatchCriterionAdHitId>
{
    public Guid UserId { get; private set; }
    public JobAdId JobAdId { get; private set; }
    public CompanyWatchCriterionId CompanyWatchCriterionId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public CompanyWatchCriterionAdHitStatus NotificationStatus { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>The bell's read flag (ADR 0168 parity). Written only by the bell source's statements (see the class).</summary>
    public bool ReadInNotificationFeed { get; private set; }

    /// <summary>The bell's X (ADR 0169 parity); implies <see cref="ReadInNotificationFeed"/> by a CHECK.</summary>
    public bool DismissedFromNotificationFeed { get; private set; }

    // EF Core constructor
    private CompanyWatchCriterionAdHit() { }

    private CompanyWatchCriterionAdHit(
        CompanyWatchCriterionAdHitId id,
        Guid userId,
        JobAdId jobAdId,
        CompanyWatchCriterionId criterionId,
        DateTimeOffset createdAt) : base(id)
    {
        UserId = userId;
        JobAdId = jobAdId;
        CompanyWatchCriterionId = criterionId;
        CreatedAt = createdAt;
        NotificationStatus = CompanyWatchCriterionAdHitStatus.Pending;
    }

    /// <summary>
    /// A hit for <paramref name="jobAdId"/> under <paramref name="criterion"/>. The owner and the criterion id
    /// are taken from the criterion, never passed in (ADR 0175 D2): the denormalised <see cref="UserId"/> has
    /// no database constraint tying it to the criterion's owner, so the aggregate is where that holds.
    /// <see cref="CreatedAt"/> is read from the clock on every call, never a run-wide instant: a burst stamped
    /// with one value would turn the acknowledgement window's whole-window tie into a live state.
    /// </summary>
    public static Result<CompanyWatchCriterionAdHit> Create(
        CompanyWatchCriterion criterion,
        JobAdId jobAdId,
        IDateTimeProvider clock)
    {
        if (criterion is null)
            return Result.Failure<CompanyWatchCriterionAdHit>(DomainError.Validation(
                "CompanyWatchCriterionAdHit.CriterionRequired", "Branschbevakning krävs."));

        if (jobAdId == default)
            return Result.Failure<CompanyWatchCriterionAdHit>(DomainError.Validation(
                "CompanyWatchCriterionAdHit.JobAdIdRequired", "JobAd-id krävs."));

        var hit = new CompanyWatchCriterionAdHit(
            CompanyWatchCriterionAdHitId.New(), criterion.UserId, jobAdId, criterion.Id, clock.UtcNow);
        return Result.Success(hit);
    }

    /// <summary>Pending → Queued: the report claimed this hit. Only a Pending hit can be claimed, so none is mailed twice.</summary>
    public Result MarkQueued()
    {
        if (NotificationStatus != CompanyWatchCriterionAdHitStatus.Pending)
            return Result.Failure(DomainError.Validation(
                "CompanyWatchCriterionAdHit.NotPending",
                "Endast en väntande branschträff kan köas för notifiering."));

        NotificationStatus = CompanyWatchCriterionAdHitStatus.Queued;
        return Result.Success();
    }

    /// <summary>Queued → Sent: the report was delivered. <see cref="SentAt"/> is stamped once.</summary>
    public Result MarkSent(IDateTimeProvider clock)
    {
        if (NotificationStatus != CompanyWatchCriterionAdHitStatus.Queued)
            return Result.Failure(DomainError.Validation(
                "CompanyWatchCriterionAdHit.NotQueued",
                "Endast en köad branschträff kan markeras som skickad."));

        NotificationStatus = CompanyWatchCriterionAdHitStatus.Sent;
        SentAt = clock.UtcNow;
        return Result.Success();
    }

    /// <summary>
    /// Queued → Failed, terminal: <c>StrandedMatchReaperJob</c> calls this on a hit whose send never completed. It is
    /// never sent again and gets no stamp (parity <see cref="FollowedCompanyAdHit.MarkFailed"/>).
    /// </summary>
    public Result MarkFailed()
    {
        if (NotificationStatus != CompanyWatchCriterionAdHitStatus.Queued)
            return Result.Failure(DomainError.Validation(
                "CompanyWatchCriterionAdHit.NotQueued",
                "Endast en köad branschträff kan markeras som misslyckad."));

        NotificationStatus = CompanyWatchCriterionAdHitStatus.Failed;
        return Result.Success();
    }
}
