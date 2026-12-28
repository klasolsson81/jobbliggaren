using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// #2413 — the e-mail consent on <see cref="JobSeeker"/>: its Art. 7(1) grant stamped once, its Art. 7(3) withdrawal
/// stamped only from a granted state, and its separation from every other control. It writes its own flag and pair and
/// nothing else, and no other control writes them. The carry-over stamp is written by migration
/// 20261215075944 alone; its untouched survival of a later grant or withdrawal is pinned against Postgres in
/// <c>NotificationMailConsentCarriedOverTests</c>.
/// </summary>
public class JobSeekerNotificationMailConsentTests
{
    public enum OtherControl
    {
        MatchConsent,
        FollowedCompanyConsent,
        CriterionAdMailConsent,
        GoodMatchReportMail,
        TopMatchReportMail,
        TopMatchMail,
        MatchSummaryMail,
        DigestCadence,
        NotificationFeed,
        NotificationFeedMatches,
        NotificationFeedFollowedAds,
        NotificationFeedCriterionAds,
        NotificationFeedNonTopMatches,
        JuniorQuickLink,
    }

    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasNoMailConsent()
    {
        var prefs = NewSeeker().Preferences;

        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBeNull();
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        prefs.NotificationMailConsentCarriedOverAt.ShouldBeNull();
    }

    [Fact]
    public void UpdateNotificationMailConsent_FirstGrant_StampsConsentAtAndSetsTheFlag()
    {
        var seeker = NewSeeker();
        var grant = Later(1);

        seeker.UpdateNotificationMailConsent(enabled: true, grant);

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentAt.ShouldBe(grant.UtcNow);
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        seeker.UpdatedAt.ShouldBe(grant.UtcNow);
    }

    [Fact]
    public void UpdateNotificationMailConsent_SecondGrant_DoesNotRestampConsentAt()
    {
        var seeker = NewSeeker();
        var firstGrant = Later(1);
        seeker.UpdateNotificationMailConsent(enabled: true, firstGrant);

        seeker.UpdateNotificationMailConsent(enabled: true, Later(3));

        seeker.Preferences.NotificationMailConsentAt.ShouldBe(firstGrant.UtcNow);
        seeker.Preferences.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        seeker.Preferences.NotificationMailConsentEnabled.ShouldBeTrue();
    }

    [Fact]
    public void UpdateNotificationMailConsent_WithdrawFromGranted_StampsWithdrawnAtAndKeepsConsentAt()
    {
        var seeker = NewSeeker();
        var grant = Later(1);
        seeker.UpdateNotificationMailConsent(enabled: true, grant);
        var withdrawal = Later(4);

        seeker.UpdateNotificationMailConsent(enabled: false, withdrawal);

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBe(grant.UtcNow);
        prefs.NotificationMailConsentWithdrawnAt.ShouldBe(withdrawal.UtcNow);
        seeker.UpdatedAt.ShouldBe(withdrawal.UtcNow);
    }

    [Fact]
    public void UpdateNotificationMailConsent_WithdrawWhenNeverGranted_StampsNoWithdrawal()
    {
        var seeker = NewSeeker();

        seeker.UpdateNotificationMailConsent(enabled: false, Later(1));

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBeNull();
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public void UpdateNotificationMailConsent_WithdrawWhenAlreadyWithdrawn_KeepsTheFirstWithdrawnAt()
    {
        var seeker = NewSeeker();
        var grant = Later(1);
        var withdrawal = Later(4);
        seeker.UpdateNotificationMailConsent(enabled: true, grant);
        seeker.UpdateNotificationMailConsent(enabled: false, withdrawal);

        seeker.UpdateNotificationMailConsent(enabled: false, Later(9));

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBe(grant.UtcNow);
        prefs.NotificationMailConsentWithdrawnAt.ShouldBe(withdrawal.UtcNow);
    }

    [Fact]
    public void UpdateNotificationMailConsent_RegrantAfterWithdrawal_ClearsWithdrawnAtAndKeepsTheFirstConsentAt()
    {
        var seeker = NewSeeker();
        var firstGrant = Later(1);
        seeker.UpdateNotificationMailConsent(enabled: true, firstGrant);
        seeker.UpdateNotificationMailConsent(enabled: false, Later(4));

        seeker.UpdateNotificationMailConsent(enabled: true, Later(8));

        var prefs = seeker.Preferences;
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        prefs.NotificationMailConsentAt.ShouldBe(firstGrant.UtcNow);
    }

    public static TheoryData<Lifecycle, bool> EveryLifecycleStateAndDirection()
    {
        var cases = new TheoryData<Lifecycle, bool>();
        foreach (var lifecycle in Enum.GetValues<Lifecycle>())
            foreach (var enabled in new[] { false, true })
                cases.Add(lifecycle, enabled);
        return cases;
    }

    [Theory]
    [MemberData(nameof(EveryLifecycleStateAndDirection))]
    public void UpdateNotificationMailConsent_FromEveryLifecycleState_NeverWritesTheCarryOverStamp(
        Lifecycle before, bool enabled)
    {
        var seeker = NewSeeker();
        Apply(before, seeker.UpdateNotificationMailConsent, fromHour: 1);

        seeker.UpdateNotificationMailConsent(enabled, Later(8));

        seeker.Preferences.NotificationMailConsentCarriedOverAt.ShouldBeNull();
    }

    public static TheoryData<bool, Lifecycle, bool> EveryDirectionMailLifecycleAndOtherState()
    {
        var cases = new TheoryData<bool, Lifecycle, bool>();
        foreach (var enabled in new[] { false, true })
            foreach (var before in Enum.GetValues<Lifecycle>())
                foreach (var otherStateOff in new[] { false, true })
                    cases.Add(enabled, before, otherStateOff);
        return cases;
    }

    // T5 (#2413 D11): the e-mail consent writes its own triple and nothing else, in either direction, from every
    // lifecycle state, with every other control in either state. The two exceptions are of #1665: the grant under the text
    // that names the report's matches, a method of its own in JobSeekerGoodMatchReportMailTests and its Top twin, and the
    // two consents that end with it, which are off here and in JobSeekerWatchMailConsentsTests.
    [Theory]
    [MemberData(nameof(EveryDirectionMailLifecycleAndOtherState))]
    public void UpdateNotificationMailConsent_InEitherDirection_WritesItsOwnTripleAndNothingElse(
        bool enabled, Lifecycle before, bool otherStateOff)
    {
        var seeker = NewSeeker();
        var others = otherStateOff ? Lifecycle.Withdrawn : Lifecycle.Granted;
        Apply(others, seeker.UpdateNotificationConsent, fromHour: 1);
        Apply(before, seeker.UpdateNotificationMailConsent, fromHour: 4);
        foreach (var control in Enum.GetValues<OtherControl>().Where(IsSwitch))
            SetOther(seeker, control, on: !otherStateOff, Later(7));
        seeker.SetDigestCadence(otherStateOff ? DigestCadence.Daily : DigestCadence.Weekly, Later(7))
            .IsSuccess.ShouldBeTrue();
        var prefsBefore = seeker.Preferences;
        var act = Later(10);

        seeker.UpdateNotificationMailConsent(enabled, act);

        var after = seeker.Preferences;
        after.ShouldBe(prefsBefore with
        {
            NotificationMailConsentEnabled = after.NotificationMailConsentEnabled,
            NotificationMailConsentAt = after.NotificationMailConsentAt,
            NotificationMailConsentWithdrawnAt = after.NotificationMailConsentWithdrawnAt,
        }, "the e-mail consent writes its own triple and nothing else");
        after.NotificationMailConsentEnabled.ShouldBe(enabled);
    }

    public static TheoryData<OtherControl, bool, Lifecycle> EveryOtherControlDirectionAndMailLifecycle()
    {
        var cases = new TheoryData<OtherControl, bool, Lifecycle>();
        foreach (var control in Enum.GetValues<OtherControl>())
            foreach (var on in new[] { false, true })
                foreach (var mailConsent in Enum.GetValues<Lifecycle>())
                    cases.Add(control, on, mailConsent);
        return cases;
    }

    // T5: no other control writes the e-mail consent's triple — neither purpose consent, no type pause, the cadence
    // nor any bell switch.
    [Theory]
    [MemberData(nameof(EveryOtherControlDirectionAndMailLifecycle))]
    public void EveryOtherControl_InEitherDirection_LeavesTheMailConsentTripleAlone(
        OtherControl control, bool on, Lifecycle mailConsent)
    {
        var seeker = NewSeeker();
        Apply(mailConsent, seeker.UpdateNotificationMailConsent, fromHour: 1);
        SetOther(seeker, control, on: !on, Later(4));
        var before = seeker.Preferences;

        SetOther(seeker, control, on, Later(6));

        var after = seeker.Preferences;
        after.NotificationMailConsentEnabled.ShouldBe(before.NotificationMailConsentEnabled);
        after.NotificationMailConsentAt.ShouldBe(before.NotificationMailConsentAt);
        after.NotificationMailConsentWithdrawnAt.ShouldBe(before.NotificationMailConsentWithdrawnAt);
        after.NotificationMailConsentCarriedOverAt.ShouldBeNull();
    }

    // T4: each purpose consent keeps its own stamps through the helper the consents share. A new grant after a withdrawal
    // is stamped anew for both (ADR 0208, #1665).
    [Theory]
    [MemberData(nameof(EveryLifecycleStateAndDirectionWithItsStamps))]
    public void EitherPurposeConsent_ThroughTheSharedStampHelper_KeepsItsOwnArt7Semantics(
        Lifecycle before, bool enabled, int? consentAtHour, int? withdrawnAtHour)
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        Apply(before, seeker.UpdateNotificationConsent, fromHour: 1);
        Apply(before, seeker.UpdateFollowedCompanyNotificationConsent, fromHour: 1);
        var act = Later(8);

        seeker.UpdateNotificationConsent(enabled, act);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled, act);

        static DateTimeOffset? At(int? hour) => hour is { } h ? Later(h).UtcNow : null;
        var prefs = seeker.Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBe(enabled);
        prefs.FollowedCompanyNotificationsEnabled.ShouldBe(enabled);
        prefs.NotificationConsentAt.ShouldBe(At(consentAtHour));
        prefs.FollowedCompanyNotificationConsentAt.ShouldBe(At(consentAtHour));
        prefs.NotificationConsentWithdrawnAt.ShouldBe(At(withdrawnAtHour));
        prefs.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(At(withdrawnAtHour));
    }

    // The lifecycle runs from hour 1 (grant 1, withdrawal 2, second grant 3) and the act is at hour 8.
    public static TheoryData<Lifecycle, bool, int?, int?> EveryLifecycleStateAndDirectionWithItsStamps() => new()
    {
        { Lifecycle.NeverGranted, false, null, null },
        { Lifecycle.NeverGranted, true, 8, null },
        { Lifecycle.Granted, false, 1, 8 },
        { Lifecycle.Granted, true, 1, null },
        { Lifecycle.Withdrawn, false, 1, 2 },
        { Lifecycle.Withdrawn, true, 8, null },
        { Lifecycle.GrantedAgain, false, 3, 8 },
        { Lifecycle.GrantedAgain, true, 3, null },
    };

    // D6: a withdrawal keeps every delivery choice, so a later grant brings the mail types back as the user left them.
    [Fact]
    public void UpdateNotificationMailConsent_RegrantAfterWithdrawal_KeepsASwitchedOffMailTypeOff()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        var topMatchOff = Later(2);
        seeker.SetTopMatchMail(on: false, topMatchOff);
        seeker.UpdateNotificationMailConsent(enabled: false, Later(3));

        seeker.UpdateNotificationMailConsent(enabled: true, Later(4));

        seeker.Preferences.TopMatchMailOffAt.ShouldBe(topMatchOff.UtcNow);
        seeker.Preferences.MatchSummaryMailOffAt.ShouldBeNull();
    }

    private static bool IsSwitch(OtherControl control) =>
        control is not (OtherControl.MatchConsent or OtherControl.FollowedCompanyConsent or OtherControl.CriterionAdMailConsent
            or OtherControl.DigestCadence);

    private static void SetOther(JobSeeker seeker, OtherControl control, bool on, IDateTimeProvider clock)
    {
        switch (control)
        {
            case OtherControl.MatchConsent:
                seeker.UpdateNotificationConsent(on, clock);
                break;
            case OtherControl.FollowedCompanyConsent:
                seeker.UpdateFollowedCompanyNotificationConsent(on, clock);
                break;
            case OtherControl.CriterionAdMailConsent:
                seeker.UpdateCriterionAdMailConsent(on, clock);
                break;
            case OtherControl.GoodMatchReportMail:
                seeker.UpdateGoodMatchReportMail(on, clock);
                break;
            case OtherControl.TopMatchReportMail:
                seeker.UpdateTopMatchReportMail(on, clock);
                break;
            case OtherControl.TopMatchMail:
                seeker.SetTopMatchMail(on, clock);
                break;
            case OtherControl.MatchSummaryMail:
                seeker.SetMatchSummaryMail(on, clock);
                seeker.SetPeriodicReportMail(on, clock);
                break;
            case OtherControl.DigestCadence:
                seeker.SetDigestCadence(on ? DigestCadence.Weekly : DigestCadence.Daily, clock).IsSuccess.ShouldBeTrue();
                break;
            case OtherControl.NotificationFeed:
                seeker.SetNotificationFeed(on, clock);
                break;
            case OtherControl.NotificationFeedMatches:
                seeker.SetNotificationFeedMatches(on, clock);
                break;
            case OtherControl.NotificationFeedFollowedAds:
                seeker.SetNotificationFeedFollowedAds(on, clock);
                break;
            case OtherControl.NotificationFeedCriterionAds:
                seeker.SetNotificationFeedCriterionAds(on, clock);
                break;
            case OtherControl.NotificationFeedNonTopMatches:
                seeker.SetNotificationFeedNonTopMatches(on, clock);
                break;
            case OtherControl.JuniorQuickLink:
                seeker.SetJuniorQuickLink(on, clock);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(control), control, null);
        }
    }
}
