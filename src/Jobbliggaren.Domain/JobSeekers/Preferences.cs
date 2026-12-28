namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// The job-seeker's locale, notification and quick-link preferences. Stored as jsonb on
/// <c>job_seekers.preferences</c>; the Vag 4 fields are ADDITIVE — a row written before
/// ADR 0080 deserializes the missing keys to their safe defaults (background-match
/// notifications OFF), so no data migration is needed for them. A new field still moves the
/// model snapshot, so it takes a zero-DDL migration.
/// <para>
/// <b>ADR 0080 Vag 4 — consent (opt-in default OFF, GDPR Art. 6/7):</b>
/// <see cref="BackgroundMatchNotificationsEnabled"/> defaults <c>false</c> — background-match
/// notifications require an explicit user action (the SavedSearch opt-in precedent, ADR
/// 0039 Beslut 4). <see cref="NotificationConsentAt"/> is the Art. 7(1) consent evidence
/// (the grant in force, or the latest one while withdrawn; ADR 0208); <see cref="NotificationConsentWithdrawnAt"/>
/// is the Art. 7(3) revocation proof (stamped on opt-out, cleared on re-consent). Mutated
/// only via <see cref="JobSeeker.UpdateNotificationConsent"/>.
/// </para>
/// <para>
/// <b>ADR 0208 (#2138) — the latest withdrawal, kept.</b> <see cref="NotificationConsentLastWithdrawnAt"/> is the time
/// of the latest withdrawal of the background-match consent, and a new grant does not clear it. A withdrawal deletes
/// the stored matches, and with them what had been mailed. An ad ingested after this time cannot have been mailed as a
/// match before it, so this one time is enough to never mail the same ad twice. It decides no consent.
/// </para>
/// <para>
/// <b>ADR 0087 D5 (#311 PR-4) — SEPARATE company-follow consent (GDPR Art. 6/7 granularity):</b>
/// <see cref="FollowedCompanyNotificationsEnabled"/> is a DISTINCT opt-in (default <c>false</c>)
/// gating company-follow notifications — a different processing purpose than background-match
/// notifications, so it carries its OWN Art. 7(1)/7(3) evidence pair
/// (<see cref="FollowedCompanyNotificationConsentAt"/> / <see cref="FollowedCompanyNotificationConsentWithdrawnAt"/>).
/// Every grant after an "off" stamps the first of them anew, since it is also the lower bound of what may be mailed (#1665).
/// Collapsing the two purposes onto one flag/timestamp would be an Art. 7 consent-granularity
/// violation (ADR 0087 D5). The digest CADENCE is deliberately SHARED (<see cref="DigestCadence"/>,
/// ADR 0087 D2) — cadence is one delivery-rhythm preference, not per-source. Mutated only via
/// <see cref="JobSeeker.UpdateFollowedCompanyNotificationConsent"/>. Additive jsonb — a pre-PR-4 row
/// deserializes the missing keys to OFF (no data migration; the back-compat test covers it).
/// </para>
/// <para>
/// <b>#2413 — the e-mail consent (GDPR Art. 6(1)(a)/7), a consent of its own.</b>
/// <see cref="NotificationMailConsentEnabled"/> defaults <c>false</c>: no notification mail is sent before the user
/// grants it, whatever the two purpose consents above say. It carries its own evidence pair,
/// <see cref="NotificationMailConsentAt"/> (stamped once on the first grant) and
/// <see cref="NotificationMailConsentWithdrawnAt"/> (stamped on withdrawal, cleared on a new grant). Mutated only via
/// <see cref="JobSeeker.UpdateNotificationMailConsent"/>, whose withdrawal also takes back the two consents that work only
/// through the report, and
/// <see cref="JobSeeker.GrantNotificationMailConsentCoveringTheReport"/>, a grant that may also turn on the Top and the
/// Good matches in the report.
/// <see cref="NotificationMailConsentCarriedOverAt"/> marks a consent that the #2413 migration derived from the
/// account's background-match consent, whose text named e-mail when it was given: only that migration writes it, and
/// no code clears or rewrites it.
/// </para>
/// <para>
/// <b>#1665 — the Branschbevakning mail consent (GDPR Art. 6(1)(a)/7), a consent of its own.</b>
/// <see cref="CriterionAdMailConsentEnabled"/> defaults <c>false</c>: no hit of a Branschbevakning is mailed before the
/// user grants it, whatever the other consents say, and the e-mail consent is required beside it.
/// <see cref="CriterionAdMailConsentAt"/> is both the Art. 7(1) evidence and the lower bound of what may be mailed, so
/// every grant after an "off" stamps it anew: hits found while the consent was withdrawn are never mailed.
/// <see cref="CriterionAdMailConsentWithdrawnAt"/> is stamped on withdrawal and cleared on a new grant. Mutated only via
/// <see cref="JobSeeker.UpdateCriterionAdMailConsent"/>, and withdrawn with the e-mail consent or the report (ADR 0164).
/// </para>
/// <para>
/// <b>#1665 — Good matches in the report, a choice of its own.</b> <see cref="GoodMatchReportMailEnabled"/> defaults
/// <c>false</c>: the report lists no Good match before the user has chosen it. <see cref="GoodMatchReportMailAt"/> is both
/// the evidence of that choice and the lower bound of what may be listed, so every "on" after an "off" stamps it anew, and
/// a match stored before it is never listed. <see cref="GoodMatchReportMailWithdrawnAt"/> is stamped when the user turns it
/// off and cleared when it is on again. Mutated only via <see cref="JobSeeker.UpdateGoodMatchReportMail"/> and
/// <see cref="JobSeeker.GrantNotificationMailConsentCoveringTheReport"/>.
/// </para>
/// <para>
/// <b>#1665 — Top matches in the report, a choice of its own of the same shape.</b> <see cref="TopMatchReportMailEnabled"/>
/// defaults <c>false</c>: before the user has chosen it, the report names no Top match. <see cref="TopMatchReportMailAt"/>
/// is the lower bound of the Top matches the report mails itself. One that the Toppmatch mail has sent may be listed
/// again whenever it was stored. It is not <see cref="TopMatchMailOffAt"/>, which is the Toppmatch mail alone. Mutated only
/// via <see cref="JobSeeker.UpdateTopMatchReportMail"/> and
/// <see cref="JobSeeker.GrantNotificationMailConsentCoveringTheReport"/>.
/// </para>
/// <para>
/// <b>ADR 0164 (#2107, #1665) — the pauses.</b> <see cref="TopMatchMailOffAt"/> pauses the Toppmatch mail,
/// <see cref="PeriodicReportMailOffAt"/> the whole periodic report, and <see cref="MatchSummaryMailOffAt"/> the Strong
/// matches in it. They are delivery choices inside the consents above,
/// never a consent. A pause leaves the matching and the in-app surfaces untouched, and every consent but two: turning the
/// report off withdraws the consents that work only through it, for followed companies and for Branschbevakningar. Each
/// is a stamp whose <c>null</c> means "not paused", because <c>null</c> is the one value that a missing jsonb key, the
/// CLR default, this record's default and SQL all read alike — a <c>bool</c> defaulting to on would read as off on
/// every row written before these keys existed. Mutated only via <see cref="JobSeeker.SetTopMatchMail"/>,
/// <see cref="JobSeeker.SetPeriodicReportMail"/> and <see cref="JobSeeker.SetMatchSummaryMail"/>.
/// </para>
/// <para>
/// <b>ADR 0168 (#2130), ADR 0175 D8 (#1663) — what reaches the notification bell.</b>
/// <see cref="NotificationFeedMatchesOffAt"/>, <see cref="NotificationFeedFollowedAdsOffAt"/> and
/// <see cref="NotificationFeedCriterionAdsOffAt"/> switch one notification type off in the bell, with the same
/// shape as the mail pauses: a stamp whose <c>null</c> means on. They decide only what reaches the bell — never
/// a consent, a withdrawal, an e-mail, or what Översikt and the lists show — and the bell ignores the e-mail
/// consent and the mail pauses in turn (ADR 0164 D1). Mutated only via <see cref="JobSeeker.SetNotificationFeedMatches"/>,
/// <see cref="JobSeeker.SetNotificationFeedFollowedAds"/> and <see cref="JobSeeker.SetNotificationFeedCriterionAds"/>.
/// </para>
/// <para>
/// <b>#2402 — the bell as a whole, and the match grades it shows.</b> <see cref="NotificationFeedOffAt"/> switches the
/// whole bell off, above the three type switches, which keep their values while it is off.
/// <see cref="NotificationFeedNonTopMatchesOffAt"/> keeps Good and Strong matches out of the bell, so only Top matches
/// reach it. Both have the shape of the stamps above, <c>null</c> meaning on, and both are delivery choices for the bell
/// alone: never a consent, a withdrawal, an e-mail, or what Översikt and the lists show. Mutated only via
/// <see cref="JobSeeker.SetNotificationFeed"/> and <see cref="JobSeeker.SetNotificationFeedNonTopMatches"/>.
/// </para>
/// <para>
/// <b>ADR 0188 (#2265) — the junior quick link on /jobb.</b> <see cref="JuniorQuickLinkOffAt"/> hides the default
/// "Juniora IT-jobb" link in the /jobb hero, with the shape of the pauses above: a stamp whose <c>null</c> means shown,
/// so every row written before the key existed shows the link. The quick links to searches are not stored here: each is
/// a mark on its own <c>RecentJobSearch</c> row, which takes the link with it on every path that deletes the row.
/// Mutated only via <see cref="JobSeeker.SetJuniorQuickLink"/>.
/// </para>
/// <para>
/// TD-115 (2026-06-25): the legacy <c>EmailNotifications</c> (opt-OUT default, Art.
/// 7-noncompliant) + <c>WeeklySummary</c> flags were RETIRED — they gated no email path
/// (the Vag 4 dispatch reads <see cref="BackgroundMatchNotificationsEnabled"/> + the
/// consent timestamps, never them), so they were dead, dishonest UI controls. Removing them
/// is back-compat-safe: this owned type maps via EF <c>OwnsOne(...).ToJson()</c>, which
/// ignores the now-unmapped <c>EmailNotifications</c>/<c>WeeklySummary</c> keys still present
/// in pre-TD-115 jsonb rows (no migration needed; proven by the back-compat test).
/// </para>
/// <para>
/// #2413: <c>NotificationMailOffAt</c>, the pause of every notification mail (ADR 0164), was RETIRED when the e-mail
/// consent took its place, and the #2413 migration purged the key from every row. Never reuse any of the three retired
/// names: a row restored from an older backup may still carry them.
/// </para>
/// </summary>
public sealed record Preferences(
    string Language = "sv",
    bool BackgroundMatchNotificationsEnabled = false,
    DigestCadence DigestCadence = DigestCadence.Weekly,
    DateTimeOffset? NotificationConsentAt = null,
    DateTimeOffset? NotificationConsentWithdrawnAt = null,
    DateTimeOffset? NotificationConsentLastWithdrawnAt = null,
    bool FollowedCompanyNotificationsEnabled = false,
    DateTimeOffset? FollowedCompanyNotificationConsentAt = null,
    DateTimeOffset? FollowedCompanyNotificationConsentWithdrawnAt = null,
    DateTimeOffset? TopMatchMailOffAt = null,
    DateTimeOffset? MatchSummaryMailOffAt = null,
    DateTimeOffset? PeriodicReportMailOffAt = null,
    DateTimeOffset? NotificationFeedMatchesOffAt = null,
    DateTimeOffset? NotificationFeedFollowedAdsOffAt = null,
    DateTimeOffset? JuniorQuickLinkOffAt = null,
    DateTimeOffset? NotificationFeedCriterionAdsOffAt = null,
    DateTimeOffset? NotificationFeedOffAt = null,
    DateTimeOffset? NotificationFeedNonTopMatchesOffAt = null,
    bool NotificationMailConsentEnabled = false,
    DateTimeOffset? NotificationMailConsentAt = null,
    DateTimeOffset? NotificationMailConsentWithdrawnAt = null,
    DateTimeOffset? NotificationMailConsentCarriedOverAt = null,
    bool CriterionAdMailConsentEnabled = false,
    DateTimeOffset? CriterionAdMailConsentAt = null,
    DateTimeOffset? CriterionAdMailConsentWithdrawnAt = null,
    bool GoodMatchReportMailEnabled = false,
    DateTimeOffset? GoodMatchReportMailAt = null,
    DateTimeOffset? GoodMatchReportMailWithdrawnAt = null,
    bool TopMatchReportMailEnabled = false,
    DateTimeOffset? TopMatchReportMailAt = null,
    DateTimeOffset? TopMatchReportMailWithdrawnAt = null);
