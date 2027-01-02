using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// The three consent specifications over the states the aggregate's own methods produce (ADR 0080, ADR 0087 D5, #1665):
/// each follows its own consent through grant, withdrawal and a second grant, and none is satisfied by another consent.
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
    public void EachSpecification_OverItsOwnLifecycle_IsSatisfiedOnlyWhileThatConsentIsGranted(Lifecycle lifecycle, bool granted)
    {
        var watch = NewSeeker();
        watch.ApplyWatch(lifecycle, fromHour: 1);
        ShouldHold(watch, backgroundMatch: granted, followed: false, criterion: false);

        var followed = NewSeeker();
        followed.ApplyMail(MailChoice.FollowedCompany, lifecycle, fromHour: 1);
        ShouldHold(followed, backgroundMatch: false, followed: granted, criterion: false);

        var criterion = NewSeeker();
        criterion.ApplyMail(MailChoice.CriterionAds, lifecycle, fromHour: 1);
        ShouldHold(criterion, backgroundMatch: false, followed: false, criterion: granted);
    }

    [Fact]
    public void TheWatchWithdrawn_LeavesTheOtherTwoStanding()
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(Lifecycle.Granted, fromHour: 1);
        seeker.ApplyMail(MailChoice.FollowedCompany, Lifecycle.Granted, fromHour: 1);
        seeker.ApplyMail(MailChoice.CriterionAds, Lifecycle.Granted, fromHour: 1);

        seeker.UpdateNotificationConsent(enabled: false, FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(2)));

        ShouldHold(seeker, backgroundMatch: false, followed: true, criterion: true);
    }

    // Whether the account still exists is the JobSeeker query filter's to decide, not the consent's.
    [Fact]
    public void EverySpecification_OnASoftDeletedAccount_KeepsTheConsentItHad()
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(Lifecycle.Granted, fromHour: 1);
        seeker.ApplyMail(MailChoice.FollowedCompany, Lifecycle.Granted, fromHour: 1);

        seeker.SoftDelete(FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(2)));

        ShouldHold(seeker, backgroundMatch: true, followed: true, criterion: false);
    }

    private static void ShouldHold(JobSeeker seeker, bool backgroundMatch, bool followed, bool criterion)
    {
        NotificationConsent.BackgroundMatch.IsSatisfiedBy(seeker).ShouldBe(backgroundMatch);
        NotificationConsent.FollowedCompany.IsSatisfiedBy(seeker).ShouldBe(followed);
        NotificationConsent.CriterionAdMail.IsSatisfiedBy(seeker).ShouldBe(criterion);
    }
}
