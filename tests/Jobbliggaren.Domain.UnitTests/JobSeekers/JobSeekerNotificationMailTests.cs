using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// ADR 0164 (#2107, #1665) — the Toppmatch mail, the whole report and the Strong matches in it, as switches on <see cref="JobSeeker"/>. Off is a pause stamped once and
/// kept while it stays off, on clears it, and the same state is a no-op. Each switch writes its own stamp
/// and nothing else: never a consent, a withdrawal, the cadence or another switch (security V3). The pause
/// of every notification mail was retired with #2413; the e-mail consent is in
/// <see cref="JobSeekerNotificationMailConsentTests"/>.
/// </summary>
public class JobSeekerNotificationMailTests
{
    public enum Setter
    {
        SetTopMatchMail,
        SetMatchSummaryMail,
        SetPeriodicReportMail,
    }

    public enum Consent
    {
        Match,
        FollowedCompany,
        NotificationMail,
    }

    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasEveryMailSwitchOn()
    {
        var prefs = NewSeeker().Preferences;

        prefs.TopMatchMailOffAt.ShouldBeNull();
        prefs.MatchSummaryMailOffAt.ShouldBeNull();
        prefs.PeriodicReportMailOffAt.ShouldBeNull();
    }

    [Theory]
    [InlineData(Setter.SetTopMatchMail)]
    [InlineData(Setter.SetMatchSummaryMail)]
    [InlineData(Setter.SetPeriodicReportMail)]
    public void EachMailSetter_OffFromOn_StampsTheClocksNowAndBumpsUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        var offClock = Later(2);

        Set(seeker, setter, on: false, offClock);

        Stamp(seeker.Preferences, setter).ShouldBe(offClock.UtcNow);
        seeker.UpdatedAt.ShouldBe(offClock.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetTopMatchMail)]
    [InlineData(Setter.SetMatchSummaryMail)]
    [InlineData(Setter.SetPeriodicReportMail)]
    public void EachMailSetter_OffWhileOff_KeepsTheFirstStampAndDoesNotBumpUpdatedAt(Setter setter)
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
    [InlineData(Setter.SetTopMatchMail)]
    [InlineData(Setter.SetMatchSummaryMail)]
    [InlineData(Setter.SetPeriodicReportMail)]
    public void EachMailSetter_OnFromOff_ClearsTheStampAndBumpsUpdatedAt(Setter setter)
    {
        var seeker = NewSeeker();
        Set(seeker, setter, on: false, Later(2));
        var onClock = Later(5);

        Set(seeker, setter, on: true, onClock);

        Stamp(seeker.Preferences, setter).ShouldBeNull();
        seeker.UpdatedAt.ShouldBe(onClock.UtcNow);
    }

    [Theory]
    [InlineData(Setter.SetTopMatchMail)]
    [InlineData(Setter.SetMatchSummaryMail)]
    [InlineData(Setter.SetPeriodicReportMail)]
    public void EachMailSetter_OnWhileOn_IsNoOpAndDoesNotBumpUpdatedAt(Setter setter)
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
    [InlineData(Setter.SetTopMatchMail)]
    [InlineData(Setter.SetMatchSummaryMail)]
    [InlineData(Setter.SetPeriodicReportMail)]
    public void EachMailSetter_OffAgainAfterSwitchingBackOn_TakesANewStamp(Setter setter)
    {
        var seeker = NewSeeker();
        Set(seeker, setter, on: false, Later(2));
        Set(seeker, setter, on: true, Later(3));
        var secondOff = Later(7);

        Set(seeker, setter, on: false, secondOff);

        Stamp(seeker.Preferences, setter).ShouldBe(secondOff.UtcNow);
    }

    public static TheoryData<Setter, bool, Lifecycle, bool> EverySetterDirectionAndBeforeState()
    {
        var cases = new TheoryData<Setter, bool, Lifecycle, bool>();
        foreach (var setter in Enum.GetValues<Setter>())
            foreach (var on in new[] { false, true })
                foreach (var consents in Enum.GetValues<Lifecycle>())
                    foreach (var otherSwitchesOff in new[] { false, true })
                        cases.Add(setter, on, consents, otherSwitchesOff);
        return cases;
    }

    // The two consents the report ends are off here and in JobSeekerWatchMailConsentsTests.
    [Theory]
    [MemberData(nameof(EverySetterDirectionAndBeforeState))]
    public void EachMailSetter_InEitherDirection_WritesItsOwnStampAndNothingElse(
        Setter setter, bool on, Lifecycle consents, bool otherSwitchesOff)
    {
        var seeker = NewSeeker();
        Apply(consents, seeker.UpdateNotificationConsent, fromHour: 1);
        Apply(consents, seeker.UpdateNotificationMailConsent, fromHour: 7);
        Apply(consents, seeker.UpdateGoodMatchReportMail, fromHour: 7);
        Apply(consents, seeker.UpdateTopMatchReportMail, fromHour: 7);
        seeker.SetDigestCadence(DigestCadence.Daily, Later(10)).IsSuccess.ShouldBeTrue();
        foreach (var other in Enum.GetValues<Setter>().Where(other => other != setter))
            Set(seeker, other, on: !otherSwitchesOff, Later(11 + (int)other));
        if (on)
            Set(seeker, setter, on: false, Later(11 + (int)setter));
        var before = seeker.Preferences;
        var actClock = Later(20);

        Set(seeker, setter, on, actClock);

        seeker.Preferences.ShouldBe(
            WithStamp(before, setter, on ? null : actClock.UtcNow),
            "a mail switch writes its own stamp and no choice (security V3)");
    }

    public static TheoryData<Consent, Lifecycle> EveryConsentAndLifecycleState()
    {
        var cases = new TheoryData<Consent, Lifecycle>();
        foreach (var consent in Enum.GetValues<Consent>())
            foreach (var lifecycle in Enum.GetValues<Lifecycle>())
                cases.Add(consent, lifecycle);
        return cases;
    }

    // D6: a re-grant of the e-mail consent brings back the mail types as the user left them.
    [Theory]
    [MemberData(nameof(EveryConsentAndLifecycleState))]
    public void EveryConsentUpdate_FromEveryLifecycleState_KeepsEveryPausedMailSwitchPaused(
        Consent consent, Lifecycle before)
    {
        var seeker = NewSeeker();
        Action<bool, IDateTimeProvider> update = consent switch
        {
            Consent.Match => seeker.UpdateNotificationConsent,
            Consent.FollowedCompany => (enabled, clock) => seeker.UpdateFollowedCompanyNotificationConsent(enabled, clock),
            Consent.NotificationMail => (enabled, clock) => seeker.UpdateNotificationMailConsent(enabled, clock),
            _ => throw new ArgumentOutOfRangeException(nameof(consent), consent, null),
        };
        if (consent == Consent.FollowedCompany)
            seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        Apply(before, update, fromHour: 1);
        foreach (var setter in Enum.GetValues<Setter>())
            Set(seeker, setter, on: false, Later(8 + (int)setter));
        var stampsBefore = Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ToList();

        update(before is not (Lifecycle.Granted or Lifecycle.GrantedAgain), Later(12));

        Enum.GetValues<Setter>().Select(setter => Stamp(seeker.Preferences, setter)).ShouldBe(stampsBefore);
    }

    private static void Set(JobSeeker seeker, Setter setter, bool on, IDateTimeProvider clock)
    {
        Action<bool, IDateTimeProvider> set = setter switch
        {
            Setter.SetTopMatchMail => seeker.SetTopMatchMail,
            Setter.SetMatchSummaryMail => seeker.SetMatchSummaryMail,
            Setter.SetPeriodicReportMail => (value, at) => seeker.SetPeriodicReportMail(value, at),
            _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
        };
        set(on, clock);
    }

    private static DateTimeOffset? Stamp(Preferences preferences, Setter setter) => setter switch
    {
        Setter.SetTopMatchMail => preferences.TopMatchMailOffAt,
        Setter.SetMatchSummaryMail => preferences.MatchSummaryMailOffAt,
        Setter.SetPeriodicReportMail => preferences.PeriodicReportMailOffAt,
        _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
    };

    private static Preferences WithStamp(Preferences preferences, Setter setter, DateTimeOffset? stamp) => setter switch
    {
        Setter.SetTopMatchMail => preferences with { TopMatchMailOffAt = stamp },
        Setter.SetMatchSummaryMail => preferences with { MatchSummaryMailOffAt = stamp },
        Setter.SetPeriodicReportMail => preferences with { PeriodicReportMailOffAt = stamp },
        _ => throw new ArgumentOutOfRangeException(nameof(setter), setter, null),
    };
}
