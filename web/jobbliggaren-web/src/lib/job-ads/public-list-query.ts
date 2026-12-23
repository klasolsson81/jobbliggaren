import { parseCataloguePageParam } from "./catalogue-page-param";
import {
  CONCEPT_ID_PATTERN,
  DISTANS_ON_VALUE,
  DISTANS_PARAM,
  FILTER_AXES,
  PUBLIC_PAGE_PARAM,
  type FilterAxis,
} from "./job-ad-url-contract";

/**
 * What every public list reads from its address (#2297, #2394): one value at most on each of the five axes, `distans`
 * and the page. `/lediga-jobb` reads exactly this, and `/junior` this and an order of its own.
 *
 * - each axis: one concept id; absent or empty means no value on that axis.
 * - `distans`: `on`; absent or empty means off.
 * - `sida`: a whole number from 2; absent means 1, and `sida=1` is sent on to the same view without it.
 *
 * A value that cannot be one of these (a repeated key, an id with other characters, an empty or malformed `sida`,
 * `distans` with another value) is no such page, decided here without asking the API. Whether a well-formed value names
 * a real kommun, län, group or code is the API's to say, and it answers a 404.
 */
export type PublicListAxes = { readonly [Axis in FilterAxis]: string | null };

export interface PublicListQuery extends PublicListAxes {
  readonly remote: boolean;
  readonly page: number;
}

/** The whole list, page 1. */
export const WHOLE_PUBLIC_LIST: PublicListQuery = Object.freeze({
  occupationGroup: null,
  region: null,
  municipality: null,
  employmentType: null,
  worktimeExtent: null,
  remote: false,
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

  const page = parseCataloguePageParam(params[PUBLIC_PAGE_PARAM]);
  if (page.kind === "noSuchPage") return { kind: "noSuchPage" };

  const query: PublicListQuery = {
    occupationGroup: axes.occupationGroup ?? null,
    region: axes.region ?? null,
    municipality: axes.municipality ?? null,
    employmentType: axes.employmentType ?? null,
    worktimeExtent: axes.worktimeExtent ?? null,
    remote: distans === DISTANS_ON_VALUE,
    page: page.kind === "page" ? page.page : 1,
  };
  return page.kind === "redirectToFirst" ? { kind: "firstPage", query } : { kind: "query", query };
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

/**
 * A view's address below `path`. A default is left out, and the keys are written in the contract's one order (the axes,
 * `distans`, the list's own keys, `sida` last), so one view has one address.
 */
export function publicListHref(
  path: `/${string}`,
  query: PublicListQuery,
  own: Readonly<Record<string, string>> = {}
): `/${string}` {
  const search = new URLSearchParams();
  writeAxes(search, query);
  if (query.remote) search.set(DISTANS_PARAM, DISTANS_ON_VALUE);
  for (const [key, value] of Object.entries(own)) search.set(key, value);
  if (query.page > 1) search.set(PUBLIC_PAGE_PARAM, String(query.page));
  const qs = search.toString();
  return qs === "" ? path : `${path}?${qs}`;
}

/** Adds the filter to an API read. The API takes `remote=true` for `distans`. */
export function writeApiFilter(search: URLSearchParams, query: PublicListQuery): void {
  writeAxes(search, query);
  if (query.remote) search.set("remote", "true");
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
