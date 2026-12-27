using Hangfire;
using Jobbliggaren.Application.Auth.Jobs.HardDeleteAccounts;
using Jobbliggaren.Application.BackgroundJobs;
using Jobbliggaren.Application.Common.Auditing.Jobs.AuditLogRetention;
using Jobbliggaren.Application.CompanyWatches.Jobs.CompanyWatchCriterionScan;
using Jobbliggaren.Application.JobAds.Jobs.ClassifyJuniorJobAds;
using Jobbliggaren.Application.JobAds.Jobs.ExpireJobAds;
using Jobbliggaren.Application.JobAds.Jobs.PurgeRawPayloads;
using Jobbliggaren.Application.JobAds.Jobs.RetainPlatsbankenJobAds;
using Jobbliggaren.Application.Landing.Jobs.RefreshLandingStats;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jobbliggaren.Worker.Hosting;

/// <summary>
/// Registrerar Hangfire <see cref="RecurringJob"/>:s vid Worker-host start.
/// Idempotent — <see cref="IRecurringJobManager.AddOrUpdate{T}(string, System.Linq.Expressions.Expression{System.Action{T}}, string, RecurringJobOptions)"/>
/// kan köras flera gånger utan biverkningar.
///
/// Cron-tider är UTC (Hangfire-default). Schedule (CTO-rond 2026-05-13 punkt 8
/// + architect-design 2026-05-23 retention):
///   */10 *  — sync-platsbanken-stream (10-min cron, overlap-window 15 min)
///   40 *    — materialise-company-watch-criteria (kriterium -> org.nr med aktiv annons, ADR 0139/0216; EGEN options-sektion)
///   2-59/5  — background-matching (per-user matching scan + Toppmatch mail, ADR 0080 Vag 4, ADR 0161)
///   02:00   — sync-platsbanken-snapshot (daglig fullbackfill mot stream-drift)
///   03:00   — audit-log-retention (atomisk partition-DDL, &lt; 100ms typiskt)
///   03:15   — retain-platsbanken-job-ads (snapshot-miss-retention, ADR 0032-amend 2026-05-23)
///   03:45   — expire-job-ads (ExpiresAt-cron, defense-in-depth, ADR 0032-amend 2026-05-23)
///   04:00   — hard-delete-accounts (1h efter retention)
///   04:30   — purge-stale-raw-payloads (30-min padding efter hard-delete)
///   05:00   — backfill-field-encryption (30-min padding efter purge)
///   05:05   — ended-ad-match-retention (deletes matches whose ad has ended, ADR 0208)
///
/// Three jobs follow Swedish time instead, daylight saving included, because a user reads their result as "tonight"
/// (#1665, ADR 0211):
///   22:25   — company-watch-scan (per-user följnings-scan: JobAds IN watched org.nr → FollowedCompanyAdHit, ADR 0087 D5)
///   22:55   — scan-company-watch-criteria (Branschbevakning → CompanyWatchCriterionAdHit, ADR 0175; EGEN options-sektion)
///   00:00–01:59 every minute — periodic-report
///
/// 30-min-padding mellan jobben eliminerar kollision på Hangfire-dashboard
/// vid pålastnings-toppar — även om jobben rör olika tabeller är padding
/// gratis försäkring + tydliga recovery-fönster.
///
/// JobTech-snapshot förlagd till 02:00 UTC (separat timme från admin-jobben)
/// eftersom snapshot kan ta minutar (50-100 MB JSON-parse + tusentals upserts).
/// Stream-cron `*/10` kolliderar 6 ggr/timme med övriga slottar — acceptabelt
/// eftersom stream-cron är HTTP-bunden mot JobTech, inte DB-bunden.
///
/// 02:00 UTC motsvarar svensk natt (03:00 vintertid / 04:00 sommartid) —
/// lägst belastning på dev-DB och ingen konflikt med interaktiv användning.
/// </summary>
public sealed partial class RecurringJobRegistrar(
    IRecurringJobManager manager,
    IOptions<ScbRegisterOptions> scbOptions,
    IOptions<CompanyWatchMaterialisationOptions> materialisationOptions,
    IOptions<OccupationDivisionProfileOptions> profileOptions,
    IOptions<CompanyWatchCriterionScanOptions> criterionScanOptions,
    IOptions<ClassifyJuniorJobAdsOptions> juniorOptions,
    ILogger<RecurringJobRegistrar> logger) : IHostedService
{
    private static readonly RecurringJobOptions SwedishTime = new()
    {
        TimeZone = TimeZoneInfo.FindSystemTimeZoneById(SwedishCalendar.ZoneId),
    };

    public Task StartAsync(CancellationToken cancellationToken)
    {
        manager.AddOrUpdate<SyncPlatsbankenStreamWorker>(
            RecurringJobIds.SyncPlatsbankenStream,
            job => job.RunAsync(CancellationToken.None),
            "*/10 * * * *");  // Var 10:e min, overlap-window 15 min, DisableConcurrentExecution-skyddad

        manager.AddOrUpdate<SyncPlatsbankenSnapshotWorker>(
            RecurringJobIds.SyncPlatsbankenSnapshot,
            job => job.RunAsync(CancellationToken.None),
            Cron.Daily(2));  // 02:00 UTC — daglig fullbackfill, DisableConcurrentExecution(3600)-skyddad

        manager.AddOrUpdate<AuditLogRetentionJob>(
            RecurringJobIds.AuditLogRetention,
            job => job.RunAsync(CancellationToken.None),
            Cron.Daily(3));

        manager.AddOrUpdate<RetainPlatsbankenJobAdsWorker>(
            RecurringJobIds.RetainPlatsbankenJobAds,
            job => job.RunAsync(CancellationToken.None),
            "15 3 * * *");  // 03:15 UTC — efter snapshot-fönstret (02:00, upp till 60 min) + audit-log-retention

        manager.AddOrUpdate<BackgroundMatchingWorker>(
            RecurringJobIds.BackgroundMatching,
            job => job.RunAsync(CancellationToken.None),
            BackgroundMatchingWorker.Cron);  // Every 5 min (:02, :07, …): the per-user matching scan and the Top mail in one run, so a Toppmatch is mailed within minutes of its ad's arrival. ADR 0161.

        manager.AddOrUpdate<CompanyWatchScanWorker>(
            RecurringJobIds.CompanyWatchScan,
            job => job.RunAsync(CancellationToken.None),
            "25 22 * * *",  // 22:25 Swedish time — the evening before the report's window, so a nightly report
            SwedishTime);   // carries the same day's ads (ADR 0211). Reads Active JobAds in the watched org.nr and
                            // writes FollowedCompanyAdHit + JobSeeker.LastCompanyWatchScanAt, its own watermark
                            // (ADR 0087 D5). No scorer.

        manager.AddOrUpdate<ExpireJobAdsWorker>(
            RecurringJobIds.ExpireJobAds,
            job => job.RunAsync(CancellationToken.None),
            "45 3 * * *");  // 03:45 UTC — defense-in-depth ExpiresAt-cron (ADR 0032-amend 2026-05-23)

        // #2264 (ADR 0187) — the junior classification sweep, level-triggered like the company-watch sweep: no
        // handler enqueues anything, the stored fingerprints and rule version are the queue. Registered
        // unconditionally; the kill-switch is in the job.
        manager.AddOrUpdate<ClassifyJuniorJobAdsWorker>(
            RecurringJobIds.ClassifyJuniorJobAds,
            job => job.RunAsync(CancellationToken.None),
            juniorOptions.Value.Cron);

        // ADR 0175 (#1663) — the nightly Branschbevakning scan. Its own cron
        // (CompanyWatchCriterionScan:CadenceCron, default 22:55 Swedish time): after the follow scan at 22:25
        // and its 1 800-second lock wait, before the report's window at midnight (ADR 0211).
        manager.AddOrUpdate<CompanyWatchCriterionScanWorker>(
            RecurringJobIds.ScanCompanyWatchCriteria,
            job => job.RunAsync(CancellationToken.None),
            criterionScanOptions.Value.CadenceCron,
            SwedishTime);

        manager.AddOrUpdate<HardDeleteAccountsJob>(
            RecurringJobIds.HardDeleteAccounts,
            job => job.RunAsync(CancellationToken.None),
            Cron.Daily(4));

        manager.AddOrUpdate<PurgeStaleRawPayloadsJob>(
            RecurringJobIds.PurgeStaleRawPayloads,
            job => job.RunAsync(CancellationToken.None),
            "30 4 * * *");  // 04:30 UTC — 30-min padding efter hard-delete (TD-73 punkt 2)

        manager.AddOrUpdate<StrandedMatchReaperWorker>(
            RecurringJobIds.ReapStrandedMatches,
            job => job.RunAsync(CancellationToken.None),
            "45 4 * * *");  // 04:45 UTC — TD-114. Reapar UserJobAdMatch som fastnat i Queued
                            // (failad send) → terminal Failed. Efter rapportens nattfönster
                            // (stänger 02:00 svensk tid), i hard-delete-klustrets lugna
                            // svans (mellan purge 04:30 och backfill 05:00). DisableConcurrentExecution-skyddad.

        manager.AddOrUpdate<BackfillFieldEncryptionWorker>(
            RecurringJobIds.BackfillFieldEncryption,
            job => job.RunAsync(CancellationToken.None),
            "0 5 * * *");  // 05:00 UTC — 30-min padding efter purge (TD-13 C5, ADR 0049 Beslut 4)

        // #2138 (ADR 0208, Amendment 2026-12-23) — deletes the stored matches whose ad has ended. After the two jobs that
        // end ads (03:15, 03:45) and after the reaper (04:45), so a stranded row it failed goes the same night. Five past is between two matching ticks (:02 and :07). The slot keeps the jobs apart in
        // the normal case; what makes an overlap safe is the job's own rule for Queued rows.
        manager.AddOrUpdate<EndedAdMatchRetentionWorker>(
            RecurringJobIds.EndedAdMatchRetention,
            job => job.RunAsync(CancellationToken.None),
            "5 5 * * *");

        manager.AddOrUpdate<ParsedResumeRetentionWorker>(
            RecurringJobIds.ParsedResumeRetention,
            job => job.RunAsync(CancellationToken.None),
            "15 5 * * *");  // 05:15 UTC — TD-111 (ADR 0074 F4-8). Set-based ExecuteDelete-svep av
                            // mognade ParsedResume-staging-rader (Discarded/Promoted ≥30d, övergivna
                            // PendingReview ≥90d) för GDPR Art. 5(1)(e). Efter backfill (05:00); DEK-fritt (rör ingen interaktiv yta). DisableConcurrentExecution-skyddad.

        // #1665 (ADR 0211) — the periodic report, every minute from 00:00 to 01:59 Swedish time. The committed rows are
        // the queue and each run mails a few, so many recipients never mean many mails in one minute. The cron only
        // wakes the job: PeriodicReportSchedule decides whether the window is open and who is due.
        manager.AddOrUpdate<PeriodicReportWorker>(
            RecurringJobIds.PeriodicReport,
            job => job.RunAsync(CancellationToken.None),
            PeriodicReportWorker.Cron,
            SwedishTime);

        // The two digests the report replaced. Hangfire keeps a recurring job in its own storage, so an id that is only
        // no longer registered would go on firing against a class that is gone.
        manager.RemoveIfExists("digest-dispatch-daily");
        manager.RemoveIfExists("digest-dispatch-weekly");

        // ADR 0064 — publik landing-stats pre-compute. Hot-path per ADR 0045
        // Beslut 1 klass (a). Var 5:e min UTC: räcker för att landingens
        // "newToday"-räknare ska upplevas live utan att slå mer än trivialt
        // mot DB:n (två COUNT-queries på indexerade kolumner ~46k aktiva rader).
        // Krockar med stream-cron (*/10) 6×/timme — acceptabelt eftersom
        // stream-cron är HTTP-bunden mot JobTech, inte DB-bunden.
        manager.AddOrUpdate<RefreshLandingStatsWorker>(
            RecurringJobIds.RefreshLandingStats,
            job => job.RunAsync(CancellationToken.None),
            "*/5 * * * *");

        // #560 (ADR 0091) — full SCB company-register population/refresh. Config-driven cron
        // (ScbRegister:SyncCadenceCron; default weekly Sat 06:00 UTC, clear of SCB's nightly
        // maintenance and the 02–05 UTC contention window, #708 PR 2 / Klas-confirmed 2026-07-09).
        // DisableConcurrentExecution(4h)-guarded.
        // When ScbRegister:Enabled=false the job is
        // still registered but the orchestrator no-ops (no SCB call) so the schedule stays
        // drift-free with the RecurringJobIds allowlist.
        manager.AddOrUpdate<ScbCompanyRegisterSyncWorker>(
            RecurringJobIds.SyncScbCompanyRegister,
            job => job.RunAsync(CancellationToken.None),
            scbOptions.Value.SyncCadenceCron);

        // #1681 (ADR 0139) — materialisera kriterium → org.nr ur läsvägen. Config-driven cron
        // (CompanyWatchMaterialisation:CadenceCron; default varje timme, minut 40, så att 22:40-körningen
        // ligger före Branschbevakningens nattscan 22:55 svensk tid, ADR 0216).
        //
        // EGEN options-sektion, och det är själva poängen (security-auditor Major 3, 2026-09-06):
        // den närliggande designen — räkna om medlemskapet i slutet av en registersynk — knyter
        // jobbet till ScbRegister:Enabled, som defaultar FALSE. I defaultläget hade jobbet då aldrig
        // kört: enda uppdateringen vore användarens egen redigering, och ett avregistrerat bolag hade
        // räknats i hennes /oversikt obegränsat (DPIA R-D6, Art. 5(1)(d)) — precis den mitigering
        // jobbet finns för att ersätta. Därför läser det här anropet INGET ur ScbRegister:*.
        //
        // Registreras ovillkorligt: kill-switchen sitter i jobbet (Enabled, default true) och
        // degraderar ärligt, medan en registrering som försvinner ur schemat i stället skulle driva
        // isär mot RecurringJobIds-allowlisten (registrar-id-mängden == All är ett test).
        manager.AddOrUpdate<CompanyWatchCriterionMaterialisationWorker>(
            RecurringJobIds.MaterialiseCompanyWatchCriteria,
            job => job.RunAsync(CancellationToken.None),
            materialisationOptions.Value.CadenceCron);

        // #1681 clause (ii) — the reconciling sweep. Its own cron
        // (CompanyWatchMaterialisation:SweepCron, default minutely) and its own job id, because it
        // answers a DIFFERENT change-reason than the registration above: the register or the ads moved
        // (external) versus a predicate moved (continuous, the user). Same options section, because
        // the two cadences constrain one another — SweepBatchSize is derived from SweepCron's
        // interval.
        //
        // NO handler enqueues anything. The committed state IS the queue — criteria_fingerprint
        // beside materialised_at is already the same fact the read path gates on — so the sweep is
        // level-triggered and a missed tick is repaired by the next. An edge-triggered signal would
        // additionally have had to defeat UnitOfWorkBehavior committing AFTER the handler
        // (senior-cto-advisor, 2026-09-07).
        //
        // Registered unconditionally for the same reason as the line above: the kill-switch is in
        // the job.
        manager.AddOrUpdate<CompanyWatchCriterionMaterialisationWorker>(
            RecurringJobIds.SweepChangedCompanyWatchCriteria,
            job => job.SweepAsync(CancellationToken.None),
            materialisationOptions.Value.SweepCron);

        // #1682 — rebuild the occupation × SNI-division profile out of our own ads. Config-driven cron
        // (OccupationDivisionProfile:CadenceCron; default 03:35 UTC — after the 02:00 snapshot's
        // 3 600 s lock clears at 03:00, inside the ingest-consumer cluster with ten minutes' padding
        // either side). Its OWN options section and its own Enabled, for the reason the block above
        // gives: a cadence tied to another feature's flag runs exactly as often as that flag is true.
        // Clock-padded, not chained: job_ads has TWO writers (the stream job on */10 is the other), so
        // a watermark on the snapshot's audit row would fire as often as this cron while claiming to
        // track ingest (senior-cto-advisor D1, 2026-09-14). Registered unconditionally — the
        // kill-switch is in the job — so the registrar id-set stays equal to RecurringJobIds.All.
        manager.AddOrUpdate<OccupationDivisionProfileWorker>(
            RecurringJobIds.BuildOccupationDivisionProfile,
            job => job.RunAsync(CancellationToken.None),
            profileOptions.Value.CadenceCron);

        // #1979 — the operator notices for saved feedback. Minutely, like the criterion sweep: the
        // committed rows are the queue, and a missed tick is caught by the next. Registered
        // unconditionally; the job itself does nothing while no recipient can be reached.
        manager.AddOrUpdate<FeedbackNotificationDispatchWorker>(
            RecurringJobIds.DispatchFeedbackNotifications,
            job => job.RunAsync(CancellationToken.None),
            "* * * * *");

        // #1979 — the 90-day feedback retention, daily at 04:50 UTC, clear of the 04:00 hard delete and
        // the 04:30/04:45 purge and reaper slots.
        manager.AddOrUpdate<FeedbackRetentionWorker>(
            RecurringJobIds.FeedbackRetention,
            job => job.RunAsync(CancellationToken.None),
            "50 4 * * *");

        // #1981 PR 3 (ADR 0181) — our own send counts, daily at 04:40 UTC: outside the hour in which daylight saving
        // moves the Swedish date, so the run keeps exactly today and the seven dates before it, and clear of the 04:30,
        // 04:45 and 04:50 slots. A changed schedule changes the retention bound and goes back to security-auditor.
        manager.AddOrUpdate<EmailSendCountRetentionWorker>(
            RecurringJobIds.EmailSendCountRetention,
            job => job.RunAsync(CancellationToken.None),
            "40 4 * * *");

        // #1981 PR 4a (ADR 0185) — the DMARC report mailbox, hourly at :23. Reports
        // arrive once a day per reporter, so an hour is fresh enough; without a password a run only records that.
        manager.AddOrUpdate<DmarcReportIngestionWorker>(
            RecurringJobIds.DmarcReportIngestion,
            job => job.RunAsync(CancellationToken.None),
            "23 * * * *");

        // #1981 PR 4a (ADR 0185) — the twelve-month retention of the DMARC reports, daily at 04:20 UTC, clear of the 04:00
        // hard delete and the 04:30 purge. A changed schedule changes the retention bound and goes back to security-auditor.
        manager.AddOrUpdate<DmarcReportRetentionWorker>(
            RecurringJobIds.DmarcReportRetention,
            job => job.RunAsync(CancellationToken.None),
            "20 4 * * *");

        // WARM-START (CTO-bind 2026-07-13, A′ punkt 4): trigga landing-stats-refreshen EN gång vid
        // Worker-boot i stället för att vänta upp till 5 minuter på nästa cron-tick.
        //
        // Sedan golvet togs bort svarar landningssidan ärligt "vet inte" (inga tal) medan cachen är
        // kall — och en kall cache är precis vad en deploy, en Redis-omstart eller en Worker-start
        // ger. Rätt botemedel mot det glappet är att KRYMPA det, inte att fylla det med en påhittad
        // siffra. Idempotent (jobbet är en ren cache-write) och billigt (två indexerade COUNT), så en
        // extra körning per boot kostar ingenting.
        //
        // BEST-EFFORT, och det är en medveten asymmetri mot AddOrUpdate ovan: misslyckas en
        // REGISTRERING är Workern trasig och ska fail:a fast (inget jobb skulle ändå köra). Men
        // `Trigger` gör storage-I/O och tar ett distributed lock (15 s timeout) — ett kast här skulle
        // fälla hela hosten (ingest, retention, rapporten) för en KOSMETISK uppvärmning. Att
        // landningssidans siffra dyker upp fem minuter senare är aldrig värt en död Worker; cron
        // */5 fyller cachen ändå.
        try
        {
            manager.Trigger(RecurringJobIds.RefreshLandingStats);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogWarmStartFailed(logger, ex);
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(
        EventId = 6401,
        Level = LogLevel.Warning,
        Message = "Landing-stats warm-start kunde inte triggas vid Worker-boot. " +
                  "Cachen fylls av cron inom 5 min; landningssidan visar inga tal tills dess.")]
    private static partial void LogWarmStartFailed(ILogger logger, Exception ex);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
