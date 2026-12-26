"use client";

// "use client": toggle and remove buttons with click handlers, the shared URL state and
// its navigation.

import { useMemo, useRef, useState, type ReactNode } from "react";
import { useTranslations } from "next-intl";
import { Check, Minus, Search, X } from "lucide-react";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import { isListMatchGrade, type ListMatchGrade } from "@/lib/dto/job-ad-match";
import {
  EMPTY_PARKED,
  type JobbUrlState,
  type LensGroupId,
} from "@/lib/job-ads/search-params";
import {
  applyLensClick,
  buildChipGroups,
  chipConceptIds,
  removeChipFromState,
  taxonomyNames,
  withTaxonomyParents,
  type ChipGroup,
  type ConceptLabelResolver,
  type ConceptParents,
  type LensTarget,
  type SearchChip,
} from "@/lib/job-ads/chip-models";
import type { Choice } from "@/lib/job-ads/tokenize";
import { codedTaxonomyName } from "@/lib/i18n/coded-taxonomy";
import { formatOrgNr } from "@/lib/company-follows/org-nr";
import { useSoleEmployerName } from "@/lib/job-ads/sole-employer-name-store";
import { captureRecentSearchAction } from "@/lib/actions/recent-searches";
import { useFocusAfterCommit } from "@/lib/hooks/use-focus-after-commit";
import { useJobbNavigation } from "./jobb-navigation";

/**
 * #2366 — the /jobb chip panel (variant B, Klas 2026-11-30): the search's active filters as one
 * row per dimension. A row with two or more values leads with "Alla N" and narrows by toggle
 * chips; Sökord, Arbetsgivare and Matchning chips are removed with ×.
 *
 * It renders on the page outside the results Suspense boundary, so a click never swaps it for
 * the skeleton: each chip keeps its DOM node, and its focus, across the navigation it starts.
 *
 * Capture (ADR 0060): × and "Rensa" are deliberate searches and are stored, as they were in the
 * toolbar. A lens click and a grade × are view-state and are not.
 */
interface JobbChipPanelProps {
  /** Names a value picked since the page was loaded, which the labels read below knows nothing of. */
  taxonomy: TaxonomyTree | null;
  /** concept id → name, from the page's labels read. An id of the loaded search it lacks is an unknown code. */
  labels: Readonly<Record<string, string>>;
  /** concept id → the wider value covering it in its dimension, from the same read. */
  parents: ConceptParents;
  matchActive: boolean;
  /** Takes focus when a removal leaves no chip to move to: the results heading (DESIGN.md §6). */
  fallbackFocusId: string;
}

export function JobbChipPanel({
  taxonomy,
  labels,
  parents,
  matchActive,
  fallbackFocusId,
}: JobbChipPanelProps) {
  const t = useTranslations("jobads.ui");
  const tPanel = useTranslations("jobads.ui.chipPanel");
  const tDimension = useTranslations("jobads.dimensions");
  const tEnum = useTranslations("jobads.enums");
  const tGrade = useTranslations("jobads.ui.gradeFilter");
  const { state: view, landed, navigate, navigateExactly } = useJobbNavigation();
  const focusAfterCommit = useFocusAfterCommit();
  const panelRef = useRef<HTMLDivElement>(null);

  // Names and parents only ever accumulate. A labels read that failed or was rate-limited arrives
  // empty, and replacing what was known with nothing would rename every chip "Okänd kod" and
  // reorder the rows under the user's focus.
  const [known, setKnown] = useState({ labels, parents });
  const [lastRead, setLastRead] = useState({ labels, parents });
  if (labels !== lastRead.labels || parents !== lastRead.parents) {
    setLastRead({ labels, parents });
    setKnown({
      labels: { ...known.labels, ...labels },
      parents: { ...known.parents, ...parents },
    });
  }

  // #2373 — the search shown is the one asked for, and it runs ahead of the page and its two reads. The tree names
  // nearly all of it, first of the two so that no chip is renamed, and moved, when the page lands. A picked
  // occupation name is in neither; its chip waits for the page rather than calling a good value unknown.
  const treeNames = useMemo(() => taxonomyNames(taxonomy), [taxonomy]);
  const allParents = useMemo(() => withTaxonomyParents(known.parents, taxonomy), [known.parents, taxonomy]);
  const nameOf = (conceptId: string) => treeNames.get(conceptId) ?? known.labels[conceptId];
  const asked = new Set(chipConceptIds(landed));
  const groupsOf = (search: JobbUrlState) =>
    buildChipGroups(
      search,
      resolveLabel,
      remoteLabel,
      allParents,
      (id) => nameOf(id) !== undefined || asked.has(id),
    );

  function go(next: JobbUrlState, capture: boolean, choice?: Choice) {
    // #2579 — the search field's unfinished text goes along and can take away the chip that has the focus now.
    if (panelRef.current?.contains(document.activeElement))
      focusAfterCommit(() =>
        document.activeElement === document.body ? document.getElementById(fallbackFocusId) : null,
      );
    navigate(next, "push", capture ? captureRecentSearchAction : undefined, choice);
  }

  // DESIGN.md §6: focus lost with a removed chip goes to the next chip's stop, else the previous,
  // else the results heading. Moved before the navigation, while `leaving` is still in the DOM;
  // no stop inside `leaving` is a target, since it goes too.
  function releaseFocus(control: HTMLElement, leaving: Element = control) {
    if (!control.contains(document.activeElement)) return;
    const stops = [...(panelRef.current?.querySelectorAll<HTMLElement>("[data-chip-stop]") ?? [])];
    const at = stops.indexOf(control);
    const staying = (stop: HTMLElement) => !leaving.contains(stop);
    const target =
      stops.slice(at + 1).find(staying) ??
      stops.slice(0, at).reverse().find(staying) ??
      document.getElementById(fallbackFocusId);
    target?.focus();
  }

  const resolveLabel: ConceptLabelResolver = (_axis, conceptId) => {
    const resolved = nameOf(conceptId);
    if (resolved === undefined) return t("toolbar.unknownCode", { code: conceptId });
    // Anställningsform och omfattning byter språk med locale:n; ort och yrke är egennamn (#1537).
    return codedTaxonomyName(tEnum, conceptId, resolved);
  };
  const remoteLabel = tDimension("distans");
  const groups = groupsOf(view);

  function onLens(groupId: LensGroupId, target: LensTarget, control: HTMLElement) {
    const next = applyLensClick(view, groupId, target, allParents);
    if (next === null) return;
    // A click that leaves the row one value, its covered values dropped, turns the row's buttons
    // into a plain chip: none of them can keep the focus.
    const row = groupsOf(next).find((g) => g.id === groupId);
    if (row?.kind !== "lens") releaseFocus(control, control.closest("[data-chip-row]") ?? control);
    const choice =
      target.kind === "all"
        ? row?.chips.map((chip) => chip.label)
        : target.axis === "remote"
          ? remoteLabel
          : resolveLabel(target.axis, target.value);
    go(next, false, choice);
  }

  function onRemoveWord(chip: SearchChip, control: HTMLElement) {
    releaseFocus(control);
    go(removeChipFromState(view, chip), true, chip.value);
  }

  const employers = view.employer ?? [];
  const soleEmployer = employers.length === 1 ? employers[0] : undefined;
  const soleEmployerName = useSoleEmployerName(soleEmployer);
  // #1547 — one chip for the whole axis; a sole org.nr is named when the results named it (#1546).
  const employerLabel =
    soleEmployer === undefined
      ? t("toolbar.employerChipMany", { count: employers.length })
      : (soleEmployerName ?? formatOrgNr(soleEmployer));

  const grades: ReadonlyArray<ListMatchGrade> = matchActive
    ? view.matchGrades.filter(isListMatchGrade)
    : [];

  function clearAll(control: HTMLElement) {
    if (control === document.activeElement) document.getElementById(fallbackFocusId)?.focus();
    // "Rensa sökord och filter" clears a word still unfinished in the field too, so it is not searched.
    navigateExactly(
      {
        ...view,
        occupationGroup: [],
        occupationName: [],
        region: [],
        municipality: [],
        remote: false,
        junior: false,
        employmentType: [],
        worktimeExtent: [],
        employer: [],
        q: "",
        parked: EMPTY_PARKED,
      },
      "push",
      captureRecentSearchAction,
    );
  }

  if (groups.length === 0 && employers.length === 0 && grades.length === 0) return null;

  return (
    <div
      ref={panelRef}
      className="jp-chippanel"
      role="group"
      aria-label={t("toolbar.activeFiltersLabel")}
    >
      {groups.map((group) => (
        <ChipRow key={group.id} id={group.id} label={tPanel(`groups.${group.id}`)}>
          <GroupChips
            group={group}
            allLabel={(count) => tPanel("all", { count })}
            removeLabel={(chip) =>
              chip.excludedTerm !== undefined
                ? t("toolbar.removeExcludedTerm", { label: chip.excludedTerm })
                : t("toolbar.removeSearchTerm", { label: chip.label })
            }
            onLens={onLens}
            onRemoveWord={onRemoveWord}
          />
        </ChipRow>
      ))}

      {employers.length > 0 && (
        <ChipRow id="arbetsgivare" label={tPanel("groups.arbetsgivare")}>
          <RemovableChip
            label={employerLabel}
            removeLabel={t("toolbar.removeFilter", { label: employerLabel })}
            onRemove={(control) => {
              releaseFocus(control);
              go({ ...view, employer: [] }, true);
            }}
          />
        </ChipRow>
      )}

      {grades.length > 0 && (
        <ChipRow id="matchning" label={tPanel("groups.matchning")}>
          {grades.map((grade) => {
            const label = tGrade(`grade.${grade}`);
            return (
              <RemovableChip
                key={grade}
                label={label}
                removeLabel={t("toolbar.removeFilter", { label })}
                onRemove={(control) => {
                  releaseFocus(control);
                  go(
                    {
                      ...view,
                      matchGrades: view.matchGrades.filter((g) => g !== grade),
                      matchningOff: false,
                    },
                    false,
                  );
                }}
              />
            );
          })}
        </ChipRow>
      )}

      {groups.length > 0 && (
        <div className="jp-chippanel__actions">
          <button
            type="button"
            className="jp-clearlink"
            onClick={(e) => clearAll(e.currentTarget)}
          >
            {t("toolbar.clearAll")}
          </button>
        </div>
      )}
    </div>
  );
}

function ChipRow({ id, label, children }: { id: string; label: string; children: ReactNode }) {
  const labelId = `jobb-chiprow-${id}`;
  return (
    <div className="jp-chiprow" role="group" aria-labelledby={labelId} data-chip-row="">
      <span id={labelId} className="jp-chiprow__label">
        {label}
      </span>
      <div className="jp-chiprow__chips">{children}</div>
    </div>
  );
}

function GroupChips({
  group,
  allLabel,
  removeLabel,
  onLens,
  onRemoveWord,
}: {
  group: ChipGroup;
  allLabel: (count: number) => string;
  removeLabel: (chip: SearchChip) => string;
  onLens: (groupId: LensGroupId, target: LensTarget, control: HTMLElement) => void;
  onRemoveWord: (chip: SearchChip, control: HTMLElement) => void;
}) {
  switch (group.kind) {
    case "lens":
      return (
        <>
          <LensButton
            pressed={group.allPressed}
            label={allLabel(group.allCount)}
            onClick={(control) => onLens(group.id, { kind: "all" }, control)}
          />
          {group.chips.map((chip) => (
            <LensButton
              key={`${chip.axis}-${chip.value}`}
              pressed={chip.pressed}
              label={chip.label}
              onClick={(control) =>
                onLens(group.id, { kind: "value", axis: chip.axis, value: chip.value }, control)
              }
            />
          ))}
        </>
      );
    case "static":
      return (
        <>
          {group.chips.map((chip) => (
            <StaticChip key={`${chip.axis}-${chip.value}`} label={chip.label} />
          ))}
        </>
      );
    case "removable":
      return (
        <>
          {group.chips.map((chip) => {
            // #2148 — an excluded word is not a search term: its own icon and tone.
            const excluded = chip.excludedTerm !== undefined;
            return (
              <RemovableChip
                key={chip.value}
                label={chip.label}
                icon={excluded ? Minus : Search}
                excluded={excluded}
                removeLabel={removeLabel(chip)}
                onRemove={(control) => onRemoveWord(chip, control)}
              />
            );
          })}
        </>
      );
  }
}

function LensButton({
  pressed,
  label,
  onClick,
}: {
  pressed: boolean;
  label: string;
  onClick: (control: HTMLElement) => void;
}) {
  return (
    <button
      type="button"
      className="jp-lenschip"
      aria-pressed={pressed}
      data-chip-stop=""
      onClick={(e) => onClick(e.currentTarget)}
    >
      {pressed && <Check size={12} aria-hidden="true" />}
      {label}
    </button>
  );
}

function StaticChip({ label }: { label: string }) {
  return <span className="jp-filterchip jp-filterchip--static">{label}</span>;
}

function RemovableChip({
  label,
  icon: Icon,
  excluded = false,
  removeLabel,
  onRemove,
}: {
  label: string;
  icon?: typeof Search;
  excluded?: boolean;
  removeLabel: string;
  onRemove: (control: HTMLElement) => void;
}) {
  return (
    <span className={excluded ? "jp-filterchip jp-filterchip--excluded" : "jp-filterchip"}>
      {Icon && <Icon size={12} aria-hidden="true" />}
      {label}
      <button
        type="button"
        className="jp-filterchip__rm"
        data-chip-stop=""
        onClick={(e) => onRemove(e.currentTarget)}
        aria-label={removeLabel}
      >
        <X size={12} aria-hidden="true" />
      </button>
    </span>
  );
}
