import { Q_MIN_LENGTH } from "@/lib/dto/job-ads";
import { DEFAULT_SORT_BY, normalizeParked, type JobbUrlState } from "./search-params";
import { positiveQ } from "./search-text-grammar";

/**
 * What makes two searches one entry in Senaste sökningar: the axes and the sort the backend stores
 * (`RecentSearchCaptureGate`, `FilterHashCalculator`), in any order. The view choices, the match
 * grades and the set-aside chips are not part of it. The backend still decides what is stored; this
 * only recognises a search the list already holds.
 */
export function searchIdentity(search: JobbUrlState): string {
  const axis = (values: ReadonlyArray<string>) => [...new Set(values)].sort();
  // A sort by match, or by relevance with no word to rank by, is stored as newest first.
  const ranked =
    search.sortBy === "MatchDesc" ||
    (search.sortBy === "Relevance" && positiveQ(search.q).length < Q_MIN_LENGTH);
  return JSON.stringify([
    search.q.trim(),
    axis(search.occupationGroup),
    axis(search.occupationName),
    axis(search.region),
    axis(search.municipality),
    axis(search.employmentType),
    axis(search.worktimeExtent),
    axis(search.employer ?? []),
    search.remote,
    // A junior search is never stored (#2261), so it equals no entry.
    search.junior,
    ranked ? DEFAULT_SORT_BY : search.sortBy,
  ]);
}

/**
 * Whether `search` is one of the searches in `identities`. Setting a chip aside only narrows the view
 * of a search (ADR 0060 Amendment 2026-12-01), so the search with its set-aside values back counts too.
 */
export function isOneOfSearches(
  search: JobbUrlState,
  identities: ReadonlyArray<string>,
): boolean {
  const parked = normalizeParked(search, search.parked);
  const whole: JobbUrlState = {
    ...search,
    region: [...search.region, ...parked.region],
    municipality: [...search.municipality, ...parked.municipality],
    occupationGroup: [...search.occupationGroup, ...parked.occupationGroup],
    occupationName: [...search.occupationName, ...parked.occupationName],
    employmentType: [...search.employmentType, ...parked.employmentType],
    remote: search.remote || parked.remote,
  };
  return identities.includes(searchIdentity(search)) || identities.includes(searchIdentity(whole));
}
