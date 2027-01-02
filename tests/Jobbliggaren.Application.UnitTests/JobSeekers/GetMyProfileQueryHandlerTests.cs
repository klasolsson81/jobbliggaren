using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobSeekers.Queries.GetMyProfile;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.TestSupport;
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
        seeker.SetMail(MailChoice.FollowedCompany, on: true, FakeDateTimeProvider.Default);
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

    // ADR 0217 (#1665) — each mail projects its own flag and no other's, and a fresh account has every one off.
    [Fact]
    public async Task Handle_WhenNothingWasEverSet_ProjectsEveryMailOff()
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        db.JobSeekers.Add(JobSeeker.Register(
            userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

        MailsOn(result.ShouldNotBeNull()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(MailChoice.TopMatch)]
    [InlineData(MailChoice.TopMatchInReport)]
    [InlineData(MailChoice.StrongMatchInReport)]
    [InlineData(MailChoice.GoodMatchInReport)]
    [InlineData(MailChoice.FollowedCompany)]
    [InlineData(MailChoice.CriterionAds)]
    public async Task Handle_OverOneMailsLifecycle_ProjectsThatMailAlone(MailChoice mail)
    {
        var userId = Guid.NewGuid();
        var db = TestAppDbContextFactory.Create();
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationConsent(enabled: true, clock);
        db.JobSeekers.Add(seeker);

        foreach (var (on, hour) in new[] { (true, 1), (false, 2), (true, 3) })
        {
            seeker.SetMail(mail, on, new FakeDateTimeProvider(clock.UtcNow.AddHours(hour)));
            await db.SaveChangesAsync(CancellationToken.None);

            var result = await HandlerFor(db, userId).Handle(new GetMyProfileQuery(), CancellationToken.None);

            MailsOn(result.ShouldNotBeNull()).ShouldBe(on ? [mail] : []);
            result.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        }
    }

    private static List<MailChoice> MailsOn(JobSeekerProfileDto profile) =>
    [
        .. new (MailChoice Mail, bool On)[]
        {
            (MailChoice.TopMatch, profile.TopMatchMailEnabled),
            (MailChoice.TopMatchInReport, profile.TopMatchReportMailEnabled),
            (MailChoice.StrongMatchInReport, profile.StrongMatchReportMailEnabled),
            (MailChoice.GoodMatchInReport, profile.GoodMatchReportMailEnabled),
            (MailChoice.FollowedCompany, profile.FollowedCompanyNotificationsEnabled),
            (MailChoice.CriterionAds, profile.CriterionAdMailConsentEnabled),
        }.Where(mail => mail.On).Select(mail => mail.Mail),
    ];

    private static GetMyProfileQueryHandler HandlerFor(IAppDbContext db, Guid userId)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(userId);
        return new GetMyProfileQueryHandler(db, currentUser);
    }
}
