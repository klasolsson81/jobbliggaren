using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers.Events;
using Jobbliggaren.Domain.Resumes;

namespace Jobbliggaren.Domain.JobSeekers;

public sealed class JobSeeker : AggregateRoot<JobSeekerId>
{
    public Guid UserId { get; private set; }
    public Preferences Preferences { get; private set; } = null!;

    /// <summary>
    /// ADR 0142 D6 (#1736) — the contract stamp: when the holder accepted the terms, and which
    /// versions of the terms and the privacy policy were current then. Art. 6(1)(b) contract
    /// formation, not Art. 7 consent, so there is no withdrawal counterpart — "withdrawing" the
    /// terms is closing the account. Stamped once by <see cref="Register"/>, never updated: no
    /// public setter reaches it and no method rewrites it. <c>null</c> only on the rows written before the
    /// stamp existed (migration AddTermsAcceptanceToJobSeeker); every row <see cref="Register"/>
    /// writes carries one. The row is the Art. 5(2) accountability record —
    /// <see cref="JobSeekerRegisteredDomainEvent"/> announces that a registration happened and
    /// carries no versions.
    /// </summary>
    public TermsAcceptance? TermsAcceptance { get; private set; }

    // F4-12 (ADR 0076) — the user's STATED job-search preferences (desired
    // occupation-groups/regions/employment-types) that feed the deterministic
    // match score. Distinct concern from notification/locale Preferences (SRP).
    // Defaults to Empty so a freshly-registered seeker has a valid (empty) value.
    public MatchPreferences MatchPreferences { get; private set; } = MatchPreferences.Empty;

    public ResumeId? PrimaryResumeId { get; private set; }

    // ADR 0080 Vag 4 — two DISTINCT per-user watermarks (first-class columns, not jsonb —
    // both are hot-path-updated). LastMatchScanAt = how far the Worker has SCANNED (system,
    // advances atomically with each background-match scan, drives idempotency, Beslut 2).
    // LastSeenMatchesAt = how far the USER has READ (advances when the user views the
    // matches surface, drives the "nya sedan senaste besök" count, Beslut 6). They are NEVER
    // merged — merging breaks either idempotency or the unread-count. Both nullable
    // (null = never scanned / never seen).
    public DateTimeOffset? LastMatchScanAt { get; private set; }
    public DateTimeOffset? LastSeenMatchesAt { get; private set; }

    // #293 (ADR 0042 Beslut E amendment) — the user-read watermark for the /jobb surface:
    // how far the USER has SEEN the job list (advances on each /jobb page load). Drives the
    // per-user "Ny = arrived since your last visit" tag (NY = JobAd.CreatedAt > this). The
    // exact sibling of LastSeenMatchesAt for the matches surface — a separate per-user read
    // concern kept OFF the public JobAdDto projection (ADR 0063 Beslut b). null = never
    // visited (FE shows no NY on the first visit; that load establishes the baseline).
    public DateTimeOffset? LastSeenJobsAt { get; private set; }

    // ADR 0087 D5 (#311 PR-4) — the company-follow scan high-water-mark (a first-class column,
    // parity LastMatchScanAt; ADR 0087 D4). How far the CompanyWatchScanJob has scanned this user's
    // followed employers (advances atomically with each scan's FollowedCompanyAdHit inserts, drives
    // idempotency). A DISTINCT concern from LastMatchScanAt — the two scans (skill-match vs.
    // watched-org.nr) advance independently (never merged). null = never scanned.
    public DateTimeOffset? LastCompanyWatchScanAt { get; private set; }

    // Bevakning F2 (#801, RF-6=6B) — the company-follow USER-read watermark: how far the USER has
    // seen the in-app follow rail ("nya annonser från bevakade företag" on /oversikt). Advances when
    // the user opens /foretag/bevakade/nya (#1576), drives the "nya sedan senaste besök" count
    // (NEW = FollowedCompanyAdHit.CreatedAt > this). The exact sibling of LastSeenMatchesAt /
    // LastSeenJobsAt for the follow-rail surface — and DELIBERATELY DISTINCT from
    // LastCompanyWatchScanAt above: that is the SYSTEM scan high-water-mark (how far the Worker has
    // scanned, drives idempotency), this is the USER-read mark (how far the user has looked). Merging
    // the two breaks either idempotency or the unread count (same NEVER-MERGE rationale as
    // LastMatchScanAt vs LastSeenMatchesAt). null = never seen.
    public DateTimeOffset? LastSeenFollowedAdsAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    private JobSeeker() { }

    private JobSeeker(
        JobSeekerId id,
        Guid userId,
        Preferences preferences,
        TermsAcceptance termsAcceptance,
        DateTimeOffset createdAt) : base(id)
    {
        UserId = userId;
        Preferences = preferences;
        TermsAcceptance = termsAcceptance;
        CreatedAt = createdAt;
    }

    public static Result<JobSeeker> Register(
        Guid userId,
        TermsAcceptance acceptance,
        IDateTimeProvider clock)
    {
        if (userId == Guid.Empty)
            return Result.Failure<JobSeeker>(
                DomainError.Validation("JobSeeker.UserIdRequired", "UserId krävs."));

        // ADR 0142 D6 — the acceptance is a precondition of the aggregate existing, so a seeker is
        // constructible only with one (this signature REPLACED the acceptance-less one; there is no
        // overload). Refused at runtime rather than trusted to the parameter's nullability: NRT is
        // not a runtime guarantee, and the userId guard above defends a non-nullable parameter the
        // same way.
        if (acceptance is null)
            return Result.Failure<JobSeeker>(DomainError.Validation(
                "JobSeeker.TermsAcceptanceRequired",
                "Ett konto kan inte skapas utan godkända användarvillkor."));

        var now = clock.UtcNow;
        var id = JobSeekerId.New();
        var jobSeeker = new JobSeeker(id, userId, new Preferences(), acceptance, now);
        jobSeeker.RaiseDomainEvent(
            new JobSeekerRegisteredDomainEvent(id, userId, now));

        return Result.Success(jobSeeker);
    }

    /// <summary>Sets the account's locale.</summary>
    public void ChangeLanguage(string language, IDateTimeProvider clock)
    {
        Preferences = Preferences with { Language = language };
        UpdatedAt = clock.UtcNow;
    }

    /// <summary>
    /// ADR 0080 Vag 4 — sets the background-match notification consent (opt-in, GDPR Art.
    /// 6/7). Invariants: enabling from an "off" stamps <see cref="Preferences.NotificationConsentAt"/>
    /// (Art. 7(1) evidence) and clears the withdrawal; a repeated "on" keeps the stamp; disabling (from
    /// enabled) stamps <see cref="Preferences.NotificationConsentWithdrawnAt"/> (Art. 7(3)
    /// revocation proof). Audit-logged via the pipeline.
    /// <para>
    /// ADR 0208 (#2138): the stored matches rest on this consent alone, so the caller that withdraws it deletes them in
    /// the same unit of work. A grant after an "off" clears <see cref="LastMatchScanAt"/>, so the next scan reaches as
    /// far back as a first one and fills the list again. The latest withdrawal is kept in
    /// <see cref="Preferences.NotificationConsentLastWithdrawnAt"/>, so that scan can tell the ads that may already have
    /// been mailed.
    /// </para>
    /// </summary>
    public void UpdateNotificationConsent(bool enabled, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var wasEnabled = Preferences.BackgroundMatchNotificationsEnabled;
        var (consentAt, withdrawnAt) = ConsentStamps(
            enabled,
            wasEnabled,
            // The withdrawal deleted all that rested on the earlier grant, so a new grant is stamped anew (ADR 0208).
            enabled && !wasEnabled ? null : Preferences.NotificationConsentAt,
            Preferences.NotificationConsentWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            BackgroundMatchNotificationsEnabled = enabled,
            NotificationConsentAt = consentAt,
            NotificationConsentWithdrawnAt = withdrawnAt,
            // The second operand is a withdrawal recorded before the kept stamp existed.
            NotificationConsentLastWithdrawnAt = withdrawnAt
                ?? Preferences.NotificationConsentWithdrawnAt
                ?? Preferences.NotificationConsentLastWithdrawnAt,
        };
        if (enabled && !wasEnabled)
            LastMatchScanAt = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0087 D2 — sets the digest cadence the two notification consents share. Not refused while
    /// both consents are off: a cadence without a consent sends nothing. The same value is a no-op.
    /// </summary>
    public Result SetDigestCadence(DigestCadence cadence, IDateTimeProvider clock)
    {
        if (!Enum.IsDefined(cadence))
            return Result.Failure(DomainError.Validation(
                "JobSeeker.DigestCadenceInvalid", "Okänt intervall för sammanfattningen."));

        if (Preferences.DigestCadence == cadence)
            return Result.Success();

        Preferences = Preferences with { DigestCadence = cadence };
        UpdatedAt = clock.UtcNow;
        return Result.Success();
    }

    /// <summary>
    /// #2413 — sets the e-mail consent (opt-in, GDPR Art. 6(1)(a)/7): whether any notification mail may be sent. A
    /// consent of its own, so it stamps its own evidence pair with the semantics of
    /// <see cref="UpdateNotificationConsent"/>, on <see cref="Preferences.NotificationMailConsentAt"/> and
    /// <see cref="Preferences.NotificationMailConsentWithdrawnAt"/>. Beside those and the flag it writes no
    /// mail-type pause, no cadence and no bell switch, so a withdrawal keeps every delivery choice for a later grant.
    /// <see cref="Preferences.NotificationMailConsentCarriedOverAt"/> is never written here.
    /// <para>
    /// A withdrawal, a repeated one too, also withdraws the two consents that work only through the report (#1665, ADR
    /// 0164). A grant restores neither. Returns which were withdrawn.
    /// </para>
    /// </summary>
    public WatchMailConsentsWithdrawn UpdateNotificationMailConsent(bool enabled, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        WriteNotificationMailConsent(enabled, now);
        return enabled ? default : WithdrawWatchMailConsents(now);
    }

    private void WriteNotificationMailConsent(bool enabled, DateTimeOffset now)
    {
        var (consentAt, withdrawnAt) = ConsentStamps(
            enabled,
            Preferences.NotificationMailConsentEnabled,
            Preferences.NotificationMailConsentAt,
            Preferences.NotificationMailConsentWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            NotificationMailConsentEnabled = enabled,
            NotificationMailConsentAt = consentAt,
            NotificationMailConsentWithdrawnAt = withdrawnAt,
        };
        UpdatedAt = now;
    }

    /// <summary>
    /// #1665 — sets the consent to get new ads from the user's Branschbevakningar by e-mail (opt-in, GDPR
    /// Art. 6(1)(a)/7). Every grant from an "off" stamps <see cref="Preferences.CriterionAdMailConsentAt"/> anew, because
    /// that stamp is also the lower bound of what may be mailed: a stamp kept from an earlier grant would let the report
    /// mail what was found while the consent was withdrawn. A repeated "on" moves nothing. It writes the consent's own
    /// three keys and nothing else. A grant is refused while the report cannot be mailed; a withdrawal never is.
    /// </summary>
    public Result UpdateCriterionAdMailConsent(bool enabled, IDateTimeProvider clock)
    {
        if (enabled && !ReportCanBeMailed)
            return Result.Failure(ReportIsOff);

        WriteCriterionAdMailConsent(enabled, clock.UtcNow);
        return Result.Success();
    }

    private void WriteCriterionAdMailConsent(bool enabled, DateTimeOffset now)
    {
        var wasEnabled = Preferences.CriterionAdMailConsentEnabled;
        var (consentAt, withdrawnAt) = ConsentStamps(
            enabled,
            wasEnabled,
            enabled && !wasEnabled ? null : Preferences.CriterionAdMailConsentAt,
            Preferences.CriterionAdMailConsentWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            CriterionAdMailConsentEnabled = enabled,
            CriterionAdMailConsentAt = consentAt,
            CriterionAdMailConsentWithdrawnAt = withdrawnAt,
        };
        UpdatedAt = now;
    }

    /// <summary>
    /// #1665 — sets whether the report lists the user's new Good matches (opt-in, off from the start). Every "on" from an
    /// "off" stamps <see cref="Preferences.GoodMatchReportMailAt"/> anew, because that stamp is the lower bound of what may
    /// be listed: what was stored while the choice was off is never listed. A repeated "on" moves nothing. It writes the
    /// choice's own three keys and nothing else.
    /// </summary>
    public void UpdateGoodMatchReportMail(bool enabled, IDateTimeProvider clock) =>
        WriteGoodMatchReportMail(enabled, stampAnew: enabled && !Preferences.GoodMatchReportMailEnabled, clock.UtcNow);

    /// <summary>
    /// #1665 — sets whether the report lists the user's Top matches (opt-in, off from the start), with
    /// <see cref="UpdateGoodMatchReportMail"/>'s semantics on this choice's own three keys. The stamp bounds the Top matches
    /// the report mails itself, not the ones the Toppmatch mail has already sent.
    /// </summary>
    public void UpdateTopMatchReportMail(bool enabled, IDateTimeProvider clock) =>
        WriteTopMatchReportMail(enabled, stampAnew: enabled && !Preferences.TopMatchReportMailEnabled, clock.UtcNow);

    /// <summary>
    /// #1665 — a grant of the e-mail consent under a text that says Top and Good matches come in the report. A new grant
    /// then also turns each of the two on and stamps it now, so what was stored while e-mail was off is not listed. A
    /// choice is left as it is for a user whose e-mail consent was already on, since that consent was given under a text
    /// that did not say it; for one who has turned that choice off themself; and for one who has never made it but has
    /// turned the matches in the report off, since that switch covered every match when they did. A paused Toppmatch mail
    /// does not hold back either. Returns which of the two were turned on.
    /// </summary>
    public ReportMatchesTurnedOn GrantNotificationMailConsentCoveringTheReport(IDateTimeProvider clock)
    {
        var isNewGrant = !Preferences.NotificationMailConsentEnabled;
        bool TurnsOn(bool enabled, DateTimeOffset? withdrawnAt) => isNewGrant
            && (enabled || (withdrawnAt is null && Preferences.MatchSummaryMailOffAt is null));

        var turnedOn = new ReportMatchesTurnedOn(
            Top: TurnsOn(Preferences.TopMatchReportMailEnabled, Preferences.TopMatchReportMailWithdrawnAt),
            Good: TurnsOn(Preferences.GoodMatchReportMailEnabled, Preferences.GoodMatchReportMailWithdrawnAt));

        var now = clock.UtcNow;
        WriteNotificationMailConsent(enabled: true, now);
        if (turnedOn.Top)
            WriteTopMatchReportMail(enabled: true, stampAnew: true, now);
        if (turnedOn.Good)
            WriteGoodMatchReportMail(enabled: true, stampAnew: true, now);
        return turnedOn;
    }

    // The only place that writes the three keys of the Good matches.
    private void WriteGoodMatchReportMail(bool enabled, bool stampAnew, DateTimeOffset now)
    {
        var (chosenAt, withdrawnAt) = ConsentStamps(
            enabled,
            Preferences.GoodMatchReportMailEnabled,
            stampAnew ? null : Preferences.GoodMatchReportMailAt,
            Preferences.GoodMatchReportMailWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            GoodMatchReportMailEnabled = enabled,
            GoodMatchReportMailAt = chosenAt,
            GoodMatchReportMailWithdrawnAt = withdrawnAt,
        };
        UpdatedAt = now;
    }

    // The only place that writes the three keys of the Top matches.
    private void WriteTopMatchReportMail(bool enabled, bool stampAnew, DateTimeOffset now)
    {
        var (chosenAt, withdrawnAt) = ConsentStamps(
            enabled,
            Preferences.TopMatchReportMailEnabled,
            stampAnew ? null : Preferences.TopMatchReportMailAt,
            Preferences.TopMatchReportMailWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            TopMatchReportMailEnabled = enabled,
            TopMatchReportMailAt = chosenAt,
            TopMatchReportMailWithdrawnAt = withdrawnAt,
        };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0164 (#2107) — turns the Toppmatch mail on or off. Off is a pause: it stamps
    /// <see cref="Preferences.TopMatchMailOffAt"/> once and keeps the first stamp while it stays off; on clears it. It
    /// never writes a consent, the other mail type or the cadence (GDPR Art. 7(3): a pause is not a withdrawal), and it
    /// is not refused while the consents are off. The same state is a no-op.
    /// </summary>
    public void SetTopMatchMail(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.TopMatchMailOffAt, on, now);
        if (offAt == Preferences.TopMatchMailOffAt)
            return;
        Preferences = Preferences with { TopMatchMailOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// #1665 — turns the whole periodic report on or off, with <see cref="SetTopMatchMail"/>'s stamp on
    /// <see cref="Preferences.PeriodicReportMailOffAt"/>. For the match choices it is a pause: they keep their values and
    /// stamps. The two consents that work only through the report end with it: "off", a repeated one too, withdraws them,
    /// and "on" restores neither (ADR 0164). Returns which were withdrawn.
    /// </summary>
    public WatchMailConsentsWithdrawn SetPeriodicReportMail(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.PeriodicReportMailOffAt, on, now);
        if (offAt != Preferences.PeriodicReportMailOffAt)
        {
            Preferences = Preferences with { PeriodicReportMailOffAt = offAt };
            UpdatedAt = now;
        }

        return on ? default : WithdrawWatchMailConsents(now);
    }

    // The consents to mail about followed companies and about Branschbevakningar, each withdrawn as by its own switch.
    private WatchMailConsentsWithdrawn WithdrawWatchMailConsents(DateTimeOffset now)
    {
        var withdrawn = new WatchMailConsentsWithdrawn(
            FollowedCompany: Preferences.FollowedCompanyNotificationsEnabled,
            CriterionAd: Preferences.CriterionAdMailConsentEnabled);
        if (withdrawn.FollowedCompany)
            WriteFollowedCompanyNotificationConsent(enabled: false, now);
        if (withdrawn.CriterionAd)
            WriteCriterionAdMailConsent(enabled: false, now);
        return withdrawn;
    }

    // Whether either of those two consents can be given: a yes to a mail that is off would mail nothing until the user
    // turned something else on.
    private bool ReportCanBeMailed =>
        NotificationConsent.NotificationMail.IsSatisfiedBy(this) && Preferences.PeriodicReportMailOffAt is null;

    private static DomainError ReportIsOff { get; } = DomainError.Conflict(
        "JobSeeker.ReportMailOff", "E-postnotiser och rapporten måste vara på.");

    /// <summary>
    /// ADR 0164 (#2107) — turns the Strong matches in the report on or off, with <see cref="SetTopMatchMail"/>'s
    /// semantics, on <see cref="Preferences.MatchSummaryMailOffAt"/> only.
    /// </summary>
    public void SetMatchSummaryMail(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.MatchSummaryMailOffAt, on, now);
        if (offAt == Preferences.MatchSummaryMailOffAt)
            return;
        Preferences = Preferences with { MatchSummaryMailOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0168 (#2130) — turns "new matches reach the bell" on or off, with <see cref="SetTopMatchMail"/>'s
    /// semantics, on <see cref="Preferences.NotificationFeedMatchesOffAt"/> only. It decides what reaches the
    /// bell and nothing else: it never writes the background-match consent, a withdrawal, a mail pause or the
    /// other bell type, and it is not refused while the consent is off (the value is kept for when it returns).
    /// </summary>
    public void SetNotificationFeedMatches(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.NotificationFeedMatchesOffAt, on, now);
        if (offAt == Preferences.NotificationFeedMatchesOffAt)
            return;
        Preferences = Preferences with { NotificationFeedMatchesOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0168 (#2130) — turns "new ads from followed companies reach the bell" on or off, with
    /// <see cref="SetNotificationFeedMatches"/>'s semantics, on <see cref="Preferences.NotificationFeedFollowedAdsOffAt"/>
    /// only. The follow mail's own consent is untouched.
    /// </summary>
    public void SetNotificationFeedFollowedAds(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.NotificationFeedFollowedAdsOffAt, on, now);
        if (offAt == Preferences.NotificationFeedFollowedAdsOffAt)
            return;
        Preferences = Preferences with { NotificationFeedFollowedAdsOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0175 D8 (#1663) — turns "new ads from a Branschbevakning reach the bell" on or off, with
    /// <see cref="SetNotificationFeedMatches"/>'s semantics, on <see cref="Preferences.NotificationFeedCriterionAdsOffAt"/>
    /// only. Branschbevakning has no consent of its own (its hits are produced under Art. 6(1)(b)), so there is none for
    /// it to touch.
    /// </summary>
    public void SetNotificationFeedCriterionAds(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.NotificationFeedCriterionAdsOffAt, on, now);
        if (offAt == Preferences.NotificationFeedCriterionAdsOffAt)
            return;
        Preferences = Preferences with { NotificationFeedCriterionAdsOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// #2402 — turns the whole bell on or off, with <see cref="SetTopMatchMail"/>'s semantics, on
    /// <see cref="Preferences.NotificationFeedOffAt"/> only. The three type switches keep their values while it is off.
    /// It never writes a consent, a withdrawal, a mail pause or a type switch, and it is not refused while a consent is
    /// off.
    /// </summary>
    public void SetNotificationFeed(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.NotificationFeedOffAt, on, now);
        if (offAt == Preferences.NotificationFeedOffAt)
            return;
        Preferences = Preferences with { NotificationFeedOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// #2402 — whether Good and Strong matches reach the bell, with <see cref="SetTopMatchMail"/>'s semantics, on
    /// <see cref="Preferences.NotificationFeedNonTopMatchesOffAt"/> only. Off keeps every match below Top out of the
    /// bell; the matches themselves, their grades and every list are untouched. It never writes the background-match
    /// consent, a withdrawal, a mail pause or another bell switch, and it is not refused while the consent is off (the
    /// value is kept for when it returns).
    /// </summary>
    public void SetNotificationFeedNonTopMatches(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.NotificationFeedNonTopMatchesOffAt, on, now);
        if (offAt == Preferences.NotificationFeedNonTopMatchesOffAt)
            return;
        Preferences = Preferences with { NotificationFeedNonTopMatchesOffAt = offAt };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0188 (#2265) — shows or hides the default "Juniora IT-jobb" quick link in the /jobb hero, with
    /// <see cref="SetTopMatchMail"/>'s semantics, on <see cref="Preferences.JuniorQuickLinkOffAt"/> only. The cap
    /// of quick links spans this stamp and the marked recent searches, two aggregates, so it is not checked
    /// here: the handler checks <see cref="QuickLinkCap"/> before it turns the link on.
    /// </summary>
    public void SetJuniorQuickLink(bool on, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        var offAt = PauseStamp(Preferences.JuniorQuickLinkOffAt, on, now);
        if (offAt == Preferences.JuniorQuickLinkOffAt)
            return;
        Preferences = Preferences with { JuniorQuickLinkOffAt = offAt };
        UpdatedAt = now;
    }

    // On clears the stamp; off keeps the first stamp, or takes one now.
    private static DateTimeOffset? PauseStamp(DateTimeOffset? offAt, bool on, DateTimeOffset now) =>
        on ? null : offAt ?? now;

    // The Art. 7 stamps of one consent. A grant keeps the stamp it is given (Art. 7(1) evidence; a caller whose new grant
    // is stamped anew passes null) and clears the withdrawal; a withdrawal is stamped only from a granted state
    // (Art. 7(3)), so a repeated "off" keeps the first.
    private static (DateTimeOffset? ConsentAt, DateTimeOffset? WithdrawnAt) ConsentStamps(
        bool enabled, bool wasEnabled, DateTimeOffset? consentAt, DateTimeOffset? withdrawnAt, DateTimeOffset now) =>
        enabled
            ? (consentAt ?? now, null)
            : (consentAt, wasEnabled ? now : withdrawnAt);

    /// <summary>
    /// ADR 0087 D5 (#311 PR-4) — sets the SEPARATE company-follow notification consent (opt-in,
    /// GDPR Art. 6/7). A DISTINCT processing purpose from background-match notifications, so it
    /// stamps its OWN Art. 7(1)/7(3) evidence pair independently, with
    /// <see cref="UpdateCriterionAdMailConsent"/>'s semantics (#1665): every grant from an "off" stamps
    /// <see cref="Preferences.FollowedCompanyNotificationConsentAt"/> anew, because it is also the lower bound of
    /// what may be mailed; disabling (from enabled) stamps
    /// <see cref="Preferences.FollowedCompanyNotificationConsentWithdrawnAt"/> (Art. 7(3) revocation); and a grant
    /// is refused while the report cannot be mailed.
    /// The digest CADENCE is shared with background-match notifications (ADR 0087
    /// D2) — this method deliberately does NOT touch <see cref="Preferences.DigestCadence"/>.
    /// </summary>
    public Result UpdateFollowedCompanyNotificationConsent(bool enabled, IDateTimeProvider clock)
    {
        if (enabled && !ReportCanBeMailed)
            return Result.Failure(ReportIsOff);

        WriteFollowedCompanyNotificationConsent(enabled, clock.UtcNow);
        return Result.Success();
    }

    private void WriteFollowedCompanyNotificationConsent(bool enabled, DateTimeOffset now)
    {
        var wasEnabled = Preferences.FollowedCompanyNotificationsEnabled;
        var (consentAt, withdrawnAt) = ConsentStamps(
            enabled,
            wasEnabled,
            enabled && !wasEnabled ? null : Preferences.FollowedCompanyNotificationConsentAt,
            Preferences.FollowedCompanyNotificationConsentWithdrawnAt,
            now);

        Preferences = Preferences with
        {
            FollowedCompanyNotificationsEnabled = enabled,
            FollowedCompanyNotificationConsentAt = consentAt,
            FollowedCompanyNotificationConsentWithdrawnAt = withdrawnAt,
        };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0080 Vag 4 (Beslut 2) — advances the Worker's scan high-water-mark. Set ATOMICALLY
    /// with the match upsert in the SAME unit of work (hard invariant — else a crash mid-scan
    /// either re-notifies or drops matches). Monotonic: never moves backwards. Only a new grant of the consent
    /// clears it (<see cref="UpdateNotificationConsent"/>).
    /// </summary>
    public void AdvanceMatchScan(DateTimeOffset scannedThrough, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;

        // Defense-in-depth: a future-dated scannedThrough (e.g. a Worker window-calc bug)
        // would permanently skip all ads up to that bad value (matches silently dropped, not
        // re-notified). The aggregate protects its own invariant (CLAUDE §2.2) — clamp to now
        // so the watermark can never run ahead of reality.
        if (scannedThrough > now)
            scannedThrough = now;

        if (LastMatchScanAt is { } current && scannedThrough <= current)
            return;

        LastMatchScanAt = scannedThrough;
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0087 D5 (#311 PR-4) — advances the company-follow scan high-water-mark. Set ATOMICALLY
    /// with the <c>FollowedCompanyAdHit</c> inserts in the SAME unit of work (hard invariant —
    /// parity <see cref="AdvanceMatchScan"/>: else a crash mid-scan either re-notifies or drops
    /// hits). A DISTINCT watermark from <see cref="LastMatchScanAt"/> (the two scans advance
    /// independently). Monotonic; clamped to now so a bad window-calc can never run the watermark
    /// ahead of reality (CLAUDE §2.2 — the aggregate protects its own invariant).
    /// </summary>
    public void AdvanceCompanyWatchScan(DateTimeOffset scannedThrough, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;

        if (scannedThrough > now)
            scannedThrough = now;

        if (LastCompanyWatchScanAt is { } current && scannedThrough <= current)
            return;

        LastCompanyWatchScanAt = scannedThrough;
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0080 Vag 4 (Beslut 6) — advances the user-read watermark to
    /// <paramref name="seenThrough"/>: the max <c>CreatedAt</c> of the matches the user actually
    /// viewed. #477 Low — NOT clock-now: a match inserted between the user's fetch and this call
    /// has <c>CreatedAt &gt; seenThrough</c>, so it stays ABOVE the watermark and is correctly
    /// still flagged "nya" (clock-now would swallow it silently). Drives the "nya sedan senaste
    /// besök" count. Monotonic; clamped to now so a future-dated <paramref name="seenThrough"/>
    /// can never run the watermark ahead of reality (mirrors <see cref="AdvanceMatchScan"/>;
    /// CLAUDE §2.2 — the aggregate guards its own invariant). Called when the user views the
    /// matches surface, NOT on every page load.
    /// </summary>
    public void SetLastSeenMatches(DateTimeOffset seenThrough, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;

        if (seenThrough > now)
            seenThrough = now;

        if (LastSeenMatchesAt is { } current && seenThrough <= current)
            return;

        LastSeenMatchesAt = seenThrough;
        UpdatedAt = now;
    }

    /// <summary>
    /// #293 (ADR 0042 Beslut E amendment) — advances the /jobb user-read watermark to
    /// <paramref name="seenThrough"/>: the max <c>CreatedAt</c> of the ads the user actually
    /// viewed on the loaded page. #759 (sibling of #477 Low 4 / PR #758) — NOT clock-now: an ad
    /// ingested between the user's fetch and this call has <c>CreatedAt &gt; seenThrough</c>, so
    /// it stays ABOVE the watermark and is correctly still flagged "Ny" on the next visit
    /// (clock-now would swallow it silently). The next visit's "Ny" tag then flags only ads
    /// ingested after the viewed window. Called on /jobb page load (the sibling of
    /// <see cref="SetLastSeenMatches"/>). Monotonic; clamped to now so a future-dated
    /// <paramref name="seenThrough"/> can never run the watermark ahead of reality (the aggregate
    /// guards its own invariant, CLAUDE §2.2).
    /// </summary>
    public void SetLastSeenJobs(DateTimeOffset seenThrough, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;

        if (seenThrough > now)
            seenThrough = now;

        if (LastSeenJobsAt is { } current && seenThrough <= current)
            return;

        LastSeenJobsAt = seenThrough;
        UpdatedAt = now;
    }

    /// <summary>
    /// Bevakning F2 (#801, RF-6=6B) — advances the company-follow USER-read watermark to
    /// <paramref name="seenThrough"/>: the moment the user acknowledged the follow rail (opened
    /// /foretag/bevakade/nya). Drives the Översikt "nya annonser från bevakade företag"-count
    /// (FollowedCompanyAdHit.CreatedAt &gt; this). The exact sibling of <see cref="SetLastSeenJobs"/>
    /// / <see cref="SetLastSeenMatches"/> — NOT clock-now-forcing at the aggregate (the caller may
    /// pass a seen window; the handler defaults a null window to clock-now). Monotonic (a stale or
    /// out-of-order call never rewinds it); a future-dated <paramref name="seenThrough"/> is CLAMPED
    /// to now so a bad client clock can never run the watermark past reality (CLAUDE §2.2 — the
    /// aggregate guards its own invariant). DISTINCT from <see cref="AdvanceCompanyWatchScan"/> (the
    /// system scan mark) — see the field comment.
    /// </summary>
    public void SetLastSeenFollowedAds(DateTimeOffset seenThrough, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;

        if (seenThrough > now)
            seenThrough = now;

        if (LastSeenFollowedAdsAt is { } current && seenThrough <= current)
            return;

        LastSeenFollowedAdsAt = seenThrough;
        UpdatedAt = now;
    }

    /// <summary>
    /// Sets the job-seeker's STATED job-search preferences (F4-12, ADR 0076).
    /// Replaces the value object + bumps <see cref="UpdatedAt"/>. Raises NO domain event — there is no reactive
    /// consumer (matching is compute-on-demand; CTO-bound). An empty
    /// <see cref="MatchPreferences"/> is valid (clears stated preferences).
    /// </summary>
    public void UpdateMatchPreferences(MatchPreferences matchPreferences, IDateTimeProvider clock)
    {
        MatchPreferences = matchPreferences;
        UpdatedAt = clock.UtcNow;
    }

    /// <summary>
    /// Sätter primary Resume för denna JobSeeker. Atomic swap — invarianten
    /// "exakt 1 primary per JobSeeker" hålls trivialt eftersom state ägs här
    /// (ADR 0058 + senior-cto-advisor 2026-05-20 Alt A2). Handler ansvarar
    /// för cross-aggregat-validering att <paramref name="resumeId"/> tillhör
    /// denna JobSeeker — Resume har ingen knowledge om sin egen primary-status.
    /// Idempotent vid samma ID.
    /// </summary>
    public Result SetPrimaryResume(ResumeId resumeId, IDateTimeProvider clock)
    {
        if (resumeId == default)
            return Result.Failure(DomainError.Validation(
                "JobSeeker.PrimaryResumeIdRequired", "Resume-id krävs."));

        if (PrimaryResumeId == resumeId)
            return Result.Success();

        PrimaryResumeId = resumeId;
        UpdatedAt = clock.UtcNow;
        RaiseDomainEvent(new PrimaryResumeSetDomainEvent(Id, resumeId, clock.UtcNow));
        return Result.Success();
    }

    /// <summary>
    /// Nullar primary Resume. Anropas av <c>DeleteResumeCommandHandler</c> som
    /// del av cascade när den primary-markerade Resume soft-raderas. Idempotent.
    /// </summary>
    public Result UnsetPrimaryResume(IDateTimeProvider clock)
    {
        if (PrimaryResumeId is null)
            return Result.Success();

        PrimaryResumeId = null;
        UpdatedAt = clock.UtcNow;
        RaiseDomainEvent(new PrimaryResumeSetDomainEvent(Id, null, clock.UtcNow));
        return Result.Success();
    }

    public void SoftDelete(IDateTimeProvider clock)
    {
        if (DeletedAt.HasValue) return;

        DeletedAt = clock.UtcNow;
        RaiseDomainEvent(new JobSeekerDeletedDomainEvent(Id, clock.UtcNow));
    }
}
