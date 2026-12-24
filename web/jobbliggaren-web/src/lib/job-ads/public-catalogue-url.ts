import { absoluteUrl } from "@/lib/site-url";
import {
  hasPublicChoice,
  isSameView,
  parsePublicListParams,
  publicListHref,
  singleParam,
  WHOLE_PUBLIC_LIST,
  type PublicListParams,
  type PublicListQuery,
  type RawParams,
} from "./public-list-query";

/** The public catalogue's one path (ADR 0176 F1). Nothing lives below it in S5. */
export const PUBLIC_CATALOGUE_PATH = "/lediga-jobb" as const;

/**
 * The key that asks for the filter form on the whole list, `filter=on` (#2394). Production's options are about 290
 * kommuner and 390 occupation groups, which put the page over ADR 0045's document budget, so the whole list is sent
 * without them and fetches this view when the visitor opens the filters. A view with a chosen filter or the other
 * order always has the form and leaves the key out.
 */
export const FILTER_FORM_PARAM = "filter" as const;
const FILTER_FORM_VALUE = "on";

export interface PublicCatalogueQuery extends PublicListQuery {
  /** The form was asked for with `filter=on`. */
  readonly filterForm: boolean;
}

/** The whole catalogue, page 1, with the filter form left out. */
export const WHOLE_CATALOGUE: PublicCatalogueQuery = Object.freeze({ ...WHOLE_PUBLIC_LIST, filterForm: false });

/** Reads `/lediga-jobb`'s address: what every public list reads, and `filter`, whose only value is `on`. */
export function parsePublicCatalogueParams(params: RawParams): PublicListParams<PublicCatalogueQuery> {
  const form = singleParam(params[FILTER_FORM_PARAM]);
  if (form === undefined || (form !== null && form !== FILTER_FORM_VALUE)) return { kind: "noSuchPage" };

  const parsed = parsePublicListParams(params);
  return parsed.kind === "noSuchPage"
    ? parsed
    : { kind: parsed.kind, query: { ...parsed.query, filterForm: form === FILTER_FORM_VALUE } };
}

/** Whether the view carries the filter form with its options. */
export function showsFilterForm(query: PublicCatalogueQuery): boolean {
  return query.filterForm || hasPublicChoice(query);
}

/**
 * A catalogue view's address on the site (#2394): the chosen filter and order or `filter=on`, then `?sida=n` from page 2. The
 * pager, the filter form, the `sida=1` redirect, the canonical and the sitemap entry all come from here, so they cannot
 * differ.
 */
export function publicCatalogueViewHref(query: PublicCatalogueQuery): `/${string}` {
  const asksForForm = query.filterForm && !hasPublicChoice(query);
  return publicListHref(PUBLIC_CATALOGUE_PATH, query, asksForForm ? { [FILTER_FORM_PARAM]: FILTER_FORM_VALUE } : {});
}

/** A page of the whole catalogue: page 1 is the bare path. */
export function publicCatalogueHref(page: number): `/${string}` {
  return publicCatalogueViewHref({ ...WHOLE_CATALOGUE, page });
}

/** The absolute form of {@link publicCatalogueHref}: the page's canonical, and page 1's `loc` in the sitemap. */
export function publicCatalogueUrl(page: number): string {
  return absoluteUrl(publicCatalogueHref(page));
}

/**
 * Whether search engines may index this view: every page of the whole catalogue and nothing else (ADR 0166 trigger 12,
 * ADR 0176 D14 trigger 1). A filtered view, the other order (#2513) and `filter=on` are `noindex` with no canonical, and so
 * is a member the query gains later, on any value but its default.
 */
export function isIndexableCatalogueView(query: PublicCatalogueQuery): boolean {
  return isSameView({ ...query, page: WHOLE_CATALOGUE.page }, WHOLE_CATALOGUE);
}
