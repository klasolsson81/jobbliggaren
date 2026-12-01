import { z } from "zod";

/**
 * ADR 0043 — Taxonomi-ACL för sök-ytan. Speglar backend
 * `TaxonomyTreeDto` / `TaxonomyLabelDto`
 * (`Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree`). Backend
 * serialiserar camelCase per ADR 0020 §6 (samma konvention som
 * `JobAdDto`).
 *
 * Sök-ytan visar svenska namn i hierarkiska väljare; concept-id försvinner
 * ur UI:t (Anticorruption Layer, Evans 2003 kap. 14). `onChange` emitterar
 * fortfarande concept-id `string[]` till URL/VO — ADR 0042 Beslut B-
 * domänkontraktet är OFÖRÄNDRAT. Fas E2b (ADR 0043-amendment 2026-06-08):
 * Län→Kommun (tvånivå) + Yrkesområde→Yrkesgrupp (tvånivå). Backend-trädet
 * bär även `occupations` (occupation-name, ~2300) — det fältet modelleras
 * MEDVETET INTE här (zod strippar): occupation-name är recall-substrat
 * backend-side.
 */

// Concept-id-format speglar backend `SearchCriteria`/validator-mönstret
// (1–32 tecken, [A-Za-z0-9_-]). Defense-in-depth mot en korrupt snapshot —
// backend är sanningskälla.
const conceptIdSchema = z.string().regex(/^[A-Za-z0-9_-]{1,32}$/);

// Kommun (JobTech `municipality`, 290). conceptId matchar
// `job_ads.municipality_concept_id` (ADR 0043-amendment 2026-06-08, Fas E2b).
export const taxonomyMunicipalitySchema = z.object({
  conceptId: conceptIdSchema,
  label: z.string().min(1),
});
export type TaxonomyMunicipality = z.infer<typeof taxonomyMunicipalitySchema>;

// Län (JobTech `region`, 21) med underordnade kommuner. `municipalities` är
// REQUIRED (ej .default([])) — backend C1 garanterar arrayen; tolerant
// default skulle maskera kontraktsdrift (E2b-architect-dom fråga 3).
export const taxonomyRegionSchema = z.object({
  conceptId: conceptIdSchema,
  label: z.string().min(1),
  municipalities: z.array(taxonomyMunicipalitySchema),
});
export type TaxonomyRegion = z.infer<typeof taxonomyRegionSchema>;

// Yrkesgrupp (JobTech `ssyk-level-4`, ~400). conceptId matchar
// `job_ads.occupation_group_concept_id` → PRIMÄRT yrke-filter (ADR 0067
// Beslut 1, Platsbanken-paritet). occupation-name (yrke)
// exkluderas ur FE-DTO:n: en ACL modellerar vad konsumenten (pickern)
// behöver, inte källans interna modell (Evans 2003 kap. 14).
export const taxonomyOccupationGroupSchema = z.object({
  conceptId: conceptIdSchema,
  label: z.string().min(1),
});
export type TaxonomyOccupationGroup = z.infer<
  typeof taxonomyOccupationGroupSchema
>;

// Yrkesområde (JobTech `occupation-field`, ~21) med underordnade yrkesgrupper.
export const taxonomyOccupationFieldSchema = z.object({
  conceptId: conceptIdSchema,
  label: z.string().min(1),
  occupationGroups: z.array(taxonomyOccupationGroupSchema),
});
export type TaxonomyOccupationField = z.infer<
  typeof taxonomyOccupationFieldSchema
>;

// Platt taxonomi-option (concept-id → namn) för en föräldralös filter-
// dimension. ADR 0043-amendment 2026-06-13 (Klass 2). Speglar backend
// `TaxonomyOptionDto`. conceptId matchar `job_ads.employment_type_concept_id`
// resp. `worktime_extent_concept_id`.
export const taxonomyOptionSchema = z.object({
  conceptId: conceptIdSchema,
  label: z.string().min(1),
});
export type TaxonomyOption = z.infer<typeof taxonomyOptionSchema>;

export const taxonomyTreeSchema = z.object({
  regions: z.array(taxonomyRegionSchema),
  occupationFields: z.array(taxonomyOccupationFieldSchema),
  // ADR 0043-amendment 2026-06-13 (Klass 2) — anställningsform + omfattning,
  // platta listor (ingen kaskad). REQUIRED (ej .default([])): backend
  // garanterar fälten; tolerant default skulle maskera kontraktsdrift (samma
  // dom som `municipalities`). Råa JobTech-labels — Platsbanken-kurering
  // (utelämna/om-etikettera) sker i panel-presentationen (PR-2).
  employmentTypes: z.array(taxonomyOptionSchema),
  worktimeExtents: z.array(taxonomyOptionSchema),
});
export type TaxonomyTree = z.infer<typeof taxonomyTreeSchema>;

// Reverse-lookup-rad: concept-id → visningsnamn. Okänt id → backend returnerar
// raden med `label: null` (graceful degradation, ADR 0043 Beslut B + amendment
// 2026-08-30; aldrig throw). Namnet för ett olöst id ägs av katalogen här
// (`ui.toolbar.unknownCode`), eftersom det är ett ord per locale — därav
// `.nullable()` och inte `.optional()`: fältet FINNS på wire:n, det är tomt.
//
// conceptId valideras INTE mot concept-id-pattern här — vid stale snapshot kan
// ett sparat id ha annat format än det nuvarande mönstret; label-strängen
// renderas som ren text (security-auditor FE-flagga 2026-05-17).
export const taxonomyLabelSchema = z.object({
  conceptId: z.string(),
  label: z.string().nullable(),
});
export type TaxonomyLabel = z.infer<typeof taxonomyLabelSchema>;

// #2366 — the labels endpoint's own row: the shared row above plus the wider value in the same
// filter dimension, the one the backend ORs with this one (a municipality's region, an occupation
// name's group by JobTech's classification). `null` for every other kind and when unknown, which
// leaves the chip panel as it was. Nullish rather than nullable: during a release a new web may
// meet the old API for a moment, and a missing field must degrade, never fail the read.
// `taxonomyLabelSchema` itself is not widened, since saved and recent searches share it.
export const resolvedTaxonomyLabelSchema = taxonomyLabelSchema.extend({
  widerConceptId: z.string().nullish(),
});
export type ResolvedTaxonomyLabel = z.infer<typeof resolvedTaxonomyLabelSchema>;

export const taxonomyLabelsResultSchema = z.array(resolvedTaxonomyLabelSchema);
export type TaxonomyLabelsResult = z.infer<typeof taxonomyLabelsResultSchema>;
