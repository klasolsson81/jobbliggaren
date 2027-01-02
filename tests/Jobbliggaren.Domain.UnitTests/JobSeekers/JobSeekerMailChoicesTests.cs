using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// ADR 0217 (#1665) — the notification mails on <see cref="JobSeeker"/>: each is a consent of its own, off from the start and
/// stamped anew by every "on" after an "off". The four about matches need the background-match consent: turning one on may
/// give it, and withdrawing it ends them.
/// </summary>
public class JobSeekerMailChoicesTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    public static TheoryData<MailChoice> EveryMail() => [.. Enum.GetValues<MailChoice>()];

    public static TheoryData<MailChoice> EveryMailOfMatches() => [.. MailChoices.OfMatches];

    private static JobSeeker NewSeeker(bool watch = true)
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;
        if (watch)
            seeker.UpdateNotificationConsent(enabled: true, BaseClock);
        return seeker;
    }

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));

    [Fact]
    public void Register_NewSeeker_HasEveryMailOff()
    {
        var prefs = NewSeeker(watch: false).Preferences;

        foreach (var mail in Enum.GetValues<MailChoice>())
            prefs.Mail(mail).ShouldBe((false, null, null));
        prefs.NotificationConsentGivenWithMail.ShouldBeFalse();
        prefs.MailChoicesCarriedOverAt.ShouldBeNull();
    }

    [Fact]
    public void OfMatches_IsEveryMailButTheTwoAboutWatchedEmployersAndIndustries() =>
        MailChoices.OfMatches.ShouldBe(
            Enum.GetValues<MailChoice>().Except([MailChoice.FollowedCompany, MailChoice.CriterionAds]), ignoreOrder: true);

    // The lifecycle runs from hour 1 (grant 1, withdrawal 2, second grant 3) and the act is at hour 8. Every other mail and
    // the watch keep what they had.
    [Theory]
    [CombinatorialMails]
    public void AMail_FromEveryLifecycleState_StampsEachGrantAnewAndEachWithdrawalOnceAndMovesNothingElse(
        MailChoice mail, Lifecycle before, bool on, int? atHour, int? withdrawnAtHour)
    {
        var seeker = NewSeeker();
        foreach (var other in Enum.GetValues<MailChoice>().Where(other => other != mail))
            seeker.SetMail(other, on: true, Later(1));
        seeker.ApplyMail(mail, before, fromHour: 1);
        var stored = seeker.Preferences;
        var act = Later(8);

        seeker.SetMail(mail, on, act);

        static DateTimeOffset? At(int? hour) => hour is { } h ? Later(h).UtcNow : null;
        seeker.Preferences.Mail(mail).ShouldBe((on, At(atHour), At(withdrawnAtHour)));
        seeker.UpdatedAt.ShouldBe(act.UtcNow);
        foreach (var other in Enum.GetValues<MailChoice>().Where(other => other != mail))
            seeker.Preferences.Mail(other).ShouldBe(stored.Mail(other));
        WithoutMails(seeker.Preferences).ShouldBe(WithoutMails(stored));
    }

    public sealed class CombinatorialMailsAttribute : Xunit.v3.DataAttribute
    {
        private static readonly (Lifecycle Before, bool On, int? At, int? WithdrawnAt)[] Cases =
        [
            (Lifecycle.NeverGranted, false, null, null),
            (Lifecycle.NeverGranted, true, 8, null),
            (Lifecycle.Granted, false, 1, 8),
            (Lifecycle.Granted, true, 1, null),
            (Lifecycle.Withdrawn, false, 1, 2),
            (Lifecycle.Withdrawn, true, 8, null),
            (Lifecycle.GrantedAgain, false, 3, 8),
            (Lifecycle.GrantedAgain, true, 3, null),
        ];

        public override ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(
            System.Reflection.MethodInfo testMethod, Xunit.Sdk.DisposalTracker disposalTracker) => new(
        [
            .. from mail in Enum.GetValues<MailChoice>()
               from c in Cases
               select new TheoryDataRow<MailChoice, Lifecycle, bool, int?, int?>(mail, c.Before, c.On, c.At, c.WithdrawnAt),
        ]);

        public override bool SupportsDiscoveryEnumeration() => true;
    }

    [Theory]
    [MemberData(nameof(EveryMailOfMatches))]
    public void TurnMailOn_AboutMatchesWithTheWatchOff_IsRefusedAndWritesNothingUnlessTheActGivesTheWatch(MailChoice mail)
    {
        var seeker = NewSeeker(watch: false);
        var stored = (seeker.Preferences, seeker.UpdatedAt);

        var refused = seeker.TurnMailOn([mail], grantsWatch: false, Later(1));

        refused.Error.Kind.ShouldBe(ErrorKind.Conflict);
        (seeker.Preferences, seeker.UpdatedAt).ShouldBe(stored);

        var granted = seeker.TurnMailOn([mail], grantsWatch: true, Later(2));

        granted.Value.ShouldBeTrue();
        seeker.Preferences.Mail(mail).ShouldBe((true, Later(2).UtcNow, null));
        seeker.Preferences.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        seeker.Preferences.NotificationConsentAt.ShouldBe(Later(2).UtcNow);
        seeker.Preferences.NotificationConsentGivenWithMail.ShouldBeTrue();
    }

    // A refused act turns none of its mails on, the ones that need no watch included.
    [Fact]
    public void TurnMailOn_ARefusedActWithSeveralMails_TurnsNoneOn()
    {
        var seeker = NewSeeker(watch: false);

        seeker.TurnMailOn([MailChoice.FollowedCompany, MailChoice.TopMatch], grantsWatch: false, Later(1))
            .IsFailure.ShouldBeTrue();

        seeker.Preferences.Mail(MailChoice.FollowedCompany).ShouldBe((false, null, null));
    }

    [Theory]
    [InlineData(MailChoice.FollowedCompany)]
    [InlineData(MailChoice.CriterionAds)]
    public void TurnMailOn_AboutWatchedEmployersOrIndustries_NeedsNoWatchAndGivesNone(MailChoice mail)
    {
        var seeker = NewSeeker(watch: false);

        seeker.TurnMailOn([mail], grantsWatch: true, Later(1)).Value.ShouldBeFalse();

        seeker.Preferences.Mail(mail).ShouldBe((true, Later(1).UtcNow, null));
        seeker.Preferences.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
    }

    // The watch given by its own switch keeps its stamp and its mark when a mail is turned on under the text that covers it.
    [Fact]
    public void TurnMailOn_WithTheWatchAlreadyOn_LeavesTheWatchAsItWas()
    {
        var seeker = NewSeeker();

        seeker.TurnMailOn([MailChoice.StrongMatchInReport], grantsWatch: true, Later(1)).Value.ShouldBeFalse();

        seeker.Preferences.NotificationConsentAt.ShouldBe(BaseClock.UtcNow);
        seeker.Preferences.NotificationConsentGivenWithMail.ShouldBeFalse();
    }

    // As by its own switch (ADR 0208): the list fills again, and the latest withdrawal is kept so nothing is mailed twice.
    [Fact]
    public void TurnMailOn_GivingTheWatchAgain_DoesWhatItsOwnSwitchDoes()
    {
        var byMail = NewSeeker();
        var byItsOwnSwitch = NewSeeker();
        foreach (var seeker in new[] { byMail, byItsOwnSwitch })
        {
            seeker.AdvanceMatchScan(Later(1).UtcNow, Later(1));
            seeker.UpdateNotificationConsent(enabled: false, Later(2));
        }

        byMail.TurnMailOn([MailChoice.TopMatch], grantsWatch: true, Later(3)).Value.ShouldBeTrue();
        byItsOwnSwitch.UpdateNotificationConsent(enabled: true, Later(3));

        byMail.LastMatchScanAt.ShouldBeNull();
        byItsOwnSwitch.LastMatchScanAt.ShouldBeNull();
        WithoutMails(byMail.Preferences with { NotificationConsentGivenWithMail = false })
            .ShouldBe(WithoutMails(byItsOwnSwitch.Preferences));
        byMail.Preferences.NotificationConsentLastWithdrawnAt.ShouldBe(Later(2).UtcNow);
    }

    [Fact]
    public void UpdateNotificationConsent_Withdrawn_EndsTheMailsAboutMatchesThatStoodAndNoOther()
    {
        var seeker = NewSeeker();
        foreach (var mail in Enum.GetValues<MailChoice>())
            seeker.SetMail(mail, on: true, Later(1));
        seeker.SetMail(MailChoice.GoodMatchInReport, on: false, Later(2));

        var ended = seeker.UpdateNotificationConsent(enabled: false, Later(3));

        ended.ShouldBe([MailChoice.TopMatch, MailChoice.TopMatchInReport, MailChoice.StrongMatchInReport], ignoreOrder: true);
        foreach (var mail in ended)
            seeker.Preferences.Mail(mail).ShouldBe((false, Later(1).UtcNow, Later(3).UtcNow));
        seeker.Preferences.Mail(MailChoice.GoodMatchInReport).ShouldBe((false, Later(1).UtcNow, Later(2).UtcNow));
        seeker.Preferences.Mail(MailChoice.FollowedCompany).ShouldBe((true, Later(1).UtcNow, null));
        seeker.Preferences.Mail(MailChoice.CriterionAds).ShouldBe((true, Later(1).UtcNow, null));

        // The watch on again brings back no mail, and by its own switch it is not marked as given with one.
        seeker.UpdateNotificationConsent(enabled: true, Later(4)).ShouldBeEmpty();
        MailChoices.OfMatches.ShouldAllBe(mail => !seeker.Preferences.Mail(mail).Enabled);
    }

    // The mark says under which text the grant in force was given, so a withdrawal keeps it and each new grant writes it.
    [Fact]
    public void TheWatchsMark_FollowsEachNewGrantAndNeverAWithdrawal()
    {
        var seeker = NewSeeker(watch: false);
        seeker.TurnMailOn([MailChoice.TopMatch], grantsWatch: true, Later(1));

        seeker.UpdateNotificationConsent(enabled: true, Later(2));
        seeker.Preferences.NotificationConsentGivenWithMail.ShouldBeTrue("a repeated yes is no new grant");
        seeker.UpdateNotificationConsent(enabled: false, Later(3));
        seeker.Preferences.NotificationConsentGivenWithMail.ShouldBeTrue();
        seeker.UpdateNotificationConsent(enabled: true, Later(4));
        seeker.Preferences.NotificationConsentGivenWithMail.ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(EveryMail))]
    public void TurnMailOff_WithTheWatchOff_IsNeverRefused(MailChoice mail)
    {
        var seeker = NewSeeker(watch: false);

        Should.NotThrow(() => seeker.TurnMailOff([mail], Later(1)));

        seeker.Preferences.Mail(mail).ShouldBe((false, null, null));
    }

    private static Preferences WithoutMails(Preferences prefs)
    {
        var none = new Preferences();
        return prefs with
        {
            TopMatchMailEnabled = none.TopMatchMailEnabled,
            TopMatchMailAt = null,
            TopMatchMailWithdrawnAt = null,
            TopMatchReportMailEnabled = false,
            TopMatchReportMailAt = null,
            TopMatchReportMailWithdrawnAt = null,
            StrongMatchReportMailEnabled = false,
            StrongMatchReportMailAt = null,
            StrongMatchReportMailWithdrawnAt = null,
            GoodMatchReportMailEnabled = false,
            GoodMatchReportMailAt = null,
            GoodMatchReportMailWithdrawnAt = null,
            FollowedCompanyNotificationsEnabled = false,
            FollowedCompanyNotificationConsentAt = null,
            FollowedCompanyNotificationConsentWithdrawnAt = null,
            CriterionAdMailConsentEnabled = false,
            CriterionAdMailConsentAt = null,
            CriterionAdMailConsentWithdrawnAt = null,
        };
    }
}
