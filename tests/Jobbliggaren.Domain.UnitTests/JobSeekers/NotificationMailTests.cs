using System.Reflection;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// The six mail gates (ADR 0217) over every state the aggregate's own methods produce for a mail and the watch. A gate
/// admits a seeker exactly when its own mail is on and, for a mail about matches, the watch is on. It reads no other mail.
/// The query form and the instance form agree in LINQ to objects.
/// </summary>
public class NotificationMailTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static readonly Dictionary<MailChoice, NotificationMailGate> Gates = new()
    {
        [MailChoice.TopMatch] = NotificationMail.TopMatch,
        [MailChoice.TopMatchInReport] = NotificationMail.TopMatchReport,
        [MailChoice.StrongMatchInReport] = NotificationMail.StrongMatchReport,
        [MailChoice.GoodMatchInReport] = NotificationMail.GoodMatchReport,
        [MailChoice.FollowedCompany] = NotificationMail.FollowedCompany,
        [MailChoice.CriterionAds] = NotificationMail.CriterionAds,
    };

    // A gate added later is found by reflection, and a mail added later by its enum, so neither passes unseen.
    [Fact]
    public void EveryMailHasOneGateAndEveryGateOneMail()
    {
        Gates.Keys.ShouldBe(Enum.GetValues<MailChoice>(), ignoreOrder: true);
        typeof(NotificationMail).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(NotificationMailGate))
            .Select(property => (NotificationMailGate)property.GetValue(null)!)
            .ShouldBe(Gates.Values, ignoreOrder: true);
        typeof(NotificationMail).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ShouldNotContain(field => field.FieldType == typeof(NotificationMailGate));
    }

    public static TheoryData<MailChoice, Lifecycle, bool> EveryMailOverItsLifecycle()
    {
        var states = new TheoryData<MailChoice, Lifecycle, bool>();
        foreach (var mail in Enum.GetValues<MailChoice>())
            foreach (var lifecycle in Enum.GetValues<Lifecycle>())
                foreach (var othersOn in new[] { true, false })
                    states.Add(mail, lifecycle, othersOn);
        return states;
    }

    [Theory]
    [MemberData(nameof(EveryMailOverItsLifecycle))]
    public void AGate_WithTheWatchOn_AdmitsExactlyWhenItsOwnMailIsOn(MailChoice mail, Lifecycle lifecycle, bool othersOn)
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(Lifecycle.Granted, fromHour: 1);
        foreach (var other in Enum.GetValues<MailChoice>().Where(other => othersOn && other != mail))
            seeker.SetMail(other, on: true, Later(2));
        seeker.ApplyMail(mail, lifecycle, fromHour: 3);

        foreach (var (choice, gate) in Gates)
            ShouldAdmit(gate, seeker, choice == mail ? Granted(lifecycle) : othersOn);
    }

    [Theory]
    [InlineData(Lifecycle.NeverGranted)]
    [InlineData(Lifecycle.Granted)]
    [InlineData(Lifecycle.Withdrawn)]
    [InlineData(Lifecycle.GrantedAgain)]
    public void TheGates_OverTheWatchsLifecycle_NeedItForMatchesAlone(Lifecycle watch)
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(watch, fromHour: 1);
        foreach (var mail in Enum.GetValues<MailChoice>())
            if (Granted(watch) || !MailChoices.OfMatches.Contains(mail))
                seeker.SetMail(mail, on: true, Later(5));

        foreach (var (mail, gate) in Gates)
            ShouldAdmit(gate, seeker, Granted(watch) || !MailChoices.OfMatches.Contains(mail));
    }

    // The gate asks for the watch itself, and does not lean on the aggregate ending the mails with it.
    [Fact]
    public void AGateOfMatches_OnARowWhereTheMailStandsWithoutTheWatch_AdmitsNobody()
    {
        var seeker = NewSeeker();
        seeker.ApplyWatch(Lifecycle.Granted, fromHour: 1);
        foreach (var mail in MailChoices.OfMatches)
            seeker.SetMail(mail, on: true, Later(2));
        // No method writes this state: it stands for a row changed outside the aggregate, and the gate must still close.
        typeof(JobSeeker).GetProperty(nameof(JobSeeker.Preferences))!
            .SetValue(seeker, seeker.Preferences with { NotificationConsentWithdrawnAt = Later(3).UtcNow });

        foreach (var mail in MailChoices.OfMatches)
            ShouldAdmit(Gates[mail], seeker, expected: false);
    }

    private static void ShouldAdmit(NotificationMailGate gate, JobSeeker seeker, bool expected)
    {
        gate.IsSatisfiedBy(seeker).ShouldBe(expected);
        gate.Apply(new[] { seeker }.AsQueryable()).Contains(seeker).ShouldBe(expected);
    }

    private static JobSeeker NewSeeker() =>
        JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;

    private static bool Granted(Lifecycle lifecycle) =>
        lifecycle is Lifecycle.Granted or Lifecycle.GrantedAgain;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));
}
