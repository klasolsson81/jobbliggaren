using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// ADR 0164 (#1665) - the consents to mail about followed companies and about Branschbevakningar work only through the
/// report, so they end with it: turning the e-mail consent or the report off withdraws the ones that stand, turning either
/// on restores neither, and a yes to either is refused while one of the two is off.
/// </summary>
public class JobSeekerWatchMailConsentsTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;
    private static readonly bool[] OnOrOff = [true, false];

    /// <summary>The two switches the consents end with.</summary>
    public enum Above
    {
        NotificationMail,
        Report,
    }

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    // E-mail on from hour 0, the match choices on, and each of the two consents given at its own hour, or never.
    private static JobSeeker NewSeeker(bool followedCompany = false, bool criterionAd = false)
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        seeker.UpdateNotificationConsent(enabled: true, BaseClock);
        seeker.UpdateGoodMatchReportMail(enabled: true, BaseClock);
        seeker.UpdateTopMatchReportMail(enabled: true, BaseClock);
        if (followedCompany)
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1)).IsSuccess.ShouldBeTrue();
        if (criterionAd)
            seeker.UpdateCriterionAdMailConsent(enabled: true, Later(2)).IsSuccess.ShouldBeTrue();
        return seeker;
    }

    private static WatchMailConsentsWithdrawn Set(JobSeeker seeker, Above above, bool on, IDateTimeProvider clock) =>
        above switch
        {
            Above.NotificationMail => seeker.UpdateNotificationMailConsent(on, clock),
            Above.Report => seeker.SetPeriodicReportMail(on, clock),
            _ => throw new ArgumentOutOfRangeException(nameof(above), above, null),
        };

    public static TheoryData<Above, bool, bool> EverySwitchAndConsentPair()
    {
        var cases = new TheoryData<Above, bool, bool>();
        foreach (var above in Enum.GetValues<Above>())
            foreach (var followedCompany in OnOrOff)
                foreach (var criterionAd in OnOrOff)
                    cases.Add(above, followedCompany, criterionAd);
        return cases;
    }

    // Only the switch's own stamp and what stood are written: a consent that was never given gets no withdrawal, and the
    // match choices, the match consent and the cadence keep their values.
    [Theory]
    [MemberData(nameof(EverySwitchAndConsentPair))]
    public void EitherSwitch_Off_WithdrawsTheConsentsThatStandAndWritesNothingElse(
        Above above, bool followedCompany, bool criterionAd)
    {
        var seeker = NewSeeker(followedCompany, criterionAd);
        var before = seeker.Preferences;
        var off = Later(5);

        var withdrawn = Set(seeker, above, on: false, off);

        withdrawn.ShouldBe(new WatchMailConsentsWithdrawn(followedCompany, criterionAd));
        var switchedOff = above == Above.Report
            ? before with { PeriodicReportMailOffAt = off.UtcNow }
            : before with { NotificationMailConsentEnabled = false, NotificationMailConsentWithdrawnAt = off.UtcNow };
        seeker.Preferences.ShouldBe(switchedOff with
        {
            FollowedCompanyNotificationsEnabled = false,
            FollowedCompanyNotificationConsentWithdrawnAt = followedCompany ? off.UtcNow : null,
            CriterionAdMailConsentEnabled = false,
            CriterionAdMailConsentWithdrawnAt = criterionAd ? off.UtcNow : null,
        });
        seeker.UpdatedAt.ShouldBe(off.UtcNow);
    }

    // The withdrawal keeps its first stamp through a repeated "off", on the same switch or on the other.
    [Theory]
    [InlineData(Above.NotificationMail, Above.NotificationMail)]
    [InlineData(Above.NotificationMail, Above.Report)]
    [InlineData(Above.Report, Above.Report)]
    [InlineData(Above.Report, Above.NotificationMail)]
    public void EitherSwitch_OffAfterAnOff_FindsNothingLeftToWithdraw(Above first, Above second)
    {
        var seeker = NewSeeker(followedCompany: true, criterionAd: true);
        Set(seeker, first, on: false, Later(5));

        Set(seeker, second, on: false, Later(6)).ShouldBe(default);

        seeker.Preferences.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(Later(5).UtcNow);
        seeker.Preferences.CriterionAdMailConsentWithdrawnAt.ShouldBe(Later(5).UtcNow);
    }

    [Theory]
    [InlineData(Above.NotificationMail)]
    [InlineData(Above.Report)]
    public void EitherSwitch_OnAgain_RestoresNeither_AndANewYesIsANewConsent(Above above)
    {
        var seeker = NewSeeker(followedCompany: true, criterionAd: true);
        Set(seeker, above, on: false, Later(5));

        Set(seeker, above, on: true, Later(6)).ShouldBe(default);

        var prefs = seeker.Preferences;
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        prefs.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(Later(5).UtcNow);
        prefs.CriterionAdMailConsentEnabled.ShouldBeFalse();
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBe(Later(5).UtcNow);

        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(7)).IsSuccess.ShouldBeTrue();
        seeker.UpdateCriterionAdMailConsent(enabled: true, Later(8)).IsSuccess.ShouldBeTrue();

        prefs = seeker.Preferences;
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        prefs.FollowedCompanyNotificationConsentAt.ShouldBe(Later(7).UtcNow);
        prefs.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBeNull();
        prefs.CriterionAdMailConsentEnabled.ShouldBeTrue();
        prefs.CriterionAdMailConsentAt.ShouldBe(Later(8).UtcNow);
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
    }

    public static TheoryData<bool, bool, bool> EveryStateWithSomethingOff() => new()
    {
        // e-mail on, report on, the consent had been given before
        { false, false, false }, { false, false, true },
        { false, true, false }, { false, true, true },
        { true, false, false }, { true, false, true },
    };

    [Theory]
    [MemberData(nameof(EveryStateWithSomethingOff))]
    public void AYesToEither_WhileTheMailOrTheReportIsOff_IsRefusedAndWritesNothing(bool mailOn, bool reportOn, bool givenBefore)
    {
        var seeker = NewSeeker(followedCompany: givenBefore, criterionAd: givenBefore);
        if (!reportOn)
            seeker.SetPeriodicReportMail(on: false, Later(5));
        if (!mailOn)
            seeker.UpdateNotificationMailConsent(enabled: false, Later(5));
        var before = seeker.Preferences;

        foreach (var refused in new[]
                 {
                     seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(6)),
                     seeker.UpdateCriterionAdMailConsent(enabled: true, Later(6)),
                 })
        {
            refused.IsFailure.ShouldBeTrue();
            refused.Error.Code.ShouldBe("JobSeeker.ReportMailOff");
            refused.Error.Kind.ShouldBe(ErrorKind.Conflict);
        }

        seeker.Preferences.ShouldBeSameAs(before);
        seeker.UpdatedAt.ShouldBe(Later(5).UtcNow);
    }

    [Theory]
    [MemberData(nameof(EveryStateWithSomethingOff))]
    public void ANoToEither_WhileTheMailOrTheReportIsOff_GoesThrough(bool mailOn, bool reportOn, bool givenBefore)
    {
        var seeker = NewSeeker(followedCompany: givenBefore, criterionAd: givenBefore);
        if (!reportOn)
            seeker.SetPeriodicReportMail(on: false, Later(5));
        if (!mailOn)
            seeker.UpdateNotificationMailConsent(enabled: false, Later(5));

        seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, Later(6)).IsSuccess.ShouldBeTrue();
        seeker.UpdateCriterionAdMailConsent(enabled: false, Later(6)).IsSuccess.ShouldBeTrue();
    }

    // The mails sent right away and the Strong matches are no part of the report's consents.
    [Fact]
    public void AYesToEither_WithTheMatchSwitchesOff_GoesThrough()
    {
        var seeker = NewSeeker();
        seeker.SetTopMatchMail(on: false, Later(3));
        seeker.SetMatchSummaryMail(on: false, Later(3));

        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(4)).IsSuccess.ShouldBeTrue();
        seeker.UpdateCriterionAdMailConsent(enabled: true, Later(4)).IsSuccess.ShouldBeTrue();
    }
}
