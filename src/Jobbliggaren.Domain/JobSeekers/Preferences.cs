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
/// <b>ADR 0217 (#1665) — one consent per mail (GDPR Art. 6(1)(a)/7).</b> Six choices, each with its own flag (default
/// <c>false</c>), its <c>At</c> and its <c>WithdrawnAt</c>: <see cref="TopMatchMailEnabled"/>,
/// <see cref="TopMatchReportMailEnabled"/>, <see cref="StrongMatchReportMailEnabled"/>,
/// <see cref="GoodMatchReportMailEnabled"/>, <see cref="FollowedCompanyNotificationsEnabled"/> and
/// <see cref="CriterionAdMailConsentEnabled"/>. <c>At</c> is both the Art. 7(1) evidence and the lower bound of what may be
/// mailed, so every "on" after an "off" stamps it anew. <c>WithdrawnAt</c> is stamped on withdrawal and cleared on a new
/// grant. Mutated only via <see cref="JobSeeker.TurnMailOn"/> and <see cref="JobSeeker.TurnMailOff"/>, and the four about
/// matches end with the background-match consent (<see cref="JobSeeker.UpdateNotificationConsent"/>).
/// </para>
/// <para>
/// <see cref="NotificationConsentGivenWithMail"/> says under which text the background-match consent in force was given:
/// <c>true</c> when a mail's switch gave it, with the text that stands there, and <c>false</c> when its own switch did.
/// </para>
/// <para>
/// <b>The e-mail consent before ADR 0217 (#2413), kept as history.</b> <see cref="NotificationMailConsentAt"/>,
/// <see cref="NotificationMailConsentWithdrawnAt"/> and <see cref="NotificationMailConsentCarriedOverAt"/> are the evidence
/// for the mails sent under it (Art. 7(1)). Nothing reads or writes them.
/// <see cref="MailChoicesCarriedOverAt"/> marks an account where that consent stood when the ADR 0217 migration replaced it
/// with the choices above. Only that migration writes it.
/// </para>
/// <para>
/// <b>ADR 0168 (#2130), ADR 0175 D8 (#1663) — what reaches the notification bell.</b>
/// <see cref="NotificationFeedMatchesOffAt"/>, <see cref="NotificationFeedFollowedAdsOffAt"/> and
/// <see cref="NotificationFeedCriterionAdsOffAt"/> switch one notification type off in the bell, each a stamp
/// whose <c>null</c> means on, because <c>null</c> is the one value that a missing jsonb key, the CLR default, this
/// record's default and SQL all read alike. They decide only what reaches the bell — never
/// a consent, a withdrawal, an e-mail, or what Översikt and the lists show — and the bell ignores the mail
/// choices in turn (ADR 0164 D1). Mutated only via <see cref="JobSeeker.SetNotificationFeedMatches"/>,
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
/// "Juniora IT-jobb" link in the /jobb hero, with the shape of the bell stamps above: a stamp whose <c>null</c> means shown,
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
/// <b>Retired names.</b> <c>NotificationMailOffAt</c> (#2413), and with ADR 0217 <c>NotificationMailConsentEnabled</c>,
/// <c>PeriodicReportMailOffAt</c>, <c>TopMatchMailOffAt</c> and <c>MatchSummaryMailOffAt</c>. Their migrations purged the
/// keys from every row. Never reuse a retired name: a row restored from an older backup may still carry it.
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
    DateTimeOffset? NotificationFeedMatchesOffAt = null,
    DateTimeOffset? NotificationFeedFollowedAdsOffAt = null,
    DateTimeOffset? JuniorQuickLinkOffAt = null,
    DateTimeOffset? NotificationFeedCriterionAdsOffAt = null,
    DateTimeOffset? NotificationFeedOffAt = null,
    DateTimeOffset? NotificationFeedNonTopMatchesOffAt = null,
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
    DateTimeOffset? TopMatchReportMailWithdrawnAt = null,
    bool TopMatchMailEnabled = false,
    DateTimeOffset? TopMatchMailAt = null,
    DateTimeOffset? TopMatchMailWithdrawnAt = null,
    bool StrongMatchReportMailEnabled = false,
    DateTimeOffset? StrongMatchReportMailAt = null,
    DateTimeOffset? StrongMatchReportMailWithdrawnAt = null,
    bool NotificationConsentGivenWithMail = false,
    DateTimeOffset? MailChoicesCarriedOverAt = null);
