"use client";

// "use client": the sort select holds a keyboard choice until it has rested, and navigates.

import { useEffect, useEffectEvent, useRef, useState, type ReactNode } from "react";
import Link from "next/link";
import { useTranslations } from "next-intl";
import type { JobAdSortBy } from "@/lib/dto/job-ads";
import { jobAdSortLabel } from "@/lib/job-ads/status";
import { canSortByRelevance, DEFAULT_SORT_BY } from "@/lib/job-ads/search-params";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { captureRecentSearchAction } from "@/lib/actions/recent-searches";
import { useJobbNavigation } from "./jobb-navigation";

/**
 * The frame of /jobb's results (HANDOVER-v3.md §7.2, ADR 0055): the hit count on the left and the sort select on the
 * right, the one control left next to the jobs, with the list under them. Matchning and Dölj ansökta live in the hero
 * filter row; the active-filter chips live in the chip panel above this row (`jobb-chip-panel.tsx`, #2366).
 *
 * #2271 — `children` is the results' Suspense boundary, which holds both the count and the list. The sort select stands
 * beside it, so a search replaces neither the select nor the focus in it, and the list keeps its place. `.jp-results`
 * lays the three out: the select is first in the document and second on screen. A list that could not be read has no
 * order to choose, so the select is not shown then (`data-results-failed`).
 *
 * The sort select reads the shared control tokens through `.jp-sortfield`. Relevance is disabled
 * while q has fewer than two positive characters (ADR 0042 Beslut D, derived from the URL state,
 * never local state).
 */

/** How long a run of keyboard changes on the closed select rests before it searches, once; as on the public lists. */
export const SETTLE_MS = 400;

interface JobbResultsToolbarProps {
  /** The count and the list, in their Suspense boundary. */
  children: ReactNode;
  /**
   * F4-16 (ADR 0076 Decision 7, CTO D8) — server-härlett: true så snart minst
   * en yrkesgrupp angetts i matchnings-preferenserna. Driver in-/jobb-
   * disclosuren: när användaren valt "Sortera efter matchning" UTAN angivet
   * yrke faller listan honest tillbaka till nyaste-först — disclosuren förklarar
   * det på sidan där kontrollen lever (F4-14 FAS-DEFERRAL-MANIFEST).
   */
  hasStatedDesiredOccupation: boolean;
  /**
   * issue #292 (senior-cto-advisor) — the matching axis, derived once in `jobb/page.tsx`:
   * `matchActive = hasStatedDesiredOccupation && !matchningOff`. Gates the match-sort option, the
   * select's coercion and the match-sort disclosure.
   */
  matchActive: boolean;
}

// Sort-alternativ i denna ordning. Labels per Klas-prompt E2e 2026-06-11 +
// F4-14 (match-sort). "(CV-match)"-suffixet UTGICK på Relevance — Relevance är
// ts_rank-FTS-relevans (ADR 0062), inte matchning. ExpiresAtAsc-mappningen
// on-disk-verifierad: ORDER BY ExpiresAt ASC NULLS LAST (JobAdSearchQuery.
// ApplySort) = kortast kvar till sista ansökningsdag först.
//
// "Sortera efter matchning" (F4-14, ADR 0076 Decision 4/5) placeras direkt
// efter "Relevans" så de två avsikts-styrda ordningarna (vad som passar dig)
// sitter samlade, före de rena datum-ordningarna. Den disablas ALDRIG på q
// (till skillnad från Relevance): match-sorten kräver ingen söktext och faller
// honest tillbaka till nyaste-ordning utan yrkespreferens (Decision 7).
//
// Etiketterna resolveras via next-intl inne i komponenten. `MatchDesc` är en
// DELAD enum-label (`enums.sort.MatchDesc`, via `jobAdSortLabel`); `uiKey: null`
// markerar det. De övriga är toolbar-egna ui-strängar (`ui.toolbar.sort*`) som
// EJ delar enum-katalogen — Relevance-enumlabeln är "Mest relevant" medan
// toolbaren visar "Relevans" (medveten divergens, Klas-prompt E2e).
const SORT_OPTIONS = [
  { value: "Relevance", uiKey: "toolbar.sortRelevance" },
  { value: "MatchDesc", uiKey: null },
  { value: "PublishedAtDesc", uiKey: "toolbar.sortPublishedDesc" },
  { value: "ExpiresAtAsc", uiKey: "toolbar.sortExpiresAsc" },
] as const satisfies ReadonlyArray<{
  value: JobAdSortBy;
  uiKey: string | null;
}>;

export function JobbResultsToolbar({
  children,
  hasStatedDesiredOccupation,
  matchActive,
}: JobbResultsToolbarProps) {
  const tEnum = useTranslations("jobads.enums");
  const t = useTranslations("jobads.ui");
  const { state: urlState, navigate } = useJobbNavigation();

  // q ägs av hero-fältet; toolbaren härleder bara Relevance-gaten
  // ur URL-staten (ADR 0042 Beslut D). #2143 — relevance ranks on the
  // positive words only, so a search of only minus-words has nothing to rank by.
  const qReady = canSortByRelevance(urlState.q);

  // issue #292 — gate (b) (UI-sidan): match-sort-alternativet erbjuds BARA när
  // matchningen är aktiv. När den är av/saknar yrke droppas MatchDesc ur de
  // renderade alternativen helt (kontroll-paritet: ingen ordning man inte kan
  // motivera). jobb-results.tsx coercerar samtidigt list-queryns sort på SIN
  // sida (effectiveSortBy) så URL-sanning och faktisk ordning aldrig divergerar.
  const sortOptions = matchActive
    ? SORT_OPTIONS
    : SORT_OPTIONS.filter((o) => o.value !== "MatchDesc");

  // Om URL bär en sort utanför de RENDERADE alternativen (t.ex. PublishedAtAsc,
  // eller MatchDesc medan matchningen är av) visar select:en default men
  // toolbaren emitterar bara de erbjudna. Bevarar annars det riktiga sortBy-
  // värdet i URL-build tills användaren aktivt byter (annars skulle render
  // tvinga ett byte). issue #292: när matchningen är av faller en MatchDesc-URL
  // hit → selectValue blir DEFAULT_SORT_BY (visar nyaste-först, paritet med
  // jobb-results-koercionen).
  const urlValue = sortOptions.some((o) => o.value === urlState.sortBy)
    ? urlState.sortBy
    : DEFAULT_SORT_BY;

  // The arrow keys on a closed select pass through the options one change at a time, and each change would be a search
  // of its own (stored, and one step in the history). So a change from the keyboard is shown at once and rests before
  // it navigates; a pick with the pointer navigates at once. The same rule as `public-job-ad-filter-form.tsx`.
  // It rests only while the select has the focus. Left to the timer, its search would come after a link the user
  // followed meanwhile, and Next drops the navigation under way for a later one.
  const [resting, setResting] = useState<JobAdSortBy | null>(null);
  const selectValue = resting ?? urlValue;
  const keyed = useRef(false);
  // Whether the page on screen came from this visit's own keyboard change. The next one then takes its history entry
  // over, so one Back undoes the run.
  const ownEntry = useRef(false);

  // F4-16 (CTO D8) — in-/jobb-disclosure: visas BARA när match-sort är aktiv
  // OCH inget yrke angetts. Self-clearing — `selectValue` läser optimistiskt
  // urlState, så noten försvinner direkt när användaren byter sort (eller när
  // ett yrke ställs in → propen blir true vid nästa render). Icke-avfärdbar
  // (paritet Översikt-nudgen): den enda förklaringen på sidan till varför
  // ordningen är datum-baserad.
  //
  // issue #292 — match-sort-koercionen (gate (b)) gör att `selectValue` ALDRIG
  // är `MatchDesc` när matchningen är av/saknar yrke (MatchDesc droppas ur
  // sortOptions). Disclosuren — vars villkor är `!hasStatedDesiredOccupation` —
  // kan därför inte längre visas (utan yrke finns ingen valbar match-sort att
  // disclosera). Logiken behålls som SSOT för förklaringsraden men är i praktiken
  // vilande under den nya gateringen.
  const showMatchSortDisclosure =
    selectValue === "MatchDesc" && !hasStatedDesiredOccupation;

  // E2j (Klas's choice, 2026-06-12): a sort change is a deliberate search and is stored in
  // Senaste sökningar (ADR 0060).
  function sortBy(next: JobAdSortBy, mode: "push" | "replace") {
    setResting(null);
    navigate({ ...urlState, sortBy: next }, mode, captureRecentSearchAction);
  }

  function settle(next: JobAdSortBy) {
    // Stepped away and back again: nothing to search for.
    if (next === urlValue) {
      setResting(null);
      return;
    }
    sortBy(next, ownEntry.current ? "replace" : "push");
    ownEntry.current = true;
  }
  const onRested = useEffectEvent(settle);
  useEffect(() => {
    if (resting === null) return;
    const timer = setTimeout(() => onRested(resting), SETTLE_MS);
    return () => clearTimeout(timer);
  }, [resting]);

  // The select is on screen before the page is ready for it, and React leaves an order picked then as it is. The list
  // does not have that order, so the select shows the list's again. It does not search: a browser that restores a
  // form on reload picks an order the same way.
  const select = useRef<HTMLSelectElement>(null);
  useEffect(() => {
    if (select.current) select.current.value = selectValue;
  }, [selectValue]);

  // Back and Forward end a resting change without its search.
  useEffect(() => {
    const drop = () => {
      setResting(null);
      ownEntry.current = false;
    };
    window.addEventListener("popstate", drop);
    return () => window.removeEventListener("popstate", drop);
  }, []);

  function onSortChange(e: React.ChangeEvent<HTMLSelectElement>) {
    const next = e.target.value as JobAdSortBy;
    if (keyed.current) setResting(next);
    else sortBy(next, "push");
  }

  return (
    <div className="jp-results">
      {/* Sortering — label + select läser de delade kontroll-tokenen
          (.jp-sortfield → --jp-control-h/-fs), ingen inline-px. "Sortera"-labeln
          behåller htmlFor-associationen (a11y). */}
      <div className="jp-sortfield">
        <label htmlFor="jobb-sort" className="jp-sortfield__label">
          {t("toolbar.sortLabel")}
        </label>
        <select
          ref={select}
          id="jobb-sort"
          className="jp-sortfield__select"
          value={selectValue}
          onChange={onSortChange}
          onFocus={() => {
            ownEntry.current = false;
          }}
          onBlur={() => {
            if (resting !== null) settle(resting);
          }}
          onKeyDown={() => {
            keyed.current = true;
          }}
          onPointerDown={() => {
            keyed.current = false;
            ownEntry.current = false;
          }}
        >
          {sortOptions.map((opt) => (
            <option
              key={opt.value}
              value={opt.value}
              disabled={opt.value === "Relevance" && !qReady}
            >
              {opt.uiKey ? t(opt.uiKey) : jobAdSortLabel(tEnum, opt.value)}
            </option>
          ))}
        </select>
      </div>

    {/* F4-16 (CTO D8) — in-/jobb-disclosure. Platt civic info-not (ingen
        boxad alert, ingen skugga/gradient — design §3.D). Namnger orsak
        (yrke saknas) + beteende (nyaste först) + handling (kanonisk länk,
        IDENTISK med Översikt-nudgen). role="status" så skärmläsare aviseras
        när noten dyker upp efter sort-bytet (aria-live). */}
    {showMatchSortDisclosure && (
      <p className="jp-matchsort-note" role="status">
        {t("toolbar.matchSortDisclosure")}{" "}
        <Link href={MATCH_SETTINGS_HREF} className="jp-matchsort-note__link">
          {t("toolbar.matchSortDisclosureLink")}
        </Link>
      </p>
    )}

      {children}
    </div>
  );
}
