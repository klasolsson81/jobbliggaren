using System.Security.Cryptography;
using System.Text.Json;
using Jobbliggaren.Api.RateLimiting;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Commands.CreateJobAd;
using Jobbliggaren.Application.JobAds.Queries.DisambiguateEmployers;
using Jobbliggaren.Application.JobAds.Queries.GetFacetCounts;
using Jobbliggaren.Application.JobAds.Queries.GetJobAd;
using Jobbliggaren.Application.JobAds.Queries.GetJuniorItJobAdCount;
using Jobbliggaren.Application.JobAds.Queries.GetRemoteAdCount;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Application.JobAds.Queries.ListJobAds;
using Jobbliggaren.Application.JobAds.Queries.SearchOccupations;
using Jobbliggaren.Application.JobAds.Queries.SuggestJobAdTerms;
using Jobbliggaren.Application.Matching.Grading;
using Jobbliggaren.Application.Matching.Queries.ResolveSkillLabels;
using Jobbliggaren.Application.Matching.Queries.SearchSkills;
using Jobbliggaren.Domain.JobAds;
using Mediator;

namespace Jobbliggaren.Api.Endpoints;

public static class JobAdsEndpoints
{
    public static void MapJobAdsEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth-gated by design. The anonymous catalogue is a separate surface (ADR 0176, PublicJobAdsEndpoints).
        var group = app.MapGroup("/api/v1/job-ads")
            .WithTags("JobAds")
            .RequireAuthorization();

        // GET routes (list + by-id) skyddas med ListReadPolicy mot multi-query-
        // DoS från komprometterat konto via wildcard-LIKE-pattern (?q=%term%).
        // POST nedan har inte denna policy — admin-flöde med egen yta.
        // Per CTO-rond 2026-05-13 F2-P9 + security-auditor Major-fynd.
        group.MapGet("/", async (
            IMediator mediator,
            int page = 1,
            int pageSize = 20,
            // F4-14 (ADR 0076) — read-side sort-ytan binds case-insensitivt per
            // namn till ListJobAdsSort (5 rena + MatchDesc = "Sortera efter
            // matchning"). Domän-enumen JobAdSortBy hålls match-ren; query:n
            // härleder SortBy/SortByMatch. Validatorn IsInEnum() stoppar
            // out-of-range numeriska värden med rent 400.
            ListJobAdsSort sortBy = ListJobAdsSort.PublishedAtDesc,
            // ADR 0042 Beslut B — multi: upprepad query-string binds av
            // ASP.NET Core minimal API till string[].
            // ADR 0067 — dimensioner: ?occupationGroup= (ssyk-level-4/
            // yrkesgrupp, primärt yrke-filter) + ?municipality= (kommun) +
            // ?region=. Fas C2 (CTO-dom (e)): ?ssyk=-paramen BORTTAGEN —
            // obunden query-param ignoreras (200 OK, inget filter) tills
            // Fas E byter FE-picker till ?occupationGroup=.
            string[]? occupationGroup = null,
            string[]? municipality = null,
            string[]? region = null,
            // ADR 0067 Beslut 6 (Fas B2) — Klass 2: ?employmentType= (anställnings-
            // form) + ?worktimeExtent= (omfattning). Ortogonala IN-filter; upprepad
            // query-string binds till string[] (samma som dims ovan).
            string[]? employmentType = null,
            string[]? worktimeExtent = null,
            // #311 D6 (ADR 0087) — arbetsgivar-facet: ?employer=<org.nr> (den
            // KANONISKA arbetsgivar-nyckeln). Ortogonalt IN-filter; upprepad
            // query-string binds till string[] (samma som dims ovan). org.nr är
            // INPUT — det ekas aldrig tillbaka (JobAdDto bär ingen org.nr). org.nr-
            // SURFANDE (disambiguerings-listan) + personnummer-guarden är sekvenserad
            // till PR-2b med #408 FE-konsumenten (CTO-bind 2026-06-30).
            string[]? employer = null,
            string? q = null,
            // #551 PR-B D5 — den boolska distans/remote-facetten (unionas med kommun/län i
            // ApplyFilter). ASP.NET bool-binding kräver ?remote=true (INTE "on"/"1"); FE (PR-C)
            // mappar den svenska rutt-flaggan ?distans=on → ?remote=true. Persistensen deferrad
            // (se ListJobAdsQuery.Remote).
            bool remote = false,
            // ADR 0079 STEG 5 — grad-filtret ("Matchning"-toggeln). Upprepad query-
            // string ?matchGrades=Strong&matchGrades=Good binds till MatchGrade[] per
            // NAMN (enum serialiseras by-name; ej svenska, ej komma-separerat — wire-
            // stabilt, i18n bor aldrig i URL:en). Ogiltigt namn → 400 vid binding;
            // Topp → bunden men avvisas av validatorn (G3-OPT-A). Runtime-kontext —
            // ingår EJ i filter-identiteten/recent-search-hashen.
            MatchGrade[]? matchGrades = null,
            // #300 PR-5a (ADR 0084 §A) — "Visa relaterade också"-toggeln. ?includeRelated=true
            // breddar yrkes-gaten exakt → exakt ∪ related så ett Related-grad-filter / match-sort
            // rankar related-annonser på Related-rungen. Runtime-kontext (paritet matchGrades):
            // ingår EJ i filter-identiteten/recent-search. Default false = beteende-inert. FE
            // (PR-5b) mappar det publika ?relaterade=on hit.
            bool includeRelated = false,
            // #383 (CTO-bind cto-7f3a9c2e1b4d8a6f, Approach B) — status-facetterna
            // (sparade/ansökta/dölj ansökta). Per-användar runtime-kontext (paritet
            // matchGrades/includeRelated): ingår EJ i filter-identiteten/recent-search.
            // savedOnly ∨ appliedOnly = OR (union); appliedOnly ∧ hideApplied → 400
            // (validator-mutex). Default false = ingen status-gallring. ASP.NET bool-
            // binding tar "true" (ej "1"); FE skickar "true". FE mappar de svenska
            // rutt-värdena ?sparade=on/?ansokta=on/?doljAnsokta=on hit.
            bool savedOnly = false,
            bool appliedOnly = false,
            bool hideApplied = false,
            // #419 punkt 1 (CTO Approach A) — "Visa bara matchade": ?onlyMatched=true visar
            // ENDAST annonser med en positiv matchningsgrad för användaren (rank > 0).
            // Per-användar runtime-kontext (paritet matchGrades/includeRelated/status): ingår
            // EJ i filter-identiteten/recent-search. Default false. ASP.NET bool-binding tar
            // "true" (ej "1"). FE mappar den svenska sentinel-paramen ?baraMatchade=on hit.
            bool onlyMatched = false,
            // #2199 — yrkesbenämningar picked in Yrke, OR-ed with ?occupationGroup= (see
            // ListJobAdsQuery.OccupationName). Repeated query-string binds to string[].
            string[]? occupationName = null,
            // #2261 — the junior IT list as a filter (ADR 0186 D2). Bool binding takes ?junior=true; the FE maps
            // its own ?junior=on to it, as ?distans=on maps to ?remote=true.
            bool junior = false,
            CancellationToken ct = default) =>
        {
            var result = await mediator.Send(
                new ListJobAdsQuery(
                    page, pageSize, sortBy,
                    OccupationGroup: occupationGroup,
                    Municipality: municipality,
                    Region: region,
                    EmploymentType: employmentType,
                    WorktimeExtent: worktimeExtent,
                    Employer: employer,
                    Q: q,
                    Remote: remote,
                    MatchGrades: matchGrades,
                    IncludeRelated: includeRelated,
                    SavedOnly: savedOnly,
                    AppliedOnly: appliedOnly,
                    HideApplied: hideApplied,
                    OnlyMatched: onlyMatched,
                    OccupationName: occupationName,
                    JuniorIt: junior), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.ListReadPolicy);

        // ADR 0042 Beslut C — typeahead C1 (lokal job_ads.Title ILIKE-prefix),
        // sedan #1546 också en arbetsgivar-gren (%contains% + GROUP BY över
        // job_ads, bakom en egen >=3-grind i handlern).
        // Egen JobAdSuggestPolicy — INTE den delade SuggestPolicy — just för att
        // arbetsgivar-grenen bär samma frågeform som /job-ads/employers ligger
        // på den tyngre ListReadPolicy för (security-auditor Major 1, 2026-08-31;
        // typeahead = 1 req/keystroke, least common mechanism). Auth-gated via
        // gruppen. DoS-floor (min prefix ≥2 + Limit-cap) i
        // ListJobAds/SuggestJobAdTermsQueryValidator.
        group.MapGet("/suggest", async (
            IMediator mediator,
            string prefix,
            int limit = 10,
            CancellationToken ct = default) =>
        {
            var result = await mediator.Send(new SuggestJobAdTermsQuery(prefix, limit), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.JobAdSuggestPolicy);

        // ADR 0067 Beslut 4 (Fas E2c) — per-option facet-counts: concept-id →
        // antal aktiva annonser för EN dimension, med den facetterade
        // dimensionens listor exkluderade ur WHERE (ort-facetterna exkluderar
        // HELA ort-dimensionen — CTO VAL 4). Rå dict (ingen Total — talet ägs
        // av list-svarets PagedResult.TotalCount, SPOT). Egen FacetCountsPolicy
        // (30/10s/user — least common mechanism; facet-burst får inte svälta
        // list-RSC-refetcharna, CTO VAL 1 E2c). Cache-Control: private,
        // no-store (dynamiskt per filter + korpus + auth). dimension binds
        // case-insensitivt per namn; validatorn IsInEnum() stoppar numeriska
        // out-of-range-värden (?dimension=7) med rent 400.
        group.MapGet("/facet-counts", async (
            IMediator mediator, HttpContext http,
            FacetDimension dimension,
            string[]? occupationGroup = null,
            string[]? municipality = null,
            string[]? region = null,
            // ADR 0067 Beslut 6 (Fas B2) — Klass 2-filterkontext för facetten.
            string[]? employmentType = null,
            string[]? worktimeExtent = null,
            // #551 PR-B D5/D7 — aktivt Distans-val som filterkontext så en facett-count
            // för en ANNAN dimension räknar mot samma WHERE som listan (residual-konsistens).
            bool remote = false,
            string? q = null,
            // #2199 — yrkesbenämningar as Yrke filter context, OR-ed with ?occupationGroup=.
            string[]? occupationName = null,
            // #2261 — an active junior filter as context, so a count for another dimension counts the list's WHERE.
            bool junior = false,
            // #2073 — the active employer filter as context. Input only: the answer is keyed on concept-id.
            string[]? employer = null,
            // #2565 — the list's view choices, under its names and rules: a count is the ads the list shows this user.
            MatchGrade[]? matchGrades = null,
            bool includeRelated = false,
            bool savedOnly = false,
            bool appliedOnly = false,
            bool hideApplied = false,
            bool onlyMatched = false,
            CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(
                new GetFacetCountsQuery(
                    dimension,
                    OccupationGroup: occupationGroup,
                    Municipality: municipality,
                    Region: region,
                    EmploymentType: employmentType,
                    WorktimeExtent: worktimeExtent,
                    Remote: remote,
                    Q: q,
                    OccupationName: occupationName,
                    JuniorIt: junior,
                    Employer: employer,
                    MatchGrades: matchGrades,
                    IncludeRelated: includeRelated,
                    SavedOnly: savedOnly,
                    AppliedOnly: appliedOnly,
                    HideApplied: hideApplied,
                    OnlyMatched: onlyMatched), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.FacetCountsPolicy);

        // #551 PR-B D7 — "Distans (N)"-facett-hinten: hur många remote-annonser matchar
        // resten av användarens val. En BOOLESK facett under Beslut-4-exkludering, INTE en
        // FacetDimension (en boolean har inget concept-id-nyckelrum → ingen GROUP BY). Skalär
        // via total-count-vägen (CountAsync), location-dimensionen strukturellt exkluderad
        // (queryn bär inte ens muni/län). Egen FacetCountsPolicy (parity /facet-counts —
        // en facett-hint-burst får inte svälta list-RSC-refetcharna). Cache-Control:
        // private, no-store (dynamiskt per filter + korpus + auth).
        group.MapGet("/remote-count", async (
            IMediator mediator, HttpContext http,
            string[]? occupationGroup = null,
            string[]? employmentType = null,
            string[]? worktimeExtent = null,
            string? q = null,
            CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(
                new GetRemoteAdCountQuery(
                    OccupationGroup: occupationGroup,
                    EmploymentType: employmentType,
                    WorktimeExtent: worktimeExtent,
                    Q: q), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.FacetCountsPolicy);

        // ADR 0188 (#2265) — the count behind the junior quick link in the /jobb hero: /junior's own number, read per
        // request (ADR 0166 trigger 22). Its own per-user bucket. Cache-Control: private, no-store, as /remote-count.
        group.MapGet("/junior-it-count", async (
            IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new GetJuniorItJobAdCountQuery(), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.JobAdJuniorItCountPolicy);

        // ADR 0087 D6/D8(c) (#311 PR-2b C2) — employer disambiguation: given a company-name term
        // (?q=), the DISTINCT legal entities in the ad corpus that match, one row per org.nr (the
        // canonical follow key; the "Volvo×20" trap) with the ad count, so a user resolves the org.nr
        // needed to follow/filter a specific legal entity. The sole-prop personnummer guard (D8(c))
        // masks a personnummer-shaped org.nr (null + IsProtectedIdentity flag) in the handler — a raw
        // org.nr is never surfaced un-flagged (CLAUDE.md §5). PUBLIC ad-corpus data, auth-gated via
        // the group; NOT owner-scoped. A missing/too-short q is a clean 400 (the validator trims +
        // enforces 2–100 chars). ListReadPolicy: the ILIKE + GROUP BY is a heavier scan than the
        // typeahead suggest — parity the list route's multi-query-DoS floor. Cache-Control: private,
        // no-store (varies per term + corpus + auth).
        group.MapGet("/employers", async (
            IMediator mediator, HttpContext http,
            string? q = null, CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new DisambiguateEmployersQuery(q ?? string.Empty), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.ListReadPolicy);

        // ADR 0043 — picker-träd (Län + Yrkesområde→Yrke). concept-id
        // försvinner ur UI (Anticorruption Layer). Statisk referensdata →
        // ETag + Cache-Control: private (auth-gated; ALDRIG public/shared-
        // proxy — Web Cache Deception, MAP-3). 304 vid If-None-Match-match
        // så frontend slipper re-hämta ~300 KB per render.
        group.MapGet("/taxonomy", async (
            IMediator mediator, HttpContext http, CancellationToken ct) =>
        {
            var tree = await mediator.Send(new GetTaxonomyTreeQuery(), ct);
            var etag = TaxonomyETag(tree);

            http.Response.Headers.CacheControl = "private, max-age=3600";
            http.Response.Headers.ETag = etag;

            var inm = http.Request.Headers.IfNoneMatch.ToString();
            if (!string.IsNullOrEmpty(inm) && inm == etag)
                return Results.StatusCode(StatusCodes.Status304NotModified);

            return Results.Ok(tree);
        })
        .RequireRateLimiting(RateLimitingExtensions.TaxonomyReadPolicy);

        // ADR 0043 — the reverse lookup for chosen chips: concept id → name, and since #2366 each
        // value's wider value. An unknown id answers a row with a null label, never a 500. The cap is
        // in ResolveTaxonomyLabelsQueryValidator. Cache-Control: private (it varies by ids and user).
        group.MapGet("/taxonomy/labels", async (
            IMediator mediator, HttpContext http,
            string[]? ids = null, CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(
                new ResolveTaxonomyLabelsQuery(ids ?? []), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.TaxonomyReadPolicy);

        // ADR 0079 STEG 3 PR-C — skill typeahead for the editable match-skill chips' "add"
        // affordance. The skill taxonomy is a flat ~20k-concept vocabulary with no
        // browsable hierarchy (unlike the occupation tree above), so the FE searches
        // server-side. Non-PII reference data (taxonomy labels); a blank/too-short q → [].
        // Cache-Control: private, no-store (varies per keystroke). Rate-limited (mirrors
        // the sibling taxonomy reads).
        group.MapGet("/taxonomy/skills/search", async (
            IMediator mediator, HttpContext http,
            string? q = null, CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new SearchSkillsQuery(q ?? string.Empty), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.TaxonomyReadPolicy);

        // #2198 (ADR 0180) — the occupation pickers' free-text search: a typed word against every
        // mapped occupation-name and every group label, answered as structured rows that select
        // group ids. The word arrives as q, a key the edge already scrubs, and is never logged or
        // stored. Cache-Control: private, no-store (varies per keystroke and per user). Its own
        // bucket, never the tree read's.
        group.MapGet("/taxonomy/occupations/search", async (
            IMediator mediator, HttpContext http,
            string? q = null, CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new SearchOccupationsQuery(q ?? string.Empty), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.OccupationSearchPolicy);

        // ADR 0079 STEG 3 PR-C — reverse-lookup (concept-id → canonical label) for the
        // saved skill chips' cold-load display (the skill analog of /taxonomy/labels): the
        // flat skill vocabulary is never shipped as a tree, so the settings page resolves
        // its stored PreferredSkills concept-ids to names here. Unknown ids drop. Non-PII.
        // Cache-Control: private, no-store (varies per ids). Rate-limited.
        group.MapGet("/taxonomy/skills/labels", async (
            IMediator mediator, HttpContext http,
            string[]? ids = null, CancellationToken ct = default) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var result = await mediator.Send(new ResolveSkillLabelsQuery(ids ?? []), ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting(RateLimitingExtensions.TaxonomyReadPolicy);

        // #842 — 404 (never held) and 410 (erased under Art. 17) are different answers, and the
        // central DomainError→status mapper already knows both (ErrorKind.NotFound / .Gone).
        // No endpoint-local status matching (CLAUDE.md §3).
        group.MapGet("/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetJobAdQuery(id), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : result.Error.ToProblemResult();
        })
        .RequireRateLimiting(RateLimitingExtensions.ListReadPolicy);

        group.MapPost("/", async (
            CreateJobAdCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/job-ads/{result.Value}", new { id = result.Value })
                : result.Error.ToProblemResult();
        });
    }

    // Deterministisk svag ETag = SHA256 över den logiska trädets JSON.
    // Trädet är invariant per deploy/snapshot-version → samma ETag tills
    // snapshot regenereras (då innehållet, och därmed hashen, ändras).
    // Svag (W/) — semantisk likvärdighet, inte byte-för-byte (serialiserings-
    // option-drift ska inte trigga onödig re-hämtning).
    private static string TaxonomyETag(TaxonomyTreeDto tree)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(tree);
        var hash = SHA256.HashData(bytes);
        return $"W/\"{Convert.ToHexString(hash)[..32]}\"";
    }
}
