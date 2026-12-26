using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// Whether a notification mail may be sent to a job seeker (ADR 0164, #2413): its purpose consent, the e-mail
/// consent, and its own mail type's pause. Both consents are held by reference to <see cref="NotificationConsent"/>,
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
    private readonly Specification<JobSeeker>? _mailTypeOn;

    internal NotificationMailGate(Specification<JobSeeker> consent, Specification<JobSeeker>? mailTypeOn)
    {
        _consent = consent;
        _mailTypeOn = mailTypeOn;
    }

    /// <summary>
    /// The query form: each part is its own <c>Where</c>, so nothing is rewritten and every part translates
    /// as it does on its own.
    /// </summary>
    public IQueryable<JobSeeker> Apply(IQueryable<JobSeeker> seekers)
    {
        var gated = seekers.Where(_consent.Criteria).Where(MailConsent.Criteria);
        return _mailTypeOn is null ? gated : gated.Where(_mailTypeOn.Criteria);
    }

    public bool IsSatisfiedBy(JobSeeker seeker) =>
        _consent.IsSatisfiedBy(seeker)
        && MailConsent.IsSatisfiedBy(seeker)
        && (_mailTypeOn?.IsSatisfiedBy(seeker) ?? true);
}

/// <summary>The gate of each notification mail (ADR 0164, #2413). Every gate also requires the e-mail consent.</summary>
public static class NotificationMail
{
    /// <summary>The Toppmatch mail: the background-match consent and the Toppmatch mail switched on.</summary>
    public static NotificationMailGate TopMatch { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker => seeker.Preferences.TopMatchMailOffAt == null));

    /// <summary>The report's match section: the background-match consent and the summary switched on.</summary>
    public static NotificationMailGate MatchSummary { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker => seeker.Preferences.MatchSummaryMailOffAt == null));

    /// <summary>
    /// The Good matches of that section (#1665): everything <see cref="MatchSummary"/> requires, and the user's own choice
    /// to have them listed. It admits the recipient, not the matches: only one stored after
    /// <see cref="Preferences.GoodMatchReportMailAt"/> may be listed.
    /// </summary>
    public static NotificationMailGate GoodMatchReport { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker =>
            seeker.Preferences.MatchSummaryMailOffAt == null
            && seeker.Preferences.GoodMatchReportMailEnabled
            && seeker.Preferences.GoodMatchReportMailWithdrawnAt == null));

    /// <summary>The mail about companies the user follows: its own consent, and no mail-type pause.</summary>
    public static NotificationMailGate FollowedCompany { get; } = new(NotificationConsent.FollowedCompany, null);

    /// <summary>
    /// New ads from the user's Branschbevakningar (#1665): their own consent, and no mail-type pause. It admits the
    /// recipient, not the hits: only a hit written after <see cref="Preferences.CriterionAdMailConsentAt"/> may be mailed.
    /// </summary>
    public static NotificationMailGate CriterionAds { get; } = new(NotificationConsent.CriterionAdMail, null);
}
