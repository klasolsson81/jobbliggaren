using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateNotificationMailConsent;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateNotificationMailConsent;

/// <summary>
/// #2413 — the e-mail consent's write path: owner-scoped, tracked load, delegation to
/// <see cref="JobSeeker.UpdateNotificationMailConsent"/>, and the echoed id that feeds the audit row. The audit row
/// itself is written by the pipeline and is pinned in <c>NotificationMailConsentEndpointTests</c>.
/// </summary>
public class UpdateNotificationMailConsentCommandHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    private static readonly FakeDateTimeProvider ClockT0 =
        new(new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 =
        new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 =
        new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));

    public UpdateNotificationMailConsentCommandHandlerTests()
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

    private UpdateNotificationMailConsentCommandHandler HandlerWith(AppDbContext db, IDateTimeProvider clock) =>
        new(db, _currentUser, clock);

    private Preferences StoredPreferences(AppDbContext db) =>
        db.JobSeekers.Single(js => js.UserId == _userId).Preferences;

    [Fact]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure()
    {
        var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);

        var result = await new UpdateNotificationMailConsentCommandHandler(db, currentUser, ClockT0)
            .Handle(new UpdateNotificationMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound()
    {
        var db = TestAppDbContextFactory.Create();

        var result = await HandlerWith(db, ClockT0).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.NotFound");
        result.Error.Kind.ShouldBe(ErrorKind.NotFound);
    }

    [Fact]
    public async Task Handle_WhenGranting_StampsTheConsent_AndEchoesJobSeekerId()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);

        var result = await HandlerWith(db, ClockT1).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        var prefs = StoredPreferences(db);
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentAt.ShouldBe(ClockT1.UtcNow);
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WhenWithdrawingFromGranted_StampsTheWithdrawal_AndKeepsConsentAt()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: false), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        var prefs = StoredPreferences(db);
        prefs.NotificationMailConsentEnabled.ShouldBeFalse();
        prefs.NotificationMailConsentAt.ShouldBe(ClockT1.UtcNow);
        prefs.NotificationMailConsentWithdrawnAt.ShouldBe(ClockT2.UtcNow);
    }

    [Fact]
    public async Task Handle_WhenRegrantingAfterWithdrawal_ClearsTheWithdrawal_AndDoesNotMoveConsentAt()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var prefs = StoredPreferences(db);
        prefs.NotificationMailConsentEnabled.ShouldBeTrue();
        prefs.NotificationMailConsentWithdrawnAt.ShouldBeNull();
        prefs.NotificationMailConsentAt.ShouldBe(ClockT0.UtcNow);
    }

    // T5: the command writes the e-mail consent's triple and nothing else, with every other control the user owns
    // moved off its default first. The consents that end with it are off here and in the next test.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_InEitherDirection_WritesTheMailConsentTripleAndNothingElse(bool enabled)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, ClockT1);
        seeker.UpdateNotificationMailConsent(enabled: !enabled, ClockT0);
        seeker.SetTopMatchMail(on: false, ClockT1);
        seeker.SetDigestCadence(DigestCadence.Daily, ClockT1).IsSuccess.ShouldBeTrue();
        seeker.SetNotificationFeed(on: false, ClockT1);
        seeker.SetNotificationFeedMatches(on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: enabled), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var after = StoredPreferences(db);
        after.NotificationMailConsentEnabled.ShouldBe(enabled);
        after.ShouldBe(before with
        {
            NotificationMailConsentEnabled = enabled,
            NotificationMailConsentAt = ClockT0.UtcNow,
            NotificationMailConsentWithdrawnAt = enabled ? null : ClockT2.UtcNow,
        });
        after.NotificationMailConsentCarriedOverAt.ShouldBeNull();
    }

    // #1665: one save withdraws the e-mail consent and the consents that stood, and the outcome names them for the audit row.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Handle_Withdrawal_ReportsWhichConsentsItTookWithIt(bool followedCompany, bool criterionAd)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        if (followedCompany)
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        if (criterionAd)
            seeker.UpdateCriterionAdMailConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: false), CancellationToken.None);

        result.Value.Withdrawn.ShouldBe(new WatchMailConsentsWithdrawn(followedCompany, criterionAd));
        var prefs = StoredPreferences(db);
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        prefs.CriterionAdMailConsentEnabled.ShouldBeFalse();
    }

    private async Task<(ReportMatchesTurnedOn TurnedOn, Preferences Stored)> SendAsync(
        AppDbContext db, IDateTimeProvider clock, bool enabled, string? textVersion)
    {
        var result = await HandlerWith(db, clock).Handle(
            new UpdateNotificationMailConsentCommand(enabled, textVersion), CancellationToken.None);
        result.IsSuccess.ShouldBeTrue();
        return (result.Value.TurnedOn, StoredPreferences(db));
    }

    // #1665: a first yes under a text that covers Top and Good matches in the report. "2" is a page still open over the release of "3".
    [Theory]
    [InlineData("2")]
    [InlineData("3")]
    public async Task Handle_FirstGrantWithAKnownTextVersion_TurnsTheTopAndGoodMatchesOnWithTheSameStamp(string textVersion)
    {
        var db = TestAppDbContextFactory.Create();
        await SeedSeekerAsync(db, _userId);

        var (turnedOn, stored) = await SendAsync(
            db, ClockT1, enabled: true, textVersion);

        turnedOn.ShouldBe(new ReportMatchesTurnedOn(Top: true, Good: true));
        stored.NotificationMailConsentEnabled.ShouldBeTrue();
        stored.GoodMatchReportMailEnabled.ShouldBeTrue();
        stored.TopMatchReportMailEnabled.ShouldBeTrue();
        stored.GoodMatchReportMailAt.ShouldBe(ClockT1.UtcNow);
        stored.TopMatchReportMailAt.ShouldBe(ClockT1.UtcNow);
    }

    // An older page still open in a browser, and anything else a client may send.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("4")]
    [InlineData(" 2")]
    [InlineData(" 3")]
    public async Task Handle_GrantWithoutAKnownTextVersion_SavesTheConsentAndLeavesTheTopAndGoodMatchesOff(string? textVersion)
    {
        var db = TestAppDbContextFactory.Create();
        await SeedSeekerAsync(db, _userId);

        var (turnedOn, stored) = await SendAsync(db, ClockT1, enabled: true, textVersion);

        turnedOn.ShouldBe(new ReportMatchesTurnedOn(Top: false, Good: false));
        stored.NotificationMailConsentEnabled.ShouldBeTrue();
        stored.NotificationMailConsentAt.ShouldBe(ClockT1.UtcNow);
        stored.GoodMatchReportMailEnabled.ShouldBeFalse();
        stored.TopMatchReportMailEnabled.ShouldBeFalse();
        stored.GoodMatchReportMailAt.ShouldBeNull();
        stored.TopMatchReportMailAt.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WithdrawalWithTheKnownTextVersion_NeverTouchesTheTopAndGoodMatches()
    {
        var db = TestAppDbContextFactory.Create();
        await SeedSeekerAsync(db, _userId);
        await SendAsync(db, ClockT1, enabled: true, UpdateNotificationMailConsentCommand.CurrentTextVersion);

        var (turnedOn, stored) = await SendAsync(
            db, ClockT2, enabled: false, UpdateNotificationMailConsentCommand.CurrentTextVersion);

        turnedOn.ShouldBe(new ReportMatchesTurnedOn(Top: false, Good: false));
        stored.NotificationMailConsentEnabled.ShouldBeFalse();
        stored.GoodMatchReportMailEnabled.ShouldBeTrue();
        stored.TopMatchReportMailEnabled.ShouldBeTrue();
        stored.GoodMatchReportMailAt.ShouldBe(ClockT1.UtcNow);
        stored.TopMatchReportMailAt.ShouldBe(ClockT1.UtcNow);
        stored.GoodMatchReportMailWithdrawnAt.ShouldBeNull();
        stored.TopMatchReportMailWithdrawnAt.ShouldBeNull();
    }

    // The row says what was asked, under which text, and what it turned on. What the client wrote is never stored.
    [Theory]
    [InlineData(true, null, false, false, "{\"enabled\":true,\"textVersion\":null,\"goodMatchReportMailTurnedOn\":false,\"topMatchReportMailTurnedOn\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "2", true, false, "{\"enabled\":true,\"textVersion\":\"2\",\"goodMatchReportMailTurnedOn\":false,\"topMatchReportMailTurnedOn\":true,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "2", false, true, "{\"enabled\":true,\"textVersion\":\"2\",\"goodMatchReportMailTurnedOn\":true,\"topMatchReportMailTurnedOn\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "2", true, true, "{\"enabled\":true,\"textVersion\":\"2\",\"goodMatchReportMailTurnedOn\":true,\"topMatchReportMailTurnedOn\":true,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "3", true, true, "{\"enabled\":true,\"textVersion\":\"3\",\"goodMatchReportMailTurnedOn\":true,\"topMatchReportMailTurnedOn\":true,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "2", false, false, "{\"enabled\":true,\"textVersion\":\"2\",\"goodMatchReportMailTurnedOn\":false,\"topMatchReportMailTurnedOn\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(true, "anna@example.com", false, false, "{\"enabled\":true,\"textVersion\":\"unknown\",\"goodMatchReportMailTurnedOn\":false,\"topMatchReportMailTurnedOn\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(false, null, false, false, "{\"enabled\":false,\"textVersion\":null,\"goodMatchReportMailTurnedOn\":false,\"topMatchReportMailTurnedOn\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    public void BuildAuditPayload_CarriesTheRequestTheKnownVersionAndTheOutcome(
        bool enabled, string? textVersion, bool top, bool good, string expected)
    {
        var payload = new UpdateNotificationMailConsentCommand(enabled, textVersion).BuildAuditPayload(
            Result.Success(new NotificationMailConsentOutcome(Guid.NewGuid(), new ReportMatchesTurnedOn(top, good), default)),
            Substitute.For<IIdentifierPseudonymizer>());

        payload.ShouldBe(expected);
    }

    // Each flag on its own, so a row that named the wrong consent would show.
    [Theory]
    [InlineData(true, false, "\"followedCompanyConsentWithdrawn\":true,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(false, true, "\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":true}")]
    [InlineData(true, true, "\"followedCompanyConsentWithdrawn\":true,\"criterionAdMailConsentWithdrawn\":true}")]
    public void BuildAuditPayload_OfAWithdrawal_SaysWhichConsentsItTookWithIt(
        bool followedCompany, bool criterionAd, string expectedEnd)
    {
        var payload = new UpdateNotificationMailConsentCommand(Enabled: false).BuildAuditPayload(
            Result.Success(new NotificationMailConsentOutcome(
                Guid.NewGuid(), default, new WatchMailConsentsWithdrawn(followedCompany, criterionAd))),
            Substitute.For<IIdentifierPseudonymizer>());

        payload.ShouldNotBeNull().ShouldEndWith(expectedEnd);
    }

    // A name of its own, never the retired pause's "JobSeeker.NotificationMailUpdated": those rows record a pause.
    [Fact]
    public void Command_IsAuditedAsNotificationMailConsentUpdatedOnTheJobSeeker()
    {
        var command = new UpdateNotificationMailConsentCommand(Enabled: false);

        command.EventType.ShouldBe("JobSeeker.NotificationMailConsentUpdated");
        command.AggregateType.ShouldBe("JobSeeker");
        command.ShouldBeAssignableTo<IAuthenticatedRequest>();
        command.ShouldBeAssignableTo<IReplayOnConcurrencyConflict>();
    }

    [Fact]
    public async Task Handle_IsOwnerScoped_DoesNotTouchOtherUsersConsent()
    {
        var db = TestAppDbContextFactory.Create();
        var ownSeeker = await SeedSeekerAsync(db, _userId);
        var otherUserId = Guid.NewGuid();
        var otherSeeker = await SeedSeekerAsync(db, otherUserId);

        var result = await HandlerWith(db, ClockT1).Handle(
            new UpdateNotificationMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(ownSeeker.Id.Value);
        result.Value.JobSeekerId.ShouldNotBe(otherSeeker.Id.Value);
        var untouched = db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences;
        untouched.NotificationMailConsentEnabled.ShouldBeFalse();
        untouched.NotificationMailConsentAt.ShouldBeNull();
    }
}
