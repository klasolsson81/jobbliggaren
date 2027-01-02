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

    public static void ApplyWatch(this JobSeeker seeker, Lifecycle lifecycle, int fromHour) =>
        Apply(lifecycle, (enabled, clock) => seeker.UpdateNotificationConsent(enabled, clock), fromHour);

    /// <summary>One mail over its lifecycle. The watch must already be on for a mail about matches.</summary>
    public static void ApplyMail(this JobSeeker seeker, MailChoice choice, Lifecycle lifecycle, int fromHour) =>
        Apply(lifecycle, (on, clock) => seeker.SetMail(choice, on, clock), fromHour);

    public static void SetMail(this JobSeeker seeker, MailChoice choice, bool on, IDateTimeProvider clock)
    {
        if (on)
            seeker.TurnMailOn([choice], grantsWatch: false, clock).IsSuccess.ShouldBeTrue();
        else
            seeker.TurnMailOff([choice], clock);
    }

    /// <summary>The three stored values of one mail.</summary>
    public static (bool Enabled, DateTimeOffset? At, DateTimeOffset? WithdrawnAt) Mail(
        this Preferences prefs, MailChoice choice) => choice switch
        {
            MailChoice.TopMatch => (prefs.TopMatchMailEnabled, prefs.TopMatchMailAt, prefs.TopMatchMailWithdrawnAt),
            MailChoice.TopMatchInReport =>
                (prefs.TopMatchReportMailEnabled, prefs.TopMatchReportMailAt, prefs.TopMatchReportMailWithdrawnAt),
            MailChoice.StrongMatchInReport =>
                (prefs.StrongMatchReportMailEnabled, prefs.StrongMatchReportMailAt, prefs.StrongMatchReportMailWithdrawnAt),
            MailChoice.GoodMatchInReport =>
                (prefs.GoodMatchReportMailEnabled, prefs.GoodMatchReportMailAt, prefs.GoodMatchReportMailWithdrawnAt),
            MailChoice.FollowedCompany =>
                (prefs.FollowedCompanyNotificationsEnabled, prefs.FollowedCompanyNotificationConsentAt,
                    prefs.FollowedCompanyNotificationConsentWithdrawnAt),
            MailChoice.CriterionAds =>
                (prefs.CriterionAdMailConsentEnabled, prefs.CriterionAdMailConsentAt, prefs.CriterionAdMailConsentWithdrawnAt),
            _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
        };

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(FakeDateTimeProvider.Default.UtcNow.AddHours(hours));
}
