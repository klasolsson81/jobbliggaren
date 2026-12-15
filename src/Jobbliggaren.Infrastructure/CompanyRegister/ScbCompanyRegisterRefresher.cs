using System.Diagnostics;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// The SCB company-register refresh ORCHESTRATOR (ADR 0091): implements
/// <see cref="IScbCompanyRegisterRefresher"/>, the Worker's use-case port. It streams rows from
/// <see cref="IScbCompanyRegisterSource"/>, passes every one through
/// <see cref="ScbLegalEntityFilter"/>, bulk-upserts what passes into <c>company_register</c> via
/// <see cref="ScbCompanyRegisterStore"/> in a child scope per batch, runs the gated deregister sweep,
/// and records a <c>CompanyRegisterSynced</c> audit row. Lives in Infrastructure (parity
/// <c>TaxonomySnapshotSeeder</c>) because it writes the Infrastructure-internal replica via the
/// concrete <c>AppDbContext</c>; an Application job would need a persistence-mechanics port ADR 0009
/// rejects.
/// </summary>
internal sealed partial class ScbCompanyRegisterRefresher(
    IScbCompanyRegisterSource source,
    IServiceScopeFactory scopeFactory,
    IDateTimeProvider clock,
    IOptions<ScbRegisterOptions> options,
    ILogger<ScbCompanyRegisterRefresher> logger) : IScbCompanyRegisterRefresher
{
    // Read audit rows up to 90 days back for the relative-floor baseline (covers a monthly cadence
    // plus slack).
    private const int FloorBaselineWindowDays = 90;

    public async Task<ScbCompanyRegisterRefreshResult> RefreshAsync(CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var startedAt = clock.UtcNow;

        if (!opts.Enabled)
        {
            LogDisabled(logger);
            return new ScbCompanyRegisterRefreshResult(
                RowsUpserted: 0, RowsDeregistered: 0, RowsExcludedPersonnummerShaped: 0,
                RowsExcludedInvalid: 0, RowsExcludedLegalForm: 0, RowsExcludedNaturalPersonIdentity: 0,
                TotalRowsFetched: 0, SweepApplied: false, SweepSkipReason: "disabled",
                StartedAt: startedAt, CompletedAt: clock.UtcNow);
        }

        var runId = Guid.NewGuid();
        LogStarted(logger);

        var outcome = new ScbSyncOutcome();
        var rowsUpserted = 0;
        var excluded = new FilterTally();
        var excludedByLegalForm = new Dictionary<string, FilterTally>(StringComparer.Ordinal);

        var batchesProcessed = 0;
        var lastHeartbeat = startedAt;
        var heartbeatInterval = TimeSpan.FromSeconds(60);

        await foreach (var batch in source
            .StreamLegalEntitiesAsync(outcome, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A progress line at most once a minute, counts only. Before the empty-batch continue,
            // so it fires through a run of batches the filter emptied.
            batchesProcessed++;
            var heartbeatNow = clock.UtcNow;
            if (heartbeatNow - lastHeartbeat >= heartbeatInterval)
            {
                LogHeartbeat(logger, batchesProcessed, rowsUpserted, outcome.TotalRowsFetched,
                    (heartbeatNow - startedAt).TotalMinutes);
                lastHeartbeat = heartbeatNow;
            }

            // The legal-entities-only ingest guard. Every row passes through it, whatever the source
            // has already done, and nothing is persisted any other way. It is applied per legal form
            // only so that each drop can be counted against the form the row stated.
            var entries = new List<ScbCompanyRegisterEntry>(batch.Count);
            foreach (var group in batch.GroupBy(record => record.LegalFormCode, StringComparer.Ordinal))
            {
                var filtered = ScbLegalEntityFilter.Apply([.. group]);
                entries.AddRange(filtered.Entries);
                excluded.Add(filtered);
                if (filtered.ExcludedTotal > 0)
                {
                    if (!excludedByLegalForm.TryGetValue(group.Key, out var tally))
                        excludedByLegalForm[group.Key] = tally = new FilterTally();
                    tally.Add(filtered);
                }
            }

            if (entries.Count == 0)
                continue;

            // A child DI scope per batch: a fresh AppDbContext and connection, so no pooled
            // connection is held across the throttled waits on SCB.
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ScbCompanyRegisterStore>();
            rowsUpserted += await store.UpsertBatchAsync(entries, startedAt, cancellationToken).ConfigureAwait(false);
        }

        var (sweepApplied, rowsDeregistered, skipReason) = await MaybeDeregisterAsync(
            outcome, rowsUpserted, excluded.Total, startedAt, opts, cancellationToken).ConfigureAwait(false);

        // One line per legal form: SCB's count, the rows received, and what the filter dropped.
        // National totals for a legal form, and nothing narrower.
        foreach (var form in outcome.LegalForms)
        {
            var dropped = excludedByLegalForm.GetValueOrDefault(form.Code) ?? FilterTally.None;
            LogLegalForm(logger, form.Code, form.Count, form.RowsFetched, dropped.PersonnummerShaped,
                dropped.Invalid, dropped.LegalForm, dropped.NaturalPersonIdentity);
        }

        if (outcome.TruncatedOrErrored)
        {
            LogIncomplete(logger, outcome.StoppedByStatusCode, outcome.FailedLegalFormCount,
                outcome.ReconciliationGaps, outcome.MisroutedRows, outcome.UnreadableRows);
        }

        var completedAt = clock.UtcNow;

        await using (var auditScope = scopeFactory.CreateAsyncScope())
        {
            var auditor = auditScope.ServiceProvider.GetRequiredService<ISystemEventAuditor>();
            await auditor.RecordAsync(new CompanyRegisterSynced(
                AggregateId: runId,
                OccurredAt: completedAt,
                RowsUpserted: rowsUpserted,
                RowsDeregistered: rowsDeregistered,
                RowsExcludedPersonnummerShaped: excluded.PersonnummerShaped,
                RowsExcludedInvalid: excluded.Invalid,
                RowsExcludedLegalForm: excluded.LegalForm,
                RowsExcludedNaturalPersonIdentity: excluded.NaturalPersonIdentity,
                TotalRowsFetched: outcome.TotalRowsFetched,
                SweepApplied: sweepApplied,
                SweepSkipReason: skipReason,
                FailedLegalFormCount: outcome.FailedLegalFormCount,
                RowsMisrouted: outcome.MisroutedRows,
                StartedAt: startedAt,
                CompletedAt: completedAt), cancellationToken).ConfigureAwait(false);
        }

        LogCompleted(logger, rowsUpserted, rowsDeregistered, excluded.PersonnummerShaped,
            excluded.Invalid, excluded.LegalForm, excluded.NaturalPersonIdentity, outcome.TotalRowsFetched,
            outcome.PagesFetched, sweepApplied, outcome.FailedLegalFormCount,
            (completedAt - startedAt).TotalMinutes);

        // Refresh the planner's statistics for the table this run just bulk-loaded (AGENTS.md §3.6).
        // The argument lives in ScbCompanyRegisterStore.AnalyzeAsync; what belongs here is why it
        // sits at THIS point in the run:
        //
        //   * NOT in UpsertBatchAsync: that is per batch, hundreds of ANALYZEs per run, each one
        //     measuring a table the run is still halfway through writing.
        //   * AFTER MaybeDeregisterAsync: the sweep rewrites `status` across the untouched majority,
        //     so statistics taken before it describe a distribution the run then discards.
        //   * AFTER the audit row: that row is the run's only durable trace, so it must never be
        //     conditional on a maintenance step. Losing it would also cost the next run its relative
        //     sweep-floor baseline.
        //   * AFTER LogCompleted, so a failing ANALYZE costs the run its statistics and not its
        //     narrated numbers.
        //
        // Deliberately NOT wrapped in a catch: the worker carries AutomaticRetry(Attempts = 0), so a
        // throw here lands the job Failed and visible without running the extract again, and "the
        // statistics were not refreshed" is precisely the defect this call exists to prevent.
        double analyzeDurationMs;
        await using (var analyzeScope = scopeFactory.CreateAsyncScope())
        {
            var analyzeStore = analyzeScope.ServiceProvider.GetRequiredService<ScbCompanyRegisterStore>();
            // Timed INSIDE the scope: {DurationMs} names the command's cost, so it must not also carry
            // scope construction and connection open.
            var analyzeStartedAt = Stopwatch.GetTimestamp();
            await analyzeStore.AnalyzeAsync(cancellationToken).ConfigureAwait(false);
            analyzeDurationMs = Stopwatch.GetElapsedTime(analyzeStartedAt).TotalMilliseconds;
        }

        LogAnalyzed(logger, analyzeDurationMs);

        return new ScbCompanyRegisterRefreshResult(
            RowsUpserted: rowsUpserted,
            RowsDeregistered: rowsDeregistered,
            RowsExcludedPersonnummerShaped: excluded.PersonnummerShaped,
            RowsExcludedInvalid: excluded.Invalid,
            RowsExcludedLegalForm: excluded.LegalForm,
            RowsExcludedNaturalPersonIdentity: excluded.NaturalPersonIdentity,
            TotalRowsFetched: outcome.TotalRowsFetched,
            SweepApplied: sweepApplied,
            SweepSkipReason: skipReason,
            StartedAt: startedAt,
            CompletedAt: completedAt);
    }

    /// <summary>
    /// Runs the deregister sweep only when <see cref="ScbSweepGate"/> allows it. A partial run, a run
    /// SCB stopped, a run whose rows the filter dropped and a run under either floor must never flip
    /// the untouched majority to Deregistered.
    /// </summary>
    private async Task<(bool Applied, int Rows, string? SkipReason)> MaybeDeregisterAsync(
        ScbSyncOutcome outcome, int rowsUpserted, int rowsExcludedByFilter, DateTimeOffset runStartedAt,
        ScbRegisterOptions opts, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScbCompanyRegisterStore>();

        // The prior-run baseline drives the relative floor only; skip the read when the latch
        // already forces a skip.
        var maxObservedUpserted = outcome.TruncatedOrErrored
            ? null
            : await store.GetMaxObservedRowsUpsertedAsync(FloorBaselineWindowDays, ct).ConfigureAwait(false);

        var (apply, skipReason) = ScbSweepGate.Decide(
            outcome, rowsUpserted, rowsExcludedByFilter, opts, maxObservedUpserted);
        if (!apply)
        {
            LogSweepSkipped(logger, skipReason!, rowsUpserted, rowsExcludedByFilter, outcome.TotalRowsFetched);
            return (false, 0, skipReason);
        }

        var rows = await store.DeregisterMissingAsync(runStartedAt, ct).ConfigureAwait(false);
        return (true, rows, null);
    }

    /// <summary>What the ingest filter dropped, by cause.</summary>
    private sealed class FilterTally
    {
        public static readonly FilterTally None = new();

        public int PersonnummerShaped { get; private set; }
        public int Invalid { get; private set; }
        public int LegalForm { get; private set; }
        public int NaturalPersonIdentity { get; private set; }
        public int Total => PersonnummerShaped + Invalid + LegalForm + NaturalPersonIdentity;

        public void Add(ScbFilterResult result)
        {
            PersonnummerShaped += result.ExcludedPersonnummerShaped;
            Invalid += result.ExcludedInvalid;
            LegalForm += result.ExcludedLegalForm;
            NaturalPersonIdentity += result.ExcludedNaturalPersonIdentity;
        }
    }

    // Every message carries counts, codes and verdicts only. Never an org.nr or a name.
    [LoggerMessage(EventId = 5710, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: started.")]
    private static partial void LogStarted(ILogger logger);

    [LoggerMessage(EventId = 5715, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: running. batches={Batches}, upserted={Upserted}, fetched={Fetched}, elapsedMin={ElapsedMin:F1}.")]
    private static partial void LogHeartbeat(ILogger logger, int batches, int upserted, int fetched, double elapsedMin);

    [LoggerMessage(EventId = 5711, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: ScbRegister:Enabled=false, nothing to do (no SCB call, no key read).")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(EventId = 5712, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: done. upserted={Upserted}, deregistered={Deregistered}, excludedPnr={ExcludedPnr}, excludedInvalid={ExcludedInvalid}, excludedLegalForm={ExcludedLegalForm}, excludedNaturalPersonIdentity={ExcludedNaturalPersonIdentity}, fetched={Fetched}, pages={Pages}, sweepApplied={SweepApplied}, failedLegalForms={FailedLegalForms}, durationMin={DurationMin:F1}.")]
    private static partial void LogCompleted(ILogger logger, int upserted, int deregistered,
        int excludedPnr, int excludedInvalid, int excludedLegalForm, int excludedNaturalPersonIdentity,
        int fetched, int pages, bool sweepApplied, int failedLegalForms, double durationMin);

    // Duration is measured with the monotonic Stopwatch counter, not the injected clock: the clock is
    // fixed in tests and would report zero.
    [LoggerMessage(EventId = 5718, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: planner statistics refreshed (ANALYZE company_register), {DurationMs:F0} ms.")]
    private static partial void LogAnalyzed(ILogger logger, double durationMs);

    [LoggerMessage(EventId = 5713, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterRefresher: deregister sweep SKIPPED ({Reason}). upserted={Upserted}, excludedByFilter={ExcludedByFilter}, fetched={Fetched}. Nothing was deregistered.")]
    private static partial void LogSweepSkipped(
        ILogger logger, string reason, int upserted, int excludedByFilter, int fetched);

    [LoggerMessage(EventId = 5714, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterRefresher: the extract is incomplete. stoppedByStatus={StoppedByStatus}, failedLegalForms={FailedLegalForms}, reconciliationGaps={ReconciliationGaps}, misroutedRows={MisroutedRows}, unreadableRows={UnreadableRows}.")]
    private static partial void LogIncomplete(ILogger logger, int? stoppedByStatus, int failedLegalForms,
        int reconciliationGaps, int misroutedRows, int unreadableRows);

    [LoggerMessage(EventId = 5719, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterRefresher: legal form {LegalForm}: counted={Counted}, fetched={Fetched}, excludedPnr={ExcludedPnr}, excludedInvalid={ExcludedInvalid}, excludedLegalForm={ExcludedLegalForm}, excludedNaturalPersonIdentity={ExcludedNaturalPersonIdentity}.")]
    private static partial void LogLegalForm(ILogger logger, string legalForm, int counted, int fetched,
        int excludedPnr, int excludedInvalid, int excludedLegalForm, int excludedNaturalPersonIdentity);
}
