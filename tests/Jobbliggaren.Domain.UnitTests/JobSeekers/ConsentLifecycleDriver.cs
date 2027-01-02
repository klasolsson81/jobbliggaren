using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

public static class ConsentLifecycleDriver
{
    public enum Lifecycle
    {
        NeverGranted,
        Granted,
        Withdrawn,
        GrantedAgain,
    }

    public static void Apply(Lifecycle lifecycle, Action<bool, IDateTimeProvider> setConsent, int fromHour)
    {
        if (lifecycle == Lifecycle.NeverGranted)
            return;

        setConsent(true, Later(fromHour));
        if (lifecycle == Lifecycle.Granted)
            return;

        setConsent(false, Later(fromHour + 1));
        if (lifecycle == Lifecycle.Withdrawn)
            return;

        setConsent(true, Later(fromHour + 2));
    }

    public static void Apply(
        Lifecycle lifecycle, Func<bool, IDateTimeProvider, WatchMailConsentsWithdrawn> setConsent, int fromHour) =>
        Apply(lifecycle, (enabled, clock) => { setConsent(enabled, clock); }, fromHour);

    public static void Apply(Lifecycle lifecycle, Func<bool, IDateTimeProvider, Result> setConsent, int fromHour) =>
        Apply(lifecycle, (enabled, clock) => { setConsent(enabled, clock).IsSuccess.ShouldBeTrue(); }, fromHour);

    /// <summary>
    /// The e-mail consent over its lifecycle and, while it stands, the two consents that work only through the report
    /// over theirs. Neither can be given without the e-mail consent, and its withdrawal comes last and ends them.
    /// It takes seven hours.
    /// </summary>
    public static void ApplyMailAndWatchConsents(
        JobSeeker seeker, Lifecycle mail, Lifecycle followedCompany, Lifecycle criterionAd, int fromHour)
    {
        if (mail == Lifecycle.NeverGranted)
            return;

        Apply(mail == Lifecycle.Withdrawn ? Lifecycle.Granted : mail, seeker.UpdateNotificationMailConsent, fromHour);
        Apply(followedCompany, seeker.UpdateFollowedCompanyNotificationConsent, fromHour + 3);
        Apply(criterionAd, seeker.UpdateCriterionAdMailConsent, fromHour + 3);
        if (mail == Lifecycle.Withdrawn)
            seeker.UpdateNotificationMailConsent(enabled: false, Later(fromHour + 6));
    }

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(FakeDateTimeProvider.Default.UtcNow.AddHours(hours));
}
