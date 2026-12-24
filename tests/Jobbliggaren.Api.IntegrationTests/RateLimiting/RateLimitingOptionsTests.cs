using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.Auth.ExternalLogins;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.RateLimiting;

/// <summary>
/// Verifierar defaults + config-binding för <see cref="RateLimitingOptions"/>
/// (TD-21). Defaults är prod-värden — test-miljöer höjer via overlay i ApiFactory.
///
/// Placering i <c>Api.IntegrationTests</c>: testet är rent unit-style (ingen
/// HTTP-yta) men testar Api-projektets konfig-class — där refer-rättigheter finns.
/// Inget separat <c>Api.UnitTests</c>-projekt än.
/// </summary>
public class RateLimitingOptionsTests
{
    [Fact]
    public void Defaults_AccountDeletion_Is1Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.AccountDeletion.PermitLimit.ShouldBe(1);
        sut.AccountDeletion.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_AuthWrite_Is20Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.AuthWrite.PermitLimit.ShouldBe(20);
        sut.AuthWrite.WindowSeconds.ShouldBe(60);
    }

    /// <summary>
    /// #1745 (dotnet-architect N1; security-auditor's condition 4, ADR 0142 Amendment (17)) — the floor under the
    /// external-login start budget. The start sits under the per-source AuthWrite limit, so a budget at or below it lets
    /// one source spend every start there is.
    /// </summary>
    [Fact]
    public void The_start_budget_stays_above_one_sources_auth_write_rate()
    {
        var authWrite = new RateLimitingOptions().AuthWrite;

        (ExternalLoginPolicy.StartBudget.Limit / ExternalLoginPolicy.StartBudget.Window.TotalSeconds)
            .ShouldBeGreaterThan(authWrite.PermitLimit / (double)authWrite.WindowSeconds);
    }

    [Fact]
    public void Defaults_HealthCheck_Is120Per60s()
    {
        // #483 Low — anonymous /api/live + /api/ready (shared IP-partitioned budget). Generous by
        // design: legitimate ALB/orchestrator probes must never be throttled; a flood is still
        // capped. security-auditor verifies this number (BLOCKING).
        var sut = new RateLimitingOptions();

        sut.HealthCheck.PermitLimit.ShouldBe(120);
        sut.HealthCheck.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_PublicJobAdRead_Is60Per60sIn6Segments()
    {
        // ADR 0160 — the anonymous job-ad detail, IP-partitioned TokenBucket. security-auditor
        // approved these numbers (2026-10-10); a change is a recalibration, not a refactor.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdRead.PermitLimit.ShouldBe(60);
        sut.PublicJobAdRead.WindowSeconds.ShouldBe(60);
        sut.PublicJobAdRead.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_PublicJobAdListedIds_Is6Per60sIn6Segments()
    {
        // ADR 0174 — the job sitemap's parts, IP-partitioned TokenBucket. security-auditor approved these
        // numbers (2026-10-18); a change is a recalibration, not a refactor.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdListedIds.PermitLimit.ShouldBe(6);
        sut.PublicJobAdListedIds.WindowSeconds.ShouldBe(60);
        sut.PublicJobAdListedIds.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_PublicJobAdCatalogue_Is60Per60sIn6Segments()
    {
        // ADR 0176 — the public catalogue's pages, IP-partitioned TokenBucket. security-auditor approved these numbers
        // (2026-10-18); a change is a recalibration, not a refactor.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdCatalogue.PermitLimit.ShouldBe(60);
        sut.PublicJobAdCatalogue.WindowSeconds.ShouldBe(60);
        sut.PublicJobAdCatalogue.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_PublicJobAdRelated_Is60Per60sIn6Segments()
    {
        // ADR 0182 — the related ads under a public job page, IP-partitioned TokenBucket. security-auditor approved these
        // numbers (2026-10-23); a change is a recalibration, not a refactor.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdRelated.PermitLimit.ShouldBe(60);
        sut.PublicJobAdRelated.WindowSeconds.ShouldBe(60);
        sut.PublicJobAdRelated.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_PublicJobAdJuniorIt_Is60Per60sIn6Segments()
    {
        // ADR 0186 — the open junior IT list, IP-partitioned TokenBucket, its own bucket at the catalogue's starting
        // numbers.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdJuniorIt.PermitLimit.ShouldBe(60);
        sut.PublicJobAdJuniorIt.WindowSeconds.ShouldBe(60);
        sut.PublicJobAdJuniorIt.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_InsightsPublicRead_Is60Per60sIn6Segments()
    {
        // ADR 0212 — the public job market figures and their CSV files, IP-partitioned TokenBucket.
        var sut = new RateLimitingOptions();

        sut.InsightsPublicRead.PermitLimit.ShouldBe(60);
        sut.InsightsPublicRead.WindowSeconds.ShouldBe(60);
        sut.InsightsPublicRead.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_PublicJobAdJuniorItBulkhead_Is8InFlight_WithNoQueue()
    {
        // #2297 — the open junior IT list's route bulkhead, senior-cto-advisor's size; the member carries the derivation.
        var sut = new RateLimitingOptions();

        sut.PublicJobAdJuniorItBulkhead.PermitLimit.ShouldBe(8);

        var limiter = RateLimitingExtensions.RouteBulkheadOptions(sut.PublicJobAdJuniorItBulkhead);

        limiter.PermitLimit.ShouldBe(8);
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_JobAdJuniorItCount_Is60Per60sIn6Segments_APerUserTokenBucket()
    {
        // ADR 0188 (#2265) — the /jobb hero's junior count, one call per /jobb render, so the list read's numbers.
        // RateLimitingOptions.JobAdJuniorItCount carries both halves of the derivation; security-auditor verifies them.
        var sut = new RateLimitingOptions();

        sut.JobAdJuniorItCount.PermitLimit.ShouldBe(60);
        sut.JobAdJuniorItCount.WindowSeconds.ShouldBe(60);
        sut.JobAdJuniorItCount.SegmentsPerWindow.ShouldBe(6);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(sut.JobAdJuniorItCount);

        limiter.TokenLimit.ShouldBe(60);
        limiter.TokensPerPeriod.ShouldBe(10);
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromSeconds(10));
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_AuthLoose_Is30Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.AuthLoose.PermitLimit.ShouldBe(30);
        sut.AuthLoose.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_MeListRead_Is120Per60s_TokenBucket()
    {
        // Retune 2026-06-24 (senior-cto-advisor, Klas UX-rapport): 40→120/min +
        // FixedWindow→TokenBucket (SegmentsPerWindow=6 → replenishment var ~10s).
        // /oversikt växte 6→7 MeListRead-anrop (match-count + new-match-count) → 40/min
        // trippade normal bläddring; 120 = ~3× headroom, TokenBucket ger ~10s mjuk väntan
        // + populerar Retry-After (SlidingWindow gör INTE det — security-auditor-empiri).
        var sut = new RateLimitingOptions();

        sut.MeListRead.PermitLimit.ShouldBe(120);
        sut.MeListRead.WindowSeconds.ShouldBe(60);
        sut.MeListRead.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_JobAdStatusBatch_Is60Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.JobAdStatusBatch.PermitLimit.ShouldBe(60);
        sut.JobAdStatusBatch.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_MeWrite_Is30Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.MeWrite.PermitLimit.ShouldBe(30);
        sut.MeWrite.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_FollowSeenMark_Is60Per60s_TokenBucket()
    {
        // #453 (senior-cto-advisor 2026-07-02 (b)) — dedicated policy so the auto-fired
        // ad-open seen-mark cannot starve the user's deliberate Save/Follow (bulkhead).
        // 60/min with TokenBucket (SegmentsPerWindow=6 -> ~10s soft replenishment).
        var sut = new RateLimitingOptions();

        sut.FollowSeenMark.PermitLimit.ShouldBe(60);
        sut.FollowSeenMark.WindowSeconds.ShouldBe(60);
        sut.FollowSeenMark.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_RecentSearchCapture_Is30Per60s_TokenBucket()
    {
        // #2285 (security-auditor, plan read) — the capture POST's own bucket: five tokens back every ten seconds.
        var sut = new RateLimitingOptions();

        sut.RecentSearchCapture.PermitLimit.ShouldBe(30);
        sut.RecentSearchCapture.WindowSeconds.ShouldBe(60);
        sut.RecentSearchCapture.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_NotificationFeedMark_Is60Per60s_TokenBucket()
    {
        // #2130 (security-auditor, PR 2 consult) - the bell's per-row marks: burst 60, ten tokens per 10 s. One bucket for
        // the row mark and the X (#2151), never MeWrite and never FollowSeenMark; "Markera alla" has its own since #1663
        // PR 3. RateLimitingOptions.NotificationFeedMark carries the derivation.
        var sut = new RateLimitingOptions();

        sut.NotificationFeedMark.PermitLimit.ShouldBe(60);
        sut.NotificationFeedMark.WindowSeconds.ShouldBe(60);
        sut.NotificationFeedMark.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_NotificationFeedRead_IsABurstOf12_RefilledOneAMinute()
    {
        // #1663 PR 3 — the burst from #1666's demand (twelve tabs reloading at once), the sustained rate from the measured
        // cost (⌊1 000 ÷ 595,2 ms⌋ = 1 a minute). RateLimitingOptions.NotificationFeedRead carries the
        // derivation; the derived quantities are asserted because the sustained rate is what the cost bounds.
        var options = new RateLimitingOptions().NotificationFeedRead;

        options.PermitLimit.ShouldBe(12);
        options.WindowSeconds.ShouldBe(720);
        options.SegmentsPerWindow.ShouldBe(12);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);
        limiter.TokenLimit.ShouldBe(12);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromSeconds(60));
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_NotificationFeedMarkThrough_IsABurstOf6_Refilled36AMinute()
    {
        // #1663 PR 3 — "Markera alla" gets its own bucket: a burst of two presses (three calls each) and a sustained rate
        // under the measured ceiling (⌊1 000 ÷ 23,8 ms⌋ = 42 a minute). RateLimitingOptions.NotificationFeedMarkThrough
        // carries the derivation.
        var options = new RateLimitingOptions().NotificationFeedMarkThrough;

        options.PermitLimit.ShouldBe(6);
        options.WindowSeconds.ShouldBe(10);
        options.SegmentsPerWindow.ShouldBe(6);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);
        limiter.TokenLimit.ShouldBe(6);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.TotalMilliseconds.ShouldBe(10_000d / 6, 0.01);
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_NotificationFeedSettings_IsABurstOf20_Refilled10AMinute()
    {
        // #2402 (security-auditor V38, re-derived by senior-cto-advisor for the ruled form) — the bell's five switches get
        // their own bucket, apart from me-write: a sweep through every control and back is 10 saves, the burst is two sweeps,
        // the sustained rate one sweep a minute. RateLimitingOptions.NotificationFeedSettings carries the derivation.
        var options = new RateLimitingOptions().NotificationFeedSettings;

        options.PermitLimit.ShouldBe(20);
        options.WindowSeconds.ShouldBe(120);
        options.SegmentsPerWindow.ShouldBe(20);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);
        limiter.TokenLimit.ShouldBe(20);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromSeconds(6));
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_ConsentWrite_IsABurstOf20_RefilledOneEvery3s()
    {
        // #2413 — the three consent writes get their own bucket, apart from me-write, so a withdrawal never meets a 429
        // that browsing caused (Art. 7(3)). RateLimitingOptions.ConsentWrite carries the derivation.
        var options = new RateLimitingOptions().ConsentWrite;

        options.PermitLimit.ShouldBe(20);
        options.WindowSeconds.ShouldBe(60);
        options.SegmentsPerWindow.ShouldBe(20);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);
        limiter.TokenLimit.ShouldBe(20);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromSeconds(3));
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_NotificationFeedDismissThrough_IsABurstOf6_Refilled3AMinute()
    {
        // #2402 (security-auditor V43) — "Rensa alla" gets its own bucket: 2c tokens and c a minute, c = 3 calls per press.
        // RateLimitingOptions.NotificationFeedDismissThrough carries the derivation and the measured no-op cost.
        var options = new RateLimitingOptions().NotificationFeedDismissThrough;

        options.PermitLimit.ShouldBe(6);
        options.WindowSeconds.ShouldBe(120);
        options.SegmentsPerWindow.ShouldBe(6);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);
        limiter.TokenLimit.ShouldBe(6);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.ShouldBe(TimeSpan.FromSeconds(20));
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_ResumeImport_Is5Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.ResumeImport.PermitLimit.ShouldBe(5);
        sut.ResumeImport.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_FeedbackSubmit_Is10Per600s()
    {
        var sut = new RateLimitingOptions();

        sut.FeedbackSubmit.PermitLimit.ShouldBe(10);
        sut.FeedbackSubmit.WindowSeconds.ShouldBe(600);
    }

    [Fact]
    public void Defaults_FeedbackPromptState_Is120Per60s_TokenBucket()
    {
        var sut = new RateLimitingOptions();

        sut.FeedbackPromptState.PermitLimit.ShouldBe(120);
        sut.FeedbackPromptState.WindowSeconds.ShouldBe(60);
        sut.FeedbackPromptState.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_ResumeRender_Is8Per60s()
    {
        var sut = new RateLimitingOptions();

        sut.ResumeRender.PermitLimit.ShouldBe(8);
        sut.ResumeRender.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_ResumeReview_Is40Per60s_TighterThanMeListRead_AndAboveMeWrite()
    {
        var sut = new RateLimitingOptions();

        sut.ResumeReview.PermitLimit.ShouldBe(40);
        sut.ResumeReview.WindowSeconds.ShouldBe(60);
        sut.ResumeReview.PermitLimit.ShouldBeLessThan(sut.MeListRead.PermitLimit);
        sut.ResumeReview.PermitLimit.ShouldBeGreaterThan(sut.MeWrite.PermitLimit,
            "each finding the user marks is one MeWrite and one new review");
    }

    [Fact]
    public void Defaults_CompanyBrowse_Is15Per60s()
    {
        // #560 PR-3 (CTO Fork G4, riktvärde 2026-07-16) — the heaviest read in the house (1.17M-row
        // register browse) gets the tightest per-user read budget so a scan-burst can't starve the
        // /oversikt fan-out. Pinning the number so a silent widening surfaces in review.
        var sut = new RateLimitingOptions();

        sut.CompanyBrowse.PermitLimit.ShouldBe(15);
        sut.CompanyBrowse.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_CompanyWatchCriteriaList_Is5Per60s_Sustaining3PerMinute_AndMeListReadIsUnchanged()
    {
        // #1681 part 2 (security-auditor 2026-09-07, Klas's decision) — GET /me/company-watch-criteria
        // left MeListRead because its per-request backend cost stopped resembling that bucket's:
        // 381,5 ms at the ad ceiling against the 0,166 ms org.nr twin. Derivation in the option's own
        // docblock; pinned here so a silent widening surfaces in review.
        var sut = new RateLimitingOptions();

        sut.CompanyWatchCriteriaList.PermitLimit.ShouldBe(5);
        sut.CompanyWatchCriteriaList.WindowSeconds.ShouldBe(60);

        // SegmentsPerWindow = 3 is not decoration and not the house default: it is what makes the
        // SUSTAINED rate 3/min. At the default 6 the replenishment period is 10 s and the lowest
        // expressible sustained rate is 6/min — twice the derived figure. Asserting the derived
        // quantities rather than only the raw fields, because the sustained rate is what the
        // derivation actually bounds, and PermitLimit alone does not determine it.
        sut.CompanyWatchCriteriaList.SegmentsPerWindow.ShouldBe(3);

        var tokensPerPeriod = Math.Max(
            1,
            sut.CompanyWatchCriteriaList.PermitLimit / sut.CompanyWatchCriteriaList.SegmentsPerWindow);
        var replenishmentSeconds =
            sut.CompanyWatchCriteriaList.WindowSeconds
            / (double)sut.CompanyWatchCriteriaList.SegmentsPerWindow;

        tokensPerPeriod.ShouldBe(1);
        replenishmentSeconds.ShouldBe(20d);
        (tokensPerPeriod * 60d / replenishmentSeconds).ShouldBe(
            3d,
            "the derived sustained rate is 3 requests/min — 1 000 ms of database time per minute "
            + "(the CompanyBrowse anchor) divided by the 381,5 ms worst measured request");

        // The OTHER half of the same decision, and the half a later 'simplification' would undo:
        // MeListRead was NOT ratcheted in exchange. A separate policy lowers nothing anyone already
        // holds; folding the criteria list back in, or lowering this to compensate, is collateral on
        // /oversikt's ~7-call fan. Both numbers live in one test so they cannot drift apart quietly.
        sut.MeListRead.PermitLimit.ShouldBe(
            120,
            "MeListRead must stay 120/min — the criteria list got its own bucket precisely so this "
            + "one did not have to move");
        sut.MeListRead.SegmentsPerWindow.ShouldBe(6);
    }

    [Theory]
    [InlineData(nameof(RateLimitingOptions.CriterionNewAdCounts), 8, 7_500d)]
    [InlineData(nameof(RateLimitingOptions.CriterionNewAds), 20, 3_000d)]
    [InlineData(nameof(RateLimitingOptions.CriterionNewAdsSeen), 20, 3_000d)]
    public void Defaults_TheBranschbevakningNewAdPolicies_BuildTheirDerivedTokenBucket(
        string policy, int burst, double replenishmentMilliseconds)
    {
        // ADR 0175 D7 (#1663 PR 2, security-auditor S-5): burst at most 20, sustained at most
        // floor(1 000 ms / p95) per minute. Each option's docblock carries its half 2. The derived
        // quantities are asserted, not only the fields, because the sustained rate is what the
        // derivation bounds and PermitLimit alone does not set it.
        var options = (RateLimitingOptions.PolicyOptions)typeof(RateLimitingOptions)
            .GetProperty(policy)!
            .GetValue(new RateLimitingOptions())!;

        options.PermitLimit.ShouldBe(burst);
        options.WindowSeconds.ShouldBe(60);
        options.SegmentsPerWindow.ShouldBe(burst);

        var limiter = RateLimitingExtensions.PerUserTokenBucketOptions(options);

        limiter.TokenLimit.ShouldBe(burst);
        limiter.TokensPerPeriod.ShouldBe(1);
        limiter.ReplenishmentPeriod.TotalMilliseconds.ShouldBe(replenishmentMilliseconds, 0.01);
        limiter.QueueLimit.ShouldBe(0);
    }

    [Fact]
    public void Defaults_TheSeenWrite_EqualsTheNewAdsPage()
    {
        // S-5: the page posts its seen window from an after() callback, where a 429 is silent. A
        // smaller seen bucket than the page's would leave seen ads unacknowledged.
        var sut = new RateLimitingOptions();

        sut.CriterionNewAdsSeen.ShouldBeEquivalentTo(sut.CriterionNewAds);
    }

    [Fact]
    public void Defaults_CriterionCountPreview_Is30Per10s()
    {
        // #560 PR-3 (CTO Fork G3) — the picker's live magnitude preview, FacetCounts/
        // MatchCountPreview debounce-burst family (30/10s symmetry).
        var sut = new RateLimitingOptions();

        sut.CriterionCountPreview.PermitLimit.ShouldBe(30);
        sut.CriterionCountPreview.WindowSeconds.ShouldBe(10);
    }

    [Fact]
    public void Defaults_AdminRead_Is30Per10s_TokenBucket()
    {
        // #1974 (ADR 0151) — the admin account directory's debounced search and its detail read.
        var sut = new RateLimitingOptions();

        sut.AdminRead.PermitLimit.ShouldBe(30);
        sut.AdminRead.WindowSeconds.ShouldBe(10);
        sut.AdminRead.SegmentsPerWindow.ShouldBe(6);
    }

    [Fact]
    public void Defaults_OccupationDivisions_Is30Per10s()
    {
        // #1682 — the picker's occupation block, the same debounce-burst family as
        // CriterionCountPreview and its own bucket beside it.
        var sut = new RateLimitingOptions();

        sut.OccupationDivisions.PermitLimit.ShouldBe(30);
        sut.OccupationDivisions.WindowSeconds.ShouldBe(10);
    }

    [Fact]
    public void SectionName_IsRateLimiting()
    {
        RateLimitingOptions.SectionName.ShouldBe("RateLimiting");
    }

    [Fact]
    public void BindsFromConfiguration_OverlayValues()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:AccountDeletion:PermitLimit"] = "5",
                ["RateLimiting:AccountDeletion:WindowSeconds"] = "120",
                ["RateLimiting:AuthWrite:PermitLimit"] = "100",
                ["RateLimiting:AuthLoose:PermitLimit"] = "1000",
            })
            .Build();

        var bound = config.GetSection(RateLimitingOptions.SectionName)
            .Get<RateLimitingOptions>();

        bound.ShouldNotBeNull();
        bound.AccountDeletion.PermitLimit.ShouldBe(5);
        bound.AccountDeletion.WindowSeconds.ShouldBe(120);
        bound.AuthWrite.PermitLimit.ShouldBe(100);
        bound.AuthLoose.PermitLimit.ShouldBe(1000);
    }

    [Fact]
    public void BindsFromConfiguration_NewMePolicies_OverlayValues()
    {
        // Pre-4 STEG 5 (TD-87 + TD-92) — de tre nya "me"-sektionerna ska binda
        // från config-overlay (MeRateLimitApiFactory sätter dem aggressivt lågt
        // via RateLimiting__*-env-vars).
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:MeListRead:PermitLimit"] = "3",
                ["RateLimiting:MeListRead:WindowSeconds"] = "60",
                ["RateLimiting:JobAdStatusBatch:PermitLimit"] = "3",
                ["RateLimiting:JobAdStatusBatch:WindowSeconds"] = "60",
                ["RateLimiting:MeWrite:PermitLimit"] = "3",
                ["RateLimiting:MeWrite:WindowSeconds"] = "60",
            })
            .Build();

        var bound = config.GetSection(RateLimitingOptions.SectionName)
            .Get<RateLimitingOptions>();

        bound.ShouldNotBeNull();
        bound.MeListRead.PermitLimit.ShouldBe(3);
        bound.MeListRead.WindowSeconds.ShouldBe(60);
        bound.JobAdStatusBatch.PermitLimit.ShouldBe(3);
        bound.JobAdStatusBatch.WindowSeconds.ShouldBe(60);
        bound.MeWrite.PermitLimit.ShouldBe(3);
        bound.MeWrite.WindowSeconds.ShouldBe(60);
    }

    [Fact]
    public void Defaults_JobAdSuggest_Is20Per10s()
    {
        // #1546 (security-auditor Major 1, 2026-08-31) — /job-ads/suggest left the shared Suggest
        // budget when its employer branch started running a %contains% + GROUP BY over job_ads once
        // per keystroke. The number is deliberately conservative and is revised UP once the latency
        // measurement exists, never down after shipping; security-auditor owns that calibration.
        var sut = new RateLimitingOptions();

        sut.JobAdSuggest.PermitLimit.ShouldBe(20);
        sut.JobAdSuggest.WindowSeconds.ShouldBe(10);

        // The split is the point: a change that quietly re-merged the budgets would satisfy the two
        // assertions above on their own.
        sut.Suggest.PermitLimit.ShouldBe(30);
        sut.Suggest.WindowSeconds.ShouldBe(10);
    }

    [Fact]
    public void PolicyKeys_AreStable()
    {
        // Stabilitet — policy-nycklar refereras i RequireRateLimiting på
        // endpoints. Drift mellan extension och endpoint = silent rate-limit-bypass.
        RateLimitingExtensions.AccountDeletionPolicy.ShouldBe("account-deletion");
        RateLimitingExtensions.AuthWritePolicy.ShouldBe("auth-write");
        RateLimitingExtensions.AuthLoosePolicy.ShouldBe("auth-loose");
    }

    [Fact]
    public void PolicyKeys_NewMePolicies_AreStable()
    {
        // Pre-4 STEG 5 (TD-87 + TD-92) — nya policy-nyckel-strängar. Drift mellan
        // extension-konstant och endpoint-.RequireRateLimiting(...) = silent
        // rate-limit-bypass. Lås strängarna byte-för-byte.
        RateLimitingExtensions.MeListReadPolicy.ShouldBe("me-list-read");
        RateLimitingExtensions.JobAdStatusBatchPolicy.ShouldBe("job-ad-status-batch");
        RateLimitingExtensions.MeWritePolicy.ShouldBe("me-write");
        RateLimitingExtensions.FollowSeenMarkPolicy.ShouldBe("follow-seen-mark");
        RateLimitingExtensions.RecentSearchCapturePolicy.ShouldBe("recent-search-capture");
        RateLimitingExtensions.NotificationFeedMarkPolicy.ShouldBe("notification-feed-mark");
        RateLimitingExtensions.NotificationFeedMarkThroughPolicy.ShouldBe("notification-feed-mark-through");
        RateLimitingExtensions.NotificationFeedSettingsPolicy.ShouldBe("notification-feed-settings");
        RateLimitingExtensions.NotificationFeedDismissThroughPolicy.ShouldBe("notification-feed-dismiss-through");
        RateLimitingExtensions.ConsentWritePolicy.ShouldBe("consent-write");
        RateLimitingExtensions.ResumeImportPolicy.ShouldBe("resume-import");
        RateLimitingExtensions.ResumeRenderPolicy.ShouldBe("resume-render");
        RateLimitingExtensions.ResumeReviewPolicy.ShouldBe("resume-review");
        // #1681 part 2 — the criteria list's own key. Drift between this constant and the endpoint's
        // .RequireRateLimiting(...) is a silent rate-limit bypass, which on THIS route means a
        // ~380 ms worst-case read with no bucket at all.
        RateLimitingExtensions.CompanyWatchCriteriaListPolicy
            .ShouldBe("company-watch-criteria-list");
        RateLimitingExtensions.CriterionNewAdCountsPolicy.ShouldBe("criterion-new-ad-counts");
        RateLimitingExtensions.CriterionNewAdsPolicy.ShouldBe("criterion-new-ads");
        RateLimitingExtensions.CriterionNewAdsSeenPolicy.ShouldBe("criterion-new-ads-seen");
    }

    [Fact]
    public void PolicyKeys_JobAdJuniorItCount_IsStable()
    {
        // ADR 0188 (#2265) — the hero count's own key, referenced by name at the registration and on the route.
        RateLimitingExtensions.JobAdJuniorItCountPolicy.ShouldBe("job-ad-junior-it-count");
    }
}
