"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { ChevronDown } from "lucide-react";
import { ToggleRow } from "@/components/ui/toggle-row";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import { jobbViewChoices, normalizeParked, type JobbUrlState } from "@/lib/job-ads/search-params";
import {
  NO_PARENTS,
  pruneCoveredParked,
  taxonomyNames,
  withTaxonomyParents,
  type ConceptParents,
} from "@/lib/job-ads/chip-models";
import { sameUrlState, type Choice } from "@/lib/job-ads/tokenize";
import { codedTaxonomyName } from "@/lib/i18n/coded-taxonomy";
import { JobbKlass2Panel } from "./jobb-klass2-panel";
import {
  applyMunicipalityChange,
  toggleMunicipalityInRegion,
  toggleWholeRegion,
  clearRegionColumn,
  type OrtSelection,
} from "@/lib/job-ads/ort-selection";
import { PORTALED_LAYER_SELECTOR } from "@/lib/hooks/use-dismissable";
import { useFacetCounts } from "@/lib/hooks/use-facet-counts";
import { useTotalCount } from "@/lib/job-ads/total-count-store";
import {
  JobbFilterPopover,
  type PopoverGroup,
} from "./jobb-filter-popover";
import { JobbToolbarPopover } from "./jobb-toolbar-popover";
import { JobbYrkePopover } from "./jobb-yrke-popover";
import { JobbMatchGradeFilter } from "./jobb-match-grade-filter";
import { useJobbNavigation } from "./jobb-navigation";

/**
 * The filter pills under the hero search, with Platsbanken-style popovers (ADR 0055,
 * ADR 0067): place (region, then municipality, in two columns), occupation (field,
 * then occupation group), a "Filter" panel for employment type and working hours,
 * matching, and "Dölj ansökta".
 *
 * Place is one dimension at two granularities: the "whole region" row toggles one
 * region id (`?region=`), never the region's municipality ids (which keeps the URL
 * short and gives one chip), and a municipality row toggles `?municipality=`. The
 * backend combines them, together with remote work. The per-region normalisation in
 * `lib/job-ads/ort-selection.ts` only keeps the URL minimal; correctness does not
 * depend on it.
 *
 * Every change navigates at once from the state all of /jobb's controls share
 * (`jobb-navigation.tsx`), so a click never drops another control's choice.
 */

interface JobbHeroFiltersProps {
  taxonomy: TaxonomyTree | null;
  /**
   * True once the user has stated at least one occupation. Without one no grade can
   * be computed, so the matching pill is hidden.
   */
  hasStatedDesiredOccupation: boolean;
  /**
   * True when the user has a job-seeker profile. Gates "Dölj ansökta", which needs
   * applications to hide but not a stated occupation.
   */
  hasSeeker: boolean;
  /** #2366 — each chip value's wider value, from the page's labels read (ADR 0043). */
  parents?: ConceptParents;
}

type OpenPop = "ort" | "yrke" | "filter" | "match" | null;

export function JobbHeroFilters({
  taxonomy,
  hasStatedDesiredOccupation,
  hasSeeker,
  parents: readParents = NO_PARENTS,
}: JobbHeroFiltersProps) {
  const parents = useMemo(() => withTaxonomyParents(readParents, taxonomy), [readParents, taxonomy]);
  const { state: selection, navigate, withTyping } = useJobbNavigation();
  const t = useTranslations("jobads.ui");
  const tDimension = useTranslations("jobads.dimensions");
  const tEnum = useTranslations("jobads.enums");
  // Separate namespaces, since next-intl types `t()` against each namespace's keys.
  const tGrade = useTranslations("jobads.ui.gradeFilter");
  const tStatus = useTranslations("jobads.ui.statusFilter");

  const occupationGroup = selection.occupationGroup;
  const occupationName = selection.occupationName;
  // The pill counts what the Yrke chips remove: every group and every name, a group and one of its
  // names as two (design-reviewer, #2199).
  const yrkeCount = occupationGroup.length + occupationName.length;
  const ort: OrtSelection = selection;

  const [openPop, setOpenPop] = useState<OpenPop>(null);

  const ortBtnRef = useRef<HTMLButtonElement>(null);
  const yrkeBtnRef = useRef<HTMLButtonElement>(null);
  const filterBtnRef = useRef<HTMLButtonElement>(null);
  const matchBtnRef = useRef<HTMLButtonElement>(null);
  const rowRef = useRef<HTMLDivElement>(null);

  // An open menu closes when the focus goes anywhere outside this row and what the row has opened. A menu without a field
  // of its own leaves the focus on its pill, and Shift+Tab goes from there back to the search field, whose text the numbers
  // in the menu were counted with (#2579). An element around the row does not count: a press on plain text in the menu
  // gives the focus to the page's <main>.
  useEffect(() => {
    if (openPop === null) return;
    const onFocusIn = ({ target }: FocusEvent) => {
      const row = rowRef.current;
      if (!row || !(target instanceof Element) || row.contains(target) || target.contains(row)) return;
      if (target.closest(PORTALED_LAYER_SELECTOR)) return;
      setOpenPop(null);
    };
    document.addEventListener("focusin", onFocusIn);
    return () => document.removeEventListener("focusin", onFocusIn);
  }, [openPop]);

  // The taxonomy in popover form: regions with their municipalities, and occupation
  // fields with their SSYK level-4 occupation groups.
  const regionGroups: PopoverGroup[] = (taxonomy?.regions ?? []).map((r) => ({
    conceptId: r.conceptId,
    label: r.label,
    items: r.municipalities.map((m) => ({
      conceptId: m.conceptId,
      label: m.label,
    })),
  }));
  const occupationFieldGroups: PopoverGroup[] = (
    taxonomy?.occupationFields ?? []
  ).map((f) => ({
    conceptId: f.conceptId,
    label: f.label,
    items: f.occupationGroups.map((g) => ({
      conceptId: g.conceptId,
      label: g.label,
    })),
  }));

  // Lookups for the per-region normalisation in ort-selection.ts.
  const regionOfMunicipality = useMemo(() => {
    const map = new Map<string, string>();
    for (const r of taxonomy?.regions ?? [])
      for (const m of r.municipalities) map.set(m.conceptId, r.conceptId);
    return map;
  }, [taxonomy]);
  const municipalityIdsOfRegion = useMemo(() => {
    const map = new Map<string, string[]>();
    for (const r of taxonomy?.regions ?? [])
      map.set(
        r.conceptId,
        r.municipalities.map((m) => m.conceptId),
      );
    return map;
  }, [taxonomy]);
  const names = useMemo(() => taxonomyNames(taxonomy), [taxonomy]);

  // #2579 — what the numbers in the open menu count: the search with what is unfinished in the search field, which the
  // next choice searches too. Read once, as the menu opens. `exact` is false when the word is the beginning of a name in
  // the menu ("göte"): no one count is then right for every row, and the numbers are left out.
  const [typing, setTyping] = useState<{ from: JobbUrlState; search: JobbUrlState; exact: boolean } | null>(null);
  // Another search since then is counted as it is. The reading is dropped, so that Forward does not bring the word back.
  const reading = typing !== null && sameUrlState(typing.from, selection) ? typing : null;
  if (reading !== typing) setTyping(reading);
  const counting = reading ?? { search: selection, exact: true };
  const counted = counting.search;

  function togglePop(pop: NonNullable<OpenPop>) {
    if (openPop === pop) {
      setOpenPop(null);
      return;
    }
    const countedRows = {
      ort: regionGroups.flatMap((g) => [g.label, ...g.items.map((i) => i.label)]),
      yrke: occupationFieldGroups.flatMap((g) => g.items.map((i) => i.label)),
      filter: [...(taxonomy?.employmentTypes ?? []), ...(taxonomy?.worktimeExtents ?? [])].map((o) =>
        codedTaxonomyName(tEnum, o.conceptId, o.label),
      ),
      match: [],
    }[pop];
    setTyping({ from: selection, ...withTyping(selection, countedRows) });
    setOpenPop(pop);
  }

  // A filter change is never saved as a recent search (ADR 0060).
  function commit(proposed: JobbUrlState, choice?: Choice) {
    // Otherwise a tick and an untick would bring the word back into the counts.
    setTyping(null);
    // #2366 — set-aside values as the URL writer will write them, so the next click carries the
    // same ones. A set-aside value an active wider value covers is dropped, as every writer does.
    navigate(
      {
        ...proposed,
        parked: pruneCoveredParked(
          proposed,
          normalizeParked(proposed, proposed.parked),
          parents,
        ),
      },
      "push",
      undefined,
      choice,
    );
  }

  function changeOccupationGroup(next: string[], choice?: Choice) {
    commit({ ...selection, occupationGroup: next }, choice);
  }
  function changeOccupationName(next: string[], choice?: string) {
    commit({ ...selection, occupationName: next }, choice);
  }
  // One commit for both lists: a second one in the same event would still read the old `selection`.
  function clearYrke() {
    commit({ ...selection, occupationGroup: [], occupationName: [] });
  }
  function commitOrt(next: OrtSelection, choice?: string) {
    commit(
      {
        ...selection,
        region: [...next.region],
        municipality: [...next.municipality],
      },
      choice,
    );
  }
  // Remote work has no region-to-municipality hierarchy to normalise, so it bypasses
  // ort-selection.ts.
  function toggleRemote() {
    commit({ ...selection, remote: !selection.remote }, tDimension("distans"));
  }
  function toggleJunior() {
    commit({ ...selection, junior: !selection.junior }, t("klass2.junior"));
  }
  function changeEmploymentType(next: string[], choice?: string) {
    commit({ ...selection, employmentType: next }, choice);
  }
  function changeWorktimeExtent(next: string[], choice?: string) {
    commit({ ...selection, worktimeExtent: next }, choice);
  }
  // Required by the popover's onChange contract. With two axes, item clicks go
  // through toggleMunicipality below, so this path is not reached today.
  function changeMunicipality(nextMunicipality: string[]) {
    commitOrt(
      applyMunicipalityChange(ort, nextMunicipality, regionOfMunicipality),
    );
  }
  // Platsbanken's semantics: removing one municipality from a whole region selects
  // the region's other municipalities, and selecting the last missing one collapses
  // back to the region id. This component owns it because it needs both axes.
  function toggleMunicipality(
    municipalityConceptId: string,
    regionConceptId: string,
  ) {
    commitOrt(
      toggleMunicipalityInRegion(
        ort,
        municipalityConceptId,
        regionConceptId,
        municipalityIdsOfRegion.get(regionConceptId) ?? [],
      ),
      names.get(municipalityConceptId),
    );
  }
  function toggleRegion(regionConceptId: string) {
    commitOrt(
      toggleWholeRegion(
        ort,
        regionConceptId,
        municipalityIdsOfRegion.get(regionConceptId) ?? [],
      ),
      names.get(regionConceptId),
    );
  }
  function clearOrtColumn(regionConceptId: string) {
    commitOrt(
      clearRegionColumn(
        ort,
        regionConceptId,
        municipalityIdsOfRegion.get(regionConceptId) ?? [],
      ),
    );
  }

  const matchActive = hasStatedDesiredOccupation && !selection.matchningOff;
  const matchActiveCount = matchActive ? selection.matchGrades.length : 0;

  function onMatchGradesChange(nextGrades: string[]) {
    commit({ ...selection, matchGrades: nextGrades, matchningOff: false });
  }
  function onMatchTurnOff() {
    commit({
      ...selection,
      matchningOff: true,
      matchGrades: [],
      includeRelated: false,
      // Its checkbox is hidden while matching is off, so the flag must not survive.
      onlyMatched: false,
    });
  }
  function onMatchTurnOn() {
    commit({ ...selection, matchningOff: false, matchGrades: [] });
  }
  // Turning related occupations off removes `Related` from the chosen grades, since
  // its checkbox is then hidden.
  function onRelatedToggle(next: boolean) {
    commit({
      ...selection,
      includeRelated: next,
      matchGrades: next
        ? selection.matchGrades
        : selection.matchGrades.filter((g) => g !== "Related"),
    });
  }
  // Independent of matching; gated on hasSeeker.
  function toggleHideApplied() {
    commit({ ...selection, hideApplied: !selection.hideApplied });
  }
  // Unchecking "Visa bara matchade" means "show everything", ungraded ads included.
  // A chosen subset of grades implies only matched ads, so it is cleared too;
  // otherwise the checkbox would be derived as checked again and the click would do
  // nothing. Checking it keeps any chosen subset.
  function onOnlyMatchedToggle(next: boolean) {
    commit({
      ...selection,
      onlyMatched: next,
      matchGrades: next ? selection.matchGrades : [],
    });
  }

  // Remote work counts towards the place pill: it is a place value, like a municipality. A
  // set-aside value is not counted, Distans included.
  const ortCount =
    ort.region.length + ort.municipality.length + (selection.remote ? 1 : 0);
  // The junior filter lives in the same panel, so it counts towards the panel's pill.
  const filterCount =
    selection.employmentType.length +
    selection.worktimeExtent.length +
    (selection.junior ? 1 : 0);

  // Per-option counts are fetched, debounced, only while their popover or panel is
  // open (ADR 0067 Beslut 4). The place popover needs two dimensions, municipality
  // rows and whole-region rows. The backend leaves out the dimension being counted
  // (for place, the whole place dimension).
  // Remote work matters for the occupation and panel counts: without it, a search
  // with only remote work selected would count the whole corpus.
  // The view choices matter for every count: the list leaves those ads out (#2565).
  const facetFilter = {
    occupationGroup: counted.occupationGroup,
    occupationName: counted.occupationName,
    municipality: counted.municipality,
    region: counted.region,
    employmentType: counted.employmentType,
    worktimeExtent: counted.worktimeExtent,
    remote: counted.remote,
    junior: counted.junior,
    employer: counted.employer ?? [],
    q: counted.q,
    ...jobbViewChoices(selection, matchActive),
  };
  const municipalityCounts = useFacetCounts(
    "Municipality",
    facetFilter,
    openPop === "ort",
    counting.exact,
  );
  const regionCounts = useFacetCounts("Region", facetFilter, openPop === "ort", counting.exact);
  const occupationGroupCounts = useFacetCounts(
    "OccupationGroup",
    facetFilter,
    openPop === "yrke",
    counting.exact,
  );
  const employmentTypeCounts = useFacetCounts(
    "EmploymentType",
    facetFilter,
    openPop === "filter",
    counting.exact,
  );
  const worktimeExtentCounts = useFacetCounts(
    "WorktimeExtent",
    facetFilter,
    openPop === "filter",
    counting.exact,
  );

  // The close button's N is the list's own total, which the toolbar publishes: no
  // extra request, and never a sum of facet counts. Before the first list response
  // it reads "Visa annonser". The catalogue handles singular and plural.
  const totalCount = useTotalCount();
  const showResultsLabel =
    totalCount !== null
      ? t("heroFilters.showResults", {
          // count drives both the plural form and the locale-aware number
          // (ICU {count, number}) in the catalog — no pre-formatting here.
          count: totalCount,
        })
      : t("heroFilters.showResultsEmpty");
  // The footer closes the open popover and returns focus to its pill, as Escape does (WCAG 2.4.3).
  function closeFromFooter() {
    const pills = { ort: ortBtnRef, yrke: yrkeBtnRef, filter: filterBtnRef, match: matchBtnRef };
    const pill = openPop === null ? null : pills[openPop].current;
    setOpenPop(null);
    pill?.focus();
  }
  const showResultsFooter = (
    <button
      type="button"
      className="jp-btn jp-btn--primary jp-btn--sm"
      onClick={closeFromFooter}
    >
      {showResultsLabel}
    </button>
  );

  return (
    <div className="jp-hero__pills" ref={rowRef}>
      <button
        ref={ortBtnRef}
        type="button"
        className="jp-hero-pill"
        data-active={openPop === "ort" || ortCount > 0}
        aria-haspopup="dialog"
        aria-expanded={openPop === "ort"}
        onClick={() => togglePop("ort")}
      >
        {ortCount > 0 && (
          <span className="jp-hero-pill__dot" aria-hidden="true" />
        )}
        {tDimension("ort")}
        {ortCount > 0 && (
          <span className="jp-hero-pill__count">{ortCount}</span>
        )}
        <ChevronDown size={14} aria-hidden="true" />
      </button>

      <button
        ref={yrkeBtnRef}
        type="button"
        className="jp-hero-pill"
        data-active={openPop === "yrke" || yrkeCount > 0}
        aria-haspopup="dialog"
        aria-expanded={openPop === "yrke"}
        onClick={() => togglePop("yrke")}
      >
        {yrkeCount > 0 && (
          <span className="jp-hero-pill__dot" aria-hidden="true" />
        )}
        {t("heroFilters.yrke")}
        {yrkeCount > 0 && (
          <span className="jp-hero-pill__count">{yrkeCount}</span>
        )}
        <ChevronDown size={14} aria-hidden="true" />
      </button>

      {/* "Filter" because the pill holds two dimensions, employment type and working
          hours; either name alone would mislead. */}
      <button
        ref={filterBtnRef}
        type="button"
        className="jp-hero-pill"
        data-active={openPop === "filter" || filterCount > 0}
        aria-haspopup="dialog"
        aria-expanded={openPop === "filter"}
        onClick={() => togglePop("filter")}
      >
        {filterCount > 0 && (
          <span className="jp-hero-pill__dot" aria-hidden="true" />
        )}
        {t("heroFilters.filter")}
        {filterCount > 0 && (
          <span className="jp-hero-pill__count">{filterCount}</span>
        )}
        <ChevronDown size={14} aria-hidden="true" />
      </button>

      {/* Rendered whenever an occupation is stated, so the switch inside can turn
          matching back on. The count is the number of chosen grades; none means every
          grade is shown. Help sits beside each control inside the popover. */}
      {hasStatedDesiredOccupation && (
        <button
          ref={matchBtnRef}
          type="button"
          className="jp-hero-pill"
          data-active={openPop === "match" || matchActive}
          aria-haspopup="dialog"
          aria-expanded={openPop === "match"}
          onClick={() => togglePop("match")}
        >
          {matchActive && (
            <span className="jp-hero-pill__dot" aria-hidden="true" />
          )}
          {tGrade("toggleLabel")}
          {matchActiveCount > 0 && (
            <span className="jp-hero-pill__count">{matchActiveCount}</span>
          )}
          <ChevronDown size={14} aria-hidden="true" />
        </button>
      )}

      {hasSeeker && (
        <div className="jp-hero-hide-applied">
          <ToggleRow
            label={tStatus("hideApplied")}
            checked={selection.hideApplied ?? false}
            onChange={toggleHideApplied}
          />
        </div>
      )}

      {/* The key remounts the popover on opening, so the right column starts empty
          until a region is picked, as on Platsbanken, without a setState in an effect. */}
      <JobbFilterPopover
        key={openPop === "ort" ? "ort-open" : "ort-closed"}
        open={openPop === "ort"}
        leftTitle={tDimension("lan")}
        dialogLabel={tDimension("ort")}
        rightTitle={t("heroFilters.ortRightTitle")}
        selectAllLabel={(g) => t("heroFilters.ortSelectAll", { label: g.label })}
        emptyText={t("heroFilters.ortEmpty")}
        rightEmptyText={t("heroFilters.ortRightEmpty")}
        groups={regionGroups}
        selected={ort.municipality}
        onChange={changeMunicipality}
        groupAxis={{
          selected: ort.region,
          onToggleGroup: toggleRegion,
          onClearColumn: clearOrtColumn,
          onToggleItem: toggleMunicipality,
        }}
        booleanAxis={{
          label: tDimension("distans"),
          hint: t("heroFilters.ortDistansHint"),
          checked: selection.remote,
          onToggle: toggleRemote,
        }}
        counts={municipalityCounts}
        groupCounts={regionCounts}
        footer={showResultsFooter}
        onClose={() => setOpenPop(null)}
        onClearAll={() =>
          commit({ ...selection, region: [], municipality: [], remote: false })
        }
        triggerRef={ortBtnRef}
      />

      {/* The same key remount also starts the occupation search empty on every opening. */}
      <JobbYrkePopover
        key={openPop === "yrke" ? "yrke-open" : "yrke-closed"}
        open={openPop === "yrke"}
        groups={occupationFieldGroups}
        selected={occupationGroup}
        onChange={changeOccupationGroup}
        counts={occupationGroupCounts}
        selectedNames={occupationName}
        onNamesChange={changeOccupationName}
        onClearAll={clearYrke}
        facetFilter={facetFilter}
        countNames={counted.q === selection.q}
        footer={showResultsFooter}
        onClose={() => setOpenPop(null)}
        triggerRef={yrkeBtnRef}
      />

      {/* One column: working hours (radio) and employment type (checkboxes). */}
      <JobbKlass2Panel
        open={openPop === "filter"}
        employmentTypeOptions={taxonomy?.employmentTypes ?? []}
        worktimeExtentOptions={taxonomy?.worktimeExtents ?? []}
        employmentType={selection.employmentType}
        worktimeExtent={selection.worktimeExtent}
        employmentTypeCounts={employmentTypeCounts}
        worktimeExtentCounts={worktimeExtentCounts}
        onEmploymentTypeChange={changeEmploymentType}
        onWorktimeExtentChange={changeWorktimeExtent}
        junior={selection.junior}
        onJuniorToggle={toggleJunior}
        emptyText={t("heroFilters.klass2Empty")}
        footer={showResultsFooter}
        onClose={() => setOpenPop(null)}
        triggerRef={filterBtnRef}
      />

      {/* The matching switch, the related-occupations toggle, "Visa bara matchade" and
          the grade checkboxes. */}
      {hasStatedDesiredOccupation && (
        <JobbToolbarPopover
          open={openPop === "match"}
          title={tGrade("toggleLabel")}
          triggerRef={matchBtnRef}
          onClose={() => setOpenPop(null)}
        >
          <JobbMatchGradeFilter
            active={matchActive}
            selected={selection.matchGrades}
            includeRelated={selection.includeRelated ?? false}
            onChange={onMatchGradesChange}
            onTurnOff={onMatchTurnOff}
            onTurnOn={onMatchTurnOn}
            onRelatedToggle={onRelatedToggle}
            onlyMatched={selection.onlyMatched ?? false}
            onOnlyMatchedToggle={onOnlyMatchedToggle}
          />
        </JobbToolbarPopover>
      )}
    </div>
  );
}
