using System.Diagnostics;
using System.Runtime.CompilerServices;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Worker.IntegrationTests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Worker.IntegrationTests.CompanyRegister;

/// <summary>
/// Testcontainers tests for the orchestrator's real write path against Postgres (ADR 0091). The
/// orchestrator resolves the CONCRETE <see cref="ScbCompanyRegisterStore"/> from child scopes (no
/// port), so its wiring (filter, upsert, gated sweep, audit row, the timestamp coupling and the
/// relative floor read from prior audit rows) is only reachable through a real database. A fake
/// source feeds controlled batches and records on the outcome what <c>ScbCompanyRegisterClient</c>
/// records for the same run; an injected fixed clock makes the timestamps deterministic.
/// </summary>
[Collection("Worker")]
[Trait("Category", "SmokeTest")]
public class ScbCompanyRegisterRefresherIntegrationTests(WorkerTestFixture fixture)
{
    private readonly WorkerTestFixture _fixture = fixture;

    private static readonly DateTimeOffset T0 = new(2026, 7, 4, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddDays(7);

    [Fact]
    public async Task RefreshAsync_KeepsOwnFreshRows_ThenRelativeFloorSkipsSweep()
    {
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var run2Time = await db.Database.SqlQueryRaw<DateTimeOffset>(
            "SELECT now() AS \"Value\"").SingleAsync(ct);
        var run1Time = run2Time.AddDays(-7);

        // --- Run 1: clean, 5 rows persisted ≥ absolute floor, no prior baseline → sweep APPLIES ---
        string[] legal = ["5560000071", "5560000072", "5560000073", "5560000074", "5560000078"];
        var run1 = await BuildRefresher(
            new FakeSource([.. legal.Select(o => Legal(o))]), run1Time).RefreshAsync(ct);

        run1.RowsUpserted.ShouldBe(5);
        run1.SweepApplied.ShouldBeTrue();
        var afterRun1 = await ReadAllAsync(ct);
        afterRun1.Select(e => e.OrganizationNumber).ShouldBe(legal);
        // Timestamp coupling: the sweep uses runStartedAt == the just-stamped synced_at, so this run's
        // own fresh rows (synced_at == runStartedAt, not < it) are never swept.
        afterRun1.ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active);

        // --- Run 2: 1 row persisted < 0.80 × 5 → relative floor SKIPS the sweep ---
        var run2 = await BuildRefresher(
            new FakeSource([Legal("5560000078")]), run2Time).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeFalse();
        // Proves GetMaxObservedRowsUpsertedAsync read run 1's RowsUpserted=5 from audit_log
        // (the auditor-serialization ↔ store-read contract end-to-end).
        run2.SweepSkipReason.ShouldBe("below-relative-floor");
        (await ReadAllAsync(ct)).ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active); // no false deregistration
    }

    [Fact]
    public async Task RefreshAsync_DropsEveryRowTheFilterRefuses_CountsEachCause_AndSkipsTheSweep()
    {
        // The rows a batch can carry that are not legal entities.
        // None may reach the table, each is counted under its own cause in the result and in the audit
        // row, and a run that dropped more rows than ScbSweepGate allows deregisters nothing, even
        // though what it persisted clears both floors.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000081"), Legal("5560000082")]), T0).RefreshAsync(ct);

        var pnrShaped = Enumerable.Repeat(PnrShaped(), ScbSweepGate.MaxFilterExclusions + 1).ToArray();
        var run2 = await BuildRefresher(
            new FakeSource(
            [
                Legal("5560000083"), Legal("5560000084"),
                .. pnrShaped, TwelveDigit(), NaturalPersonIdentity(),
            ]), T1).RefreshAsync(ct);

        run2.RowsUpserted.ShouldBe(2);
        run2.RowsExcludedPersonnummerShaped.ShouldBe(pnrShaped.Length);
        run2.RowsExcludedInvalid.ShouldBe(1);
        run2.RowsExcludedNaturalPersonIdentity.ShouldBe(1);

        run2.SweepApplied.ShouldBeFalse();
        run2.SweepSkipReason.ShouldBe("filter-exclusions-above-threshold");
        run2.RowsDeregistered.ShouldBe(0);

        var rows = await ReadAllAsync(ct);
        rows.Select(e => e.OrganizationNumber)
            .ShouldBe(["5560000081", "5560000082", "5560000083", "5560000084"]); // nothing else persisted
        rows.ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active);

        (await ReadLastAuditIntAsync("RowsExcludedPersonnummerShaped", ct)).ShouldBe(pnrShaped.Length);
        (await ReadLastAuditIntAsync("RowsExcludedInvalid", ct)).ShouldBe(1);
        (await ReadLastAuditIntAsync("RowsExcludedNaturalPersonIdentity", ct)).ShouldBe(1);
        (await ReadLastAuditTextAsync("SweepSkipReason", ct)).ShouldBe("filter-exclusions-above-threshold");
    }

    public static TheoryData<string, string, string> RowsTheFilterDrops => new()
    {
        { "a personnummer-shaped org.nr", "9001011234", "169001011234" },
        { "a natural person's identity", "5560000092", "195560000092" },
        { "an org.nr that is not ten digits", "165560000078", "16165560000078" },
    };

    [Theory]
    [MemberData(nameof(RowsTheFilterDrops))]
    public async Task RefreshAsync_SkipsTheSweep_WhenTheFilterDropsARow_WhateverTheCause(
        string what, string orgNr, string peOrgNr)
    {
        // The dropped row is what ScbLegalEntityRowMapper makes of a row SCB sends on a page of the
        // walked form. Run 2 persists as many rows as run 1, so it clears both floors and only the
        // filter's count can hold the sweep back.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000085"), Legal("5560000086")]), T0).RefreshAsync(ct);

        var dropped = Enumerable
            .Repeat(
                ScbLegalEntityRowMapper.Map(
                    new ScbAfrLegalEntityRow(peOrgNr, orgNr, "Acme AB", "0180", "1", WalkedLegalForm, 1, 1, 1, []),
                    new Dictionary<string, string> { ["0180"] = "Stockholm" }),
                ScbSweepGate.MaxFilterExclusions + 1)
            .ToArray();
        var run2 = await BuildRefresher(
            new FakeSource([Legal("5560000085"), Legal("5560000087"), .. dropped]), T1).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeFalse(what);
        run2.SweepSkipReason.ShouldBe("filter-exclusions-above-threshold");
        run2.RowsDeregistered.ShouldBe(0);
        (await ReadAllAsync(ct)).Single(e => e.OrganizationNumber == "5560000086")
            .Status.ShouldBe(CompanyRegisterStatus.Active); // absent from run 2, and not deregistered
    }

    [Fact]
    public async Task RefreshAsync_SweepsWhatARunNoLongerHolds_WhenTheRunIsCleanAndClearsTheFloors()
    {
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000201"), Legal("5560000202")]), T0).RefreshAsync(ct);

        // Run 2 holds one of run 1's rows and one new. The other of run 1's is gone from SCB.
        var run2 = await BuildRefresher(
            new FakeSource([Legal("5560000201"), Legal("5560000203")]), T1).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeTrue();
        run2.SweepSkipReason.ShouldBeNull();
        run2.RowsDeregistered.ShouldBe(1);
        var rows = await ReadAllAsync(ct);
        rows.Single(r => r.OrganizationNumber == "5560000201").Status.ShouldBe(CompanyRegisterStatus.Active);
        rows.Single(r => r.OrganizationNumber == "5560000202").Status.ShouldBe(CompanyRegisterStatus.Deregistered);
        rows.Single(r => r.OrganizationNumber == "5560000203").Status.ShouldBe(CompanyRegisterStatus.Active);
    }

    [Fact]
    public async Task RefreshAsync_SkipsSweep_AndNamesTheGap_WhenALegalFormReturnsFewerRowsThanScbCounted()
    {
        // The source records SCB's count for a legal form and the rows the walk received. When they
        // differ the walk did not see the whole form, and a row it did not see must not be read as
        // gone from the register.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000301"), Legal("5560000302")]), T0).RefreshAsync(ct);

        var logger = new CapturingLogger<ScbCompanyRegisterRefresher>();
        var run2 = await BuildRefresher(
            new FakeSource([Legal("5560000301")], countedAbove: 1), T1, logger).RefreshAsync(ct);

        run2.RowsUpserted.ShouldBe(1);
        run2.SweepApplied.ShouldBeFalse();
        run2.SweepSkipReason.ShouldBe("truncated-or-errored");
        (await ReadAllAsync(ct)).ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active);
        logger.Entries.ShouldContain(e => e.EventId.Id == 5714 && e.Message.Contains("reconciliationGaps=1"));
    }

    [Fact]
    public async Task RefreshAsync_ThreadsFailedLegalFormCountToAudit_AndSkipsSweep()
    {
        // Two legal forms whose walk SCB cut short: the count reaches the durable audit row, so the row
        // alone says why the sweep did not run, and the completion line carries it too.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000401")]), T0).RefreshAsync(ct);

        var logger = new CapturingLogger<ScbCompanyRegisterRefresher>();
        var run2 = await BuildRefresher(
            new FakeSource([], failedLegalForms: 2), T1, logger).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeFalse();
        run2.SweepSkipReason.ShouldBe("truncated-or-errored");
        (await ReadAllAsync(ct)).ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active);
        (await ReadLastAuditIntAsync("FailedLegalFormCount", ct)).ShouldBe(2);
        logger.Entries.ShouldContain(e => e.EventId.Id == 5712 && e.Message.Contains("failedLegalForms=2"));
    }

    [Fact]
    public async Task RefreshAsync_ThreadsTheMisroutedRowCountToAudit_AndSkipsSweep()
    {
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000411")]), T0).RefreshAsync(ct);

        var run2 = await BuildRefresher(
            new FakeSource([Legal("5560000412")], misroutedRows: 3), T1).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeFalse();
        run2.SweepSkipReason.ShouldBe("truncated-or-errored");
        (await ReadLastAuditIntAsync("RowsMisrouted", ct)).ShouldBe(3);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(429)]
    public async Task RefreshAsync_RecordsTheStatusThatStoppedTheRun_AsItsOwnSkipReason(int statusCode)
    {
        // A key SCB no longer accepts stops every run from then on. The audit row must say so in a
        // value of its own, or a lapsed key reads like any other incomplete run.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        await BuildRefresher(new FakeSource([Legal("5560000451")]), T0).RefreshAsync(ct);

        var run2 = await BuildRefresher(
            new FakeSource([], stoppedByStatus: statusCode), T1).RefreshAsync(ct);

        run2.SweepApplied.ShouldBeFalse();
        run2.SweepSkipReason.ShouldBe($"source-stopped-{statusCode}");
        (await ReadAllAsync(ct)).ShouldAllBe(e => e.Status == CompanyRegisterStatus.Active);
        (await ReadLastAuditTextAsync("SweepSkipReason", ct)).ShouldBe($"source-stopped-{statusCode}");
    }

    [Fact]
    public async Task RefreshAsync_NarratesEachLegalForm_WithItsCountItsRowsAndItsDrops()
    {
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        var logger = new CapturingLogger<ScbCompanyRegisterRefresher>();
        await BuildRefresher(
            new FakeSource([Legal("5560000471"), Legal("5560000472"), PnrShaped()], countedOnly: [("10", 400_000)]),
            T0, logger).RefreshAsync(ct);

        var lines = logger.Entries.Where(e => e.EventId.Id == 5719).Select(e => e.Message).ToList();
        lines.Count.ShouldBe(2);
        // The walked form: three rows received, one dropped as personnummer-shaped.
        lines.ShouldContain(line => line.Contains("legal form 49:") && line.Contains("counted=3")
            && line.Contains("fetched=3") && line.Contains("excludedPnr=1"));
        // A form that is only counted, never walked.
        lines.ShouldContain(line => line.Contains("legal form 10:") && line.Contains("counted=400000")
            && line.Contains("fetched=0"));
    }

    [Fact]
    public async Task RefreshAsync_AnalyzesTheRegister_SoThePlannerIsNotBlindAfterTheBulkLoad()
    {
        // #560 / ADR 0119 — the ANALYZE-after-bulk-load guard (CLAUDE.md §3.6). The register was
        // populated to 1 066 938 rows with ZERO rows in pg_stats, and the planner then walked the wrong
        // index at 1 681-6 268 ms. Autovacuum cannot be the guarantee: its trigger is change-driven and
        // those counters are discarded on an unclean shutdown, leaving a write-once/read-only table with
        // nothing left to re-arm it. So the sync must ANALYZE explicitly, and this pins that it does.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        var before = await ReadAnalyzeStatsAsync(ct);

        // TWO batches, so "once per completed run" is a claim the counter can actually test: a per-batch
        // ANALYZE — the anti-pattern RB-3.1 rejects by name — would land AnalyzeCount at +2.
        var run = await BuildRefresher(
            new FakeSource([Legal("5560000501")], extraBatches: [[Legal("5560000502")]]), T0)
            .RefreshAsync(ct);

        run.RowsUpserted.ShouldBe(2);

        var after = await ReadAnalyzeStatsAsync(ct);
        after.LastAnalyzeEpoch.ShouldBeGreaterThan(before.LastAnalyzeEpoch,
            "en lyckad SCB-synk måste uppdatera planerarstatistiken för company_register");
        after.AnalyzeCount.ShouldBe(before.AnalyzeCount + 1,
            "exakt EN ANALYZE per körning — aldrig en per batch (RB-3.1)");
        after.VacuumCount.ShouldBe(before.VacuumCount,
            "vanlig ANALYZE, aldrig VACUUM ANALYZE — vakuum är autovacuums ärende (RB-3.1)");

        // The claim is NOT "an ANALYZE happened" — that is what the counters above say, and a
        // column-scoped ANALYZE would satisfy them while leaving the search columns blind, which is
        // verbatim the #560 defect. This is the claim: the columns the register search plans against
        // carry statistics. ANALYZE on a corpus this small still produces a row per column (measured,
        // postgres:18 2026-07-25), and ResetAsync cleared pg_statistic so nothing here is inherited.
        var analysed = await ReadAnalysedColumnsAsync(ct);
        analysed.ShouldContain("company_name");        // #560 — the name-prefix search
        analysed.ShouldContain("organization_number"); // the org.nr lookup
        analysed.ShouldContain("status");              // the sweep + browse predicate
        analysed.ShouldContain("sate_kommun_code");    // the kommun axis
        analysed.ShouldContain("sni_codes");           // the SNI axis
    }

    [Fact]
    public async Task RefreshAsync_NarratesTheAnalyzeStep_AfterTheRunSummary()
    {
        // Two claims, both about the run log. (1) Without EventId 5718 the ANALYZE is invisible in a run
        // that is otherwise fully narrated, so an operator diagnosing a slow register search cannot tell
        // whether the last sync refreshed the planner's statistics. (2) The summary (5712) is emitted
        // BEFORE the ANALYZE, so a failing ANALYZE costs the run its statistics and not its numbers —
        // the operator deciding whether to run the extract again keeps the figures either way. That is the whole guarantee, not a proxy for it: it is an ordering property of the happy
        // path, which is exactly what this assertion measures (senior-cto-advisor 2026-07-25).
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        var logger = new CapturingLogger<ScbCompanyRegisterRefresher>();
        await BuildRefresher(new FakeSource([Legal("5560000511")]), T0, logger)
            .RefreshAsync(ct);

        var ids = logger.Entries.Select(e => e.EventId.Id).ToList();
        // Both presence checks are load-bearing: IndexOf returns -1 for a missing id, and -1 < n would
        // pass vacuously on a suite where either line had been deleted.
        ids.ShouldContain(5712);
        ids.ShouldContain(5718);
        ids.IndexOf(5712).ShouldBeLessThan(ids.IndexOf(5718),
            "körningens sammanfattning måste loggas FÖRE ANALYZE-steget: flyttas den under anropet "
            + "förlorar en misslyckad ANALYZE hela sifferraden ur körningsloggen");
    }

    [Fact]
    public async Task RefreshAsync_AnalyzesAfterTheSweep_SoStatisticsDescribeTheStatusTheRunLeftBehind()
    {
        // The ORDERING half, and it is not decoration: the sweep rewrites `status` across the untouched
        // majority, so statistics collected before it describe a distribution the run then discards.
        // pg_stats is the oracle that can tell the two orderings apart — after a run that left no row
        // Active, the planner's most-common-value list for `status` must say Deregistered. It says
        // Active both if the ANALYZE ran too early AND if it never ran at all (run 1's statistics
        // survive), so this claim catches the ordering defect and the removal defect independently.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        // Run 1 (T0): 50 Active rows. No prior baseline → sweep applies; the run's own fresh rows
        // survive (synced_at == runStartedAt, not < it). Its ANALYZE leaves pg_stats saying "Active".
        var seeded = Enumerable.Range(1, 50).Select(i => Legal($"55600006{i:D2}")).ToList();
        await BuildRefresher(new FakeSource(seeded), T0).RefreshAsync(ct);
        (await ReadStatusMostCommonValsAsync(ct)).ShouldContain("Active"); // the pre-state is real

        // Run 2 (T1): persists 50 OTHER rows, each one SCB reports as no longer active (status 9), and
        // re-touches none of run 1's. The sweep applies and flips all 50.
        var replaced = Enumerable.Range(1, 50).Select(i => Legal($"55600007{i:D2}", rawStatus: "9")).ToList();
        var run2 = await BuildRefresher(new FakeSource(replaced), T1).RefreshAsync(ct);
        run2.SweepApplied.ShouldBeTrue();
        run2.RowsDeregistered.ShouldBe(50);

        // These two assertions are load-bearing AS A PAIR and must not be reordered or split: line 1
        // demands "Deregistered" present, line 2 demands "Active" absent, and no single static
        // statistics snapshot can satisfy both — so the pair PROVES a refresh happened between run 1
        // and here, whatever any neighbour left behind. (An empty MCV yields zero rows from unnest and
        // fails the first assertion, so the small-sample hazard cannot produce a false pass either.)
        var mcv = await ReadStatusMostCommonValsAsync(ct);
        mcv.ShouldContain("Deregistered",
            "statistiken måste beskriva tabellen EFTER sweepen, inte före");
        mcv.ShouldNotContain("Active"); // no row is Active any more — stale statistics would still say so
    }

    [Fact]
    public async Task RefreshAsync_DoesNotAnalyze_WhenTheSyncIsDisabled()
    {
        // The counterweight against over-firing (parity the browse-all claim in the plan guard): the
        // disabled path loads nothing, so it has no table to ANALYZE. This is what goes red the day the
        // call is hoisted above the Enabled check.
        var ct = TestContext.Current.CancellationToken;
        await ResetAsync(ct);

        var before = await ReadAnalyzeStatsAsync(ct);

        var run = await BuildRefresher(
            new FakeSource([Legal("5560000601")]), T0, enabled: false).RefreshAsync(ct);

        run.SweepSkipReason.ShouldBe("disabled");

        // A single read suffices — last_analyze and analyze_count are written synchronously, so an
        // ANALYZE that had happened would already be visible here (see ReadAnalyzeStatsAsync).
        var after = await ReadAnalyzeStatsAsync(ct);
        after.LastAnalyzeEpoch.ShouldBe(before.LastAnalyzeEpoch,
            "en avstängd körning laddar ingenting och ska inte röra statistiken");
        after.AnalyzeCount.ShouldBe(before.AnalyzeCount);
    }

    private ScbCompanyRegisterRefresher BuildRefresher(
        IScbCompanyRegisterSource source, DateTimeOffset now,
        ILogger<ScbCompanyRegisterRefresher>? logger = null, bool enabled = true) =>
        new(source,
            _fixture.Services.GetRequiredService<IServiceScopeFactory>(),
            new FixedClock(now),
            Options.Create(new ScbRegisterOptions { Enabled = enabled, FloorAbsolute = 1, FloorRelativeRatio = 0.80 }),
            logger ?? NullLogger<ScbCompanyRegisterRefresher>.Instance);

    private const string WalkedLegalForm = "49";

    private static ScbCompanyRecord Legal(string orgNr, string sni = "29100", string rawStatus = "1") =>
        new(orgNr, "Acme AB", "0180", "Stockholm", [sni], false, rawStatus, WalkedLegalForm, false);

    // 3rd digit '0' < '2' → personnummer-shaped → must be excluded end-to-end, never reaching the DB.
    private static ScbCompanyRecord PnrShaped() =>
        new("9001011234", "Anna Andersson", "0180", "Stockholm", [], false, "1", WalkedLegalForm, false);

    // SCB's 12-digit peOrgNr form of a legal entity ("16" + org.nr): not a 10-digit org.nr, so
    // OrganizationNumber.Create refuses it and the filter counts it invalid.
    private static ScbCompanyRecord TwelveDigit() =>
        new("165560000078", "Acme AB", "0180", "Stockholm", [], false, "1", WalkedLegalForm, false);

    // A row whose org.nr and legal form pass, and whose peOrgNr does not have a legal entity's form.
    private static ScbCompanyRecord NaturalPersonIdentity() =>
        new("5560000092", "Acme AB", "0180", "Stockholm", [], false, "1", WalkedLegalForm, true);

    private async Task ResetAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("TRUNCATE company_register;", ct);
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM audit_log WHERE event_type = 'System.CompanyRegisterSynced';", ct);
        // TRUNCATE does NOT clear pg_statistic, and neither does a following ANALYZE on the now-empty
        // table (do_analyze_rel skips update_attstats on an empty sample) — measured, postgres:18
        // 2026-07-25. Two neighbours in [Collection("Worker")] seed all-Active corpora into THIS
        // container and ANALYZE them (CompanyRegisterSearchQueryPlanTests, CompanyWatchBrowseQueryPlanTests),
        // so without this delete their leftovers satisfy both the column-coverage claim and test 2's
        // pre-state row. Safe for them: each does its own TRUNCATE → seed → ANALYZE.
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM pg_statistic WHERE starelid = 'public.company_register'::regclass;", ct);
    }

    private async Task<List<ScbCompanyRegisterEntry>> ReadAllAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<ScbCompanyRegisterEntry>().AsNoTracking()
            .OrderBy(e => e.OrganizationNumber).ToListAsync(ct);
    }

    // One integer field of the most recent CompanyRegisterSynced audit row: proves the value survived
    // auditor serialization into audit_log.
    private async Task<int?> ReadLastAuditIntAsync(string field, CancellationToken ct) =>
        await ReadLastAuditTextAsync(field, ct) is { } text
            ? int.Parse(text, System.Globalization.CultureInfo.InvariantCulture)
            : null;

    private async Task<string?> ReadLastAuditTextAsync(string field, CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var values = await db.Database.SqlQuery<string?>(
            $"""
            SELECT payload->>{field} AS "Value"
            FROM audit_log
            WHERE event_type = 'System.CompanyRegisterSynced'
            ORDER BY occurred_at DESC
            LIMIT 1
            """).ToListAsync(ct);
        return values.Count == 0 ? null : values[0];
    }

    /// <summary>
    /// The maintenance counters for <c>company_register</c>: <c>last_analyze</c> as seconds since the
    /// epoch (0 when never analysed), plus the ANALYZE and VACUUM tallies.
    ///
    /// <para>
    /// <b>There is nothing to poll for.</b> An earlier version of this helper slept up to 20 s on the
    /// theory that these are deferred cumulative counters flushed at most once a second. They are not:
    /// <c>pgstat_report_analyze()</c> takes the shared-memory entry lock and writes
    /// <c>last_analyze_time</c> and <c>analyze_count</c> DIRECTLY when the command completes (PG15+
    /// shared-memory stats), unlike the pending counters in the same view (<c>numscans</c>,
    /// <c>n_tup_*</c>). Measured on postgres:18 2026-07-25: ANALYZE followed by an immediate read shows
    /// <c>analyze_count = 1</c>. The poll cost ~60 s of the class's ~70 s and guarded nothing.
    /// </para>
    ///
    /// <para>
    /// <c>pg_stat_clear_snapshot()</c> stays, for a DIFFERENT mechanism: <c>stats_fetch_consistency</c>
    /// defaults to <c>cache</c> (PG15+), so a transaction holds the snapshot it first read. Each read
    /// here is its own transaction, which already suffices — the call is insurance for the day these
    /// reads get wrapped in one, not the thing that makes them correct today.
    /// </para>
    ///
    /// <para>
    /// Reads the MANUAL columns, never <c>last_autoanalyze</c>/<c>autoanalyze_count</c>. That separation
    /// is what makes autovacuum unable to forge a pass here, and it is load-bearing — do not "simplify"
    /// this into <c>GREATEST(last_analyze, last_autoanalyze)</c>. Epoch double rather than
    /// <c>timestamptz</c> keeps Npgsql's infinity/nullable scalar mapping out of an assertion that only
    /// needs "later than".
    /// </para>
    /// </summary>
    private async Task<(double LastAnalyzeEpoch, long AnalyzeCount, long VacuumCount)>
        ReadAnalyzeStatsAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_stat_clear_snapshot();", ct);
        var rows = await db.Database.SqlQueryRaw<AnalyzeStatsRow>(
            """
            -- Aliases are snake_case: the DbContext's naming convention applies to query types too, so
            -- EF looks for last_analyze_epoch / analyze_count / vacuum_count, not the PascalCase
            -- property names.
            SELECT COALESCE(EXTRACT(EPOCH FROM last_analyze), 0)::double precision AS last_analyze_epoch,
                   COALESCE(analyze_count, 0) AS analyze_count,
                   COALESCE(vacuum_count, 0) AS vacuum_count
            FROM pg_stat_user_tables
            WHERE schemaname = 'public' AND relname = 'company_register'
            """).ToListAsync(ct);
        return rows.Count == 0 ? (0, 0, 0) : (rows[0].LastAnalyzeEpoch, rows[0].AnalyzeCount, rows[0].VacuumCount);
    }

    private sealed record AnalyzeStatsRow(double LastAnalyzeEpoch, long AnalyzeCount, long VacuumCount);

    /// <summary>
    /// The columns of <c>company_register</c> that currently carry planner statistics.
    ///
    /// <para>
    /// This is the oracle that separates "an ANALYZE happened" from "the search columns have
    /// statistics", and only the second one is the claim. A column-scoped
    /// <c>ANALYZE company_register (status)</c> bumps <c>last_analyze</c> AND <c>analyze_count</c>
    /// (measured, postgres:18 2026-07-25) while leaving <c>company_name</c> and
    /// <c>organization_number</c> with no statistics at all — which is verbatim the #560 defect.
    /// </para>
    /// </summary>
    private async Task<IReadOnlyList<string>> ReadAnalysedColumnsAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Database.SqlQueryRaw<string>(
            """
            SELECT attname AS "Value"
            FROM pg_stats
            WHERE schemaname = 'public' AND tablename = 'company_register'
            """).ToListAsync(ct);
    }

    // The planner's most-common-value list for `status` — pg_stats, i.e. the statistics the planner
    // actually reads, not the activity counters. Empty when the column has no statistics yet.
    private async Task<IReadOnlyList<string>> ReadStatusMostCommonValsAsync(CancellationToken ct)
    {
        using var scope = _fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.Database.SqlQueryRaw<string>(
            """
            SELECT unnest(most_common_vals::text::text[]) AS "Value"
            FROM pg_stats
            WHERE schemaname = 'public' AND tablename = 'company_register' AND attname = 'status'
            """).ToListAsync(ct);
        return rows;
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow { get; } = now;
    }

    // Captures emitted log entries so a test can assert a specific LoggerMessage (by EventId) fired.
    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, EventId EventId, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId, formatter(state, exception)));
    }

    /// <summary>
    /// Yields the given batches and records on the outcome what <c>ScbCompanyRegisterClient</c> records
    /// for the same run: SCB's count for the walked legal form, each page as received, and the
    /// reconciliation at the end of the form. The optional arguments are the states that client
    /// produces when SCB does not deliver the whole register.
    /// </summary>
    /// <param name="batch">The first page.</param>
    /// <param name="countedAbove">How many more rows SCB counted for the form than the walk
    /// received.</param>
    /// <param name="failedLegalForms">Legal forms whose walk SCB cut short.</param>
    /// <param name="stoppedByStatus">The status (401, 403 or 429) that ended the run.</param>
    /// <param name="countedOnly">Legal forms the run counted and did not walk, as the client does for
    /// the excluded ones.</param>
    /// <param name="extraBatches">Further pages of the same form.</param>
    /// <param name="misroutedRows">Rows the client dropped because they stated another legal form
    /// than the page's.</param>
    private sealed class FakeSource(
        IReadOnlyList<ScbCompanyRecord> batch,
        int countedAbove = 0,
        int failedLegalForms = 0,
        int? stoppedByStatus = null,
        IReadOnlyList<(string Code, int Count)>? countedOnly = null,
        IReadOnlyList<IReadOnlyList<ScbCompanyRecord>>? extraBatches = null,
        int misroutedRows = 0) : IScbCompanyRegisterSource
    {
        public async IAsyncEnumerable<IReadOnlyList<ScbCompanyRecord>> StreamLegalEntitiesAsync(
            ScbSyncOutcome outcome, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            IReadOnlyList<IReadOnlyList<ScbCompanyRecord>> pages = [batch, .. extraBatches ?? []];

            foreach (var (code, count) in countedOnly ?? [])
                outcome.RecordLegalFormCounted(code, count);
            outcome.RecordLegalFormCounted(WalkedLegalForm, pages.Sum(page => page.Count) + countedAbove);

            if (stoppedByStatus is { } statusCode)
            {
                outcome.RecordStoppedByStatus(statusCode);
                yield break;
            }

            for (var i = 0; i < failedLegalForms; i++)
                outcome.RecordLegalFormFailed();
            for (var i = 0; i < misroutedRows; i++)
                outcome.RecordMisroutedRow();

            await Task.CompletedTask.ConfigureAwait(false);
            foreach (var page in pages)
            {
                outcome.RecordPageFetched(WalkedLegalForm, page.Count);
                yield return page;
            }

            outcome.RecordLegalFormTraversed(WalkedLegalForm);
        }
    }
}
