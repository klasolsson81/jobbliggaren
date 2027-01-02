using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.JobSeekers.Commands.UpdateMailChoices;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobSeekers.Commands.UpdateMailChoices;

/// <summary>
/// ADR 0217 (#1665) — the one write path of the six notification mails: owner-scoped, a mail that is not named is left as it
/// is, a mail about matches needs the watch, and the audit row says what was asked for. The row itself is written by the
/// pipeline and is pinned in <c>MailChoicesEndpointTests</c>.
/// </summary>
public class UpdateMailChoicesCommandHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly AppDbContext _db = TestAppDbContextFactory.Create();
    private readonly Guid _userId = Guid.NewGuid();

    private static readonly FakeDateTimeProvider ClockT0 = new(new DateTimeOffset(2027, 1, 2, 8, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT1 = new(new DateTimeOffset(2027, 1, 2, 9, 0, 0, TimeSpan.Zero));
    private static readonly FakeDateTimeProvider ClockT2 = new(new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero));

    public UpdateMailChoicesCommandHandlerTests() => _currentUser.UserId.Returns(_userId);

    public static TheoryData<MailChoice> EveryMail() => [.. Enum.GetValues<MailChoice>()];

    public static TheoryData<MailChoice> EveryMailOfMatches() => [.. MailChoices.OfMatches];

    internal static UpdateMailChoicesCommand Command(MailChoice mail, bool on, bool grantsWatch = false) => mail switch
    {
        MailChoice.TopMatch => new(TopMatch: on, GrantsWatch: grantsWatch),
        MailChoice.TopMatchInReport => new(TopMatchInReport: on, GrantsWatch: grantsWatch),
        MailChoice.StrongMatchInReport => new(StrongMatchInReport: on, GrantsWatch: grantsWatch),
        MailChoice.GoodMatchInReport => new(GoodMatchInReport: on, GrantsWatch: grantsWatch),
        MailChoice.FollowedCompany => new(FollowedCompany: on, GrantsWatch: grantsWatch),
        MailChoice.CriterionAds => new(CriterionAds: on, GrantsWatch: grantsWatch),
        _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, null),
    };

    private async Task<JobSeeker> SeedSeekerAsync(Guid userId, Action<JobSeeker>? earlierActs = null)
    {
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(ClockT0), ClockT0).Value;
        earlierActs?.Invoke(seeker);
        _db.JobSeekers.Add(seeker);
        await _db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return seeker;
    }

    private async Task<Result<MailChoicesOutcome>> HandleAsync(UpdateMailChoicesCommand command, IDateTimeProvider clock) =>
        await new UpdateMailChoicesCommandHandler(_db, _currentUser, clock)
            .Handle(command, TestContext.Current.CancellationToken);

    private Preferences Stored => _db.JobSeekers.Single(js => js.UserId == _userId).Preferences;

    [Fact]
    public async Task Handle_WhenUserIdIsNull_ReturnsUnauthorizedValidationFailure()
    {
        _currentUser.UserId.Returns((Guid?)null);

        var result = await HandleAsync(Command(MailChoice.FollowedCompany, on: true), ClockT0);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.Unauthorized");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public async Task Handle_WhenNoJobSeekerForUser_ReturnsNotFound()
    {
        var result = await HandleAsync(Command(MailChoice.FollowedCompany, on: true), ClockT0);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.NotFound");
        result.Error.Kind.ShouldBe(ErrorKind.NotFound);
    }

    // On, off and on again, with the watch and every other mail on and another control moved off its default.
    [Theory]
    [MemberData(nameof(EveryMail))]
    public async Task Handle_EachMailOnOffAndOn_WritesItsOwnTripleAndNothingElse(MailChoice mail)
    {
        var seeker = await SeedSeekerAsync(_userId, seeker =>
        {
            seeker.UpdateNotificationConsent(enabled: true, ClockT0);
            foreach (var other in Enum.GetValues<MailChoice>().Where(other => other != mail))
                seeker.SetMail(other, on: true, ClockT0);
            seeker.SetDigestCadence(DigestCadence.Daily, ClockT0).IsSuccess.ShouldBeTrue();
            seeker.SetNotificationFeedMatches(on: false, ClockT0);
        });
        var before = Stored;

        foreach (var (on, clock, triple) in new (bool, FakeDateTimeProvider, (bool, DateTimeOffset?, DateTimeOffset?))[]
                 {
                     (true, ClockT0, (true, ClockT0.UtcNow, null)),
                     (false, ClockT1, (false, ClockT0.UtcNow, ClockT1.UtcNow)),
                     (true, ClockT2, (true, ClockT2.UtcNow, null)),
                 })
        {
            var result = await HandleAsync(Command(mail, on), clock);

            result.Value.ShouldBe(new MailChoicesOutcome(seeker.Id.Value, WatchGranted: false));
            Stored.Mail(mail).ShouldBe(triple);
            Stored.ShouldBe(WithMail(before, mail, triple));
        }
    }

    [Fact]
    public async Task Handle_SeveralMailsInOneCall_TurnsExactlyThoseOnOrOff()
    {
        await SeedSeekerAsync(_userId, seeker => seeker.UpdateNotificationConsent(enabled: true, ClockT0));

        (await HandleAsync(new(TopMatch: true, StrongMatchInReport: true, CriterionAds: true), ClockT1)).IsSuccess.ShouldBeTrue();
        On(Stored).ShouldBe([MailChoice.TopMatch, MailChoice.StrongMatchInReport, MailChoice.CriterionAds]);

        (await HandleAsync(new(TopMatch: false, CriterionAds: false), ClockT2)).IsSuccess.ShouldBeTrue();
        On(Stored).ShouldBe([MailChoice.StrongMatchInReport]);
    }

    // The page was read before the watch was turned off somewhere else, so the text that covers it was not shown.
    [Theory]
    [MemberData(nameof(EveryMailOfMatches))]
    public async Task Handle_AMailAboutMatchesWithTheWatchOffAndNotGranted_IsAConflictAndWritesNothing(MailChoice mail)
    {
        var seeker = await SeedSeekerAsync(_userId, seeker =>
        {
            seeker.UpdateNotificationConsent(enabled: true, ClockT0);
            seeker.UpdateNotificationConsent(enabled: false, ClockT1);
        });
        var before = (Stored, seeker.UpdatedAt);

        var result = await HandleAsync(Command(mail, on: true) with { FollowedCompany = true }, ClockT2);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("JobSeeker.WatchIsOff");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        (Stored, seeker.UpdatedAt).ShouldBe(before);
        _db.ChangeTracker.HasChanges().ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(EveryMailOfMatches))]
    public async Task Handle_AMailAboutMatchesThatGrantsTheWatch_TurnsBothOnInOneAct(MailChoice mail)
    {
        await SeedSeekerAsync(_userId);

        var result = await HandleAsync(Command(mail, on: true, grantsWatch: true), ClockT1);

        result.Value.WatchGranted.ShouldBeTrue();
        On(Stored).ShouldBe([mail]);
        Stored.Mail(mail).ShouldBe((true, ClockT1.UtcNow, null));
        Stored.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        Stored.NotificationConsentAt.ShouldBe(ClockT1.UtcNow);
        Stored.NotificationConsentGivenWithMail.ShouldBeTrue();
    }

    [Fact]
    public async Task Handle_GrantingTheWatchWhileItIsOn_LeavesItsStamp_AndSaysItWasNotGranted()
    {
        await SeedSeekerAsync(_userId, seeker => seeker.UpdateNotificationConsent(enabled: true, ClockT0));

        var result = await HandleAsync(Command(MailChoice.TopMatch, on: true, grantsWatch: true), ClockT1);

        result.Value.WatchGranted.ShouldBeFalse();
        Stored.NotificationConsentAt.ShouldBe(ClockT0.UtcNow);
        Stored.NotificationConsentGivenWithMail.ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(EveryMail))]
    public async Task Handle_TurningAMailOffWithTheWatchOff_IsNeverRefused(MailChoice mail)
    {
        await SeedSeekerAsync(_userId);

        (await HandleAsync(Command(mail, on: false), ClockT1)).IsSuccess.ShouldBeTrue();

        Stored.Mail(mail).ShouldBe((false, null, null));
    }

    [Fact]
    public async Task Handle_IsOwnerScoped_DoesNotTouchOtherUsersMails()
    {
        var own = await SeedSeekerAsync(_userId);
        var otherUserId = Guid.NewGuid();
        await SeedSeekerAsync(otherUserId);

        var result = await HandleAsync(Command(MailChoice.FollowedCompany, on: true), ClockT1);

        result.Value.JobSeekerId.ShouldBe(own.Id.Value);
        On(_db.JobSeekers.Single(js => js.UserId == otherUserId).Preferences).ShouldBeEmpty();
    }

    // ---------- the audit row ----------

    public static TheoryData<MailChoice, string> TheWireNames() => new()
    {
        { MailChoice.TopMatch, "topMatch" },
        { MailChoice.TopMatchInReport, "topMatchInReport" },
        { MailChoice.StrongMatchInReport, "strongMatchInReport" },
        { MailChoice.GoodMatchInReport, "goodMatchInReport" },
        { MailChoice.FollowedCompany, "followedCompany" },
        { MailChoice.CriterionAds, "criterionAds" },
    };

    [Theory]
    [MemberData(nameof(TheWireNames))]
    public void BuildAuditPayload_NamesTheMailAndWhatWasAskedFor(MailChoice mail, string name)
    {
        foreach (var on in new[] { true, false })
            PayloadOf(Command(mail, on), watchGranted: false)
                .ShouldBe($"{{\"mails\":{{\"{name}\":{(on ? "true" : "false")}}},\"watchGranted\":false}}");
    }

    [Fact]
    public void BuildAuditPayload_SeveralMails_NamesEach_AndWhetherTheActGaveTheWatch() =>
        PayloadOf(new(TopMatch: true, GoodMatchInReport: true, FollowedCompany: true, GrantsWatch: true), watchGranted: true)
            .ShouldBe("{\"mails\":{\"topMatch\":true,\"goodMatchInReport\":true,\"followedCompany\":true},\"watchGranted\":true}");

    // What the act did and not what the client offered: the watch was on already.
    [Fact]
    public void BuildAuditPayload_WatchGranted_IsTheOutcomesAndNotTheRequests() =>
        PayloadOf(new(TopMatch: true, GrantsWatch: true), watchGranted: false)
            .ShouldBe("{\"mails\":{\"topMatch\":true},\"watchGranted\":false}");

    [Fact]
    public void Command_IsAuditedAsMailChoicesUpdatedOnTheJobSeeker()
    {
        var id = Guid.NewGuid();
        var command = Command(MailChoice.TopMatch, on: false);

        command.EventType.ShouldBe("JobSeeker.MailChoicesUpdated");
        command.AggregateType.ShouldBe("JobSeeker");
        command.ExtractAggregateId(Result.Success(new MailChoicesOutcome(id, WatchGranted: false))).ShouldBe(id);
        command.ShouldBeAssignableTo<IAuthenticatedRequest>();
        command.ShouldBeAssignableTo<IReplayOnConcurrencyConflict>();
    }

    private static string? PayloadOf(UpdateMailChoicesCommand command, bool watchGranted) =>
        command.BuildAuditPayload(
            Result.Success(new MailChoicesOutcome(Guid.NewGuid(), watchGranted)), Substitute.For<IIdentifierPseudonymizer>());

    private static List<MailChoice> On(Preferences prefs) =>
        [.. Enum.GetValues<MailChoice>().Where(mail => prefs.Mail(mail).Enabled)];

    private static Preferences WithMail(
        Preferences prefs, MailChoice mail, (bool Enabled, DateTimeOffset? At, DateTimeOffset? WithdrawnAt) triple)
    {
        var (enabled, at, withdrawnAt) = triple;
        return mail switch
        {
            MailChoice.TopMatch => prefs with
            {
                TopMatchMailEnabled = enabled,
                TopMatchMailAt = at,
                TopMatchMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.TopMatchInReport => prefs with
            {
                TopMatchReportMailEnabled = enabled,
                TopMatchReportMailAt = at,
                TopMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.StrongMatchInReport => prefs with
            {
                StrongMatchReportMailEnabled = enabled,
                StrongMatchReportMailAt = at,
                StrongMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.GoodMatchInReport => prefs with
            {
                GoodMatchReportMailEnabled = enabled,
                GoodMatchReportMailAt = at,
                GoodMatchReportMailWithdrawnAt = withdrawnAt,
            },
            MailChoice.FollowedCompany => prefs with
            {
                FollowedCompanyNotificationsEnabled = enabled,
                FollowedCompanyNotificationConsentAt = at,
                FollowedCompanyNotificationConsentWithdrawnAt = withdrawnAt,
            },
            MailChoice.CriterionAds => prefs with
            {
                CriterionAdMailConsentEnabled = enabled,
                CriterionAdMailConsentAt = at,
                CriterionAdMailConsentWithdrawnAt = withdrawnAt,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, null),
        };
    }
}
