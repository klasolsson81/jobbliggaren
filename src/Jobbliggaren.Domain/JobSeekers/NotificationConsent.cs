using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// The notification consents, one definition each: the three purpose consents (ADR 0080, ADR 0087 D5, #1665) and the
/// e-mail consent (#2413). Each holds when its flag is on and no withdrawal is recorded. Every due set, every check before a
/// claim and the scan's per-attempt check decide consent through these, so no two of them can drift apart (GDPR
/// Art. 5(1)(d)).
/// <para>
/// A consent says nothing about whether the account still exists. Read the row through the
/// <see cref="JobSeeker"/> query filter, which excludes a soft-deleted account.
/// </para>
/// </summary>
public static class NotificationConsent
{
    public static Specification<JobSeeker> BackgroundMatch { get; } = new(seeker =>
        seeker.Preferences.BackgroundMatchNotificationsEnabled
        && seeker.Preferences.NotificationConsentWithdrawnAt == null);

    public static Specification<JobSeeker> FollowedCompany { get; } = new(seeker =>
        seeker.Preferences.FollowedCompanyNotificationsEnabled
        && seeker.Preferences.FollowedCompanyNotificationConsentWithdrawnAt == null);

    /// <summary>
    /// The Branschbevakning mail consent (#1665): whether new ads from the user's Branschbevakningar may be mailed. It
    /// never stands in for the follow consent, nor that one for it.
    /// </summary>
    public static Specification<JobSeeker> CriterionAdMail { get; } = new(seeker =>
        seeker.Preferences.CriterionAdMailConsentEnabled
        && seeker.Preferences.CriterionAdMailConsentWithdrawnAt == null);

    /// <summary>
    /// The e-mail consent: whether any notification mail may be sent. It reads its own two keys only, never a purpose
    /// consent, so a withdrawal of it cannot be read back out of another consent.
    /// </summary>
    public static Specification<JobSeeker> NotificationMail { get; } = new(seeker =>
        seeker.Preferences.NotificationMailConsentEnabled
        && seeker.Preferences.NotificationMailConsentWithdrawnAt == null);
}
