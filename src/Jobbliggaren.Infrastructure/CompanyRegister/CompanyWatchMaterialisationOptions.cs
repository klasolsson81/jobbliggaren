using System.ComponentModel.DataAnnotations;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// #1681 (ADR 0139) — configuration for the criterion-membership materialisation job. Bound from the
/// <c>CompanyWatchMaterialisation</c> section; DataAnnotations-validated and validated on start
/// (parity <see cref="ScbRegisterOptions"/>).
///
/// <para>
/// <b>This is a SEPARATE options section from <see cref="ScbRegisterOptions"/>, and the separation is
/// the finding, not a tidiness preference</b> (security-auditor Major 3, 2026-09-06). The obvious
/// design — recompute membership at the end of a register sync — ties the job to
/// <c>ScbRegister:Enabled</c>, which <b>defaults false</b> (<c>ScbRegisterOptions.Enabled</c>: the
/// real population is a deliberate, cert-gated, DPIA-cleared action). In the default posture the
/// materialisation would then never run at all: the only refresh would be the user's own edit, and a
/// company that SCB de-registered would keep being counted on her <c>/oversikt</c> indefinitely. That
/// is DPIA R-D6 (Art. 5(1)(d) accuracy) with its stated mitigation removed — which is precisely the
/// mitigation this job was made to replace, so inheriting the gate would have voided the thing it was
/// built for.
/// </para>
///
/// <para>
/// Hence a section of its own, an <see cref="Enabled"/> of its own, and a cron of its own. Nothing
/// here reads <c>ScbRegister:*</c>.
/// </para>
/// </summary>
public sealed class CompanyWatchMaterialisationOptions
{
    public const string SectionName = "CompanyWatchMaterialisation";

    /// <summary>
    /// Master switch. <b>Default TRUE — the inverse of <see cref="ScbRegisterOptions.Enabled"/>, and
    /// the inversion is deliberate.</b> That switch guards a metered, key-gated call to an
    /// external authority, so its safe default is off. This one guards a purely LOCAL recompute over
    /// tables we already hold: no external call, no credential, no cost beyond a few milliseconds per
    /// criterion. Defaulting it false would re-create Major 3's defect one level down — an
    /// independent trigger that is independently switched off is not an independent trigger.
    ///
    /// <para>
    /// The kill-switch exists anyway (house discipline: a new bounded write path ships with a toggle),
    /// and turning it off degrades HONESTLY rather than silently: existing state rows go stale and
    /// carry their <c>MaterialisedAt</c> stamp saying so, while a criterion created afterwards has no
    /// state row at all — which the read side must render as "not known yet", never as a zero.
    /// </para>
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Cron for the full recompute (UTC). Default every hour, at minute 40.
    ///
    /// <para>
    /// <b>Hourly, because the member set depends on the ads</b> (ADR 0216, #2643). A member is a register
    /// company that matches the criterion and has an Active ad. The register moves weekly and a saved
    /// criterion is picked up by <see cref="SweepCron"/>, but ads arrive every ten minutes, and nothing else
    /// adds a company whose first Active ad has just arrived. This interval is how long such a company can be
    /// missing from a watch's numbers. It is never missing from the nightly scan's result: the scan reads no
    /// further than the set reaches (<c>ICompanyWatchCriterionAdScan</c>).
    /// </para>
    ///
    /// <para>
    /// <b>Minute 40, so that the evening's run comes before the scan at 22:55 Swedish time</b>
    /// (<c>CompanyWatchCriterionScan:CadenceCron</c>). The scan reads up to where the last recompute saw the
    /// ads, so the 22:40 run is what lets a nightly report carry that day's ads. Sweden's offset from UTC is a
    /// whole number of hours, so minute 40 holds all year. Move one of the two and the other must follow.
    /// </para>
    /// </summary>
    [Required]
    public string CadenceCron { get; set; } = "40 * * * *";

    /// <summary>
    /// #1681 clause (ii) — cron for the RECONCILING SWEEP (UTC), the run that makes a user's own
    /// edit visible without waiting for <see cref="CadenceCron"/>. Default every minute.
    ///
    /// <para>
    /// <b>Two crons because there are two change-reasons, not two cadences of one job.</b>
    /// <see cref="CadenceCron"/> exists because the REGISTER or the ADS moved — external input, and the
    /// accuracy enforcement point M-D6 was moved onto. This one exists because a PREDICATE moved —
    /// user input, continuous. They would not move together if either were re-derived.
    /// </para>
    ///
    /// <para>
    /// <b>Minutely is the scheduler's floor, not a judgement about tolerable latency</b>
    /// (senior-cto-advisor, 2026-09-07). Hangfire's recurring scheduler is cron-driven, so one minute
    /// is as fast as this mechanism goes; "as fast as the mechanism goes" is the only value here that
    /// is not a number someone chose. What the interval buys is LATENCY, never correctness — the
    /// sweep is correct at every interval, and a longer one only lengthens the window in which the
    /// surface honestly says it does not know. That is what separates this from a delay chosen to
    /// land "probably after the commit", which would buy correctness with a guess and is refused.
    /// </para>
    ///
    /// <para>
    /// A tick that collides with the full run simply waits for it — both jobs hold the SAME
    /// distributed lock (see <c>CompanyWatchCriterionMaterialisationWorker</c>) — and loses no work:
    /// the sweep is stateless and the next tick re-derives the same candidate set from committed
    /// state.
    /// </para>
    /// </summary>
    [Required]
    public string SweepCron { get; set; } = "* * * * *";

    /// <summary>
    /// #1681 clause (ii) — how many stale criteria ONE sweep tick resolves. Default 25.
    ///
    /// <para>
    /// <b>Computed, between two limits</b> (ADR 0216, <c>docs/reviews/2026-12-27-2643-bound-rederivation.md</c>).
    /// From above: a tick of the most expensive criterion the form can build must fit in the
    /// <see cref="SweepCron"/> interval, and 25 of them take about half of it. From below: it stays over
    /// <c>CompanyWatchCriterion.MaxPerUser</c> (20), so ONE user editing every watch she owns can never fill a
    /// batch and delay another user's create past the following tick.
    /// </para>
    ///
    /// <para>
    /// ⚠ <b>This value and <see cref="SweepCron"/> are one decision</b>: change the interval, the candidate
    /// query or the breadth gate, and measure again.
    /// </para>
    /// </summary>
    [Range(1, 10_000)]
    public int SweepBatchSize { get; set; } = 25;

    /// <summary>
    /// Criteria loaded per page. Large enough that the page count stays trivial at any plausible
    /// corpus, small enough that one page is a bounded allocation even when every row carries the
    /// maximum two text[] axes.
    ///
    /// <para>
    /// <b>Configurable for ONE reason: so the paging loop is reachable by a test</b> (test-writer,
    /// 2026-09-06). At the shipped 500 no fixture could ever produce a second page, which left the
    /// loop's termination and totality entirely unmeasured - and two of the surviving mutants there
    /// (dropping the offset advance, dropping the empty-page break) are INFINITE LOOPS in operation,
    /// while a third (dropping the ORDER BY) silently yields wrong member sets. A knob that exists
    /// only to make a hazard observable is worth more than the tidiness of a constant.
    /// </para>
    /// </summary>
    [Range(1, 10_000)]
    public int CriterionPageSize { get; set; } = 500;

    /// <summary>
    /// #1681 part 2 (security-auditor Major 2) — how old a materialisation may be before the READ
    /// side stops believing it and answers "not known yet" instead.
    ///
    /// <para>
    /// <b>Without this, a criterion that fails every run forever serves stale exact numbers with no
    /// signal.</b> <c>CompanyWatchCriterionMaterialiser</c> catches per-criterion exceptions, logs and
    /// continues, and a run counts as successful as long as at least one criterion succeeded — by
    /// design, so one bad criterion cannot stop the batch. The consequence is that a permanently
    /// failing criterion is invisible from the read side: its row keeps its old <c>Materialised</c>
    /// state and its old member set, and the surface renders an exact number for a set nobody has
    /// refreshed. security-auditor's part-1 condition Major 3 was *"a missing OR STALE materialisation
    /// degrades honestly, never to a silent number"*; part 1 answered "missing" (no row →
    /// <c>NotMaterialised</c>), and the read path is where "stale" is decided.
    /// </para>
    ///
    /// <para>
    /// <b>It introduces no fifth state.</b> An over-age row degrades to the SAME
    /// <c>NotMaterialised</c> arm the absent row and the mismatched fingerprint already use — three
    /// triggers, one honest answer. The closed hierarchy is untouched.
    /// </para>
    ///
    /// <para>
    /// <b>Three days, although the recompute is hourly.</b> The bound is for a criterion the job cannot
    /// process, not for a run that was missed. A stopped Worker or a failed deploy can last a weekend, and
    /// until it is repaired a number that is a day old says more than "not known yet"; a criterion that has
    /// failed for three days will not succeed by waiting. The ads themselves are read live, so what ages is only
    /// which companies the set holds. ⚠ It must stay well above <see cref="CadenceCron"/>'s period.
    /// </para>
    ///
    /// <para>
    /// The bound is applied IN the SQL gate, beside the fingerprint comparison, so an over-age row
    /// costs no ad scan at all — the same reason the fingerprint comparison is not done in C#.
    /// </para>
    /// </summary>
    [Range(1, 8_760)]
    public int MaxReadAgeHours { get; set; } = 72;
}
