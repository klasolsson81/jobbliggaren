"use client";

// "use client": yrkes-sektionen håller filter-/aktiv-kolumn-state, en CV-suggest
// (pending/diskriminerat resultat-state) och en disclosure-toggle för manuell
// "Lägg till yrken"-kaskaden. Extraherad ur match-preferences-dialog (ADR 0077
// STEG 5) och delad med match-setup-rail-modal (epik #526). INGEN AI (deterministisk, ADR 0071);
// CV-förslag PRE-ADDAS till draften (chips) men skrivs ALDRIG till servern förrän
// värden sparar (propose-and-approve, ADR 0040 Beslut 4 / 0076).

import { useEffect, useId, useMemo, useRef, useState, useTransition } from "react";
import { ChevronRight, Plus } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  CvUploadForm,
  type UploadOutcome,
} from "@/components/resumes/cv-upload-form";
import { UploadedFileNotice } from "@/components/resumes/uploaded-file-notice";
import { InfoDialog } from "@/components/common/info-dialog";
import { OccupationSearchField } from "@/components/occupation-search/occupation-search-field";
import {
  OccupationSearchResults,
  occupationSearchBox,
} from "@/components/occupation-search/occupation-search-results";
import { revealColumn } from "@/components/occupation-search/reveal-column";
import type { TaxonomyOccupationField } from "@/lib/dto/taxonomy";
import {
  suggestOccupationsFromCvAction,
  suggestOccupationsFromParsedResumeAction,
  type CvSuggestResult,
} from "@/lib/actions/match-preferences";
import { useFocusAfterCommit } from "@/lib/hooks/use-focus-after-commit";
import { useOccupationSearch } from "@/lib/hooks/use-occupation-search";
import {
  flattenOccupationGroups,
  labelsForSelected,
  type Option,
} from "./match-preferences-shared";
import { CheckItem, PinnedChips, useChipRemovalFocus } from "./section-helpers";
import { PreferenceChip } from "./preference-chip";

interface OccupationSectionProps {
  readonly occupationFields: ReadonlyArray<TaxonomyOccupationField>;
  /** Valda yrkesgrupp-concept-id (draft). */
  readonly selected: ReadonlyArray<string>;
  /** Toggla ett yrkesgrupp-concept-id i draften (chip-borttagning + kaskad-rad). */
  readonly onToggle: (conceptId: string) => void;
  /**
   * Ersätt hela yrkes-valet (draft). Används för CV-förslagets pre-add (merge av
   * kandidater in i draften) — chips, inte en separat kryss-checklista. Behövs
   * eftersom pre-add skriver flera id på en gång; `onToggle` är en-i-taget.
   */
  readonly onReplace: (next: string[]) => void;
  /** Töm yrkes-valet helt. */
  readonly onClear: () => void;
  /** CV-importflödets route (tom-state-länken i CV-förslaget). */
  readonly importCvHref: string;
  /**
   * Unik DOM-id-prefix så sektionen kan monteras i flera värdar utan
   * id-kollision (dialog vs wizard). Default behåller dialogens tidigare id:n.
   */
  readonly idPrefix?: string;
  /** Open the "Lägg till yrken" picker at mount: an empty part opens its picker directly (#1918). */
  readonly initialPickerOpen?: boolean;
  /**
   * Wizard-prefill: kör CV-förslaget automatiskt när sektionen monteras (en
   * gång). Förslagen PRE-ADDAS till draften (chips) — de skrivs ALDRIG till
   * servern (propose-and-approve). I dialogen är detta `false` (knapp-driven).
   */
  readonly autoSuggestFromCv?: boolean;
  /**
   * The import the CV proposals are read from (`occupation_proposals`, no DEK, no CV text). Left out,
   * they are derived from the saved CV's `latestRole`: the settings dialog, and the guide when the
   * import is gone.
   */
  readonly parsedResumeId?: string;
  /**
   * The host already holds this CV's proposals in its draft, or the user has chosen without them. The
   * section mounts anew on every visit to its step, and must not put back an occupation the user removed.
   */
  readonly suggestionsSettled?: boolean;
  /** The group ids the proposals added to the draft, those already chosen left out. */
  readonly onSuggestionsAdded?: (conceptIds: ReadonlyArray<string>) => void;
  /**
   * A CV was uploaded inside this section. A host that takes it owns the CV: it hands back the new
   * `parsedResumeId` with a new key, and the section then proposes as it mounts. It also says if the
   * file was not stored.
   */
  readonly onCvUploaded?: (outcome: UploadOutcome, fileName?: string) => void;
  /**
   * exp-per-occ (ADR 0079-amendment PR-4): erfarenhets-overlayn (draft) per
   * yrkesgrupp-concept-id. `null` = angiven men ej specificerad / tomt fält,
   * `0` = "noll år" (skilda värden). Ett id utan nyckel renderar ett tomt
   * fält. Värden bor PÅ chippen (lokalitet) — ett borttaget yrke tappar sitt år
   * i värden (denna komponent skriver bara overlay-fältet; värden droppar
   * nyckeln när chippen tas bort).
   */
  readonly experienceByConceptId?: Readonly<Record<string, number | null>>;
  /**
   * exp-per-occ (ADR 0079-amendment PR-4): användaren ändrade ett yrkes
   * ungefärliga år. `null` = tomt fält (ej angivet). Värden äger overlay-mapen.
   * Utelämnad → år-fälten renderas inte (kortet/läs-ytor utan redigering).
   */
  readonly onExperienceChange?: (
    conceptId: string,
    years: number | null
  ) => void;
  /**
   * exp-per-occ (ADR 0079-amendment PR-4): CV-förslaget pre-addar yrken (chips)
   * OCH bär nu deras CV-härledda `approximateYears`. När förslaget pre-addas
   * seedas dessa år in i overlayn via detta callback — MEN endast för yrken som
   * inte redan har ett användar-angivet värde (värden bevakar det; se
   * `onReplace`-pre-add nedan). `0` och `null` bevaras skilt. Utelämnad → ingen
   * år-seed (år-redigering inte aktiverad i denna host).
   */
  readonly onSeedExperience?: (
    seed: Readonly<Record<string, number | null>>
  ) => void;
}

/**
 * YRKEN-sektionen: pinnade chips (inkl. CV-förslag pre-addade) + EN tydlig
 * "Lägg till yrken"-CTA som öppnar en inline-disclosure med
 * filter/tvåkolumns-kaskad. Den rikaste preferens-sektionen. Återanvänds av
 * BÅDE match-preferences-dialog och match-setup-rail-modal.
 */
export function OccupationSection({
  occupationFields,
  selected,
  onToggle,
  onReplace,
  onClear,
  importCvHref,
  idPrefix = "match-dialog",
  initialPickerOpen = false,
  autoSuggestFromCv = false,
  parsedResumeId,
  suggestionsSettled = false,
  onSuggestionsAdded,
  onCvUploaded,
  experienceByConceptId,
  onExperienceChange,
  onSeedExperience,
}: OccupationSectionProps) {
  const t = useTranslations("settings");
  const occupationOptions = useMemo(
    () => flattenOccupationGroups(occupationFields),
    [occupationFields]
  );

  // The search term lives in this state and nowhere else: never a URL, storage, a Server Action
  // argument or a DTO (security-auditor Minor 6).
  const [occupationQuery, setOccupationQuery] = useState("");
  const occupationSearch = useOccupationSearch(occupationQuery);
  const searchBox = occupationSearchBox(occupationSearch);
  const [activeField, setActiveField] = useState<string | null>(null);

  // Manuell "Lägg till yrken"-disclosure (kollapsad tills CTA:n klickas — inget
  // "skrivs ut på en gång"). Inline-kaskad i stället för popover: en
  // absolut-positionerad popover skulle misspositioneras + slåss med Radix
  // Dialogens fokus-trap/Esc inuti modalen (se rapport). Disclosuren bär samma
  // markup som tidigare inline-kaskad, dold bakom EN knapp.
  const [pickerOpen, setPickerOpen] = useState(initialPickerOpen);
  const panelRef = useRef<HTMLDivElement | null>(null);
  // The picker's own button: where focus goes when the last chip, or everything by "Rensa", goes.
  const ctaRef = useRef<HTMLButtonElement | null>(null);
  const groupsColumnRef = useRef<HTMLDivElement | null>(null);
  const groupsHeadingRef = useRef<HTMLParagraphElement | null>(null);
  const focusAfterCommit = useFocusAfterCommit();

  // CV-förslag (pending/diskriminerat). noCv/noRole/error/unauthorized visas
  // inline; "candidates" pre-addas till draften (chips) i stället för att
  // renderas som en separat kryss-checklista.
  const [cvResult, setCvResult] = useState<CvSuggestResult | null>(null);
  const [isCvSuggesting, startCvSuggest] = useTransition();

  // Spår 4 (Klas 2026-06-21): "Inget CV uppladdat"-staten laddar upp CV:t INLINE
  // (CvUploadForm i samma modal) i stället för att navigera bort till
  // /cv/importera-sidan. INGEN nästlad Radix-Dialog — CvUploadForm är ett vanligt
  // formulär (samma inline-användning som welcome-modalen), så ingen orphan-overlay.
  // localUpload = det just inline-uppladdade parsed_resume:t (welcome-flödets
  // parsedResumeId-prop tar fortfarande företräde).
  const [uploadOpen, setUploadOpen] = useState(false);
  const [localUpload, setLocalUpload] = useState<UploadOutcome | null>(null);

  function runCvSuggest(explicitParsedId?: string) {
    // Prioritet: ett just inline-uppladdat CV (explicit) → welcome-flödets prop →
    // ett tidigare inline-uppladdat → annars promotade Resume:ts latestRole.
    const parsedId = explicitParsedId ?? parsedResumeId ?? localUpload?.parsedResumeId;
    setCvResult(null);
    startCvSuggest(async () => {
      const result = parsedId
        ? await suggestOccupationsFromParsedResumeAction(parsedId)
        : await suggestOccupationsFromCvAction();
      setCvResult(result);
      // PRE-ADD: kandidaterna läggs till draften som borttagbara chips
      // (propose-and-approve — draft-only, inget skrivs till servern). Merge med
      // befintligt val, dedupe (om användaren redan valt något manuellt).
      if (result.kind === "candidates" && result.candidates.length > 0) {
        const candidateIds = result.candidates.map(
          (c) => c.occupationGroupConceptId
        );
        onReplace([...new Set([...selected, ...candidateIds])]);
        onSuggestionsAdded?.(candidateIds.filter((id) => !selected.includes(id)));
        // exp-per-occ (ADR 0079-amendment PR-4): seeda CV-härledda år in i
        // overlayn. Bär bara med kandidater som FAKTISKT har ett härlett år
        // (`approximateYears` satt — `null`/`0` är båda giltiga, undefined inte:
        // titel-derive-vägen sätter aldrig fältet). Värden mergar bara in dessa
        // för yrken som inte redan har ett användar-angivet värde (subset-vakt
        // bor i värden). `0` och `null` skickas vidare oförändrat.
        const seed: Record<string, number | null> = {};
        for (const c of result.candidates) {
          if (c.approximateYears !== undefined) {
            seed[c.occupationGroupConceptId] = c.approximateYears;
          }
        }
        if (Object.keys(seed).length > 0) {
          onSeedExperience?.(seed);
        }
      }
    });
  }

  // Inline-uppladdning klar. Parsen är förslagskällan i BÅDA utfallen — läsningen
  // släpper igenom en promotad parse till dess ägare.
  function handleCvUploaded(outcome: UploadOutcome, fileName?: string) {
    setUploadOpen(false);
    if (onCvUploaded) {
      onCvUploaded(outcome, fileName);
      return;
    }
    setLocalUpload(outcome);
    runCvSuggest(outcome.parsedResumeId);
  }

  // Wizard-prefill: kör CV-suggest en gång vid montering. "use client"-effekt
  // motiverad — den läser CV:t (server-action) först efter att klient-ön är
  // hydrerad; inget av det går i en Server Component. Körs EN gång (ref-vakt).
  const autoRan = useRef(false);
  useEffect(() => {
    if (autoSuggestFromCv && !suggestionsSettled && !autoRan.current) {
      autoRan.current = true;
      runCvSuggest();
    }
    // En-gångs-körning vid montering via ref-vakt; runCvSuggest behöver inte
    // vara i deps (ej refererad reaktivt — ref-vakten gör körningen idempotent).
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [autoSuggestFromCv]);

  const occupationChips = labelsForSelected(selected, occupationOptions);
  const activeGroups =
    occupationFields.find((f) => f.conceptId === activeField)?.occupationGroups ??
    [];

  // "Välj alla yrkesgrupper" för det aktiva yrkesområdet (paritet med jobbsidans
  // JobbFilterPopover "Välj alla X"-rad). Togglar HELA det aktiva fältets grupper
  // i ETT klick men bevarar val i andra fält (merge/diff via onReplace, som
  // skriver flera id på en gång). Tri-state: allt valt → checked, delvis →
  // indeterminate ("mixed").
  const activeFieldGroupIds = activeGroups.map((g) => g.conceptId);
  const allActiveSelected =
    activeFieldGroupIds.length > 0 &&
    activeFieldGroupIds.every((id) => selected.includes(id));
  const someActiveSelected = activeFieldGroupIds.some((id) =>
    selected.includes(id)
  );

  function toggleAllActiveGroups() {
    if (allActiveSelected) {
      onReplace(selected.filter((id) => !activeFieldGroupIds.includes(id)));
    } else {
      onReplace([...new Set([...selected, ...activeFieldGroupIds])]);
    }
  }

  // Stabilt panel-id (aria-controls). useId ger ett hydration-säkert unikt id.
  const reactId = useId();
  const panelId = `${idPrefix}-occ-picker-${reactId}`;
  const groupsHeadingId = `${panelId}-groups`;

  function showGroups(fieldConceptId: string) {
    const reveal = () => revealColumn(groupsColumnRef.current, groupsHeadingRef.current);
    if (fieldConceptId === activeField) {
      reveal()?.focus();
      return;
    }
    focusAfterCommit(reveal);
    setActiveField(fieldConceptId);
  }

  function openPicker() {
    setPickerOpen(true);
    // Flytta fokus in i panelen efter att den committats (WCAG 2.4.3 — fokus
    // följer den nyöppnade ytan). queueMicrotask kör efter React-commit.
    queueMicrotask(() => {
      panelRef.current
        ?.querySelector<HTMLElement>("input")
        ?.focus();
    });
  }

  return (
    <>
      {/* The title of the dialog or the step names the section; Rensa stays while anything is
          chosen. */}
      {selected.length > 0 && (
        <div className="jp-matchdialog__sectionhead jp-matchdialog__sectionhead--clearonly">
          <button
            type="button"
            className="jp-clearlink"
            onClick={() => {
              focusAfterCommit(() => ctaRef.current);
              onClear();
            }}
          >
            {t("matchPrefs.clear")}
          </button>
        </div>
      )}

      {/* exp-per-occ (ADR 0079-amendment PR-4): när year-redigering är aktiverad
          (onExperienceChange satt) renderas varje yrke som en rad med chip +
          "ungefärliga år"-fält. Annars (kort/läs-ytor) den vanliga chip-raden. */}
      {onExperienceChange ? (
        <OccupationChipsWithYears
          items={occupationChips}
          experienceByConceptId={experienceByConceptId ?? {}}
          onRemove={onToggle}
          onExperienceChange={onExperienceChange}
          idPrefix={idPrefix}
          selectedAriaLabel={t("matchPrefs.selectedOccupations")}
          focusAfterLast={() => ctaRef.current}
        />
      ) : (
        <PinnedChips
          items={occupationChips}
          onRemove={onToggle}
          ariaLabel={t("matchPrefs.selectedOccupations")}
          focusAfterLast={() => ctaRef.current}
        />
      )}

      {/* CV-förslagets honest states (pending/noCv/noRole/error/unauthorized).
          "candidates" renderas INTE här (de blev chips ovan via pre-add). I
          dialogen finns en knapp som triggar; i wizarden kör autoSuggest. */}
      <div role="status">
        {/* Gone while a new file is chosen, so that the same sentence about that one is announced. */}
        {localUpload && !uploadOpen && (
          <UploadedFileNotice
            file={localUpload}
            className="mt-3 max-w-[68ch] text-body-sm text-text-primary"
          />
        )}
      </div>
      {/* The notice may ask for the file again, and the button in "noCv" is gone once a CV has been read. */}
      {localUpload?.canStoreOriginal === false && !uploadOpen && (
        <button
          type="button"
          className="jp-occpicker__cta mt-3 self-start"
          onClick={() => setUploadOpen(true)}
        >
          {t("matchPrefs.occupation.uploadCv")}
        </button>
      )}
      <CvSuggestStatus
        result={cvResult}
        pending={isCvSuggesting}
        importCvHref={importCvHref}
        showTrigger={!autoSuggestFromCv}
        onTrigger={() => runCvSuggest()}
        uploadOpen={uploadOpen}
        onOpenUpload={() => setUploadOpen(true)}
        onCancelUpload={() => setUploadOpen(false)}
        onUploaded={handleCvUploaded}
      />

      {/* Manuell tillägg: EN tydlig CTA → inline-disclosure (kollapsad default). */}
      <div className="jp-occpicker">
        <button
          ref={ctaRef}
          type="button"
          className="jp-occpicker__cta"
          aria-expanded={pickerOpen}
          aria-controls={panelId}
          onClick={() => (pickerOpen ? setPickerOpen(false) : openPicker())}
        >
          <Plus size={16} aria-hidden="true" />
          {t("matchPrefs.occupation.addOccupations")}
        </button>

        {pickerOpen && (
          <div
            id={panelId}
            ref={panelRef}
            className="jp-occpicker__panel jp-occsearch"
            role="group"
            aria-label={t("matchPrefs.occupation.addOccupations")}
          >
            {/* #2198: the search and the browse view share one box. The field's status line says
                which of them the box holds and why; no hits, an unavailable search and a missing
                session all leave browsing in place. */}
            <OccupationSearchField
              id={`${idPrefix}-occ-search`}
              value={occupationQuery}
              onChange={setOccupationQuery}
              state={occupationSearch}
            />

            {searchBox.kind !== "browse" ? (
              <OccupationSearchResults
                result={searchBox.kind === "rows" ? searchBox.result : null}
                selected={selected}
                onToggle={onToggle}
              />
            ) : (
              <div className="jp-matchdialog__cascade">
                {/* Vänsterkolumnen NAVIGERAR vilket yrkesområde som är aktivt
                    (avslöjar dess yrkesgrupper) — den väljer inget
                    värde (det gör grupp-checkboxarna). Därför en knapp-grupp
                    (role="group" + <button>), inte role="listbox" (en listbox
                    lovar single-tab-stop + roving tabindex + piltangenter,
                    vilket interaktionen aldrig hade). Native <button> ger
                    Enter/Space + fokus gratis; aktiv rad via aria-pressed.
                    Paritet med ort-kaskaden + jobb-popovern (CTO-verdikt
                    2026-06-22). */}
                <div
                  className="jp-matchdialog__cascade-col"
                  role="group"
                  aria-label={t("matchPrefs.occupation.occupationField")}
                >
                  <div className="jp-matchdialog__cascade-colhead">
                    <span className="jp-popover__title">
                      {t("matchPrefs.occupation.occupationField")}
                    </span>
                  </div>
                  {occupationFields.length === 0 ? (
                    <p className="text-body-sm text-text-primary px-4 py-3">
                      {t("matchPrefs.occupation.fieldsUnavailable")}
                    </p>
                  ) : (
                    occupationFields.map((f) => {
                      const active = f.conceptId === activeField;
                      const hasSel = f.occupationGroups.some((g) =>
                        selected.includes(g.conceptId)
                      );
                      return (
                        <button
                          key={f.conceptId}
                          type="button"
                          className="jp-popover-row"
                          aria-pressed={active}
                          onClick={() => showGroups(f.conceptId)}
                        >
                          <span className="flex items-center gap-2">
                            {hasSel && !active && (
                              <span
                                aria-hidden="true"
                                className="inline-block size-2 rounded-full bg-(--jp-accent-700)"
                              />
                            )}
                            {f.label}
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
                  ref={groupsColumnRef}
                  className="jp-matchdialog__cascade-col"
                  role="group"
                  aria-labelledby={groupsHeadingId}
                >
                  <div className="jp-matchdialog__cascade-colhead">
                    <p
                      id={groupsHeadingId}
                      ref={groupsHeadingRef}
                      tabIndex={-1}
                      className="jp-popover__title jp-occsearch__heading"
                    >
                      {t("matchPrefs.occupation.occupationGroups")}
                    </p>
                  </div>
                  {activeField === null ? (
                    <p className="text-body-sm text-text-primary px-4 py-3">
                      {t("matchPrefs.occupation.chooseField")}
                    </p>
                  ) : (
                    <>
                      {activeGroups.length > 0 && (
                        <CheckItem
                          label={t("matchPrefs.occupation.selectAllGroups")}
                          checked={allActiveSelected}
                          indeterminate={someActiveSelected && !allActiveSelected}
                          isAll
                          onToggle={toggleAllActiveGroups}
                        />
                      )}
                      {activeGroups.map((g) => (
                        <CheckItem
                          key={g.conceptId}
                          label={g.label}
                          checked={selected.includes(g.conceptId)}
                          onToggle={() => onToggle(g.conceptId)}
                        />
                      ))}
                    </>
                  )}
                </div>
              </div>
            )}
          </div>
        )}
      </div>
    </>
  );
}

const EXPERIENCE_YEARS_MIN = 0;
const EXPERIENCE_YEARS_MAX = 70;

/**
 * exp-per-occ (ADR 0079-amendment PR-4): tolkar tal-fältets råa sträng till
 * `number | null`. Tomt fält → `null` (ej angivet, ärligt — aldrig 0, som
 * betyder "noll år"). Klampar till 0..70 (speglar schemat/backend). Icke-numerisk
 * inmatning (en paste kan slinka förbi type=number) → `null` i stället för NaN.
 * Ren funktion (testbar utan rendering).
 */
export function parseYearsInput(raw: string): number | null {
  const trimmed = raw.trim();
  if (trimmed === "") return null;
  const parsed = Number.parseInt(trimmed, 10);
  if (!Number.isFinite(parsed)) return null;
  return Math.min(EXPERIENCE_YEARS_MAX, Math.max(EXPERIENCE_YEARS_MIN, parsed));
}

/**
 * exp-per-occ (ADR 0079-amendment PR-4): de pinnade yrkena som en rad-lista —
 * varje rad bär den borttagbara chippen + ett litet "ungefärliga år"-tal-fält
 * (0..70). Året bor PÅ yrket (lokalitet), inte i en global siffra. Tomt fält =
 * `null` (ej angivet); `0` är ett giltigt skilt värde. INGEN exempel-placeholder
 * (label/hjälptext bär instruktionen, hård Klas-regel) och INGEN magnitud-
 * visualisering (det är ett preferens-input, aldrig en poäng — Goodhart/§5).
 *
 * Varje fält associeras till sitt yrke via en synlig kort-etikett ("År i
 * yrket") + en per-yrke aria-label ("År i yrket X") så skärmläsaren
 * vet vilket yrke fältet gäller (WCAG 1.3.1/4.1.2). En delad hjälptext länkas
 * via aria-describedby. Tom mängd → inget renderas.
 */
function OccupationChipsWithYears({
  items,
  experienceByConceptId,
  onRemove,
  onExperienceChange,
  idPrefix,
  selectedAriaLabel,
  focusAfterLast,
}: {
  readonly items: ReadonlyArray<Option>;
  readonly experienceByConceptId: Readonly<Record<string, number | null>>;
  readonly onRemove: (conceptId: string) => void;
  readonly onExperienceChange: (conceptId: string, years: number | null) => void;
  readonly idPrefix: string;
  readonly selectedAriaLabel: string;
  readonly focusAfterLast: () => HTMLElement | null | undefined;
}) {
  const t = useTranslations("settings");
  const { buttons, beforeRemove } = useChipRemovalFocus();
  const hintId = `${idPrefix}-occ-years-hint`;
  if (items.length === 0) return null;
  const ids = items.map((it) => it.conceptId);
  const yearsLabel = (
    <span className="jp-occexp__years-label" aria-hidden="true">
      {t("matchPrefs.occupation.yearsLabel")}
    </span>
  );
  return (
    <div className="jp-matchdialog__pinned">
      <ul className="jp-occexp" aria-label={selectedAriaLabel}>
        {items.map((it, index) => {
          // `undefined` (ingen nyckel) och `null` renderar båda ett tomt fält;
          // `0` renderar "0" (skilt värde). Distinktionen 0-vs-null bevaras.
          const years = experienceByConceptId[it.conceptId];
          return (
            <li key={it.conceptId} className="jp-occexp__row">
              <span className="jp-occexp__chip">
                <PreferenceChip
                  ref={(el) => {
                    if (el) buttons.current.set(it.conceptId, el);
                    else buttons.current.delete(it.conceptId);
                  }}
                  label={it.label}
                  onRemove={() => {
                    beforeRemove(ids, it.conceptId, focusAfterLast);
                    onRemove(it.conceptId);
                  }}
                />
              </span>
              <span className="jp-occexp__years">
                {/* The "?" sits at the label it explains, once, on the first row (#1918 m7). */}
                <span className="jp-labelhelp">
                  {yearsLabel}
                  {index === 0 ? (
                    <InfoDialog
                      ariaLabel={t("matchPrefs.occupation.yearsWhatIsThis")}
                      title={t("matchPrefs.occupation.yearsLabel")}
                      paragraphs={[t("matchPrefs.occupation.yearsHint")]}
                      triggerClassName="jp-labelhelp__trigger"
                    />
                  ) : (
                    <span className="jp-labelhelp__spacer" aria-hidden="true" />
                  )}
                </span>
                <Input
                  type="number"
                  inputMode="numeric"
                  min={EXPERIENCE_YEARS_MIN}
                  max={EXPERIENCE_YEARS_MAX}
                  step={1}
                  className="jp-occexp__years-input"
                  value={years === null || years === undefined ? "" : String(years)}
                  onChange={(e) =>
                    onExperienceChange(it.conceptId, parseYearsInput(e.target.value))
                  }
                  aria-label={t("matchPrefs.occupation.yearsAria", {
                    label: it.label,
                  })}
                  aria-describedby={hintId}
                />
              </span>
            </li>
          );
        })}
      </ul>
      {/* Polish (Klas 2026-07-03): den synliga hint-texten ersatt av det
          etablerade "?"-mönstret (InfoDialog, jfr /ansokningar + gradfiltret).
          sr-only-stycket behåller describedby-kedjan så årsfältens SR-
          beskrivning är oförändrad (WCAG 1.3.1). */}
      <p id={hintId} className="sr-only">
        {t("matchPrefs.occupation.yearsHint")}
      </p>
    </div>
  );
}

/**
 * CV-förslagets honest states (pending/noCv/noRole/error/unauthorized).
 * "candidates" hanteras INTE här — kandidaterna pre-addas till draften som
 * chips av föräldern. Deterministisk läsning — copy säger ALDRIG "AI".
 *
 * Dialogen visar en trigger-knapp ("Föreslå utifrån mitt CV"); wizarden kör
 * autoSuggest (ingen knapp) → `showTrigger` styr om knappen renderas.
 */
function CvSuggestStatus({
  result,
  pending,
  importCvHref,
  showTrigger,
  onTrigger,
  uploadOpen,
  onOpenUpload,
  onCancelUpload,
  onUploaded,
}: {
  readonly result: CvSuggestResult | null;
  readonly pending: boolean;
  readonly importCvHref: string;
  readonly showTrigger: boolean;
  readonly onTrigger: () => void;
  readonly uploadOpen: boolean;
  readonly onOpenUpload: () => void;
  readonly onCancelUpload: () => void;
  readonly onUploaded: (outcome: UploadOutcome, fileName?: string) => void;
}) {
  const t = useTranslations("settings");
  // Fokus följer den nyöppnade upload-ytan (WCAG 2.4.3) — speglar "Lägg till
  // yrken"-disclosurens fokus-flytt. queueMicrotask kör efter React-commit så
  // filinputen är monterad.
  const uploadGroupRef = useRef<HTMLDivElement | null>(null);
  useEffect(() => {
    if (uploadOpen) {
      queueMicrotask(() =>
        uploadGroupRef.current
          ?.querySelector<HTMLElement>("input, button, [tabindex]")
          ?.focus()
      );
    }
  }, [uploadOpen]);

  return (
    <div className="jp-matchdialog__suggest">
      {showTrigger && !uploadOpen && (
        <Button
          type="button"
          variant="secondary"
          disabled={pending}
          onClick={onTrigger}
        >
          {pending
            ? t("matchPrefs.occupation.suggesting")
            : t("matchPrefs.occupation.suggestFromCv")}
        </Button>
      )}

      {pending && !showTrigger && (
        <p
          role="status"
          aria-live="polite"
          className="text-body-sm text-text-secondary"
        >
          {t("matchPrefs.occupation.suggesting")}
        </p>
      )}

      {/* Inline CV-uppladdning (Spår 4): ersätter sid-navigeringen till
          /cv/importera. CvUploadForm är ett vanligt formulär (ingen nästlad
          Radix-Dialog → ingen orphan-overlay) — samma inline-användning som
          welcome-modalen. Importsidan finns kvar som sekundär utväg. */}
      {uploadOpen ? (
        <div
          ref={uploadGroupRef}
          className="jp-matchdialog__cvupload"
          role="group"
          aria-label={t("matchPrefs.occupation.uploadGroup")}
        >
          <CvUploadForm onUploaded={onUploaded} />
          <div className="jp-matchdialog__cvupload-foot">
            {/* Neutral avbryt (backar bara ut — INGEN destruktiv handling, så
                aldrig .jp-clearlink/röd, WCAG 1.4.1). Ghost-knapp = neutral och
                tydligt en knapp, skild från navigations-länken bredvid. */}
            <Button
              type="button"
              variant="ghost"
              size="sm"
              onClick={onCancelUpload}
            >
              {t("matchPrefs.occupation.cancelUpload")}
            </Button>
            <a
              className="text-body-sm text-text-secondary underline underline-offset-2"
              href={importCvHref}
            >
              {t("matchPrefs.occupation.openImportInstead")}
            </a>
          </div>
        </div>
      ) : (
        result !== null && (
          <CvSuggestMessage result={result} onOpenUpload={onOpenUpload} />
        )
      )}
    </div>
  );
}

/** De fyra honest non-candidate-states. "candidates" → null (blev chips). */
function CvSuggestMessage({
  result,
  onOpenUpload,
}: {
  readonly result: CvSuggestResult;
  readonly onOpenUpload: () => void;
}) {
  const t = useTranslations("settings");
  switch (result.kind) {
    case "candidates":
      // Pre-addade som chips av föräldern — ingen separat checklista.
      return null;
    case "noCv":
      return (
        <div
          role="status"
          className="rounded-md border border-border-default bg-surface-secondary p-3"
        >
          <p className="text-body-sm text-text-primary font-medium">
            {t("matchPrefs.occupation.noCvTitle")}
          </p>
          {/* Spår 4: laddar upp inline i modalen i stället för att navigera bort. */}
          <button
            type="button"
            className="jp-occpicker__cta mt-2.5"
            onClick={onOpenUpload}
          >
            {t("matchPrefs.occupation.uploadCv")}
          </button>
        </div>
      );
    case "noRole":
      return (
        <p role="status" className="text-body-sm text-text-primary">
          {t("matchPrefs.occupation.noRole")}
        </p>
      );
    case "unauthorized":
      return (
        <p role="alert" className="text-body-sm text-danger-600">
          {t("matchPrefs.occupation.unauthorized")}
        </p>
      );
    case "error":
      return (
        <p role="alert" className="text-body-sm text-danger-600">
          {t("matchPrefs.occupation.error")}
        </p>
      );
  }
}
