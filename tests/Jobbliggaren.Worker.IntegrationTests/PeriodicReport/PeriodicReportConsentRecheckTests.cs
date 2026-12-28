using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.PeriodicReport;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.PeriodicReport;

/// <summary>
/// ADR 0146 — <see cref="PeriodicReportJob"/> reads each section's gate again before it claims a
/// user's rows, and the followed companies' section also before it builds a CV-derived profile, against REAL
/// Postgres. The recipients are read once at the start of a run, so a consent that ends after it must
/// still stop that user: no claim, no email, the rows left Pending.
/// <para>
/// The consent is ended by the aggregate's own methods in a context of their own: a withdrawal, or
/// the soft delete that <c>DeleteAccountCommandHandler</c> performs. A soft-deleted account keeps its
/// Identity user until the hard delete, so the address still resolves and only the JobSeeker query
/// filter can stop the send.
/// </para>
/// </summary>
[Collection("Worker")]
public sealed class PeriodicReportConsentRecheckTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    public enum ConsentEnd
    {
        Withdrawal,
        SoftDelete,
    }

    public enum MatchMailStop
    {
        MailConsentWithdrawn,
        StrongMatchesOff,
        ReportOff,
    }

    private readonly WorkerTestFixture _fixture = fixture;

    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(_fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(ConsentEnd.Withdrawal, NotifiableMatchGrade.Strong)]
    [InlineData(ConsentEnd.Withdrawal, NotifiableMatchGrade.Good)]
    [InlineData(ConsentEnd.SoftDelete, NotifiableMatchGrade.Good)]
    public async Task RunAsync_Matches_WhenConsentEndsAfterTheRecipientsAreRead_ThatUserIsNeitherClaimedNorEmailed(
        ConsentEnd end, NotifiableMatchGrade grade)
    {
        var ct = TestContext.Current.CancellationToken;
        var adId = await SeedActiveAdAsync(ct);
        var a = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        var b = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        await SeedPendingMatchAsync(a.UserId, adId, grade, ct);
        await SeedPendingMatchAsync(b.UserId, adId, grade, ct);

        var pair = new FirstOfThePair(a, b, other => EndConsent(
            other.UserId, end, seeker => seeker.UpdateNotificationConsent(enabled: false, new FixedClock(Now))));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        await emailSender.Received(1).SendPeriodicReportEmailAsync(
            first.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await MatchStatusAsync(first.UserId, adId, ct)).ShouldBe(NotificationStatus.Sent);
        (await MatchStatusAsync(other.UserId, adId, ct)).ShouldBe(NotificationStatus.Pending);

        var stored = await ReadSeekerIgnoringTheQueryFilterAsync(other.UserId, ct);
        if (end == ConsentEnd.Withdrawal)
        {
            stored.Preferences.NotificationConsentWithdrawnAt.ShouldNotBeNull();
        }
        else
        {
            // Only the query filter excludes this row: its consent still stands.
            stored.DeletedAt.ShouldNotBeNull();
            stored.Preferences.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
            stored.Preferences.NotificationConsentWithdrawnAt.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData(ConsentEnd.Withdrawal)]
    [InlineData(ConsentEnd.SoftDelete)]
    public async Task RunAsync_FollowedCompanies_WhenConsentEndsAfterTheRecipientsAreRead_ThatUserIsNeitherClaimedNorEmailed(
        ConsentEnd end)
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var b = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var hitA = await SeedFollowHitAsync(a.UserId, onlyMatched: false, ct);
        var hitB = await SeedFollowHitAsync(b.UserId, onlyMatched: false, ct);

        var pair = new FirstOfThePair(a, b, other => EndConsent(
            other.UserId,
            end,
            seeker => seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, new FixedClock(Now))));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        await emailSender.Received(1).SendPeriodicReportEmailAsync(
            first.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await HitStatusAsync(first == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await HitStatusAsync(other == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);

        var stored = await ReadSeekerIgnoringTheQueryFilterAsync(other.UserId, ct);
        if (end == ConsentEnd.Withdrawal)
        {
            stored.Preferences.FollowedCompanyNotificationConsentWithdrawnAt.ShouldNotBeNull();
        }
        else
        {
            // Only the query filter excludes this row: its consent still stands.
            stored.DeletedAt.ShouldNotBeNull();
            stored.Preferences.FollowedCompanyNotificationsEnabled.ShouldBeTrue();
            stored.Preferences.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBeNull();
        }
    }

    // An OnlyMatched watch makes the section build the user's CV-derived profile to grade the
    // hits. A withdrawal committed after the recipients are read must stop that user before the build, not only
    // before the claim.
    [Fact]
    public async Task RunAsync_FollowedCompanies_WhenConsentIsWithdrawnAfterTheRecipientsAreRead_ThatUsersProfileIsNeverBuilt()
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var b = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var hitA = await SeedFollowHitAsync(a.UserId, onlyMatched: true, ct);
        var hitB = await SeedFollowHitAsync(b.UserId, onlyMatched: true, ct);

        var pair = new FirstOfThePair(a, b, other => EndConsent(
            other.UserId,
            ConsentEnd.Withdrawal,
            seeker => seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, new FixedClock(Now))));
        RecordingProfileBuilder? profileBuilder = null;
        var emailSender = Substitute.For<IEmailSender>();

        await RunJobAsync(
            emailSender,
            real => profileBuilder = new RecordingProfileBuilder(real, pair.Reached),
            ct);

        var (first, other) = pair.Resolved();
        profileBuilder.ShouldNotBeNull();
        profileBuilder.BuiltFor.Where(id => id == a.UserId || id == b.UserId).ShouldBe([first.UserId]);
        await emailSender.Received(1).SendPeriodicReportEmailAsync(
            first.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await HitStatusAsync(other == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // The rows were read under the consent that ended, so one given again covers none of them (#1665).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_FollowedCompanies_WhenConsentIsWithdrawnDuringTheProfileBuild_ThatUserIsNeitherClaimedNorEmailed(
        bool givenAgain)
    {
        var ct = TestContext.Current.CancellationToken;
        var seeker = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var hit = await SeedFollowHitAsync(seeker.UserId, onlyMatched: true, ct);

        RecordingProfileBuilder? profileBuilder = null;
        var emailSender = Substitute.For<IEmailSender>();

        await RunJobAsync(
            emailSender,
            real => profileBuilder = new RecordingProfileBuilder(real, userId =>
            {
                if (userId == seeker.UserId)
                {
                    EndConsent(userId, ConsentEnd.Withdrawal, s =>
                    {
                        s.UpdateFollowedCompanyNotificationConsent(enabled: false, new FixedClock(Now));
                        if (givenAgain)
                            s.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(Now));
                    });
                }
            }),
            ct);

        profileBuilder.ShouldNotBeNull();
        profileBuilder.BuiltFor.ShouldContain(seeker.UserId);
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            seeker.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await HitStatusAsync(hit, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
        var stored = (await ReadSeekerIgnoringTheQueryFilterAsync(seeker.UserId, ct)).Preferences;
        stored.FollowedCompanyNotificationsEnabled.ShouldBe(givenAgain);
        (givenAgain ? stored.FollowedCompanyNotificationConsentAt : stored.FollowedCompanyNotificationConsentWithdrawnAt)
            .ShouldBe(Now, "the act during the run is stored");
    }

    // ADR 0164 (#2107), #2413 (T2) — the check before the claim is the mail gate, so a withdrawal of the e-mail consent or
    // a pause of the report or of the grade committed after the recipients are read stops that user, while the match consent stays standing.
    [Theory]
    [InlineData(MatchMailStop.MailConsentWithdrawn, NotifiableMatchGrade.Strong)]
    [InlineData(MatchMailStop.MailConsentWithdrawn, NotifiableMatchGrade.Good)]
    [InlineData(MatchMailStop.StrongMatchesOff, NotifiableMatchGrade.Strong)]
    [InlineData(MatchMailStop.ReportOff, NotifiableMatchGrade.Strong)]
    [InlineData(MatchMailStop.ReportOff, NotifiableMatchGrade.Good)]
    public async Task RunAsync_Matches_WhenAStopCommitsAfterTheRecipientsAreRead_ThatUserIsNeitherClaimedNorEmailed(
        MatchMailStop stop, NotifiableMatchGrade grade)
    {
        var ct = TestContext.Current.CancellationToken;
        var adId = await SeedActiveAdAsync(ct);
        var a = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        var b = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        await SeedPendingMatchAsync(a.UserId, adId, grade, ct);
        await SeedPendingMatchAsync(b.UserId, adId, grade, ct);

        var pair = new FirstOfThePair(a, b, other => StopMail(other.UserId, seeker =>
        {
            var clock = new FixedClock(Now);
            if (stop == MatchMailStop.MailConsentWithdrawn)
                seeker.UpdateNotificationMailConsent(enabled: false, clock);
            else if (stop == MatchMailStop.StrongMatchesOff)
                seeker.SetMatchSummaryMail(on: false, clock);
            else
                seeker.SetPeriodicReportMail(on: false, clock);
        }));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        await emailSender.Received(1).SendPeriodicReportEmailAsync(
            first.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await MatchStatusAsync(first.UserId, adId, ct)).ShouldBe(NotificationStatus.Sent);
        (await MatchStatusAsync(other.UserId, adId, ct)).ShouldBe(NotificationStatus.Pending);

        var stored = await ReadSeekerIgnoringTheQueryFilterAsync(other.UserId, ct);
        (stop switch
        {
            MatchMailStop.MailConsentWithdrawn => stored.Preferences.NotificationMailConsentWithdrawnAt,
            MatchMailStop.StrongMatchesOff => stored.Preferences.MatchSummaryMailOffAt,
            _ => stored.Preferences.PeriodicReportMailOffAt,
        }).ShouldBe(Now);
        stored.Preferences.BackgroundMatchNotificationsEnabled.ShouldBeTrue();
        stored.Preferences.NotificationConsentWithdrawnAt.ShouldBeNull();
    }

    // #1665: the choice of Good matches has a gate of its own. Turned off, or off and on again, after the recipients are
    // read, it takes the Good row out of that mail and leaves it Pending; the Strong one still goes.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_Matches_WhenTheChoiceOfGoodMatchesChangesAfterTheRecipientsAreRead_OnlyTheStrongOneIsMailed(
        bool onAgain)
    {
        var ct = TestContext.Current.CancellationToken;
        var strong = await SeedActiveAdAsync(ct);
        var good = await SeedActiveAdAsync(ct);
        var a = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        var b = await SeedSeekerAsync(matchConsent: true, followConsent: false, ct);
        foreach (var seeker in new[] { a, b })
        {
            await SeedPendingMatchAsync(seeker.UserId, strong, NotifiableMatchGrade.Strong, ct);
            await SeedPendingMatchAsync(seeker.UserId, good, NotifiableMatchGrade.Good, ct);
        }

        var pair = new FirstOfThePair(a, b, other => StopMail(other.UserId, seeker =>
        {
            seeker.UpdateGoodMatchReportMail(enabled: false, new FixedClock(Now));
            if (onAgain)
                seeker.UpdateGoodMatchReportMail(enabled: true, new FixedClock(Now.AddSeconds(1)));
        }));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        PeriodicReportRig.ReportsTo(emailSender, first.Email).ShouldHaveSingleItem()
            .Matches.ShouldNotBeNull().Good.ShouldNotBeNull();
        var mailed = PeriodicReportRig.ReportsTo(emailSender, other.Email).ShouldHaveSingleItem().Matches.ShouldNotBeNull();
        mailed.Strong.ShouldNotBeNull();
        mailed.Good.ShouldBeNull();
        (await MatchStatusAsync(other.UserId, strong, ct)).ShouldBe(NotificationStatus.Sent);
        (await MatchStatusAsync(other.UserId, good, ct)).ShouldBe(NotificationStatus.Pending);
    }

    [Fact]
    public async Task RunAsync_FollowedCompanies_WhenTheMailConsentIsWithdrawnAfterTheRecipientsAreRead_ThatUserIsNeitherClaimedNorEmailed()
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var b = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var hitA = await SeedFollowHitAsync(a.UserId, onlyMatched: false, ct);
        var hitB = await SeedFollowHitAsync(b.UserId, onlyMatched: false, ct);

        var pair = new FirstOfThePair(a, b, other => StopMail(
            other.UserId, seeker => seeker.UpdateNotificationMailConsent(enabled: false, new FixedClock(Now))));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        await emailSender.Received(1).SendPeriodicReportEmailAsync(
            first.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await HitStatusAsync(first == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
        (await HitStatusAsync(other == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);

        var stored = await ReadSeekerIgnoringTheQueryFilterAsync(other.UserId, ct);
        stored.Preferences.NotificationMailConsentWithdrawnAt.ShouldBe(Now);
        stored.Preferences.FollowedCompanyNotificationsEnabled.ShouldBeFalse();
        stored.Preferences.FollowedCompanyNotificationConsentWithdrawnAt.ShouldBe(Now);
    }

    // The profile is CV-derived, so the follow mail gate is read again before it is built, and a withdrawal of the
    // e-mail consent committed after the recipients are read stops the build.
    [Fact]
    public async Task RunAsync_FollowedCompanies_WhenTheMailConsentIsWithdrawnAfterTheRecipientsAreRead_ThatUsersProfileIsNeverBuilt()
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var b = await SeedSeekerAsync(matchConsent: false, followConsent: true, ct);
        var hitA = await SeedFollowHitAsync(a.UserId, onlyMatched: true, ct);
        var hitB = await SeedFollowHitAsync(b.UserId, onlyMatched: true, ct);

        var pair = new FirstOfThePair(a, b, other => StopMail(
            other.UserId, seeker => seeker.UpdateNotificationMailConsent(enabled: false, new FixedClock(Now))));
        RecordingProfileBuilder? profileBuilder = null;
        var emailSender = Substitute.For<IEmailSender>();

        await RunJobAsync(
            emailSender,
            real => profileBuilder = new RecordingProfileBuilder(real, pair.Reached),
            ct);

        var (first, other) = pair.Resolved();
        profileBuilder.ShouldNotBeNull();
        profileBuilder.BuiltFor.Where(id => id == a.UserId || id == b.UserId).ShouldBe([first.UserId]);
        await emailSender.DidNotReceive().SendPeriodicReportEmailAsync(
            other.Email, Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>());
        (await HitStatusAsync(other == a ? hitA : hitB, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending);
    }

    // Each section has its own consent (ADR 0211): one that ends stops its own section and never the other one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_BothSections_WhenOneConsentEndsAfterTheRecipientsAreRead_TheOtherSectionIsStillMailed(
        bool matchConsentEnds)
    {
        var ct = TestContext.Current.CancellationToken;
        var adId = await SeedActiveAdAsync(ct);
        var a = await SeedSeekerAsync(matchConsent: true, followConsent: true, ct);
        var b = await SeedSeekerAsync(matchConsent: true, followConsent: true, ct);
        await SeedPendingMatchAsync(a.UserId, adId, NotifiableMatchGrade.Good, ct);
        await SeedPendingMatchAsync(b.UserId, adId, NotifiableMatchGrade.Good, ct);
        var hitA = await SeedFollowHitAsync(a.UserId, onlyMatched: false, ct);
        var hitB = await SeedFollowHitAsync(b.UserId, onlyMatched: false, ct);

        var pair = new FirstOfThePair(a, b, other => EndConsent(other.UserId, ConsentEnd.Withdrawal, seeker =>
        {
            if (matchConsentEnds)
                seeker.UpdateNotificationConsent(enabled: false, new FixedClock(Now));
            else
                seeker.UpdateFollowedCompanyNotificationConsent(enabled: false, new FixedClock(Now));
        }));
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                pair.Reached(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await RunJobAsync(emailSender, profileBuilder: null, ct);

        var (first, other) = pair.Resolved();
        var whole = PeriodicReportRig.ReportsTo(emailSender, first.Email).ShouldHaveSingleItem();
        whole.Matches.ShouldNotBeNull();
        whole.FollowedCompanies.ShouldNotBeNull();
        var half = PeriodicReportRig.ReportsTo(emailSender, other.Email).ShouldHaveSingleItem();
        (half.Matches is null).ShouldBe(matchConsentEnds);
        (half.FollowedCompanies is null).ShouldBe(!matchConsentEnds);
        (await MatchStatusAsync(other.UserId, adId, ct))
            .ShouldBe(matchConsentEnds ? NotificationStatus.Pending : NotificationStatus.Sent);
        (await HitStatusAsync(other == a ? hitA : hitB, ct))
            .ShouldBe(matchConsentEnds ? FollowedCompanyAdHitStatus.Sent : FollowedCompanyAdHitStatus.Pending);
    }

    // ─────────────────────────── SUT ───────────────────────────

    private async Task RunJobAsync(
        IEmailSender emailSender,
        Func<IMatchProfileBuilder, IMatchProfileBuilder>? profileBuilder,
        CancellationToken ct)
    {
        await PeriodicReportRig.RunAsync(_fixture, emailSender, Now, ct, profileBuilder);
    }

    private sealed record Seeker(Guid UserId, string Email);

    // The first of the pair the job reaches, by address or by user id; the other one's consent is
    // ended then.
    private sealed class FirstOfThePair(Seeker a, Seeker b, Action<Seeker> endConsent)
    {
        private Seeker? _first;

        public void Reached(string email) => Reached(
            email == a.Email ? a.UserId : email == b.Email ? b.UserId : Guid.Empty);

        public void Reached(Guid userId)
        {
            if (_first is not null || (userId != a.UserId && userId != b.UserId))
                return;

            _first = userId == a.UserId ? a : b;
            endConsent(_first == a ? b : a);
        }

        public (Seeker First, Seeker Other) Resolved()
        {
            _first.ShouldNotBeNull("the job must reach one of the pair");
            return (_first, _first == a ? b : a);
        }
    }

    private sealed class RecordingProfileBuilder(IMatchProfileBuilder inner, Action<Guid> onBuild)
        : IMatchProfileBuilder
    {
        public List<Guid> BuiltFor { get; } = [];

        public ValueTask<FullCandidateMatchProfile> BuildFullForUserIdAsync(
            Guid userId, CancellationToken cancellationToken)
        {
            BuiltFor.Add(userId);
            onBuild(userId);
            return inner.BuildFullForUserIdAsync(userId, cancellationToken);
        }

        public ValueTask<CandidateMatchProfile> BuildFromPreferencesAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFromPreferencesAsync(cancellationToken, includeRelated);

        public ValueTask<FullCandidateMatchProfile> BuildFullForSortAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFullForSortAsync(cancellationToken, includeRelated);

        public ValueTask<FullCandidateMatchProfile> BuildFullForVerdictAsync(
            CancellationToken cancellationToken, bool includeRelated = false) =>
            inner.BuildFullForVerdictAsync(cancellationToken, includeRelated);

        public ValueTask<bool> GetPreferredRemoteForNotificationCountAsync(
            CancellationToken cancellationToken) =>
            inner.GetPreferredRemoteForNotificationCountAsync(cancellationToken);
    }

    // ─────────────────────────── The consent's end ───────────────────────────

    // Synchronous because the seams that run it are: a substitute's callback and the builder hook.
    private void EndConsent(Guid userId, ConsentEnd end, Action<JobSeeker> withdraw)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = db.JobSeekers.Single(js => js.UserId == userId);
        if (end == ConsentEnd.Withdrawal)
            withdraw(seeker);
        else
            seeker.SoftDelete(new FixedClock(Now));
        db.SaveChanges();
    }

    // A pause or an e-mail consent withdrawal by the aggregate's own method, in a context of its own. Synchronous for the
    // same reason as EndConsent.
    private void StopMail(Guid userId, Action<JobSeeker> stop)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeker = db.JobSeekers.Single(js => js.UserId == userId);
        stop(seeker);
        db.SaveChanges();
    }

    // ─────────────────────────── Seeding + read-back ───────────────────────────

    private async Task<Seeker> SeedSeekerAsync(bool matchConsent, bool followConsent, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var db = sp.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);

        var email = $"report-recheck-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();

        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        if (matchConsent)
            seeker.UpdateNotificationConsent(enabled: true, clock);
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        // Before the rows, which are stored at Now: only what is stored after the consent, or the choice, is listed.
        if (followConsent)
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(Now.AddDays(-1)))
                .IsSuccess.ShouldBeTrue();
        if (matchConsent)
            seeker.UpdateGoodMatchReportMail(enabled: true, new FixedClock(Now.AddDays(-1)));
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);
        return new Seeker(user.Id, email);
    }

    private async Task<JobAdId> SeedActiveAdAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jobAd = NewActiveAd($"report-recheck-{Guid.NewGuid():N}", orgNr: null);
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(ct);
        return jobAd.Id;
    }

    private async Task SeedPendingMatchAsync(
        Guid userId, JobAdId jobAdId, NotifiableMatchGrade grade, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserJobAdMatches.Add(UserJobAdMatch.Create(
            userId, jobAdId, grade, [], new FixedClock(Now)).Value);
        await db.SaveChangesAsync(ct);
    }

    // A followed company with one Active ad and a Pending hit on it.
    private async Task<(Guid UserId, JobAdId JobAdId, CompanyWatchId WatchId)> SeedFollowHitAsync(
        Guid userId, bool onlyMatched, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString(
            "D8", System.Globalization.CultureInfo.InvariantCulture);

        var jobAd = NewActiveAd($"report-recheck-{Guid.NewGuid():N}", orgNr);
        db.JobAds.Add(jobAd);

        var watch = CompanyWatch.Follow(userId, OrganizationNumber.Create(orgNr).Value, clock).Value;
        if (onlyMatched)
        {
            var filter = WatchFilterSpec.Create(municipalities: null, regions: null, onlyMatched: true).Value;
            watch.SetFilter(filter).IsSuccess.ShouldBeTrue();
        }

        db.CompanyWatches.Add(watch);
        db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(userId, jobAd.Id, watch.Id, clock).Value);
        await db.SaveChangesAsync(ct);
        return (userId, jobAd.Id, watch.Id);
    }

    private static JobAd NewActiveAd(string externalId, string? orgNr)
    {
        var employer = orgNr is null
            ? ""
            : $",\"employer\":{{\"name\":\"Acme AB\",\"organization_number\":\"{orgNr}\"}}";
        var rawPayload = $"{{\"id\":\"{externalId}\"{employer}}}";
        return JobAd.Import(
            title: "Omkontroll-annons",
            company: Company.Create("Acme AB").Value,
            description: "beskrivning",
            url: $"https://example.com/jobs/{externalId}",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: rawPayload,
            facets: TestFacets.FromPayload(rawPayload),
            publishedAt: Now.AddDays(-1),
            expiresAt: Now.AddDays(60),
            clock: new FixedClock(Now), declaredContacts: [], applicationUrl: null, extractTerms: TestKeywordExtraction.None).Value;
    }

    private async Task<NotificationStatus> MatchStatusAsync(Guid userId, JobAdId jobAdId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var match = await db.UserJobAdMatches.AsNoTracking()
            .SingleAsync(m => m.UserId == userId && m.JobAdId == jobAdId, ct);
        return match.NotificationStatus;
    }

    private async Task<FollowedCompanyAdHitStatus> HitStatusAsync(
        (Guid UserId, JobAdId JobAdId, CompanyWatchId WatchId) hit, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.FollowedCompanyAdHits.AsNoTracking().IgnoreQueryFilters()
            .SingleAsync(
                h => h.UserId == hit.UserId && h.JobAdId == hit.JobAdId && h.CompanyWatchId == hit.WatchId, ct);
        return stored.NotificationStatus;
    }

    private async Task<JobSeeker> ReadSeekerIgnoringTheQueryFilterAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.JobSeekers.AsNoTracking().IgnoreQueryFilters()
            .SingleAsync(js => js.UserId == userId, ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
