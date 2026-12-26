"use client";

import { useEffect, useRef, useState } from "react";
import {
  facetCountsSchema,
  FACET_COUNTS_DEBOUNCE_MS,
  type FacetCounts,
  type FacetDimension,
} from "@/lib/dto/job-ads";
import type { JobbViewChoices } from "@/lib/job-ads/search-params";

/**
 * ADR 0067 Beslut 4 (Fas E2c) — debouncad klient-hämtning av per-option
 * facet-counts mot `/api/jobb/facet-counts` (proxy → backend
 * FacetCountsPolicy 30/10s). Self-contained debounce ≥300 ms +
 * AbortController (typeahead-prejudikatet — INTE TanStack Query: ADR 0042
 * Beslut C + dess amendment 2026-08-02. Biblioteket finns inte i
 * `package.json` och har aldrig installerats, BUILD.md §3.1).
 *
 * Returnerar `null` tills första lyckade svaret (eller vid degradering) —
 * konsumenten visar då inga counts; popovern förblir användbar
 * (counts är en hint, aldrig en förutsättning). `enabled=false` (stängd
 * popover) avbryter in-flight och behåller `null` — ingen bakgrunds-poll.
 *
 * `exact=false` (#2579): no one number is right for every row. Nothing is asked for or shown, and the last
 * answer is forgotten, since it was for another search and must not come back when the numbers do.
 */
export interface FacetCountsFilterState extends JobbViewChoices {
  // #2565 — the inherited view choices come from `jobbViewChoices`, as the list's do: a count is the ads the list shows.
  occupationGroup: ReadonlyArray<string>;
  // #2199 — the Yrke dimension's finer granularity, so the other dimensions'
  // counts reflect a name pick the way they reflect a group pick.
  occupationName: ReadonlyArray<string>;
  municipality: ReadonlyArray<string>;
  region: ReadonlyArray<string>;
  // ADR 0067 PR-3 — Klass 2 ingår i facett-filtret så varje dimensions facett
  // reflekterar de andra (backend exkluderar den facetterade dimensionen själv).
  employmentType: ReadonlyArray<string>;
  worktimeExtent: ReadonlyArray<string>;
  // #551 punkt 4 — distans i samma filterkontext, av samma skäl som Klass 2.
  remote: boolean;
  // #2261 — the junior filter, for the same reason: a count must count the list's own WHERE.
  junior: boolean;
  // #2073 — the employer filter, for the same reason.
  employer: ReadonlyArray<string>;
  q: string;
}

export function useFacetCounts(
  dimension: FacetDimension,
  filter: FacetCountsFilterState,
  enabled: boolean,
  exact = true,
): FacetCounts | null {
  const [counts, setCounts] = useState<FacetCounts | null>(null);
  if (!exact && counts !== null) setCounts(null);
  const abortRef = useRef<AbortController | null>(null);

  // Stabil dependency-nyckel — listorna är nya referenser per render.
  // Värdena läses ur ref-spegeln nedan (synkron med nyckeln när effekten
  // kör) — ingen JSON-rundtur/cast (code-reviewer Minor 1 E2c).
  const filterKey = JSON.stringify([
    filter.occupationGroup,
    filter.occupationName,
    filter.municipality,
    filter.region,
    filter.employmentType,
    filter.worktimeExtent,
    filter.remote,
    filter.junior,
    filter.employer,
    filter.q,
    filter.matchGrades,
    filter.includeRelated,
    filter.onlyMatched,
    filter.hideApplied,
  ]);
  const filterRef = useRef(filter);
  // Ref-spegeln uppdateras i en effect (react-hooks/refs förbjuder skrivning
  // under render). Deklarerad FÖRE fetch-effekten → körs först i samma
  // commit-fas, så fetch-effekten alltid läser färska värden.
  useEffect(() => {
    filterRef.current = filter;
  });

  useEffect(() => {
    if (!enabled || !exact) {
      abortRef.current?.abort();
      // Behåll senaste counts under stängning (ingen flimmer-nollning);
      // nästa öppning re-fetchar via enabled-flippen.
      return;
    }

    const timer = setTimeout(async () => {
      abortRef.current?.abort();
      const controller = new AbortController();
      abortRef.current = controller;

      const current = filterRef.current;
      const params = new URLSearchParams({ dimension });
      for (const v of current.occupationGroup)
        params.append("occupationGroup", v);
      for (const v of current.occupationName)
        params.append("occupationName", v);
      for (const v of current.municipality) params.append("municipality", v);
      for (const v of current.region) params.append("region", v);
      // Wire-formen är ?remote=true (bool-bindning), aldrig rutt-flaggans "on".
      if (current.remote) params.append("remote", "true");
      if (current.junior) params.append("junior", "true");
      for (const v of current.employmentType)
        params.append("employmentType", v);
      for (const v of current.worktimeExtent)
        params.append("worktimeExtent", v);
      for (const v of current.employer) params.append("employer", v);
      for (const v of current.matchGrades) params.append("matchGrades", v);
      if (current.includeRelated) params.append("includeRelated", "true");
      if (current.onlyMatched) params.append("onlyMatched", "true");
      if (current.hideApplied) params.append("hideApplied", "true");
      const trimmedQ = current.q.trim();
      if (trimmedQ.length >= 2) params.set("q", trimmedQ);

      try {
        const res = await fetch(`/api/jobb/facet-counts?${params}`, {
          signal: controller.signal,
        });
        if (!res.ok) {
          setCounts(null);
          return;
        }
        const parsed = facetCountsSchema.safeParse(await res.json());
        setCounts(parsed.success ? parsed.data : null);
      } catch {
        // Abort/nätverksfel → tyst degradering (behåll/nolla utan krasch).
        if (!controller.signal.aborted) setCounts(null);
      }
    }, FACET_COUNTS_DEBOUNCE_MS);

    // Cleanup vid dep-change OCH unmount: rensa debounce-timern OCH avbryt
    // in-flight (typeahead-prejudikatets CTO-krav — annars kan ett gammalt
    // svar för FEL filter landa transient, och setState köras mot
    // avmonterad komponent; code-reviewer Major 2 E2c).
    return () => {
      clearTimeout(timer);
      abortRef.current?.abort();
    };
  }, [dimension, filterKey, enabled, exact]);

  return counts;
}
