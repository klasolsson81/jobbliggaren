"use client";

import { useCallback, useId, useMemo, useRef, useState } from "react";
import { useFormatter, useTranslations } from "next-intl";
import { Check, ChevronLeft, ChevronRight } from "lucide-react";
import { formatNumber } from "@/lib/i18n/format";
import { useFocusAfterCommit } from "@/lib/hooks/use-focus-after-commit";
import type { Choice } from "@/lib/job-ads/tokenize";
import { PopoverShell } from "@/components/popover/popover-shell";

/**
 * Platsbanken-mönster filter-popover (HANDOVER-v3.md §5.4, ADR 0055).
 * STRUKTUR-referens: src-v3/jobb.jsx `FilterPopover` — pixel-nära, men
 * window-globals/mock ersatta med conceptId↔label-kontraktet (ADR 0043 ACL)
 * och live searchParams-commit (ADR 0042 Beslut B, OFÖRÄNDRAT).
 *
 * Tvåkolumns kaskad: vänster = grupper (yrkesområden/län) som
 * navigationsrader, höger = aktiva gruppens val med "Välj alla"-rad överst.
 * Fas E2b (CTO VAL 3, docs/reviews/2026-06-11-sok-paritet-e2b-cto.md):
 * kontraktet är AXEL-MEDVETET via optionala `groupAxis`-props — "Välj
 * alla"-raden kan toggla GRUPPENS conceptId i en egen axel (Ort: hela
 * länet = ETT region-id; kommun-rader = municipality-axeln) i stället för
 * att materialisera höger-kolumnens ids i `selected`. Yrke utelämnar
 * `groupAxis` = degenererat enaxel-fall (parameterisering med data, inte
 * mode-flagga — Flag Argument-smell avvisat). Det tidigare enkelkolumns-
 * läget (Ort som platt Län-lista) utgick i E2b — noll konsumenter.
 *
 * ESC + klick utanför stänger, fokus återförs till triggern (jobbliggaren-design-a11y,
 * delat `useDismissable`-idiom — DRY, CLAUDE.md §9.1).
 */

export interface PopoverGroup {
  /** conceptId för gruppen (vänsterrad — yrkesområde/län). */
  conceptId: string;
  label: string;
  /** Val under gruppen (yrkesgrupper resp. kommuner). */
  items: ReadonlyArray<PopoverItem>;
}

export interface PopoverItem {
  /** conceptId som emitteras till URL (ADR 0042 Beslut B). */
  conceptId: string;
  label: string;
}

/**
 * A search composed into the popover (#2198, ADR 0180 D8): nodes the host renders. `field` sits
 * above the columns; `results`, while not null, takes the columns' place.
 * The popover holds no query state, no matching and no fetch.
 */
export interface PopoverSearch {
  readonly field: React.ReactElement;
  readonly results: React.ReactElement | null;
  /**
   * The host holds a selection the columns cannot show (#2199: occupation-names on /jobb), so the
   * header's "Rensa" shows even when no column row is ticked. Omitted, nothing changes.
   */
  readonly holdsHiddenSelection?: boolean;
}

/** The boolean row above the columns, and the composed search, are never passed together. */
type PopoverTopSlot =
  | {
      /**
       * #551 punkt 4 — en BOOLESK rad ovanför de två kolumnerna (Ort: "Distans").
       * Samma parameterisering-med-data som `groupAxis`, inte en flagga:
       * utelämnad (Yrke, Klass 2) → popovern renderar exakt som förut, byte för
       * byte. Raden ligger utanför kolumnerna därför att distans inte HAR någon
       * län→kommun-hierarki att navigera — backend unionerar den vid sidan av de
       * två id-axlarna (kommun ∨ län ∨ remote).
       */
      booleanAxis?: BooleanAxis;
      search?: never;
    }
  | {
      booleanAxis?: never;
      search?: PopoverSearch;
    };

interface BooleanAxis {
  label: string;
  /** Hjälptext under raden — förklarar att axeln BREDDAR, inte skär. */
  hint?: string;
  checked: boolean;
  onToggle: () => void;
}

type JobbFilterPopoverProps = JobbFilterPopoverBaseProps & PopoverTopSlot;

interface JobbFilterPopoverBaseProps {
  open: boolean;
  /** conceptId-lista för ITEM-axeln (occupationGroup eller municipality). */
  selected: ReadonlyArray<string>;
  /**
   * Live-commit: emitterar hela nästa conceptId-listan (item-axeln). `choice` is the visible name of the row clicked, or
   * for "Välj alla" the names of the group and all its rows; "Rensa" gives none (#2579).
   */
  onChange: (next: string[], choice?: Choice) => void;
  onClose: () => void;
  /** Återställ ALLA axlar denna picker äger (header-Rensa). */
  onClearAll: () => void;
  /** Triggerns ref — fokus-retur vid ESC/utanför-klick (a11y). */
  triggerRef: React.RefObject<HTMLButtonElement | null>;
  /** Vänster kolumn-titel (t.ex. "Yrkesområde", "Län"). */
  leftTitle: string;
  /**
   * Dialogens namn (E2d-Minor): bör matcha TRIGGERNS namn ("Ort"/
   * "Yrke") så skärmläsaren annonserar samma sak som pillen. Utelämnad →
   * faller till `leftTitle` (bakåtkompat).
   */
  dialogLabel?: string;
  /** Höger kolumn-titel (t.ex. "Yrkesgrupper", "Kommuner"). */
  rightTitle: string;
  /**
   * "Välj alla X"-radens text, GRUPP-specifik (E2d-Minor): Ort ger
   * "Hela Stockholms län" per aktivt län; Yrke ger statiskt "Välj alla
   * yrkesgrupper". Funktion av aktiv grupp i stället för en enda statisk
   * sträng (per-grupp-precision, jobbliggaren-design-copy).
   */
  selectAllLabel: (group: PopoverGroup) => string;
  groups: ReadonlyArray<PopoverGroup>;
  /** Civil degradering när grupperna inte kunde laddas. */
  emptyText: string;
  /** Höger kolumns tomtext (grupp utan val). */
  rightEmptyText: string;
  /**
   * Axel-medveten "Välj alla" (Ort, CTO VAL 3): raden togglar AKTIVA
   * gruppens conceptId i en EGEN axel (region) i stället för att
   * materialisera höger-kolumnens items i `selected`. `onClearColumn`
   * rensar båda axlarna för EN grupp (höger-kolumnens Rensa). Utelämnad
   * (Yrke) → "Välj alla" materialiserar item-ids i `selected` som förut.
   */
  groupAxis?: {
    selected: ReadonlyArray<string>;
    onToggleGroup: (groupConceptId: string) => void;
    onClearColumn: (groupConceptId: string) => void;
    /**
     * E2f (Klas rendered-feedback 2026-06-11): item-klick i dual-axis-läget
     * går till föräldern med BÅDA id:na — föräldern äger semantiken
     * ("hela länet minus kommun X" kräver kunskap om båda axlarna).
     */
    onToggleItem: (itemConceptId: string, groupConceptId: string) => void;
  };
  /**
   * Fas E2c (ADR 0067 Beslut 4) — per-option-counts för höger-kolumnens
   * item-rader (concept-id → count; saknad nyckel = 0). `null`/utelämnad =
   * counts ej laddade/degraderade → inga tal visas (popovern fullt
   * användbar — counts är en hint, aldrig en förutsättning).
   */
  counts?: Record<string, number> | null;
  /** Count för "Hela länet"-raden (gruppens eget id i grupp-facetten). */
  groupCounts?: Record<string, number> | null;
  /** Footer-yta ("Visa N annonser"-knappen, CTO VAL 2 — föräldern äger). */
  footer?: React.ReactNode;
}

// ADR 0055 Beslut 1's width; usePanelPosition narrows it to the viewport.
const PREFERRED_WIDTH = 580;

export function toggle(
  selected: ReadonlyArray<string>,
  conceptId: string,
  onChange: (next: string[]) => void,
) {
  onChange(
    selected.includes(conceptId)
      ? selected.filter((v) => v !== conceptId)
      : [...selected, conceptId],
  );
}

/** "Välj alla"/"Avmarkera alla" för en grupp av conceptId (enaxel-fallet). */
function toggleAll(
  selected: ReadonlyArray<string>,
  groupIds: ReadonlyArray<string>,
  allSelected: boolean,
  onChange: (next: string[]) => void,
) {
  if (allSelected) {
    onChange(selected.filter((v) => !groupIds.includes(v)));
    return;
  }
  const next = [...selected];
  for (const id of groupIds) if (!next.includes(id)) next.push(id);
  onChange(next);
}

function CheckRow({
  label,
  checked,
  onToggle,
  isAll,
  count,
  indeterminate,
  describedBy,
}: {
  label: string;
  checked: boolean;
  onToggle: () => void;
  /** id på en hjälptext som skärmläsaren ska läsa efter namnet. */
  describedBy?: string;
  /**
   * Avdelande rad-stil (jp-checkitem--all: underkant + semibold). Bärs av
   * "Välj alla"-raden och av den booleska axel-raden (#551) — den styr
   * UTSEENDE, inte semantik.
   */
  isAll?: boolean;
  /** Per-option-count (E2c) — undefined = counts ej laddade, inget tal. */
  count?: number;
  /**
   * Tri-state (E2d-Minor): vid partiellt val annonserar "Välj alla"-raden
   * `aria-checked="mixed"` (WAI-ARIA tri-state-checkbox) i stället för
   * false — skärmläsaren hör "delvis markerad", inte "omarkerad".
   */
  indeterminate?: boolean;
}) {
  const format = useFormatter();
  return (
    <div
      className={isAll ? "jp-checkitem jp-checkitem--all" : "jp-checkitem"}
      role="checkbox"
      aria-checked={indeterminate ? "mixed" : checked}
      aria-describedby={describedBy}
      tabIndex={0}
      onClick={onToggle}
      onKeyDown={(e) => {
        if (e.key === " " || e.key === "Enter") {
          e.preventDefault();
          onToggle();
        }
      }}
    >
      <span className="jp-checkitem__box">
        {checked && <Check size={14} aria-hidden="true" />}
      </span>
      {label}
      {count !== undefined && (
        <span className="jp-checkitem__count">
          ({formatNumber(format, count)})
        </span>
      )}
    </div>
  );
}

export function JobbFilterPopover({
  open,
  selected,
  onChange,
  onClose,
  onClearAll,
  triggerRef,
  leftTitle,
  dialogLabel,
  rightTitle,
  selectAllLabel,
  groups,
  emptyText,
  rightEmptyText,
  groupAxis,
  booleanAxis,
  search,
  counts,
  groupCounts,
  footer,
}: JobbFilterPopoverProps) {
  const t = useTranslations("jobads.ui");
  const tCommon = useTranslations("pages.common");
  const boolHintId = `jp-popover-boolaxis-hint-${useId()}`;
  const groupHeadingId = useId();
  const searchSlotRef = useRef<HTMLDivElement>(null);
  const groupHeadingRef = useRef<HTMLParagraphElement>(null);
  const leftRows = useRef(new Map<string, HTMLButtonElement>());
  const focusAfterCommit = useFocusAfterCommit();
  // An Escape the search field already handled (it clears its text) leaves the popover open.
  const keepOpenOnEscape = useCallback(
    (e: KeyboardEvent) =>
      e.defaultPrevented && searchSlotRef.current?.contains(e.target as Node) === true,
    [],
  );

  // Aktiv grupp (vänsterrad). E2f (Klas rendered-feedback 2026-06-11,
  // Platsbanken-paritet): startar TOM — höger kolumn visas först när
  // användaren valt ett län/yrkesområde (ingen auto-vald första grupp).
  // Reset till tom vid varje öppning via `key`-remount i föräldern — INTE
  // setState i en effect (react-hooks/set-state-in-effect).
  const [activeLeft, setActiveLeft] = useState<string | null>(null);

  const selectedSet = useMemo(() => new Set(selected), [selected]);
  const groupSelectedSet = useMemo(
    () => new Set(groupAxis?.selected ?? []),
    [groupAxis?.selected],
  );

  // Ingen groups[0]-fallback (E2f) — null tills användaren klickar vänster.
  const activeGroup =
    groups.find((g) => g.conceptId === activeLeft) ?? null;
  const rightItems = activeGroup?.items ?? [];
  const rightIds = rightItems.map((it) => it.conceptId);
  const activeGroupChecked =
    activeGroup != null && groupSelectedSet.has(activeGroup.conceptId);
  const rightAnySelected =
    rightIds.some((id) => selectedSet.has(id)) || activeGroupChecked;
  // "Välj alla"-radens checked-state: axel-medvetet = gruppens eget id;
  // enaxel = samtliga höger-ids markerade.
  const selectAllChecked = groupAxis
    ? activeGroupChecked
    : rightItems.length > 0 && rightIds.every((id) => selectedSet.has(id));
  // Tri-state (E2d-Minor): partiellt val = något valt men inte allt → "mixed".
  const selectAllMixed = !selectAllChecked && rightAnySelected;
  const anySelectedAnywhere =
    selected.length > 0 ||
    (groupAxis?.selected.length ?? 0) > 0 ||
    booleanAxis?.checked === true ||
    search?.holdsHiddenSelection === true;

  // In a sheet the columns show one at a time: the groups first, then the picked group's items.
  // The row that opened a group is hidden at level 2, so focus goes to the group's heading, and
  // back to that row when the user returns.
  const back = () => {
    const left = activeLeft;
    setActiveLeft(null);
    focusAfterCommit(() => (left === null ? null : leftRows.current.get(left)));
  };

  const renderColumns = (sheet: boolean, footed: boolean) => (
    <div className={footed ? "jp-popover__body jp-popover__body--footed" : "jp-popover__body"}>
      {/* Vänsterkolumnen NAVIGERAR aktiv grupp (avslöjar dess val till
          höger) — den väljer inget värde (det gör höger-kolumnens
          checkbox-rader). Därför en knapp-grupp (role="group" + <button>),
          inte role="listbox" (en listbox lovar single-tab-stop + roving
          tabindex + piltangenter, vilket interaktionen aldrig hade). Native
          <button> ger Enter/Space + fokus gratis; aktiv rad via aria-pressed.
          Paritet med ort-kaskaden (CTO-verdikt 2026-06-22). */}
      <div
        className="jp-popover__col"
        role="group"
        aria-label={leftTitle}
        hidden={sheet && activeGroup !== null ? true : undefined}
      >
        <div className="jp-popover__colhead">
          <span className="jp-popover__title">{leftTitle}</span>
          {anySelectedAnywhere && (
            <button
              type="button"
              className="jp-clearlink"
              onClick={onClearAll}
            >
              {t("popover.clear")}
            </button>
          )}
        </div>
        {groups.length === 0 ? (
          <div className="jp-popover__empty px-4 py-3">
            {emptyText}
          </div>
        ) : (
          groups.map((g) => {
            const active = activeGroup?.conceptId === g.conceptId;
            const hasSel =
              g.items.some((it) => selectedSet.has(it.conceptId)) ||
              groupSelectedSet.has(g.conceptId);
            return (
              <button
                key={g.conceptId}
                ref={(el) => {
                  if (el) leftRows.current.set(g.conceptId, el);
                  else leftRows.current.delete(g.conceptId);
                }}
                type="button"
                className="jp-popover-row"
                aria-pressed={active}
                onClick={() => {
                  setActiveLeft(g.conceptId);
                  if (sheet) focusAfterCommit(() => groupHeadingRef.current);
                }}
              >
                <span
                  style={{
                    display: "flex",
                    alignItems: "center",
                    gap: 8,
                  }}
                >
                  {hasSel && !active && (
                    <span
                      aria-hidden="true"
                      style={{
                        width: 8,
                        height: 8,
                        borderRadius: 999,
                        background: "var(--jp-leaf-600)",
                      }}
                    />
                  )}
                  {g.label}
                </span>
                <ChevronRight
                  size={14}
                  className="jp-popover-row__chev"
                  aria-hidden="true"
                />
              </button>
            );
          })
        )}
      </div>

      <div
        className="jp-popover__col"
        hidden={sheet && activeGroup === null ? true : undefined}
        role={sheet && activeGroup ? "group" : undefined}
        aria-labelledby={sheet && activeGroup ? groupHeadingId : undefined}
      >
        <div className="jp-popover__colhead">
          {sheet && activeGroup ? (
            <button type="button" className="jp-textaction jp-popover__back" onClick={back}>
              <ChevronLeft size={14} aria-hidden="true" />
              {tCommon("back")}
            </button>
          ) : (
            <span className="jp-popover__title">{rightTitle}</span>
          )}
          {rightAnySelected && activeGroup && (
            <button
              type="button"
              className="jp-clearlink"
              onClick={() => {
                if (groupAxis) {
                  groupAxis.onClearColumn(activeGroup.conceptId);
                } else {
                  onChange(
                    selected.filter((v) => !rightIds.includes(v)),
                  );
                }
              }}
            >
              {t("popover.clear")}
            </button>
          )}
        </div>
        {sheet && activeGroup && (
          <p
            id={groupHeadingId}
            ref={groupHeadingRef}
            tabIndex={-1}
            className="jp-popover__grouphead"
          >
            {activeGroup.label}
          </p>
        )}
        {rightItems.length === 0 ? (
          <div className="jp-popover__empty px-4 py-3">
            {rightEmptyText}
          </div>
        ) : (
          <>
            <CheckRow
              label={activeGroup ? selectAllLabel(activeGroup) : ""}
              checked={selectAllChecked}
              indeterminate={selectAllMixed}
              isAll
              // "Hela länet"-radens count = gruppens eget id i grupp-
              // facetten (region). Enaxel-fallet (Yrke) har ingen
              // grupp-count — summan vore semantiskt fel (CTO VAL 2-not).
              count={
                groupAxis && activeGroup && groupCounts
                  ? (groupCounts[activeGroup.conceptId] ?? 0)
                  : undefined
              }
              onToggle={() => {
                if (groupAxis && activeGroup) {
                  groupAxis.onToggleGroup(activeGroup.conceptId);
                } else {
                  toggleAll(
                    selected,
                    rightIds,
                    selectAllChecked,
                    (next) =>
                      onChange(next, activeGroup ? [activeGroup.label, ...rightItems.map((it) => it.label)] : undefined),
                  );
                }
              }}
            />
            {rightItems.map((it) => (
              <CheckRow
                key={it.conceptId}
                label={it.label}
                // E2f: när hela länet är valt RENDERAS alla kommun-rader
                // markerade (Platsbanken-paritet — tydligt vad valet
                // omfattar); klick på en sådan rad = "hela länet minus
                // denna" (förälderns semantik via onToggleItem).
                checked={
                  selectedSet.has(it.conceptId) ||
                  (groupAxis !== undefined && activeGroupChecked)
                }
                // Saknad nyckel = 0 träffar (counts laddade); null/undefined
                // counts = inget tal alls (tyst degradering).
                count={counts ? (counts[it.conceptId] ?? 0) : undefined}
                onToggle={() => {
                  if (groupAxis && activeGroup) {
                    groupAxis.onToggleItem(
                      it.conceptId,
                      activeGroup.conceptId,
                    );
                  } else {
                    toggle(selected, it.conceptId, (next) => onChange(next, it.label));
                  }
                }}
              />
            ))}
          </>
        )}
      </div>
    </div>
  );

  return (
    <PopoverShell
      open={open}
      onClose={onClose}
      triggerRef={triggerRef}
      preferredWidth={PREFERRED_WIDTH}
      label={dialogLabel ?? leftTitle}
      fieldRef={search ? searchSlotRef : undefined}
      keepOpenOnEscape={search ? keepOpenOnEscape : undefined}
    >
      {(placement) => {
        const sheet = placement === "sheet";
        // Distans and the search field choose among the groups, so in a sheet they belong to the
        // level where the groups show.
        const levelOne = !sheet || activeGroup === null;
        const footed = sheet && Boolean(footer);
        const columns = renderColumns(sheet, footed && !search);
        return (
          <>
            {/* Utanför __body: distans har ingen län→kommun-hierarki att navigera.
                Raden och dess hjälptext är EN grupp, och avdelaren sitter på gruppen —
                den skiljer axeln från Län/Kommun-kolumnerna, inte kryssrutan från sin
                egen förklaring. `isAll` blir därmed false för varje konsument som skickar en hint (alla
                i dag) och är kvar bara för en framtida hint-lös rad, som behöver
                avdelaren på själva raden. Att raden då också tappar `--all`:s semibold
                är AVSIKTLIGT: "Distans räknas som egen ort" (designhandoffen), alltså
                ett ort-val bland andra — inte en kategorirubrik. */}
            {booleanAxis && levelOne && (
              <div className="jp-popover__boolaxis">
                <CheckRow
                  label={booleanAxis.label}
                  checked={booleanAxis.checked}
                  onToggle={booleanAxis.onToggle}
                  describedBy={booleanAxis.hint ? boolHintId : undefined}
                  isAll={!booleanAxis.hint}
                />
                {booleanAxis.hint && (
                  <p
                    id={boolHintId}
                    className="text-body-sm text-text-primary px-4 pt-2 pb-2"
                  >
                    {booleanAxis.hint}
                  </p>
                )}
              </div>
            )}
            {search ? (
              <div className={footed ? "jp-popover__frame jp-popover__frame--footed" : "jp-popover__frame"}>
                {levelOne && (
                  <div ref={searchSlotRef} className="jp-popover__search">
                    {search.field}
                  </div>
                )}
                {search.results !== null ? (
                  <div className="jp-popover__results">{search.results}</div>
                ) : (
                  columns
                )}
              </div>
            ) : (
              columns
            )}
            {footer && <div className="jp-popover__foot">{footer}</div>}
          </>
        );
      }}
    </PopoverShell>
  );
}
