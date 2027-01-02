using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// The three notification-bell gates (#2130, ADR 0162 D6; #1663 PR 3, ADR 0175 D8; #2402) over every state the
/// aggregate's own methods produce: the lifecycles of the watch and of the mails × the switch for the whole
/// bell × the three bell type switches × the match grade floor. Matches reach the bell exactly when the
/// background-match consent is granted AND the bell is on AND the matches switch is on (settings AND consent, never
/// OR; security V1, V30). Followed ads and Branschbevakning ads each reach it exactly when the bell and their own switch
/// are on, with no consent. No gate reads a mail choice (ADR 0164 D1, ADR 0217) or the grade floor, which decides rows,
/// not types (security V33), and no mail gate reads a bell switch. The query form and the instance form agree.
/// </summary>
public class NotificationFeedGateTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    /// <summary>
    /// One produced state: the watch, the mail about followed companies, the other mails and every bell switch. A mail
    /// about matches has its lifecycle only while the watch is on.
    /// </summary>
    public sealed record State(
        Lifecycle MatchConsent, Lifecycle FollowMail, Lifecycle OtherMails, bool BellOn,
        bool FeedMatchesOn, bool FeedFollowedOn, bool FeedCriterionOn, bool NonTopMatchesOn)
    {
        public override string ToString() =>
            $"match={MatchConsent} follow={FollowMail} mails={OtherMails} bell={BellOn} " +
            $"types={FeedMatchesOn}/{FeedFollowedOn}/{FeedCriterionOn} nonTop={NonTopMatchesOn}";
    }

    public static TheoryData<State> EveryProducibleState()
    {
        var states = new TheoryData<State>();
        bool[] onOrOff = [true, false];
        foreach (var matchConsent in Enum.GetValues<Lifecycle>())
            foreach (var followMail in Enum.GetValues<Lifecycle>())
                foreach (var otherMails in Enum.GetValues<Lifecycle>())
                    foreach (var bellOn in onOrOff)
                        foreach (var feedMatchesOn in onOrOff)
                            foreach (var feedFollowedOn in onOrOff)
                                foreach (var feedCriterionOn in onOrOff)
                                    foreach (var nonTopOn in onOrOff)
                                        states.Add(new State(matchConsent, followMail, otherMails,
                                            bellOn, feedMatchesOn, feedFollowedOn, feedCriterionOn, nonTopOn));
        return states;
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void Matches_OverEveryProducibleState_AdmitsExactlyWhenTheConsentIsGrantedAndTheBellAndTheTypeAreOn(State state)
    {
        var seeker = Produce(state);

        ShouldAdmit(NotificationFeedGate.Matches, seeker, Granted(state.MatchConsent) && state.BellOn && state.FeedMatchesOn);
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void FollowedAds_OverEveryProducibleState_AdmitsExactlyWhenTheBellAndItsOwnTypeAreOn(State state)
    {
        var seeker = Produce(state);

        // No consent is read: the follow rows are produced for every active follow (Art. 6(1)(b)), and the consent to
        // the mail governs the mail only.
        ShouldAdmit(NotificationFeedGate.FollowedAds, seeker, state.BellOn && state.FeedFollowedOn);
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void CriterionAds_OverEveryProducibleState_AdmitsExactlyWhenTheBellAndItsOwnTypeAreOn(State state)
    {
        var seeker = Produce(state);

        // No consent is read: Branschbevakning hits are produced under Art. 6(1)(b) for every criterion, and no consent
        // can be what gates reading them (DPIA 560 §D9, ruling (2)).
        ShouldAdmit(NotificationFeedGate.CriterionAds, seeker, state.BellOn && state.FeedCriterionOn);
    }

    // #2402 (security V31): the bell's switches are delivery choices for the bell alone, so no mail gate moves with one.
    // Every mail gate admits a state with every bell switch off exactly as it admits the same state with every one on.
    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void NoMailGate_ReadsABellSwitch(State state)
    {
        if (!(state.BellOn && state.FeedMatchesOn && state.FeedFollowedOn && state.FeedCriterionOn && state.NonTopMatchesOn))
            return;
        var allOn = Produce(state);
        var allOff = Produce(state with
        {
            BellOn = false,
            FeedMatchesOn = false,
            FeedFollowedOn = false,
            FeedCriterionOn = false,
            NonTopMatchesOn = false,
        });

        foreach (var gate in new[]
                 {
                     NotificationMail.TopMatch, NotificationMail.TopMatchReport, NotificationMail.StrongMatchReport,
                     NotificationMail.GoodMatchReport, NotificationMail.FollowedCompany, NotificationMail.CriterionAds,
                 })
            gate.IsSatisfiedBy(allOff).ShouldBe(gate.IsSatisfiedBy(allOn));
    }

    private static void ShouldAdmit(NotificationFeedGate gate, JobSeeker seeker, bool expected)
    {
        gate.IsSatisfiedBy(seeker).ShouldBe(expected);

        var applied = gate.Apply(new[] { seeker }.AsQueryable()).ToList();
        applied.Contains(seeker).ShouldBe(expected);
    }

    private static JobSeeker Produce(State state)
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;
        seeker.ApplyWatch(state.MatchConsent, fromHour: 1);
        seeker.ApplyMail(MailChoice.FollowedCompany, state.FollowMail, fromHour: 1);
        foreach (var mail in Enum.GetValues<MailChoice>().Where(mail => mail != MailChoice.FollowedCompany))
            if (Granted(state.MatchConsent) || !MailChoices.OfMatches.Contains(mail))
                seeker.ApplyMail(mail, state.OtherMails, fromHour: 5);
        seeker.SetNotificationFeedMatches(state.FeedMatchesOn, Later(12));
        seeker.SetNotificationFeedFollowedAds(state.FeedFollowedOn, Later(13));
        seeker.SetNotificationFeedCriterionAds(state.FeedCriterionOn, Later(14));
        seeker.SetNotificationFeed(state.BellOn, Later(15));
        seeker.SetNotificationFeedNonTopMatches(state.NonTopMatchesOn, Later(16));
        return seeker;
    }

    private static bool Granted(Lifecycle lifecycle) =>
        lifecycle is Lifecycle.Granted or Lifecycle.GrantedAgain;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));
}
