using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// #1665 (K1, K3) — the Branschbevakning mail consent on <see cref="JobSeeker"/>: off from the start, stamped anew by
/// every grant after an "off" (the stamp is the lower bound of what may be mailed), and separate from every control but the
/// e-mail consent and the report, which end it (<see cref="JobSeekerWatchMailConsentsTests"/>).
/// </summary>
public class JobSeekerCriterionAdMailConsentTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    // With the e-mail consent on, which the consent under test needs.
    private static JobSeeker NewSeeker()
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        return seeker;
    }

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasNoConsent()
    {
        var prefs = NewSeeker().Preferences;

        prefs.CriterionAdMailConsentEnabled.ShouldBeFalse();
        prefs.CriterionAdMailConsentAt.ShouldBeNull();
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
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
    public void UpdateCriterionAdMailConsent_FromEveryLifecycleState_StampsEachGrantAnewAndEachWithdrawalOnce(
        Lifecycle before, bool enabled, int? consentAtHour, int? withdrawnAtHour)
    {
        var seeker = NewSeeker();
        Apply(before, seeker.UpdateCriterionAdMailConsent, fromHour: 1);
        var act = Later(8);

        seeker.UpdateCriterionAdMailConsent(enabled, act).IsSuccess.ShouldBeTrue();

        static DateTimeOffset? At(int? hour) => hour is { } h ? Later(h).UtcNow : null;
        var prefs = seeker.Preferences;
        prefs.CriterionAdMailConsentEnabled.ShouldBe(enabled);
        prefs.CriterionAdMailConsentAt.ShouldBe(At(consentAtHour));
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBe(At(withdrawnAtHour));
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
    public void UpdateCriterionAdMailConsent_InEitherDirection_WritesItsOwnThreeKeysAndNothingElse(
        Lifecycle before, bool enabled, bool othersOn)
    {
        var seeker = NewSeeker();
        SetEveryOther(seeker, on: !othersOn, Later(1));
        SetEveryOther(seeker, on: othersOn, Later(2));
        Apply(before, seeker.UpdateCriterionAdMailConsent, fromHour: 4);
        var prefsBefore = seeker.Preferences;

        seeker.UpdateCriterionAdMailConsent(enabled, Later(10)).IsSuccess.ShouldBeTrue();

        var after = seeker.Preferences;
        after.ShouldBe(prefsBefore with
        {
            CriterionAdMailConsentEnabled = after.CriterionAdMailConsentEnabled,
            CriterionAdMailConsentAt = after.CriterionAdMailConsentAt,
            CriterionAdMailConsentWithdrawnAt = after.CriterionAdMailConsentWithdrawnAt,
        });
    }

    [Theory]
    [MemberData(nameof(EveryLifecycleDirectionAndOtherState))]
    public void EveryOtherControl_InEitherDirection_LeavesTheConsentAlone(Lifecycle before, bool on, bool startOn)
    {
        var seeker = NewSeeker();
        Apply(before, seeker.UpdateCriterionAdMailConsent, fromHour: 1);
        SetEveryOther(seeker, startOn, Later(5));
        var prefsBefore = seeker.Preferences;

        SetEveryOther(seeker, on, Later(6));

        var after = seeker.Preferences;
        after.CriterionAdMailConsentEnabled.ShouldBe(prefsBefore.CriterionAdMailConsentEnabled);
        after.CriterionAdMailConsentAt.ShouldBe(prefsBefore.CriterionAdMailConsentAt);
        after.CriterionAdMailConsentWithdrawnAt.ShouldBe(prefsBefore.CriterionAdMailConsentWithdrawnAt);
    }

    private static void SetEveryOther(JobSeeker seeker, bool on, IDateTimeProvider clock)
    {
        seeker.UpdateNotificationConsent(on, clock);
        seeker.UpdateFollowedCompanyNotificationConsent(on, clock);
        seeker.UpdateGoodMatchReportMail(on, clock);
        seeker.UpdateTopMatchReportMail(on, clock);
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
