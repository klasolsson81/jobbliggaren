using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.SetPeriodicReportMail;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.SetPeriodicReportMail;

// ADR 0164 (#1665) — the report's own switch. Same owner-scoped audited shape as the consent handlers;
// SaveChanges is UnitOfWorkBehavior's, so assertions read the tracked entity.
public class SetPeriodicReportMailCommandHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    private static readonly FakeDateTimeProvider ClockT0 =
        new(new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 =
        new(new DateTimeOffset(2026, 10, 11, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 =
        new(new DateTimeOffset(2026, 10, 11, 10, 0, 0, TimeSpan.Zero));

    public SetPeriodicReportMailCommandHandlerTests()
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

    private SetPeriodicReportMailCommandHandler HandlerWith(AppDbContext db, IDateTimeProvider clock) =>
        new(db, _currentUser, clock);

    private Preferences StoredPreferences(AppDbContext db) =>
        db.JobSeekers.Single(js => js.UserId == _userId).Preferences;

    [Fact]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure()
    {
        var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);
        var handler = new SetPeriodicReportMailCommandHandler(db, currentUser, ClockT0);

        var result = await handler.Handle(new SetPeriodicReportMailCommand(Enabled: false), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
    }

    [Fact]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound()
    {
        var db = TestAppDbContextFactory.Create();

        var result = await HandlerWith(db, ClockT0).Handle(
            new SetPeriodicReportMailCommand(Enabled: false), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.NotFound");
    }

    // The other switches are set first, so the assertion sees that only this switch's stamp moved.
    [Fact]
    public async Task Handle_WhenSwitchingOff_StampsOnlyTheReportsPause_AndEchoesJobSeekerId()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.SetTopMatchMail(on: false, ClockT0);
        seeker.SetDigestCadence(DigestCadence.Daily, ClockT0);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await HandlerWith(db, ClockT1).Handle(
            new SetPeriodicReportMailCommand(Enabled: false), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        StoredPreferences(db).ShouldBe(before with { PeriodicReportMailOffAt = ClockT1.UtcNow });
    }

    [Fact]
    public async Task Handle_WhenSwitchingOnAfterOff_ClearsOnlyTheReportsPause_AndEchoesJobSeekerId()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.SetPeriodicReportMail(on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await HandlerWith(db, ClockT2).Handle(
            new SetPeriodicReportMailCommand(Enabled: true), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(seeker.Id.Value);
        StoredPreferences(db).ShouldBe(before with { PeriodicReportMailOffAt = null });
    }

    // One save turns the report off and withdraws the consents that stood, and the outcome names them for the audit row.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Handle_WhenSwitchingOff_ReportsWhichConsentsItTookWithIt(bool followedCompany, bool criterionAd)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        if (followedCompany)
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        if (criterionAd)
            seeker.UpdateCriterionAdMailConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(CancellationToken.None);

        var result = await HandlerWith(db, ClockT1).Handle(
            new SetPeriodicReportMailCommand(Enabled: false), CancellationToken.None);

        result.Value.Withdrawn.ShouldBe(new WatchMailConsentsWithdrawn(followedCompany, criterionAd));
        var prefs = StoredPreferences(db);
        prefs.PeriodicReportMailOffAt.ShouldBe(ClockT1.UtcNow);
        prefs.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        prefs.CriterionAdMailConsentEnabled.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true, false, false, "{\"enabled\":true,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(false, false, false, "{\"enabled\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(false, true, false, "{\"enabled\":false,\"followedCompanyConsentWithdrawn\":true,\"criterionAdMailConsentWithdrawn\":false}")]
    [InlineData(false, false, true, "{\"enabled\":false,\"followedCompanyConsentWithdrawn\":false,\"criterionAdMailConsentWithdrawn\":true}")]
    public void BuildAuditPayload_CarriesTheRequestAndWhatItWithdrew(
        bool enabled, bool followedCompany, bool criterionAd, string expected)
    {
        var payload = new SetPeriodicReportMailCommand(Enabled: enabled).BuildAuditPayload(
            Result.Success(new PeriodicReportMailOutcome(
                Guid.NewGuid(), new WatchMailConsentsWithdrawn(followedCompany, criterionAd))),
            Substitute.For<IIdentifierPseudonymizer>());

        payload.ShouldBe(expected);
    }

    [Fact]
    public void Command_IsAuditedAsPeriodicReportMailUpdatedOnTheJobSeeker()
    {
        var command = new SetPeriodicReportMailCommand(Enabled: false);

        command.EventType.ShouldBe("JobSeeker.PeriodicReportMailUpdated");
        command.AggregateType.ShouldBe("JobSeeker");
    }

    [Fact]
    public async Task Handle_IsOwnerScoped_DoesNotTouchOtherUsersSwitch()
    {
        var db = TestAppDbContextFactory.Create();
        var ownSeeker = await SeedSeekerAsync(db, _userId);
        var otherUserId = Guid.NewGuid();
        var otherSeeker = await SeedSeekerAsync(db, otherUserId);

        var result = await HandlerWith(db, ClockT1).Handle(
            new SetPeriodicReportMailCommand(Enabled: false), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.JobSeekerId.ShouldBe(ownSeeker.Id.Value);
        result.Value.JobSeekerId.ShouldNotBe(otherSeeker.Id.Value);
        db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences.PeriodicReportMailOffAt.ShouldBeNull();
    }
}
