using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.UnitTests.JobAds;
using Shouldly;

namespace Jobbliggaren.Domain.UnitTests.CompanyWatches;

/// <summary>
/// ADR 0175 D5 (#1663) — invariants for <see cref="CompanyWatchCriterionAdHit"/>: the owner comes from the
/// criterion, the clock is read per hit, and the bell's flags start false with nothing in the type able to set
/// them (ADR 0169 V20). #1665: the mail state starts Pending and moves one way, through three guarded transitions.
/// </summary>
public class CompanyWatchCriterionAdHitTests
{
    private static readonly FakeDateTimeProvider Clock = FakeDateTimeProvider.Default;

    private static CompanyWatchCriterion Criterion(Guid userId) =>
        CompanyWatchCriterion.Create(
            userId, CompanyWatchCriteriaSpec.Create(["62010"], ["0180"]).Value, null, Clock).Value;

    [Fact]
    public void Create_TakesTheOwnerAndTheCriterionIdFromTheCriterion()
    {
        var owner = Guid.NewGuid();
        var criterion = Criterion(owner);
        var jobAdId = JobAdId.New();

        var result = CompanyWatchCriterionAdHit.Create(criterion, jobAdId, Clock);

        result.IsSuccess.ShouldBeTrue();
        var hit = result.Value;
        hit.UserId.ShouldBe(owner);
        hit.CompanyWatchCriterionId.ShouldBe(criterion.Id);
        hit.JobAdId.ShouldBe(jobAdId);
        hit.CreatedAt.ShouldBe(Clock.UtcNow);
        hit.Id.Value.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public void Create_ReadsTheClockOnEveryCall()
    {
        var criterion = Criterion(Guid.NewGuid());
        var clock = new SteppingClock(Clock.UtcNow, TimeSpan.FromMilliseconds(1));

        var first = CompanyWatchCriterionAdHit.Create(criterion, JobAdId.New(), clock).Value;
        var second = CompanyWatchCriterionAdHit.Create(criterion, JobAdId.New(), clock).Value;

        second.CreatedAt.ShouldBeGreaterThan(first.CreatedAt);
        clock.Reads.ShouldBe(2);
    }

    [Fact]
    public void Create_WithNullCriterion_Fails()
    {
        var result = CompanyWatchCriterionAdHit.Create(null!, JobAdId.New(), Clock);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("CompanyWatchCriterionAdHit.CriterionRequired");
    }

    [Fact]
    public void Create_WithDefaultJobAdId_Fails()
    {
        var result = CompanyWatchCriterionAdHit.Create(Criterion(Guid.NewGuid()), default, Clock);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("CompanyWatchCriterionAdHit.JobAdIdRequired");
    }

    [Fact]
    public void Create_StartsUnreadAndNotDismissed()
    {
        var hit = CompanyWatchCriterionAdHit.Create(Criterion(Guid.NewGuid()), JobAdId.New(), Clock).Value;

        hit.ReadInNotificationFeed.ShouldBeFalse();
        hit.DismissedFromNotificationFeed.ShouldBeFalse();
    }

    private static CompanyWatchCriterionAdHit HitIn(CompanyWatchCriterionAdHitStatus status)
    {
        var hit = CompanyWatchCriterionAdHit.Create(Criterion(Guid.NewGuid()), JobAdId.New(), Clock).Value;
        if (status == CompanyWatchCriterionAdHitStatus.Pending)
            return hit;

        hit.MarkQueued().IsSuccess.ShouldBeTrue();
        if (status == CompanyWatchCriterionAdHitStatus.Sent)
            hit.MarkSent(Clock).IsSuccess.ShouldBeTrue();
        if (status == CompanyWatchCriterionAdHitStatus.Failed)
            hit.MarkFailed().IsSuccess.ShouldBeTrue();
        hit.NotificationStatus.ShouldBe(status);
        return hit;
    }

    [Fact]
    public void Create_StartsPendingAndUnsent()
    {
        var hit = HitIn(CompanyWatchCriterionAdHitStatus.Pending);

        hit.NotificationStatus.ShouldBe(CompanyWatchCriterionAdHitStatus.Pending);
        hit.SentAt.ShouldBeNull();
    }

    [Fact]
    public void MarkQueuedThenMarkSent_ReachesSentAndStampsTheTimeOfTheSend()
    {
        var hit = HitIn(CompanyWatchCriterionAdHitStatus.Pending);
        var sent = FakeDateTimeProvider.At(Clock.UtcNow.AddHours(20));

        hit.MarkQueued().IsSuccess.ShouldBeTrue();
        hit.NotificationStatus.ShouldBe(CompanyWatchCriterionAdHitStatus.Queued);
        hit.SentAt.ShouldBeNull();
        hit.MarkSent(sent).IsSuccess.ShouldBeTrue();

        hit.NotificationStatus.ShouldBe(CompanyWatchCriterionAdHitStatus.Sent);
        hit.SentAt.ShouldBe(sent.UtcNow);
    }

    [Fact]
    public void MarkFailed_FromQueued_ReachesFailedWithoutAStamp()
    {
        var hit = HitIn(CompanyWatchCriterionAdHitStatus.Queued);

        hit.MarkFailed().IsSuccess.ShouldBeTrue();

        hit.NotificationStatus.ShouldBe(CompanyWatchCriterionAdHitStatus.Failed);
        hit.SentAt.ShouldBeNull();
    }

    // A claimed, sent or failed hit can never be claimed again, which is what keeps an ad from being mailed twice.
    // Withheld is left out: only the database default writes it, and the migration test pins that it reads as itself.
    [Theory]
    [InlineData(CompanyWatchCriterionAdHitStatus.Queued)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Sent)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Failed)]
    public void MarkQueued_FromAnythingButPending_FailsAndMovesNothing(CompanyWatchCriterionAdHitStatus from)
    {
        var hit = HitIn(from);
        var sentAt = hit.SentAt;

        var result = hit.MarkQueued();

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("CompanyWatchCriterionAdHit.NotPending");
        hit.NotificationStatus.ShouldBe(from);
        hit.SentAt.ShouldBe(sentAt);
    }

    [Theory]
    [InlineData(CompanyWatchCriterionAdHitStatus.Pending)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Sent)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Failed)]
    public void MarkSentAndMarkFailed_FromAnythingButQueued_FailAndMoveNothing(CompanyWatchCriterionAdHitStatus from)
    {
        var hit = HitIn(from);
        var sentAt = hit.SentAt;

        var sent = hit.MarkSent(FakeDateTimeProvider.At(Clock.UtcNow.AddHours(1)));
        var failed = hit.MarkFailed();

        sent.Error.Code.ShouldBe("CompanyWatchCriterionAdHit.NotQueued");
        failed.Error.Code.ShouldBe("CompanyWatchCriterionAdHit.NotQueued");
        hit.NotificationStatus.ShouldBe(from);
        hit.SentAt.ShouldBe(sentAt);
    }

    [Theory]
    [InlineData(CompanyWatchCriterionAdHitStatus.Queued)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Sent)]
    [InlineData(CompanyWatchCriterionAdHitStatus.Failed)]
    public void MailTransitions_LeaveTheBellsFlagsAlone(CompanyWatchCriterionAdHitStatus reached)
    {
        var hit = HitIn(reached);

        hit.ReadInNotificationFeed.ShouldBeFalse();
        hit.DismissedFromNotificationFeed.ShouldBeFalse();
    }

    [Fact]
    public void Type_ExposesOnlyTheMailTransitions_SoTheBellSourceStatementsStayTheOnlyWritersOfTheFlags()
    {
        // B6 / ADR 0169 V20: the only writers of either flag are the Branschbevakning bell source's set-based statements
        // (ADR 0175 D8), triggered by the user. The type exposes no way to set them, so no tracked write can join them.
        var writers = typeof(CompanyWatchCriterionAdHit)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name);

        writers.ShouldBe(
            [
                nameof(CompanyWatchCriterionAdHit.MarkQueued),
                nameof(CompanyWatchCriterionAdHit.MarkSent),
                nameof(CompanyWatchCriterionAdHit.MarkFailed),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void Create_RaisesNoDomainEvents()
    {
        var hit = CompanyWatchCriterionAdHit.Create(Criterion(Guid.NewGuid()), JobAdId.New(), Clock).Value;

        hit.DomainEvents.ShouldBeEmpty();
    }

    private sealed class SteppingClock(DateTimeOffset start, TimeSpan step) : IDateTimeProvider
    {
        private DateTimeOffset _next = start;

        public int Reads { get; private set; }

        public DateTimeOffset UtcNow
        {
            get
            {
                Reads++;
                var value = _next;
                _next += step;
                return value;
            }
        }
    }
}
