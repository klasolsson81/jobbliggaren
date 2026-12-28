using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// The four consent specifications over the states the aggregate's own methods produce (ADR 0080,
/// ADR 0087 D5, #2413, #1665): each follows its own consent through grant, withdrawal and a second grant, and
/// none is satisfied by another consent.
/// </summary>
public class NotificationConsentTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    [Theory]
    [InlineData(Lifecycle.NeverGranted, false)]
    [InlineData(Lifecycle.Granted, true)]
    [InlineData(Lifecycle.Withdrawn, false)]
    [InlineData(Lifecycle.GrantedAgain, true)]
    public void BackgroundMatch_OverTheConsentLifecycle_IsSatisfiedOnlyWhileThatConsentIsGranted(
        Lifecycle lifecycle, bool granted)
    {
        var seeker = NewSeeker();
        Apply(lifecycle, seeker.UpdateNotificationConsent, fromHour: 1);

        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBe(granted);
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Lifecycle.NeverGranted, false)]
    [InlineData(Lifecycle.Granted, true)]
    [InlineData(Lifecycle.Withdrawn, false)]
    [InlineData(Lifecycle.GrantedAgain, true)]
    public void FollowedCompany_OverTheConsentLifecycle_IsSatisfiedOnlyWhileThatConsentIsGranted(
        Lifecycle lifecycle, bool granted)
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        Apply(lifecycle, seeker.UpdateFollowedCompanyNotificationConsent, fromHour: 1);

        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBe(granted);
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.CriterionAdMail.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    [Theory]
    [InlineData(Lifecycle.NeverGranted, false)]
    [InlineData(Lifecycle.Granted, true)]
    [InlineData(Lifecycle.Withdrawn, false)]
    [InlineData(Lifecycle.GrantedAgain, true)]
    public void NotificationMail_OverTheConsentLifecycle_IsSatisfiedOnlyWhileThatConsentIsGranted(
        Lifecycle lifecycle, bool granted)
    {
        var seeker = NewSeeker();
        Apply(lifecycle, seeker.UpdateNotificationMailConsent, fromHour: 1);

        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBe(granted);
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeFalse();
    }

    [Theory]
    [InlineData(Lifecycle.NeverGranted, false)]
    [InlineData(Lifecycle.Granted, true)]
    [InlineData(Lifecycle.Withdrawn, false)]
    [InlineData(Lifecycle.GrantedAgain, true)]
    public void CriterionAdMail_OverTheConsentLifecycle_IsSatisfiedOnlyWhileThatConsentIsGranted(
        Lifecycle lifecycle, bool granted)
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationMailConsent(enabled: true, BaseClock);
        Apply(lifecycle, seeker.UpdateCriterionAdMailConsent, fromHour: 1);

        NotificationConsent.CriterionAdMail.IsSatisfiedBy(seeker).ShouldBe(granted);
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    // #1665 (K1): granting every other consent leaves the Branschbevakning mail consent off.
    [Fact]
    public void CriterionAdMail_WithEveryOtherConsentGranted_IsNotSatisfied()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1));

        NotificationConsent.CriterionAdMail.IsSatisfiedBy(seeker).ShouldBeFalse();
    }

    // #2413: the e-mail consent is its own, so granting the match consent grants no e-mail, and withdrawing it leaves the
    // match consent standing: matches are also found and shown in the app.
    [Fact]
    public void NotificationMail_WithdrawnWhileTheMatchConsentStaysGranted_OnlyTheMatchConsentIsSatisfied()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeFalse();
        seeker.UpdateNotificationMailConsent(enabled: true, Later(2));
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeTrue();

        seeker.UpdateNotificationMailConsent(enabled: false, Later(3));

        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    [Fact]
    public void BothPurposeConsents_WithdrawnWhileTheMailConsentStaysGranted_OnlyTheMailConsentIsSatisfied()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1));

        seeker.UpdateNotificationConsent(enabled: false, Later(2));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, Later(2));

        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeTrue();
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeFalse();
    }

    [Fact]
    public void BackgroundMatch_WithdrawnWhileFollowedCompanyStaysGranted_OnlyFollowedCompanyIsSatisfied()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1));

        seeker.UpdateNotificationConsent(enabled: false, Later(2));

        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    [Fact]
    public void FollowedCompany_WithdrawnWhileBackgroundMatchStaysGranted_OnlyBackgroundMatchIsSatisfied()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1));

        seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, Later(2));

        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeFalse();
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    // Whether the account still exists is the JobSeeker query filter's to decide, not the consent's.
    [Fact]
    public void EverySpecification_OnASoftDeletedAccount_KeepsTheConsentItHad()
    {
        var seeker = NewSeeker();
        seeker.UpdateNotificationConsent(enabled: true, Later(1));
        seeker.UpdateNotificationMailConsent(enabled: true, Later(1));
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, Later(1));

        seeker.SoftDelete(Later(2));

        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBeTrue();
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBeTrue();
        NotificationConsent.NotificationMail.IsSatisfiedBy(seeker).ShouldBeTrue();
    }

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));
}
