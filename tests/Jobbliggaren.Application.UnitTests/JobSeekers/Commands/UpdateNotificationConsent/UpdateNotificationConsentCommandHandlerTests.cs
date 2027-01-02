using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationConsent;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateNotificationConsent;

// ADR 0080 Vag 4 PR-6 (Beslut 2) — the background-match notification consent write-path
// handler. Mirrors the owner-scoped audited DeleteAccount shape: current-user gate
// (UserId.HasValue), owner-scoped TRACKED load of the JobSeeker via UserId, then a thin
// delegation to the aggregate (jobSeeker.UpdateNotificationConsent) which owns the GDPR consent
// stamping. SaveChanges is the UnitOfWorkBehavior's job — assertions read the tracked entity.
//
// Audit contract (security-auditor Major, ADR 0022): the command is IAuditableCommand and
// returns an outcome echoing the JobSeeker's Id, so AuditBehavior.ExtractAggregateId(response)
// reads it for the audit_log AggregateId. So a success here asserts BOTH success AND
// result.Value.JobSeekerId == jobSeeker.Id.Value (the echoed id that feeds the audit row). The audit row
// itself is written by AuditBehavior (a pipeline concern), proven at the integration level
// (NotificationConsentEndpointTests) where the behavior actually runs.
//
// Typed-error contract (never Swedish message text — localization-fragile): unauthenticated
// → Result.Failure code "JobSeeker.Unauthorized"; no JobSeeker → DomainError.NotFound code
// "JobSeeker.NotFound".
//
// GDPR invariants pinned here (Art. 7): a grant from an "off" stamps NotificationConsentAt, a
// re-grant after a withdrawal included, since the stored matches rest on it (ADR 0208); an opt-out from
// an enabled state stamps NotificationConsentWithdrawnAt (revocation proof).
public class UpdateNotificationConsentCommandHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    // Distinct, ordered instants so "did the timestamp move?" is observable.
    private static readonly FakeDateTimeProvider ClockT0 =
        new(new DateTimeOffset(2026, 6, 24, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 =
        new(new DateTimeOffset(2026, 6, 24, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 =
        new(new DateTimeOffset(2026, 6, 24, 10, 0, 0, TimeSpan.Zero));

    public UpdateNotificationConsentCommandHandlerTests()
    {
        _currentUser.UserId.Returns(_userId);
    }

    private static async Task<JobSeeker> SeedSeekerAsync(AppDbContext db, Guid userId)
    {
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(ClockT0), ClockT0).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);
        return seeker;
    }

    private UpdateNotificationConsentCommandHandler HandlerWith(
        AppDbContext db, IDateTimeProvider clock) =>
        new(db, _currentUser, clock);

    [Fact]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure()
    {
        var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);
        var handler = new UpdateNotificationConsentCommandHandler(db, currentUser, ClockT0);

        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: true),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
    }

    [Fact]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound()
    {
        var db = TestAppDbContextFactory.Create();
        var handler = HandlerWith(db, ClockT0);

        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: true),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.NotFound");
    }

    [Fact]
    public async Task Handle_WhenEnabling_StampsConsent_AndEchoesJobSeekerId()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        var handler = HandlerWith(db, ClockT1);

        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: true),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        // The echoed id feeds the audit_log AggregateId (AuditBehavior.ExtractAggregateId).
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        // Art. 7(1) — the opt-in evidence is stamped at the consent instant.
        prefs.NotificationConsentAt.ShouldBe(ClockT1.UtcNow);
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WhenDisablingFromEnabled_StampsWithdrawal_AndKeepsConsentAt()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        // Pre-state: enabled at T1 (consent stamped).
        seeker.UpdateNotificationConsent(enabled: true, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        // Act: opt-out at T2.
        var handler = HandlerWith(db, ClockT2);
        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: false),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        // Art. 7(3) — the revocation time is recorded at the opt-out instant.
        prefs.NotificationConsentWithdrawnAt.ShouldBe(ClockT2.UtcNow);
        // The original opt-in evidence is preserved (Art. 7(1) — immutable).
        prefs.NotificationConsentAt.ShouldBe(ClockT1.UtcNow);
    }

    [Fact]
    public async Task Handle_WhenReEnablingAfterWithdrawal_ClearsWithdrawal_AndStampsTheNewGrant()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        // Enable at T0 (first opt-in evidence) → disable at T1 (withdrawal).
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationConsent(enabled: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        // Act: re-enable at T2.
        var handler = HandlerWith(db, ClockT2);
        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: true),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        prefs.NotificationConsentWithdrawnAt.ShouldBeNull();
        // The matches stored from now on rest on this grant (Art. 7(1), ADR 0208).
        prefs.NotificationConsentAt.ShouldBe(ClockT2.UtcNow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_LeavesDigestCadenceUnchanged(bool enabled)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: !enabled, ClockT0);
        seeker.SetDigestCadence(DigestCadence.Daily, ClockT0);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationConsentCommand(Enabled: enabled), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        prefs.BackgroundMatchNotificationsEnabled.ShouldBe(enabled);
        prefs.DigestCadence.ShouldBe(DigestCadence.Daily);
    }

    // The audit row records the user's act, not the resulting state: a switch turned off on an
    // already-withdrawn consent changes nothing on Preferences and is still recorded as `false`.
    [Theory]
    [InlineData(true, "{\"enabled\":true,\"mailsEnded\":[]}")]
    [InlineData(false, "{\"enabled\":false,\"mailsEnded\":[]}")]
    public void BuildAuditPayload_RecordsTheRequestedEnabled(bool enabled, string expected)
    {
        var payload = new UpdateNotificationConsentCommand(Enabled: enabled).BuildAuditPayload(
            Result.Success(new NotificationConsentOutcome(Guid.NewGuid(), [])), Substitute.For<IIdentifierPseudonymizer>());

        payload.ShouldBe(expected);
    }

    // ADR 0217 — the watch takes the mails about matches with it, and the row names the ones that stood.
    [Fact]
    public async Task Handle_WhenWithdrawing_EndsTheMailsAboutMatches_AndTheAuditPayloadNamesThem()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.TurnWatchAndEveryMailOn(ClockT0);
        seeker.SetMail(MailChoice.GoodMatchInReport, on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var command = new UpdateNotificationConsentCommand(Enabled: false);

        var result = await HandlerWith(db, ClockT2).Handle(command, CancellationToken.None);

        result.Value.MailsEnded.ShouldBe(
            [MailChoice.TopMatch, MailChoice.TopMatchInReport, MailChoice.StrongMatchInReport]);
        command.BuildAuditPayload(result, Substitute.For<IIdentifierPseudonymizer>()).ShouldBe(
            "{\"enabled\":false,\"mailsEnded\":[\"topMatch\",\"topMatchInReport\",\"strongMatchInReport\"]}");
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        foreach (var ended in result.Value.MailsEnded)
            prefs.Mail(ended).ShouldBe((false, ClockT0.UtcNow, ClockT2.UtcNow));
        prefs.Mail(MailChoice.GoodMatchInReport).ShouldBe((false, ClockT0.UtcNow, ClockT1.UtcNow));
        prefs.Mail(MailChoice.FollowedCompany).ShouldBe((true, ClockT0.UtcNow, null));
        prefs.Mail(MailChoice.CriterionAds).ShouldBe((true, ClockT0.UtcNow, null));
    }

    // A later yes to the watch gives back no mail, and ends none.
    [Fact]
    public async Task Handle_WhenEnablingAgain_EndsNoMail_AndBringsNoneBack()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.TurnWatchAndEveryMailOn(ClockT0);
        seeker.UpdateNotificationConsent(enabled: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationConsentCommand(Enabled: true), CancellationToken.None);

        result.Value.MailsEnded.ShouldBeEmpty();
        var prefs = db.JobSeekers.Single(js => js.UserId == _userId).Preferences;
        foreach (var mail in MailChoices.OfMatches)
            prefs.Mail(mail).ShouldBe((false, ClockT0.UtcNow, ClockT1.UtcNow));
    }

    [Fact]
    public async Task Handle_IsOwnerScoped_DoesNotTouchOtherUsersConsent()
    {
        var db = TestAppDbContextFactory.Create();
        var ownSeeker = await SeedSeekerAsync(db, _userId);
        var otherUserId = Guid.NewGuid();
        var otherSeeker = await SeedSeekerAsync(db, otherUserId);
        var handler = HandlerWith(db, ClockT1);

        var result = await handler.Handle(
            new UpdateNotificationConsentCommand(Enabled: true),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        // The echoed audit id is the ACTING user's JobSeeker, never the other user's.
        result.Value.JobSeekerId.ShouldBe(ownSeeker.Id.Value);
        result.Value.JobSeekerId.ShouldNotBe(otherSeeker.Id.Value);
        var untouched = db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences;
        // Default OFF (opt-in) — the other user's consent must remain untouched.
        untouched.BackgroundMatchNotificationsEnabled.ShouldBeFalse();
        untouched.NotificationConsentAt.ShouldBeNull();
        otherSeeker.Id.ShouldBe(db.JobSeekers.Single(js => js.UserId == otherUserId).Id);
    }

    // ADR 0208 (#2138) — the consent is the rows' only basis, so a withdrawal deletes them in the same save.
    [Fact]
    public async Task Handle_WhenWithdrawing_DeletesTheUsersStoredMatches_AndNoOneElses()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        var otherUserId = Guid.NewGuid();
        await SeedSeekerAsync(db, otherUserId);
        SeedMatch(db, _userId, NotifiableMatchGrade.Good);
        SeedMatch(db, _userId, NotifiableMatchGrade.Top);
        SeedMatch(db, otherUserId, NotifiableMatchGrade.Strong);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT1).Handle(
            new UpdateNotificationConsentCommand(Enabled: false), CancellationToken.None);
        await db.SaveChangesAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        db.UserJobAdMatches.Select(match => match.UserId).ToList().ShouldBe([otherUserId]);
    }

    [Fact]
    public async Task Handle_WhenEnabledAgainWhileOn_KeepsTheStoredMatches()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        SeedMatch(db, _userId, NotifiableMatchGrade.Good);
        await db.SaveChangesAsync(CancellationToken.None);

        await HandlerWith(db, ClockT1).Handle(
            new UpdateNotificationConsentCommand(Enabled: true), CancellationToken.None);
        await db.SaveChangesAsync(CancellationToken.None);

        db.UserJobAdMatches.Count().ShouldBe(1);
    }

    private static void SeedMatch(AppDbContext db, Guid userId, NotifiableMatchGrade grade) =>
        db.UserJobAdMatches.Add(UserJobAdMatch.Create(userId, JobAdId.New(), grade, [], ClockT0).Value);
}
