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
 * What every public list reads from its address (#2297, #2394, #2513): one value at most on each of the five axes,
 * `distans`, the order and the page. `/junior` reads exactly this, and `/lediga-jobb` this and `filter`.
 *
 * - each axis: one concept id; absent or empty means no value on that axis.
 * - `distans`: `on`; absent or empty means off.
 * - `sortBy`: `PublishedAtDesc` (the default) or `ExpiresAtAsc`; absent or empty means the default.
 * - `sida`: a whole number from 2; absent means 1, and `sida=1` is sent on to the same view without it.
 *
 * A value that cannot be one of these (a repeated key, an id with other characters, an empty or malformed `sida`,
 * `distans` or `sortBy` with another value) is no such page, decided here without asking the API. Whether a well-formed value names
 * a real kommun, län, group or code is the API's to say, and it answers a 404.
 */
export type PublicListAxes = { readonly [Axis in FilterAxis]: string | null };

export const PUBLIC_LIST_ORDERS = ["PublishedAtDesc", "ExpiresAtAsc"] as const;
export type PublicListOrder = (typeof PUBLIC_LIST_ORDERS)[number];
export const DEFAULT_PUBLIC_LIST_ORDER: PublicListOrder = DEFAULT_ORDER;

export interface PublicListQuery extends PublicListAxes {
  readonly remote: boolean;
  readonly sortBy: PublicListOrder;
  readonly page: number;
}

/** The whole list, newest first, page 1. */
export const WHOLE_PUBLIC_LIST: PublicListQuery = Object.freeze({
  occupationGroup: null,
  region: null,
  municipality: null,
  employmentType: null,
  worktimeExtent: null,
  remote: false,
  sortBy: DEFAULT_PUBLIC_LIST_ORDER,
  page: 1,
});

/**
 * - `query`: the view to render.
 * - `firstPage`: `sida=1` on an otherwise valid query; the page answers a 308 to the same view, whose page is 1.
 * - `noSuchPage`: a 404.
 */
export type PublicListParams<Query extends PublicListQuery = PublicListQuery> =
  | { readonly kind: "query"; readonly query: Query }
  | { readonly kind: "firstPage"; readonly query: Query }
  | { readonly kind: "noSuchPage" };

export type RawParam = string | string[] | undefined;
export type RawParams = Readonly<Record<string, RawParam>>;

export function parsePublicListParams(params: RawParams): PublicListParams {
  const axes: Partial<Record<FilterAxis, string | null>> = {};
  for (const axis of FILTER_AXES) {
    const value = singleParam(params[axis]);
    if (value === undefined) return { kind: "noSuchPage" };
    if (value !== null && !CONCEPT_ID_PATTERN.test(value)) return { kind: "noSuchPage" };
    axes[axis] = value;
  }

  const distans = singleParam(params[DISTANS_PARAM]);
  if (distans === undefined || (distans !== null && distans !== DISTANS_ON_VALUE)) return { kind: "noSuchPage" };

  const sortBy = singleParam(params.sortBy);
  if (sortBy === undefined || (sortBy !== null && !isPublicListOrder(sortBy))) return { kind: "noSuchPage" };

  const page = parseCataloguePageParam(params[PUBLIC_PAGE_PARAM]);
  if (page.kind === "noSuchPage") return { kind: "noSuchPage" };

  const query: PublicListQuery = {
    occupationGroup: axes.occupationGroup ?? null,
    region: axes.region ?? null,
    municipality: axes.municipality ?? null,
    employmentType: axes.employmentType ?? null,
    worktimeExtent: axes.worktimeExtent ?? null,
    remote: distans === DISTANS_ON_VALUE,
    sortBy: sortBy ?? DEFAULT_PUBLIC_LIST_ORDER,
    page: page.kind === "page" ? page.page : 1,
  };
  return page.kind === "redirectToFirst" ? { kind: "firstPage", query } : { kind: "query", query };
}

function isPublicListOrder(value: string): value is PublicListOrder {
  return (PUBLIC_LIST_ORDERS as readonly string[]).includes(value);
}

/** A key's one value; `null` when it is absent or empty, `undefined` when it repeats. */
export function singleParam(raw: RawParam): string | null | undefined {
  if (Array.isArray(raw)) return undefined;
  return raw === undefined || raw === "" ? null : raw;
}

/** Whether the query chooses anything on the five axes or `distans`. */
export function hasPublicFilter(query: PublicListQuery): boolean {
  return query.remote || FILTER_AXES.some((axis) => query[axis] !== null);
}

/** Whether the query sets anything the filter form holds: a filter, or an order other than the default. */
export function hasPublicChoice(query: PublicListQuery): boolean {
  return hasPublicFilter(query) || query.sortBy !== DEFAULT_PUBLIC_LIST_ORDER;
}

/**
 * A view's address below `path`. A default is left out, and the keys are written in the contract's one order (the axes,
 * `distans`, `sortBy`, the list's own keys, `sida` last), so one view has one address.
 */
export function publicListHref(
  path: `/${string}`,
  query: PublicListQuery,
  own: Readonly<Record<string, string>> = {}
): `/${string}` {
  const search = new URLSearchParams();
  writeAxes(search, query);
  if (query.remote) search.set(DISTANS_PARAM, DISTANS_ON_VALUE);
  if (query.sortBy !== DEFAULT_PUBLIC_LIST_ORDER) search.set("sortBy", query.sortBy);
  for (const [key, value] of Object.entries(own)) search.set(key, value);
  if (query.page > 1) search.set(PUBLIC_PAGE_PARAM, String(query.page));
  const qs = search.toString();
  return qs === "" ? path : `${path}?${qs}`;
}

/**
 * The query string of a public list's API read. The API reads `page`, not the page's `sida`, and `remote=true` for
 * `distans`. The order and the page come first, then the chosen axes in the contract's order, so one query is one request
 * line. Nothing else the visitor sent travels.
 */
export function publicListApiSearch(query: PublicListQuery): string {
  const search = new URLSearchParams({ sortBy: query.sortBy, page: String(query.page) });
  writeAxes(search, query);
  if (query.remote) search.set("remote", "true");
  return search.toString();
}

function writeAxes(search: URLSearchParams, query: PublicListQuery): void {
  for (const axis of FILTER_AXES) {
    const value = query[axis];
    if (value !== null) search.set(axis, value);
  }
}

/**
 * Whether two views are equal member by member. A member only one of them has makes them differ, so a query that gains a
 * member is `noindex` on any value but its default without an edit to the rule that asks (security-auditor's M2, #2297).
 */
export function isSameView<Query extends PublicListQuery>(a: Query, b: Query): boolean {
  const left = a as unknown as Readonly<Record<string, unknown>>;
  const right = b as unknown as Readonly<Record<string, unknown>>;
  return [...new Set([...Object.keys(left), ...Object.keys(right)])].every((member) => Object.is(left[member], right[member]));
}
