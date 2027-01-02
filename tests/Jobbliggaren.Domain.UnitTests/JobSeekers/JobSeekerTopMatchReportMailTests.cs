using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// #1665 — the choice to have Top matches listed in the report, on <see cref="JobSeeker"/>: off from the start, stamped
/// anew by every "on" after an "off" (the stamp is the lower bound of what may be listed), and separate from every other
/// control but one: a new e-mail consent, given under the text that names Top matches in the report, turns it on too.
/// </summary>
public class JobSeekerTopMatchReportMailTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasTheChoiceOff()
    {
        var prefs = NewSeeker().Preferences;

        prefs.TopMatchReportMailEnabled.ShouldBeFalse();
        prefs.TopMatchReportMailAt.ShouldBeNull();
        prefs.TopMatchReportMailWithdrawnAt.ShouldBeNull();
    }

    // The lifecycle runs from hour 1 (grant 1, withdrawal 2, second grant 3) and the act is at hour 8.
    [Theory]
    [InlineData(Lifecycle.NeverGranted, false, null, null)]
    [InlineData(Lifecycle.NeverGranted, true, 8, null)]
    [InlineData(Lifecycle.Granted, false, 1, 8)]
    [InlineData(Lifecycle.Granted, true, 1, null)]
    [InlineData(Lifecycle.Withdrawn, false, 1, 2)]
    [InlineData(Lifecycle.Withdrawn, true, 8, null)]
    [InlineData(Lifecycle.GrantedAgain, false, 3, 8)]
    [InlineData(Lifecycle.GrantedAgain, true, 3, null)]
    public void UpdateTopMatchReportMail_FromEveryLifecycleState_StampsEachGrantAnewAndEachWithdrawalOnce(
        Lifecycle before, bool enabled, int? consentAtHour, int? withdrawnAtHour)
    {
        var seeker = NewSeeker();
        Apply(before, seeker.UpdateTopMatchReportMail, fromHour: 1);
        var act = Later(8);

        seeker.UpdateTopMatchReportMail(enabled, act);

        static DateTimeOffset? At(int? hour) => hour is { } h ? Later(h).UtcNow : null;
        var prefs = seeker.Preferences;
        prefs.TopMatchReportMailEnabled.ShouldBe(enabled);
        prefs.TopMatchReportMailAt.ShouldBe(At(consentAtHour));
        prefs.TopMatchReportMailWithdrawnAt.ShouldBe(At(withdrawnAtHour));
        seeker.UpdatedAt.ShouldBe(act.UtcNow);
    }

    public static TheoryData<Lifecycle, bool, bool> EveryLifecycleDirectionAndOtherState()
    {
        var cases = new TheoryData<Lifecycle, bool, bool>();
        foreach (var before in Enum.GetValues<Lifecycle>())
            foreach (var enabled in new[] { false, true })
                foreach (var othersOn in new[] { false, true })
                    cases.Add(before, enabled, othersOn);
        return cases;
    }

    [Theory]
    [MemberData(nameof(EveryLifecycleDirectionAndOtherState))]
    public void UpdateTopMatchReportMail_InEitherDirection_WritesItsOwnThreeKeysAndNothingElse(
        Lifecycle before, bool enabled, bool othersOn)
    {
        var seeker = NewSeeker();
        SetEveryOther(seeker, on: !othersOn, Later(1));
        SetEveryOther(seeker, on: othersOn, Later(2));
        Apply(before, seeker.UpdateTopMatchReportMail, fromHour: 4);
        var prefsBefore = seeker.Preferences;

        seeker.UpdateTopMatchReportMail(enabled, Later(10));

        var after = seeker.Preferences;
        after.ShouldBe(prefsBefore with
        {
            TopMatchReportMailEnabled = after.TopMatchReportMailEnabled,
            TopMatchReportMailAt = after.TopMatchReportMailAt,
            TopMatchReportMailWithdrawnAt = after.TopMatchReportMailWithdrawnAt,
        });
    }

    [Theory]
    [MemberData(nameof(EveryLifecycleDirectionAndOtherState))]
    public void EveryOtherControl_InEitherDirection_LeavesTheChoiceAlone(Lifecycle before, bool on, bool startOn)
    {
        var seeker = NewSeeker();
        Apply(before, seeker.UpdateTopMatchReportMail, fromHour: 1);
        SetEveryOther(seeker, startOn, Later(5));
        var prefsBefore = seeker.Preferences;

        SetEveryOther(seeker, on, Later(6));

        var after = seeker.Preferences;
        after.TopMatchReportMailEnabled.ShouldBe(prefsBefore.TopMatchReportMailEnabled);
        after.TopMatchReportMailAt.ShouldBe(prefsBefore.TopMatchReportMailAt);
        after.TopMatchReportMailWithdrawnAt.ShouldBe(prefsBefore.TopMatchReportMailWithdrawnAt);
    }

    // The first yes to e-mail, under the text that says Top matches come in the report.
    [Fact]
    public void GrantCoveringTheReport_FirstGrant_TurnsBothOnWithTheSameStamp()
    {
        var seeker = NewSeeker();
        var grant = Later(1);

        seeker.GrantNotificationMailConsentCoveringTheReport(grant).Top.ShouldBeTrue();

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentAt.ShouldBe(grant.UtcNow);
        prefs.TopMatchReportMailEnabled.ShouldBeTrue();
        prefs.TopMatchReportMailAt.ShouldBe(grant.UtcNow);
        prefs.TopMatchReportMailWithdrawnAt.ShouldBeNull();
        seeker.UpdatedAt.ShouldBe(grant.UtcNow);
    }

    // The account that consented to e-mail under the earlier text. Its repeated yes says nothing about Top matches.
    [Fact]
    public void GrantCoveringTheReport_WhenEmailWasAlreadyOn_LeavesTheChoiceOff()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        var before = seeker.Preferences;

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(3)).Top.ShouldBeFalse();

        seeker.Preferences.ShouldBe(before);
    }

    [Fact]
    public void GrantCoveringTheReport_WhenAnEarlierConsentWasWithdrawn_TurnsTheChoiceOn()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: false, Later(2));

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(3)).Top.ShouldBeTrue();

        seeker.Preferences.TopMatchReportMailEnabled.ShouldBeTrue();
        seeker.Preferences.TopMatchReportMailAt.ShouldBe(Later(3).UtcNow);
        seeker.Preferences.NotificationMailConsentAt.ShouldBe(Later(1).UtcNow, "the e-mail consent keeps its first grant");
    }

    // Major: who has turned the Top matches off themself is never turned on again by the e-mail switch.
    [Fact]
    public void GrantCoveringTheReport_WhenTheUserTurnedTheChoiceOff_NeverTurnsItOnAgain()
    {
        var seeker = NewSeeker();
        seeker.GrantNotificationMailConsentCoveringTheReport(Later(1));
        seeker.UpdateTopMatchReportMail(enabled: false, Later(2));
        seeker.UpdateNotificationMailConsent(enabled: false, Later(3));

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(4))
            .ShouldBe(new ReportMatchesTurnedOn(Top: false, Good: true), "a no to one is no answer about the other");

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.TopMatchReportMailEnabled.ShouldBeFalse();
        prefs.TopMatchReportMailAt.ShouldBe(Later(1).UtcNow);
        prefs.TopMatchReportMailWithdrawnAt.ShouldBe(Later(2).UtcNow);
    }

    // The mails sent right away and the list in the report are two choices.
    [Fact]
    public void GrantCoveringTheReport_WithTheToppmatchMailOff_TurnsTheChoiceOnAndLeavesThatMailOff()
    {
        var seeker = NewSeeker();
        seeker.SetTopMatchMail(on: false, Later(1));

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(2)).Top.ShouldBeTrue();

        seeker.Preferences.TopMatchReportMailAt.ShouldBe(Later(2).UtcNow);
        seeker.Preferences.TopMatchMailOffAt.ShouldBe(Later(1).UtcNow);
    }

    // The actor is an account that turned the matches in the report off while one switch covered them all.
    [Fact]
    public void GrantCoveringTheReport_WhenTheMatchesWereTurnedOffAndTheChoiceNeverMade_LeavesItOff()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.SetMatchSummaryMail(on: false, Later(2));
        seeker.UpdateNotificationMailConsent(enabled: false, Later(3));

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(4)).Top.ShouldBeFalse();

        seeker.Preferences.NotificationMailConsentEnabled.ShouldBeTrue();
        seeker.Preferences.TopMatchReportMailEnabled.ShouldBeFalse();
        seeker.Preferences.TopMatchReportMailAt.ShouldBeNull();
    }

    // The stamp moves, so what was stored while e-mail was off is not listed afterwards.
    [Fact]
    public void GrantCoveringTheReport_WhenTheChoiceStoodOnWhileEmailWasOff_StampsItAnew()
    {
        var seeker = NewSeeker();
        seeker.GrantNotificationMailConsentCoveringTheReport(Later(1));
        seeker.UpdateNotificationMailConsent(enabled: false, Later(2));
        seeker.Preferences.TopMatchReportMailEnabled.ShouldBeTrue("the off direction never touches the choice");

        seeker.GrantNotificationMailConsentCoveringTheReport(Later(3)).Top.ShouldBeTrue();

        seeker.Preferences.TopMatchReportMailEnabled.ShouldBeTrue();
        seeker.Preferences.TopMatchReportMailAt.ShouldBe(Later(3).UtcNow);
    }

    [Theory]
    [MemberData(nameof(EveryLifecycleDirectionAndOtherState))]
    public void GrantCoveringTheReport_FromEveryState_WritesTheConsentAndTheChoicesAndNothingElse(
        Lifecycle before, bool mailWasOn, bool othersOn)
    {
        var seeker = NewSeeker();
        SetEveryOther(seeker, othersOn, Later(1));
        Apply(before, seeker.UpdateTopMatchReportMail, fromHour: 2);
        seeker.UpdateNotificationMailConsent(mailWasOn, Later(6));
        var prefsBefore = seeker.Preferences;

        var turnedOn = seeker.GrantNotificationMailConsentCoveringTheReport(Later(10));

        turnedOn.Good.ShouldBe(!mailWasOn && othersOn);
        turnedOn.Top.ShouldBe(!mailWasOn && before switch
        {
            Lifecycle.NeverGranted => othersOn,
            Lifecycle.Withdrawn => false,
            _ => true,
        }, "the matches in the report are among the others, and off they keep a choice never made off");
        var after = seeker.Preferences;
        after.NotificationMailConsentEnabled.ShouldBeTrue();
        var expected = prefsBefore with
        {
            NotificationMailConsentEnabled = true,
            NotificationMailConsentAt = after.NotificationMailConsentAt,
            NotificationMailConsentWithdrawnAt = null,
        };
        if (turnedOn.Good)
        {
            expected = expected with
            {
                GoodMatchReportMailEnabled = true,
                GoodMatchReportMailAt = Later(10).UtcNow,
                GoodMatchReportMailWithdrawnAt = null,
            };
        }

        if (turnedOn.Top)
        {
            expected = expected with
            {
                TopMatchReportMailEnabled = true,
                TopMatchReportMailAt = Later(10).UtcNow,
                TopMatchReportMailWithdrawnAt = null,
            };
        }

        after.ShouldBe(expected);
    }

    private static void SetEveryOther(JobSeeker seeker, bool on, IDateTimeProvider clock)
    {
        seeker.UpdateNotificationConsent(on, clock);
        seeker.UpdateNotificationMailConsent(on, clock);
        seeker.SetPeriodicReportMail(on, clock);
        seeker.UpdateFollowedCompanyNotificationConsent(on, clock).IsSuccess.ShouldBeTrue();
        seeker.UpdateCriterionAdMailConsent(on, clock).IsSuccess.ShouldBeTrue();
        seeker.UpdateGoodMatchReportMail(on, clock);
        seeker.SetTopMatchMail(on, clock);
        seeker.SetMatchSummaryMail(on, clock);
        seeker.SetDigestCadence(on ? DigestCadence.Weekly : DigestCadence.Daily, clock).IsSuccess.ShouldBeTrue();
        seeker.SetNotificationFeed(on, clock);
        seeker.SetNotificationFeedMatches(on, clock);
        seeker.SetNotificationFeedFollowedAds(on, clock);
        seeker.SetNotificationFeedCriterionAds(on, clock);
        seeker.SetNotificationFeedNonTopMatches(on, clock);
        seeker.SetJuniorQuickLink(on, clock);
    }
}
