import { absoluteUrl } from "@/lib/site-url";
import { DEFAULT_ORDER } from "./job-ad-url-contract";
import {
  isSameView,
  parsePublicListParams,
  publicListHref,
  singleParam,
  WHOLE_PUBLIC_LIST,
  type PublicListParams,
  type PublicListQuery,
  type RawParams,
} from "./public-list-query";

/**
 * The open junior IT list's address, `/junior` (ADR 0186), and how its parameters are read (#2297). The axes, `distans`
 * and `sortBy` carry `/jobb`'s names and values (`job-ad-url-contract`), so the list can hand a visitor on to `/jobb`
 * with the same filter; the page key is the public lists' `sida`.
 *
 * - the five axes, `distans` and `sida`: as every public list reads them (`parsePublicListParams`).
 * - `sortBy`: `PublishedAtDesc` (the default) or `ExpiresAtAsc`; absent or empty means the default. A repeated key or an
 *   unknown order is no such page.
 *
 * Every other key is ignored, a stale `page` included.
 */
export const JUNIOR_IT_PATH = "/junior" as const;

export const JUNIOR_IT_ORDERS = ["PublishedAtDesc", "ExpiresAtAsc"] as const;
export type JuniorItOrder = (typeof JUNIOR_IT_ORDERS)[number];
export const DEFAULT_JUNIOR_IT_ORDER: JuniorItOrder = DEFAULT_ORDER;

export interface JuniorItQuery extends PublicListQuery {
  readonly sortBy: JuniorItOrder;
}

/** The whole list, newest first, page 1: the one view that may be indexed. */
export const DEFAULT_JUNIOR_IT_QUERY: JuniorItQuery = Object.freeze({
  ...WHOLE_PUBLIC_LIST,
  sortBy: DEFAULT_JUNIOR_IT_ORDER,
});

export type JuniorItParams = PublicListParams<JuniorItQuery>;

export function parseJuniorItParams(params: RawParams): JuniorItParams {
  const sortBy = singleParam(params.sortBy);
  if (sortBy === undefined || (sortBy !== null && !isJuniorItOrder(sortBy))) return { kind: "noSuchPage" };

  const parsed = parsePublicListParams(params);
  return parsed.kind === "noSuchPage"
    ? parsed
    : { kind: parsed.kind, query: { ...parsed.query, sortBy: sortBy ?? DEFAULT_JUNIOR_IT_ORDER } };
}

function isJuniorItOrder(value: string): value is JuniorItOrder {
  return (JUNIOR_IT_ORDERS as readonly string[]).includes(value);
}

/** The list's address for a query. The default order is left out, as every default is (`publicListHref`). */
export function juniorItHref(query: JuniorItQuery): `/${string}` {
  return publicListHref(JUNIOR_IT_PATH, query, query.sortBy === DEFAULT_JUNIOR_IT_ORDER ? {} : { sortBy: query.sortBy });
}

/**
 * Whether search engines may index this view of the list (ADR 0166, the Amendment 2026-11-22; Klas, "Ja, bara
 * förstasidan"; #2297, security-auditor's M2): only a query structurally equal to {@link DEFAULT_JUNIOR_IT_QUERY}. A
 * member the query gains is `noindex` on any value but its default, without an edit here. The floor is the other half
 * of the rule, and only the API can tell whether it holds.
 */
export function isIndexableJuniorItView(query: JuniorItQuery): boolean {
  return isSameView(query, DEFAULT_JUNIOR_IT_QUERY);
}

/** The indexable view's absolute address: its canonical, and its `loc` in the sitemap. */
export function publicJuniorUrl(): string {
  return absoluteUrl(JUNIOR_IT_PATH);
}
