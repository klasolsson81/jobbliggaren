using System.Security.Cryptography;
using Jobbliggaren.Application.Auth.Access;
using Jobbliggaren.Application.Auth.ExternalLogins;
using Jobbliggaren.Application.Auth.Jobs.HardDeleteAccounts;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Security;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.Feedback;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.RecentJobSearches;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Domain.SavedJobAds;
using Jobbliggaren.Domain.SavedSearches;
using Jobbliggaren.Infrastructure.Auth.ExternalLogins;
using Jobbliggaren.Infrastructure.Identity;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Jobbliggaren.Worker.IntegrationTests.CompanyWatches;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.Auth;

/// <summary>
/// End-to-end smoke-test för <see cref="HardDeleteAccountsJob"/> mot riktig
/// Postgres + AspNet Identity (Testcontainers). Verifierar 4-stegs-algoritmen
/// per ADR 0024 D6: orphan-cleanup → hämta mogna → cascade hard-delete +
/// audit-anonymisering + Identity-DELETE → bakstoppet för externa inloggningar
/// (ADR 0142 Amendment (20)).
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public partial class HardDeleteAccountsJobIntegrationTests(WorkerTestFixture fixture)
{
    private readonly WorkerTestFixture _fixture = fixture;

    private const int RestoreWindowDays = 30;

    [Fact]
    public async Task RunAsync_HardDeletesEligibleAccount_AnonymizesAudit_RemovesIdentity()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1)); // utanför fönstret

        // Setup: Identity-user + JobSeeker (soft-deletad > 30d) + audit-rad
        var (userId, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);
        var auditAggregateId = Guid.NewGuid();
        await SeedAuditEntryAsync(userId, auditAggregateId, ct);

        // Akt
        await RunJobAsync(now, ct);

        // Verifiera: hard-delete + Identity borta + audit anonymiserad
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var jobSeeker = await db.JobSeekers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(js => js.Id == jobSeekerId, ct);
        jobSeeker.ShouldBeNull("JobSeeker ska vara hard-deletad");

        var identityUser = await userManager.FindByIdAsync(userId.ToString());
        identityUser.ShouldBeNull("Identity-rad ska vara borta efter Steg 2 h");

        var auditEntry = await db.AuditLogEntries
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.AggregateId == auditAggregateId, ct);
        auditEntry.ShouldNotBeNull("audit-raden bevaras 90 dagar för accountability");
        auditEntry.UserId.ShouldBeNull("user_id ska anonymiseras");
        auditEntry.IpAddress.ShouldBeNull();
        auditEntry.UserAgent.ShouldBeNull();
    }

    // ADR 0146 — the deleter's context serves the whole run. A failed account must leave nothing
    // tracked: otherwise the next account's save writes the failed account's deletes as well, and
    // commits them while the failed account's audit anonymisation and parsed-CV deletes
    // stay rolled back. The fault stands in for a transient database failure (a lost connection, a
    // lock timeout) — the class HardDeleteAccountsJob's per-account isolation exists for. It is a
    // one-shot BEFORE DELETE trigger on the first of the pair the run reaches, whichever that is.
    [Fact]
    public async Task RunAsync_WhenOneAccountFails_TheNextAccountCommitsAlone_AndTheFailedAccountIsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));
        var (_, first) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);
        var (_, second) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);
        var run = Guid.NewGuid().ToString("N")[..20];

        await InstallOneShotDeleteFaultAsync(run, first, second, ct);
        try
        {
            await RunJobAsync(now, ct);
        }
        finally
        {
            await DropOneShotDeleteFaultAsync(run);
        }

        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var kept = await db.JobSeekers.IgnoreQueryFilters().AsNoTracking()
            .Where(js => js.Id == first || js.Id == second)
            .Select(js => js.Id)
            .ToListAsync(ct);
        var failed = kept.ShouldHaveSingleItem();

        var hardDeleter = scope.ServiceProvider.GetRequiredService<IAccountHardDeleter>();
        (await hardDeleter.GetAccountsReadyForHardDeleteAsync(now.AddDays(-RestoreWindowDays), ct))
            .ShouldContain(failed.Value);
    }

    // The sequence makes it one-shot: nextval is never rolled back, so the aborted transaction cannot
    // re-arm the fault. Identifiers and the seeded ids are test-generated and cannot be parameters in
    // DDL, hence plain string locals (EF1002).
    private async Task InstallOneShotDeleteFaultAsync(
        string run, JobSeekerId first, JobSeekerId second, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        string createSequence = $"CREATE SEQUENCE hd_fault_seq_{run};";
        string createFunction =
            $@"CREATE OR REPLACE FUNCTION hd_fault_fn_{run}() RETURNS trigger AS $fn$
BEGIN
    IF OLD.id IN ('{first.Value}'::uuid, '{second.Value}'::uuid)
       AND nextval('hd_fault_seq_{run}') = 1 THEN
        RAISE EXCEPTION 'one-shot hard-delete fault {run}';
    END IF;
    RETURN OLD;
END;
$fn$ LANGUAGE plpgsql;";
        string createTrigger =
            $@"CREATE TRIGGER hd_fault_trg_{run} BEFORE DELETE ON job_seekers
    FOR EACH ROW EXECUTE FUNCTION hd_fault_fn_{run}();";
        await db.Database.ExecuteSqlRawAsync(createSequence, ct);
        await db.Database.ExecuteSqlRawAsync(createFunction, ct);
        await db.Database.ExecuteSqlRawAsync(createTrigger, ct);
    }

    // No CancellationToken: the cleanup must run even when the test token is cancelled, since a leaked
    // trigger would fail later tests in the shared Worker collection.
    private async Task DropOneShotDeleteFaultAsync(string run)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        string dropTrigger = $"DROP TRIGGER IF EXISTS hd_fault_trg_{run} ON job_seekers;";
        string dropFunction = $"DROP FUNCTION IF EXISTS hd_fault_fn_{run}();";
        string dropSequence = $"DROP SEQUENCE IF EXISTS hd_fault_seq_{run};";
        await db.Database.ExecuteSqlRawAsync(dropTrigger);
        await db.Database.ExecuteSqlRawAsync(dropFunction);
        await db.Database.ExecuteSqlRawAsync(dropSequence);
    }

    [Fact]
    public async Task HardDeleteAccountAsync_RemovesTheAccountsExternalLogins()
    {
        // #1744 (security-auditor m-10, 6a form round): AspNetUserLogins holds the provider's identifier for the
        // person, an Art. 4(1) identifier, and the FK cascade (ON DELETE CASCADE, InitialIdentity) erases it with the
        // account. Historical actor: the pre-#1976 deletion endpoint at 22aefd8db could commit SoftDelete
        // before its provider erasure failed. The current writer cannot emit this partial deletion:
        // DeleteMeTests.POST_me_delete_whose_erasure_fails_rolls_back_profile_and_keeps_session_and_links.
        // Link while live, then replay that historical SoftDelete transform; the current linker refuses deletion.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var subject = ExternalSubject.TryCreate(Guid.NewGuid().ToString("N"))!.Value;
        var (userId, jobSeekerId) = await SeedSoftDeletedAccountAsync(
            now.AddDays(-(RestoreWindowDays + 1)), ct, googleSubject: subject);

        using (var seedScope = _fixture.Services.CreateScope())
        {
            var store = Store(seedScope);
            // Precondition, or the absence below passes vacuously.
            (await store.FindUserIdAsync(ExternalProviderKey.Google, subject, ct)).ShouldBe(userId);
        }

        using (var runScope = _fixture.Services.CreateScope())
        {
            await runScope.ServiceProvider.GetRequiredService<IAccountHardDeleter>()
                .HardDeleteAccountAsync(jobSeekerId.Value, ct);
        }

        using var verifyScope = _fixture.Services.CreateScope();
        var identity = verifyScope.ServiceProvider.GetRequiredService<AppIdentityDbContext>();
        (await identity.UserLogins.AsNoTracking().CountAsync(l => l.UserId == userId, ct)).ShouldBe(0);
    }

    [Fact]
    public async Task RunAsync_ErasesTheLoginsOfAnAccountInItsRestoreWindow_AndKeepsTheAccount()
    {
        // The backstop reads rows written by the retired pre-#1976 deletion endpoint at 22aefd8db:
        // its post-commit erasure could fail and retain provider links inside the restore window.
        // Current-writer pin: DeleteMeTests.POST_me_delete_whose_erasure_fails_rolls_back_profile_and_keeps_session_and_links.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var (pendingUserId, pendingJobSeekerId) = await SeedSoftDeletedAccountAsync(now.AddDays(-10), ct, linkEveryProvider: true);
        var activeUserId = await SeedActiveAccountAsync(ct);
        await LinkEveryKnownProviderAsync(activeUserId, ct);

        await RunJobAsync(now, ct);

        using var scope = _fixture.Services.CreateScope();
        var logins = scope.ServiceProvider.GetRequiredService<AppIdentityDbContext>().UserLogins.AsNoTracking();
        (await logins.CountAsync(l => l.UserId == pendingUserId, ct)).ShouldBe(0);
        (await logins.CountAsync(l => l.UserId == activeUserId, ct)).ShouldBe(ExternalProviderKey.Known.Count);

        // Still inside its window, so the account and its Identity row wait for the hard delete.
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().JobSeekers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(js => js.Id == pendingJobSeekerId, ct))
            .DeletedAt.ShouldNotBeNull();
        (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>()
                .FindByIdAsync(pendingUserId.ToString()))
            .ShouldNotBeNull();
    }

    private static IdentityExternalLoginStore Store(IServiceScope scope) =>
        new(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<AppIdentityDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDbExceptionInspector>(),
            scope.ServiceProvider.GetRequiredService<IAccountAccessCoordinator>(),
            scope.ServiceProvider.GetRequiredService<IAccountAccessReader>());

    // The production writer, as a login with each provider writes it; over Known, so a later provider is covered too.
    private async Task LinkEveryKnownProviderAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var coordinator = scope.ServiceProvider.GetRequiredService<IAccountAccessCoordinator>();
        await using var transaction = await coordinator.BeginAsync([userId], lifecycle: false, ct);
        (await scope.ServiceProvider.GetRequiredService<IAccountAccessReader>().ReadAsync(userId, ct))
            .ShouldNotBeNull().CanAuthenticate.ShouldBeTrue();
        var store = Store(scope);
        foreach (var provider in ExternalProviderKey.Known)
        {
            var subject = ExternalSubject.TryCreate(Guid.NewGuid().ToString("N"))!.Value;
            (await store.LinkAsync(userId, provider, subject, ct)).ShouldBe(ExternalLinkResult.Linked);
        }
        await transaction.CommitAsync(ct);
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToFollowedAdsWatermark()
    {
        // Bevakning F2 (#801) — DPIA Part E C-E1: LastSeenFollowedAdsAt is a column on job_seekers, so
        // it MUST be erased with the account on Art. 17 hard-delete. Stamping the mark in the seed gives
        // the test teeth: a future refactor moving the watermark to a non-cascaded table would leave
        // orphaned behavioural PII and fail here (the erasability leg the §E8 verdict point 5 rests on).
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));

        var (_, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);

        // Stamp the watermark on the (soft-deleted) seeker — the precondition the test proves is erased.
        var stampAt = oldDeletedAt.AddDays(-2);
        using (var seedScope = _fixture.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeker = await db.JobSeekers.IgnoreQueryFilters().SingleAsync(js => js.Id == jobSeekerId, ct);
            seeker.SetLastSeenFollowedAds(stampAt, new FixedClock(stampAt));
            await db.SaveChangesAsync(ct);
        }

        // Precondition: the watermark IS set (else the erasure assertion would pass vacuously).
        using (var preScope = _fixture.Services.CreateScope())
        {
            var db = preScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeker = await db.JobSeekers.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(js => js.Id == jobSeekerId, ct);
            seeker.LastSeenFollowedAdsAt.ShouldNotBeNull(
                "precondition: the watermark is stamped before hard-delete");
        }

        await RunJobAsync(now, ct);

        using (var verifyScope = _fixture.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeker = await db.JobSeekers.IgnoreQueryFilters()
                .FirstOrDefaultAsync(js => js.Id == jobSeekerId, ct);
            seeker.ShouldBeNull(
                "the job_seekers row — and the LastSeenFollowedAdsAt watermark on it — is hard-deleted (Art. 17, C-E1)");
        }
    }

    [Fact]
    public async Task RunAsync_DoesNotHardDeleteAccountsWithin30Days()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var recentDeletedAt = now.AddDays(-10); // inom restore-fönstret

        var (userId, jobSeekerId) = await SeedSoftDeletedAccountAsync(recentDeletedAt, ct);

        await RunJobAsync(now, ct);

        // Verifiera: JobSeeker fortfarande finns (soft-deleted), Identity finns
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var jobSeeker = await db.JobSeekers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(js => js.Id == jobSeekerId, ct);
        jobSeeker.ShouldNotBeNull("nyligen soft-deleted JobSeeker ska BEHÅLLAS inom restore-fönstret");
        jobSeeker.DeletedAt.ShouldNotBeNull();

        var identityUser = await userManager.FindByIdAsync(userId.ToString());
        identityUser.ShouldNotBeNull("Identity-rad ska finnas tills hard-delete-fönstret gått ut");
    }

    [Fact]
    public async Task CleanupIdentityOrphans_RemovesOrphanIdentityRowsWithoutMatchingJobSeeker()
    {
        var ct = TestContext.Current.CancellationToken;

        // Seed: Identity-user UTAN matchande JobSeeker (orphan från tidigare körning).
        //
        // #508 grace-fönster: sweepen sopar numera en JobSeeker-lös Identity-user ENDAST
        // om den är ÄLDRE än 1h-fönstret (en färsk orphan presumeras mid-registrering per
        // ADR 0024 två-boundary och sopas aldrig). Detta test är regressions-guarden
        // "åldrade orphans sopas fortfarande" → vi ÅLDRAR därför den seedade orphanen
        // förbi grace-fönstret. CreatedAt sätts explicit FÖRE CreateAsync: kolumnen är
        // ValueGeneratedOnAdd (store-default now()), som bara fyller CLR-sentinelen
        // default(DateTimeOffset) — ett explicit värde insertas verbatim och gör
        // användaren sweepbar. Åldern mäts mot AccountHardDeleters DI-resolvade
        // IDateTimeProvider (riktig systemklocka), därför en real-tid-offset.
        var orphanEmail = $"orphan-{Guid.NewGuid():N}@test.local";
        Guid orphanUserId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = orphanEmail,
                Email = orphanEmail,
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-2), // äldre än #508 1h-grace → sweepbar
            };
            var result = await userManager.CreateAsync(user);
            result.Succeeded.ShouldBeTrue("seed: Identity-user måste skapas");
            orphanUserId = user.Id;
        }

        // Akt: kör jobbet (Steg 0 ska plocka upp orphan)
        await RunJobAsync(DateTimeOffset.UtcNow, ct);

        // Verifiera: orphan borta
        using (var scope = _fixture.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var orphan = await userManager.FindByIdAsync(orphanUserId.ToString());
            orphan.ShouldBeNull("orphan Identity-rad ska rensas av Steg 0");
        }
    }

    [Fact]
    public async Task CleanupIdentityOrphans_DoesNotSweepIdentityUserWithinGraceWindow()
    {
        // #508 (epik #482 PR-2) — CTO-bunden RED-test. En Identity-user UTAN JobSeeker
        // som är YNGRE än grace-fönstret (1h) presumeras vara mid-registrering: per
        // ADR 0024 två-boundary commit:as Identity-raden FÖRE JobSeeker-raden, så en
        // helt färsk JobSeeker-lös Identity-user är förväntad och transient — den ska
        // ALDRIG sopas som orphan.
        //
        // RÖD mot nuvarande kod: CleanupIdentityOrphansAsync saknar än så länge ålders-
        // filtret och sopar VARJE JobSeeker-lös Identity-user oavsett ålder → den färska
        // användaren nedan raderas och FindByIdAsync returnerar null. GRÖN efter att
        // grace-filtret (CreatedAt <= clock.UtcNow − 1h) landat.
        var ct = TestContext.Current.CancellationToken;

        // Seed: FÄRSK Identity-user utan JobSeeker. CreatedAt lämnas OSATT ⇒ store-
        // defaulten now() (ValueGeneratedOnAdd) stämplar en tidpunkt inom grace-fönstret
        // ⇒ mid-registrering-presumtionen gäller. Distinkt e-post för test-isolering.
        var freshEmail = $"fresh-orphan-{Guid.NewGuid():N}@test.local";
        Guid freshUserId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = freshEmail, Email = freshEmail };
            var result = await userManager.CreateAsync(user);
            result.Succeeded.ShouldBeTrue("seed: färsk Identity-user måste skapas");
            freshUserId = user.Id;
        }

        // Akt: kör jobbet (Steg 0 orphan-cleanup).
        await RunJobAsync(DateTimeOffset.UtcNow, ct);

        // Verifiera: den färska användaren finns KVAR.
        using (var scope = _fixture.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var fresh = await userManager.FindByIdAsync(freshUserId.ToString());
            fresh.ShouldNotBeNull(
                "Identity-user inom grace-fönstret (mid-registrering, ADR 0024 två-boundary) ska ALDRIG sopas");
        }
    }

    [Fact]
    public async Task CleanupIdentityOrphans_DoesNotDeleteReverseOrphan_AndForwardSweepStillRuns()
    {
        // #508 defense-in-depth (non-destruktivt). En REVERSE orphan är en JobSeeker vars
        // UserId saknar motsvarande Identity-user (ADR 0024 två-boundary-glapp åt andra
        // hållet). Grace-sweepen DETEKTERAR + LOGGAR (Warning, count-only) sådana rader men
        // RADERAR dem ALDRIG här — reverse-orphan-radering är en separat concern (#524).
        //
        // Vad testet BEVISAR (och namnet speglar): det bindande beteende-kontraktet —
        // reverse orphan RADERAS ALDRIG, och detektionen STÖR INTE den ordinarie
        // forward-sweepen. Detektionens LOGG-emission (Warning, count-only) asserteras
        // medvetet INTE: en ren fångst av ILogger<AccountHardDeleter> hade krävt antingen en
        // ny testpaketberoende (Microsoft.Extensions.Diagnostics.Testing, §9.2-diskussion) eller
        // en in-memory ILoggerProvider i den DELADE WorkerTestFixture (fixture-kirurgi som
        // övriga Worker-tester inte ska bära) — oproportionerligt för en ren synlighetssignal.
        // Warning-loggen är i stället verifierad via code review (alla tre review-agenter läste
        // LogReverseOrphansDetected). Ett kast i jobbet fäller testet direkt (klausul (a)).
        var ct = TestContext.Current.CancellationToken;

        // Seed A — REVERSE orphan: en JobSeeker med slumpad UserId (ingen Identity-user),
        // INTE soft-deletad (så hard-delete-steget, som bara plockar mogna soft-deletade
        // konton, aldrig rör den).
        var reverseOrphanUserId = Guid.NewGuid();
        JobSeekerId reverseOrphanSeekerId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = new FixedClock(DateTimeOffset.UtcNow.AddDays(-1));
            var seeker = JobSeeker.Register(reverseOrphanUserId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
            db.JobSeekers.Add(seeker);
            await db.SaveChangesAsync(ct);
            reverseOrphanSeekerId = seeker.Id;
        }

        // Seed B — legit ÅLDRAD forward orphan: Identity-user utan JobSeeker, CreatedAt 2h
        // bakåt (äldre än 1h-grace ⇒ sweepbar). CreatedAt sätts FÖRE CreateAsync
        // (ValueGeneratedOnAdd insertar värdet verbatim; real-tid-offset mot AccountHardDeleters
        // DI-resolvade systemklocka).
        var forwardEmail = $"fwd-orphan-{Guid.NewGuid():N}@test.local";
        Guid forwardUserId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = forwardEmail,
                Email = forwardEmail,
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-2), // äldre än #508 1h-grace → sweepbar
            };
            var result = await userManager.CreateAsync(user);
            result.Succeeded.ShouldBeTrue("seed: åldrad forward-orphan Identity-user måste skapas");
            forwardUserId = user.Id;
        }

        // Akt: (a) inget kast får ske — ett kast fäller testet via oavlyssnad exception.
        await RunJobAsync(DateTimeOffset.UtcNow, ct);

        using var verifyScope = _fixture.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var verifyUserManager = verifyScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        // (b) reverse-orphan JobSeeker finns KVAR — reverse orphans är LOG-ONLY här.
        var reverseSeekerAfter = await verifyDb.JobSeekers
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(js => js.Id == reverseOrphanSeekerId, ct);
        reverseSeekerAfter.ShouldNotBeNull(
            "reverse orphan (JobSeeker utan Identity-user) ska DETEKTERAS men ALDRIG raderas här (log-only, #524)");

        // (c) den åldrade forward-orphanen sopades — reverse-orphan-detektionen får inte
        // störa den ordinarie forward-sweepen.
        var forwardAfter = await verifyUserManager.FindByIdAsync(forwardUserId.ToString());
        forwardAfter.ShouldBeNull(
            "åldrad forward orphan ska fortfarande sopas — reverse-orphan-detektion får inte störa forward-sweepen");
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToSavedSearchesAndRecentJobSearches()
    {
        // GDPR Art. 17-cascade (ADR 0060 Mekanik-not 5 + ADR 0024-amend
        // 2026-05-20): SavedSearches och RecentJobSearches saknar databas-FK
        // till JobSeekers (ADR 0011 strongly-typed soft-reference). De måste
        // raderas explicit i HardDeleteAccountAsync — annars orphan-PII (q-
        // fritext, namn-värdig sökterm) blir kvar efter konto-radering.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));

        var (userId, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);

        // Seed SavedSearch + RecentJobSearch för seekern
        Guid savedSearchId;
        Guid recentSearchId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = new FixedClock(oldDeletedAt.AddDays(-2));
            var criteria = SearchCriteria.Create(
                occupationGroup: ["grp_12345"], occupationName: [], municipality: ["sthlm_kn"],
                region: ["stockholm"], employmentType: null, worktimeExtent: null,
                employer: null,
                remote: false,
                q: "developer",
                sortBy: JobAdSortBy.PublishedAtDesc).Value;

            var saved = SavedSearch.Create(jobSeekerId, "Mitt sök", criteria, false, clock).Value;
            db.SavedSearches.Add(saved);

            var recent = RecentJobSearch.Capture(jobSeekerId, criteria, 10, clock.UtcNow);
            db.RecentJobSearches.Add(recent);

            await db.SaveChangesAsync(ct);
            savedSearchId = saved.Id.Value;
            recentSearchId = recent.Id.Value;
        }

        await RunJobAsync(now, ct);

        using var verifyScope = _fixture.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var savedAfter = await verifyDb.SavedSearches
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == new SavedSearchId(savedSearchId), ct);
        savedAfter.ShouldBeNull("SavedSearch ska cascade-raderas vid hard-delete (GDPR Art. 17)");

        var recentAfter = await verifyDb.RecentJobSearches
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == new RecentJobSearchId(recentSearchId), ct);
        recentAfter.ShouldBeNull("RecentJobSearch ska cascade-raderas vid hard-delete (GDPR Art. 17)");
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToSavedJobAds()
    {
        // F6 P5 Punkt 2 Del A — SavedJobAd cascade-paritet (ADR 0024-amend
        // 2026-05-23): saved_job_ads saknar databas-FK till job_seekers
        // (ADR 0011 strongly-typed soft-reference). Måste raderas explicit i
        // HardDeleteAccountAsync — annars orphan-rader efter konto-radering.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));

        var (_, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);

        Guid savedJobAdId;
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var savedJobAdJobAdId = new JobAdId(Guid.NewGuid());
            var saved = SavedJobAd.Save(
                jobSeekerId, savedJobAdJobAdId, oldDeletedAt.AddDays(-2));
            db.SavedJobAds.Add(saved);
            await db.SaveChangesAsync(ct);
            savedJobAdId = saved.Id.Value;
        }

        await RunJobAsync(now, ct);

        using var verifyScope = _fixture.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var savedJobAdAfter = await verifyDb.SavedJobAds
            .AsNoTracking()
            .FirstOrDefaultAsync(
                s => s.Id == new SavedJobAdId(savedJobAdId), ct);
        savedJobAdAfter.ShouldBeNull(
            "SavedJobAd ska cascade-raderas vid hard-delete (GDPR Art. 17, ADR 0024 amend 2026-05-23)");
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToFeedbackItsNoticesAndPromptSuppressions()
    {
        // GDPR Art. 17 (#1979): feedback_submissions, feedback_notifications and feedback_prompt_suppressions are
        // FK-less by-JobSeekerId aggregates (ADR 0011) stored in plaintext, so HardDeleteAccountAsync must delete the
        // rows themselves. A queued notice is included on purpose: no pending send may outlive the account.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));
        var (_, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);
        var otherJobSeekerId = await JobSeekerIdOfAsync(await SeedActiveAccountAsync(ct), ct);

        // Sent while the account was live (it registered a day before its deletion). One notice is still Queued: the
        // dispatch job claims nothing while no recipient is deliverable
        // (FeedbackNotificationDispatchJobTests.RunAsync_WithoutADeliverableRecipient_ClaimsAndSendsNothing). The
        // other was accepted through the job's own claim-then-outcome transforms.
        var sentAt = oldDeletedAt.AddHours(-12);
        await SeedFeedbackAsync(jobSeekerId, FeedbackPage.Jobs, sentAt, accepted: false, ct);
        var answered = await SeedFeedbackAsync(jobSeekerId, FeedbackPage.Cv, sentAt.AddMinutes(5), accepted: true, ct);
        var otherAnswered = await SeedFeedbackAsync(otherJobSeekerId, FeedbackPage.Jobs, now.AddDays(-1), accepted: false, ct);
        // #2069: an administrator answered while the account was live, as SendFeedbackReplyCommandHandler saves it.
        await SeedReplyAsync(answered, sentAt.AddHours(1), ct);
        await SeedReplyAsync(otherAnswered, now.AddHours(-1), ct);

        (await CountFeedbackAsync(jobSeekerId, ct)).ShouldBe((2, 2, 2), "seed: two submissions, two notices, two pages");
        (await CountQueuedNoticesAsync(jobSeekerId, ct)).ShouldBe(1, "seed: one notice is still waiting to be sent");
        (await CountFeedbackAsync(otherJobSeekerId, ct)).ShouldBe((1, 1, 1), "seed: another account's feedback");
        (await CountRepliesAsync(jobSeekerId, ct)).ShouldBe(1, "seed: one reply to the account");

        await RunJobAsync(now, ct);

        (await CountFeedbackAsync(jobSeekerId, ct)).ShouldBe((0, 0, 0),
            "the account's feedback, its notices (queued included) and its prompt suppressions are hard-deleted (GDPR Art. 17)");
        (await CountFeedbackAsync(otherJobSeekerId, ct)).ShouldBe((1, 1, 1),
            "the cascade is scoped to the deleted account");
        (await CountRepliesAsync(jobSeekerId, ct)).ShouldBe(0, "the replies sent to the account are hard-deleted too");
        (await CountRepliesAsync(otherJobSeekerId, ct)).ShouldBe(1, "and only the deleted account's");
    }

    private async Task SeedReplyAsync(FeedbackSubmission submission, DateTimeOffset at, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var reply = FeedbackReply.Start(
            submission, 0, Guid.NewGuid(), FeedbackReplyText.Create("Tack för din feedback.").Value, at).Value;
        db.FeedbackReplies.Add(reply);
        await db.SaveChangesAsync(ct);
        reply.RecordAccepted(at).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);
    }

    private async Task<int> CountRepliesAsync(JobSeekerId owner, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().FeedbackReplies.AsNoTracking()
            .CountAsync(r => r.JobSeekerId == owner, ct);
    }

    // The submit handler's one save at sentAt (the submission, its notice, the page's first suppression), and when
    // accepted, FeedbackNotificationDispatchJob's claim and outcome saved in its order.
    private async Task<FeedbackSubmission> SeedFeedbackAsync(
        JobSeekerId owner, FeedbackPage page, DateTimeOffset sentAt, bool accepted, CancellationToken ct,
        bool withScreenshot = false)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var submitted = FeedbackSubmission.Submit(
            owner, Guid.NewGuid(), page, FeedbackRating.Create(4).Value, FeedbackComment.Create("Bra sida.").Value,
            ReportedClientContext.FromReported(null, null, null, null, null, null, null, null, null), null, sentAt);
        submitted.IsSuccess.ShouldBeTrue();
        var submission = submitted.Value;
        var notice = FeedbackNotification.QueueFor(submission);
        db.FeedbackSubmissions.Add(submission);
        if (withScreenshot)
        {
            var png = EncodeFeedbackOnePixelPng();
            var attached = FeedbackScreenshot.AttachTo(submission, png, 1, 1);
            attached.IsSuccess.ShouldBeTrue();
            var screenshot = attached.Value;
            screenshot.SubmissionId.ShouldBe(submission.Id);
            screenshot.JobSeekerId.ShouldBe(owner);
            screenshot.SubmittedAt.ShouldBe(submission.SubmittedAt);
            screenshot.Width.ShouldBe(1);
            screenshot.Height.ShouldBe(1);
            screenshot.Content.ToArray().ShouldBe(png);
            db.FeedbackScreenshots.Add(screenshot);
        }
        db.FeedbackNotifications.Add(notice);
        if (!await db.FeedbackPromptSuppressions.AnyAsync(s => s.JobSeekerId == owner && s.Page == page, ct))
            db.FeedbackPromptSuppressions.Add(FeedbackPromptSuppression.Record(owner, page));
        await db.SaveChangesAsync(ct);

        if (!accepted)
            return submission;
        var sendAt = sentAt.AddMinutes(1);
        notice.Claim(sendAt).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);
        notice.RecordAccepted(sendAt).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(ct);
        return submission;
    }

    private async Task<(int Submissions, int Notices, int Suppressions)> CountFeedbackAsync(
        JobSeekerId owner, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.FeedbackSubmissions.AsNoTracking().CountAsync(s => s.JobSeekerId == owner, ct),
            await db.FeedbackNotifications.AsNoTracking().CountAsync(n => n.JobSeekerId == owner, ct),
            await db.FeedbackPromptSuppressions.AsNoTracking().CountAsync(s => s.JobSeekerId == owner, ct));
    }

    private async Task<int> CountQueuedNoticesAsync(JobSeekerId owner, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().FeedbackNotifications.AsNoTracking()
            .CountAsync(n => n.JobSeekerId == owner && n.State == FeedbackNotificationState.Queued, ct);
    }

    private async Task<JobSeekerId> JobSeekerIdOfAsync(Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().JobSeekers.AsNoTracking()
            .Where(js => js.UserId == userId)
            .Select(js => js.Id)
            .SingleAsync(ct);
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToParsedResume()
    {
        // GDPR Art. 17-cascade (#370, found by the #268 audit). ParsedResume is the
        // raw-CV staging aggregate (ADR 0074) and an FK-less by-JobSeekerId
        // soft-reference (ADR 0011 — no DB-FK to job_seekers, same pattern as
        // SavedSearches/RecentJobSearches/SavedJobAds/UserJobAdMatch). It must be
        // deleted EXPLICITLY in HardDeleteAccountAsync. Crypto-erasure
        // (DeleteDataKeysAsync) only renders the DEK-encrypted columns
        // (raw_text/parsed_content_enc) unreadable — it does NOT remove the PLAINTEXT
        // columns (source_file_name, frequently the data subject's name; job_seeker_id),
        // so the orphaned ROWS themselves leak PII. This test seeds a GENUINELY
        // encrypted parsed_resumes row (full DEK pipeline, parity
        // ParsedResumeEncryptionTests) for a matured soft-deleted account, asserts it
        // EXISTS pre-run (so the test is not vacuously green), then asserts 0 rows
        // remain for that JobSeekerId after the job.
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));

        var (_, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);

        await SeedParsedResumeForJobSeekerAsync(jobSeekerId, ct);

        // Pre-condition: exactly one parsed_resumes row exists for this JobSeeker
        // (IgnoreQueryFilters — the account is soft-deleted, so its children are
        // filtered out of default queries). Projects Id only — never materialises the
        // encrypted aggregate (no warmed DEK in this scope).
        using (var preScope = _fixture.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var preCount = await preDb.ParsedResumes
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.JobSeekerId == jobSeekerId)
                .CountAsync(ct);
            preCount.ShouldBe(1, "seed must persist exactly one parsed_resumes row before the job runs");
        }

        await RunJobAsync(now, ct);

        using var verifyScope = _fixture.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var remaining = await verifyDb.ParsedResumes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.JobSeekerId == jobSeekerId)
            .CountAsync(ct);
        remaining.ShouldBe(0,
            "ParsedResume ska cascade-raderas vid hard-delete (GDPR Art. 17, #370, found by #268 audit) — "
            + "annars orphan:as plaintext source_file_name (PII) + job_seeker_id efter konto-radering");
    }

    [Fact]
    public async Task RunAsync_CascadesHardDelete_ToApplicationResumeAndUserJobAdMatch()
    {
        // GDPR Art. 17 cascade-completeness (#399, behavioral follow-up to the #374
        // build-time fitness function). AccountHardDeleteCascadeFitnessTests proves
        // every FK-less user-owned aggregate is WIRED into HardDeleteAccountAsync
        // (structural); this oracle proves the cascade RUNS for the three not yet
        // asserted here — Application (by JobSeekerId), Resume (by JobSeekerId; its
        // ResumeVersions go via DB-FK CASCADE), and UserJobAdMatch (FK-less by UserId,
        // ADR 0080), plus CompanyWatch (FK-less by UserId, ADR 0087 D3, #311 PR-3) and
        // FollowedCompanyAdHit (FK-less by UserId, ADR 0087 D5, #311 PR-4), and
        // CompanyWatchCriterion (FK-less by UserId, #560 Fork A1, DPIA Part D C-D1).
        //
        // #1681 (ADR 0139; security-auditor Major 5(b), 2026-09-06) — and the criterion's two
        // MATERIALISED tables. Those are NOT FK-less by UserId: they hang off the criterion by a
        // DB-level FK with ON DELETE CASCADE, so nothing in HardDeleteAccountAsync mentions them and
        // AccountHardDeleteCascadeFitnessTests cannot see them either (its partition is over
        // AggregateRoots, and under ADR 0139's Infrastructure-scoped form these are read models).
        // That is exactly why the auditor made this oracle MANDATORY rather than recommended: it is
        // the ONLY thing in the repo that measures whether derived personal data about the user
        // survives her account deletion (Art. 17, Art. 5(1)(e)).
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var oldDeletedAt = now.AddDays(-(RestoreWindowDays + 1));

        var (userId, jobSeekerId) = await SeedSoftDeletedAccountAsync(oldDeletedAt, ct);

        // Application — coverLetter null (the DEK-encrypted column) so the seed write
        // needs no warm owner DEK (parity ApplyToJobAdAsync); job_ad_id is a soft
        // reference, NO FK (ApplicationConfiguration). UserJobAdMatch — DEK-free
        // plaintext concept-ids, keyed by UserId. Both seeded in one scope.
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seedClock = new FixedClock(oldDeletedAt.AddDays(-2));

            var application = DomainApplication.Create(
                jobSeekerId, JobAdId.New(), coverLetter: null,
                manualPosting: null, seedClock).Value;
            db.Applications.Add(application);

            var match = UserJobAdMatch.Create(
                userId, JobAdId.New(), NotifiableMatchGrade.Top, ["csharp"], seedClock).Value;
            db.UserJobAdMatches.Add(match);

            // CompanyWatch — FK-less by UserId (ADR 0087 D3, #311 PR-3), plaintext org.nr.
            var watch = CompanyWatch.Follow(
                userId, OrganizationNumber.Create("5592804784").Value, seedClock).Value;
            db.CompanyWatches.Add(watch);

            // FollowedCompanyAdHit — FK-less by UserId (ADR 0087 D5, #311 PR-4), the company-follow
            // notification-delivery record.
            var hit = FollowedCompanyAdHit.Create(
                userId, JobAdId.New(), watch.Id, seedClock).Value;
            db.FollowedCompanyAdHits.Add(hit);

            // CompanyWatchCriterion — FK-less by UserId (#560 Fork A1, DPIA Part D C-D1). The
            // criterion is personal data ABOUT THE USER (which industries and towns they job-hunt in
            // — profiling-adjacent), so like CompanyWatch it orphans on hard-delete unless deleted
            // EXPLICITLY. The cascade is the only thing that erases it, which is why the C-D1
            // argument needs a behavioural oracle and not just the structural fitness proxy.
            var criteria = CompanyWatchCriteriaSpec.Create(["62010"], ["0180"]).Value;
            var criterion = CompanyWatchCriterion.Create(
                userId, criteria, "IT i Stockholm", seedClock).Value;
            db.CompanyWatchCriteria.Add(criterion);

            // TWO criteria, both live. This slot used to hold a SOFT-DELETED second row (a
            // security-auditor Minor 1 from 2026-07-13, guarding "does the cascade see rows the
            // query filter hides?"). That risk is now structurally unreachable rather than untested:
            // delete is HARD (C-D8/G1), no row can be stamped, and the demolition PR removed the
            // method, the column and the filter. The seed is NOT simply dropped — the second row
            // stays, re-aimed at the strongest property still expressible here: the sweep is
            // SET-WIDE. With one row a cascade that erased only the first match would pass; with two
            // it cannot. (The retired mandate's actual successor is the iff-guard in
            // AccountHardDeleteCascadeFitnessTests, which is build-time and covers every arm.)
            var secondCriteria = CompanyWatchCriteriaSpec.Create(["43210"], ["1480"]).Value;
            var secondCriterion = CompanyWatchCriterion.Create(
                userId, secondCriteria, "El i Göteborg", seedClock).Value;
            db.CompanyWatchCriteria.Add(secondCriterion);

            // CompanyWatchCriterionAdHit (ADR 0175 D10, #1663) — one hit per criterion, through the
            // production factory. Erased by the explicit arm in HardDeleteAccountAsync, ordered before its
            // criterion by the EF-modelled FK.
            db.CompanyWatchCriterionAdHits.Add(
                CompanyWatchCriterionAdHit.Create(criterion, JobAdId.New(), seedClock).Value);
            db.CompanyWatchCriterionAdHits.Add(
                CompanyWatchCriterionAdHit.Create(secondCriterion, JobAdId.New(), seedClock).Value);

            await db.SaveChangesAsync(ct);

            // #1681 — one ACTIVE register company matching the FIRST criterion, so the
            // materialisation below has something real to write. Seeded through the same raw-SQL
            // shape ScbCompanyRegisterStore's upsert emits.
            //
            // The register is CLEARED first, and that is not tidiness: this collection shares one
            // database, sibling suites seed register rows that match this test's predicate, and the
            // member count below is a function of how many of them survive. Depending on another
            // test's leftovers is depending on execution order — it passed locally and failed in CI
            // at 5 instead of 1. A test owns its fixture or it measures nothing reliably.
            await db.Database.ExecuteSqlRawAsync("DELETE FROM company_register;", ct);
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO company_register (
                    organization_number, company_name, sate_kommun_code, sate_kommun_name,
                    sni_codes, reklamsparr, scb_status_raw, status, synced_at, created_at)
                VALUES ('5560000001', 'IT-bolaget AB', '0180', NULL,
                        ARRAY['62010'], false, '1', 'Active', now(), now());
                """, ct);
        }

        // Only a company with an Active ad is a member (ADR 0216).
        await MemberAds.SeedOnePerCompanyAsync(_fixture.Services, ct, "5560000001");

        // #1681 — the ids THIS test owns. The counts below are scoped to them rather than
        // taken over the whole table: the Worker fixture shares one database across the collection,
        // so a global count is a claim about every other test's leftovers as well as this one's.
        // That is not a hypothetical — it broke the moment a sibling suite started seeding criteria.
        var ownedCriterionIds = await ReadCriterionIdsAsync(userId, ct);
        ownedCriterionIds.Count.ShouldBe(2, "seed: exakt två kriterier ska tillhöra det här kontot");

        // #1681 — run the PRODUCTION materialiser to create the derived rows. Deliberately not a
        // hand-written INSERT: the state under test must be one src/ produces (CLAUDE.md §5 Tests:),
        // and hand-seeding it here would make the assertion rest on a premise production never emits.
        using (var materialiseScope = _fixture.Services.CreateScope())
        {
            var materialiser = materialiseScope.ServiceProvider
                .GetRequiredService<ICompanyWatchCriterionMaterialiser>();
            // The RUN total is deliberately not asserted — it counts every criterion in the shared
            // database. What this test needs is that ITS criterion got its member row, which the
            // scoped pre-condition below measures.
            await materialiser.MaterialiseAsync(ct);
        }

        // Resume — its initial Master ResumeVersion carries DEK-encrypted content
        // (content_enc, ADR 0049), so the seed warms the owner DEK first.
        await SeedResumeForJobSeekerAsync(jobSeekerId, ct);

        // Pre-condition: one row each exists (so no assertion is vacuously green).
        // IgnoreQueryFilters — the account is soft-deleted; counts project no
        // encrypted column (SQL COUNT), so no warm DEK is needed in this scope.
        using (var preScope = _fixture.Services.CreateScope())
        {
            var preDb = preScope.ServiceProvider.GetRequiredService<AppDbContext>();

            var appCount = await preDb.Applications
                .IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.JobSeekerId == jobSeekerId).CountAsync(ct);
            appCount.ShouldBe(1, "seed must persist exactly one application row before the job runs");

            var resumeCount = await preDb.Resumes
                .IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.JobSeekerId == jobSeekerId).CountAsync(ct);
            resumeCount.ShouldBe(1, "seed must persist exactly one resume row before the job runs");

            var matchCount = await preDb.UserJobAdMatches
                .IgnoreQueryFilters().AsNoTracking()
                .Where(m => m.UserId == userId).CountAsync(ct);
            matchCount.ShouldBe(1, "seed must persist exactly one user_job_ad_match row before the job runs");

            var watchCount = await preDb.CompanyWatches
                .IgnoreQueryFilters().AsNoTracking()
                .Where(w => w.UserId == userId).CountAsync(ct);
            watchCount.ShouldBe(1, "seed must persist exactly one company_watches row before the job runs");

            var hitCount = await preDb.FollowedCompanyAdHits
                .IgnoreQueryFilters().AsNoTracking()
                .Where(h => h.UserId == userId).CountAsync(ct);
            hitCount.ShouldBe(1, "seed must persist exactly one followed_company_ad_hits row before the job runs");

            // TWO rows, both live — so the post-condition below proves a SET-WIDE sweep and not just
            // "the first row went". IgnoreQueryFilters is deliberately absent: this aggregate has no
            // query filter to see past (C-D8/G1), and asserting one here would misdescribe the read
            // exactly the way the demolished apparatus did.
            var criterionCount = await preDb.CompanyWatchCriteria
                .AsNoTracking()
                .Where(c => c.UserId == userId).CountAsync(ct);
            criterionCount.ShouldBe(2,
                "seed must persist exactly two company_watch_criteria rows before the job runs — "
                + "two, so a cascade that erased only one would not pass");

            (await preDb.CompanyWatchCriterionAdHits.AsNoTracking()
                .Where(h => h.UserId == userId).CountAsync(ct)).ShouldBe(2,
                "seed must persist one company_watch_criterion_ad_hits row per criterion before the job runs");

            // #1681 — the derived rows exist before the job runs. Without this pre-condition the
            // post-condition below would pass on an empty table, which is the vacuous-green shape
            // this suite already guards against everywhere else.
            (await CountCriterionMembersAsync(preDb, ownedCriterionIds, ct)).ShouldBe(1,
                "seed must persist exactly one company_watch_criterion_members row for THIS account's "
                + "criteria before the job runs");
            (await CountCriterionMaterialisationsAsync(preDb, ownedCriterionIds, ct)).ShouldBe(2,
                "seed must persist a materialisation state row for BOTH of this account's criteria");
        }

        await RunJobAsync(now, ct);

        using var verifyScope = _fixture.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var applicationsAfter = await verifyDb.Applications
            .IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.JobSeekerId == jobSeekerId).CountAsync(ct);
        applicationsAfter.ShouldBe(0,
            "Application ska hard-raderas vid konto-radering (GDPR Art. 17)");

        var resumesAfter = await verifyDb.Resumes
            .IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.JobSeekerId == jobSeekerId).CountAsync(ct);
        resumesAfter.ShouldBe(0,
            "Resume ska hard-raderas vid konto-radering (GDPR Art. 17); dess ResumeVersions "
            + "(aggregat-interna barn, ingen egen DbSet) följer via DB-FK ON DELETE CASCADE "
            + "(ResumeConfiguration) när parent-raden tas bort");

        var matchesAfter = await verifyDb.UserJobAdMatches
            .IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == userId).CountAsync(ct);
        matchesAfter.ShouldBe(0,
            "UserJobAdMatch (FK-löst by UserId, ADR 0080) ska hard-raderas vid konto-radering (GDPR Art. 17)");

        var watchesAfter = await verifyDb.CompanyWatches
            .IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.UserId == userId).CountAsync(ct);
        watchesAfter.ShouldBe(0,
            "CompanyWatch (FK-löst by UserId, ADR 0087 D3) ska hard-raderas vid konto-radering (GDPR Art. 17)");

        var hitsAfter = await verifyDb.FollowedCompanyAdHits
            .IgnoreQueryFilters().AsNoTracking()
            .Where(h => h.UserId == userId).CountAsync(ct);
        hitsAfter.ShouldBe(0,
            "FollowedCompanyAdHit (FK-löst by UserId, ADR 0087 D5) ska hard-raderas vid konto-radering (GDPR Art. 17)");

        var criteriaAfter = await verifyDb.CompanyWatchCriteria
            .AsNoTracking()
            .Where(c => c.UserId == userId).CountAsync(ct);
        criteriaAfter.ShouldBe(0,
            "CompanyWatchCriterion (FK-löst by UserId, #560 Fork A1) ska hard-raderas vid konto-radering "
            + "(GDPR Art. 17, DPIA Part D C-D1) — annars orphan:as profileringsnära PII (vilka branscher "
            + "och orter användaren jobbsöker i) efter konto-radering");

        (await verifyDb.CompanyWatchCriterionAdHits.AsNoTracking()
            .Where(h => h.UserId == userId).CountAsync(ct)).ShouldBe(0,
            "CompanyWatchCriterionAdHit (ADR 0175 D10) ska hard-raderas vid konto-radering (GDPR Art. 17) — "
            + "raden visar vilka annonser som nådde användaren genom en branschbevakning");

        // #1681 (security-auditor Major 5(b)) — the derived tables go with the criterion, via the
        // DB-level FK cascade and nothing else. No line of HardDeleteAccountAsync names these
        // tables; if the FK were dropped or weakened to NO ACTION, the criterion delete would either
        // fail or leave the members behind, and this is the assertion that would catch it.
        (await CountCriterionMembersAsync(verifyDb, ownedCriterionIds, ct)).ShouldBe(0,
            "company_watch_criterion_members ska raderas när kriteriet raderas vid konto-radering "
            + "(GDPR Art. 17 / Art. 5(1)(e), ADR 0139) — härledd personuppgift om användaren får "
            + "inte överleva kriteriet den härleddes ur");
        (await CountCriterionMaterialisationsAsync(verifyDb, ownedCriterionIds, ct)).ShouldBe(0,
            "company_watch_criterion_materialisations ska raderas på samma sätt — annars blir en "
            + "halv materialisering kvar efter att kontot är borta");
    }

    // #1681 — the two materialisation tables are Infrastructure-internal and deliberately NOT DbSets
    // on IAppDbContext (DPIA C-D4 firewall), so they are counted with raw SQL rather than LINQ. That
    // is the same reason the production read path goes through ICompanyWatchBrowseQuery.
    private async Task<IReadOnlyList<Guid>> ReadCriterionIdsAsync(
        Guid userId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.CompanyWatchCriteria
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => c.Id.Value)
            .ToListAsync(ct);
    }

    private static async Task<int> CountCriterionMembersAsync(
        AppDbContext db, IReadOnlyList<Guid> criterionIds, CancellationToken ct) =>
        (await db.Database
            .SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM company_watch_criterion_members "
                + "WHERE criterion_id = ANY({0});",
                criterionIds.ToArray())
            .ToListAsync(ct))[0];

    private static async Task<int> CountCriterionMaterialisationsAsync(
        AppDbContext db, IReadOnlyList<Guid> criterionIds, CancellationToken ct) =>
        (await db.Database
            .SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM company_watch_criterion_materialisations "
                + "WHERE criterion_id = ANY({0});",
                criterionIds.ToArray())
            .ToListAsync(ct))[0];

    // ─── Helpers ───

    /// <summary>
    /// Seeds ONE genuinely encrypted <see cref="ParsedResume"/> row for
    /// <paramref name="jobSeekerId"/> against real Postgres. ParsedResume carries
    /// DEK-encrypted columns (<c>raw_text</c> Form A, <c>parsed_content_enc</c> Form B,
    /// ADR 0074 Invariant 3) → the write goes through the field-encryption interceptor,
    /// which fails-closed without a WARM owner DEK. So we warm the owner DEK in-scope
    /// (<see cref="ICurrentDataOwner.SetOwner"/> + <c>GetOrCreateDataKeyAsync</c>) before
    /// <c>SaveChangesAsync</c> — the exact pattern <c>ParsedResumeEncryptionTests</c>
    /// uses. A PII-bearing <c>source_file_name</c> ("CV_Test_Person.pdf") makes the
    /// orphan-leak the test guards against concrete.
    /// </summary>
    private async Task SeedParsedResumeForJobSeekerAsync(JobSeekerId jobSeekerId, CancellationToken ct, DateTimeOffset? createdAt = null)
    {
        var clock = new FixedClock(createdAt ?? DateTimeOffset.UtcNow);

        using var scope = _fixture.Services.CreateScope();

        // Warm the owner DEK so the field-encryption write interceptor encrypts (not
        // fails-closed). Keyed by JobSeekerId — the data owner of the parsed CV.
        var dataKeyStore = scope.ServiceProvider.GetRequiredService<IUserDataKeyStore>();
        var currentDataOwner = scope.ServiceProvider.GetRequiredService<ICurrentDataOwner>();
        currentDataOwner.SetOwner(jobSeekerId);
        var dek = await dataKeyStore.GetOrCreateDataKeyAsync(jobSeekerId, ct);
        CryptographicOperations.ZeroMemory(dek);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var content = new ParsedResumeContent(
            new ParsedContact("Test Person", "test@example.com", "070-0000000", "Stockholm"),
            profile: "Backend-utvecklare.",
            skills: ["C#", "PostgreSQL"]);

        var confidence = ParseConfidence.FromSections(
        [
            new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, ["name extracted"]),
        ]);

        var parsed = ParsedResume.Create(
            jobSeekerId,
            "CV_Test_Person.pdf", // plaintext PII column — the orphan-leak this test guards
            "application/pdf",
            ResumeLanguage.Sv,
            content,
            rawText: "Test Person\nBackend-utvecklare",
            confidence,
            PersonnummerScanOutcome.None,
            [],
            clock).Value;

        db.ParsedResumes.Add(parsed);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Seeds ONE <see cref="Resume"/> (with its initial Master <c>ResumeVersion</c>) for
    /// <paramref name="jobSeekerId"/> against real Postgres. The Master version carries
    /// DEK-encrypted content (<c>content_enc</c> Form B, ADR 0049) → the write goes through
    /// the field-encryption interceptor, which fails-closed without a WARM owner DEK. So we
    /// warm the owner DEK in-scope (<see cref="ICurrentDataOwner.SetOwner"/> +
    /// <c>GetOrCreateDataKeyAsync</c>) before <c>SaveChangesAsync</c> — the same pattern
    /// <see cref="SeedParsedResumeForJobSeekerAsync"/> and <c>ResumeEncryptionTests</c> use.
    /// </summary>
    private async Task SeedResumeForJobSeekerAsync(JobSeekerId jobSeekerId, CancellationToken ct, DateTimeOffset? createdAt = null)
    {
        var clock = new FixedClock(createdAt ?? DateTimeOffset.UtcNow);

        using var scope = _fixture.Services.CreateScope();

        // Warm the owner DEK so the field-encryption write interceptor encrypts (not
        // fails-closed). Keyed by JobSeekerId — the data owner of the CV.
        var dataKeyStore = scope.ServiceProvider.GetRequiredService<IUserDataKeyStore>();
        var currentDataOwner = scope.ServiceProvider.GetRequiredService<ICurrentDataOwner>();
        currentDataOwner.SetOwner(jobSeekerId);
        var dek = await dataKeyStore.GetOrCreateDataKeyAsync(jobSeekerId, ct);
        CryptographicOperations.ZeroMemory(dek);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var resume = Resume.Create(jobSeekerId, "Mitt CV", "Test Person", clock).Value;
        db.Resumes.Add(resume);
        await db.SaveChangesAsync(ct);
    }

    private async Task<(Guid UserId, JobSeekerId JobSeekerId)> SeedSoftDeletedAccountAsync(
        DateTimeOffset deletedAt, CancellationToken ct, ExternalSubject? googleSubject = null, bool linkEveryProvider = false)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"hd-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true };
        var coordinator = scope.ServiceProvider.GetRequiredService<IAccountAccessCoordinator>();
        await using var transaction = await coordinator.BeginAsync([user.Id], lifecycle: true, ct);
        var result = await userManager.CreateAsync(user);
        result.Succeeded.ShouldBeTrue("seed: Identity-user måste skapas");

        // JobSeeker.Register tar IDateTimeProvider — vi använder en FixedClock
        // för registreringstid och en separat FixedClock för soft-delete.
        var registerClock = new FixedClock(deletedAt.AddDays(-1)); // registrerades före radering
        var seekerResult = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(registerClock), registerClock);
        seekerResult.IsSuccess.ShouldBeTrue();
        var jobSeeker = seekerResult.Value;

        db.JobSeekers.Add(jobSeeker);
        await db.SaveChangesAsync(ct);

        if (googleSubject is { } subject)
            (await Store(scope).LinkAsync(user.Id, ExternalProviderKey.Google, subject, ct)).ShouldBe(ExternalLinkResult.Linked);
        if (linkEveryProvider)
        {
            foreach (var provider in ExternalProviderKey.Known)
            {
                var providerSubject = ExternalSubject.TryCreate(Guid.NewGuid().ToString("N"))!.Value;
                (await Store(scope).LinkAsync(user.Id, provider, providerSubject, ct)).ShouldBe(ExternalLinkResult.Linked);
            }
        }

        jobSeeker.DeletedAt.ShouldBeNull();
        jobSeeker.SoftDelete(new FixedClock(deletedAt));
        jobSeeker.DeletedAt.ShouldBe(deletedAt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return (user.Id, jobSeeker.Id);
    }

    private async Task<Guid> SeedActiveAccountAsync(CancellationToken ct, DateTimeOffset? registeredAt = null)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var email = $"hd-active-{Guid.NewGuid():N}@test.local";
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, EmailConfirmed = true };
        var coordinator = scope.ServiceProvider.GetRequiredService<IAccountAccessCoordinator>();
        await using var transaction = await coordinator.BeginAsync([user.Id], lifecycle: false, ct);
        (await userManager.CreateAsync(user)).Succeeded.ShouldBeTrue("seed: Identity-user måste skapas");

        var clock = new FixedClock(registeredAt ?? DateTimeOffset.UtcNow);
        var seekerResult = JobSeeker.Register(user.Id, TermsAcceptance.AcceptCurrent(clock), clock);
        seekerResult.IsSuccess.ShouldBeTrue();
        db.JobSeekers.Add(seekerResult.Value);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return user.Id;
    }

    private async Task SeedAuditEntryAsync(Guid userId, Guid aggregateId, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var entry = AuditLogEntry.Create(
            occurredAt: DateTimeOffset.UtcNow,
            correlationId: Guid.NewGuid(),
            userId: userId,
            eventType: "Account.Deleted",
            aggregateType: "JobSeeker",
            aggregateId: aggregateId,
            ipAddress: "10.0.0.1",
            userAgent: "TestAgent");

        db.AuditLogEntries.Add(entry);
        await db.SaveChangesAsync(ct);
    }

    private async Task RunJobAsync(DateTimeOffset now, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var hardDeleter = scope.ServiceProvider.GetRequiredService<IAccountHardDeleter>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger<HardDeleteAccountsJob>();
        var job = new HardDeleteAccountsJob(hardDeleter, new FixedClock(now), logger);
        await job.RunAsync(ct);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
