import { z } from "zod";
import { pagedResult } from "./_helpers";

// JobAdStatus speglar backend `JobAdStatus` SmartEnum
// (`Jobbliggaren.Domain.JobAds.JobAdStatus`). Synk med backend krävs vid
// status-värdes-tillägg per memory `project_crossref_badge_status`.
// "Expired" retirerades i #886 (deklarerad + renderad utan writer i hela
// produktens historia). "Erased" (#842) är MEDVETET utelämnad: ytorna som
// parsar detta schema 410:ar (annons-detaljen) eller maskerar (`!= Erased`,
// sparade-listan) raderade annonser — att deklarera ett värde ytan aldrig
// kan ta emot vore samma fiktion i omvänd riktning.
export const jobAdStatusSchema = z.enum(["Active", "Archived"]);
export type JobAdStatus = z.infer<typeof jobAdStatusSchema>;

// JobSource speglar backend `JobSource` SmartEnum. `Manual`/`Platsbanken`
// är nuvarande Fas 2-värden; `LinkedIn`/`Eures` finns som SmartEnum-värden
// men exponeras inte ännu (ADR 0032 §"Out of scope").
export const jobSourceSchema = z.enum([
  "Manual",
  "Platsbanken",
  "LinkedIn",
  "Eures",
]);
export type JobSource = z.infer<typeof jobSourceSchema>;

// Sort-enum speglar backend READ-SIDE-sortytan `ListJobAdsSort` (Application-
// nivå), INTE Domain-enumen `JobAdSortBy`. Värdena är sträng-namn (case-
// okänsligt på wire per Minimal API enum-binding-konvention). `Relevance`
// tillagd ADR 0042 Beslut D — kräver q non-null (backend 400-skydd via
// ListJobAdsQueryValidator; UI får ej erbjuda Relevance utan söktext).
//
// `MatchDesc` tillagd F4-14 (ADR 0076 Decision 4/5, CTO-bind D2=Y 2026-06-19):
// "Sortera efter matchning" — global grad-fallande ordning, tie-break nyaste
// först. Backend binder den på `?sortBy=MatchDesc` (ListJobAdsSort = 5 rena
// Domain-värden + MatchDesc); Domain `JobAdSortBy` hålls match-ren och
// MatchDesc persisteras ALDRIG som anonym SavedSearch/recent-search-sort
// (backend mappar MatchDesc → PublishedAtDesc för hash/fallback). Därför är
// `SAVED_SEARCH_SORT_ORDER`/recent-search-ordinaltabellerna OFÖRÄNDRADE (0–4)
// — de speglar Domain-enumens ordinal, inte denna read-side-yta.
//
// Ingen söktext krävs för MatchDesc (till skillnad från Relevance): match-
// sorten faller honest tillbaka till PublishedAtDesc när ingen yrkespreferens
// finns (Decision 7) — den disablas därför aldrig i sort-väljaren.
export const jobAdSortBySchema = z.enum([
  "PublishedAtDesc",
  "PublishedAtAsc",
  "ExpiresAtDesc",
  "ExpiresAtAsc",
  "Relevance",
  "MatchDesc",
]);
export type JobAdSortBy = z.infer<typeof jobAdSortBySchema>;

// Defense-in-depth-validering av URL-scheme (security-auditor F2-P10
// 2026-05-13 Blocker). Backend `JobAd.ValidateInputs` använder
// `Uri.TryCreate(UriKind.Absolute)` som accepterar `javascript:`,
// `data:`, `vbscript:` — vid render via `<a href={url}>` blir klick
// XSS-exekvering i autentiserad session (cookie-stöld → GDPR Art. 32-yta).
// FE blockerar via Zod refine. BE-tightening lyft som TD-80 (annan fas:
// Domain-invariant, ej F2-P10 FE-scope).
export const jobAdUrlSchema = z
  .string()
  .refine((u) => u === "" || /^https?:\/\//i.test(u), {
    message: "URL måste börja med http:// eller https://",
  });

// Backend JobAdDto (LIST wire): Id, Title, CompanyName, Url, Source, Status,
// PublishedAt, ExpiresAt, CreatedAt. Datum-fält är ISO 8601-strängar på wire
// per ADR 0020 §6. Den tidigare `isNew`-flaggan (tidsbaserad, ADR 0042 Beslut
// E) är BORTTAGEN (#293/#306, amendment 2026-06-28): NY = OLÄST beräknas nu på
// FE ur `createdAt` mot per-användar oläst-watermarken (`me-jobs.ts`), inte
// server-side mot ett 7-dygnsfönster.
//
// #745 (epik #737, `d1-list-dto-ships-full-description`) — den här LIST-formen
// bär INGEN `description`. Backend slutade projicera annonstexten på list-vägen
// (inget list-kort renderar den; detaljvyn hämtar den separat via getJobAd). Det
// måste speglas här: `listJobAdsResultSchema` parsar list-svaret, och ett
// required `description: z.string()` skulle krascha parsen när fältet uteblir.
// `description` lever kvar på detalj-schemat nedan (`jobAdDetailDtoSchema`, som
// åter-deklarerar det explicit) — de två wire-formerna divergerar nu avsiktligt
// på både `contacts` och `description`.
export const jobAdDtoSchema = z.object({
  id: z.string(),
  title: z.string(),
  companyName: z.string(),
  url: jobAdUrlSchema,
  source: jobSourceSchema,
  status: jobAdStatusSchema,
  publishedAt: z.string(),
  expiresAt: z.string().nullable(),
  createdAt: z.string(),
});
export type JobAdDto = z.infer<typeof jobAdDtoSchema>;

// #842 PR4 — one recruiter contact on a DETAIL surface. Mirrors the backend
// `JobAdContactDto` (camelCase on the wire): every field nullable except the
// `isDerived` discriminator, which is FAIL-CLOSED backend-side (true for every
// origin that is not an explicit advertiser declaration). A derived contact was
// extracted from the ad body by us, never declared by the advertiser — the UI
// MUST label it as such and must never present it as the advertiser's own
// statement (re-bind R1(b)). A derived contact ALWAYS has `name === null` (the
// backend never guesses a name). email/phone are plain strings (rendered only
// behind our own fixed mailto:/tel: schemes, never as an arbitrary href), so no
// URL-scheme refine is needed here — this is a 1:1 projection of the wire.
export const adContactDtoSchema = z.object({
  name: z.string().nullable(),
  role: z.string().nullable(),
  email: z.string().nullable(),
  phone: z.string().nullable(),
  isDerived: z.boolean(),
});
export type AdContactDto = z.infer<typeof adContactDtoSchema>;

// The single-ad DETAIL schema (re-bind R2 / ISP) — DELIBERATELY a distinct type
// from the LIST schema `jobAdDtoSchema`. The two now diverge on TWO axes:
// `contacts` (detail-only — the bulk-harvest guard) and, since #745, `description`
// (detail-only too). `contacts` lives ONLY here and is NEVER added to
// `jobAdDtoSchema`: that schema backs the search/list wire (~20 ads per page over
// the whole corpus), so widening it would put every recruiter's structured
// contacts on the bulk-harvestable search surface — the exact thing R2 forbids.
// `description` is RE-DECLARED here (not inherited): #745 removed it from the list
// schema, so `.extend()` must add it back or the detail wire loses the ad body the
// modal/page render. `.extend()` reuses the remaining list fields (DRY) without
// mutating the list schema. Neither `description` nor `contacts` is ever absent on
// the detail wire (`contacts` is [] when the ad holds none).
//
// #2191 — `applicationUrl` is the employer's own application page (JobTech
// `application_details.url`), detail-only like `contacts`: the modal's "Ansök"
// link reads it and no list row does. Null when the ad has none, which includes
// every non-Active ad. `.default(null)` keeps this web parsing an API deployed
// before the field existed. http(s) only and never "", since it is an href.
export const jobAdDetailDtoSchema = jobAdDtoSchema.extend({
  description: z.string(),
  contacts: z.array(adContactDtoSchema),
  applicationUrl: z
    .string()
    .regex(/^https?:\/\//i)
    .nullable()
    .default(null),
  // #2214 PR 3 (ADR 0183 D6) — the backend's single JobAdPublication verdict: whether this ad is
  // publicly listed, carried on the DETAIL wire so the signed-in "Dela annonsen" row shows only for
  // an ad the public surface actually lists and the client NEVER re-derives listedness from
  // status/source/expiry (SA-2 M-2). The output type is required, so every DTO producer (the guest
  // adapter, future server paths) must set it; `.default(false)` only fills a wire that omits it
  // (web/api image deploy skew), and it fails SAFE — a missing value hides the row, never shows it.
  isListed: z.boolean().default(false),
});
export type JobAdDetailDto = z.infer<typeof jobAdDetailDtoSchema>;

// #2199 PR 2b — the list page also answers whether the backend's capture gate would store this search in
// Senaste sökningar; the hero offers "Spara sökningen" only on a `true`. `.default(false)` fills a wire that
// omits it (web/api image skew) and fails SAFE: a missing verdict hides the action, never shows it (the
// `isListed` precedent). The shared `pagedResult` helper is untouched.
export const listJobAdsResultSchema = pagedResult(jobAdDtoSchema).extend({
  isStorableAsRecentSearch: z.boolean().default(false),
});
export type ListJobAdsResult = z.infer<typeof listJobAdsResultSchema>;

// ADR 0067 Beslut 5a — utökad typeahead-union. `GET /api/v1/job-ads/suggest`
// returnerar `SuggestionDto[]`: titel-prefix-träffar (ADR 0042 Beslut C) +
// taxonomi-prefix-träffar (Län/Kommun/Yrkesområde/Yrkesgrupp). Tidigare en
// ren `string[]` (enbart titlar) — Fas D1 utökade formen.
//
// `SuggestionKind` är en C#-native enum UTAN JsonStringEnumConverter (varken
// global eller [JsonConverter]-attribut) → System.Text.Json serialiserar den
// som HELTAL på wire (Title=0, Region=1, Municipality=2, OccupationField=3,
// OccupationGroup=4). Samma int-på-wire-konvention som `JobAdSortBy` hanteras
// av i `recent-searches.ts` (`sortByFromWire` + `SAVED_SEARCH_SORT_ORDER`).
// `suggestionKindFromWire` accepterar både heltal
// (faktisk wire-form) och sträng-namn (defensivt — robust om en converter
// senare adderas), speglar recent-searches `sortByFromWire`.
//
// SUGGESTION_KIND_ORDER är AUKTORITATIV och måste spegla backend-enumens
// deklarationsordning (`Jobbliggaren.Application.JobAds.Abstractions.SuggestionKind`)
// — int-mappningen bygger på ordinalvärdet.
export const SUGGESTION_KIND_ORDER = [
  "Title",
  "Region",
  "Municipality",
  "OccupationField",
  "OccupationGroup",
  "Employer",
] as const;
export type SuggestionKind = (typeof SUGGESTION_KIND_ORDER)[number];

const suggestionKindFromWire = z
  .union([z.number().int(), z.string()])
  .transform((v, ctx): SuggestionKind => {
    if (typeof v === "number") {
      const name = SUGGESTION_KIND_ORDER[v];
      if (name) return name;
      ctx.addIssue({
        code: "custom",
        message: `Okänt SuggestionKind-index: ${v}`,
      });
      return z.NEVER;
    }
    const matched = SUGGESTION_KIND_ORDER.find((name) => name === v);
    if (matched) return matched;
    ctx.addIssue({ code: "custom", message: `Okänt SuggestionKind: ${v}` });
    return z.NEVER;
  });

// Ett typeahead-förslag. `conceptId` är null för Title-träffar (fri titel-
// prefix utan taxonomi-koppling), satt för taxonomi-träffar. `label` är det
// svenska visningsnamnet (renderas som text — React auto-escapar). Struktur-
// fälten (kind + conceptId) är input till chip-kompositionen (ADR 0067
// Beslut 5b, Fas E2) — i nuläget konsumerar typeaheaden enbart `label`.
// conceptId valideras inte mot concept-id-mönstret (samma permissiva hållning
// som `taxonomyLabelSchema` — en stale snapshot kan bära annat id-format).
// #1546 — `organizationNumber`, `adCount` och `isProtectedIdentity` är satta
// ENBART för Employer-träffar och är null/false för övriga kinds. `.nullable()`
// och inte `.optional()`: API:t skriver nycklarna på VARJE rad (ingen
// JSON-konfiguration i Api:t → System.Text.Json utelämnar inget), så en
// frånvarande nyckel är ett kontraktsbrott och ska bli ett parse-fel, inte ett
// tyst `undefined`.
export const suggestionDtoSchema = z.object({
  kind: suggestionKindFromWire,
  conceptId: z.string().nullable(),
  label: z.string(),
  organizationNumber: z.string().nullable(),
  adCount: z.number().int().nullable(),
  isProtectedIdentity: z.boolean(),
});
export type SuggestionDto = z.infer<typeof suggestionDtoSchema>;

// #1546 — TREDJE lagret kring enskilda firmors org.nr (security-auditor
// 2026-08-31, villkor 5). Backend utesluter dem redan i handlern och maskerar
// dem i DTO:n; här SLÄPPS de. Att i stället rendera en "skyddad identitet"-
// badge vore onåbar copy — och en maskad rad har inget org.nr att filtrera på,
// alltså ett förslag utan mål.
export const suggestJobAdTermsResultSchema = z
  .array(suggestionDtoSchema)
  .transform((items) =>
    items.filter((i) => !(i.kind === "Employer" && i.isProtectedIdentity)),
  );
export type SuggestJobAdTermsResult = z.infer<
  typeof suggestJobAdTermsResultSchema
>;

// Min prefix-längd för typeahead (speglar backend SuggestJobAdTermsQuery-
// validator MinimumLength(2) — UI skickar ej request under detta, backend
// 400 är sista barriär). Max speglar q-fältets 100-tak.
export const SUGGEST_MIN_PREFIX = 2;
export const SUGGEST_DEBOUNCE_MS = 300;

// Speglar backend `SearchCriteria.QMaxLength` (=100). FE-guard (E2h):
// chip-tokenizern vägrar committa fritext-ord som tar joinad q över taket —
// backend-VALIDATORN avvisar annars hela list-queryn (400) mitt i live-
// skrivflödet (parserns trunkering nås aldrig på valid-vägen). Synk-krav
// vid ändring backend-side (samma cross-ref-disciplin som badge-labels,
// memory `project_crossref_badge_status`).
export const Q_MAX_LENGTH = 100;

// #823 — samma kontrakt i andra änden: backend avvisar en söktext KORTARE än 2
// tecken (ListJobAdsQueryValidator -> SearchCriteria.QMinLength; ett enteckens q
// matchar närapå hela tabellen, så minimum är en DoS-spärr och flyttar sig inte).
// Utan spegling här navigerar heron till ?q=a, får 400 och renderar teknisk-fel-
// kortet mitt i skrivflödet — precis den felklass Q_MAX_LENGTH redan vaktar mot i
// andra riktningen. Backend förblir SSOT och sista barriär; det här är UI-friktion.
// Synk-krav vid ändring backend-side (samma cross-ref-disciplin som Q_MAX_LENGTH).
export const Q_MIN_LENGTH = 2;

// ADR 0042 Beslut B — maxantal-cap per taxonomilista. Speglar backend
// SearchCriteria.MaxConceptIds (=400, höjt 10→400 i ADR 0042-amendment
// 2026-06-09 / ADR 0067 Fas C1 så "Välj alla yrkesgrupper" (~400 ssyk-
// level-4) aldrig slår i taket — Platsbanken-paritet). FE-cap är defense-
// in-depth; backend-cap är sista barriär. Får aldrig vara strängare än
// backend (då blockeras giltiga requests).
export const MAX_CONCEPT_IDS = 400;

// Filter-form-schema för JobAdFilters Client Component. Speglar backend
// validator-regler (`ListJobAdsQueryValidator`) i FE för defense-in-depth +
// snabbare feedback. Concept-id-pattern måste matcha backend exakt.
// #2366 — exported for the parked-value gate in `search-params.ts`.
export const CONCEPT_ID_PATTERN = /^[A-Za-z0-9_-]{1,32}$/;

// ADR 0042 Beslut B — per-element concept-id-validering + maxantal-cap.
// Speglar `ListJobAdsQueryValidator` (RuleForEach + MaxConceptIds-cap).
// Domain (`SearchCriteria.Create`) är sanningskällan; detta är defense-in-
// depth + snabb feedback. Tom lista = "inget filter" (Beslut B.3 tom-invariant).
const conceptIdListSchema = z
  .array(z.string())
  .max(MAX_CONCEPT_IDS, `Max ${MAX_CONCEPT_IDS} val per lista.`)
  .refine((list) => list.every((v) => CONCEPT_ID_PATTERN.test(v)), {
    message:
      "Varje kod måste vara 1–32 tecken (bokstäver, siffror, _ eller -).",
  });

export const jobAdFiltersSchema = z
  .object({
    occupationGroup: conceptIdListSchema,
    region: conceptIdListSchema,
    // Tom sträng tillåts — okänt fält. Filtrering bort sker innan URL-build.
    q: z
      .string()
      .refine((v) => v === "" || (v.length >= 2 && v.length <= 100), {
        message: "Söktexten måste vara 2–100 tecken.",
      }),
    sortBy: jobAdSortBySchema,
  })
  // ADR 0042 Beslut D — Relevance kräver söktext. Fail-fast i UI så backend
  // 400 aldrig triggas (backend-validatorn är sista barriär).
  .refine((v) => v.sortBy !== "Relevance" || v.q.trim().length >= 2, {
    message: "Relevans-sortering kräver en söktext på minst 2 tecken.",
    path: ["sortBy"],
  });
export type JobAdFiltersValues = z.infer<typeof jobAdFiltersSchema>;

// ── Fas E2c (ADR 0067 Beslut 4) — per-option facet-counts ──────────────────
// Wire-form: rå dict concept-id → count (ingen Total — talet ägs av
// list-svarets totalCount, SPOT; E2c-architect §1). Saknad nyckel = 0.
export const FACET_DIMENSIONS = [
  "OccupationGroup",
  "Municipality",
  "Region",
  // ADR 0067 Beslut 4 (Fas E PR-3) — Klass 2 facet-counts. Backend
  // FacetDimension-enum + GetFacetCountsQuery stödjer dem sedan B2; ExcludeDimension
  // exkluderar endast EGEN lista (ortogonala IN-dims, ej geo-union).
  "EmploymentType",
  "WorktimeExtent",
  // #2199 — yrkesbenämning, with counts folded through the occupation-name lineage.
  "OccupationName",
] as const;
export type FacetDimension = (typeof FACET_DIMENSIONS)[number];
export const facetDimensionSchema = z.enum(FACET_DIMENSIONS);

export const facetCountsSchema = z.record(
  z.string(),
  z.number().int().nonnegative(),
);
export type FacetCounts = z.infer<typeof facetCountsSchema>;

// Samma debounce-klass som typeahead (≥300 ms, E2c-architect §5).
export const FACET_COUNTS_DEBOUNCE_MS = 300;
