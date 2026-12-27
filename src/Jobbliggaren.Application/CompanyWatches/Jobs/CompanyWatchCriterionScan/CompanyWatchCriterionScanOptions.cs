using System.ComponentModel.DataAnnotations;

namespace Jobbliggaren.Application.CompanyWatches.Jobs.CompanyWatchCriterionScan;

/// <summary>
/// ADR 0175 D11 — the nightly Branschbevakning scan's cadence. Application owns the contract; the Worker binds the
/// <c>CompanyWatchCriterionScan</c> section with <c>ValidateDataAnnotations</c> and <c>ValidateOnStart</c>. Its own
/// section, never the materialisation's: a cadence tied to another feature's options runs as often as that
/// feature says (ADR 0139). The code default means a missing key boots, so it is no CLAUDE.md §11 required key.
/// </summary>
public sealed class CompanyWatchCriterionScanOptions
{
    public const string SectionName = "CompanyWatchCriterionScan";

    /// <summary>
    /// Swedish time. The default, 22:55, follows the follow scan's 22:25 slot and its 1 800-second lock wait and
    /// precedes the periodic report's window at midnight (ADR 0211), so a nightly report can carry the same day's ads.
    /// It also follows the member recompute at 22:40, and the scan reads no ad newer than that run saw (ADR 0216): move one
    /// and the other must follow.
    /// <c>[Required]</c> rejects only an empty value; a malformed cron
    /// fails at Worker boot in <c>AddOrUpdate</c>.
    /// </summary>
    [Required]
    public string CadenceCron { get; set; } = "55 22 * * *";
}
