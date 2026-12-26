"use client";

import { useId } from "react";
import { useFormatter, useLocale, useTranslations } from "next-intl";
import { Check } from "lucide-react";
import type { TaxonomyOption } from "@/lib/dto/taxonomy";
import type { Choice } from "@/lib/job-ads/tokenize";
import { formatNumber } from "@/lib/i18n/format";
import { codedTaxonomyOptions } from "@/lib/i18n/coded-taxonomy";
import { PopoverShell } from "@/components/popover/popover-shell";

/**
 * Klass-2-filterpanel (ADR 0067 Fas E, rad 109 "Filter-panel", 2026-06-13).
 * EN-kolumns popover — INTE den tvåkolumns-kaskade `JobbFilterPopover`.
 * Speglar Platsbankens panel: staplade sektioner, varje med en röd
 * "Rensa"-text-länk (`.jp-clearlink`) uppe till höger.
 *
 * Sektioner (Klas-låsta produktbeslut):
 * - **Omfattning** (worktimeExtent) = RADIO single-select: "Alla" (= inget
 *   filter) / Heltid / Deltid. Val mappar till en worktimeExtent-array med
 *   0 eller 1 element.
 * - **Anställningsform** (employmentType) = CHECKBOX multi-select: ALLA
 *   options ur `taxonomy.employmentTypes` med deras RIKTIGA JobTech-labels
 *   ("honest 8" — ingen kurering/om-etikettering/utelämning).
 *   ⚠ Låset gäller Platsbanken-pariteten, alltså `sv`: ingen option utelämnas,
 *   ingen slås ihop, och ingen döps om till en snyggare svensk term. Det binder
 *   INTE vilket språk etiketten visas på: Klas avgjorde 2026-08-28 att låset inte
 *   binder språket. Svensk rendering är byte-identisk med källan efteråt, mekaniskt
 *   pinnat i `src/lib/i18n/coded-taxonomy.test.ts`. Den engelska formen bor i
 *   `messages/en/jobads.json` (#1537).
 *
 * Facet-counts (PR-3): per-option-antal ("Heltid (29 427)") via debouncade
 * `useFacetCounts`-hooks (föräldern äger). null → inga tal renderas (degraderad/
 * pre-fetch); panelen är fullt funktionell utan dem. "Alla"-radion bär INGET tal
 * (summan ägs av list-svarets totalCount, SPOT — samma som Yrkes "Välj alla").
 *
 * #2261 — the junior IT filter sits first, as one checkbox with a hint. It needs no taxonomy, so it
 * renders even when the two sections below could not be loaded. It has no count (senior-cto-advisor
 * D3: a boolean has no concept-id key space, and Distans has none either).
 *
 * Shell-infrastruktur (DRY, CLAUDE.md §9.1): `PopoverShell`, samma skal som
 * `JobbFilterPopover`, så position, fokus, outside-click och Esc beter sig
 * konsekvent (jobbliggaren-design-a11y / ADR 0047).
 */

// "Alla"-radens sentinel-värde i radio-gruppen — INTE ett conceptId. Tom
// worktimeExtent-array = inget filter; "Alla" är radio-UI-representationen.
const WORKTIME_ALL = "__all__";

interface JobbKlass2PanelProps {
  open: boolean;
  /** Anställningsform-options (råa JobTech-labels, "honest 8"). */
  employmentTypeOptions: ReadonlyArray<TaxonomyOption>;
  /** Omfattning-options (Heltid/Deltid; "Alla" adderas i panelen). */
  worktimeExtentOptions: ReadonlyArray<TaxonomyOption>;
  /** Valda anställningsform-conceptId (checkbox-multi). */
  employmentType: ReadonlyArray<string>;
  /** Valt omfattning-conceptId (radio-single → 0–1 element). */
  worktimeExtent: ReadonlyArray<string>;
  /** Per-option facet-counts (PR-3) — null = inga tal (degraderad/pre-fetch). */
  employmentTypeCounts?: Record<string, number> | null;
  worktimeExtentCounts?: Record<string, number> | null;
  /** Live-commit: hela nästa anställningsform-listan. `choice` is the name clicked; "Rensa" gives none (#2579). */
  onEmploymentTypeChange: (next: string[], choice?: string) => void;
  /** Live-commit: 0 eller 1 omfattning-conceptId (radio). `choice` as above; "Alla" gives none, an arrow key all. */
  onWorktimeExtentChange: (next: string[], choice?: Choice) => void;
  /** `?junior=on` (#2261): the junior IT filter. */
  junior: boolean;
  onJuniorToggle: () => void;
  onClose: () => void;
  /** Triggerns ref — fokus-retur vid Esc/utanför-klick (a11y). */
  triggerRef: React.RefObject<HTMLButtonElement | null>;
  /** Footer-yta ("Visa N annonser"-knappen — föräldern äger). */
  footer?: React.ReactNode;
  /** Civil degradering när options inte kunde laddas. */
  emptyText: string;
}

export function JobbKlass2Panel({
  open,
  employmentTypeOptions,
  worktimeExtentOptions,
  employmentType,
  worktimeExtent,
  employmentTypeCounts,
  worktimeExtentCounts,
  onEmploymentTypeChange,
  onWorktimeExtentChange,
  junior,
  onJuniorToggle,
  onClose,
  triggerRef,
  footer,
  emptyText,
}: JobbKlass2PanelProps) {
  const t = useTranslations("jobads.ui");
  const tDimension = useTranslations("jobads.dimensions");
  const juniorHintId = `jp-panel-junior-hint-${useId()}`;
  const tEnum = useTranslations("jobads.enums");
  const collator = new Intl.Collator(useLocale());
  const format = useFormatter();

  // Aktivt radio-värde: första (enda) valda conceptId eller "Alla"-sentinel.
  const activeWorktime = worktimeExtent[0] ?? WORKTIME_ALL;
  // "Alla" först, därefter options ordnade efter det NAMN som visas (Klas-beslut
  // 2026-08-28). Backend ordnar på den svenska etiketten, så före #1537 kom namn och
  // ordning ur samma språk; att bara översätta namnen hade lämnat `en` utan ordning alls.
  // Mätt no-op i `sv` — se `codedTaxonomyOptions`.
  const worktimeRadioOptions: ReadonlyArray<{ value: string; label: string }> =
    [
      { value: WORKTIME_ALL, label: tDimension("all") },
      ...codedTaxonomyOptions(tEnum, collator, worktimeExtentOptions).map((o) => ({
        value: o.conceptId,
        label: o.label,
      })),
    ];
  const employmentCheckOptions = codedTaxonomyOptions(
    tEnum,
    collator,
    employmentTypeOptions,
  );

  const noOptions =
    employmentTypeOptions.length === 0 && worktimeExtentOptions.length === 0;

  function chooseWorktime(opt: { value: string; label: string }) {
    // The option already on changes nothing, so a word half typed in the search field is not searched either (#2579).
    if (opt.value === activeWorktime) return;
    if (opt.value === WORKTIME_ALL) onWorktimeExtentChange([]);
    else onWorktimeExtentChange([opt.value], opt.label);
  }
  // An arrow key chooses every option on the way to the one wanted, so a word half typed may begin any of the names.
  function stepToWorktime(opt: { value: string }) {
    if (opt.value === activeWorktime) return;
    const names = worktimeRadioOptions.filter((o) => o.value !== WORKTIME_ALL).map((o) => o.label);
    onWorktimeExtentChange(opt.value === WORKTIME_ALL ? [] : [opt.value], names);
  }
  function toggleEmployment({ conceptId, label }: { conceptId: string; label: string }) {
    onEmploymentTypeChange(
      employmentType.includes(conceptId)
        ? employmentType.filter((v) => v !== conceptId)
        : [...employmentType, conceptId],
      label,
    );
  }

  return (
    <PopoverShell
      open={open}
      onClose={onClose}
      triggerRef={triggerRef}
      preferredWidth={320}
      label={t("klass2.dialogLabel")}
      className="jp-panel"
    >
      <div className="jp-panel__body">
        {/* ── Juniora IT-jobb (#2261, one checkbox) ── */}
        <div className="jp-panel__section">
          <div
            className="jp-checkitem"
            role="checkbox"
            aria-checked={junior}
            aria-describedby={juniorHintId}
            tabIndex={0}
            onClick={onJuniorToggle}
            onKeyDown={(e) => {
              if (e.key === " " || e.key === "Enter") {
                e.preventDefault();
                onJuniorToggle();
              }
            }}
          >
            <span className="jp-checkitem__box">
              {junior && <Check size={14} aria-hidden="true" />}
            </span>
            {t("klass2.junior")}
          </div>
          <p id={juniorHintId} className="text-body-sm text-text-primary px-4 pt-2 pb-2">
            {t("klass2.juniorHint")}
          </p>
        </div>
        {noOptions ? (
          // A section of its own, so the divider separates it from the junior checkbox above; the padding
          // sits on the inner element because the section rule sets its own.
          <div className="jp-panel__section">
            <div className="jp-popover__empty p-4">{emptyText}</div>
          </div>
        ) : (
          <>
            {/* ── Omfattning (radio single-select) ── */}
            <div className="jp-panel__section">
              <div className="jp-panel__sectionhead">
                <span className="jp-popover__title">{tDimension("omfattning")}</span>
                {worktimeExtent.length > 0 && (
                  <button
                    type="button"
                    className="jp-clearlink"
                    onClick={() => onWorktimeExtentChange([])}
                  >
                    {t("klass2.clear")}
                  </button>
                )}
              </div>
              <div
                role="radiogroup"
                aria-label={tDimension("omfattning")}
                className="jp-panel__group"
              >
                {worktimeRadioOptions.map((opt, index) => {
                  const checked = activeWorktime === opt.value;
                  return (
                    <div
                      key={opt.value}
                      className="jp-radioitem"
                      role="radio"
                      aria-checked={checked}
                      // Roving tabindex: bara den valda radion är i tab-ordningen
                      // (en tab-stop för hela gruppen, WAI-ARIA radiogroup).
                      tabIndex={checked ? 0 : -1}
                      onClick={() => chooseWorktime(opt)}
                      onKeyDown={(e) => {
                        if (e.key === " " || e.key === "Enter") {
                          e.preventDefault();
                          chooseWorktime(opt);
                          return;
                        }
                        // Pilnavigering (WAI-ARIA radiogroup): flytta val + fokus.
                        if (
                          e.key === "ArrowDown" ||
                          e.key === "ArrowRight" ||
                          e.key === "ArrowUp" ||
                          e.key === "ArrowLeft"
                        ) {
                          e.preventDefault();
                          const dir =
                            e.key === "ArrowDown" || e.key === "ArrowRight"
                              ? 1
                              : -1;
                          const nextIndex =
                            (index + dir + worktimeRadioOptions.length) %
                            worktimeRadioOptions.length;
                          const next = worktimeRadioOptions[nextIndex];
                          if (!next) return;
                          stepToWorktime(next);
                          const parent = e.currentTarget.parentElement;
                          const target = parent?.children[nextIndex];
                          if (target instanceof HTMLElement) target.focus();
                        }
                      }}
                    >
                      <span className="jp-radioitem__dot" aria-hidden="true">
                        {checked && <span className="jp-radioitem__fill" />}
                      </span>
                      {opt.label}
                      {/* "Alla"-radion bär inget tal (summan = totalCount, SPOT). */}
                      {opt.value !== WORKTIME_ALL && worktimeExtentCounts && (
                        <span className="jp-radioitem__count">
                          ({formatNumber(format, worktimeExtentCounts[opt.value] ?? 0)})
                        </span>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>

            {/* ── Anställningsform (checkbox multi-select) ── */}
            <div className="jp-panel__section">
              <div className="jp-panel__sectionhead">
                <span className="jp-popover__title">{tDimension("anstallningsform")}</span>
                {employmentType.length > 0 && (
                  <button
                    type="button"
                    className="jp-clearlink"
                    onClick={() => onEmploymentTypeChange([])}
                  >
                    {t("klass2.clear")}
                  </button>
                )}
              </div>
              <div role="group" aria-label={tDimension("anstallningsform")}>
                {employmentCheckOptions.map((opt) => {
                  const checked = employmentType.includes(opt.conceptId);
                  return (
                    <div
                      key={opt.conceptId}
                      className="jp-checkitem"
                      role="checkbox"
                      aria-checked={checked}
                      tabIndex={0}
                      onClick={() => toggleEmployment(opt)}
                      onKeyDown={(e) => {
                        if (e.key === " " || e.key === "Enter") {
                          e.preventDefault();
                          toggleEmployment(opt);
                        }
                      }}
                    >
                      <span className="jp-checkitem__box">
                        {checked && <Check size={14} aria-hidden="true" />}
                      </span>
                      {opt.label}
                      {employmentTypeCounts && (
                        <span className="jp-checkitem__count">
                          ({formatNumber(format, employmentTypeCounts[opt.conceptId] ?? 0)})
                        </span>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          </>
        )}
      </div>
      {footer && <div className="jp-popover__foot">{footer}</div>}
    </PopoverShell>
  );
}
