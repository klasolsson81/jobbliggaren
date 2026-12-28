using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateCriterionAdMailConsent;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateCriterionAdMailConsent;

/// <summary>
/// #1665 — the Branschbevakning mail consent's write path: owner-scoped, tracked load, delegation to
/// <see cref="JobSeeker.UpdateCriterionAdMailConsent"/>, and the echoed id that feeds the audit row. The audit row
/// itself is written by the pipeline and is pinned in <c>CriterionAdMailConsentEndpointTests</c>.
/// </summary>
public class UpdateCriterionAdMailConsentCommandHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    private static readonly FakeDateTimeProvider ClockT0 =
        new(new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 =
        new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 =
        new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));

    public UpdateCriterionAdMailConsentCommandHandlerTests()
    {
        _currentUser.UserId.Returns(_userId);
    }

    private static async Task<JobSeeker> SeedSeekerAsync(AppDbContext db, Guid userId)
    {
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(ClockT0), ClockT0).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);
        return seeker;
    }

    private UpdateCriterionAdMailConsentCommandHandler HandlerWith(AppDbContext db, IDateTimeProvider clock) =>
        new(db, _currentUser, clock);

    private Preferences StoredPreferences(AppDbContext db) =>
        db.JobSeekers.Single(js => js.UserId == _userId).Preferences;

    [Fact]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure()
    {
        var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);

        var result = await new UpdateCriterionAdMailConsentCommandHandler(db, currentUser, ClockT0)
            .Handle(new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound()
    {
        var db = TestAppDbContextFactory.Create();

        var result = await HandlerWith(db, ClockT0).Handle(
            new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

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
            new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(seeker.Id.Value);
        var prefs = StoredPreferences(db);
        prefs.CriterionAdMailConsentEnabled.ShouldBeTrue();
        prefs.CriterionAdMailConsentAt.ShouldBe(ClockT1.UtcNow);
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WhenWithdrawingFromGranted_StampsTheWithdrawal_AndKeepsConsentAt()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateCriterionAdMailConsent(enabled: true, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateCriterionAdMailConsentCommand(Enabled: false), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(seeker.Id.Value);
        var prefs = StoredPreferences(db);
        prefs.CriterionAdMailConsentEnabled.ShouldBeFalse();
        prefs.CriterionAdMailConsentAt.ShouldBe(ClockT1.UtcNow);
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBe(ClockT2.UtcNow);
    }

    [Fact]
    public async Task Handle_WhenRegrantingAfterWithdrawal_ClearsTheWithdrawal_AndStampsConsentAtAnew()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateCriterionAdMailConsent(enabled: true, ClockT0);
        seeker.UpdateCriterionAdMailConsent(enabled: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var prefs = StoredPreferences(db);
        prefs.CriterionAdMailConsentEnabled.ShouldBeTrue();
        prefs.CriterionAdMailConsentWithdrawnAt.ShouldBeNull();
        prefs.CriterionAdMailConsentAt.ShouldBe(ClockT2.UtcNow);
    }

    // #1665: the aggregate decides, on the row the handler read, and a refusal reaches the client as a 409.
    [Fact]
    public async Task Handle_GrantWhileTheReportIsOff_IsAConflict_AndWritesNothing()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.SetPeriodicReportMail(on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        StoredPreferences(db).ShouldBe(before);
    }

    // the command writes this consent's triple and nothing else, with every other control the user owns
    // moved off its default first.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_InEitherDirection_WritesTheConsentTripleAndNothingElse(bool enabled)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, ClockT1);
        seeker.UpdateCriterionAdMailConsent(enabled: !enabled, ClockT0);
        seeker.SetTopMatchMail(on: false, ClockT1);
        seeker.SetDigestCadence(DigestCadence.Daily, ClockT1).IsSuccess.ShouldBeTrue();
        seeker.SetNotificationFeed(on: false, ClockT1);
        seeker.SetNotificationFeedMatches(on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await HandlerWith(db, ClockT2).Handle(
            new UpdateCriterionAdMailConsentCommand(Enabled: enabled), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var after = StoredPreferences(db);
        after.CriterionAdMailConsentEnabled.ShouldBe(enabled);
        after.ShouldBe(before with
        {
            CriterionAdMailConsentEnabled = enabled,
            CriterionAdMailConsentAt = enabled ? ClockT2.UtcNow : ClockT0.UtcNow,
            CriterionAdMailConsentWithdrawnAt = enabled ? null : ClockT2.UtcNow,
        });
    }

    [Theory]
    [InlineData(true, "{\"enabled\":true}")]
    [InlineData(false, "{\"enabled\":false}")]
    public void BuildAuditPayload_IsExactlyTheRequestedEnabled(bool enabled, string expected)
    {
        var payload = new UpdateCriterionAdMailConsentCommand(Enabled: enabled).BuildAuditPayload(
            Result.Success(Guid.NewGuid()), Substitute.For<IIdentifierPseudonymizer>());

        payload.ShouldBe(expected);
    }

    [Fact]
    public void Command_IsAuditedAsCriterionAdMailConsentUpdatedOnTheJobSeeker()
    {
        var command = new UpdateCriterionAdMailConsentCommand(Enabled: false);

        command.EventType.ShouldBe("JobSeeker.CriterionAdMailConsentUpdated");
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
            new UpdateCriterionAdMailConsentCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(ownSeeker.Id.Value);
        result.Value.ShouldNotBe(otherSeeker.Id.Value);
        var untouched = db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences;
        untouched.CriterionAdMailConsentEnabled.ShouldBeFalse();
        untouched.CriterionAdMailConsentAt.ShouldBeNull();
    }
}
