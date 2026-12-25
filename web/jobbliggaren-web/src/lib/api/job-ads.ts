import "server-only";
import { getSessionId } from "@/lib/auth/session";
import { authedFetch } from "@/lib/http/authed-fetch";
import {
  jobAdDetailDtoSchema,
  listJobAdsResultSchema,
  suggestJobAdTermsResultSchema,
  facetCountsSchema,
  type JobAdDetailDto,
  type ListJobAdsResult,
  type SuggestJobAdTermsResult,
  type JobAdSortBy,
  type FacetDimension,
  type FacetCounts,
} from "@/lib/dto/job-ads";
import { responseToResult, type ApiResult } from "@/lib/dto/_helpers";
import { isValidId } from "@/lib/validation/guid";

export interface ListJobAdsQuery {
  page: number;
  pageSize: number;
  sortBy: JobAdSortBy;
  // ADR 0042 Beslut B — multi: skickas som upprepad query-string
  // (?occupationGroup=a&occupationGroup=b). ASP.NET Core minimal API binder
  // till string[]. ADR 0067 Fas E2a: yrke-filtret är yrkesgrupp (ssyk-
  // level-4). Fas E2b: ?municipality= (kommun) — backend unionerar
  // region∪municipality (Ort = en dimension, ADR 0067 impl-notat E2b).
  occupationGroup?: ReadonlyArray<string>;
  // #2199 — occupation-names, repeated like occupationGroup. The backend ORs them
  // with the groups inside the Yrke dimension (ADR 0067 Amendment 2026-10-24).
  occupationName?: ReadonlyArray<string>;
  region?: ReadonlyArray<string>;
  municipality?: ReadonlyArray<string>;
  /**
   * #551 punkt 4 — distans. Tredje granulariteten i SAMMA ort-dimension:
   * backend unionerar kommun ∨ län ∨ remote (ApplyFilter D5), så true BREDDAR
   * urvalet i stället för att skära i det. Rutt-flaggan är svensk
   * (`?distans=on`); wire-namnet är engelskt och wire-VÄRDET är `true`, för
   * endpointen binder en `bool` och skulle inte binda "on".
   */
  remote?: boolean;
  /**
   * #2261 — the junior IT list as a filter. The route flag is `?junior=on`; the wire value is `true`,
   * because the endpoint binds a `bool`.
   */
  junior?: boolean;
  // Klass 2 (2026-06-13) — anställningsform + omfattning. Upprepad query-
  // string (?employmentType=a&employmentType=b), string[]-bindning backend
  // (B2/#60). worktimeExtent bär 0–1 element (radio-single i panelen).
  employmentType?: ReadonlyArray<string>;
  worktimeExtent?: ReadonlyArray<string>;
  // STEG 5 (grade-filter, 2026-06-23) — matchningsgrad-filter. Upprepad
  // query-string (?matchGrades=Strong&matchGrades=Good) som bär ENUM-NAMN
  // (`Basic` | `Good` | `Strong` — ALDRIG `Top`; backend-validatorn avvisar
  // det). Tom/utelämnad = inget grad-filter ("Matchning av", hela listan).
  matchGrades?: ReadonlyArray<string>;
  // #300 PR-5 (ADR 0084) — "Visa relaterade också"-toggle:n. true ⇒
  // ?includeRelated=true skickas och backend tar med yrken som LIKNAR de valda
  // (graderade `Related`, rung mellan Basic och Good) i listan. Default false
  // (behaviour-inert: ren exakt-match-lista). Master-switch härledd ur
  // `?relaterade=on` uppströms.
  includeRelated?: boolean;
  // #383 → förenklat 2026-06-30 — "Dölj ansökta". true ⇒ ?hideApplied=true skickas;
  // backend EXISTS-filtrerar bort annonser den inloggade seekern redan sökt. Default
  // false (ingen status-gallring). Härledd ur ?doljAnsokta. (savedOnly/appliedOnly
  // borttagna med "Visa sparade"/"Visa bara ansökta" — backend behåller fälten.)
  hideApplied?: boolean;
  // #419 punkt 1 (CTO Approach A) — "Visa bara matchade". true ⇒ ?onlyMatched=true
  // skickas; backend visar ENDAST annonser med en positiv matchningsgrad för seekern
  // (rank > 0). Default false (hela listan). Härledd ur ?baraMatchade uppströms; gatad
  // på matchnings-axeln aktiv (jobb-results.tsx) — som includeRelated.
  onlyMatched?: boolean;
  // #454 PR-0 (ADR 0087 D6 FE-konsumtion) — arbetsgivar-filtret: en lista av org.nr
  // (vardera 10 siffror, page-validerade). Backend binder ?employer= till string[]
  // (IN-equality på organization_number-kolumnen, PR #416). Tom = inget
  // arbetsgivar-filter.
  employer?: ReadonlyArray<string>;
  q?: string;
}

function buildQuery(query: ListJobAdsQuery): string {
  const params = new URLSearchParams();
  params.set("page", String(query.page));
  params.set("pageSize", String(query.pageSize));
  params.set("sortBy", query.sortBy);
  // append (ej set) — upprepad nyckel per element (ADR 0042 Beslut B).
  for (const v of query.occupationGroup ?? [])
    params.append("occupationGroup", v);
  for (const v of query.occupationName ?? [])
    params.append("occupationName", v);
  for (const v of query.region ?? []) params.append("region", v);
  for (const v of query.municipality ?? []) params.append("municipality", v);
  // Klass 2 — upprepad nyckel per element (samma som dimensionerna ovan).
  for (const v of query.employmentType ?? [])
    params.append("employmentType", v);
  for (const v of query.worktimeExtent ?? [])
    params.append("worktimeExtent", v);
  // STEG 5 — matchningsgrad (enum-namn), upprepad nyckel per element. Tom
  // lista = inget param = "Matchning av" (backend returnerar hela listan).
  for (const v of query.matchGrades ?? []) params.append("matchGrades", v);
  // #551 punkt 4 — distans. Skrivs BARA ut när true (frånvaro = backendens
  // default false), och som "true": endpointen binder en C#-bool, och ASP.NET
  // binder INTE rutt-flaggans sentinel-ord "on". Två namn OCH två värden.
  if (query.remote) params.append("remote", "true");
  // #2261 — written only when true, and as "true" for the bool binding, like remote above.
  if (query.junior) params.append("junior", "true");
  // #454 PR-0 — arbetsgivar-filtret. En `employer`-param per org.nr; skrivs BARA ut
  // när listan är icke-tom.
  for (const v of query.employer ?? []) params.append("employer", v);
  // #300 PR-5 — "Visa relaterade också". Skriv BARA ut när true (default false =
  // ren lista). Värdet är "true" (ASP.NET bool-binding tar inte "1").
  if (query.includeRelated) params.set("includeRelated", "true");
  // #383 → förenklat — "Dölj ansökta". Skriv BARA ut när true (default false =
  // ingen gallring). Värdet är "true" (ASP.NET bool-binding tar inte "1").
  if (query.hideApplied) params.set("hideApplied", "true");
  // #419 pt1 — "Visa bara matchade". Skriv BARA ut när true (default false = hela
  // listan). Värdet är "true" (ASP.NET bool-binding tar inte "1").
  if (query.onlyMatched) params.set("onlyMatched", "true");
  if (query.q) params.set("q", query.q);
  return params.toString();
}

/**
 * Hämtar paginerad JobAd-lista med valfria filter (occupationGroup[],
 * region[], q) och sort. Konsumerar `GET /api/v1/job-ads` (auth-gated, rate-limit
 * 60/min per UserId via backend ListReadPolicy — F2-P9 TD-70-leverans
 * 2026-05-13).
 *
 * 429-svar mappas till `{ kind: "rateLimited", retryAfterSeconds }` per
 * ADR 0030 amendment 2026-05-13. Konsumenten renderar konkret retry-tid.
 */
export async function getJobAds(
  query: ListJobAdsQuery
): Promise<ApiResult<ListJobAdsResult>> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };

  try {
    const res = await authedFetch(
      sessionId,
      `/api/v1/job-ads?${buildQuery(query)}`
    );
    return await responseToResult(
      res,
      listJobAdsResultSchema,
      "GET /api/v1/job-ads"
    );
  } catch {
    return { kind: "error" };
  }
}

/**
 * Hämtar en enskild JobAd via id. Konsumerar
 * `GET /api/v1/job-ads/{id:guid}` (auth-gated). 404 (annonsen finns inte)
 * mappas till `{ kind: "notFound" }` — anropas av `/jobb/[id]`-routen som
 * översätter det till Next `notFound()`. Speglar `getJobAds` Result/fel-
 * mönster (unauthorized / rateLimited / notFound / error) så konsumenten
 * får samma uttömmande switch (ADR 0030).
 *
 * `includeNotFound: true` krävs — till skillnad från list-endpointen kan
 * detalj-endpointen runtime-faktiskt returnera 404 (okänt id).
 */
export async function getJobAd(
  id: string
): Promise<ApiResult<JobAdDetailDto>> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };
  // Allowlist-guard: reject a non-GUID before the id reaches the backend URL
  // (SSRF barrier + path-injection guard, parity with getApplicationById and
  // getJobAdMatchDetail). A malformed id can never resolve to a real ad, so it
  // short-circuits to notFound — the same shape the endpoint's genuine 404 maps
  // to. encodeURIComponent below is the complementary second layer (guid.ts).
  if (!isValidId(id)) return { kind: "notFound" };

  try {
    const res = await authedFetch(
      sessionId,
      `/api/v1/job-ads/${encodeURIComponent(id)}`
    );
    return await responseToResult(
      res,
      jobAdDetailDtoSchema,
      "GET /api/v1/job-ads/{id}",
      { includeNotFound: true }
    );
  } catch {
    return { kind: "error" };
  }
}

/**
 * ADR 0042 Beslut C — typeahead. Hämtar distinkta aktiva titel-prefix-
 * förslag. Konsumerar `GET /api/v1/job-ads/suggest` (auth-gated, egen
 * SuggestPolicy rate-limit 30/10s — typeahead = 1 req/keystroke).
 *
 * Anropas av en route-handler (`/api/jobb/suggest`) som Client-typeahead-
 * komponenten pollar. `prefix` förväntas ≥2 tecken (caller gatar; backend
 * 400 är sista barriär). 429 → `rateLimited` (caller renderar civilt).
 */
export async function suggestJobAdTerms(
  prefix: string,
  limit = 10
): Promise<ApiResult<SuggestJobAdTermsResult>> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };

  const params = new URLSearchParams({
    prefix,
    limit: String(limit),
  });

  try {
    const res = await authedFetch(
      sessionId,
      `/api/v1/job-ads/suggest?${params.toString()}`
    );
    return await responseToResult(
      res,
      suggestJobAdTermsResultSchema,
      "GET /api/v1/job-ads/suggest"
    );
  } catch {
    return { kind: "error" };
  }
}

export interface FacetCountsFilter {
  occupationGroup?: ReadonlyArray<string>;
  occupationName?: ReadonlyArray<string>;
  municipality?: ReadonlyArray<string>;
  region?: ReadonlyArray<string>;
  // ADR 0067 PR-3 — Klass 2-filterkontext för facetten (backend exkluderar
  // den facetterade dimensionen själv ur WHERE).
  employmentType?: ReadonlyArray<string>;
  worktimeExtent?: ReadonlyArray<string>;
  // #551 punkt 4 — distans ingår i facett-filterkontexten av samma skäl som
  // Klass 2: utan den räknar Yrke-/Klass-2-facetterna mot ett annat geo-predikat
  // än listan.
  remote?: boolean;
  // #2261 — an active junior filter is context too, so the other facets count the list's own WHERE.
  junior?: boolean;
  // #2073 — and so is the employer filter.
  employer?: ReadonlyArray<string>;
  q?: string;
  // #2565 — and the list's view choices, under the list query's names.
  matchGrades?: ReadonlyArray<string>;
  includeRelated?: boolean;
  onlyMatched?: boolean;
  hideApplied?: boolean;
}

/**
 * ADR 0067 Beslut 4 (Fas E2c) — per-option facet-counts för EN dimension
 * givet aktuellt filterval. Konsumerar `GET /api/v1/job-ads/facet-counts`
 * (auth-gated, egen FacetCountsPolicy 30/10s). Backend exkluderar den
 * facetterade dimensionen ur WHERE (ort-facetterna exkluderar HELA
 * ort-dimensionen — CTO VAL 4). Svar: rå dict concept-id → count.
 *
 * Anropas av route-handlern (`/api/jobb/facet-counts`) som popover-
 * klienten pollar debouncat (≥300 ms). 429 → `rateLimited` (klienten
 * degraderar tyst — counts försvinner, popovern förblir användbar).
 */
export async function getFacetCounts(
  dimension: FacetDimension,
  filter: FacetCountsFilter
): Promise<ApiResult<FacetCounts>> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };

  const params = new URLSearchParams({ dimension });
  for (const v of filter.occupationGroup ?? [])
    params.append("occupationGroup", v);
  for (const v of filter.occupationName ?? [])
    params.append("occupationName", v);
  for (const v of filter.municipality ?? []) params.append("municipality", v);
  for (const v of filter.region ?? []) params.append("region", v);
  for (const v of filter.employmentType ?? [])
    params.append("employmentType", v);
  for (const v of filter.worktimeExtent ?? [])
    params.append("worktimeExtent", v);
  // #551 punkt 4 — bool-bindning backend-sidigt (JobAdsEndpoints), alltså "true".
  if (filter.remote) params.append("remote", "true");
  if (filter.junior) params.append("junior", "true");
  for (const v of filter.employer ?? []) params.append("employer", v);
  if (filter.q) params.set("q", filter.q);
  for (const v of filter.matchGrades ?? []) params.append("matchGrades", v);
  if (filter.includeRelated) params.append("includeRelated", "true");
  if (filter.onlyMatched) params.append("onlyMatched", "true");
  if (filter.hideApplied) params.append("hideApplied", "true");

  try {
    const res = await authedFetch(
      sessionId,
      `/api/v1/job-ads/facet-counts?${params.toString()}`
    );
    return await responseToResult(
      res,
      facetCountsSchema,
      "GET /api/v1/job-ads/facet-counts"
    );
  } catch {
    return { kind: "error" };
  }
}
