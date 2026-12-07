import { CONCEPT_ID_PATTERN } from "@/lib/dto/job-ads";

/**
 * The query contract `/jobb` and the public lists share (#2297, ADR 0190 D1 item 3): the filter axes' names, the
 * `distans` flag, the concept-id grammar, the default order and one key order. One address means one filter on every
 * surface, and `/junior` hands a visitor on to `/jobb` with the same keys.
 */
export { CONCEPT_ID_PATTERN };

/** The list axes, in the order every surface writes them. `distans` follows them. */
export const FILTER_AXES = ["occupationGroup", "region", "municipality", "employmentType", "worktimeExtent"] as const;
export type FilterAxis = (typeof FILTER_AXES)[number];

/**
 * The remote flag. Only `on` is written, and off is the key's absence. The API binds a `bool`, so the wire form is
 * `remote=true`.
 */
export const DISTANS_PARAM = "distans";
export const DISTANS_ON_VALUE = "on";

export const DEFAULT_ORDER = "PublishedAtDesc" as const;

/** A public list's page key. `/jobb` keeps `page`, and the API reads `page` on both. */
export const PUBLIC_PAGE_PARAM = "sida";
