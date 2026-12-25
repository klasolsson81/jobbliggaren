import { startTransition, use, useEffect, useMemo, useState, type ReactNode } from "react";
import { JobbNavigation } from "@/components/job-ads/jobb-navigation";
import type { RecentJobSearchDto } from "@/lib/dto/recent-searches";
import { isListMatchGrade } from "@/lib/dto/job-ad-match";
import { jobAdSortBySchema } from "@/lib/dto/job-ads";
import {
  DISTANS_ON_VALUE,
  EMPTY_PARKED,
  JUNIOR_ON_VALUE,
  MATCHNING_OFF_VALUE,
  parseEmployerParam,
  parseParkedParams,
  parseQParam,
  RELATERADE_ON_VALUE,
  STATUS_ON_VALUE,
  toStringList,
  type JobbUrlState,
} from "@/lib/job-ads/search-params";
import { onJobbArrival, type Arrival } from "./jobb-router";

export const EMPTY_SEARCH: JobbUrlState = {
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
  matchningOff: false,
  includeRelated: false,
  hideApplied: false,
  onlyMatched: false,
  employer: [],
  sortBy: "PublishedAtDesc",
  parked: EMPTY_PARKED,
};

const NO_SEARCHES: ReadonlyArray<RecentJobSearchDto> = [];

/**
 * Stands in for the page: renders the controls under the real `JobbNavigation`, at `urlState` first and then
 * wherever `jobb-router.ts` is told to go. Rendering it again with another `urlState` is an arrival from
 * outside the controls (a link, Back).
 *
 * `children` as a function gets the search the page was rendered for, to read a control's props from as the page
 * does. While a navigation is held those props still belong to the search before it, though the shared state has
 * moved on: a test that hands over every name at once cannot see a control that asks for one too early.
 */
export function JobbPage({
  urlState,
  recentSearches = NO_SEARCHES,
  children,
}: {
  urlState?: Partial<JobbUrlState>;
  recentSearches?: ReadonlyArray<RecentJobSearchDto>;
  children: ReactNode | ((landed: JobbUrlState) => ReactNode);
}) {
  const [arrival, setArrival] = useState<Arrival | null>(null);
  const [given, setGiven] = useState(urlState);
  if (given !== urlState) {
    setGiven(urlState);
    setArrival(null);
  }
  useEffect(() => onJobbArrival((next) => startTransition(() => setArrival(next))), []);
  const address = arrival instanceof Promise ? use(arrival) : arrival;
  // One object per arrival, as the page hands over one per render of its own.
  const search = useMemo(
    () => (address === null ? { ...EMPTY_SEARCH, ...urlState } : parseJobbHref(address.href)),
    [address, urlState],
  );
  return (
    <JobbNavigation urlState={search} recentSearches={recentSearches}>
      {typeof children === "function" ? children(search) : children}
    </JobbNavigation>
  );
}

/** Reads a /jobb address with the page's own parsers. */
function parseJobbHref(href: string): JobbUrlState {
  const params = new URL(href, "http://localhost").searchParams;
  const list = (key: string) => toStringList(params.get(key) ?? undefined);
  const active = {
    region: list("region"),
    municipality: list("municipality"),
    occupationGroup: list("occupationGroup"),
    occupationName: list("occupationName"),
    employmentType: list("employmentType"),
    remote: params.get("distans") === DISTANS_ON_VALUE,
  };
  const sort = jobAdSortBySchema.safeParse(params.get("sortBy"));
  return {
    ...active,
    q: parseQParam(params.get("q") ?? undefined) ?? "",
    junior: params.get("junior") === JUNIOR_ON_VALUE,
    worktimeExtent: list("worktimeExtent"),
    matchGrades: list("matchGrades").filter(isListMatchGrade),
    matchningOff: params.get("matchning") === MATCHNING_OFF_VALUE,
    includeRelated: params.get("relaterade") === RELATERADE_ON_VALUE,
    hideApplied: params.get("doljAnsokta") === STATUS_ON_VALUE,
    onlyMatched: params.get("baraMatchade") === STATUS_ON_VALUE,
    employer: parseEmployerParam(params.get("employer") ?? undefined),
    sortBy: sort.success ? sort.data : "PublishedAtDesc",
    pageSize: params.get("pageSize") ?? undefined,
    parked: parseParkedParams(Object.fromEntries(params), active),
  };
}
