import { absoluteUrl } from "@/lib/site-url";
import { parseCataloguePageParam } from "./catalogue-page-param";
import {
  CONCEPT_ID_PATTERN,
  DEFAULT_ORDER,
  DISTANS_ON_VALUE,
  DISTANS_PARAM,
  FILTER_AXES,
  PUBLIC_PAGE_PARAM,
  type FilterAxis,
} from "./job-ad-url-contract";

/**
 * The open junior IT list's address, `/junior` (ADR 0186), and how its parameters are read (#2297). The axes, `distans`
 * and `sortBy` carry `/jobb`'s names and values (`job-ad-url-contract`), so the list can hand a visitor on to `/jobb`
 * with the same filter; the page key is the public lists' `sida`.
 *
 * - each of the five axes: one concept id; absent or empty means no value on that axis.
 * - `distans`: `on`; absent or empty means off.
 * - `sortBy`: `PublishedAtDesc` (the default) or `ExpiresAtAsc`; absent or empty means the default.
 * - `sida`: a whole number from 2; absent means 1, and `sida=1` is sent on to the same view without it.
 *
 * A value that cannot be one of these (a repeated key, an id with other characters, an empty or malformed `sida`, an
 * unknown order, `distans` with another value) is no such page, decided here without asking the API. Every other key is
 * ignored, a stale `page` included. Whether a well-formed value names a real kommun, län, group or code is the API's to
 * say, and it answers a 404.
 */
export const JUNIOR_IT_PATH = "/junior" as const;

export const JUNIOR_IT_ORDERS = ["PublishedAtDesc", "ExpiresAtAsc"] as const;
export type JuniorItOrder = (typeof JUNIOR_IT_ORDERS)[number];
export const DEFAULT_JUNIOR_IT_ORDER: JuniorItOrder = DEFAULT_ORDER;

/** One value at most on each axis; `null` is none. */
export type JuniorItAxes = { readonly [Axis in FilterAxis]: string | null };

export interface JuniorItQuery extends JuniorItAxes {
  readonly remote: boolean;
  readonly sortBy: JuniorItOrder;
  readonly page: number;
}

/** The whole list, newest first, page 1: the one view that may be indexed. */
export const DEFAULT_JUNIOR_IT_QUERY: JuniorItQuery = Object.freeze({
  occupationGroup: null,
  region: null,
  municipality: null,
  employmentType: null,
  worktimeExtent: null,
  remote: false,
  sortBy: DEFAULT_JUNIOR_IT_ORDER,
  page: 1,
});

/**
 * - `query`: the view to render.
 * - `firstPage`: `sida=1` on an otherwise valid query; the page answers a 308 to `juniorItHref(query)`, whose page is 1.
 * - `noSuchPage`: a 404.
 */
export type JuniorItParams =
  | { readonly kind: "query"; readonly query: JuniorItQuery }
  | { readonly kind: "firstPage"; readonly query: JuniorItQuery }
  | { readonly kind: "noSuchPage" };

type Raw = string | string[] | undefined;

const NO_SUCH_PAGE: JuniorItParams = { kind: "noSuchPage" };

export function parseJuniorItParams(params: Readonly<Record<string, Raw>>): JuniorItParams {
  const axes: Partial<Record<FilterAxis, string | null>> = {};
  for (const axis of FILTER_AXES) {
    const value = single(params[axis]);
    if (value === undefined) return NO_SUCH_PAGE;
    if (value !== null && !CONCEPT_ID_PATTERN.test(value)) return NO_SUCH_PAGE;
    axes[axis] = value;
  }

  const distans = single(params[DISTANS_PARAM]);
  if (distans === undefined || (distans !== null && distans !== DISTANS_ON_VALUE)) return NO_SUCH_PAGE;

  const sortBy = single(params.sortBy);
  if (sortBy === undefined || (sortBy !== null && !isJuniorItOrder(sortBy))) return NO_SUCH_PAGE;

  const page = parseCataloguePageParam(params[PUBLIC_PAGE_PARAM]);
  if (page.kind === "noSuchPage") return NO_SUCH_PAGE;

  const query: JuniorItQuery = {
    occupationGroup: axes.occupationGroup ?? null,
    region: axes.region ?? null,
    municipality: axes.municipality ?? null,
    employmentType: axes.employmentType ?? null,
    worktimeExtent: axes.worktimeExtent ?? null,
    remote: distans === DISTANS_ON_VALUE,
    sortBy: sortBy ?? DEFAULT_JUNIOR_IT_ORDER,
    page: page.kind === "page" ? page.page : 1,
  };
  return page.kind === "redirectToFirst" ? { kind: "firstPage", query } : { kind: "query", query };
}

/** A key's one value; `null` when it is absent or empty, `undefined` when it repeats. */
function single(raw: Raw): string | null | undefined {
  if (Array.isArray(raw)) return undefined;
  return raw === undefined || raw === "" ? null : raw;
}

function isJuniorItOrder(value: string): value is JuniorItOrder {
  return (JUNIOR_IT_ORDERS as readonly string[]).includes(value);
}

/**
 * The list's address for a query. A default is left out, and the keys are written in the contract's one order — the
 * axes, `distans`, the order, `sida` last — so one view has one address.
 */
export function juniorItHref(query: JuniorItQuery): `/${string}` {
  const search = new URLSearchParams();
  for (const axis of FILTER_AXES) {
    const value = query[axis];
    if (value !== null) search.set(axis, value);
  }
  if (query.remote) search.set(DISTANS_PARAM, DISTANS_ON_VALUE);
  if (query.sortBy !== DEFAULT_JUNIOR_IT_ORDER) search.set("sortBy", query.sortBy);
  if (query.page > 1) search.set(PUBLIC_PAGE_PARAM, String(query.page));
  const qs = search.toString();
  return qs === "" ? JUNIOR_IT_PATH : `${JUNIOR_IT_PATH}?${qs}`;
}

/** Whether the query chooses anything on the five axes or `distans`. */
export function hasJuniorItFilter(query: JuniorItQuery): boolean {
  return query.remote || FILTER_AXES.some((axis) => query[axis] !== null);
}

/**
 * Whether search engines may index this view of the list (ADR 0166, the Amendment 2026-11-22; Klas, "Ja, bara
 * förstasidan"; #2297, security-auditor's M2): only a query structurally equal to {@link DEFAULT_JUNIOR_IT_QUERY}. A
 * member the query gains is `noindex` on any value but its default, without an edit here. The floor is the other half
 * of the rule, and only the API can tell whether it holds.
 */
export function isIndexableJuniorItView(query: JuniorItQuery): boolean {
  const members = new Set<string>([...Object.keys(query), ...Object.keys(DEFAULT_JUNIOR_IT_QUERY)]);
  const actual = query as unknown as Readonly<Record<string, unknown>>;
  const indexable = DEFAULT_JUNIOR_IT_QUERY as unknown as Readonly<Record<string, unknown>>;
  return [...members].every((member) => Object.is(actual[member], indexable[member]));
}

/** The indexable view's absolute address: its canonical, and its `loc` in the sitemap. */
export function publicJuniorUrl(): string {
  return absoluteUrl(JUNIOR_IT_PATH);
}
