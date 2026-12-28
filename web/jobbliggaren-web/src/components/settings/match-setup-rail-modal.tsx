"use client";

// "use client": epik #526 ("förslag 2a Steglistan") — EN modal med fast storlek
// (1000×648) som ersätter det gamla fem-modal-flödet (välkomst + CV-upload + "CV
// inläst" + wizard-steg). Håller klient-only steg-state (0..7), draft för fem
// dimensioner (yrke/kompetens/ort/anställningsform + per-yrke-erfarenhet) och för
// valen under Bevakning och e-post, en render-tids seed-flagga från persisterad SSOT,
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
  useEffect,
  useRef,
  useState,
  useTransition,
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
import { cn } from "@/lib/utils";
import { TEXT_LINK } from "@/components/auth/mail-link";
import { BrandMarkSvg } from "@/components/brand/brand-mark-svg";
import { keepHostOpenWhileSearchHasText } from "@/components/occupation-search/keep-host-open";
import {
  CvUploadForm,
  type UploadOutcome,
} from "@/components/resumes/cv-upload-form";
import { UploadedFileNotice, type UploadedFile } from "@/components/resumes/uploaded-file-notice";
import { OccupationSection } from "./occupation-section";
import { SkillSection } from "./skill-section";
import { RegionMunicipalityCascade } from "./region-municipality-cascade";
import { FacetSection } from "./facet-section";
import { WelcomeNoticesStep } from "./welcome-notices-step";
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
import { useFocusAfterCommit } from "@/lib/hooks/use-focus-after-commit";
import {
  readCvProposalKindsAction,
  updateMatchPreferencesAction,
} from "@/lib/actions/match-preferences";
import {
  updateDigestCadenceAction,
  updatePeriodicReportMailAction,
  updateNotificationConsentAction,
  updateNotificationMailConsentAction,
  updateTopMatchMailAction,
} from "@/lib/actions/me";
import type { ActionResult } from "@/lib/actions/_action-result";
import { assertNever } from "@/lib/dto/_helpers";
import { MATCH_SETTINGS_HREF } from "@/lib/nav/match-settings-href";
import { MINA_SIDOR_HREF } from "@/lib/nav/mina-sidor-hrefs";
import { onPlainNav } from "@/lib/nav/modified-click";
import {
  CADENCE_LABEL_KEY,
  NOTICE_CONTROLS,
  NOTICE_LABEL_KEY,
  failureOf,
  noticeVisibility,
  openLedger,
  planSave,
  runSave,
  settle,
  type NoticeControl,
  type NoticeSettings,
  type NoticeWrite,
  type PersistedNotices,
  type SaveControl,
  type SaveFailure,
  type SaveLedger,
} from "@/lib/onboarding/welcome-notices";
import { isPdf } from "@/lib/resumes/personnummer-place";
import { reloadIfStaleBuild } from "@/lib/stale-build/stale-build-reload";
import { useDraftMatchCount } from "@/lib/hooks/use-draft-match-count";
import type {
  TaxonomyOccupationField,
  TaxonomyOption,
  TaxonomyRegion,
} from "@/lib/dto/taxonomy";
import type { CvProposalSource } from "@/lib/dto/parsed-resume";
import type { SkillGroup } from "@/lib/dto/skills";
import {
  DISTANS_CHIP_ID,
  type OrtChoice,
} from "@/lib/job-ads/ort-selection";

// Steg-index (0..7). 0 Start, 1 Yrken, 2 Kompetenser, 3 Orter, 4 Anställningsform,
// 5 Bevakning och e-post, 6 Granska, 7 Klart-läget (efter Spara). Railens rader är stegen
// 0..6; 7 är enbart bekräftelse-läget.
const STEP_START = 0;
const STEP_YRKEN = 1;
const STEP_KOMPETENSER = 2;
const STEP_ORTER = 3;
const STEP_FORMER = 4;
const STEP_MATCHNING_EPOST = 5;
const STEP_GRANSKA = 6;
const STEP_DONE = 7;

/** Railens rader i ordning. */
const RAIL_STEPS = [
  STEP_START,
  STEP_YRKEN,
  STEP_KOMPETENSER,
  STEP_ORTER,
  STEP_FORMER,
  STEP_MATCHNING_EPOST,
  STEP_GRANSKA,
] as const;

export type RailStep = (typeof RAIL_STEPS)[number];
type WizardStep = RailStep | typeof STEP_DONE;

const WIZARD_STEPS: ReadonlyArray<WizardStep> = [...RAIL_STEPS, STEP_DONE];

/** The step `delta` places away, or undefined past either end. */
function stepFrom(step: WizardStep, delta: number): WizardStep | undefined {
  return WIZARD_STEPS[WIZARD_STEPS.indexOf(step) + delta];
}

export type WelcomeLeaveHref =
  | typeof MATCH_SETTINGS_HREF
  | typeof MINA_SIDOR_HREF.notiser;

/** The save's outcome. Done is reached only when every write it planned was confirmed. */
type SaveState =
  | { readonly kind: "idle" }
  | { readonly kind: "failed"; readonly failure: SaveFailure }
  | { readonly kind: "done" };

/**
 * What a CV gives one step. `offered`: its proposals are, or will be, in the draft. `none`: it held
 * none. `chosen`: the user had already saved that part, so the proposals stay out of it.
 */
type PartProposals = "offered" | "none" | "chosen";

/** The CV the guide proposes from: found when the guide opened, or uploaded in it. */
interface GuideCv {
  readonly parsedResumeId: string;
  /** The import read for occupations. Undefined: they are derived from the saved CV's latest role. */
  readonly occupationImportId: string | undefined;
  readonly fileName: string | null;
  /** The import became a saved CV. False while it waits for review. */
  readonly isSaved: boolean;
  /** Null until it is read, and when it could not be: the guide then promises nothing. */
  readonly proposals: {
    readonly occupations: PartProposals;
    readonly skills: PartProposals;
  } | null;
  readonly file: UploadedFile;
  /** Set for a CV uploaded in the guide: the step the user was on when the upload ended. */
  readonly uploadedOn?: WizardStep;
}

/** The ids a CV's proposals added to the draft, per part. Null until they have been added. */
interface AddedProposals {
  readonly occupations: ReadonlyArray<string> | null;
  readonly skills: ReadonlyArray<string> | null;
}

const NOTHING_ADDED: AddedProposals = { occupations: null, skills: null };

function partProposals(has: boolean, alreadyChosen: boolean): PartProposals {
  if (!has) return "none";
  return alreadyChosen ? "chosen" : "offered";
}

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
  /** The CV the user already has, wherever it was uploaded (#2369). Null: the guide asks for one. */
  readonly cvProposalSource: CvProposalSource | null;
  /**
   * The saved consents and mail settings, read when the guide opens. Required for the reason `persistedRemote`
   * is: a default of "off" would show a user who has consented a switch that says otherwise.
   */
  readonly persistedNotices: PersistedNotices;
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
 * obligatoriskt). Skriver vid "Spara dina val" och aldrig innan dess
 * (propose-and-approve, ADR 0040/0071): `MatchPreferences` och de val under
 * Bevakning och e-post som ändrats, ett anrop per val (ADR 0204). Sedan CV-pivot 5c (R4) försöker varje uppladdning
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
  cvProposalSource,
  persistedNotices,
  onLeave,
  initialStep = STEP_START,
  onOpenAutoFocus,
  onCloseAutoFocus,
}: MatchSetupRailModalProps) {
  const t = useTranslations("matchsetup");
  // The settings pages' own strings: every control keeps one name on every surface.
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

  const openingCv: GuideCv | null = cvProposalSource && {
    parsedResumeId: cvProposalSource.parsedResumeId,
    // A saved CV may have been given a role after an import that held none.
    occupationImportId:
      cvProposalSource.isSaved && !cvProposalSource.hasOccupationProposals
        ? undefined
        : cvProposalSource.parsedResumeId,
    fileName: cvProposalSource.sourceFileName,
    isSaved: cvProposalSource.isSaved,
    file: { ...cvProposalSource, isPdf: isPdf(cvProposalSource.sourceFileName) },
    proposals: {
      occupations: partProposals(
        cvProposalSource.hasOccupationProposals,
        persistedOccupationGroups.length > 0,
      ),
      skills: partProposals(cvProposalSource.hasSkillProposals, persistedSkills.length > 0),
    },
  };
  const [cv, setCv] = useState<GuideCv | null>(openingCv);
  const [added, setAdded] = useState<AddedProposals>(NOTHING_ADDED);
  // An upload may finish long after it began, in a handler from that earlier render: it reads what has been
  // added since from here.
  const addedRef = useRef(added);
  useEffect(() => {
    addedRef.current = added;
  }, [added]);
  // Counts the uploads made in the guide. The state mounts the sections anew for the new CV; the ref lets a
  // read begun for the CV before it see that its answer is no longer wanted.
  const [cvVersion, setCvVersion] = useState(0);
  const cvVersionRef = useRef(0);
  // The step the user is on when an upload ends, which is where its notice stands.
  const stepRef = useRef(step);
  useEffect(() => {
    stepRef.current = step;
  }, [step]);
  // The upload form shown under the plate, for a user who wants another CV than the one found.
  const [replacingCv, setReplacingCv] = useState(false);
  const cvPlateRef = useRef<HTMLParagraphElement | null>(null);
  const uploadNoticeRef = useRef<HTMLDivElement | null>(null);
  const replaceCvRef = useRef<HTMLDivElement | null>(null);
  const focusAfterCommit = useFocusAfterCommit();

  // Kompetens-steget: en remount-nyckel som "Återställ förslagen" bumpar för att
  // montera om SkillSection → dess en-gångs auto-suggest kör igen (pre-addar CV-
  // kompetenserna på nytt). Bara meningsfull när ett CV är uppladdat.
  const [skillRemountKey, setSkillRemountKey] = useState(0);

  // Bevakning och e-post: the draft the step edits, and what the save knows is stored (ADR 0204).
  const [draftNotices, setDraftNotices] = useState<NoticeSettings>(persistedNotices.settings);
  const [ledger, setLedger] = useState<SaveLedger>(() => openLedger(persistedNotices.settings));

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
    setCv(openingCv);
    setAdded(NOTHING_ADDED);
    setReplacingCv(false);
    setSkillRemountKey(0);
    setDraftNotices(persistedNotices.settings);
    setLedger(openLedger(persistedNotices.settings));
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

  function setNotice<K extends keyof NoticeSettings>(control: K, value: NoticeSettings[K]) {
    setDraftNotices((prev) => ({ ...prev, [control]: value }));
  }

  function noticeValue(control: NoticeControl): string {
    if (control === "cadence") return tSettings(CADENCE_LABEL_KEY[draftNotices.cadence]);
    return draftNotices[control] ? t("granska.on") : t("granska.off");
  }

  // One Granska chip per control the step shows, in the step's order: its name and its state.
  const noticesShown = noticeVisibility(draftNotices);
  const noticeChips: ReadonlyArray<Option> = NOTICE_CONTROLS.filter(
    (control) => noticesShown[control],
  ).map((control) => ({
    conceptId: control,
    label: t("granska.noticeChip", {
      label: tSettings(NOTICE_LABEL_KEY[control]),
      value: noticeValue(control),
    }),
  }));

  function choiceName(control: SaveControl): string {
    return control === "preferences"
      ? t("granska.choicePreferences")
      : t("granska.choice", { label: tSettings(NOTICE_LABEL_KEY[control]) });
  }

  /** A link out of the guide. A plain click leaves through `onLeave`; a modified one is the browser's. */
  function leaveLink(href: WelcomeLeaveHref) {
    return function LeaveLink(chunks: ReactNode) {
      return (
        <Link
          href={href}
          className={TEXT_LINK}
          onClick={(event) =>
            onPlainNav(event, () => {
              event.preventDefault();
              onLeave(href);
            })
          }
        >
          {chunks}
        </Link>
      );
    };
  }
  // Where each consent is changed afterwards, in Klart and in the alert.
  const changeElsewhere = t.rich("changeElsewhere", {
    matchning: leaveLink(MATCH_SETTINGS_HREF),
    notiser: leaveLink(MINA_SIDOR_HREF.notiser),
  });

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
  // Moving clears the alert: it names choices in a draft the user is about to change.
  function navigate(next: WizardStep | undefined) {
    if (isSaving || next === undefined) return;
    setSaveState({ kind: "idle" });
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

  // Asking for the proposals back also ends "chosen": the user wants them now.
  function restoreSkillSuggestions() {
    setAdded((prev) => ({ ...prev, skills: null }));
    setCv((prev) =>
      prev?.proposals?.skills === "chosen"
        ? { ...prev, proposals: { ...prev.proposals, skills: "offered" } }
        : prev,
    );
    setSkillRemountKey((k) => k + 1);
  }

  /** The part's chips are the user's own by now, so its section adds no proposal when it mounts. */
  function suggestionsSettled(part: keyof AddedProposals): boolean {
    return added[part] !== null || cv?.proposals?.[part] === "chosen";
  }

  /** The step shows proposals from a CV: the import's, or those derived from the saved CV's latest role. */
  function proposesFromCv(part: keyof AddedProposals): boolean {
    return cv?.proposals?.[part] === "offered" || (added[part]?.length ?? 0) > 0;
  }

  // What the Start step says the CV gives. Only what the steps will show, and nothing when it is unread.
  function proposalsLine(): string | null {
    if (!cv?.proposals) return null;
    const { occupations, skills } = cv.proposals;
    if (occupations === "offered" && skills === "offered") return t("start.proposalsBoth");
    if (occupations === "offered") return t("start.proposalsOccupations");
    if (skills === "offered") return t("start.proposalsSkills");
    return occupations === "none" && skills === "none" ? t("start.proposalsNone") : null;
  }

  /** A section's answer may arrive after another CV was uploaded. Then it is about the wrong one. */
  function isCurrentCv(): boolean {
    return cvVersionRef.current === cvVersion;
  }

  const nothingRead =
    cv?.proposals?.occupations === "none" && cv.proposals.skills === "none";

  const fileNotStored = cv !== null && !cv.file.canStoreOriginal;

  // In place on every step but Start before an upload ends. Start says it on the CV's own plate.
  const uploadNotice = (className: string) => (
    <div role="status" ref={uploadNoticeRef}>
      {cv?.uploadedOn === step && <UploadedFileNotice file={cv.file} className={className} />}
    </div>
  );

  function openReplaceCv() {
    setReplacingCv(true);
    focusAfterCommit(() => replaceCvRef.current?.querySelector("input"));
  }

  // The import is the proposal source whether it was saved or waits for review: its proposals are
  // stored on the import row, and the reads admit both to their owner.
  function handleCvUploaded(outcome: UploadOutcome, fileName?: string) {
    // The earlier CV's proposals leave with it. What the user added themself stays.
    const { occupations, skills } = addedRef.current;
    const dropped = new Set([...(occupations ?? []), ...(skills ?? [])]);
    setDraftOccupations((prev) => prev.filter((id) => !dropped.has(id)));
    setDraftSkills((prev) => prev.filter((id) => !dropped.has(id)));
    setDraftOccupationExperience((prev) =>
      Object.fromEntries(Object.entries(prev).filter(([id]) => !dropped.has(id))),
    );
    setAdded(NOTHING_ADDED);
    cvVersionRef.current += 1;
    setCvVersion(cvVersionRef.current);
    setCv({
      parsedResumeId: outcome.parsedResumeId,
      occupationImportId: outcome.parsedResumeId,
      fileName: fileName ?? null,
      isSaved: outcome.kind === "promoted",
      proposals: null,
      file: outcome,
      uploadedOn: stepRef.current,
    });
    setReplacingCv(false);
    // The form that held focus is gone. On the other steps there is no plate, and focus stays: the notice may stand
    // above what the user sees, so it is brought into view.
    focusAfterCommit(() => {
      if (!outcome.canStoreOriginal) uploadNoticeRef.current?.scrollIntoView?.({ block: "nearest" });
      return cvPlateRef.current;
    });
    void readUploadedProposals(outcome.parsedResumeId);
  }

  async function readUploadedProposals(parsedResumeId: string) {
    // A failed read leaves `proposals` null: the plate stands without a line about them.
    const kinds = await readCvProposalKindsAction(parsedResumeId).catch(() => null);
    if (kinds === null) return;
    setCv((prev) =>
      prev?.parsedResumeId === parsedResumeId
        ? {
            ...prev,
            proposals: {
              occupations: partProposals(kinds.occupations, false),
              skills: partProposals(kinds.skills, false),
            },
          }
        : prev,
    );
  }

  function onSave() {
    if (isSaving) return;
    const occupationExperience = projectOccupationExperience(
      draftOccupationExperience,
      draftOccupations
    );
    // All four parts, in one write (ADR 0147).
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
    const plan = planSave(draftNotices, JSON.stringify(preferences), ledger);
    setSaveState({ kind: "idle" });
    startSaving(async () => {
      const run = await runSave(plan, (write) =>
        write.control === "preferences"
          ? updateMatchPreferencesAction(preferences)
          : sendNoticeWrite(write, tSettings("notificationMailConsent.textVersion")),
      );
      setLedger((prev) => settle(prev, run));
      // A page from a previous build: the document is being replaced (ADR 0148 D8), so no alert.
      // After the whole chain, so that every withdrawal has been attempted.
      if (run.some((outcome) => outcome.kind === "threw" && reloadIfStaleBuild(outcome.cause))) {
        return;
      }
      const failure = failureOf(run);
      if (failure !== null) {
        setSaveState({ kind: "failed", failure });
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

  // "Hoppa över det här steget" (Yrken till Bevakning och e-post) går framåt utan att röra draften.
  // På Start stänger "Gör det senare" utan att spara (skip är aldrig destruktivt).
  function onSkip() {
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
      case STEP_MATCHNING_EPOST:
        return t("rail.step.matchningEpost");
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
      case STEP_MATCHNING_EPOST:
        return railLabel(current);
      default:
        return assertNever(current);
    }
  }

  function currentIntro(current: RailStep): string | null {
    // Yrken and Kompetenser name the CV as the source only when proposals from it are there.
    switch (current) {
      case STEP_START:
        return t("start.intro");
      case STEP_YRKEN:
        return proposesFromCv("occupations") ? t("yrken.intro") : t("yrken.introNoCv");
      case STEP_KOMPETENSER:
        return proposesFromCv("skills") ? t("komp.intro") : t("komp.introNoCv");
      case STEP_ORTER:
        return t("orter.intro");
      case STEP_FORMER:
        return t("former.intro");
      // No intro: the heading, the labels and the two bound texts already say what happens.
      case STEP_MATCHNING_EPOST:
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
        if (cv === null) return t("rail.meta.frivilligtCv");
        return cv.isSaved ? t("rail.meta.cvSparat") : t("rail.meta.cvUppladdat");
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
      case STEP_MATCHNING_EPOST:
        // The two consents and nothing else: a state, never a promise of mail.
        if (draftNotices.matchConsent) {
          return draftNotices.mailConsent ? t("rail.meta.badaPa") : t("rail.meta.matchningPa");
        }
        if (draftNotices.mailConsent) return t("rail.meta.epostPa");
        return passed ? t("rail.meta.badaAv") : t("rail.meta.ejIfyllt");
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
                    {t("done.body")} {changeElsewhere}
                  </DialogDescription>
                  {uploadNotice("jp-wizard__done-body mt-4")}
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

              <div key={step} className="jp-wizard__body">
                <section role="group" aria-label={currentTitle(step)}>
                  {step !== STEP_START && uploadNotice("mb-4 max-w-[68ch] text-body-sm text-text-primary")}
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

                      {cv === null ? (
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
                        <div
                          className={cn(
                            "jp-wizard__cvdone",
                            (nothingRead || fileNotStored) && "jp-wizard__cvdone--info",
                          )}
                        >
                          <span
                            className="jp-wizard__cvdone-badge"
                            aria-hidden="true"
                          >
                            {nothingRead || fileNotStored ? (
                              <Info size={13} strokeWidth={3} />
                            ) : (
                              <Check size={13} strokeWidth={3} />
                            )}
                          </span>
                          <div className="min-w-0">
                            <p
                              ref={cvPlateRef}
                              tabIndex={-1}
                              className="jp-wizard__cvdone-title"
                            >
                              {cv.fileName
                                ? t(
                                    cv.isSaved
                                      ? "start.cvSavedTitle"
                                      : "start.cvUploadedTitle",
                                    { filename: cv.fileName }
                                  )
                                : t(
                                    cv.isSaved
                                      ? "rail.meta.cvSparat"
                                      : "rail.meta.cvUppladdat"
                                  )}
                            </p>
                            {/* In place before its text: after an upload the line arrives
                                once the proposals have been read, and is then announced. */}
                            <div role="status">
                              <UploadedFileNotice file={cv.file} className="jp-wizard__cvdone-body" />
                              {proposalsLine() !== null && (
                                <p className="jp-wizard__cvdone-body">
                                  {proposalsLine()}
                                </p>
                              )}
                            </div>
                          </div>
                        </div>
                      )}
                      {cv !== null &&
                        (replacingCv ? (
                          <div ref={replaceCvRef} className="jp-wizard__upload">
                            <div>
                              <h4 className="jp-wizard__upload-title">
                                {t("start.replaceCv")}
                              </h4>
                              <p className="jp-wizard__upload-body">
                                {proposesFromCv("occupations") || proposesFromCv("skills")
                                  ? t("start.replaceBody")
                                  : t("start.uploadBody")}
                              </p>
                            </div>
                            <CvUploadForm
                              onUploaded={handleCvUploaded}
                              autoUpload
                              showHelp={false}
                            />
                          </div>
                        ) : (
                          <p className="jp-wizard__nocv">
                            <button
                              type="button"
                              className="jp-wizard__startlink"
                              onClick={openReplaceCv}
                            >
                              {t("start.replaceCv")}
                            </button>
                          </p>
                        ))}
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
                        key={`match-rail-occ-${cvVersion}`}
                        occupationFields={occupationFields}
                        selected={draftOccupations}
                        onToggle={(id) =>
                          setDraftOccupations((prev) => toggle(prev, id))
                        }
                        onReplace={(next) => {
                          if (isCurrentCv()) setDraftOccupations(next);
                        }}
                        onClear={() => setDraftOccupations([])}
                        importCvHref={importCvHref}
                        idPrefix="match-rail-occ"
                        experienceByConceptId={draftOccupationExperience}
                        onExperienceChange={onOccupationExperienceChange}
                        onSeedExperience={(seed) => {
                          if (isCurrentCv()) seedOccupationExperience(seed);
                        }}
                        // From the import when there is one, otherwise from the saved CV's
                        // latest role: a saved import's proposals are swept after 30 days.
                        autoSuggestFromCv
                        parsedResumeId={cv?.occupationImportId}
                        suggestionsSettled={suggestionsSettled("occupations")}
                        onSuggestionsAdded={(occupations) => {
                          if (isCurrentCv()) setAdded((prev) => ({ ...prev, occupations }));
                        }}
                        onCvUploaded={handleCvUploaded}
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
                          {cv !== null && cv.proposals?.skills !== "none" && (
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
                        key={`match-rail-skill-${cvVersion}-${skillRemountKey}`}
                        selected={draftSkills}
                        onReplace={(next) => {
                          if (isCurrentCv()) setDraftSkills(next);
                        }}
                        onClear={() => setDraftSkills([])}
                        idPrefix="match-rail-skill"
                        initialGroups={allSkillGroups}
                        onGroupsChange={setDiscoveredSkillGroups}
                        autoSuggestFromCv
                        parsedResumeId={cv?.parsedResumeId}
                        suggestionsSettled={suggestionsSettled("skills")}
                        onSuggestionsAdded={(skills) => {
                          if (isCurrentCv()) setAdded((prev) => ({ ...prev, skills }));
                        }}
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

                  {step === STEP_MATCHNING_EPOST && (
                    <WelcomeNoticesStep
                      draft={draftNotices}
                      onChange={setNotice}
                    />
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
                          of what the choices mean. The two consents are always there. */}
                      <ReviewGroup
                        idSuffix="matchning-epost"
                        caption={t("granska.captionMatchningEpost")}
                        editLabel={t("granska.edit")}
                        onEdit={() => navigate(STEP_MATCHNING_EPOST)}
                        locked={isSaving}
                        chips={noticeChips}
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
                {/* The first refusal's own reason, then every planned write that is not confirmed.
                    With a consent or a mail choice among them, where those are changed. */}
                {saveState.kind === "failed" && (
                  <p
                    role="alert"
                    className="jp-wizard__error text-body-sm text-danger-600"
                  >
                    {saveState.failure.error ?? tSettings("matchPrefs.errors.network")}{" "}
                    {t("granska.notSaved", {
                      choices: format.list(saveState.failure.unconfirmed.map(choiceName)),
                    })}
                    {saveState.failure.unconfirmed.some((control) => control !== "preferences") && (
                      <> {changeElsewhere}</>
                    )}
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
  /** Shown for a group with no chips. A group that always has one leaves it out. */
  readonly empty?: string;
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
 * The primary button's label while the save runs: "Sparar…" in place of "Spara dina val", with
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

/**
 * Each notice write goes through its own existing server action: one PUT per control (ADR 0164 D5). The e-mail consent
 * carries the version of the text the guide showed (#1665).
 */
function sendNoticeWrite(write: NoticeWrite, mailConsentTextVersion: string): Promise<ActionResult> {
  switch (write.control) {
    case "matchConsent":
      return updateNotificationConsentAction({ enabled: write.value });
    case "mailConsent":
      return updateNotificationMailConsentAction({ enabled: write.value, textVersion: mailConsentTextVersion });
    case "topMatchMail":
      return updateTopMatchMailAction({ enabled: write.value });
    case "reportMail":
      return updatePeriodicReportMailAction({ enabled: write.value });
    case "cadence":
      return updateDigestCadenceAction({ cadence: write.value });
    default:
      return assertNever(write);
  }
}
