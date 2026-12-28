using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// Whether a notification mail may be sent to a job seeker (ADR 0164, #2413): its purpose consent, the e-mail
/// consent, and the pauses of the mail and of the part of it. Both consents are held by reference to <see cref="NotificationConsent"/>,
/// never copied, and the e-mail consent is part of every gate, so no sender can check one half of the condition and
/// no mail type can be given a gate without it.
/// <para>
/// A consent says nothing about whether the account still exists. Apply the gate to the
/// <see cref="JobSeeker"/> set, whose query filter excludes a soft-deleted account.
/// </para>
/// </summary>
public sealed class NotificationMailGate
{
    private static Specification<JobSeeker> MailConsent => NotificationConsent.NotificationMail;

    private readonly Specification<JobSeeker> _consent;
    private readonly IReadOnlyList<Specification<JobSeeker>> _switchesOn;

    internal NotificationMailGate(Specification<JobSeeker> consent, params Specification<JobSeeker>[] switchesOn)
    {
        _consent = consent;
        _switchesOn = switchesOn;
    }

    /// <summary>
    /// The query form: each part is its own <c>Where</c>, so nothing is rewritten and every part translates
    /// as it does on its own.
    /// </summary>
    public IQueryable<JobSeeker> Apply(IQueryable<JobSeeker> seekers)
    {
        var gated = seekers.Where(_consent.Criteria).Where(MailConsent.Criteria);
        return _switchesOn.Aggregate(gated, (admitted, switchOn) => admitted.Where(switchOn.Criteria));
    }

    public bool IsSatisfiedBy(JobSeeker seeker) =>
        _consent.IsSatisfiedBy(seeker)
        && MailConsent.IsSatisfiedBy(seeker)
        && _switchesOn.All(switchOn => switchOn.IsSatisfiedBy(seeker));
}

/// <summary>The gate of each notification mail (ADR 0164, #2413). Every gate also requires the e-mail consent.</summary>
public static class NotificationMail
{
    /// <summary>The Toppmatch mail: the background-match consent and the Toppmatch mail switched on.</summary>
    public static NotificationMailGate TopMatch { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker => seeker.Preferences.TopMatchMailOffAt == null));

    /// <summary>
    /// The periodic report is switched on (#1665). One part, held by the gate of every section and grade, so a report that
    /// is off sends nothing. The match choices under it keep their values. The consents of <see cref="FollowedCompany"/> and
    /// <see cref="CriterionAds"/> are withdrawn when it is turned off (ADR 0164), and their gates still ask.
    /// </summary>
    private static Specification<JobSeeker> ReportOn { get; } =
        new(seeker => seeker.Preferences.PeriodicReportMailOffAt == null);

    /// <summary>
    /// The Top matches of the report (#1665): the background-match consent, the report on and the user's own choice to have
    /// them listed, whether or not the Toppmatch mail is on. It admits the recipient, not the matches: one that the
    /// Toppmatch mail has not sent may be listed only if it was stored after <see cref="Preferences.TopMatchReportMailAt"/>.
    /// </summary>
    public static NotificationMailGate TopMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        ReportOn,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.TopMatchReportMailEnabled
            && seeker.Preferences.TopMatchReportMailWithdrawnAt == null));

    /// <summary>The Strong matches of the report: the background-match consent, the report on and the Strong ones on.</summary>
    public static NotificationMailGate StrongMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        ReportOn,
        new Specification<JobSeeker>(seeker => seeker.Preferences.MatchSummaryMailOffAt == null));

    /// <summary>
    /// The Good matches of the report (#1665): the background-match consent, the report on and the user's own choice to
    /// have them listed, whether or not the Strong ones are on. It admits the recipient, not the matches: only one stored
    /// after <see cref="Preferences.GoodMatchReportMailAt"/> may be listed.
    /// </summary>
    public static NotificationMailGate GoodMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        ReportOn,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.GoodMatchReportMailEnabled
            && seeker.Preferences.GoodMatchReportMailWithdrawnAt == null));

    /// <summary>
    /// New ads from the companies the user follows: their own consent, and the report on. It admits the recipient, not
    /// the hits: only a hit written after <see cref="Preferences.FollowedCompanyNotificationConsentAt"/> may be mailed.
    /// </summary>
    public static NotificationMailGate FollowedCompany { get; } = new(NotificationConsent.FollowedCompany, ReportOn);

    /// <summary>
    /// New ads from the user's Branschbevakningar (#1665): their own consent, and the report on. It admits the
    /// recipient, not the hits: only a hit written after <see cref="Preferences.CriterionAdMailConsentAt"/> may be mailed.
    /// </summary>
    public static NotificationMailGate CriterionAds { get; } = new(NotificationConsent.CriterionAdMail, ReportOn);
}
