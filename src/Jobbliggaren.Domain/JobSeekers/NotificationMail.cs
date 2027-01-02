using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// Whether a notification mail may be sent to a job seeker (ADR 0217): every consent the mail needs. They are conjoined
/// here and nowhere else, so no sender can check one half of the condition.
/// <para>
/// A consent says nothing about whether the account still exists. Apply the gate to the
/// <see cref="JobSeeker"/> set, whose query filter excludes a soft-deleted account.
/// </para>
/// </summary>
public sealed class NotificationMailGate
{
    private readonly IReadOnlyList<Specification<JobSeeker>> _consents;

    internal NotificationMailGate(params Specification<JobSeeker>[] consents) => _consents = consents;

    /// <summary>
    /// The query form: each part is its own <c>Where</c>, so nothing is rewritten and every part translates
    /// as it does on its own.
    /// </summary>
    public IQueryable<JobSeeker> Apply(IQueryable<JobSeeker> seekers) =>
        _consents.Aggregate(seekers, (admitted, consent) => admitted.Where(consent.Criteria));

    public bool IsSatisfiedBy(JobSeeker seeker) => _consents.All(consent => consent.IsSatisfiedBy(seeker));
}

/// <summary>
/// The gate of each notification mail (ADR 0217): the user's own choice of that mail and, for matches, the background-match
/// consent. Every gate admits the recipient, not the rows: only what was stored after the choice was made may be mailed.
/// </summary>
public static class NotificationMail
{
    /// <summary>The Toppmatch mail. Its lower bound is <see cref="Preferences.TopMatchMailAt"/>.</summary>
    public static NotificationMailGate TopMatch { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.TopMatchMailEnabled
            && seeker.Preferences.TopMatchMailWithdrawnAt == null));

    /// <summary>
    /// The Top matches of the report, whether or not the Toppmatch mail is on. One that the Toppmatch mail has not sent may
    /// be listed only if it was stored after <see cref="Preferences.TopMatchReportMailAt"/>.
    /// </summary>
    public static NotificationMailGate TopMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.TopMatchReportMailEnabled
            && seeker.Preferences.TopMatchReportMailWithdrawnAt == null));

    /// <summary>The Strong matches of the report. Its lower bound is <see cref="Preferences.StrongMatchReportMailAt"/>.</summary>
    public static NotificationMailGate StrongMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.StrongMatchReportMailEnabled
            && seeker.Preferences.StrongMatchReportMailWithdrawnAt == null));

    /// <summary>The Good matches of the report. Its lower bound is <see cref="Preferences.GoodMatchReportMailAt"/>.</summary>
    public static NotificationMailGate GoodMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.GoodMatchReportMailEnabled
            && seeker.Preferences.GoodMatchReportMailWithdrawnAt == null));

    /// <summary>
    /// New ads from the companies the user follows. Its lower bound is
    /// <see cref="Preferences.FollowedCompanyNotificationConsentAt"/>.
    /// </summary>
    public static NotificationMailGate FollowedCompany { get; } = new(NotificationConsent.FollowedCompany);

    /// <summary>
    /// New ads from the user's Branschbevakningar (#1665). Its lower bound is
    /// <see cref="Preferences.CriterionAdMailConsentAt"/>.
    /// </summary>
    public static NotificationMailGate CriterionAds { get; } = new(NotificationConsent.CriterionAdMail);
}
