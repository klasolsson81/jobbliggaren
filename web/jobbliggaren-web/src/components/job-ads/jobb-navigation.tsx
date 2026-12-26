"use client";

// "use client": it holds the state the /jobb controls share, and it navigates.

import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useOptimistic,
  useRef,
  useState,
  useTransition,
  type ReactNode,
  type RefObject,
} from "react";
import { useRouter } from "next/navigation";
import type { RecentJobSearchDto } from "@/lib/dto/recent-searches";
import { recentSearchState } from "@/lib/job-ads/recent-search-href";
import { isOneOfSearches, searchIdentity } from "@/lib/job-ads/search-identity";
import { buildJobbHref, sortFor, type JobbUrlState } from "@/lib/job-ads/search-params";
import type { Choice } from "@/lib/job-ads/tokenize";
import { publishTotalCount } from "@/lib/job-ads/total-count-store";

/** The Server Action that stores a search; the caller passes it, so who may store stays in sight there. */
export type StoreSearch = (search: JobbUrlState) => Promise<{ stored: boolean }>;
/** Hears the answer for the search that was handed to the store. */
export type StoreAnswered = (search: JobbUrlState, stored: boolean) => void;

/** #2579 — the search field's part in another control's choice. */
export interface FieldTyping {
  /** The search `chosen` with what is unfinished in the field added, and `settle`, which makes the field show it. */
  finish: (chosen: JobbUrlState, choice?: Choice) => { next: JobbUrlState; settle: () => void };
  /** Whether a click on one of `names` takes a word of `counted`, the search words a click on the others leaves. */
  beginsOneOf: (names: ReadonlyArray<string>, counted: string) => boolean;
}

interface JobbNavigationValue {
  /** The search the user has asked for: the URL's, or the one a navigation still loading will bring. */
  state: JobbUrlState;
  /** The search of the page on screen. What the page sends beside it, such as the chips' names, covers this one. */
  landed: JobbUrlState;
  /** Whether a choice of the user's is still loading. */
  isLoading: boolean;
  /** Whether that search is in Senaste sökningar, or on its way there. */
  isSaved: boolean;
  /**
   * Goes to `next`, together with what is unfinished in the search field (#2579). `store` is given for a
   * deliberate search only (ADR 0060); it runs once the page has arrived, because Next shows no navigation
   * before a Server Action called after it answers. `choice` is the visible name of the value clicked, or of
   * each when one click has several, on tick and untick alike: a word that is only the beginning of it counts
   * as that click.
   */
  navigate: (next: JobbUrlState, mode: "push" | "replace", store?: StoreSearch, choice?: Choice) => void;
  /** Goes to `next` as it is: for the field's own searches, and for a control that clears the search words. */
  navigateExactly: (
    next: JobbUrlState,
    mode: "push" | "replace",
    store?: StoreSearch,
    answered?: StoreAnswered,
  ) => void;
  /**
   * The search `navigate` would go to, for counting it. `exact` is false when the choice of one of `names` would search
   * other words. Changes nothing. Call it from an event, not while rendering.
   */
  withTyping: (search: JobbUrlState, names: ReadonlyArray<string>) => { search: JobbUrlState; exact: boolean };
  /** Where the search field registers its part. Empty on a page without the field. */
  fieldTypingRef: RefObject<FieldTyping | null>;
  /** Stores `search` where the user is, without navigating. Answers whether it was stored. */
  save: (search: JobbUrlState, store: StoreSearch) => Promise<boolean>;
}

const JobbNavigationContext = createContext<JobbNavigationValue | null>(null);

/**
 * The one owner of /jobb's URL state in the browser (#2373, #2215). The search field, the filter row,
 * the chips and the sort select each write the whole URL. While each kept its own copy, a second
 * control used before the page had loaded built its URL without the first one's choice, and the
 * choice was lost.
 *
 * Every control reads `state`, changes its own part and calls `navigate`. The overlay and the router
 * call share one transition, so the overlay lasts exactly as long as the navigation: a second choice
 * builds on the first, and Back while loading drops both.
 *
 * A word half typed in the search field is part of what the user has asked for, so `navigate` takes it
 * along (#2579). The field registers how through `fieldTypingRef`.
 *
 * A plain link followed while a choice is loading (an ad, a page number) still replaces that choice:
 * it names its own address.
 */
export function JobbNavigation({
  urlState,
  recentSearches,
  children,
}: {
  /** The page's own reading of the URL, a new object per render of the page. */
  urlState: JobbUrlState;
  recentSearches: ReadonlyArray<RecentJobSearchDto>;
  children: ReactNode;
}) {
  const router = useRouter();
  const [isPending, startTransition] = useTransition();

  // `push` remembers that the navigation under way adds a history entry. The field replaces, and a
  // replace that takes over a push still loading must push, or Back would skip the page the user is on.
  const landed = useMemo(() => ({ state: urlState, push: false }), [urlState]);
  const [current, setCurrent] = useOptimistic(
    landed,
    (_landed, next: { state: JobbUrlState; push: boolean }) => next,
  );

  // The latest search handed to the store. It counts as saved from the start, so the offer to save it
  // does not flash by; an answer that nothing was stored withdraws it. Once the page's own list holds
  // the search the list alone decides, so removing it from the list offers it again.
  const [latestStore, setLatestStore] = useState<{ identity: string; stored: boolean } | null>(null);
  const savedIdentities = useMemo(
    () => recentSearches.map((item) => searchIdentity(recentSearchState(item))),
    [recentSearches],
  );
  if (latestStore?.stored && savedIdentities.includes(latestStore.identity)) setLatestStore(null);

  const save = useCallback(async (search: JobbUrlState, store: StoreSearch) => {
    const attempt = { identity: searchIdentity(search), stored: false };
    setLatestStore(attempt);
    // A call that never answers (a lost network, an action a release retired) stored nothing.
    const { stored } = await store(search).catch(() => ({ stored: false }));
    setLatestStore((latest) =>
      latest !== attempt ? latest : stored ? { ...attempt, stored } : null,
    );
    return stored;
  }, []);

  const waitingStores = useRef<Array<() => void>>([]);
  const runWaitingStores = useCallback(() => {
    for (const run of waitingStores.current.splice(0)) run();
  }, []);
  useEffect(() => {
    if (!isPending) runWaitingStores();
  }, [isPending, runWaitingStores]);

  useEffect(
    () => () => {
      // Leaving /jobb before the page arrived: the search was still made on purpose.
      runWaitingStores();
      publishTotalCount(null);
    },
    [runWaitingStores],
  );

  const fieldTypingRef = useRef<FieldTyping | null>(null);

  function navigate(chosen: JobbUrlState, mode: "push" | "replace", store?: StoreSearch, choice?: Choice) {
    const finished = fieldTypingRef.current?.finish(chosen, choice);
    finished?.settle();
    navigateExactly(finished?.next ?? chosen, mode, store);
  }

  function withTyping(search: JobbUrlState, names: ReadonlyArray<string>) {
    const field = fieldTypingRef.current;
    const next = field?.finish(search).next ?? search;
    return { search: next, exact: field?.beginsOneOf(names, next.q) !== true };
  }

  function navigateExactly(
    asked: JobbUrlState,
    mode: "push" | "replace",
    store?: StoreSearch,
    answered?: StoreAnswered,
  ) {
    // The control that took the last word away knows nothing of the sort by relevance to it.
    const next = { ...asked, sortBy: sortFor(asked.q, asked.sortBy) };
    const push = mode === "push" || current.push;
    if (store) {
      setLatestStore({ identity: searchIdentity(next), stored: false });
      waitingStores.current.push(() => void save(next, store).then((stored) => answered?.(next, stored)));
    }
    startTransition(() => {
      setCurrent({ state: next, push });
      router[push ? "push" : "replace"](buildJobbHref(next), { scroll: false });
    });
  }

  const known = latestStore === null ? savedIdentities : [...savedIdentities, latestStore.identity];
  return (
    <JobbNavigationContext.Provider
      value={{
        state: current.state,
        landed: urlState,
        isLoading: isPending,
        isSaved: isOneOfSearches(current.state, known),
        navigate,
        navigateExactly,
        withTyping,
        fieldTypingRef,
        save,
      }}
    >
      {children}
    </JobbNavigationContext.Provider>
  );
}

export function useJobbNavigation(): JobbNavigationValue {
  const value = useContext(JobbNavigationContext);
  if (value === null) throw new Error("useJobbNavigation needs <JobbNavigation> above it");
  return value;
}
