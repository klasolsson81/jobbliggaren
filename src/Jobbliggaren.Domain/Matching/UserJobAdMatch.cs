using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;

namespace Jobbliggaren.Domain.Matching;

/// <summary>
/// ADR 0080 Vag 4 — a persisted background-match between a user and a job ad. A standalone
/// aggregate root (independent lifecycle + its own notification state machine), keyed by
/// <c>(UserId, JobAdId)</c> UNIQUE — the dedup spine that lets the Worker's matching run be
/// idempotent (a re-run never re-notifies, because the row already exists in a non-Pending
/// status). References the <see cref="JobAds.JobAdId"/> by identity, never an FK (ADR
/// 0058/0059 soft-delete isolation — the join is handler-managed).
/// <para>
/// <b>Goodhart (D7, ADR 0071/0076):</b> the aggregate persists the <see cref="Grade"/>
/// NAMED CATEGORY (so digest routing can split Top-vs-Strong without recompute) and NEVER
/// a numeric score — an architecture test forbids any numeric field. Digest ordering uses
/// the grade enum + <see cref="CreatedAt"/>, never a stored magnitude.
/// </para>
/// <para>
/// <b>Honest floor (D1):</b> only notifiable grades exist here — the type
/// <see cref="NotifiableMatchGrade"/> structurally excludes Basic / "no grade" (the Worker
/// maps the computed grade and simply does not persist a match below Good). The
/// <see cref="MatchedSkillConceptIds"/> are plaintext (DEK-free) explainability evidence
/// (ADR 0071 "explainable by design") carried into the in-app surface / future email.
/// </para>
/// <para>
/// <b>No domain events (deliberate):</b> background matching is a batch concern (ADR 0080
/// Beslut 2 rejects per-match events on YAGNI/audit-aggregation grounds) and the Art. 17
/// cascade is handler-driven by UserId (<c>AccountHardDeleter</c> hard-deletes these rows),
/// so the state transitions raise no event.
/// </para>
/// </summary>
public sealed class UserJobAdMatch : AggregateRoot<UserJobAdMatchId>
{
    // Defense against jsonb bloat — the matched-skill evidence is the intersection of the
    // ad's requirements and the user's confirmed skills, naturally a handful; cap generously.
    public const int MaxMatchedSkills = 50;

    private readonly List<string> _matchedSkillConceptIds = [];

    public Guid UserId { get; private set; }
    public JobAdId JobAdId { get; private set; }
    public NotifiableMatchGrade Grade { get; private set; }
    public NotificationStatus NotificationStatus { get; private set; }

    /// <summary>Plaintext concept-ids (DEK-free) — the matched-skill evidence for the surface.</summary>
    public IReadOnlyList<string> MatchedSkillConceptIds => _matchedSkillConceptIds.AsReadOnly();

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>
    /// #1665 — when the periodic report listed this match, which it does once. Two mails send Top matches, the report and
    /// the Toppmatch mail. On a match the report sent itself this equals <see cref="SentAt"/>; on one the Toppmatch mail had
    /// sent it is later, when the report claimed it for its list. Rows the report sent before the column existed are null.
    /// They are all Strong, a grade only the report sends.
    /// </summary>
    public DateTimeOffset? ReportedAt { get; private set; }

    /// <summary>
    /// #2130 (ADR 0168) — the notification bell's own per-row read state: <c>true</c> once the user opened
    /// this match in the bell (or marked it through "Markera alla som lästa"). It is a channel flag, named
    /// after its channel, and a different clock from <see cref="NotificationStatus"/> (the e-mail
    /// state machine) and from the <c>LastSeenMatchesAt</c> watermark (which <c>/matchningar</c> and
    /// Översikt acknowledge). Nothing here reads it as input to matching, grading, sorting or mail.
    /// </summary>
    public bool ReadInNotificationFeed { get; private set; }

    /// <summary>
    /// #2151 (ADR 0169) — <c>true</c> once the user took this match's notification out of the bell with its X.
    /// A dismissed row is also a read row (<c>ck_user_job_ad_matches_dismissed_implies_read</c>), so every count that
    /// leaves out read rows leaves it out too. Nothing sets it back, and nothing but the bell's own list reads it: the
    /// row stays where it is for <c>/matchningar</c>, Översikt and the e-mail, and is erased when its ad has ended, when
    /// the consent is withdrawn or with the account.
    /// </summary>
    public bool DismissedFromNotificationFeed { get; private set; }

    private UserJobAdMatch() { }

    private UserJobAdMatch(
        UserJobAdMatchId id,
        Guid userId,
        JobAdId jobAdId,
        NotifiableMatchGrade grade,
        NotificationStatus notificationStatus,
        IEnumerable<string> matchedSkillConceptIds,
        DateTimeOffset createdAt) : base(id)
    {
        UserId = userId;
        JobAdId = jobAdId;
        Grade = grade;
        NotificationStatus = notificationStatus;
        _matchedSkillConceptIds.AddRange(matchedSkillConceptIds);
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Creates a Pending match. <paramref name="grade"/> is a <see cref="NotifiableMatchGrade"/>
    /// by type, so Basic / no-grade is excluded at the source (the honest floor — D1). The
    /// matched skills are capped (<see cref="MaxMatchedSkills"/>) and deduped.
    /// </summary>
    public static Result<UserJobAdMatch> Create(
        Guid userId,
        JobAdId jobAdId,
        NotifiableMatchGrade grade,
        IReadOnlyList<string> matchedSkillConceptIds,
        IDateTimeProvider clock) =>
        Create(userId, jobAdId, grade, NotificationStatus.Pending, matchedSkillConceptIds, clock);

    /// <summary>
    /// ADR 0208 (#2138) — creates a match that is listed but never mailed
    /// (<see cref="NotificationStatus.Withheld"/>), for an ad that may have been mailed before the user withdrew
    /// the consent. Same rules as <see cref="Create(Guid, JobAdId, NotifiableMatchGrade, IReadOnlyList{string}, IDateTimeProvider)"/>.
    /// </summary>
    public static Result<UserJobAdMatch> CreateWithheld(
        Guid userId,
        JobAdId jobAdId,
        NotifiableMatchGrade grade,
        IReadOnlyList<string> matchedSkillConceptIds,
        IDateTimeProvider clock) =>
        Create(userId, jobAdId, grade, NotificationStatus.Withheld, matchedSkillConceptIds, clock);

    private static Result<UserJobAdMatch> Create(
        Guid userId,
        JobAdId jobAdId,
        NotifiableMatchGrade grade,
        NotificationStatus notificationStatus,
        IReadOnlyList<string> matchedSkillConceptIds,
        IDateTimeProvider clock)
    {
        if (userId == Guid.Empty)
            return Result.Failure<UserJobAdMatch>(
                DomainError.Validation("UserJobAdMatch.UserIdRequired", "UserId krävs."));

        if (jobAdId == default)
            return Result.Failure<UserJobAdMatch>(
                DomainError.Validation("UserJobAdMatch.JobAdIdRequired", "JobAd-id krävs."));

        var skills = (matchedSkillConceptIds ?? [])
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (skills.Count > MaxMatchedSkills)
            return Result.Failure<UserJobAdMatch>(DomainError.Validation(
                "UserJobAdMatch.TooManyMatchedSkills",
                $"Max {MaxMatchedSkills} matchade kompetenser per match."));

        var match = new UserJobAdMatch(
            UserJobAdMatchId.New(), userId, jobAdId, grade, notificationStatus, skills, clock.UtcNow);
        return Result.Success(match);
    }

    /// <summary>
    /// Pending → Queued (the dispatch step claimed this match). Idempotency guard: only a
    /// Pending match can be queued — a re-scan that finds an already-Queued/Sent row leaves
    /// it untouched (no re-notification).
    /// </summary>
    public Result MarkQueued()
    {
        if (NotificationStatus != NotificationStatus.Pending)
            return Result.Failure(DomainError.Validation(
                "UserJobAdMatch.NotPending",
                "Endast en väntande match kan köas för notifiering."));

        NotificationStatus = NotificationStatus.Queued;
        return Result.Success();
    }

    /// <summary>
    /// Queued → Sent (the notification was delivered). Cannot send before queuing and cannot
    /// re-send (the SentAt stamp is written once).
    /// </summary>
    public Result MarkSent(IDateTimeProvider clock)
    {
        if (NotificationStatus != NotificationStatus.Queued)
            return Result.Failure(DomainError.Validation(
                "UserJobAdMatch.NotQueued",
                "Endast en köad match kan markeras som skickad."));

        NotificationStatus = NotificationStatus.Sent;
        SentAt = clock.UtcNow;
        return Result.Success();
    }

    /// <summary>#1665 — <see cref="MarkSent"/> for a match the periodic report has mailed.</summary>
    public Result MarkSentInReport(IDateTimeProvider clock)
    {
        var sent = MarkSent(clock);
        if (sent.IsSuccess)
            ReportedAt = SentAt;
        return sent;
    }

    /// <summary>
    /// #1665 — the periodic report lists a match the Toppmatch mail has sent. Written once, before the report is handed
    /// over, so a report that fails is not repeated. The send's own time and status stay.
    /// </summary>
    public Result MarkListedInReport(IDateTimeProvider clock)
    {
        if (NotificationStatus != NotificationStatus.Sent || ReportedAt is not null)
            return Result.Failure(DomainError.Validation(
                "UserJobAdMatch.NotListable",
                "Endast en skickad match som ingen rapport har listat kan listas i rapporten."));

        ReportedAt = clock.UtcNow;
        return Result.Success();
    }

    /// <summary>
    /// TD-114 — Queued → Failed (terminal). The stranded-match reaper calls this on a row that
    /// sat <see cref="NotificationStatus.Queued"/> past the strand threshold (a send that never
    /// completed). Guarded: only a Queued match can fail — a Pending row was never claimed and a
    /// Sent row already delivered, so neither is reapable. It NEVER re-sends (the "never
    /// double-email" stance) and stamps no timestamp (no new column — the reaper logs the reap;
    /// aging is by <see cref="CreatedAt"/>). Terminal: there is no transition out of Failed.
    /// </summary>
    public Result MarkFailed()
    {
        if (NotificationStatus != NotificationStatus.Queued)
            return Result.Failure(DomainError.Validation(
                "UserJobAdMatch.NotQueued",
                "Endast en köad match kan markeras som misslyckad."));

        NotificationStatus = NotificationStatus.Failed;
        return Result.Success();
    }
}
