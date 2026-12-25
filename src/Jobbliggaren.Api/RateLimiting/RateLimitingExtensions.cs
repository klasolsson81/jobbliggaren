using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Jobbliggaren.Api.RateLimiting;

/// <summary>
/// Rate-limiting-konfiguration för Jobbliggaren Api (TD-21). Tre policies:
/// account-deletion (1/60s per user), auth-write (20/min per IP),
/// auth-loose (30/min per IP).
///
/// Defaults är prod-värden; konfigurerbara via <see cref="RateLimitingOptions"/>
/// så test-miljöer kan höja limits för att inte krocka mellan tester.
///
/// Vid 429: <c>Retry-After</c>-header sätts (RFC 6585) och en strukturerad
/// warning emiteras till app-loggen utan PII (endpoint + path, ingen IP/email).
/// </summary>
public static partial class RateLimitingExtensions
{
    public const string AccountDeletionPolicy = "account-deletion";
    public const string AuthWritePolicy = "auth-write";
    public const string AuthLoosePolicy = "auth-loose";
    public const string ListReadPolicy = "list-read";
    public const string SuggestPolicy = "suggest";
    public const string JobAdSuggestPolicy = "job-ad-suggest";
    public const string TaxonomyReadPolicy = "taxonomy-read";
    public const string FacetCountsPolicy = "facet-counts";
    public const string MatchCountPreviewPolicy = "match-count-preview";
    public const string LandingPublicReadPolicy = "landing-public-read";
    public const string InsightsPublicReadPolicy = "insights-public-read";
    public const string HealthCheckPolicy = "health-check";
    public const string PublicJobAdReadPolicy = "public-job-ad-read";
    public const string PublicJobAdListedIdsPolicy = "public-job-ad-listed-ids";
    public const string PublicJobAdCataloguePolicy = "public-job-ad-catalogue";
    public const string PublicJobAdRelatedPolicy = "public-job-ad-related";
    public const string PublicJobAdJuniorItPolicy = "public-job-ad-junior-it";
    public const string MeListReadPolicy = "me-list-read";
    public const string JobAdStatusBatchPolicy = "job-ad-status-batch";
    public const string JobAdMatchBatchPolicy = "job-ad-match-batch";
    public const string MeWritePolicy = "me-write";
    public const string CompanyBrowsePolicy = "company-watch-browse";
    public const string CompanyWatchCriteriaListPolicy = "company-watch-criteria-list";
    public const string CriterionNewAdCountsPolicy = "criterion-new-ad-counts";
    public const string CriterionNewAdsPolicy = "criterion-new-ads";
    public const string CriterionNewAdsSeenPolicy = "criterion-new-ads-seen";
    public const string CriterionCountPreviewPolicy = "criterion-count-preview";
    public const string OccupationDivisionsPolicy = "occupation-divisions";
    public const string OccupationSearchPolicy = "occupation-search";
    public const string FollowSeenMarkPolicy = "follow-seen-mark";
    public const string RecentSearchCapturePolicy = "recent-search-capture";
    public const string CompanyLookupPolicy = "company-lookup";
    public const string ResumeImportPolicy = "resume-import";
    public const string ResumeRenderPolicy = "resume-render";
    public const string ResumeReviewPolicy = "resume-review";
    public const string AdminWritePolicy = "admin-write";
    public const string AdminReadPolicy = "admin-read";
    public const string FeedbackSubmitPolicy = "feedback-submit";
    public const string FeedbackPromptStatePolicy = "feedback-prompt-state";
    public const string NotificationFeedReadPolicy = "notification-feed-read";
    public const string NotificationFeedMarkPolicy = "notification-feed-mark";
    public const string JobAdJuniorItCountPolicy = "job-ad-junior-it-count";
    public const string NotificationFeedMarkThroughPolicy = "notification-feed-mark-through";
    public const string NotificationFeedSettingsPolicy = "notification-feed-settings";
    public const string NotificationFeedDismissThroughPolicy = "notification-feed-dismiss-through";
    public const string ConsentWritePolicy = "consent-write";

    private const string PublicJobAdJuniorItBulkheadPartition = "public-job-ad-junior-it-bulkhead";

    [LoggerMessage(2001, LogLevel.Warning,
        "Rate limit exceeded. Path={Path} Method={Method}")]
    private static partial void LogRateLimitExceeded(
        ILogger logger, string path, string method);

    [LoggerMessage(2002, LogLevel.Warning, "A CV import was turned away: the server's places were taken.")]
    private static partial void LogCvImportCeilingReached(ILogger logger);

    public static IServiceCollection AddJobbliggarenRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var rateLimitOpts = configuration.GetSection(RateLimitingOptions.SectionName)
            .Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            var perUserAndRoute = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                var endpoint = context.GetEndpoint();
                if (endpoint?.Metadata.GetMetadata<HeavyCvWorkMetadata>() is { } heavyCvWork)
                    return HeavyCvRequestsInTurn(context, heavyCvWork);

                return endpoint?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName switch
                {
                    FeedbackSubmitPolicy => RateLimitPartition.GetConcurrencyLimiter("feedback-ingress", _ =>
                        new ConcurrencyLimiterOptions
                        {
                            PermitLimit = 2,
                            QueueLimit = 0,
                        }),
                    PublicJobAdJuniorItPolicy => RateLimitPartition.GetConcurrencyLimiter(
                        PublicJobAdJuniorItBulkheadPartition,
                        _ => RouteBulkheadOptions(rateLimitOpts.PublicJobAdJuniorItBulkhead)),
                    _ => RateLimitPartition.GetNoLimiter("other-endpoints"),
                };
            });
            options.GlobalLimiter = CvImportCeiling.Around(perUserAndRoute, rateLimitOpts.CvImportCeiling);

            // OnRejected — strukturerad warning + Retry-After-header (Sec-Major-3).
            // Loggar inte PII (klient-IP är personuppgift per GDPR Recital 30; email/
            // session är direkt PII). Endpoint + path räcker för incident-respons.
            options.OnRejected = (ctx, _) =>
            {
                var logger = ctx.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("Jobbliggaren.Api.RateLimiting");
                if (CvImportCeiling.Refused(ctx.Lease))
                {
                    LogCvImportCeilingReached(logger);
                    return new ValueTask(CvImportCeiling.Refusal().ExecuteAsync(ctx.HttpContext));
                }

                LogRateLimitExceeded(
                    logger,
                    ctx.HttpContext.Request.Path,
                    ctx.HttpContext.Request.Method);

                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    ctx.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };

            // Partition: UserId (claim "sub"). Skyddar mot kompromettera-session-radera-
            // konto-DoS + power-user resource-DoS. Anonymous → NoLimiter eftersom
            // RequireAuthorization returnerar 401 innan endpoint exekveras (Sec-Minor-1).
            options.AddPolicy(AccountDeletionPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-deletion");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.AccountDeletion.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.AccountDeletion.WindowSeconds),
                        // QueueLimit=0 ger fail-fast 429 — höj inte (DoS-risk via queue-
                        // memory-exhaustion + latency-spike som döljer attack-signal).
                        QueueLimit = 0,
                    });
            });

            // Partition: IP (Connection.RemoteIpAddress). Bromsar registration-spam. Vid prod bakom ALB
            // krävs UseForwardedHeaders så klient-IP plockas från X-Forwarded-For (TD-21 / Sec-Major-1) — annars
            // hamnar alla i samma proxy-IP-bucket och rate-limit blir effektivt no-op.
            options.AddPolicy(AuthWritePolicy, ctx =>
            {
                var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.AuthWrite.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.AuthWrite.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: IP. Mer permissiv än AuthWrite eftersom logout är idempotent
            // och inte öppnar abuse-vektor.
            options.AddPolicy(AuthLoosePolicy, ctx =>
            {
                var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.AuthLoose.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.AuthLoose.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: UserId (claim "sub"). Skyddar list/search-endpoints med
            // wildcard-LIKE-mönster mot multi-query-DoS från komprometterat
            // konto. Auth-gated → anonym fångas av RequireAuthorization
            // (NoLimiter bypass). Per CTO-rond 2026-05-13 F2-P9 + OWASP API4:2023
            // "Unrestricted Resource Consumption". Generisk policy — återanvänds
            // på framtida list/search-endpoints (applications, resumes, etc.)
            // per Martin 2017 §13 REP. 60/min är 6-20x över legit power-user-
            // värde (3-10 req/min vid scroll+filter), revisit-trigger Fas 7+.
            options.AddPolicy(ListReadPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-list-read");

                // TokenBucket (retune 2026-06-24) — REP/CCP-koherens med MeListRead (samma
                // per-user läs-komponent delar failure-ergonomik + Retry-After-kontrakt). Tal oförändrat.
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.ListRead.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.ListRead.PermitLimit / rateLimitOpts.ListRead.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.ListRead.WindowSeconds / (double)rateLimitOpts.ListRead.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad typeahead-policy
            // (ej ListRead-återanvändning) — typeahead = 1 req/keystroke,
            // least common mechanism (Saltzer/Schroeder): strypning av
            // typeahead får inte svälta användarens parallella list/detalj-
            // queries. Auth-gated → anonym fångas av RequireAuthorization
            // (NoLimiter bypass). senior-cto-advisor 2026-05-16 (ADR 0042
            // Beslut C, Batch 5). Parametrar IOptions-bundna (§5.1).
            options.AddPolicy(SuggestPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-suggest");

                // TokenBucket (retune 2026-06-24) — per-user läs-komponent. Tal oförändrat.
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.Suggest.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.Suggest.PermitLimit / rateLimitOpts.Suggest.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.Suggest.WindowSeconds / (double)rateLimitOpts.Suggest.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // #1546 (security-auditor Major 1) — /job-ads/suggest ENSAMT. Den ytan
            // kör sedan arbetsgivar-axeln en %contains% + GROUP BY över job_ads,
            // alltså samma frågeform som /job-ads/employers medvetet ligger på den
            // TYNGRE ListRead-budgeten för. Att låta den ligga kvar på 30/10s hade
            // flyttat den scanen till en lättare budget OCH från per-submit till
            // per-tangenttryckning samtidigt. SuggestPolicy står kvar oförändrad
            // för SavedSearches, som är typeahead-format men inte bär den vikten.
            options.AddPolicy(JobAdSuggestPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-job-ad-suggest");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.JobAdSuggest.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.JobAdSuggest.PermitLimit / rateLimitOpts.JobAdSuggest.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.JobAdSuggest.WindowSeconds / (double)rateLimitOpts.JobAdSuggest.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad taxonomi-policy
            // (ADR 0043 MAP-3, senior-cto-advisor 2026-05-17) — least common
            // mechanism (Saltzer/Schroeder): statisk referensdata-yta delar
            // inte skyddsbudget med list/suggest. Auth-gated → anonym fångas
            // av RequireAuthorization (NoLimiter bypass). Parametrar
            // IOptions-bundna (§5.1). security-auditor BLOCKING verifierar tal.
            options.AddPolicy(TaxonomyReadPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-taxonomy");

                // TokenBucket (retune 2026-06-24) — per-user läs-komponent. Tal oförändrat.
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.TaxonomyRead.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.TaxonomyRead.PermitLimit / rateLimitOpts.TaxonomyRead.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.TaxonomyRead.WindowSeconds / (double)rateLimitOpts.TaxonomyRead.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad facet-counts-policy
            // (ADR 0067 Beslut 4 Fas E2c, senior-cto-advisor VAL 1 2026-06-11) —
            // least common mechanism (Saltzer/Schroeder): facet-ytan är
            // client-side debounce-burst (Ort-popovern ×2 parallella requests)
            // och får inte dela budget med ListRead-RSC-refetcharna — delad
            // budget hade strypt LISTAN av sin egen dekoration (bulkhead,
            // Nygard). Auth-gated → anonym fångas av RequireAuthorization
            // (NoLimiter bypass). Parametrar IOptions-bundna (§5.1).
            // security-auditor BLOCKING verifierar tal (riktvärde 30/10s).
            options.AddPolicy(FacetCountsPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-facet-counts");

                // TokenBucket (retune 2026-06-24) — per-user läs-komponent. Tal oförändrat.
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.FacetCounts.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.FacetCounts.PermitLimit / rateLimitOpts.FacetCounts.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.FacetCounts.WindowSeconds / (double)rateLimitOpts.FacetCounts.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Epik #526 (ADR 0089) — dedikerad bucket för
            // live sök-preview-räknaren i matchnings-setup-modalen. Samma debounce-burst-profil
            // som FacetCounts (~1 req/400 ms klient-debounce) → egen budget (least common
            // mechanism / bulkhead, Nygard): en redigerings-burst i setup-modalen får inte svälta
            // MeListRead som /oversikt redan fläktar ut ~7×. TokenBucket (ej SlidingWindow —
            // populerar inte Retry-After; security-auditor BLOCKING 2026-06-24), QueueLimit=0
            // (kö = memory-DoS). Auth-gated → anonym fångas av RequireAuthorization (NoLimiter
            // bypass). Parametrar IOptions-bundna. security-auditor BLOCKING verifierar tal
            // (riktvärde 30/10s, symmetri med FacetCounts).
            options.AddPolicy(MatchCountPreviewPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-match-count-preview");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.MatchCountPreview.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.MatchCountPreview.PermitLimit / rateLimitOpts.MatchCountPreview.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.MatchCountPreview.WindowSeconds / (double)rateLimitOpts.MatchCountPreview.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: IP. Dedikerad policy för publik anonym landing-stats
            // (GET /api/v1/landing/stats) — ADR 0064. Återanvänder INTE
            // ListReadPolicy som NoLimiter:ar anonyma (auth-gated semantik); mixar
            // inte UserId-semantik med IP-semantik (Saltzer/Schroeder least common
            // mechanism — anonym DoS-yta får inte dela skyddsbudget med autentiserad
            // list-yta). senior-cto-advisor 2026-05-23 (agentId a1da26dc2029a5def).
            // 60/min/IP är generöst för aggressiv prefetch + multi-tab, stramt nog
            // för att stoppa hammering. Bakom ALB kräver UseForwardedHeaders satt
            // (Sec-Major-1) annars hamnar alla i samma proxy-IP-bucket.
            options.AddPolicy(LandingPublicReadPolicy, ctx =>
            {
                var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.LandingPublicRead.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.LandingPublicRead.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: IP. #483 Low — anonymous health endpoints /api/live + /api/ready. Own
            // policy (least common mechanism, Saltzer/Schroeder): an anonymous DoS surface — and
            // /api/ready amplifies each hit into a Postgres CanConnect + two Redis PINGs — must not share
            // a budget with LandingPublicRead. FixedWindow mirrors LandingPublicRead (anonymous
            // public read); generous limit so ALB/orchestrator probes are never throttled while a
            // flood is capped (see RateLimitingOptions.HealthCheck). Behind ALB requires
            // UseForwardedHeaders (Sec-Major-1). QueueLimit=0 (a queue is itself a memory-DoS).
            options.AddPolicy(HealthCheckPolicy, ctx =>
            {
                var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.HealthCheck.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.HealthCheck.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: IP. The anonymous job-ad detail (ADR 0160). Its own budget, never a
            // per-user policy's: those give an anonymous caller NoLimiter. The client IP is real only
            // when the caller relays the trusted X-Forwarded-For; without it every call shares the
            // web container's bucket. TokenBucket so a crawler that honours Retry-After recovers
            // softly. The limit protects availability, not confidentiality.
            AddIpTokenBucketPolicy(options, PublicJobAdReadPolicy, rateLimitOpts.PublicJobAdRead);

            // Partition: IP. The job sitemap's parts (ADR 0174), its own budget beside the detail's so a crawler
            // reading the sitemap cannot drain the page budget, or the reverse. The web relays the crawler's address
            // on every call, so the bucket is per crawler. The endpoint does no I/O: the limit protects bandwidth and
            // CPU, not the database.
            AddIpTokenBucketPolicy(options, PublicJobAdListedIdsPolicy, rateLimitOpts.PublicJobAdListedIds);

            // Partition: IP. The public catalogue's pages (ADR 0176), its own budget beside the detail's and the
            // sitemap's, so a crawler walking the catalogue cannot drain the job pages' budget, or the reverse. Each
            // call reads at most a page of rows by primary key; the limit protects availability, not confidentiality.
            AddIpTokenBucketPolicy(options, PublicJobAdCataloguePolicy, rateLimitOpts.PublicJobAdCatalogue);

            // Partition: IP. The related ads under a public job page (ADR 0182), its own budget beside the detail's, so
            // the section can never starve the ad itself (least common mechanism). The page calls it once per view
            // against the detail's two calls, so the detail budget binds first. Each call is a primary-key read and one
            // group's indexed read; the limit protects availability, not
            // confidentiality.
            AddIpTokenBucketPolicy(options, PublicJobAdRelatedPolicy, rateLimitOpts.PublicJobAdRelated);

            // Partition: IP. The open junior IT list (ADR 0186), its own budget, so a visitor paging through it cannot
            // drain the job pages' budget, or the reverse. The limit protects availability, not confidentiality; the
            // numbers, their derivation and the route's bulkhead in the global limiter live in RateLimitingOptions, and
            // only there.
            AddIpTokenBucketPolicy(options, PublicJobAdJuniorItPolicy, rateLimitOpts.PublicJobAdJuniorIt);

            // Partition: IP. The public job market figures and their CSV files (ADR 0212), their own budget, so a reader
            // downloading them cannot drain the job pages' budget, or the reverse. Each call is one read from memory; the limit
            // protects availability, not confidentiality.
            AddIpTokenBucketPolicy(options, InsightsPublicReadPolicy, rateLimitOpts.InsightsPublicRead);

            // Partition: UserId (claim "sub"). Auth-gated GET-ytor under /me/* +
            // /applications/pipeline + /resumes (Pre-4 STEG 5, TD-92). Egen policy
            // (ej ListRead-återanvändning) — /oversikt avfyrar 6 parallella BE-anrop
            // (Promise.all) per sidladdning mot tyngre objekt-grafer → 6× amplifiering
            // får en egen, snävare budget och svälter inte den publika sök-listan
            // (bulkhead, Nygard; OWASP API4:2023). Auth-gated → anonym fångas av
            // RequireAuthorization (NoLimiter bypass). dotnet-architect + senior-cto-
            // advisor 2026-06-14. Parametrar IOptions-bundna (§5.1). security-auditor
            // BLOCKING verifierar tal (riktvärde 40/min).
            options.AddPolicy(MeListReadPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-me-list-read");

                // TokenBucket (retune 2026-06-24): mjuk recovery (tokens återfylls per
                // period → ~Window/Segments väntan i stället för FixedWindows hel-fönster-bann)
                // OCH populerar Retry-After rent — .NET:s SlidingWindow gör INTE det
                // (security-auditor BLOCKING-empiri 2026-06-24; CTO-förauktoriserad fallback).
                // QueueLimit=0 kvar (kö = memory-DoS). Partition/anon-bypass oförändrad.
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.MeListRead.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.MeListRead.PermitLimit / rateLimitOpts.MeListRead.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.MeListRead.WindowSeconds / (double)rateLimitOpts.MeListRead.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #1666 — the notification bell's background poll, its own
            // bucket (RateLimitingOptions.NotificationFeedRead carries the derivation). Auth-gated →
            // anonymous is caught by RequireAuthorization (NoLimiter bypass). TokenBucket, QueueLimit=0.
            options.AddPolicy(NotificationFeedReadPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-notification-feed-read", rateLimitOpts.NotificationFeedRead));

            // Partition: UserId (claim "sub"). #2130 - the notification bell's per-row marks (a click on a row, and its X),
            // their own bucket (RateLimitingOptions.NotificationFeedMark carries the derivation); "Markera alla som lästa"
            // has its own since #1663 PR 3 (NotificationFeedMarkThroughPolicy). Auth-gated -> anonymous is caught by RequireAuthorization (NoLimiter bypass).
            // TokenBucket, QueueLimit=0. Never MeWrite (a withdrawal of a consent must not meet a 429 caused by
            // clicking through notifications, Art. 7(3)) and never FollowSeenMark (that one is filled by every ad open).
            options.AddPolicy(NotificationFeedMarkPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-notification-feed-mark");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.NotificationFeedMark.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.NotificationFeedMark.PermitLimit / rateLimitOpts.NotificationFeedMark.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.NotificationFeedMark.WindowSeconds / (double)rateLimitOpts.NotificationFeedMark.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #560 PR-3 (CTO Fork G4) — dedikerad bucket för
            // register-browsen, husets tyngsta läsning. Aldrig fold-in i MeListRead (bulkhead — en
            // scan-burst får inte svälta /oversikts ~7-anrops-fan-out). TokenBucket (#875 villkor 3:
            // populerar Retry-After; SlidingWindow gör inte det), QueueLimit=0 (kö = memory-DoS).
            // Auth-gated → anonym fångas av RequireAuthorization (NoLimiter bypass). Parametrar
            // IOptions-bundna (§5.1).
            // ⚠ TALET, HUR MÅNGA RUTTER SOM DELAR HINKEN OCH HUR MAN RÄKNAR OM DET STÅR I
            // RateLimitingOptions.CompanyBrowse — och bara där. Den här kommentaren upprepade det
            // (#1654), och hann bli falsk. Två hem för samma tal är hur det går till.
            options.AddPolicy(CompanyBrowsePolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-company-watch-browse");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.CompanyBrowse.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.CompanyBrowse.PermitLimit / rateLimitOpts.CompanyBrowse.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.CompanyBrowse.WindowSeconds / (double)rateLimitOpts.CompanyBrowse.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #1681 del 2 (ADR 0139) — GET /me/company-watch-criteria
            // fick en EGEN hink 2026-09-07 (security-auditor rekommenderade, Klas beslutade): den
            // lämnade MeListRead därför att dess per-request-BACKENDKOSTNAD inte längre liknar något
            // annat i den hinken. Ingen ratchet gjordes på MeListRead — en egen policy sänker inget
            // någon redan har (least common mechanism; bulkhead). TokenBucket (populerar Retry-After;
            // SlidingWindow gör det inte), QueueLimit=0. Auth-gated → anonym NoLimiter-bypass.
            // Parametrar IOptions-bundna (§5.1).
            // ⚠ TALET, DESS HÄRLEDNING (båda halvorna) OCH DESS OMRÄKNINGSTRIGGER STÅR I
            // RateLimitingOptions.CompanyWatchCriteriaList — och bara där. CompanyBrowse-kommentaren
            // intill upprepade en gång sitt eget tal och hann bli falsk (#1654); två hem för samma
            // tal är hur det går till.
            options.AddPolicy(CompanyWatchCriteriaListPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-company-watch-criteria-list");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.CompanyWatchCriteriaList.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.CompanyWatchCriteriaList.PermitLimit / rateLimitOpts.CompanyWatchCriteriaList.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.CompanyWatchCriteriaList.WindowSeconds / (double)rateLimitOpts.CompanyWatchCriteriaList.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #560 PR-3 (CTO Fork G3) — kriterie-pickerns live
            // magnitud-preview, FacetCounts/MatchCountPreview-FAMILJEN (samma debounce-burst-
            // profil, samma tal 30/10s) men EGEN bucket: annan dialog på annan sida, och delad
            // budget hade låtit den ena preview-ytan svälta den andra (bulkhead — samma skäl
            // MatchCountPreview inte återanvände FacetCounts). TokenBucket, QueueLimit=0.
            // Auth-gated → anonym NoLimiter-bypass. security-auditor BLOCKING verifierar tal.
            options.AddPolicy(CriterionCountPreviewPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-criterion-count-preview");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.CriterionCountPreview.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.CriterionCountPreview.PermitLimit / rateLimitOpts.CriterionCountPreview.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.CriterionCountPreview.WindowSeconds / (double)rateLimitOpts.CriterionCountPreview.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #1682 — the bransch picker's occupation block, the
            // picker's SECOND live read beside preview-count: same debounce-burst profile, same
            // 30/10 s, and its OWN bucket for the same bulkhead reason (the derivation and the numbers
            // are in RateLimitingOptions.OccupationDivisions). TokenBucket, QueueLimit=0. Auth-gated →
            // anonym NoLimiter-bypass. security-auditor BLOCKING verifierar tal.
            options.AddPolicy(OccupationDivisionsPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-occupation-divisions");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.OccupationDivisions.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.OccupationDivisions.PermitLimit / rateLimitOpts.OccupationDivisions.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.OccupationDivisions.WindowSeconds / (double)rateLimitOpts.OccupationDivisions.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). #2198 — the occupation pickers' free-text search, its
            // OWN bucket (the derivation and the numbers are in RateLimitingOptions.OccupationSearch).
            // TokenBucket, QueueLimit=0. Auth-gated → anonym NoLimiter-bypass, which
            // RequireAuthorization and the query's IAuthenticatedRequest make unreachable.
            options.AddPolicy(OccupationSearchPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-occupation-search");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.OccupationSearch.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.OccupationSearch.PermitLimit / rateLimitOpts.OccupationSearch.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.OccupationSearch.WindowSeconds / (double)rateLimitOpts.OccupationSearch.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // DUAL partition: sub närvarande → user:-bucket, annars → ip:-bucket.
            // POST /me/job-ad-status (ADR 0063 per-user-overlay-batch, Pre-4 STEG 5,
            // TD-87) är anonym-tolerant (INTE RequireAuthorization-gated — handler
            // returnerar tom DTO utan UserId), så den vanliga UserId→NoLimiter-bypassen
            // hade lämnat ytan helt oskyddad mot anonym batch-enumeration/DoS. ip:-
            // fallbacken är därför TD-87:s bärande skyddsegenskap. Prefixen user:/ip:
            // håller de två partition-rummen disjunkta (en sub kan aldrig kollidera
            // med en IP-sträng). Bakom reverse-proxy kräver ip:-grenen
            // UseForwardedHeaders (redan wired, Program.cs) annars hamnar alla i
            // proxy-IP-bucketen. senior-cto-advisor 2026-06-14 Beslut B (60/min,
            // speglar LandingPublicRead). security-auditor BLOCKING verifierar tal.
            options.AddPolicy(JobAdStatusBatchPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var partitionKey = string.IsNullOrEmpty(userId)
                    ? $"ip:{ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}"
                    : $"user:{userId}";

                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.JobAdStatusBatch.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.JobAdStatusBatch.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // DUAL partition (parity JobAdStatusBatch): sub närvarande → user:-bucket,
            // annars → ip:-bucket. POST /me/job-ad-match-tags (F4-13 page-scoped match-tag
            // batch-overlay, ADR 0076 Decision 5) är anonym-tolerant (INTE
            // RequireAuthorization-gated — handler returnerar tom map utan UserId), så den
            // vanliga UserId→NoLimiter-bypassen hade lämnat ytan oskyddad mot anonym
            // batch-enumeration/DoS; ip:-fallbacken är det bärande skyddet. EGEN policy
            // (ej JobAdStatusBatch-återanvändning) — en /jobb-render avfyrar BÅDA overlay-
            // anropen, så en delad bucket hade låtit det ena svälta det andra (bulkhead,
            // Nygard). 60/min speglar JobAdStatusBatch/LandingPublicRead. Bakom
            // reverse-proxy kräver ip:-grenen UseForwardedHeaders (redan wired,
            // Program.cs). security-auditor BLOCKING verifierar talet.
            options.AddPolicy(JobAdMatchBatchPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var partitionKey = string.IsNullOrEmpty(userId)
                    ? $"ip:{ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}"
                    : $"user:{userId}";

                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.JobAdMatchBatch.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.JobAdMatchBatch.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: UserId (claim "sub"). Användarägda /me/*-mutationer
            // (saved-job-ads POST/DELETE, recent-searches DELETE) (Pre-4 STEG 5,
            // TD-87). Egen policy (ej AuthWrite-återanvändning) — AuthWrite är
            // IP-partitionerad för anonym login/register-spam; återanvändning hade
            // läckt IP-axel in på auth-gated användarägd yta och straffat NAT/CGN
            // (Saltzer/Schroeder). Konsistent med AccountDeletion (UserId-partitionerad
            // skriv-policy). Egen budget (ej fold-in i MeListRead) så en läs-burst
            // inte svälter en mutation (bulkhead, Nygard). Auth-gated → anonym fångas
            // av RequireAuthorization (NoLimiter bypass). senior-cto-advisor 2026-06-14
            // Beslut A1. security-auditor BLOCKING verifierar tal (riktvärde 30/min).
            //
            // IF YOU EVER MOVE THIS AXIS TO THE CLIENT IP, read ForwardedHeadersConfig first.
            // The seen-marking writes behind this policy are reached from Next
            // `after()` callbacks registered in the RENDER phase, and such
            // a callback cannot read
            // `headers()` at all (Next E839) — so no X-Forwarded-For arrives and an IP
            // partition would collapse those requests into the web container. Harmless while
            // the axis is `sub`; it is the trigger that makes it stop being harmless (#1202).
            options.AddPolicy(MeWritePolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-me-write");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.MeWrite.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.MeWrite.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad follow-seen-mark-policy (#453) — ej
            // MeWrite-återanvändning: least common mechanism (Saltzer/Schroeder) + bulkhead (Nygard).
            // POST /me/company-watches/ad-hits/{jobAdId}/seen AUTO-avfyras server-side vid VARJE
            // ad-detalj-open (RSC Promise.all, full + modal) — materiellt högre frekvens än någon
            // genuin mutation. En delad MeWrite-bucket hade låtit den auto-avfyrade seen-marken svälta
            // användarens deliberata Spara/Följ på samma yta (falsk paritet med markMatchesSeen som
            // avfyras sällan). Egen bucket → kan varken svälta eller svältas av genuina writes. Auth-
            // gated → anonym fångas av RequireAuthorization (NoLimiter bypass). senior-cto-advisor
            // 2026-07-02 (b), riktvärde 60/min; security-auditor verifierar (BLOCKING). IOptions (§5.1).
            // SAME WARNING AS MeWritePolicy ABOVE, and this is the likelier one to be tempted:
            // this policy exists because the write AUTO-fires on every ad-detail open, which is
            // exactly the profile that invites a client-IP axis. It cannot have one. The write is
            // reached from a Next `after()` callback registered in the RENDER phase, which cannot
            // read `headers()` at all (Next E839), so no X-Forwarded-For arrives and an IP
            // partition would collapse every such request into the web container (#1202).
            options.AddPolicy(FollowSeenMarkPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-follow-seen-mark");

                // TokenBucket (ej FixedWindow) — en högfrekvent auto-fire passar droppvis återfyllnad
                // (mjuk kontinuerlig recovery + rent Retry-After) bättre än FixedWindows hel-fönster-
                // bann som klustrar 429:or vid en ad-open-burst. QueueLimit=0 kvar (kö = memory-DoS).
                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.FollowSeenMark.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.FollowSeenMark.PermitLimit / rateLimitOpts.FollowSeenMark.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.FollowSeenMark.WindowSeconds / (double)rateLimitOpts.FollowSeenMark.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // #2285 — POST /api/v1/me/recent-searches, the one way a search reaches recent searches. Its own bucket
            // (security-auditor, #2285 plan read): not ListRead, since every deliberate search already spends a list
            // token, and not MeWrite, since a run of chip clicks would starve the user's Spara, Följ and Ta bort.
            // Partitioned by user like MeWrite, for the reason that policy gives.
            options.AddPolicy(RecentSearchCapturePolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-recent-search-capture");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.RecentSearchCapture.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.RecentSearchCapture.PermitLimit / rateLimitOpts.RecentSearchCapture.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.RecentSearchCapture.WindowSeconds / (double)rateLimitOpts.RecentSearchCapture.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // #454 (ADR 0089 D7) — POST /api/v1/companies/lookup. Egen policy (least common
            // mechanism + bulkhead): varje lookup-miss är en potentiell UPPSTRÖMS-kostnad (SCB-
            // anrop när den riktiga adaptern aktiveras; 10 anrop/10 s per API-Id) och delar
            // därför inte budget med lätta lokala läsningar. TokenBucket per UserId (droppvis
            // återfyllnad + rent Retry-After), QueueLimit=0 (kö = memory-DoS; en människa skriver
            // en handfull uppslag). Anonym → NoLimiter (RequireAuthorization → 401 före endpoint).
            // 12/min = CTO-riktvärdet (10–15/min-spann, 2026-07-02); security-auditor verifierar
            // (BLOCKING). OBS per-user-taket skyddar INTE process-wide-SCB-budgeten — separat
            // process-wide-limiter följer med SCB-aktiverings-PR:en. IOptions-bundna (§5.1).
            options.AddPolicy(CompanyLookupPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-company-lookup");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.CompanyLookup.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.CompanyLookup.PermitLimit / rateLimitOpts.CompanyLookup.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.CompanyLookup.WindowSeconds / (double)rateLimitOpts.CompanyLookup.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad CV-upload-policy (ej MeWrite-
            // återanvändning) — least common mechanism (Saltzer/Schroeder) + bulkhead
            // (Nygard): en 11 MiB-buffrande + parse-tung upload delar inte budget med
            // lättviktiga /me-mutationer (330 MiB/min vid MeWrite-återbruk → svält av
            // spara/ta-bort). Auth-gated → anonym fångas av RequireAuthorization
            // (NoLimiter bypass). senior-cto-advisor 2026-06-16 (B1a), riktvärde 5/min;
            // security-auditor verifierar (BLOCKING). Parametrar IOptions-bundna (§5.1).
            options.AddPolicy(ResumeImportPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-resume-import");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.ResumeImport.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.ResumeImport.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // #1979 — feedback submissions, per UserId. Its own bucket: a submission is a write that
            // queues a mail to the operator, so a flood is capped here rather than in his inbox.
            options.AddPolicy(FeedbackSubmitPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-feedback-submit");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.FeedbackSubmit.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.FeedbackSubmit.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // #1979 — the prompt state a product page reads on render, per UserId. A token bucket like
            // MeListRead, apart from it so page renders and list reads never starve each other.
            options.AddPolicy(FeedbackPromptStatePolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-feedback-prompt-state");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.FeedbackPromptState.PermitLimit,
                        TokensPerPeriod = Math.Max(1,
                            rateLimitOpts.FeedbackPromptState.PermitLimit / rateLimitOpts.FeedbackPromptState.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.FeedbackPromptState.WindowSeconds
                            / (double)rateLimitOpts.FeedbackPromptState.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // Partition: UserId (claim "sub"). Dedikerad CV-render-policy (ej MeListRead-
            // återanvändning) — least common mechanism (Saltzer/Schroeder) + bulkhead (Nygard):
            // QuestPDF-generering + dubbel DEK-decrypt är CPU+krypto-tungt och delar inte budget
            // med de lätta läsningarna (/improvements retirerad, ADR 0112; 40 renders/min
            // hade kunnat svälta MeListRead som gatar /oversikt + /resumes). Auth-gated → anonym fångas av
            // RequireAuthorization (NoLimiter bypass). senior-cto-advisor 2026-06-16 (B2),
            // riktvärde 8/min; security-auditor verifierar (BLOCKING). Parametrar IOptions (§5.1).
            options.AddPolicy(ResumeRenderPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-resume-render");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.ResumeRender.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.ResumeRender.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // #2535 — the CV review, per UserId, on the uploaded and the saved CV, and the section suggestions
            // of an uploaded CV (#2538). Its own bucket: these read the whole CV on every call, which
            // MeListRead's light reads do not.
            options.AddPolicy(ResumeReviewPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-resume-review");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.ResumeReview.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.ResumeReview.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // Admin operator mutations under /api/v1/admin/jobs (trigger/retry, #204 /
            // TD-83 PR2; absorbs TD-52/TD-98). Partition: UserId (claim "sub"); anonymous
            // → NoLimiter (admin group is RequireAuthorization-gated → 401 before endpoint).
            // FixedWindow write policy (parity with AccountDeletion/MeWrite), QueueLimit=0.
            // The limit ships WITH the first admin write surface — a compromised admin
            // session could otherwise loop triggers / fan out heavy PII jobs.
            options.AddPolicy(AdminWritePolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-admin-write");

                return RateLimitPartition.GetFixedWindowLimiter(userId, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = rateLimitOpts.AdminWrite.PermitLimit,
                        Window = TimeSpan.FromSeconds(rateLimitOpts.AdminWrite.WindowSeconds),
                        QueueLimit = 0,
                    });
            });

            // #1974 (ADR 0151) — the admin account directory's reads. Partition: UserId (claim "sub");
            // anonymous → NoLimiter, because the admin group answers 401 before the endpoint. TokenBucket, so
            // a 429 carries Retry-After; QueueLimit 0. The numbers live in RateLimitingOptions.AdminRead.
            options.AddPolicy(AdminReadPolicy, ctx =>
            {
                var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (string.IsNullOrEmpty(userId))
                    return RateLimitPartition.GetNoLimiter("anonymous-admin-read");

                return RateLimitPartition.GetTokenBucketLimiter(userId, _ =>
                    new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = rateLimitOpts.AdminRead.PermitLimit,
                        TokensPerPeriod = Math.Max(1, rateLimitOpts.AdminRead.PermitLimit / rateLimitOpts.AdminRead.SegmentsPerWindow),
                        ReplenishmentPeriod = TimeSpan.FromSeconds(
                            rateLimitOpts.AdminRead.WindowSeconds / (double)rateLimitOpts.AdminRead.SegmentsPerWindow),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    });
            });

            // ADR 0175 D7 (#1663 PR 2) — the Branschbevakning count, page and seen write. Each its own bucket,
            // partitioned by UserId (claim "sub"); anonymous → NoLimiter, the group answers 401 first. TokenBucket,
            // QueueLimit 0. The numbers and their derivation live in RateLimitingOptions, and only there.
            // THE SEEN POST CANNOT BE PARTITIONED BY CLIENT IP, for the reason MeWritePolicy gives: it is sent from
            // a Next `after()` callback registered in the render phase, which carries no X-Forwarded-For (#1202).
            options.AddPolicy(CriterionNewAdCountsPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-criterion-new-ad-counts", rateLimitOpts.CriterionNewAdCounts));
            options.AddPolicy(CriterionNewAdsPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-criterion-new-ads", rateLimitOpts.CriterionNewAds));
            options.AddPolicy(CriterionNewAdsSeenPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-criterion-new-ads-seen", rateLimitOpts.CriterionNewAdsSeen));

            // ADR 0188 (#2265) — the junior quick link's count in the /jobb hero. Its own bucket, partitioned by
            // UserId (claim "sub"); anonymous → NoLimiter, the group answers 401 first. The numbers and their
            // derivation live in RateLimitingOptions, and only there.
            options.AddPolicy(JobAdJuniorItCountPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-job-ad-junior-it-count", rateLimitOpts.JobAdJuniorItCount));

            // #1663 PR 3 — the bell's "Markera alla", apart from the per-row marks (RateLimitingOptions.NotificationFeedMarkThrough).
            options.AddPolicy(NotificationFeedMarkThroughPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-notification-feed-mark-through", rateLimitOpts.NotificationFeedMarkThrough));

            // #2402 — the bell's five switches, apart from me-write (RateLimitingOptions.NotificationFeedSettings), and its
            // "Rensa alla", apart from every other mark (RateLimitingOptions.NotificationFeedDismissThrough).
            options.AddPolicy(NotificationFeedSettingsPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-notification-feed-settings", rateLimitOpts.NotificationFeedSettings));
            options.AddPolicy(NotificationFeedDismissThroughPolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-notification-feed-dismiss-through", rateLimitOpts.NotificationFeedDismissThrough));

            // #2413 — the three consent writes, apart from me-write and from every other write
            // (RateLimitingOptions.ConsentWrite).
            options.AddPolicy(ConsentWritePolicy, ctx =>
                PerUserTokenBucket(ctx, "anonymous-consent-write", rateLimitOpts.ConsentWrite));
        });

        return services;
    }

    private static RateLimitPartition<string> PerUserTokenBucket(
        HttpContext ctx, string anonymousPartition, RateLimitingOptions.PolicyOptions policy)
    {
        var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (string.IsNullOrEmpty(userId))
            return RateLimitPartition.GetNoLimiter(anonymousPartition);

        return RateLimitPartition.GetTokenBucketLimiter(userId, _ => PerUserTokenBucketOptions(policy));
    }

    // #2535, #2538: one user's heavy CV requests run one after the other, so together they use one processor
    // core and the memory of one request at most.
    // The rest wait in turn. The browser fetches the linked reviews of the CV list ahead of a click, several
    // at once and in every open tab, and none of that may be refused. A waiting request has read no body.
    private static RateLimitPartition<string> HeavyCvRequestsInTurn(HttpContext ctx, HeavyCvWorkMetadata work)
    {
        var userId = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (string.IsNullOrEmpty(userId))
            return RateLimitPartition.GetNoLimiter("anonymous-heavy-cv-work");

        return RateLimitPartition.GetConcurrencyLimiter($"{work.Line}:{userId}", _ =>
            new ConcurrencyLimiterOptions
            {
                PermitLimit = work.AtOnce,
                QueueLimit = HeavyCvRequestsWaitingPerUser,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            });
    }

    internal const int HeavyCvRequestsWaitingPerUser = 16;

    internal static ConcurrencyLimiterOptions RouteBulkheadOptions(RateLimitingOptions.ConcurrencyPolicyOptions policy) =>
        new()
        {
            PermitLimit = policy.PermitLimit,
            QueueLimit = 0,
        };

    internal static TokenBucketRateLimiterOptions PerUserTokenBucketOptions(RateLimitingOptions.PolicyOptions policy) =>
        new()
        {
            TokenLimit = policy.PermitLimit,
            TokensPerPeriod = Math.Max(1, policy.PermitLimit / policy.SegmentsPerWindow),
            ReplenishmentPeriod = TimeSpan.FromSeconds(policy.WindowSeconds / (double)policy.SegmentsPerWindow),
            QueueLimit = 0,
            AutoReplenishment = true,
        };

    /// <summary>
    /// The anonymous public job-ad reads' shared mechanism (ADR 0160 D5, ADR 0174 D5, ADR 0176, ADR 0182): a
    /// TokenBucket per client IP, refilled in <see cref="RateLimitingOptions.PolicyOptions.SegmentsPerWindow"/> slices
    /// so a crawler that honours Retry-After recovers softly, with no queue. Never a per-user partition, which would
    /// give an anonymous caller NoLimiter. The IP is real only behind the trusted X-Forwarded-For; if the apex ever
    /// gets an AAAA record, the partition becomes the /64 here, once, for every surface that uses it.
    /// </summary>
    private static void AddIpTokenBucketPolicy(
        RateLimiterOptions options, string policyName, RateLimitingOptions.PolicyOptions budget)
    {
        options.AddPolicy(policyName, ctx =>
        {
            var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
            return RateLimitPartition.GetTokenBucketLimiter(ip, _ =>
                new TokenBucketRateLimiterOptions
                {
                    TokenLimit = budget.PermitLimit,
                    TokensPerPeriod = Math.Max(1, budget.PermitLimit / budget.SegmentsPerWindow),
                    ReplenishmentPeriod = TimeSpan.FromSeconds(budget.WindowSeconds / (double)budget.SegmentsPerWindow),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
        });
    }
}
