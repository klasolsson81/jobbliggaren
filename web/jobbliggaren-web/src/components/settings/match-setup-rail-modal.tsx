"use client";

// "use client": epik #526 ("förslag 2a Steglistan") — EN modal med fast storlek
// (1000×648) som ersätter det gamla fem-modal-flödet (välkomst + CV-upload + "CV
// inläst" + wizard-steg). Håller klient-only steg-state (0..7), draft för fem
// dimensioner (yrke/kompetens/ort/anställningsform + per-yrke-erfarenhet) och för
// Notiser-stegets fem val, en render-tids seed-flagga från persisterad SSOT,
// programmatisk fokus-flytt till stegrubriken vid stegbyte (WCAG 2.4.3), inline
// CV-upload på Start-steget, en live träffräknare (useDraftMatchCount) och en
// useTransition runt sparkedjan. URL ändras ALDRIG mid-flöde (ephemer formulär-
// state, ej deep-linkbar). Inget av detta går i en Server Component.
//
// Återanvänder de befintliga sektionerna oförändrade (branch-by-abstraction):
// OccupationSection / SkillSection / RegionMunicipalityCascade / FacetSection
// monteras per-steg (villkorligt) — load-bearing för lazy CV-suggest: CV:t läses
// ur staging-artefakten (parsedResumeId) när sektionen monteras, aldrig eager.
// 2a-looket (vald-chip/yrkecard/förslags-chip) läggs på via scoped additiv CSS i
// globals.css (.jp-wizard--rail ...), aldrig genom att ändra sektionerna.

import {
  useId,
  useRef,
  useState,
  useTransition,
  type MouseEvent,
  type ReactNode,
} from "react";
import Link from "next/link";
import { useFormatter, useLocale, useTranslations } from "next-intl";
import { codedTaxonomyOptions } from "@/lib/i18n/coded-taxonomy";
import { Check, Info } from "lucide-react";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { ToggleRow } from "@/components/ui/toggle-row";
import { Segment, type SegmentOption } from "@/components/ui/segment";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { BrandMarkSvg } from "@/components/brand/brand-mark-svg";
import { keepHostOpenWhileSearchHasText } from "@/components/occupation-search/keep-host-open";
import {
  CvUploadForm,
  type UploadOutcome,
} from "@/components/resumes/cv-upload-form";
import { OccupationSection } from "./occupation-section";
import { SkillSection } from "./skill-section";
import { RegionMunicipalityCascade } from "./region-municipality-cascade";
import { FacetSection } from "./facet-section";
import {
  flattenOccupationGroups,
  groupsForSelected,
  labelsForSelected,
  projectOccupationExperience,
  recordFromOccupationExperience,
  toggle,
  type Option,
  type SkillChip,
} from "./match-preferences-shared";
import { formatNumber } from "@/lib/i18n/format";
import { updateMatchPreferencesAction } from "@/lib/actions/match-preferences";
import {
  updateDigestCadenceAction,
  updateMatchSummaryMailAction,
  updateNotificationConsentAction,
  updateNotificationMailConsentAction,
  updateTopMatchMailAction,
} from "@/lib/actions/me";
import type { ActionResult } from "@/lib/actions/_action-result";
import { assertNever } from "@/lib/dto/_helpers";
import type { DigestCadence } from "@/lib/dto/me";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { MINA_SIDOR_HREF } from "@/lib/nav/mina-sidor-hrefs";
import {
  advanceBaseline,
  noticeVisibility,
  planNoticeWrites,
  runNoticeWrites,
  seedNoticeDraft,
  type NoticeSettings,
  type NoticeWrite,
  type PersistedNotices,
} from "@/lib/onboarding/welcome-notices";
import { useDraftMatchCount } from "@/lib/hooks/use-draft-match-count";
import type {
  TaxonomyOccupationField,
  TaxonomyOption,
  TaxonomyRegion,
} from "@/lib/dto/taxonomy";
import type { SkillGroup } from "@/lib/dto/skills";
import {
  DISTANS_CHIP_ID,
  type OrtChoice,
} from "@/lib/job-ads/ort-selection";

// Steg-index (0..7). 0 Start, 1 Yrken, 2 Kompetenser, 3 Orter, 4 Anställningsform,
// 5 Notiser, 6 Granska, 7 Klart-läget (efter Spara). Railens rader är stegen
// 0..6; 7 är enbart bekräftelse-läget.
const STEP_START = 0;
const STEP_YRKEN = 1;
const STEP_KOMPETENSER = 2;
const STEP_ORTER = 3;
const STEP_FORMER = 4;
const STEP_NOTISER = 5;
const STEP_GRANSKA = 6;
const STEP_DONE = 7;

/** Railens rader i ordning. */
const RAIL_STEPS = [
  STEP_START,
  STEP_YRKEN,
  STEP_KOMPETENSER,
  STEP_ORTER,
  STEP_FORMER,
  STEP_NOTISER,
  STEP_GRANSKA,
] as const;

export type RailStep = (typeof RAIL_STEPS)[number];
type WizardStep = RailStep | typeof STEP_DONE;

const WIZARD_STEPS: ReadonlyArray<WizardStep> = [...RAIL_STEPS, STEP_DONE];

/** The step `delta` places away, or undefined past either end. */
function stepFrom(step: WizardStep, delta: number): WizardStep | undefined {
  return WIZARD_STEPS[WIZARD_STEPS.indexOf(step) + delta];
}

/** The only places the guide links to. Each leaves through the host's `onLeave` (ADR 0204). */
export type WelcomeLeaveHref =
  | typeof MATCH_SETTINGS_HREF
  | typeof MINA_SIDOR_HREF.notiser;

/** The save's outcome. Done is reached only when every write it planned was confirmed. */
type SaveState =
  | { readonly kind: "idle" }
  | { readonly kind: "prefsRefused"; readonly error: string }
  | { readonly kind: "noticesRefused"; readonly error: string }
  | { readonly kind: "done" };

/** Rail-radens visuella tillstånd — härleds ur position, inte innehåll. */
type RailState = "done" | "active" | "upcoming";

interface MatchSetupRailModalProps {
  readonly open: boolean;
  readonly onOpenChange: (open: boolean) => void;
  readonly occupationFields: ReadonlyArray<TaxonomyOccupationField>;
  readonly regions: ReadonlyArray<TaxonomyRegion>;
  readonly employmentTypes: ReadonlyArray<TaxonomyOption>;
  /** Persisterad SSOT — draften seedas från den vid öppning. */
  readonly persistedOccupationGroups: ReadonlyArray<string>;
  readonly persistedRegions: ReadonlyArray<string>;
  readonly persistedMunicipalities: ReadonlyArray<string>;
  /**
   * #551 punkt 4: distans-axeln (pre-fill). Obligatorisk med flit — se
   * match-preferences-dialog för motiveringen (ett utelämnat fält som tyst blir
   * `false` påstår något annat än att ingen frågade).
   */
  readonly persistedRemote: boolean;
  readonly persistedEmploymentTypes: ReadonlyArray<string>;
  readonly persistedSkills: ReadonlyArray<string>;
  /**
   * GRUPPER för redan-sparade kompetens-concept-id (#277): den platta skill-
   * taxonomin skickas aldrig som träd → värden bär in den BE-resolvade gruppmeta-
   * datan så ett sparat twin-par renderas som EN chip. Utelämnade id faller
   * tillbaka på id-strängen.
   */
  readonly persistedSkillGroups?: ReadonlyArray<SkillGroup>;
  /**
   * exp-per-occ (ADR 0079-amendment PR-4): den persisterade per-yrke-erfarenhets-
   * overlayn (gles delmängd av `persistedOccupationGroups`). `years === null` =
   * angivet men ospecificerat.
   */
  readonly persistedOccupationExperience: ReadonlyArray<{
    readonly conceptId: string;
    readonly years: number | null;
  }>;
  /** CV-importflödets route (tom-state-länken i yrkes-sektionen). */
  readonly importCvHref: string;
  /**
   * The saved notice settings, read when the guide opens. Required for the reason `persistedRemote`
   * is: a default of "off" would show a user who has consented a switch that says otherwise.
   */
  readonly persistedNotices: PersistedNotices;
  /**
   * Leaves the guide for one of its links. The host closes the dialog, marks the welcome seen and
   * then navigates, so a link never brings the guide back on the next visit.
   */
  readonly onLeave: (href: WelcomeLeaveHref) => void;
  /** Starta på ett visst steg (default Start). */
  readonly initialStep?: RailStep;
  readonly onOpenAutoFocus?: (event: Event) => void;
  readonly onCloseAutoFocus?: (event: Event) => void;
}

/**
 * Match-setup-rail-modal (epik #526, förslag 2a). EN Radix-Dialog med fast
 * storlek: en steglista (rail) till vänster + huvudyta till höger som byter
 * innehåll per steg utan att skalet ändrar mått. Fri navigering (inget steg är
 * obligatoriskt). Skriver vid "Spara matchning" och aldrig innan dess
 * (propose-and-approve, ADR 0040/0071): `MatchPreferences`, och sedan de val på
 * Notiser som ändrats, ett anrop per val (ADR 0204). Sedan CV-pivot 5c (R4) försöker varje uppladdning
 * auto-promota: en ren, säker parse blir direkt ett kanoniskt CV (railens
 * förslag läser då det promotade Resume:t), en icke-ren stannar som
 * staging-artefakt (förslagen läser parsen). Railen själv skriver aldrig
 * CV-data — promoten är uppladdningsflödets, inte railens.
 */
export function MatchSetupRailModal({
  open,
  onOpenChange,
  occupationFields,
  regions,
  employmentTypes,
  persistedOccupationGroups,
  persistedRegions,
  persistedMunicipalities,
  persistedRemote,
  persistedEmploymentTypes,
  persistedSkills,
  persistedSkillGroups = [],
  persistedOccupationExperience,
  importCvHref,
  persistedNotices,
  onLeave,
  initialStep = STEP_START,
  onOpenAutoFocus,
  onCloseAutoFocus,
}: MatchSetupRailModalProps) {
  const t = useTranslations("matchsetup");
  // The settings page's own strings, word for word: row 7 is bound text (ADR 0144 D4), and every
  // control keeps one name on both surfaces.
  const tSettings = useTranslations("settings");
  const tEnum = useTranslations("jobads.enums");
  const collator = new Intl.Collator(useLocale());
  // The counter is an ordinary presented number, not an operator value, so it
  // follows the active locale through next-intl rather than a hardcoded `sv-SE`
  // instance. (`formatDateTime`'s locale-stability is the opposite case: a
  // column-aligned operator convention for admin tables.)
  const format = useFormatter();

  // Platta taxonomi-listor för chip-labels + granska-läget.
  const occupationOptions = flattenOccupationGroups(occupationFields);
  const regionOptions: ReadonlyArray<Option> = regions.map((r) => ({
    conceptId: r.conceptId,
    label: r.label,
  }));
  const municipalityOptions: ReadonlyArray<Option> = regions.flatMap((r) =>
    r.municipalities.map((m) => ({ conceptId: m.conceptId, label: m.label }))
  );
  // Allmänsubstantiv, alltså locale-copy (#1537).
  const employmentOptions: ReadonlyArray<Option> = codedTaxonomyOptions(
    tEnum,
    collator,
    employmentTypes,
  );

  const [step, setStep] = useState<WizardStep>(initialStep);

  // Draft-state per dimension, seedat från SSOT vid öppning (render-tids-flagga).
  const [seededFor, setSeededFor] = useState(false);
  const [draftOccupations, setDraftOccupations] =
    useState<ReadonlyArray<string>>(persistedOccupationGroups);
  const [draftRegions, setDraftRegions] =
    useState<ReadonlyArray<string>>(persistedRegions);
  const [draftMunicipalities, setDraftMunicipalities] =
    useState<ReadonlyArray<string>>(persistedMunicipalities);
  const [draftRemote, setDraftRemote] = useState<boolean>(persistedRemote);
  const [draftEmployment, setDraftEmployment] =
    useState<ReadonlyArray<string>>(persistedEmploymentTypes);
  const [draftSkills, setDraftSkills] =
    useState<ReadonlyArray<string>>(persistedSkills);
  const [draftOccupationExperience, setDraftOccupationExperience] = useState<
    Readonly<Record<string, number | null>>
  >(() => recordFromOccupationExperience(persistedOccupationExperience));

  // #253/#277: SkillSection speglar HELA sin grupp-store (seed ∪ sök ∪ CV) hit,
  // så granska-läget kan slå upp manuellt tillagda kompetenser som grupper.
  const [discoveredSkillGroups, setDiscoveredSkillGroups] = useState<
    ReadonlyArray<SkillGroup>
  >([]);
  const allSkillGroups: ReadonlyArray<SkillGroup> = [
    ...persistedSkillGroups,
    ...discoveredSkillGroups,
  ];

  // Start-steget: FÖRSLAGSKÄLLAN — id för den uppladdade parsen.
  const [uploadedParsedId, setUploadedParsedId] = useState<string | null>(null);
  // UI-NÄRVARON — sant så snart en uppladdning lyckats i denna session (Promoted
  // ELLER LeftPending). Skild från förslagskällan ovan: utan denna split skulle
  // ett auto-promotat CV visa uppladdningsformen igen (dubblett-CV-risk,
  // code-reviewer 5c minor 1).
  const [hasUploadedCv, setHasUploadedCv] = useState(false);
  // Filnamnet för bekräftelse-plattan (bärs av onUploaded sedan epik
  // #526-utökningen; null → plattan faller tillbaka på texten utan filnamn).
  const [uploadedFileName, setUploadedFileName] = useState<string | null>(null);
  // #1060: plattan säger nu vad som FAKTISKT hände, inte vad som brukade hända.
  // Innan gate-retireringen stannade nästan varje uppladdning i staging, så
  // "CV inläst" var sant för alla; nu sparas den vanliga uppladdningen direkt
  // och "inläst" underdriver den. Utfallet läses av — det bärs redan av
  // onUploaded — i stället för att härledas ur uploadedParsedId === null:
  // "saknar parse-id" är en proxy för "sparat", och en proxy som råkar stämma
  // idag är precis vad §5:s mis-report-förbud siktar på. Blockerade
  // uppladdningar behåller "inläst", som fortfarande är sant om dem; VARFÖR de
  // blockerades ägs av PR C (D6), inte av den här raden.
  const [cvWasSaved, setCvWasSaved] = useState(false);

  // Kompetens-steget: en remount-nyckel som "Återställ förslagen" bumpar för att
  // montera om SkillSection → dess en-gångs auto-suggest kör igen (pre-addar CV-
  // kompetenserna på nytt). Bara meningsfull när ett CV är uppladdat.
  const [skillRemountKey, setSkillRemountKey] = useState(0);

  // Notiser: the draft the step edits, and the baseline a save diffs it against. The baseline is the
  // snapshot read when the guide opened, and only this session's confirmed writes move it — never a
  // later read, which could turn a withdrawal made in another tab back into a consent (ADR 0146).
  const [draftNotices, setDraftNotices] = useState<NoticeSettings>(() =>
    seedNoticeDraft(persistedNotices),
  );
  const [noticeBaseline, setNoticeBaseline] = useState<NoticeSettings>(
    persistedNotices.settings,
  );
  // The last preferences payload this opening confirmed, so a retry after a refused notice write
  // does not spend a rate-limit token resending what is already saved.
  const [confirmedPreferences, setConfirmedPreferences] = useState<string | null>(null);

  const [saveState, setSaveState] = useState<SaveState>({ kind: "idle" });
  const [isSaving, startSaving] = useTransition();
  const saved = saveState.kind === "done";

  // Fokus-flytt till stegrubriken vid stegbyte (WCAG 2.4.3).
  const titleRef = useRef<HTMLHeadingElement | null>(null);

  // Seed/återställ vid öppning; nollställ vid stängning (render-tids-flagga,
  // set-state-in-effect-fri — samma mönster som match-setup-wizard).
  if (open && !seededFor) {
    setSeededFor(true);
    setStep(initialStep);
    setDraftOccupations(persistedOccupationGroups);
    setDraftRegions(persistedRegions);
    setDraftMunicipalities(persistedMunicipalities);
    setDraftRemote(persistedRemote);
    setDraftEmployment(persistedEmploymentTypes);
    setDraftSkills(persistedSkills);
    setDraftOccupationExperience(
      recordFromOccupationExperience(persistedOccupationExperience)
    );
    setDiscoveredSkillGroups([]);
    setUploadedParsedId(null);
    setHasUploadedCv(false);
    setUploadedFileName(null);
    setSkillRemountKey(0);
    setDraftNotices(seedNoticeDraft(persistedNotices));
    setNoticeBaseline(persistedNotices.settings);
    setConfirmedPreferences(null);
    setSaveState({ kind: "idle" });
  }
  if (!open && seededFor) {
    setSeededFor(false);
  }

  // Live träffräknare: räknar aktiva annonser som matchar de fyra sökbara
  // dimensionerna (kompetenser gallrar aldrig counten — kvalitet, ej filter).
  // `count === null` medan förfrågan pågår / vid degradering → neutral platshållare.
  const { count } = useDraftMatchCount(
    {
      occupationGroups: draftOccupations,
      regions: draftRegions,
      municipalities: draftMunicipalities,
      employmentTypes: draftEmployment,
      // #551 punkt 4: distans MÅSTE med i preview-draften. GetMatchCountPreview
      // bär redan Remote och GetMyMatchCount läser den persisterade
      // PreferredRemote, så "samma siffra"-harmonin (ADR 0089/0079 H2) håller
      // bara om förhandsräkningen filtrerar på samma axel som den sparade.
      remote: draftRemote,
    },
    // Only while the modal is open — no background polling against the
    // rate-limited endpoint otherwise. (Its single mount point is /oversikt via
    // MatchSetupLauncher, mounted closed until launched/auto-opened; the /cv
    // mount this comment used to cite was removed in #815.)
    open,
  );

  // Härledda chips + räknare (rena projektioner).
  const occupationChips = labelsForSelected(draftOccupations, occupationOptions);
  const skillChips: ReadonlyArray<SkillChip> = groupsForSelected(
    draftSkills,
    allSkillGroups
  );
  // #551 punkt 4 — distans FÖRST, samma ordning som kaskadens pinnade chips
  // (bredaste ort-valet först). Utan denna post läser rail-metan, steg 3:s
  // tom-notis OCH Granska-steget ett rent Distans-val som "inga orter valda /
  // hela landet" — medan skrivningen skickar preferredRemote: true.
  const ortChips: ReadonlyArray<Option> = [
    ...(draftRemote
      ? [{ conceptId: DISTANS_CHIP_ID, label: t("orter.distans") }]
      : []),
    ...labelsForSelected(draftRegions, regionOptions),
    ...labelsForSelected(draftMunicipalities, municipalityOptions),
  ];
  const employmentChips = labelsForSelected(draftEmployment, employmentOptions);

  const yrkenCount = draftOccupations.length;
  const kompCount = skillChips.length;
  const orterCount = ortChips.length;
  const formerCount = draftEmployment.length;

  // The step renders, Granska mirrors and the save writes from the same predicate.
  const noticesShown = noticeVisibility(draftNotices);
  const matchMailOn =
    draftNotices.matchConsent &&
    draftNotices.mail &&
    (draftNotices.topMatchMail || draftNotices.summaryMail);
  const cadenceOptions: ReadonlyArray<SegmentOption<DigestCadence>> = [
    { value: "Daily", label: tSettings("backgroundMatch.cadenceDaily") },
    { value: "Weekly", label: tSettings("backgroundMatch.cadenceWeekly") },
  ];
  const cadenceLabelId = useId();
  const cadenceHintId = useId();

  function setNotice<K extends keyof NoticeSettings>(control: K, value: NoticeSettings[K]) {
    setDraftNotices((prev) => ({ ...prev, [control]: value }));
  }

  /** One Granska chip per shown control, in the step's order: its name and its state. */
  function noticeChip(label: string, on: boolean) {
    return t("granska.noticeChip", {
      label,
      value: on ? t("granska.on") : t("granska.off"),
    });
  }
  const consentLabel = tSettings("backgroundMatch.toggleLabel");
  const noticeChips: ReadonlyArray<Option> = [
    { conceptId: "matchConsent", label: noticeChip(consentLabel, draftNotices.matchConsent) },
    ...(noticesShown.mail
      ? [{ conceptId: "mail", label: noticeChip(tSettings("notificationMailConsent.toggleLabel"), draftNotices.mail) }]
      : []),
    ...(noticesShown.topMatchMail
      ? [
          {
            conceptId: "topMatchMail",
            label: noticeChip(
              tSettings("backgroundMatch.topMatchLabel"),
              draftNotices.topMatchMail,
            ),
          },
        ]
      : []),
    ...(noticesShown.summaryMail
      ? [
          {
            conceptId: "summaryMail",
            label: noticeChip(
              tSettings("backgroundMatch.summaryLabel"),
              draftNotices.summaryMail,
            ),
          },
        ]
      : []),
    ...(noticesShown.cadence
      ? [
          {
            conceptId: "cadence",
            label: t("granska.noticeChip", {
              label: tSettings("backgroundMatch.cadenceLabel"),
              value:
                cadenceOptions.find((option) => option.value === draftNotices.cadence)?.label ??
                "",
            }),
          },
        ]
      : []),
  ];

  /** Sends a link click through `onLeave`. Modifier and middle clicks keep the browser's own behaviour. */
  function leaveVia(href: WelcomeLeaveHref) {
    return (event: MouseEvent<HTMLAnchorElement>) => {
      if (
        event.defaultPrevented ||
        event.button !== 0 ||
        event.metaKey ||
        event.ctrlKey ||
        event.shiftKey ||
        event.altKey
      ) {
        return;
      }
      event.preventDefault();
      onLeave(href);
    };
  }

  function focusTitle() {
    // Flytta fokus till stegrubriken EFTER commit (WCAG 2.4.3). queueMicrotask
    // kör efter React-commit; DOM-fallback om wrappern inte vidarebefordrar ref.
    queueMicrotask(() => {
      const node =
        titleRef.current ??
        document.querySelector<HTMLElement>('[data-slot="dialog-title"]');
      node?.focus();
    });
  }

  function goToStep(next: WizardStep) {
    setStep(next);
    focusTitle();
  }

  // The one way the user moves between steps. While the save chain runs nothing moves, so the receipt
  // describes the draft the chain planned from; the chain's own step to Done calls goToStep directly.
  function navigate(next: WizardStep | undefined) {
    if (isSaving || next === undefined) return;
    goToStep(next);
  }

  // Ort-kaskaden emitterar HELA ort-paret (region + kommun) i ett anrop.
  function onOrtChange(next: OrtChoice) {
    setDraftRegions(next.region);
    setDraftMunicipalities(next.municipality);
    setDraftRemote(next.remote ?? draftRemote);
  }

  // exp-per-occ: användaren ändrade ett yrkes år (null = tomt fält).
  function onOccupationExperienceChange(conceptId: string, years: number | null) {
    setDraftOccupationExperience((prev) => ({ ...prev, [conceptId]: years }));
  }

  // exp-per-occ: CV-förslaget seedar härledda år — mergas in MEN skriver ALDRIG
  // över ett befintligt (persisterat/användar-angivet) värde.
  function seedOccupationExperience(
    seed: Readonly<Record<string, number | null>>
  ) {
    setDraftOccupationExperience((prev) => {
      const nextRecord = { ...prev };
      for (const [conceptId, years] of Object.entries(seed)) {
        if (!(conceptId in nextRecord)) nextRecord[conceptId] = years;
      }
      return nextRecord;
    });
  }

  function restoreSkillSuggestions() {
    setSkillRemountKey((k) => k + 1);
  }

  function handleCvUploaded(outcome: UploadOutcome, fileName?: string) {
    // Förslagskällan är parsen i BÅDA utfallen. Importen härleder yrken och kompetenser en
    // gång och sparar dem på parse-raden; promoten soft-deletar bara den raden, den räknar
    // inte om något. Att nolla id:t här skickade därför den auto-promotade vägen — alltså
    // varje vanlig uppladdning — till latestRole-reservvägen för yrken och till ingen väg
    // alls för kompetenser. Läsningarna släpper nu igenom en promotad parse till dess ägare.
    // UI-närvaron (plattan, intro-copy, restore-knappen) bärs av hasUploadedCv och
    // cvWasSaved, inte av det här id:t — den uppdelningen är kvar och är vad 5c skyddade.
    setUploadedParsedId(outcome.parsedResumeId);
    setHasUploadedCv(true);
    setUploadedFileName(fileName ?? null);
    setCvWasSaved(outcome.kind === "promoted");
  }

  function onSave() {
    if (isSaving) return;
    const occupationExperience = projectOccupationExperience(
      draftOccupationExperience,
      draftOccupations
    );
    // The four parts the rail edits, in one write. It carries no `experience`, so a stated
    // "Antal års erfarenhet" is left as stored (ADR 0147 D5, defect (a)).
    const preferences = {
      occupations: {
        preferredOccupationGroups: [...draftOccupations],
        preferredOccupationExperience: [...occupationExperience],
      },
      skills: { preferredSkills: [...draftSkills] },
      locations: {
        preferredRegions: [...draftRegions],
        preferredMunicipalities: [...draftMunicipalities],
        preferredRemote: draftRemote,
      },
      employmentTypes: { preferredEmploymentTypes: [...draftEmployment] },
    };
    const preferencesKey = JSON.stringify(preferences);
    const plan = planNoticeWrites(draftNotices, noticeBaseline);
    setSaveState({ kind: "idle" });
    startSaving(async () => {
      if (preferencesKey !== confirmedPreferences) {
        const result = await updateMatchPreferencesAction(preferences);
        if (!result.success) {
          // No notice write runs after a refused preferences write.
          setSaveState({ kind: "prefsRefused", error: result.error });
          return;
        }
        setConfirmedPreferences(preferencesKey);
      }
      const run = await runNoticeWrites(plan, sendNoticeWrite);
      setNoticeBaseline((prev) => advanceBaseline(prev, run.confirmed));
      if (run.refused !== null) {
        setSaveState({ kind: "noticesRefused", error: run.refused.error });
        return;
      }
      setSaveState({ kind: "done" });
      goToStep(STEP_DONE);
    });
  }

  function onPrimary() {
    if (isSaving) return;
    if (step === STEP_DONE) {
      onOpenChange(false);
      return;
    }
    if (step === STEP_GRANSKA) {
      onSave();
      return;
    }
    navigate(stepFrom(step, 1));
  }

  function onBack() {
    if (step > STEP_START && step <= STEP_GRANSKA) navigate(stepFrom(step, -1));
  }

  // "Hoppa över det här steget" (Yrken till Notiser) går framåt utan att röra draften.
  // På Start stänger "Gör det senare" utan att spara (skip är aldrig destruktivt).
  function onSkip() {
    if (isSaving) return;
    if (step === STEP_START) {
      onOpenChange(false);
      return;
    }
    if (step < STEP_GRANSKA) navigate(stepFrom(step, 1));
  }

  // Railens rad-label (rail.step.*) — delas av rad-listan + mobil-stegräknaren.
  function railLabel(index: RailStep): string {
    switch (index) {
      case STEP_START:
        return t("rail.step.start");
      case STEP_YRKEN:
        return t("rail.step.yrken");
      case STEP_KOMPETENSER:
        return t("rail.step.kompetenser");
      case STEP_ORTER:
        return t("rail.step.orter");
      case STEP_FORMER:
        return t("rail.step.former");
      case STEP_NOTISER:
        return t("rail.step.notiser");
      case STEP_GRANSKA:
        return t("rail.step.granska");
      default:
        return assertNever(index);
    }
  }

  // Huvudytans rubrik (H2). Start + Granska bär egna rubriker; övriga = rad-label.
  function currentTitle(current: RailStep): string {
    switch (current) {
      case STEP_START:
        return t("start.title");
      case STEP_GRANSKA:
        return t("granska.title");
      case STEP_YRKEN:
      case STEP_KOMPETENSER:
      case STEP_ORTER:
      case STEP_FORMER:
      case STEP_NOTISER:
        return railLabel(current);
      default:
        return assertNever(current);
    }
  }

  function currentIntro(current: RailStep): string | null {
    // Yrken/Kompetenser: utan uppladdat CV finns inga CV-förslag → copy som inte
    // lovar dem (design-review Major).
    const hasCv = hasUploadedCv;
    switch (current) {
      case STEP_START:
        return t("start.intro");
      case STEP_YRKEN:
        return hasCv ? t("yrken.intro") : t("yrken.introNoCv");
      case STEP_KOMPETENSER:
        return hasCv ? t("komp.intro") : t("komp.introNoCv");
      case STEP_ORTER:
        return t("orter.intro");
      case STEP_FORMER:
        return t("former.intro");
      // Notiser has no intro: its heading, its labels and row 7 already say what happens.
      case STEP_NOTISER:
      case STEP_GRANSKA:
        return null;
      default:
        return assertNever(current);
    }
  }

  function stateFor(index: RailStep): RailState {
    if (index === step) return "active";
    if (index < step) return "done";
    return "upcoming";
  }

  // Railens meta-text: innehålls-baserad. Ett tomt steg som passerats visar sin
  // konsekvens ("Hela landet"), ett ännu-ej-nått tomt steg visar "Ej ifyllt"
  // (WCAG 1.4.1 — klar-status bärs av text, inte bara färg/ikon).
  function metaFor(index: RailStep): string {
    const passed = index < step;
    switch (index) {
      case STEP_START:
        return hasUploadedCv
          ? t("rail.meta.cvInlast")
          : t("rail.meta.frivilligtCv");
      case STEP_YRKEN:
        return yrkenCount > 0
          ? t("rail.meta.valda", { count: yrkenCount })
          : passed
            ? t("rail.meta.allaYrken")
            : t("rail.meta.ejIfyllt");
      case STEP_KOMPETENSER:
        return kompCount > 0
          ? t("rail.meta.valda", { count: kompCount })
          : passed
            ? t("rail.meta.ingaValda")
            : t("rail.meta.ejIfyllt");
      case STEP_ORTER:
        return orterCount > 0
          ? t("rail.meta.valda", { count: orterCount })
          : passed
            ? t("rail.meta.helaLandet")
            : t("rail.meta.ejIfyllt");
      case STEP_FORMER:
        return formerCount > 0
          ? t("rail.meta.valda", { count: formerCount })
          : passed
            ? t("rail.meta.allaFormer")
            : t("rail.meta.ejIfyllt");
      case STEP_NOTISER:
        return draftNotices.matchConsent
          ? matchMailOn
            ? t("rail.meta.paMedEpost")
            : t("rail.meta.paUtanEpost")
          : passed
            ? t("rail.meta.av")
            : t("rail.meta.ejIfyllt");
      case STEP_GRANSKA:
        return saved ? t("rail.meta.sparad") : t("rail.meta.aterstar");
      default:
        return assertNever(index);
    }
  }

  // The dialog stays open while the save chain runs: a chain finished in the background would hide a
  // refused consent or withdrawal from the user (ADR 0204).
  function handleOpenChange(next: boolean) {
    if (!next && isSaving) return;
    onOpenChange(next);
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      <DialogContent
        className="jp-stdmodal jp-wizard--rail"
        onOpenAutoFocus={(event) => {
          onOpenAutoFocus?.(event);
          event.preventDefault();
          titleRef.current?.focus();
        }}
        onCloseAutoFocus={onCloseAutoFocus}
        onEscapeKeyDown={(event) => {
          if (isSaving) {
            event.preventDefault();
            return;
          }
          keepHostOpenWhileSearchHasText(event);
        }}
        onInteractOutside={(event) => {
          if (isSaving) event.preventDefault();
        }}
      >
        {/* Mobil topp-rad (dold på desktop): sigill + titel. Kryss = radix Close. */}
        <div className="jp-wizard__mobilebar">
          <BrandMarkSvg
            width={26}
            height={26}
            primaryFill="var(--jp-mark-primary)"
            accentFill="var(--jp-mark-accent)"
            paperFill="var(--jp-mark-paper)"
            ariaHidden
          />
          <span className="jp-wizard__mobilebar-title">{t("aria.dialog")}</span>
        </div>

        {/* Railen (272px): brand-rad + sju steg-knappar + räknarkort. */}
        <nav className="jp-wizard__rail" aria-label={t("aria.railNav")}>
          <div className="jp-wizard__railbrand">
            <BrandMarkSvg
              className="jp-wizard__railbrand-mark"
              width={30}
              height={30}
              primaryFill="var(--jp-mark-primary)"
              accentFill="var(--jp-mark-accent)"
              paperFill="var(--jp-mark-paper)"
              ariaHidden
            />
            <span className="jp-wizard__railbrand-text">
              <span className="jp-wizard__railbrand-title">{t("rail.title")}</span>
              <span className="jp-wizard__railbrand-sub">{t("rail.subtitle")}</span>
            </span>
          </div>

          <ul className="jp-wizard__raillist">
            {RAIL_STEPS.map((index) => {
              const state = stateFor(index);
              return (
                <li key={index}>
                  <button
                    type="button"
                    className="jp-wizard__railitem"
                    data-state={state}
                    aria-current={state === "active" ? "step" : undefined}
                    aria-disabled={isSaving || undefined}
                    onClick={() => navigate(index)}
                  >
                    <span
                      className="jp-wizard__railind"
                      data-state={state}
                      aria-hidden="true"
                    >
                      {state === "done" ? (
                        <Check size={13} strokeWidth={3.4} />
                      ) : (
                        <span className="jp-wizard__railnum">{index + 1}</span>
                      )}
                    </span>
                    <span className="jp-wizard__railitem-text">
                      <span className="jp-wizard__railitem-label">
                        {railLabel(index)}
                      </span>
                      <span className="jp-wizard__railmeta">{metaFor(index)}</span>
                    </span>
                  </button>
                </li>
              );
            })}
          </ul>

          <div className="jp-wizard__countcard">
            <div className="jp-wizard__countcard-head">
              <span className="jp-wizard__countcard-dot" aria-hidden="true" />
              <span className="jp-wizard__countcard-label">{t("counter.label")}</span>
            </div>
            <p
              className="jp-wizard__countcard-num"
              role="status"
              aria-live="polite"
            >
              {count === null ? (
                <span aria-hidden="true">{"–"}</span>
              ) : (
                formatNumber(format, count)
              )}
            </p>
            <p className="jp-wizard__countcard-unit">{t("counter.unit")}</p>
          </div>
        </nav>

        {/* Huvudytan: head (stegräknare + H2 + intro) · body (scroll) · footer. */}
        <div className="jp-wizard__main">
          {step === STEP_DONE ? (
            <>
              <div className="jp-wizard__mainhead">
                <span className="jp-wizard__stepcounter">{t("stepcounterDone")}</span>
              </div>
              <div className="jp-wizard__body jp-wizard__body--center">
                <div className="jp-wizard__done">
                  <span className="jp-wizard__done-badge" aria-hidden="true">
                    <Check size={28} strokeWidth={2.5} />
                  </span>
                  <DialogTitle
                    ref={titleRef}
                    tabIndex={-1}
                    className="jp-wizard__done-title"
                  >
                    {t("done.title")}
                  </DialogTitle>
                  <DialogDescription className="jp-wizard__done-body">
                    {t.rich("done.body", {
                      matchning: (chunks) => (
                        <Link
                          href={MATCH_SETTINGS_HREF}
                          className={TEXT_LINK}
                          onClick={leaveVia(MATCH_SETTINGS_HREF)}
                        >
                          {chunks}
                        </Link>
                      ),
                      notiser: (chunks) => (
                        <Link
                          href={MINA_SIDOR_HREF.notiser}
                          className={TEXT_LINK}
                          onClick={leaveVia(MINA_SIDOR_HREF.notiser)}
                        >
                          {chunks}
                        </Link>
                      ),
                    })}
                  </DialogDescription>
                </div>
              </div>
              <div className="jp-wizard__foot">
                <span className="jp-wizard__foot-spacer" />
                <Button type="button" onClick={() => onOpenChange(false)}>
                  {t("nav.stang")}
                </Button>
              </div>
            </>
          ) : (
            <>
              <div className="jp-wizard__mainhead">
                <span className="jp-wizard__stepcounter">
                  {t("stepcounter", { step: step + 1, total: RAIL_STEPS.length })}
                  <span className="jp-wizard__stepcounter-name">
                    {" · "}
                    {railLabel(step)}
                  </span>
                </span>
                <div className="jp-wizard__mobileprog" aria-hidden="true">
                  {RAIL_STEPS.map((index) => (
                    <span
                      key={index}
                      className={
                        index <= step
                          ? "jp-wizard__mobileseg jp-wizard__mobileseg--on"
                          : "jp-wizard__mobileseg"
                      }
                    />
                  ))}
                </div>
                <DialogTitle
                  ref={titleRef}
                  tabIndex={-1}
                  className="jp-wizard__h2"
                >
                  {currentTitle(step)}
                </DialogTitle>
                {currentIntro(step) !== null ? (
                  <DialogDescription className="jp-wizard__intro">
                    {currentIntro(step)}
                  </DialogDescription>
                ) : (
                  <div aria-hidden="true" className="jp-wizard__intro min-h-[1lh]" />
                )}
              </div>

              <div className="jp-wizard__body">
                <section role="group" aria-label={currentTitle(step)}>
                  {step === STEP_START && (
                    <div className="jp-wizard__start">
                      <div className="jp-wizard__pitch">
                        <BrandMarkSvg
                          className="jp-wizard__pitch-mark"
                          width={60}
                          height={60}
                          primaryFill="var(--jp-mark-primary)"
                          accentFill="var(--jp-mark-accent)"
                          paperFill="var(--jp-mark-paper)"
                          ariaHidden
                        />
                        <div>
                          <h3 className="jp-wizard__pitch-title">
                            {t("start.pitchTitle")}
                          </h3>
                        </div>
                      </div>

                      {!hasUploadedCv ? (
                        <div className="jp-wizard__upload">
                          <div>
                            <h4 className="jp-wizard__upload-title">
                              {t("start.uploadTitle")}
                            </h4>
                            <p className="jp-wizard__upload-body">
                              {t("start.uploadBody")}
                            </p>
                          </div>
                          {/* Polish (Klas 2026-07-03): auto-upload vid filval
                              (inget extra klick) + formulärets egen hjälptext
                              dold (upload-rubriken/brödtexten ovan bär redan
                              instruktionen — ingen dubbeltext). */}
                          <CvUploadForm
                            onUploaded={handleCvUploaded}
                            autoUpload
                            showHelp={false}
                          />
                          <p className="jp-wizard__nocv">
                            {t.rich("start.noCv", {
                              b: (chunks) => (
                                <button
                                  type="button"
                                  className="jp-wizard__startlink"
                                  onClick={() => navigate(STEP_YRKEN)}
                                >
                                  {chunks}
                                </button>
                              ),
                            })}
                          </p>
                        </div>
                      ) : (
                        <div className="jp-wizard__cvdone">
                          <span
                            className="jp-wizard__cvdone-badge"
                            aria-hidden="true"
                          >
                            <Check size={13} strokeWidth={3} />
                          </span>
                          <div>
                            <p className="jp-wizard__cvdone-title">
                              {uploadedFileName
                                ? t(
                                    cvWasSaved
                                      ? "start.cvSavedTitle"
                                      : "start.cvDoneTitle",
                                    { filename: uploadedFileName }
                                  )
                                : t(
                                    cvWasSaved
                                      ? "rail.meta.cvSparat"
                                      : "rail.meta.cvInlast"
                                  )}
                            </p>
                            <p className="jp-wizard__cvdone-body">
                              {t("start.cvDoneBody")}
                            </p>
                          </div>
                        </div>
                      )}
                    </div>
                  )}

                  {step === STEP_YRKEN && (
                    <>
                      {yrkenCount > 0 ? (
                        <div className="jp-wizard__groupcaption-row">
                          <span className="jp-wizard__groupcaption">
                            {t("yrken.selected", { count: yrkenCount })}
                          </span>
                        </div>
                      ) : (
                        <InfoNote>
                          {t.rich("yrken.empty", { b: (c) => <b>{c}</b> })}
                        </InfoNote>
                      )}
                      <OccupationSection
                        occupationFields={occupationFields}
                        selected={draftOccupations}
                        onToggle={(id) =>
                          setDraftOccupations((prev) => toggle(prev, id))
                        }
                        onReplace={(next) => setDraftOccupations(next)}
                        onClear={() => setDraftOccupations([])}
                        importCvHref={importCvHref}
                        idPrefix="match-rail-occ"
                        experienceByConceptId={draftOccupationExperience}
                        onExperienceChange={onOccupationExperienceChange}
                        onSeedExperience={seedOccupationExperience}
                        // Alltid på (paritet gamla wizarden): med en inline-uppladdad
                        // parsedResumeId föreslås ur staging-artefakten, annars ur
                        // ett ev. befordrat CV (latestRole) — /cv-vägen förlorar
                        // aldrig sitt CV-förslag.
                        autoSuggestFromCv
                        parsedResumeId={uploadedParsedId ?? undefined}
                      />
                    </>
                  )}

                  {step === STEP_KOMPETENSER && (
                    <>
                      {kompCount > 0 ? (
                        <div className="jp-wizard__groupcaption-row">
                          <span className="jp-wizard__groupcaption">
                            {t("komp.selected", { count: kompCount })}
                          </span>
                          <button
                            type="button"
                            className="jp-clearlink"
                            onClick={() => setDraftSkills([])}
                          >
                            {t("komp.clear")}
                          </button>
                        </div>
                      ) : (
                        <div className="jp-wizard__emptywrap">
                          <InfoNote>
                            {t.rich("komp.empty", { b: (c) => <b>{c}</b> })}
                          </InfoNote>
                          {hasUploadedCv && (
                            <Button
                              type="button"
                              variant="secondary"
                              size="sm"
                              onClick={restoreSkillSuggestions}
                            >
                              {t("komp.restore")}
                            </Button>
                          )}
                        </div>
                      )}
                      <SkillSection
                        key={`match-rail-skill-${skillRemountKey}`}
                        selected={draftSkills}
                        onReplace={(next) => setDraftSkills(next)}
                        onClear={() => setDraftSkills([])}
                        idPrefix="match-rail-skill"
                        initialGroups={allSkillGroups}
                        onGroupsChange={setDiscoveredSkillGroups}
                        autoSuggestFromCv
                        parsedResumeId={uploadedParsedId ?? undefined}
                      />
                    </>
                  )}

                  {step === STEP_ORTER && (
                    <>
                      {orterCount > 0 ? (
                        <div className="jp-wizard__groupcaption-row">
                          <span className="jp-wizard__groupcaption">
                            {t("orter.selected", { count: orterCount })}
                          </span>
                        </div>
                      ) : (
                        <InfoNote>
                          {t.rich("orter.empty", { b: (c) => <b>{c}</b> })}
                        </InfoNote>
                      )}
                      <RegionMunicipalityCascade
                        regions={regions}
                        selectedRegions={draftRegions}
                        selectedMunicipalities={draftMunicipalities}
                        remote={draftRemote}
                        onChange={onOrtChange}
                        idPrefix="match-rail-ort"
                      />
                    </>
                  )}

                  {step === STEP_FORMER && (
                    <div className="jp-wizard__formercheck">
                      <FacetSection
                        options={employmentOptions}
                        selected={draftEmployment}
                        onToggle={(id) =>
                          setDraftEmployment((prev) => toggle(prev, id))
                        }
                        onClear={() => setDraftEmployment([])}
                        pinnedAriaLabel={t("rail.step.former")}
                      />
                      <InfoNote>
                        {t.rich("former.note", { b: (c) => <b>{c}</b> })}
                      </InfoNote>
                    </div>
                  )}

                  {/* Notiser (ADR 0204): the consent first and always, with its bound text; the
                      mail group only while it is on. Nothing here writes: the save does, and only
                      what this step shows. Hidden rows are unmounted, never hidden in place. */}
                  {step === STEP_NOTISER && (
                    <>
                      <div className="jp-settings-group jp-settings-control">
                        <ToggleRow
                          label={consentLabel}
                          description={tSettings("backgroundMatch.toggleDescription")}
                          checked={draftNotices.matchConsent}
                          onChange={(next) => setNotice("matchConsent", next)}
                        />
                      </div>
                      {noticesShown.mail && (
                        <div className="jp-settings-group">
                          <div className="jp-settings-control jp-settings-control--master">
                            <ToggleRow
                              label={tSettings("notificationMailConsent.toggleLabel")}
                              checked={draftNotices.mail}
                              onChange={(next) => setNotice("mail", next)}
                            />
                          </div>
                          {noticesShown.topMatchMail && (
                            <div className="jp-settings-control">
                              <ToggleRow
                                label={tSettings("backgroundMatch.topMatchLabel")}
                                description={tSettings("backgroundMatch.topMatchDescription")}
                                checked={draftNotices.topMatchMail}
                                onChange={(next) => setNotice("topMatchMail", next)}
                              />
                            </div>
                          )}
                          {noticesShown.summaryMail && (
                            <div className="jp-settings-control">
                              <ToggleRow
                                label={tSettings("backgroundMatch.summaryLabel")}
                                description={tSettings("backgroundMatch.summaryDescription")}
                                checked={draftNotices.summaryMail}
                                onChange={(next) => setNotice("summaryMail", next)}
                              />
                            </div>
                          )}
                          {noticesShown.cadence && (
                            <div className="jp-settings-field jp-settings-control">
                              <span id={cadenceLabelId} className="jp-settings-field__label">
                                {tSettings("backgroundMatch.cadenceLabel")}
                              </span>
                              <Segment
                                aria-labelledby={cadenceLabelId}
                                aria-describedby={cadenceHintId}
                                value={draftNotices.cadence}
                                onChange={(next) => setNotice("cadence", next)}
                                options={cadenceOptions}
                              />
                              <p id={cadenceHintId} className="jp-settings-field__hint">
                                {tSettings("backgroundMatch.cadenceHint", { matching: "on" })}
                              </p>
                            </div>
                          )}
                        </div>
                      )}
                    </>
                  )}

                  {step === STEP_GRANSKA && (
                    <div className="jp-wizard__review">
                      <ReviewGroup
                        idSuffix="yrken"
                        caption={t("granska.captionYrken")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_YRKEN)}
                        locked={isSaving}
                        chips={occupationChips}
                        empty={t("granska.emptyYrken")}
                      />
                      <ReviewGroup
                        idSuffix="komp"
                        caption={t("granska.captionKompetenser")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_KOMPETENSER)}
                        locked={isSaving}
                        chips={skillChips}
                        empty={t("granska.emptyKomp")}
                      />
                      <ReviewGroup
                        idSuffix="orter"
                        caption={t("granska.captionOrter")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_ORTER)}
                        locked={isSaving}
                        chips={ortChips}
                        empty={t("granska.emptyOrter")}
                      />
                      <ReviewGroup
                        idSuffix="former"
                        caption={t("granska.captionFormer")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_FORMER)}
                        locked={isSaving}
                        chips={employmentChips}
                        empty={t("granska.emptyFormer")}
                      />
                      {/* A mirror of the step: one chip per control it shows, never a summary
                          of what the choices mean. The consent chip is always there. */}
                      <ReviewGroup
                        idSuffix="notiser"
                        caption={t("granska.captionNotiser")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_NOTISER)}
                        locked={isSaving}
                        chips={noticeChips}
                        empty={noticeChip(consentLabel, false)}
                      />
                    </div>
                  )}
                </section>
              </div>

              <div className="jp-wizard__foot">
                {/* Locked controls are aria-disabled with a guard in their handler, never
                    `disabled`: a focused control that turns disabled drops focus to <body>, and a
                    refusal's alert would then land with nothing focused (DESIGN.md §6, #1391). */}
                {step >= STEP_YRKEN && step <= STEP_GRANSKA && (
                  <Button
                    type="button"
                    variant="ghost"
                    onClick={onBack}
                    aria-disabled={isSaving || undefined}
                  >
                    {t("nav.tillbaka")}
                  </Button>
                )}
                <span className="jp-wizard__foot-spacer" />
                {/* Mobil-räknaren är den polite live-regionen på mobil (rail-
                    kortet är display:none där). display:none på desktop → inert,
                    så bara en live-region per layout. */}
                <span
                  className="jp-wizard__mobilecount"
                  role="status"
                  aria-live="polite"
                >
                  <span
                    className="jp-wizard__mobilecount-dot"
                    aria-hidden="true"
                  />
                  {count === null ? (
                    <span aria-hidden="true">{"–"}</span>
                  ) : (
                    formatNumber(format, count)
                  )}
                </span>
                {step < STEP_GRANSKA && (
                  <button
                    type="button"
                    className="jp-wizard__skip"
                    onClick={onSkip}
                    aria-disabled={isSaving || undefined}
                  >
                    {step === STEP_START
                      ? t("nav.gorSenare")
                      : t("nav.hoppaOver")}
                  </button>
                )}
                <Button
                  type="button"
                  onClick={onPrimary}
                  aria-disabled={isSaving || undefined}
                  aria-busy={isSaving || undefined}
                >
                  {step === STEP_GRANSKA ? (
                    <BusyLabel
                      busy={isSaving}
                      label={t("nav.spara")}
                      busyLabel={t("nav.sparar")}
                    />
                  ) : step === STEP_START ? (
                    t("nav.fortsatt")
                  ) : (
                    t("nav.nasta")
                  )}
                </Button>
                {saveState.kind === "prefsRefused" && (
                  <p
                    role="alert"
                    className="jp-wizard__error text-body-sm text-danger-600"
                  >
                    {saveState.error}
                  </p>
                )}
                {/* The preferences are saved and a notice write was refused: what is saved, the
                    action's own reason and remedy, and where the choices can still be made. */}
                {saveState.kind === "noticesRefused" && (
                  <p
                    role="alert"
                    className="jp-wizard__error text-body-sm text-danger-600"
                  >
                    {t("granska.noticesFailed")} {saveState.error}{" "}
                    {t.rich("granska.noticesElsewhere", {
                      notiser: (chunks) => (
                        <Link
                          href={MINA_SIDOR_HREF.notiser}
                          className={TEXT_LINK}
                          onClick={leaveVia(MINA_SIDOR_HREF.notiser)}
                        >
                          {chunks}
                        </Link>
                      ),
                    })}
                  </p>
                )}
              </div>
            </>
          )}
        </div>
      </DialogContent>
    </Dialog>
  );
}

/** Info-notis (status-nivå): info-bg + info-ikon + text med fet inledning. Samma
 * roll som den befintliga `.jp-wizard__note` (återanvänd klass). */
function InfoNote({ children }: { readonly children: ReactNode }) {
  return (
    <p className="jp-wizard__note">
      <Info className="jp-wizard__note-icon" size={16} aria-hidden="true" />
      <span>{children}</span>
    </p>
  );
}

/** En granska-grupp: mono-caption + högerställd "Ändra"-länk (hoppar till steget)
 * + read-only-chips. Tom grupp skrivs ut som EN konsekvens-chip ("Hela landet"). */
function ReviewGroup({
  idSuffix,
  caption,
  editLabel,
  onEdit,
  locked,
  chips,
  empty,
}: {
  readonly idSuffix: string;
  readonly caption: string;
  readonly editLabel: string;
  readonly onEdit: () => void;
  /** The save chain is running: "Ändra" is announced unavailable and its handler does nothing. */
  readonly locked: boolean;
  readonly chips: ReadonlyArray<{ readonly conceptId: string; readonly label: string }>;
  readonly empty: string;
}) {
  const headId = `match-rail-review-${idSuffix}`;
  return (
    <section className="jp-wizard__reviewgroup" aria-labelledby={headId}>
      <div className="jp-wizard__reviewhead">
        <span id={headId} className="jp-wizard__groupcaption">
          {caption}
        </span>
        <button
          type="button"
          className="jp-wizard__editlink"
          onClick={onEdit}
          aria-disabled={locked || undefined}
        >
          {editLabel}
        </button>
      </div>
      {chips.length === 0 ? (
        <span className="jp-chip">{empty}</span>
      ) : (
        <ul className="jp-chiplist">
          {chips.map((chip) => (
            <li key={chip.conceptId}>
              <span className="jp-chip">{chip.label}</span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

/**
 * The primary button's label while the save runs: "Sparar…" in place of "Spara matchning", with
 * both kept in one grid cell so the button keeps its width (DESIGN.md §6). The form not shown is
 * hidden from sight and from the accessible name.
 */
function BusyLabel({
  busy,
  label,
  busyLabel,
}: {
  readonly busy: boolean;
  readonly label: string;
  readonly busyLabel: string;
}) {
  return (
    <span className="jp-wizard__busylabel">
      <span aria-hidden={busy || undefined}>{label}</span>
      <span aria-hidden={!busy || undefined}>{busyLabel}</span>
    </span>
  );
}

/** Each notice write goes through its own existing server action: one PUT per control (ADR 0164 D5). */
function sendNoticeWrite(write: NoticeWrite): Promise<ActionResult> {
  switch (write.control) {
    case "matchConsent":
      return updateNotificationConsentAction({ enabled: write.value });
    case "mail":
      return updateNotificationMailConsentAction({ enabled: write.value });
    case "topMatchMail":
      return updateTopMatchMailAction({ enabled: write.value });
    case "summaryMail":
      return updateMatchSummaryMailAction({ enabled: write.value });
    case "cadence":
      return updateDigestCadenceAction({ cadence: write.value });
    default:
      return assertNever(write);
  }
}
