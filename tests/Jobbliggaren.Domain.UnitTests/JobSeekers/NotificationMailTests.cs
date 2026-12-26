using System.Reflection;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;
using static Jobbliggaren.Domain.UnitTests.JobSeekers.ConsentLifecycleDriver;

namespace Jobbliggaren.Domain.UnitTests.JobSeekers;

/// <summary>
/// The six mail gates (ADR 0164, #2413, #1665) over every state the aggregate's own methods produce: the four consent
/// lifecycles × both mail-type switches × the report's own switch. A gate admits a seeker exactly when its own purpose
/// consent and the e-mail consent are granted, its own switch is on where it has one, and, for every gate but Toppmatch,
/// the report is on; it reads no other dimension. The query
/// form and the instance form agree in LINQ to objects.
/// </summary>
public class NotificationMailTests
{
    private static readonly FakeDateTimeProvider BaseClock = FakeDateTimeProvider.Default;

    private static readonly bool[] OnOrOff = [true, false];

    public static TheoryData<Lifecycle, Lifecycle, Lifecycle, bool, bool> EveryProducibleState()
    {
        var states = new TheoryData<Lifecycle, Lifecycle, Lifecycle, bool, bool>();
        foreach (var matchConsent in Enum.GetValues<Lifecycle>())
            foreach (var followConsent in Enum.GetValues<Lifecycle>())
                foreach (var mailConsent in Enum.GetValues<Lifecycle>())
                    foreach (var topMatchMailOn in OnOrOff)
                        foreach (var matchSummaryMailOn in OnOrOff)
                            states.Add(matchConsent, followConsent, mailConsent, topMatchMailOn, matchSummaryMailOn);
        return states;
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void TopMatch_OverEveryProducibleState_AdmitsExactlyWhenMatchConsentMailConsentAndTopMatchMailAreOn(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        ShouldAdmit(NotificationMail.TopMatch,
            Granted(matchConsent) && Granted(mailConsent) && topMatchMailOn,
            matchConsent, followConsent, mailConsent, topMatchMailOn, matchSummaryMailOn);
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void StrongMatchReport_OverEveryProducibleState_AdmitsExactlyWhenMatchConsentMailConsentAndItsSwitchAreOn(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        ShouldAdmit(NotificationMail.StrongMatchReport,
            Granted(matchConsent) && Granted(mailConsent) && matchSummaryMailOn,
            matchConsent, followConsent, mailConsent, topMatchMailOn, matchSummaryMailOn);
    }

    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void FollowedCompany_OverEveryProducibleState_AdmitsExactlyWhenFollowConsentAndMailConsentAreOn(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        ShouldAdmit(NotificationMail.FollowedCompany,
            Granted(followConsent) && Granted(mailConsent),
            matchConsent, followConsent, mailConsent, topMatchMailOn, matchSummaryMailOn);
    }

    // #1665 (K2): neither the follow consent nor the matching consent, alone or together, ever admits this mail, and the
    // e-mail consent is always needed beside its own.
    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void CriterionAds_OverEveryProducibleState_AdmitsExactlyWhenItsOwnConsentAndMailConsentAreOn(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        foreach (var criterionConsent in Enum.GetValues<Lifecycle>())
            foreach (var reportOn in OnOrOff)
            {
                var seeker = Produce(
                    matchConsent, followConsent, mailConsent, criterionConsent, topMatchMailOn, matchSummaryMailOn,
                    reportOn: reportOn);

                ShouldAdmit(NotificationMail.CriterionAds, seeker,
                    Granted(criterionConsent) && Granted(mailConsent) && reportOn);
            }
    }

    // #1665: the two consents, the report and each choice of its own. Neither choice opens or closes the other's gate or
    // the Strong ones', and the switch of the mails sent right away opens and closes none of them.
    [Theory]
    [MemberData(nameof(EveryProducibleState))]
    public void TopAndGoodMatchReport_OverEveryProducibleState_AdmitExactlyWhenTheConsentsTheReportAndTheirOwnChoiceAreOn(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        // One is on in each pair and the other off, so a gate that read the wrong choice would show.
        foreach (var (topMatches, goodMatches) in new[]
                 {
                     (Lifecycle.Granted, Lifecycle.NeverGranted), (Lifecycle.GrantedAgain, Lifecycle.Withdrawn),
                     (Lifecycle.NeverGranted, Lifecycle.GrantedAgain), (Lifecycle.Withdrawn, Lifecycle.Granted),
                 })
            foreach (var reportOn in OnOrOff)
            {
                var seeker = Produce(
                    matchConsent, followConsent, mailConsent, Lifecycle.Granted, topMatchMailOn, matchSummaryMailOn,
                    goodMatches, reportOn, topMatches);
                var reportGoes = Granted(matchConsent) && Granted(mailConsent) && reportOn;

                ShouldAdmit(NotificationMail.TopMatchReport, seeker, reportGoes && Granted(topMatches));
                ShouldAdmit(NotificationMail.GoodMatchReport, seeker, reportGoes && Granted(goodMatches));
                ShouldAdmit(NotificationMail.StrongMatchReport, seeker, reportGoes && matchSummaryMailOn);
            }
    }

    public static TheoryData<Lifecycle> EveryLifecycleWithoutTheMailConsent() =>
        new(Lifecycle.NeverGranted, Lifecycle.Withdrawn);

    // T9 (#2413 D11): a gate added later is found by reflection, so it cannot be given a gate without the e-mail
    // consent and pass this class unseen.
    [Theory]
    [MemberData(nameof(EveryLifecycleWithoutTheMailConsent))]
    public void EveryGate_WithEveryOtherConsentAndSwitchOn_RejectsASeekerWithoutTheMailConsent(Lifecycle mailConsent)
    {
        var gates = EveryGate();
        var seeker = Produce(
            Lifecycle.Granted, Lifecycle.Granted, mailConsent, Lifecycle.Granted, topMatchMailOn: true, matchSummaryMailOn: true,
            Lifecycle.Granted, topMatches: Lifecycle.Granted);

        gates.ShouldAllBe(gate => !gate.Value.IsSatisfiedBy(seeker));
        gates.ShouldAllBe(gate => !gate.Value.Apply(new[] { seeker }.AsQueryable()).Any());
    }

    [Fact]
    public void EveryGate_WithEveryConsentAndSwitchOn_AdmitsTheSeeker()
    {
        var gates = EveryGate();
        var seeker = Produce(Lifecycle.Granted, Lifecycle.Granted, Lifecycle.GrantedAgain, Lifecycle.Granted,
            topMatchMailOn: true, matchSummaryMailOn: true, Lifecycle.GrantedAgain, topMatches: Lifecycle.GrantedAgain);

        gates.ShouldAllBe(gate => gate.Value.IsSatisfiedBy(seeker));
        gates.ShouldAllBe(gate => gate.Value.Apply(new[] { seeker }.AsQueryable()).Single() == seeker);
    }

    // #1665: a gate added later is found by reflection, so a new section cannot forget the report's own switch.
    [Fact]
    public void EveryGateButToppmatch_WithTheReportOff_RejectsASeekerWithEverythingElseOn()
    {
        var seeker = Produce(Lifecycle.Granted, Lifecycle.Granted, Lifecycle.Granted, Lifecycle.Granted,
            topMatchMailOn: true, matchSummaryMailOn: true, Lifecycle.Granted, reportOn: false, topMatches: Lifecycle.Granted);

        EveryGate().Where(gate => gate.Value.IsSatisfiedBy(seeker)).Select(gate => gate.Key)
            .ShouldBe([nameof(NotificationMail.TopMatch)]);
        EveryGate().Where(gate => gate.Value.Apply(new[] { seeker }.AsQueryable()).Any()).Select(gate => gate.Key)
            .ShouldBe([nameof(NotificationMail.TopMatch)]);
    }

    private static Dictionary<string, NotificationMailGate> EveryGate()
    {
        var gates = typeof(NotificationMail)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(NotificationMailGate))
            .ToDictionary(property => property.Name, property => (NotificationMailGate)property.GetValue(null)!);
        gates.Keys.ShouldBe(
            [
                nameof(NotificationMail.TopMatch), nameof(NotificationMail.TopMatchReport),
                nameof(NotificationMail.StrongMatchReport),
                nameof(NotificationMail.FollowedCompany), nameof(NotificationMail.CriterionAds),
                nameof(NotificationMail.GoodMatchReport),
            ],
            ignoreOrder: true);
        typeof(NotificationMail).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ShouldNotContain(field => field.FieldType == typeof(NotificationMailGate));
        return gates;
    }

    // Whatever the Branschbevakning consent's state is, it moves none of the three other gates. The report's switch moves
    // every one but Toppmatch.
    private static void ShouldAdmit(
        NotificationMailGate gate, bool expected,
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, bool topMatchMailOn, bool matchSummaryMailOn)
    {
        foreach (var criterionConsent in Enum.GetValues<Lifecycle>())
            foreach (var reportOn in OnOrOff)
                ShouldAdmit(
                    gate,
                    Produce(
                        matchConsent, followConsent, mailConsent, criterionConsent, topMatchMailOn, matchSummaryMailOn,
                        reportOn: reportOn),
                    expected && (reportOn || gate == NotificationMail.TopMatch));
    }

    private static void ShouldAdmit(NotificationMailGate gate, JobSeeker seeker, bool expected)
    {
        gate.IsSatisfiedBy(seeker).ShouldBe(expected);

        var applied = gate.Apply(new[] { seeker }.AsQueryable()).ToList();
        applied.Contains(seeker).ShouldBe(expected);
    }

    private static JobSeeker Produce(
        Lifecycle matchConsent, Lifecycle followConsent, Lifecycle mailConsent, Lifecycle criterionConsent,
        bool topMatchMailOn, bool matchSummaryMailOn, Lifecycle goodMatches = Lifecycle.NeverGranted,
        bool reportOn = true, Lifecycle topMatches = Lifecycle.NeverGranted)
    {
        var seeker = JobSeeker.Register(Guid.NewGuid(), TermsAcceptance.AcceptCurrent(BaseClock), BaseClock).Value;
        Apply(matchConsent, seeker.UpdateNotificationConsent, fromHour: 1);
        Apply(followConsent, seeker.UpdateFollowedCompanyNotificationConsent, fromHour: 4);
        Apply(mailConsent, seeker.UpdateNotificationMailConsent, fromHour: 7);
        Apply(criterionConsent, seeker.UpdateCriterionAdMailConsent, fromHour: 7);
        Apply(goodMatches, seeker.UpdateGoodMatchReportMail, fromHour: 7);
        Apply(topMatches, seeker.UpdateTopMatchReportMail, fromHour: 7);
        seeker.SetTopMatchMail(topMatchMailOn, Later(10));
        seeker.SetMatchSummaryMail(matchSummaryMailOn, Later(11));
        seeker.SetPeriodicReportMail(reportOn, Later(12));
        return seeker;
    }

    private static bool Granted(Lifecycle lifecycle) =>
        lifecycle is Lifecycle.Granted or Lifecycle.GrantedAgain;

    private static FakeDateTimeProvider Later(int hours) =>
        FakeDateTimeProvider.At(BaseClock.UtcNow.AddHours(hours));
}
