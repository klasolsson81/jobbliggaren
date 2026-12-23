import { DEFAULT_JUNIOR_IT_ORDER, JUNIOR_IT_PATH, juniorItHref, parseJuniorItParams, type JuniorItOrder } from "./junior-it-params";
import { parsePublicCatalogueParams, PUBLIC_CATALOGUE_PATH, publicCatalogueViewHref } from "./public-catalogue-url";
import type { PublicListParams, PublicListQuery, RawParams } from "./public-list-query";

/** A public list's view as the filter form holds it, with each list's own member. */
export interface PublicFilterQuery extends PublicListQuery {
  /** `/junior`'s order; the catalogue has one order and nothing to choose. */
  readonly sortBy?: JuniorItOrder;
  /** The catalogue's `filter=on`; `/junior` always sends its form. */
  readonly filterForm?: boolean;
}

interface PublicFilterList {
  readonly path: `/${string}`;
  /** The page's own parser, so the form and the page read one address the same way. */
  readonly parse: (params: RawParams) => PublicListParams<PublicFilterQuery>;
  readonly href: (query: PublicFilterQuery) => `/${string}`;
}

/**
 * The public lists the filter form serves (#2297, #2394). The form's client half looks its list up here by name, since a
 * Server Component cannot hand it a function.
 */
export const PUBLIC_FILTER_LISTS = {
  junior: {
    path: JUNIOR_IT_PATH,
    parse: parseJuniorItParams,
    href: (query) => juniorItHref({ ...query, sortBy: query.sortBy ?? DEFAULT_JUNIOR_IT_ORDER }),
  },
  catalogue: {
    path: PUBLIC_CATALOGUE_PATH,
    parse: parsePublicCatalogueParams,
    href: (query) => publicCatalogueViewHref({ ...query, filterForm: query.filterForm ?? false }),
  },
} as const satisfies Record<string, PublicFilterList>;

export type PublicFilterListName = keyof typeof PUBLIC_FILTER_LISTS;
