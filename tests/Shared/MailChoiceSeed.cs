using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Shouldly;

namespace Jobbliggaren.TestSupport;

/// <summary>
/// Turns notification mails on and off through the aggregate's own methods (ADR 0217), for tests that seed a recipient. A
/// mail about matches needs the watch first, as in the app.
/// </summary>
internal static class MailChoiceSeed
{
    public static void SetMail(this JobSeeker seeker, MailChoice mail, bool on, IDateTimeProvider clock)
    {
        if (on)
            seeker.TurnMailOn([mail], grantsWatch: false, clock).IsSuccess.ShouldBeTrue();
        else
            seeker.TurnMailOff([mail], clock);
    }

    /// <summary>The watch for new ads and every mail, each given at <paramref name="clock"/>.</summary>
    public static void TurnWatchAndEveryMailOn(this JobSeeker seeker, IDateTimeProvider clock)
    {
        seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.TurnMailOn(Enum.GetValues<MailChoice>(), grantsWatch: false, clock).IsSuccess.ShouldBeTrue();
    }

    /// <summary>The three stored values of one mail.</summary>
    public static (bool Enabled, DateTimeOffset? At, DateTimeOffset? WithdrawnAt) Mail(
        this Preferences prefs, MailChoice mail) => mail switch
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
            _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, null),
        };
}
