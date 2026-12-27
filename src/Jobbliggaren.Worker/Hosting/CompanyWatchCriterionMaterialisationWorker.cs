using Hangfire;
using Jobbliggaren.Application.CompanyRegister.Abstractions;

namespace Jobbliggaren.Worker.Hosting;

/// <summary>
/// #1681 (ADR 0139) — Worker wrapper for the criterion-membership materialisation
/// (<see cref="ICompanyWatchCriterionMaterialiser"/>), applying Hangfire's filter attributes without
/// leaking Hangfire into the Application/Infrastructure layers (Clean Arch — ADR 0023 delbeslut 2;
/// parity <see cref="ScbCompanyRegisterSyncWorker"/> and <see cref="CompanyWatchScanWorker"/>).
///
/// <para>
/// <b>Both methods share ONE distributed-lock resource, and that is a CORRECTNESS requirement, not
/// hygiene</b> (senior-cto-advisor, 2026-09-07). <c>DisableConcurrentExecution</c>'s <c>(int)</c>
/// constructor keys the lock <c>&lt;Type&gt;.&lt;Method&gt;</c>, so two different methods get two
/// different locks and do not exclude each other at all. Its second constructor takes an explicit
/// resource string, under which both methods resolve to one key — measured against Hangfire.Core
/// 1.8.24 by reflection, 2026-09-07.
/// </para>
///
/// <para>
/// <b>The hazard the shared key closes, precisely.</b> Two overlapping resolutions of ONE criterion —
/// the old predicate P1 giving members M1, the new P2 giving M2 — each run
/// <c>DELETE ... WHERE criterion_id = @c</c> under READ COMMITTED, so neither removes rows the other
/// has inserted but not yet committed; where the criterion had no members to begin with (a fresh
/// create, or a previous <c>TooBroad</c>) the DELETEs lock nothing at all. Both INSERTs then succeed
/// whenever <c>M1 ∩ M2 = ∅</c>, because the member table's composite PK
/// <c>(criterion_id, organization_number)</c> is the only thing that could collide. If the NEW
/// resolution commits last, the surviving state row carries fingerprint F2 while the member table
/// holds <c>M1 ∪ M2</c> — the read gate <c>criteria_fingerprint = @fingerprint</c> PASSES, and the
/// surface renders an exact, confident, WRONG number. Disjoint sets are what an ordinary edit
/// produces (swap the SNI axis wholesale and M1 ∩ M2 is empty), so this is not a tail case.
/// </para>
///
/// <para>
/// The hazard does not exist while there is a single writer, which is why part 1 did not need the
/// shared key. <b>Any second writer not under the same lock creates it</b> — so this argument, and
/// not tidiness, is why the resource string is here.
/// </para>
///
/// <para>
/// ⚠ <b>Lapse condition, named because nothing detects it automatically:</b> one shared key suffices
/// only for as long as the writer set is these two single-threaded recurring jobs. If a per-user
/// enqueue path is ever added, or if the sweep is ever given parallelism, this stops sufficing and
/// per-criterion locking becomes mandatory (senior-cto-advisor escalation E1, 2026-09-07).
/// </para>
///
/// <para>
/// <b>The two acquisition waits differ, because each follows from its own job's interval.</b> The timeout is
/// the ACQUISITION wait, not the hold time, and Hangfire's filter acquires the lock ON THE WORKER THREAD: a
/// blocked run occupies a worker for the whole wait. Offered concurrency is wait ÷ interval, so a wait longer
/// than the interval lets blocked runs pile up until the pool (<c>WorkerCount = 4</c>) is gone and the Worker
/// stops running EVERYTHING — account hard-delete, the retention jobs, ingest.
/// </para>
///
/// <para>
/// <see cref="RunAsync"/> takes <b>15 minutes</b>, a quarter of its hour. <see cref="SweepAsync"/> takes
/// <b>30 seconds</b>, half its minute. The sweep's wait must also stay ABOVE the full run's hold, so that an
/// ordinary run does not fail a tick; the figures are in
/// <c>docs/reviews/2026-12-27-2643-bound-rederivation.md</c>.
/// </para>
/// </summary>
public sealed class CompanyWatchCriterionMaterialisationWorker(
    ICompanyWatchCriterionMaterialiser materialiser)
{
    /// <summary>
    /// The lock BOTH jobs take. A constant rather than two string literals, because two literals that
    /// must be equal are a magic string one edit away from silently un-sharing the lock (§5), and the
    /// failure would be invisible: every test stays green and the wrong-number hazard simply returns.
    /// </summary>
    private const string MaterialisationLock = "company-watch-criterion-materialisation";

    /// <summary>
    /// <see cref="SweepAsync"/>'s lock acquisition wait, in seconds. See the class docblock for the
    /// derivation; what matters here is that it must stay BELOW
    /// <c>CompanyWatchMaterialisationOptions.SweepCron</c>'s interval.
    ///
    /// <para>
    /// <b>That relation cannot be expressed in the type system</b> — an attribute argument must be a
    /// compile-time constant while the cron is an <c>IOptions</c> value — so it is carried by a test
    /// instead (<c>CompanyWatchMaterialisationLockTests</c>), which is the only place it can fail
    /// loudly.
    /// </para>
    /// </summary>
    private const int SweepLockWaitSeconds = 30;

    /// <summary>
    /// The hourly full recompute. <b>Hangfire's DEFAULT retry is kept, deliberately — the opposite
    /// call to <see cref="ScbCompanyRegisterSyncWorker"/>'s <c>AutomaticRetry(Attempts = 0)</c>, and
    /// the contrast is the reasoning.</b> That job suppresses retries because each attempt spends
    /// a metered external quota against a third party again, so a retry storm is expensive and
    /// visible to SCB. This job makes no external call, costs seconds, and is idempotent by
    /// construction (every criterion is fully recomputed and REPLACED, never appended), so a retry is
    /// cheap and strictly reduces staleness. It matters most at 22:40 Swedish time: the nightly scan at
    /// 22:55 reads no further than the last successful run, so without a retry a transient DB blip there
    /// would hold an hour of ads back until the next night (ADR 0216).
    /// </summary>
    [DisableConcurrentExecution(MaterialisationLock, 15 * 60)]
    public Task RunAsync(CancellationToken cancellationToken) =>
        materialiser.MaterialiseAsync(cancellationToken);

    /// <summary>
    /// #1681 clause (ii) — the reconciling sweep that makes a user's OWN edit visible without waiting
    /// for the full run.
    ///
    /// <para>
    /// <b><c>AutomaticRetry(Attempts = 0)</c>, and here the reasoning inverts against
    /// <see cref="RunAsync"/> directly above.</b> That method keeps Hangfire's retry because its next
    /// scheduled attempt is an hour away. This one runs every minute: <b>the next tick IS the retry</b>, and it re-derives
    /// the same candidate set from committed state, so a Hangfire retry would only duplicate work the
    /// scheduler is about to do anyway — while queueing a retry behind the shared lock that the next
    /// tick then contends with. The sweep is stateless; a lost tick loses nothing.
    /// </para>
    ///
    /// <para>
    /// ⚠ <b>A tick blocked by the full run shows up as a FAILED Hangfire job, and that is benign
    /// rather than an incident.</b> <c>DisableConcurrentExecution</c> is a server filter that throws
    /// from <c>OnPerforming</c> — before this method is entered — so no <c>try</c>/<c>catch</c> here
    /// could see it, and with <c>AutomaticRetry(Attempts = 0)</c> the throw is terminal. At the
    /// measured hold (seconds, under <see cref="SweepLockWaitSeconds"/>) an ordinary run fails no tick, and
    /// a tick that does fail loses nothing: the next one re-derives the same candidate set. Suppressing it
    /// would take a custom <c>IElectStateFilter</c> re-electing Failed to Deleted — a class of filter that
    /// masks real failures when written loosely. Declined deliberately (senior-cto-advisor, 2026-09-07).
    /// </para>
    ///
    /// <para>
    /// ⚠ <b>Lapse trigger, named because nothing detects it:</b> the day the full run's measured
    /// hold approaches <c>SweepCron</c>'s interval, the two constraints on
    /// <see cref="SweepLockWaitSeconds"/> — above the full run's hold, below the tick interval —
    /// CONFLICT, and this form is outgrown. What is owed then is the state-election filter above, or
    /// per-criterion locking (the lapse condition on the class docblock). Re-derive; do not simply
    /// raise the number.
    /// </para>
    /// </summary>
    [DisableConcurrentExecution(MaterialisationLock, SweepLockWaitSeconds)]
    [AutomaticRetry(Attempts = 0)]
    public Task SweepAsync(CancellationToken cancellationToken) =>
        materialiser.MaterialiseChangedAsync(cancellationToken);
}
