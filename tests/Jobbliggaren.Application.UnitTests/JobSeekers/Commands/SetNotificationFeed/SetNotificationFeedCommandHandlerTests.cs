using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeed;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedCriterionAds;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedFollowedAds;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedMatches;
using Jobbliggaren.Application.JobSeekers.Commands.SetNotificationFeedNonTopMatches;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.SetNotificationFeed;

// ADR 0162 (#2130), ADR 0175 D8 (#1663), #2402 - the five bell switches. Same owner-scoped audited shape as the mail pauses (ADR 0164); SaveChanges is
// UnitOfWorkBehavior's, so assertions read the tracked entity. A bell switch writes its own stamp and nothing else.
public class SetNotificationFeedCommandHandlerTests
{
    public enum Switch
    {
        Matches,
        FollowedAds,
        CriterionAds,
        Bell,
        NonTopMatches,
    }

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    private static readonly FakeDateTimeProvider ClockT0 =
        new(new DateTimeOffset(2026, 10, 12, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 =
        new(new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 =
        new(new DateTimeOffset(2026, 10, 12, 10, 0, 0, TimeSpan.Zero));

    public SetNotificationFeedCommandHandlerTests()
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

    private static ValueTask<Result<Guid>> Handle(
        Switch which, AppDbContext db, ICurrentUser currentUser, IDateTimeProvider clock, bool enabled) => which switch
        {
            Switch.Matches => new SetNotificationFeedMatchesCommandHandler(db, currentUser, clock)
                .Handle(new SetNotificationFeedMatchesCommand(enabled), CancellationToken.None),
            Switch.FollowedAds => new SetNotificationFeedFollowedAdsCommandHandler(db, currentUser, clock)
                .Handle(new SetNotificationFeedFollowedAdsCommand(enabled), CancellationToken.None),
            Switch.CriterionAds => new SetNotificationFeedCriterionAdsCommandHandler(db, currentUser, clock)
                .Handle(new SetNotificationFeedCriterionAdsCommand(enabled), CancellationToken.None),
            Switch.Bell => new SetNotificationFeedCommandHandler(db, currentUser, clock)
                .Handle(new SetNotificationFeedCommand(enabled), CancellationToken.None),
            Switch.NonTopMatches => new SetNotificationFeedNonTopMatchesCommandHandler(db, currentUser, clock)
                .Handle(new SetNotificationFeedNonTopMatchesCommand(enabled), CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
        };

    private static DateTimeOffset? Stamp(Preferences preferences, Switch which) => which switch
    {
        Switch.Matches => preferences.NotificationFeedMatchesOffAt,
        Switch.FollowedAds => preferences.NotificationFeedFollowedAdsOffAt,
        Switch.CriterionAds => preferences.NotificationFeedCriterionAdsOffAt,
        Switch.Bell => preferences.NotificationFeedOffAt,
        Switch.NonTopMatches => preferences.NotificationFeedNonTopMatchesOffAt,
        _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
    };

    private static Preferences WithStamp(Preferences preferences, Switch which, DateTimeOffset? stamp) => which switch
    {
        Switch.Matches => preferences with { NotificationFeedMatchesOffAt = stamp },
        Switch.FollowedAds => preferences with { NotificationFeedFollowedAdsOffAt = stamp },
        Switch.CriterionAds => preferences with { NotificationFeedCriterionAdsOffAt = stamp },
        Switch.Bell => preferences with { NotificationFeedOffAt = stamp },
        Switch.NonTopMatches => preferences with { NotificationFeedNonTopMatchesOffAt = stamp },
        _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
    };

    private static void SetSwitch(JobSeeker seeker, Switch which, bool on, IDateTimeProvider clock)
    {
        Action<bool, IDateTimeProvider> set = which switch
        {
            Switch.Matches => seeker.SetNotificationFeedMatches,
            Switch.FollowedAds => seeker.SetNotificationFeedFollowedAds,
            Switch.CriterionAds => seeker.SetNotificationFeedCriterionAds,
            Switch.Bell => seeker.SetNotificationFeed,
            Switch.NonTopMatches => seeker.SetNotificationFeedNonTopMatches,
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
        };
        set(on, clock);
    }

    private Preferences StoredPreferences(AppDbContext db) =>
        db.JobSeekers.Single(js => js.UserId == _userId).Preferences;

    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure(Switch which)
    {
        var db = TestAppDbContextFactory.Create();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns((Guid?)null);

        var result = await Handle(which, db, currentUser, ClockT0, enabled: false);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
    }

    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound(Switch which)
    {
        var db = TestAppDbContextFactory.Create();

        var result = await Handle(which, db, _currentUser, ClockT0, enabled: false);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.NotFound");
    }

    // Everything else the user owns is set first (both consents, a mail pause, the other bell switches), so the assertion
    // sees that only this switch's stamp moved (security V3).
    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_WhenSwitchingOff_StampsOnlyItsOwnSwitch_AndEchoesJobSeekerId(Switch which)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        seeker.SetTopMatchMail(on: false, ClockT0);
        foreach (var other in Enum.GetValues<Switch>().Where(other => other != which))
            SetSwitch(seeker, other, on: false, ClockT0);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await Handle(which, db, _currentUser, ClockT1, enabled: false);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(seeker.Id.Value);
        StoredPreferences(db).ShouldBe(WithStamp(before, which, ClockT1.UtcNow));
    }

    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_WhenSwitchingOnAfterOff_ClearsOnlyItsOwnSwitch_AndEchoesJobSeekerId(Switch which)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        SetSwitch(seeker, which, on: false, ClockT1);
        await db.SaveChangesAsync(CancellationToken.None);
        var before = StoredPreferences(db);

        var result = await Handle(which, db, _currentUser, ClockT2, enabled: true);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(seeker.Id.Value);
        StoredPreferences(db).ShouldBe(WithStamp(before, which, null));
        Stamp(StoredPreferences(db), which).ShouldBeNull();
    }

    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_NeverChangesAConsentField_InEitherDirection(Switch which)
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = await SeedSeekerAsync(db, _userId);
        seeker.UpdateNotificationConsent(enabled: true, ClockT0);
        seeker.UpdateNotificationMailConsent(enabled: true, ClockT0);
        seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, ClockT0).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(CancellationToken.None);
        var consents = StoredPreferences(db);

        await Handle(which, db, _currentUser, ClockT1, enabled: false);
        await Handle(which, db, _currentUser, ClockT2, enabled: true);

        var after = StoredPreferences(db);
        after.BackgroundMatchNotificationsEnabled.ShouldBe(consents.BackgroundMatchNotificationsEnabled);
        after.NotificationConsentAt.ShouldBe(consents.NotificationConsentAt);
        after.NotificationConsentWithdrawnAt.ShouldBe(consents.NotificationConsentWithdrawnAt);
        after.FollowedCompanyNotificationsEnabled.ShouldBe(consents.FollowedCompanyNotificationsEnabled);
        after.FollowedCompanyNotificationConsentAt.ShouldBe(consents.FollowedCompanyNotificationConsentAt);
        after.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(consents.FollowedCompanyNotificationConsentWithdrawnAt);
        after.NotificationMailConsentEnabled.ShouldBe(consents.NotificationMailConsentEnabled);
        after.NotificationMailConsentAt.ShouldBe(consents.NotificationMailConsentAt);
        after.NotificationMailConsentWithdrawnAt.ShouldBe(consents.NotificationMailConsentWithdrawnAt);
    }

    [Theory]
    [InlineData(Switch.Matches, true, "{\"enabled\":true}")]
    [InlineData(Switch.Matches, false, "{\"enabled\":false}")]
    [InlineData(Switch.FollowedAds, true, "{\"enabled\":true}")]
    [InlineData(Switch.FollowedAds, false, "{\"enabled\":false}")]
    [InlineData(Switch.CriterionAds, true, "{\"enabled\":true}")]
    [InlineData(Switch.CriterionAds, false, "{\"enabled\":false}")]
    [InlineData(Switch.Bell, true, "{\"enabled\":true}")]
    [InlineData(Switch.Bell, false, "{\"enabled\":false}")]
    [InlineData(Switch.NonTopMatches, true, "{\"enabled\":true}")]
    [InlineData(Switch.NonTopMatches, false, "{\"enabled\":false}")]
    public void BuildAuditPayload_IsExactlyTheRequestedEnabled(Switch which, bool enabled, string expected)
    {
        var pseudonymizer = Substitute.For<IIdentifierPseudonymizer>();
        var response = Result.Success(Guid.NewGuid());
        var payload = which switch
        {
            Switch.Matches => new SetNotificationFeedMatchesCommand(enabled).BuildAuditPayload(response, pseudonymizer),
            Switch.FollowedAds => new SetNotificationFeedFollowedAdsCommand(enabled).BuildAuditPayload(response, pseudonymizer),
            Switch.CriterionAds => new SetNotificationFeedCriterionAdsCommand(enabled).BuildAuditPayload(response, pseudonymizer),
            Switch.Bell => new SetNotificationFeedCommand(enabled).BuildAuditPayload(response, pseudonymizer),
            Switch.NonTopMatches => new SetNotificationFeedNonTopMatchesCommand(enabled).BuildAuditPayload(response, pseudonymizer),
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, null),
        };

        payload.ShouldBe(expected);
    }

    [Fact]
    public void Commands_AreAuditedUnderTheirOwnStableEventNamesOnTheJobSeeker()
    {
        var matches = new SetNotificationFeedMatchesCommand(Enabled: false);
        var followed = new SetNotificationFeedFollowedAdsCommand(Enabled: false);
        var criterion = new SetNotificationFeedCriterionAdsCommand(Enabled: false);
        var bell = new SetNotificationFeedCommand(Enabled: false);
        var nonTop = new SetNotificationFeedNonTopMatchesCommand(Enabled: false);

        matches.EventType.ShouldBe("JobSeeker.NotificationFeedMatchesUpdated");
        followed.EventType.ShouldBe("JobSeeker.NotificationFeedFollowedAdsUpdated");
        criterion.EventType.ShouldBe("JobSeeker.NotificationFeedCriterionAdsUpdated");
        bell.EventType.ShouldBe("JobSeeker.NotificationFeedUpdated");
        nonTop.EventType.ShouldBe("JobSeeker.NotificationFeedNonTopMatchesUpdated");
        matches.AggregateType.ShouldBe("JobSeeker");
        followed.AggregateType.ShouldBe("JobSeeker");
        criterion.AggregateType.ShouldBe("JobSeeker");
        bell.AggregateType.ShouldBe("JobSeeker");
        nonTop.AggregateType.ShouldBe("JobSeeker");
    }

    [Theory]
    [InlineData(Switch.Matches)]
    [InlineData(Switch.FollowedAds)]
    [InlineData(Switch.CriterionAds)]
    [InlineData(Switch.Bell)]
    [InlineData(Switch.NonTopMatches)]
    public async Task Handle_IsOwnerScoped_DoesNotTouchOtherUsersSwitch(Switch which)
    {
        var db = TestAppDbContextFactory.Create();
        var ownSeeker = await SeedSeekerAsync(db, _userId);
        var otherUserId = Guid.NewGuid();
        var otherSeeker = await SeedSeekerAsync(db, otherUserId);

        var result = await Handle(which, db, _currentUser, ClockT1, enabled: false);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(ownSeeker.Id.Value);
        result.Value.ShouldNotBe(otherSeeker.Id.Value);
        Stamp(db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences, which).ShouldBeNull();
    }
}
