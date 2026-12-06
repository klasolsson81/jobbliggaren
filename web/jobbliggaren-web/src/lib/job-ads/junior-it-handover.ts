import { buildJobbHref, DEFAULT_SORT_BY, type JobbUrlState } from "./search-params";
import { JUNIOR_IT_PATH, juniorItHref, parseJuniorItParams } from "./junior-it-params";

/**
 * The two addresses a request for the open junior list can be sent on to (#2284): the list's own, and the search
 * page with the junior filter, for a visitor who is signed in.
 *
 * Both are built from the one parse the page itself uses, `parseJuniorItParams`, and from nothing else the request
 * carried (#2297, security-auditor's M4). So the proxy sends on only a request whose every key the page reads is well
 * formed, and only those values travel: at most one concept id on each of the five axes, `distans`, and one of two
 * orders. Whether an id names a real kommun, län, group or code is not checked here, and the signed-in `/jobb` offers
 * every one of them. A free-text query, an employer, an occupation name, a parked key, a match grade, a page and every
 * key the page does not read are left behind.
 */
export interface JuniorItHandover {
  /** The list's canonical address for the query (`juniorItHref`), on its first page when `sida=1` was asked for. */
  readonly junior: `/${string}`;
  /**
   * `/jobb` with the junior filter, the list's axes, `distans` and its order (`buildJobbHref`). The page is not
   * carried: the two lists are not the same set (ADR 0186 A4), so page N of one is no page of the other.
   */
  readonly jobb: string;
}

/** Null unless the path is exactly the list's and the page would not answer the query's form with its 404. */
export function juniorItHandover(url: Pick<URL, "pathname" | "searchParams">): JuniorItHandover | null {
  if (url.pathname !== JUNIOR_IT_PATH) return null;

  const params = parseJuniorItParams(asPageSearchParams(url.searchParams));
  if (params.kind === "noSuchPage") return null;

  const { query } = params;
  return {
    junior: juniorItHref(query),
    jobb: buildJobbHref({
      ...NO_FILTER,
      occupationGroup: one(query.occupationGroup),
      region: one(query.region),
      municipality: one(query.municipality),
      employmentType: one(query.employmentType),
      worktimeExtent: one(query.worktimeExtent),
      remote: query.remote,
      junior: true,
      sortBy: query.sortBy,
    }),
  };
}

const NO_FILTER: JobbUrlState = {
  q: "",
  occupationGroup: [],
  occupationName: [],
  region: [],
  municipality: [],
  remote: false,
  junior: false,
  employmentType: [],
  worktimeExtent: [],
  matchGrades: [],
  sortBy: DEFAULT_SORT_BY,
};

function one(value: string | null): string[] {
  return value === null ? [] : [value];
}

/** The shape Next gives a page's `searchParams`: a key's one value, or all of them when it repeats. */
function asPageSearchParams(params: URLSearchParams): Record<string, string | string[]> {
  const shaped: Record<string, string | string[]> = {};
  for (const key of new Set(params.keys())) {
    const values = params.getAll(key);
    const [only] = values;
    shaped[key] = values.length === 1 && only !== undefined ? only : values;
  }
  return shaped;
}
