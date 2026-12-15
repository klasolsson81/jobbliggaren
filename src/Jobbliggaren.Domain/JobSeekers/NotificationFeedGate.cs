using Jobbliggaren.Domain.Common;

namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// Whether a notification type reaches the bell (ADR 0168, #2130): the user's switch for the whole bell (#2402), the
/// user's own switch for the type and, for a match, the consent its rows were produced under. Settings AND consent,
/// never OR (security V1, V30): a switch is a delivery choice and grants nothing, and a consent says nothing about
/// whether the user wants the bell to show it. The consent is held by reference to <see cref="NotificationConsent"/>,
/// never copied, so the bell and the mail senders decide it through the one definition. The switch for the whole bell
/// is part of every gate by construction, as the e-mail consent is of every <see cref="NotificationMailGate"/>, so no
/// source can read one half of the condition.
/// <para>
/// The grade floor (#2402, <see cref="Preferences.NotificationFeedNonTopMatchesOffAt"/>) is not part of any gate: it
/// decides which match rows reach the bell, not whether the type does, and it is applied by the match source to its
/// own rows (security V33).
/// </para>
/// <para>
/// The bell reads <b>neither the e-mail consent nor a mail pause</b> (ADR 0164 D1, #2413): they decide e-mail and
/// nothing else, so no part of this gate may name them. That is why this is not a use of
/// <see cref="NotificationMailGate"/>, which conjoins the e-mail consent by construction.
/// </para>
/// <para>
/// A gate says nothing about whether the account still exists. Apply it to the <see cref="JobSeeker"/> set, whose
/// query filter excludes a soft-deleted account.
/// </para>
/// </summary>
public sealed class NotificationFeedGate
{
    // #2402: the whole bell on. Private, so no gate can be built without it.
    private static readonly Specification<JobSeeker> BellOn =
        new(seeker => seeker.Preferences.NotificationFeedOffAt == null);

    private readonly Specification<JobSeeker>? _consent;
    private readonly Specification<JobSeeker> _typeOn;

    private NotificationFeedGate(Specification<JobSeeker>? consent, Specification<JobSeeker> typeOn)
    {
        _consent = consent;
        _typeOn = typeOn;
    }

    /// <summary>New background matches: the background-match consent, the bell on and the matches switch on.</summary>
    public static NotificationFeedGate Matches { get; } = new(
        NotificationConsent.BackgroundMatch,
        new Specification<JobSeeker>(seeker => seeker.Preferences.NotificationFeedMatchesOffAt == null));

    /// <summary>
    /// New ads from followed companies: the bell on and the followed-ads switch on. Their rows are produced for every
    /// active follow without a consent, and the follow consent governs e-mail only (ADR 0162 D6).
    /// </summary>
    public static NotificationFeedGate FollowedAds { get; } = new(
        consent: null,
        new Specification<JobSeeker>(seeker => seeker.Preferences.NotificationFeedFollowedAdsOffAt == null));

    /// <summary>
    /// New ads from a Branschbevakning (ADR 0175 D8): the bell on and its own switch on, both on from the start. Its hits
    /// are produced under Art. 6(1)(b) for every criterion, so no consent can be what gates reading them (DPIA 560 §D9,
    /// ruling (2)).
    /// </summary>
    public static NotificationFeedGate CriterionAds { get; } = new(
        consent: null,
        new Specification<JobSeeker>(seeker => seeker.Preferences.NotificationFeedCriterionAdsOffAt == null));

    /// <summary>
    /// The query form: each part is its own <c>Where</c>, so nothing is rewritten and every part translates as it
    /// does on its own.
    /// </summary>
    public IQueryable<JobSeeker> Apply(IQueryable<JobSeeker> seekers)
    {
        var gated = _consent is null ? seekers : seekers.Where(_consent.Criteria);
        return gated.Where(BellOn.Criteria).Where(_typeOn.Criteria);
    }

    public bool IsSatisfiedBy(JobSeeker seeker) =>
        (_consent?.IsSatisfiedBy(seeker) ?? true) && BellOn.IsSatisfiedBy(seeker) && _typeOn.IsSatisfiedBy(seeker);
}
