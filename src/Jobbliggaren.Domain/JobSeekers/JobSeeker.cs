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
    /// <para>
    /// A withdrawal, a repeated one too, also ends the choices to mail matches (ADR 0217): without the watch there is
    /// nothing to mail, and a later grant restores none of them. Returns which stood until then.
    /// </para>
    /// </summary>
    public IReadOnlyList<MailChoice> UpdateNotificationConsent(bool enabled, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        WriteNotificationConsent(enabled, givenWithMail: false, now);
        if (enabled)
            return [];

        var ended = MailChoices.OfMatches.Where(IsMailOn).ToList();
        foreach (var choice in ended)
            WriteMailChoice(choice, enabled: false, now);
        return ended;
    }

    private void WriteNotificationConsent(bool enabled, bool givenWithMail, DateTimeOffset now)
    {
        var wasEnabled = Preferences.BackgroundMatchNotificationsEnabled;
        var isNewGrant = enabled && !wasEnabled;
        var (consentAt, withdrawnAt) = ConsentStamps(
            enabled,
            wasEnabled,
            // The withdrawal deleted all that rested on the earlier grant, so a new grant is stamped anew (ADR 0208).
            isNewGrant ? null : Preferences.NotificationConsentAt,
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
            NotificationConsentGivenWithMail = isNewGrant ? givenWithMail : Preferences.NotificationConsentGivenWithMail,
        };
        if (isNewGrant)
            LastMatchScanAt = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0087 D2 — sets how often the report comes. Not refused while every mail is off: a cadence
    /// without a mail sends nothing. The same value is a no-op.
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
    /// ADR 0217 (#1665) — turns mail on. Each choice is its own consent (opt-in, GDPR Art. 6(1)(a)/7), and its switch is
    /// where it is given. Every "on" from an "off" stamps the choice's <c>At</c> anew, because that stamp is also the lower
    /// bound of what may be mailed: what was found while the choice was off is never mailed. A repeated "on" moves nothing.
    /// <para>
    /// A mail about matches needs the background-match consent. <paramref name="grantsWatch"/> says that the user was shown
    /// the text that covers it, and then the same act gives it, as by its own switch. Without it, on an account where that
    /// consent is off, nothing is written: the page the user acted on showed the watch as on. Returns whether the watch was
    /// turned on.
    /// </para>
    /// </summary>
    public Result<bool> TurnMailOn(IReadOnlyCollection<MailChoice> choices, bool grantsWatch, IDateTimeProvider clock)
    {
        var turnsWatchOn = choices.Any(choice => MailChoices.OfMatches.Contains(choice))
            && !NotificationConsent.BackgroundMatch.IsSatisfiedBy(this);
        if (turnsWatchOn && !grantsWatch)
            return Result.Failure<bool>(WatchIsOff);

        var now = clock.UtcNow;
        if (turnsWatchOn)
            WriteNotificationConsent(enabled: true, givenWithMail: true, now);
        foreach (var choice in choices)
            WriteMailChoice(choice, enabled: true, now);
        return Result.Success(turnsWatchOn);
    }

    /// <summary>
    /// ADR 0217 (#1665) — turns mail off, which withdraws each choice's consent (GDPR Art. 7(3)). Never refused. The
    /// background-match consent stands until the user turns it off.
    /// </summary>
    public void TurnMailOff(IReadOnlyCollection<MailChoice> choices, IDateTimeProvider clock)
    {
        var now = clock.UtcNow;
        foreach (var choice in choices)
            WriteMailChoice(choice, enabled: false, now);
    }

    private static DomainError WatchIsOff { get; } = DomainError.Conflict(
        "JobSeeker.WatchIsOff", "Bevakningen av nya annonser är av.");

    private bool IsMailOn(MailChoice choice) => MailChoiceState(choice).Enabled;

    private (bool Enabled, DateTimeOffset? At, DateTimeOffset? WithdrawnAt) MailChoiceState(MailChoice choice) => choice switch
    {
        MailChoice.TopMatch =>
            (Preferences.TopMatchMailEnabled, Preferences.TopMatchMailAt, Preferences.TopMatchMailWithdrawnAt),
        MailChoice.TopMatchInReport =>
            (Preferences.TopMatchReportMailEnabled, Preferences.TopMatchReportMailAt, Preferences.TopMatchReportMailWithdrawnAt),
        MailChoice.StrongMatchInReport =>
            (Preferences.StrongMatchReportMailEnabled, Preferences.StrongMatchReportMailAt,
                Preferences.StrongMatchReportMailWithdrawnAt),
        MailChoice.GoodMatchInReport =>
            (Preferences.GoodMatchReportMailEnabled, Preferences.GoodMatchReportMailAt,
                Preferences.GoodMatchReportMailWithdrawnAt),
        MailChoice.FollowedCompany =>
            (Preferences.FollowedCompanyNotificationsEnabled, Preferences.FollowedCompanyNotificationConsentAt,
                Preferences.FollowedCompanyNotificationConsentWithdrawnAt),
        MailChoice.CriterionAds =>
            (Preferences.CriterionAdMailConsentEnabled, Preferences.CriterionAdMailConsentAt,
                Preferences.CriterionAdMailConsentWithdrawnAt),
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
    };

    // The only place that writes the keys of a mail choice, always the three of one choice together.
    private void WriteMailChoice(MailChoice choice, bool enabled, DateTimeOffset now)
    {
        var (wasEnabled, at, withdrawn) = MailChoiceState(choice);
        var (chosenAt, withdrawnAt) =
            ConsentStamps(enabled, wasEnabled, enabled && !wasEnabled ? null : at, withdrawn, now);

        Preferences = choice switch
        {
            MailChoice.TopMatch => Preferences with
            {
                TopMatchMailEnabled = enabled,
                TopMatchMailAt = chosenAt,
                TopMatchMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.TopMatchInReport => Preferences with
            {
                TopMatchReportMailEnabled = enabled,
                TopMatchReportMailAt = chosenAt,
                TopMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.StrongMatchInReport => Preferences with
            {
                StrongMatchReportMailEnabled = enabled,
                StrongMatchReportMailAt = chosenAt,
                StrongMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.GoodMatchInReport => Preferences with
            {
                GoodMatchReportMailEnabled = enabled,
                GoodMatchReportMailAt = chosenAt,
                GoodMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.FollowedCompany => Preferences with
            {
                FollowedCompanyNotificationsEnabled = enabled,
                FollowedCompanyNotificationConsentAt = chosenAt,
                FollowedCompanyNotificationConsentWithdrawnAt = withdrawnAt,
            },
            MailChoice.CriterionAds => Preferences with
            {
                CriterionAdMailConsentEnabled = enabled,
                CriterionAdMailConsentAt = chosenAt,
                CriterionAdMailConsentWithdrawnAt = withdrawnAt,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
        };
        UpdatedAt = now;
    }

    /// <summary>
    /// ADR 0168 (#2130) — turns "new matches reach the bell" on or off, on
    /// <see cref="Preferences.NotificationFeedMatchesOffAt"/> only. Off stamps it once and keeps the first stamp while it
    /// stays off; on clears it; the same state is a no-op. It decides what reaches the
    /// bell and nothing else: it never writes the background-match consent, a withdrawal, a mail choice or the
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
    /// #2402 — turns the whole bell on or off, with <see cref="SetNotificationFeedMatches"/>'s semantics, on
    /// <see cref="Preferences.NotificationFeedOffAt"/> only. The three type switches keep their values while it is off.
    /// It never writes a consent, a withdrawal, a mail choice or a type switch, and it is not refused while a consent is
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
    /// #2402 — whether Good and Strong matches reach the bell, with <see cref="SetNotificationFeedMatches"/>'s semantics, on
    /// <see cref="Preferences.NotificationFeedNonTopMatchesOffAt"/> only. Off keeps every match below Top out of the
    /// bell; the matches themselves, their grades and every list are untouched. It never writes the background-match
    /// consent, a withdrawal, a mail choice or another bell switch, and it is not refused while the consent is off (the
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
    /// <see cref="SetNotificationFeedMatches"/>'s semantics, on <see cref="Preferences.JuniorQuickLinkOffAt"/> only. The cap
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
