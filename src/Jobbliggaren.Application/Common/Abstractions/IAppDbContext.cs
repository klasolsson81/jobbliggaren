using Jobbliggaren.Domain.Auditing;
using Jobbliggaren.Domain.CompanyWatches;
using Jobbliggaren.Domain.Feedback;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Matching;
using Jobbliggaren.Domain.RecentJobSearches;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Domain.SavedJobAds;
using Jobbliggaren.Domain.SavedSearches;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.Common.Abstractions;

/// <summary>
/// Application-side abstraction över EF Core DbContext. Exponerar DbSet&lt;T&gt;
/// per aggregate root. Medveten kompromiss per ADR 0009 — repository-pattern
/// ovanpå EF Core är ett anti-pattern. DbSet&lt;T&gt; är ett accepterat bridge-interface.
/// </summary>
public interface IAppDbContext
{
    DbSet<JobAd> JobAds { get; }
    // #2264 (ADR 0187) — what the junior rules said about an ad, and an admin's decision. Keyed by the ad's id.
    DbSet<JobAdJuniorAssessment> JuniorAssessments { get; }
    DbSet<JobSeeker> JobSeekers { get; }
    DbSet<DomainApplication> Applications { get; }
    DbSet<Resume> Resumes { get; }
    DbSet<ParsedResume> ParsedResumes { get; }
    // Fas 4b PR-9a (ADR 0093 §D5) — original-file binary store (Form C). Art. 17 cascade-owned.
    DbSet<ResumeFile> ResumeFiles { get; }
    DbSet<AuditLogEntry> AuditLogEntries { get; }
    DbSet<SavedSearch> SavedSearches { get; }
    DbSet<RecentJobSearch> RecentJobSearches { get; }
    DbSet<SavedJobAd> SavedJobAds { get; }
    // ADR 0080 Vag 4 — background match results (read by the Toppmatch mail and the periodic report).
    DbSet<UserJobAdMatch> UserJobAdMatches { get; }
    // ADR 0087 D3 (#311 PR-3) — user follows of an employer by org.nr.
    DbSet<CompanyWatch> CompanyWatches { get; }
    // ADR 0087 D5 (#311 PR-4) — company-follow notification hits (written by CompanyWatchScanJob,
    // mailed by PeriodicReportJob).
    DbSet<FollowedCompanyAdHit> FollowedCompanyAdHits { get; }
    // #560 Fork A1 — criteria-based company watches (SNI ∧ kommun predicate). The criterion is
    // browsed against the SCB register through a dedicated Infrastructure port (PR-2), because
    // company_register itself is deliberately NOT on this DbContext port (DPIA C-D4 / M-C5
    // firewall: no handler may join the register against personnummer-lookup output — pinned by
    // ScbCompanyRegisterLayerTests.IAppDbContext_exposes_only_Domain_types).
    DbSet<CompanyWatchCriterion> CompanyWatchCriteria { get; }
    // ADR 0175 D5 (#1663) — Branschbevakning hits (written by CompanyWatchCriterionScanJob; read by the count,
    // the page of new ads and, in PR 3, the bell).
    DbSet<CompanyWatchCriterionAdHit> CompanyWatchCriterionAdHits { get; }
    // #1979 — user feedback, the operator notice for each submission, and the per-page prompt suppression.
    DbSet<FeedbackSubmission> FeedbackSubmissions { get; }
    DbSet<FeedbackScreenshot> FeedbackScreenshots { get; }
    DbSet<FeedbackNotification> FeedbackNotifications { get; }
    DbSet<FeedbackReply> FeedbackReplies { get; }
    DbSet<FeedbackPromptSuppression> FeedbackPromptSuppressions { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Detacha en tracked entity från change-tracker. Använd när
    /// <see cref="SaveChangesAsync"/> kastat <c>DbUpdateException</c> men
    /// handler vill fortsätta scope:t med annan entity (t.ex. upsert-retry
    /// efter UNIQUE-violation per ADR 0032 §5). Bryter INTE Clean Arch —
    /// EF-tracking är en infrastructure-concern men port-yta håller
    /// implementationen leverantörs-agnostisk.
    /// </summary>
    void Detach(object entity);

    /// <summary>
    /// Detaches every tracked entity, so the next query materialises fresh rows (ADR 0146, an
    /// ADR 0009 amendment). <c>UnitOfWorkBehavior</c> calls it after a concurrency conflict, before
    /// it re-runs the command: identity resolution would otherwise hand the re-run the same stale
    /// instance, and the failed attempt's Added audit row with it. The ChangeTracker itself stays
    /// off this port.
    /// </summary>
    void ClearTracking();
}
