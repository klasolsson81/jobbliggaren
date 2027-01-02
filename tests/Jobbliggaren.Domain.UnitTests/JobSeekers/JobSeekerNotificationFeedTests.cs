using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// #2130 (ADR 0162, PR 2), #1663 PR 3 (ADR 0175 D8) and #2402 — the five in-app switches on <see cref="JobSeeker"/>:
/// whether the bell shows at all, whether new matches, new ads from followed companies and new ads from a
/// Branschbevakning reach it, and whether Good and Strong matches do. Off is stamped once and kept while it stays off, on
/// clears it, and the same state is a no-op. Each switch writes its own stamp and nothing else: never a consent, a
/// withdrawal, a mail choice, the cadence or another switch (security V3, V29), because a switch for what reaches the
/// bell is a delivery choice, never a consent. No consent update, a mail's included (ADR 0217), writes a bell switch.
/// </summary>
public class JobSeekerNotificationFeedTests
{
    public enum Setter
    {
        SetNotificationFeedMatches,
        SetNotificationFeedFollowedAds,
        SetNotificationFeedCriterionAds,
        SetNotificationFeed,
        SetNotificationFeedNonTopMatches,
    }

    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasEveryBellSwitchOn()
    {
        var prefs = NewSeeker().Preferences;

        prefs.NotificationFeedMatchesOffAt.ShouldBeNull();
        prefs.NotificationFeedFollowedAdsOffAt.ShouldBeNull();
        prefs.NotificationFeedCriterionAdsOffAt.ShouldBeNull();
        prefs.NotificationFeedOffAt.ShouldBeNull();
        prefs.NotificationFeedNonTopMatchesOffAt.ShouldBeNull();
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OffFromOn_StampsTheClocksNowAndBumpsUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        var offClock = Later(2);

        Set(seeker, setter, on: false, offClock);

        Stamp(seeker.Preferences, setter).ShouldBe(offClock.UtcNow);
        seeker.UpdatedAt.ShouldBe(offClock.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OffWhileOff_KeepsTheFirstStampAndDoesNotBumpUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        var firstOff = Later(2);
        Set(seeker, setter, on: false, firstOff);
        var preferencesBefore = seeker.Preferences;

        Set(seeker, setter, on: false, Later(7));

        Stamp(seeker.Preferences, setter).ShouldBe(firstOff.UtcNow);
        seeker.Preferences.ShouldBeSameAs(preferencesBefore);
        seeker.UpdatedAt.ShouldBe(firstOff.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OnFromOff_ClearsTheStampAndBumpsUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        Set(seeker, setter, on: false, Later(2));
        var onClock = Later(5);

        Set(seeker, setter, on: true, onClock);

        Stamp(seeker.Preferences, setter).ShouldBeNull();
        seeker.UpdatedAt.ShouldBe(onClock.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OnWhileOn_IsNoOpAndDoesNotBumpUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        var preferencesBefore = seeker.Preferences;
        var updatedBefore = seeker.UpdatedAt;

        Set(seeker, setter, on: true, Later(7));

        Stamp(seeker.Preferences, setter).ShouldBeNull();
        seeker.Preferences.ShouldBeSameAs(preferencesBefore);
        seeker.UpdatedAt.ShouldBe(updatedBefore);
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OffAgainAfterSwitchingBackOn_TakesANewStamp(Setter setter)
    {
        var seeker = NewSeeker();
        Set(seeker, setter, on: false, Later(2));
        Set(seeker, setter, on: true, Later(3));
        var secondOff = Later(7);

        Set(seeker, setter, on: false, secondOff);

        Stamp(seeker.Preferences, setter).ShouldBe(secondOff.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetNotificationFeedMatches)]
    [InlineData(Setter.SetNotificationFeedFollowedAds)]
    [InlineData(Setter.SetNotificationFeedCriterionAds)]
    [InlineData(Setter.SetNotificationFeed)]
    [InlineData(Setter.SetNotificationFeedNonTopMatches)]
    public void EachSetter_OnAfterOff_GrantsNoConsent(Setter setter)
    {
        var seeker = NewSeeker();
        Set(seeker, setter, on: false, Later(1));

        Set(seeker, setter, on: true, Later(2));

        var prefs = seeker.Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        prefs.NotificationConsentAt.ShouldBeNull();
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        prefs.FollowedCompanyNotificationConsentAt.ShouldBeNull();
    }

    [Fact]
    public void EverySetter_Off_StampsNoWithdrawalOfEitherConsent()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.SetMail(MailChoice.FollowedCompany, on: true, Later(2));

        seeker.SetNotificationFeedMatches(on: false, Later(3));
        seeker.SetNotificationFeedFollowedAds(on: false, Later(4));
        seeker.SetNotificationFeedCriterionAds(on: false, Later(5));
        seeker.SetNotificationFeed(on: false, Later(6));
        seeker.SetNotificationFeedNonTopMatches(on: false, Later(7));

        var prefs = seeker.Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        prefs.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBeNull();
    }

    public static TheoryData<Setter, bool, Lifecycle, bool> EverySetterDirectionAndBeforeState()
    {
        var cases = new TheoryData<Setter, bool, Lifecycle, bool>();
        foreach (var setter in Enum.GetValues<Setter>())
            foreach (var on in new[] { false, true })
                foreach (var consents in Enum.GetValues<Lifecycle>())
                    foreach (var otherStateOff in new[] { false, true })
                        cases.Add(setter, on, consents, otherStateOff);
        return cases;
    }

    [Theory]
    [MemberData(nameof(EverySetterDirectionAndBeforeState))]
    public void EachSetter_InEitherDirection_WritesItsOwnStampAndNothingElse(
        Setter setter, bool on, Lifecycle consents, bool otherStateOff)
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(consents, fromHour: 1);
        seeker.ApplyMail(MailChoice.FollowedCompany, consents, fromHour: 1);
        seeker.SetDigestCadence(DigestCadence.Daily, Later(10)).IsSuccess.ShouldBeTrue();
        // Every other switch the user owns is in the "other" state: the mails that can be on, and the other bell types.
        foreach (var mail in Enum.GetValues<MailChoice>().Where(mail => mail != MailChoice.FollowedCompany))
            if (otherStateOff || !MailChoices.OfMatches.Contains(mail) || NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker))
                seeker.SetMail(mail, on: !otherStateOff, Later(10));
        foreach (var other in Enum.GetValues<Setter>().Where(other => other != setter))
            Set(seeker, other, on: !otherStateOff, Later(11 + (int)other));
        if (on)
            Set(seeker, setter, on: false, Later(11 + (int)setter));
        var before = seeker.Preferences;
        var actClock = Later(20);

        Set(seeker, setter, on, actClock);

        seeker.Preferences.ShouldBe(
            WithStamp(before, setter, on ? null : actClock.UtcNow),
            "a bell switch writes its own stamp and nothing else (security V3)");
    }

    // A null mail is the watch.
    public static TheoryData<MailChoice?, Lifecycle> EveryConsentAndLifecycleState()
    {
        var cases = new TheoryData<MailChoice?, Lifecycle>();
        foreach (var lifecycle in Enum.GetValues<Lifecycle>())
        {
            cases.Add(null, lifecycle);
            foreach (var mail in Enum.GetValues<MailChoice>())
                cases.Add(mail, lifecycle);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(EveryConsentAndLifecycleState))]
    public void EveryConsentUpdate_FromEveryLifecycleState_KeepsEveryOffBellSwitchOff(MailChoice? mail, Lifecycle before)
    {
        var seeker = NewSeeker();
        Action<bool, IDateTimeProvider> update = mail is { } choice
            ? (on, clock) => seeker.SetMail(choice, on, clock)
            : (enabled, clock) => seeker.UpdateNotificationConsent(enabled, clock);
        if (mail is not null)
            seeker.UpdateNotificationConsent(enabled: true, BaseClock);
        Apply(before, update, fromHour: 1);
        foreach (var setter in Enum.GetValues<Setter>())
            Set(seeker, setter, on: false, Later(8 + (int)setter));
        var stampsBefore = Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ToList();

        update(before is not (Lifecycle.Granted or Lifecycle.GrantedAgain), Later(16));

        Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ShouldBe(stampsBefore);
    }

    // The act that gives the watch with a mail writes two consents, and still no bell switch.
    [Fact]
    public void AMailThatGivesTheWatch_AndTheWatchThatEndsTheMail_LeaveEveryBellStampAlone()
    {
        var seeker = NewSeeker();
        foreach (var setter in Enum.GetValues<Setter>())
            Set(seeker, setter, on: false, Later(1));
        var stamps = Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ToList();

        seeker.TurnMailOn([MailChoice.TopMatch], grantsWatch: true, Later(4)).Value.ShouldBeTrue();
        seeker.UpdateNotificationConsent(enabled: false, Later(7)).ShouldBe([MailChoice.TopMatch]);

        Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ShouldBe(stamps);
    }

    private static void Set(JobSeeker seeker, Setter setter, bool on, IDateTimeProvider clock)
    {
        Action<bool, IDateTimeProvider> set = setter switch
        {
            Setter.SetNotificationFeedMatches => seeker.SetNotificationFeedMatches,
            Setter.SetNotificationFeedFollowedAds => seeker.SetNotificationFeedFollowedAds,
            Setter.SetNotificationFeedCriterionAds => seeker.SetNotificationFeedCriterionAds,
            Setter.SetNotificationFeed => seeker.SetNotificationFeed,
            Setter.SetNotificationFeedNonTopMatches => seeker.SetNotificationFeedNonTopMatches,
            _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
        };
        set(on, clock);
    }

    private static DateTimeOffset? Stamp(Preferences preferences, Setter setter) => setter switch
    {
        Setter.SetNotificationFeedMatches => preferences.NotificationFeedMatchesOffAt,
        Setter.SetNotificationFeedFollowedAds => preferences.NotificationFeedFollowedAdsOffAt,
        Setter.SetNotificationFeedCriterionAds => preferences.NotificationFeedCriterionAdsOffAt,
        Setter.SetNotificationFeed => preferences.NotificationFeedOffAt,
        Setter.SetNotificationFeedNonTopMatches => preferences.NotificationFeedNonTopMatchesOffAt,
        _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
    };

    private static Preferences WithStamp(Preferences preferences, Setter setter, DateTimeOffset? stamp) => setter switch
    {
        Setter.SetNotificationFeedMatches => preferences with { NotificationFeedMatchesOffAt = stamp },
        Setter.SetNotificationFeedFollowedAds => preferences with { NotificationFeedFollowedAdsOffAt = stamp },
        Setter.SetNotificationFeedCriterionAds => preferences with { NotificationFeedCriterionAdsOffAt = stamp },
        Setter.SetNotificationFeed => preferences with { NotificationFeedOffAt = stamp },
        Setter.SetNotificationFeedNonTopMatches => preferences with { NotificationFeedNonTopMatchesOffAt = stamp },
        _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
    };
}
