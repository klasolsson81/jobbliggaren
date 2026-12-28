using Jobbliggaren.Application.Common.Abstractions;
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
/// Per-user isolation in <see cref="PeriodicReportJob"/>, against REAL Postgres. One context serves
/// the whole run, so a claim whose commit fails leaves that user's rows modified in it; they must not
/// ride into the next user's save and commit there as Queued, with no email ever sent for them.
/// <para>
/// The failed commit is a plpgsql BEFORE UPDATE trigger on the source's table that raises on the first
/// update of either seeker's rows and never again: a sequence counts the updates, and a sequence
/// value survives the rollback. So the first of the pair the job claims fails, whichever it is, and
/// the second claims, sends and drains. The container is shared across the serial Worker collection,
/// so the trigger, its function and the sequence carry a per-test suffix and are dropped in a
/// <c>finally</c>.
/// </para>
/// </summary>
[Collection("Worker")]
public sealed class PeriodicReportPoisonIsolationTests(WorkerTestFixture fixture) : IAsyncLifetime
{
    public enum Source
    {
        Match,
        Follow,
    }

    private readonly WorkerTestFixture _fixture = fixture;

    private readonly string _run = Guid.NewGuid().ToString("N")[..20];

    // Postgres identifiers must start with a letter; the hex suffix may not.
    private string PoisonFn => $"report_poison_fn_{_run}";
    private string PoisonTrg => $"report_poison_trg_{_run}";
    private string PoisonSeq => $"report_poison_seq_{_run}";

    private static readonly DateTimeOffset Now = PeriodicReportRig.MondayNight;

    public ValueTask InitializeAsync() => PeriodicReportRig.EmptyTheQueueAsync(_fixture);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(Source.Match)]
    [InlineData(Source.Follow)]
    public async Task RunAsync_WhenOneUsersClaimFailsToCommit_ItsRowsStayPendingAndTheNextUserIsSent(Source source)
    {
        var ct = TestContext.Current.CancellationToken;
        var a = await SeedSeekerAsync(source, ct);
        var b = await SeedSeekerAsync(source, ct);
        var table = source == Source.Match ? "user_job_ad_matches" : "followed_company_ad_hits";

        var sentTo = new List<string>();
        var emailSender = Substitute.For<IEmailSender>();
        emailSender.SendPeriodicReportEmailAsync(
                Arg.Any<string>(), Arg.Any<PeriodicReportEmail>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                sentTo.Add(ci.ArgAt<string>(0));
                return Task.CompletedTask;
            });

        await InstallPoisonTriggerAsync(table, a.UserId, b.UserId, ct);
        try
        {
            await PeriodicReportRig.RunAsync(_fixture, emailSender, Now, ct);
        }
        finally
        {
            await DropPoisonTriggerAsync(table);
        }

        var sentToThePair = sentTo.Where(to => to == a.Email || to == b.Email).ToList();
        sentToThePair.Count.ShouldBe(1, "the first of the pair fails its claim; only the other is sent");
        var sent = sentToThePair[0] == a.Email ? a : b;
        var failed = sent == a ? b : a;

        const string FailedClaimStays = "the failed claim is rolled back, and no later save commits it";
        if (source == Source.Match)
        {
            (await MatchStatusAsync(sent.UserId, ct)).ShouldBe(NotificationStatus.Sent);
            (await MatchStatusAsync(failed.UserId, ct)).ShouldBe(NotificationStatus.Pending, FailedClaimStays);
        }
        else
        {
            (await HitStatusAsync(sent.UserId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Sent);
            (await HitStatusAsync(failed.UserId, ct)).ShouldBe(FollowedCompanyAdHitStatus.Pending, FailedClaimStays);
        }
    }

    // ─────────────────────────── Poison trigger (install / drop) ───────────────────────────

    // DDL with test-generated identifiers and uuids, which cannot be parameterised; plain `string`
    // locals keep EF1002 satisfied (parity BackgroundMatchingJobPoisonIsolationTests).
    private async Task InstallPoisonTriggerAsync(string table, Guid a, Guid b, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        string createSequence = $"CREATE SEQUENCE {PoisonSeq};";
        string createFunction =
            $@"CREATE OR REPLACE FUNCTION {PoisonFn}() RETURNS trigger AS $fn$
BEGIN
    IF nextval('{PoisonSeq}') = 1 THEN
        RAISE EXCEPTION 'report poison {_run}';
    END IF;
    RETURN NEW;
END;
$fn$ LANGUAGE plpgsql;";
        string createTrigger =
            $@"CREATE TRIGGER {PoisonTrg} BEFORE UPDATE ON {table}
    FOR EACH ROW WHEN (OLD.user_id IN ('{a}'::uuid, '{b}'::uuid))
    EXECUTE FUNCTION {PoisonFn}();";

        await db.Database.ExecuteSqlRawAsync(createSequence, ct);
        await db.Database.ExecuteSqlRawAsync(createFunction, ct);
        await db.Database.ExecuteSqlRawAsync(createTrigger, ct);
    }

    private async Task DropPoisonTriggerAsync(string table)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        string dropTrigger = $"DROP TRIGGER IF EXISTS {PoisonTrg} ON {table};";
        string dropFunction = $"DROP FUNCTION IF EXISTS {PoisonFn}();";
        string dropSequence = $"DROP SEQUENCE IF EXISTS {PoisonSeq};";
        await db.Database.ExecuteSqlRawAsync(dropTrigger);
        await db.Database.ExecuteSqlRawAsync(dropFunction);
        await db.Database.ExecuteSqlRawAsync(dropSequence);
    }

    // ─────────────────────────── Seeding + read-back ───────────────────────────

    private sealed record Seeker(Guid UserId, string Email);

    // A consenting Weekly seeker with a real Identity user and one Pending row for the source: a Strong
    // match, or a hit on a followed company's Active ad.
    private async Task<Seeker> SeedSeekerAsync(Source source, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var userManager = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var db = sp.GetRequiredService<AppDbContext>();
        var clock = new FixedClock(Now);

        var email = $"report-poison-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { UserName = email, Email = email };
        (await userManager.CreateAsync(user)).Succeeded.ShouldBeTrue();

        var seeker = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        seeker.UpdateNotificationMailConsent(enabled: true, clock);
        var orgNr = "55" + (Math.Abs(Guid.NewGuid().GetHashCode()) % 100000000).ToString(
            "D8", System.Globalization.CultureInfo.InvariantCulture);
        var jobAd = NewActiveAd($"report-poison-{Guid.NewGuid():N}", orgNr);
        db.JobAds.Add(jobAd);

        if (source == Source.Match)
        {
            seeker.UpdateNotificationConsent(enabled: true, clock);
            db.UserJobAdMatches.Add(UserJobAdMatch.Create(
                user.Id, jobAd.Id, NotifiableMatchGrade.Strong, [], clock).Value);
        }
        else
        {
            seeker.UpdateFollowedCompanyNotificationConsent(enabled: true, new FixedClock(clock.UtcNow.AddHours(-1)))
                .IsSuccess.ShouldBeTrue();
            var watch = CompanyWatch.Follow(user.Id, OrganizationNumber.Create(orgNr).Value, clock).Value;
            db.CompanyWatches.Add(watch);
            db.FollowedCompanyAdHits.Add(FollowedCompanyAdHit.Create(user.Id, jobAd.Id, watch.Id, clock).Value);
        }

        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(ct);
        return new Seeker(user.Id, email);
    }

    private static JobAd NewActiveAd(string externalId, string orgNr)
    {
        var rawPayload =
            $"{{\"id\":\"{externalId}\",\"employer\":{{\"name\":\"Acme AB\",\"organization_number\":\"{orgNr}\"}}}}";
        return JobAd.Import(
            title: "Isoleringsannons",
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

    private async Task<NotificationStatus> MatchStatusAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var match = await db.UserJobAdMatches.AsNoTracking().SingleAsync(m => m.UserId == userId, ct);
        return match.NotificationStatus;
    }

    private async Task<FollowedCompanyAdHitStatus> HitStatusAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hit = await db.FollowedCompanyAdHits.AsNoTracking().IgnoreQueryFilters()
            .SingleAsync(h => h.UserId == userId, ct);
        return hit.NotificationStatus;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
