using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobSeekers.Queries.GetMyProfile;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers;

public class GetMyProfileQueryHandlerTests
{
    [Fact]
    public async Task Handle_WhenJobSeekerExists_ReturnsProfile()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();

        var seekerResult = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default);
        db.JobSeekers.Add(seekerResult.Value);
        await db.SaveChangesAsync(CancellationToken.None);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);

        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result!.Id.ShouldBe(seekerResult.Value.Id.Value);
        // A never-set user projects an EMPTY overlay (present, not null/absent) so the FE can
        // .map() it safely (ADR 0079-amendment read-side projection).
        result.PreferredOccupationExperience.ShouldBeEmpty();
    }

    [Fact]
    public async Task Handle_WhenJobSeekerNotFound_ReturnsNull()
    {
        var db = TestAppDbContextFactory.Create();

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(Guid.NewGuid());

        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WhenNotAuthenticated_ReturnsNull()
    {
        var db = TestAppDbContextFactory.Create();

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);

        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldBeNull();
    }

    // ADR 0080 Vag 4 PR-6 — the consent state rides the JobSeekerProfileDto projection (the
    // settings page reads it via GET /profile; there is no dedicated read endpoint). A fresh
    // seeker projects the GDPR-critical opt-in default: notifications OFF, cadence Weekly.
    [Fact]
    public async Task Handle_WhenConsentNeverSet_ProjectsNotificationsOff_AndWeeklyCadence()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();

        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        result.DigestCadence.ShouldBe(DigestCadence.Weekly);
        // ADR 0087 D3/D5 (#311 PR-2b) — the SEPARATE company-follow consent flag also projects its
        // GDPR-critical opt-in default: OFF for a fresh seeker (the follow-consent toggle pre-fill).
        result.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
    }

    // ADR 0080 Vag 4 PR-6 — an enabled seeker's consent flag + chosen cadence are projected so
    // the settings toggle + cadence picker pre-fill the user's current state.
    [Fact]
    public async Task Handle_WhenConsentEnabled_ProjectsEnabled_AndChosenCadence()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();

        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        seeker.UpdateNotificationConsent(enabled: true, FakeDateTimeProvider.Default);
        seeker.SetDigestCadence(DigestCadence.Daily, FakeDateTimeProvider.Default);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        result.DigestCadence.ShouldBe(DigestCadence.Daily);
    }

    // ADR 0087 D3/D5 (#311 PR-2b) — the company-follow consent flag rides the SAME projection
    // (GET /profile; no dedicated read endpoint), INDEPENDENTLY of the background-match flag. A
    // seeker who opted into follow-notifications ONLY must project follow=true while background
    // stays false — the two consents are separate GDPR Art. 6/7 purposes (ADR 0087 D5), and the
    // projection must not conflate them.
    [Fact]
    public async Task Handle_WhenFollowedCompanyConsentEnabledWithoutTheMatchConsent_ProjectsFollowTrue_AndBackgroundFalse()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();

        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, FakeDateTimeProvider.Default);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, FakeDateTimeProvider.Default).IsSuccess.ShouldBeTrue();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        var handler = new GetMyProfileQueryHandler(db, currentUser);

        var result = await handler.Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
        // The other consent purpose is untouched — separate flags, separate opt-ins.
        result.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
    }

    public enum MailSwitch
    {
        TopMatchMail,
        MatchSummaryMail,
        PeriodicReportMail,
    }

    // ADR 0164 (#2107), #2413 — the e-mail consent projects its flag; the mail switches project as on/off,
    // derived from their pause stamps.
    [Fact]
    public async Task Handle_WhenNothingWasEverSet_ProjectsNoMailConsentAndEveryMailSwitchOn()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.NotificationMailConsentEnabled.ShouldBeFalse();
        result.TopMatchMailEnabled.ShouldBeTrue();
        result.MatchSummaryMailEnabled.ShouldBeTrue();
        result.PeriodicReportMailEnabled.ShouldBeTrue();
    }

    [Theory]
    [InlineData(MailSwitch.TopMatchMail)]
    [InlineData(MailSwitch.MatchSummaryMail)]
    [InlineData(MailSwitch.PeriodicReportMail)]
    public async Task Handle_AfterAMailSwitchIsTurnedOff_ProjectsThatOneOffAndTheOthersAndTheConsentOn(MailSwitch turnedOff)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        switch (turnedOff)
        {
            case MailSwitch.TopMatchMail:
                seeker.SetTopMatchMail(on: false, clock);
                break;
            case MailSwitch.MatchSummaryMail:
                seeker.SetMatchSummaryMail(on: false, clock);
                break;
            case MailSwitch.PeriodicReportMail:
                seeker.SetPeriodicReportMail(on: false, clock);
                break;
        }

        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.NotificationMailConsentEnabled.ShouldBeTrue();
        result.TopMatchMailEnabled.ShouldBe(turnedOff != MailSwitch.TopMatchMail);
        result.MatchSummaryMailEnabled.ShouldBe(turnedOff != MailSwitch.MatchSummaryMail);
        result.PeriodicReportMailEnabled.ShouldBe(turnedOff != MailSwitch.PeriodicReportMail);
    }

    // The e-mail consent projects its own flag through grant, withdrawal and a second grant, whatever the match
    // consent is.
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, true)]
    [InlineData(2, false, false)]
    [InlineData(3, false, true)]
    [InlineData(0, true, false)]
    [InlineData(1, true, true)]
    [InlineData(2, true, false)]
    [InlineData(3, true, true)]
    public async Task Handle_OverTheMailConsentLifecycle_ProjectsTheMailConsentAloneOfTheMatchConsent(
        int mailConsentWrites, bool matchConsent, bool expected)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: matchConsent, clock);
        for (var write = 0; write < mailConsentWrites; write++)
            seeker.UpdateNotificationMailConsent(enabled: write % 2 == 0, new FakeDateTimeProvider(clock.UtcNow.AddHours(write + 1)));
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.NotificationMailConsentEnabled.ShouldBe(expected);
        result.BackgroundMatchNotificationsEnabled.ShouldBe(matchConsent);
    }

    // #1665 — the Branschbevakning mail consent projects its own flag. It cannot stand without the e-mail consent.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Handle_ProjectsTheCriterionAdMailConsentsOwnFlag(bool granted, bool mailConsent)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationMailConsent(mailConsent, clock);
        seeker.UpdateCriterionAdMailConsent(granted, clock).IsSuccess.ShouldBeTrue();
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.CriterionAdMailConsentEnabled.ShouldBe(granted);
        result.NotificationMailConsentEnabled.ShouldBe(mailConsent);
        result.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
    }

    // #1665 — the choice of Good matches projects its own flag, whatever the switches around it say.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Handle_ProjectsTheGoodMatchReportMailsOwnFlag(bool chosen, bool summaryMail)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.SetMatchSummaryMail(summaryMail, clock);
        seeker.UpdateGoodMatchReportMail(chosen, clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.GoodMatchReportMailEnabled.ShouldBe(chosen);
        result.MatchSummaryMailEnabled.ShouldBe(summaryMail);
    }

    // #1665 — the same for the Top matches in the report, which the mails sent right away say nothing about.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Handle_ProjectsTheTopMatchReportMailsOwnFlag(bool chosen, bool toppmatchMail)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.SetTopMatchMail(toppmatchMail, clock);
        seeker.UpdateTopMatchReportMail(chosen, clock);
        seeker.UpdateGoodMatchReportMail(!chosen, clock);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        result.ShouldNotBeNull();
        result.TopMatchReportMailEnabled.ShouldBe(chosen);
        result.GoodMatchReportMailEnabled.ShouldBe(!chosen);
        result.TopMatchMailEnabled.ShouldBe(toppmatchMail);
    }

    private static GetMyProfileQueryHandler HandlerFor(IAppDbContext db, Guid userId)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        return new GetMyProfileQueryHandler(db, currentUser);
    }
}
