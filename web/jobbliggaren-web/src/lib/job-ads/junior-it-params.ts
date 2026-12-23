import { absoluteUrl } from "@/lib/site-url";
import {
  isSameView,
  parsePublicListParams,
  publicListHref,
  WHOLE_PUBLIC_LIST,
  type PublicListParams,
  type PublicListQuery,
  type RawParams,
} from "./public-list-query";

/**
 * The open junior IT list's address, `/junior` (ADR 0186), and how its parameters are read (#2297): exactly what every
 * public list reads (`parsePublicListParams`). The axes, `distans` and `sortBy` carry `/jobb`'s names and values
 * (`job-ad-url-contract`), so the list can hand a visitor on to `/jobb` with the same filter; the page key is the public
 * lists' `sida`. Every other key is ignored, a stale `page` included.
 */
export const JUNIOR_IT_PATH = "/junior" as const;

export type JuniorItQuery = PublicListQuery;

/** The whole list, newest first, page 1: the one view that may be indexed. */
export const DEFAULT_JUNIOR_IT_QUERY: JuniorItQuery = WHOLE_PUBLIC_LIST;

export type JuniorItParams = PublicListParams<JuniorItQuery>;

export function parseJuniorItParams(params: RawParams): JuniorItParams {
  return parsePublicListParams(params);
}

/** The list's address for a query. */
export function juniorItHref(query: JuniorItQuery): `/${string}` {
  return publicListHref(JUNIOR_IT_PATH, query);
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
