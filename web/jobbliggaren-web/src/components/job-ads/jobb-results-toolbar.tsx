"use client";

import { useEffect, useOptimistic, useTransition } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useFormatter, useTranslations } from "next-intl";
import { formatNumber } from "@/lib/i18n/format";
import { Q_MIN_LENGTH, type JobAdSortBy } from "@/lib/dto/job-ads";
import { jobAdSortLabel } from "@/lib/job-ads/status";
import {
  buildJobbHref,
  DEFAULT_SORT_BY,
  type JobbUrlState,
} from "@/lib/job-ads/search-params";
import { publishTotalCount } from "@/lib/job-ads/total-count-store";
import { positiveQ } from "@/lib/job-ads/search-text-grammar";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { captureRecentSearchAction } from "@/lib/actions/recent-searches";

/**
 * Result toolbar for /jobb (HANDOVER-v3.md §7.2, ADR 0055): the hit count on the left and the
 * sort select on the right, the one control left next to the jobs. Matchning and Dölj ansökta
 * live in the hero filter row; the active-filter chips live in the chip panel above this row
 * (`jobb-chip-panel.tsx`, #2366), outside the results Suspense boundary.
 *
 * The sort select reads the shared control tokens through `.jp-sortfield`. Relevance is disabled
 * while q has fewer than two positive characters (ADR 0042 Beslut D, derived from the URL state,
 * never local state).
 */

interface JobbResultsToolbarProps {
  totalCount: number;
  /**
   * The URL state of the search on screen, built once by the results (`jobb-results.tsx`). A sort
   * change carries every other part of it, set-aside chips included (ADR 0042 Beslut B).
   */
  urlState: JobbUrlState;
  /**
   * F4-16 (ADR 0076 Decision 7, CTO D8) — server-härlett: true så snart minst
   * en yrkesgrupp angetts i matchnings-preferenserna. Driver in-/jobb-
   * disclosuren: när användaren valt "Sortera efter matchning" UTAN angivet
   * yrke faller listan honest tillbaka till nyaste-först — disclosuren förklarar
   * det på sidan där kontrollen lever (F4-14 FAS-DEFERRAL-MANIFEST).
   */
  hasStatedDesiredOccupation: boolean;
  /**
   * issue #292 (senior-cto-advisor-bind) — matchnings-axelns SSOT, härledd i
   * `jobb-results.tsx`: `matchActive = hasStatedDesiredOccupation &&
   * !matchningOff`. Gates the match-sort option, the select's coercion and the match-sort
   * disclosure.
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
  totalCount,
  urlState: base,
  hasStatedDesiredOccupation,
  matchActive,
}: JobbResultsToolbarProps) {
  const tEnum = useTranslations("jobads.enums");
  const t = useTranslations("jobads.ui");
  const format = useFormatter();
  const router = useRouter();
  const [, startTransition] = useTransition();

  // q ägs av hero-fältet; toolbaren härleder bara Relevance-gaten
  // ur searchParam-propen (ADR 0042 Beslut D). #2143 — relevance ranks on the
  // positive words only, so a search of only minus-words has nothing to rank by.
  const qReady = positiveQ(base.q).length >= Q_MIN_LENGTH;

  // E2c (CTO VAL 2) — publicera list-svarets totalCount till hero-öns
  // "Visa N annonser"-knapp (total-count-store; SPOT — talet ägs av
  // PagedResult.TotalCount, aldrig en facett-summa).
  useEffect(() => {
    publishTotalCount(totalCount);
  }, [totalCount]);

  // The URL state as the base, with an optimistic overlay for the sort select.
  const [urlState, setOptimisticState] = useOptimistic(
    base,
    (_current, next: JobbUrlState) => next,
  );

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
  const selectValue = sortOptions.some((o) => o.value === urlState.sortBy)
    ? urlState.sortBy
    : DEFAULT_SORT_BY;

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
  // Senaste sökningar. Since #2285 through the Server Action, called after the navigation so Next
  // queues it behind the results (ADR 0060).
  function commit(next: JobbUrlState) {
    startTransition(() => {
      setOptimisticState(next);
      router.push(buildJobbHref(next));
    });
    void captureRecentSearchAction(next).catch(() => undefined);
  }

  function onSortChange(e: React.ChangeEvent<HTMLSelectElement>) {
    commit({ ...urlState, sortBy: e.target.value as JobAdSortBy });
  }

  return (
    <>
    {/* ROW 1 — höjd-stabil canvas-rad: träffräknaren vänster, Sortera höger.
        Matchning + Dölj ansökta bor nu i hero-filterraden (2026-06-30, Klas), så
        sort är den enda kontrollen kvar nära jobben. Återbrukar .jp-results-toolbar
        flex-space-between-idiomet. */}
    <div className="jp-results-toolbar">
      {/* #1505 — INGEN egen live-region här. Elementet renderas tillsammans med sitt tal
          (Suspense-gränsen byter hela subtree:t per sökning), så en `role="status"` på det
          bryter ARIA22:s "before the status message occurs". Räknarens mening annonseras i
          stället av `jobb-results.tsx` genom sidans persistenta region — den enda modul som
          vet hur laddningen slutade, och därmed den enda som kan stänga alla fyra grenarna. */}
      <div className="jp-results-count">
        {totalCount === 0 ? (
          t("toolbar.noHits")
        ) : (
          <>
            <b>{formatNumber(format, totalCount)}</b>{" "}
            {t("toolbar.hits", { count: totalCount })}
          </>
        )}
      </div>

      {/* Sortering — label + select läser de delade kontroll-tokenen
          (.jp-sortfield → --jp-control-h/-fs), ingen inline-px. "Sortera"-labeln
          behåller htmlFor-associationen (a11y). */}
      <div className="jp-sortfield">
        <label htmlFor="jobb-sort" className="jp-sortfield__label">
          {t("toolbar.sortLabel")}
        </label>
        <select
          id="jobb-sort"
          className="jp-sortfield__select"
          value={selectValue}
          onChange={onSortChange}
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
    </>
  );
}
