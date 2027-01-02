import { z } from "zod";

/**
 * Zod-scheman för CV-importflödet (Fas 4 STEG B, F4-8/F4-9). Anti-corruption-
 * lager mot backend-DTO:erna i `Jobbliggaren.Application.Resumes.*`:
 *
 *  - `ImportResumeResponse`        → {@link importResumeResponseSchema}
 *  - `ParsedResumeDetailDto`       → {@link parsedResumeDetailDtoSchema}
 *  - `CvReviewDto`                 → {@link cvReviewDtoSchema}
 *
 * Backend serialiserar camelCase (verifierat mot `@/lib/dto/resumes`). Enum-
 * fälten korsar wire som sina .NET-namn (`enum.ToString()` i mapper:na) — de
 * LÅSTA mängderna (verdict/band/kategori/profil/evidens-typ/konfidensnivå)
 * modelleras som strikta `z.enum` så att drift fail-loud:ar (DtoParseError →
 * `kind: "error"`) i stället för att tyst rendera fel. De öppna strängfälten
 * (status, fallback, sektion-namn, språk) hålls som `z.string()`.
 *
 * CV-PII (parse-innehåll, råtext) läses ALDRIG i klientbunten — endast i
 * server-only BFF (`@/lib/api/resumes`) bakom Bearer + ägar-scope. Personnummer
 * ytas flag-only (count + kinds, aldrig råvärde — ADR 0074 Invariant 1).
 */

/** Övergripande parse-konfidens (OQ5). `Failed` = ingen användbar text → manuell
 * inmatning; `Degraded` = text men ofullständig struktur; `Confident` = pålitlig. */
export const overallConfidenceLevelSchema = z.enum([
  "Confident",
  "Degraded",
  "Failed",
]);
export type OverallConfidenceLevel = z.infer<
  typeof overallConfidenceLevelSchema
>;

/** Per-sektions parse-konfidens. `NotFound` = ärligt "hittades inte" (aldrig
 * hopblandat med tom-men-närvarande sektion). */
export const sectionConfidenceLevelSchema = z.enum([
  "Confident",
  "Degraded",
  "NotFound",
]);
export type SectionConfidenceLevel = z.infer<
  typeof sectionConfidenceLevelSchema
>;

export const sectionConfidenceDtoSchema = z.object({
  /** Sektion-namn (`Contact`/`Profile`/`Experience`/`Education`/`Skills`/`Languages`). */
  section: z.string(),
  level: sectionConfidenceLevelSchema,
  /** Citerad, PII-fri evidens (t.ex. "rubrik hittad", "1 post extraherad"). */
  evidence: z.array(z.string()),
});
export type SectionConfidenceDto = z.infer<typeof sectionConfidenceDtoSchema>;

/** The parts of the uploaded file that the reader did not read (#2556): a PDF's page numbers, and whether
 * some other part of a PDF or Word file was skipped. An answer from before the field lacks the key, and then every
 * part counts as read. */
export const unreadPartsDtoSchema = z
  .object({
    pages: z.array(z.number().int().positive()),
    hasOtherPart: z.boolean(),
  })
  .nullish()
  .transform((v) => v ?? { pages: [], hasOtherPart: false });
export type UnreadPartsDto = z.infer<typeof unreadPartsDtoSchema>;

export const parseConfidenceDtoSchema = z.object({
  overall: overallConfidenceLevelSchema,
  /** Fallback-orsak (`None`/`ExtractionFailed`/`NoSectionsDetected`/… ). Öppen sträng. */
  fallback: z.string(),
  sections: z.array(sectionConfidenceDtoSchema),
  unread: unreadPartsDtoSchema,
});
export type ParseConfidenceDto = z.infer<typeof parseConfidenceDtoSchema>;

/** PII-säker personnummer-scan: antal + typer, ALDRIG ett råvärde (ADR 0074
 * Invariant 1). Driver den civila "ta bort"-varningen (IMY flag-only). */
export const personnummerScanDtoSchema = z.object({
  found: z.boolean(),
  count: z.number().int().nonnegative(),
  kinds: z.array(z.string()),
  /** One of them was found outside the CV's main text (#2556). An answer from before the field lacks the key. */
  foundOutsideText: z.boolean().nullish().transform((v) => v ?? false),
});
export type PersonnummerScanDto = z.infer<typeof personnummerScanDtoSchema>;

/** Varför auto-promote lämnade CV:t väntande (`AutoPromoteBlockReason`, CV-pivot 5a/5c). En
 * LÅST mängd → `z.enum` fail-loud:ar vid drift (ett nytt backend-skäl ⇒ DtoParseError, aldrig
 * tyst fel copy). FE:t rutar på `outcome` (Promoted/LeftPending), ALDRIG på detta värde
 * (CLAUDE.md §5) — men läser `PersonnummerPresent` för att avgöra om samtyckesdialogen ska resas.
 *
 * `UnclassifiedPreamble` BORTTAGEN här (#1060 PR C). Backend pensionerade medlemmen i PR B
 * (`AutoPromoteBlockReason.cs`, 2026-07-27) och kan inte längre emitta den; den låg kvar i den
 * här mängden som drift åt det håll ett fail-loud-schema per konstruktion inte upptäcker —
 * ett värde som accepteras men aldrig kommer. Den blev bärande i PR C: mängden har nu exakt en
 * copy-sträng per medlem (`pages.cv.review.blockReason.*`), så en medlem som backend
 * aldrig skickar hade renderat ett block med ett saknat översättningsnyckel-fel om den ändå kom.
 * Mätt före borttagningen: noll läsare i `src/` och noll copy-nycklar i `messages/`.
 *
 * FE:t grenar ALDRIG på `personnummer.found` för att gissa var numret satt — det vore ett
 * påstående sant om filskanningen och falskt om sitt ämne. */
export const autoPromoteBlockReasonSchema = z.enum([
  "PersonnummerPresent",
  "ParseNotConfident",
  "IncompleteContent",
]);
export type AutoPromoteBlockReason = z.infer<typeof autoPromoteBlockReasonSchema>;

/** Backend-svar efter `POST /api/v1/resumes/import` (CV-pivot 5c — in-place import→auto-promote,
 * R4). Sammansatt utfall: alltid parse-id:t + det PII-fria personnummer-fyndet
 * (samtyckesdialogens trigger — bool/antal/typer, ALDRIG ett råvärde) + auto-promote-
 * dispositionen. `outcome` är TYP-diskriminatorn FE:t rutar på (tillsammans med HTTP-statusen);
 * `blockReason` är copy/telemetri. `resumeId` sätts iff `Promoted` (201), `blockReason` iff
 * `LeftPending` (200). Varje fält är PII-fritt — aldrig personnummer-värdet, aldrig CV-innehåll. */
export const importOutcomeResponseSchema = z.object({
  parsedResumeId: z.string(),
  personnummer: personnummerScanDtoSchema,
  outcome: z.enum(["Promoted", "LeftPending"]),
  resumeId: z.string().nullable(),
  blockReason: autoPromoteBlockReasonSchema.nullable(),
  unread: unreadPartsDtoSchema,
  /** False for a file the reader did not read all of: it is never stored, so the web does not ask
   * whether to store it. True when an older backend leaves the key out. */
  canStoreOriginal: z.boolean().nullish().transform((v) => v ?? true),
});
export type ImportOutcomeResponse = z.infer<typeof importOutcomeResponseSchema>;

export const parsedContactDtoSchema = z.object({
  fullName: z.string().nullable(),
  email: z.string().nullable(),
  phone: z.string().nullable(),
  location: z.string().nullable(),
  /** The profile links, each as the user wrote it (#2356). Text, never an address to
   * open. nullish: an answer from before the field lacks the key. */
  links: z.array(z.string()).nullish(),
});
export type ParsedContactDto = z.infer<typeof parsedContactDtoSchema>;

/** En löst tolkad erfarenhetspost. `period` är den RÅA tolkade strängen (t.ex.
 * "2021–2024") — gap-fill-formen (F2) gör den till strukturerade datum; backend
 * gissar aldrig datum på ett PII-fält (DQ3-3a). `rawText` = verbatim posttext. */
export const parsedExperienceDtoSchema = z.object({
  title: z.string().nullable(),
  organization: z.string().nullable(),
  period: z.string().nullable(),
  rawText: z.string(),
});
export type ParsedExperienceDto = z.infer<typeof parsedExperienceDtoSchema>;

export const parsedEducationDtoSchema = z.object({
  institution: z.string().nullable(),
  degree: z.string().nullable(),
  period: z.string().nullable(),
  rawText: z.string(),
  /** The entry's own detail lines (#2358), a part of `rawText`. */
  description: z.string().nullish(),
});
export type ParsedEducationDto = z.infer<typeof parsedEducationDtoSchema>;

/** En post i en fri sektion (#815). `title` är null när posten saknar rubrik — parsern
 *  hittar aldrig på en. */
export const parsedSectionEntryDtoSchema = z.object({
  title: z.string().nullable(),
  lines: z.array(z.string()),
});

/** En sektion CV:t har som inte är någon av de sex typade ("Projekt", "Referenser").
 *  `heading` är användarens egen rad, ordagrant — innehåll, inte en diskriminator. */
export const parsedSectionDtoSchema = z.object({
  heading: z.string(),
  entries: z.array(parsedSectionEntryDtoSchema),
});
export type ParsedSectionDto = z.infer<typeof parsedSectionDtoSchema>;

export const parsedContentDtoSchema = z.object({
  contact: parsedContactDtoSchema,
  profile: z.string().nullable(),
  experiences: z.array(parsedExperienceDtoSchema),
  educations: z.array(parsedEducationDtoSchema),
  skills: z.array(z.string()),
  languages: z.array(z.string()),
  // Deploy-skew-tolerant (samma mönster som `gaps`/`isIgnorable`): en äldre backend
  // utelämnar nyckeln, och ett parse-artefakt skrivet före #815 saknar den i sin
  // krypterade JSON. Bägge landar som [] — aldrig ett kraschat schema.
  sections: z.array(parsedSectionDtoSchema).nullish().transform((v) => v ?? []),
  // #844/ADR 0109: text ovanför första rubriken som ingen kontakt-extraktor kunde
  // tillskriva ett fält — verbatim och OKLASSIFICERAD. Redan pnr-redigerad vid mapper-
  // egress (parity `GetResumeAtsText`). `null` = ingen sådan text (vanligaste fallet, och
  // det som håller A8:s ärliga Fail vid liv). Deploy-skew-tolerant som `sections`: en äldre
  // backend UTELÄMNAR nyckeln, ett pre-#844-artefakt saknar den i sin JSON → båda landar null.
  preamble: z.string().nullish().transform((v) => v ?? null),
});
export type ParsedContentDto = z.infer<typeof parsedContentDtoSchema>;

/** Ett obekräftat SSYK-yrkesgruppsförslag (ADR 0040 Beslut 4 — användaren
 * bekräftar nedströms). Personuppgift: det säger vad användaren har arbetat som.
 * Visas display-only i F1; derive/confirm-flödet är STEG B-2. */
export const occupationProposalDtoSchema = z.object({
  conceptId: z.string(),
  label: z.string(),
  matchedOn: z.string(),
});
export type OccupationProposalDto = z.infer<typeof occupationProposalDtoSchema>;

export const parsedResumeDetailDtoSchema = z.object({
  id: z.string(),
  /** `PendingReview` (enda hämtbara), `Promoted`/`Discarded` osynliga via global filter. */
  status: z.string(),
  detectedLanguage: z.string(),
  sourceFileName: z.string(),
  confidence: parseConfidenceDtoSchema,
  personnummer: personnummerScanDtoSchema,
  content: parsedContentDtoSchema,
  occupationProposals: z.array(occupationProposalDtoSchema),
  /** Blockeringsorsaken, härledd per request av backendens `AutoPromoteGate` (aldrig
   * lagrad), #1060. `null` = inget hindrar filen — ett eget besked, inte ett tomt
   * tillstånd: ett utkast kan ligga kvar pending medan grinden som stoppade det har
   * pensionerats (PR B pensionerade en och smalnade en till). SAMMA schema som
   * `importOutcomeResponseSchema.blockReason` läser: en mängd, ett hem.
   * **Deploy-skew-tolerant som `sections`/`gaps`:** `nullish`, inte bara `nullable` — en
   * äldre backend UTELÄMNAR nyckeln, och ett hårt parse-fel skulle fälla HELA granska-sidan
   * för ett fält som bara bär förklarande copy. VÄRDE-mängden är däremot strikt: saknad
   * nyckel = äldre backend (tolereras), okänt värde = NYARE backend med en grind vi inte
   * har copy för (fail-loud). */
  blockReason: autoPromoteBlockReasonSchema
    .nullish()
    .transform((v) => v ?? null),
  createdAt: z.string(),
  updatedAt: z.string(),
  /** Whether the uploaded file is stored. An answer without the key comes from a backend from before
   * the field; the page then offers the file, and the preview says itself if there is none. */
  hasOriginal: z.boolean().nullish().transform((v) => v ?? true),
});
export type ParsedResumeDetailDto = z.infer<typeof parsedResumeDetailDtoSchema>;

/**
 * Onboarding-frikoppling (DEL 1, CTO-bind pending-card): den NON-PII-summeringen
 * av användarens senaste PendingReview-parsade CV
 * (`GET /api/v1/resumes/parsed/latest-pending`). Bär bara id + filnamn + tidpunkt
 * — INTE parse-innehållet (ingen CV-PII), så den får läsas av /cv-listvyn (RSC) för
 * att yta ett "slutför ditt CV"-kort. `uploadedAt` valideras som `z.string()` på
 * wire-nivå (datum-formatering är UI-ansvar, ADR 0020).
 */
/**
 * Icke-PII närvaro-flaggor för de nio bekräfta-uppgifterna (Fas 4b PR-8,
 * CTO-bind Q5, paritet Domain `ParsedGapSummary`). Denormaliserade vid import
 * (ADR 0059) — hubb-listvyn dekrypterar aldrig CV-PII. Detta är den DELADE
 * uppgiftsdefinitionen bakom BÅDE åtgärdskortets "X av Y uppgifter klara"-mätare
 * OCH Slutför-guidens steg-gate; de får aldrig vara oense om vad en uppgift är.
 * `null` på pre-PR-8-import (se `pendingParsedResumeSummarySchema.gaps`).
 */
export const parsedGapSummarySchema = z.object({
  hasFullName: z.boolean(),
  hasEmail: z.boolean(),
  hasPhone: z.boolean(),
  hasLocation: z.boolean(),
  hasProfile: z.boolean(),
  hasExperience: z.boolean(),
  hasEducation: z.boolean(),
  hasSkills: z.boolean(),
  hasLanguages: z.boolean(),
});
export type ParsedGapSummary = z.infer<typeof parsedGapSummarySchema>;

/** How much of the file could be read (#2556), as the backend's `PendingCvReading` names it. The card on /cv has a
 * heading for each, `pages.cv.pending.heading.*`. */
export const pendingCvReadingSchema = z.enum(["Read", "PartlyRead", "NoText"]);

export const pendingParsedResumeSummarySchema = z.object({
  id: z.string(),
  sourceFileName: z.string(),
  uploadedAt: z.string(),
  /** De nio bekräfta-uppgifternas närvaro (Fas 4b PR-8, CTO-bind Q5). `null` för
   * en pre-PR-8-import: ett ärligt "inte beräknat" — kortet renderar UTAN mätare
   * i stället för att gissa (§5). Icke-PII (rena närvaro-boolar). `nullish`, inte
   * bara `nullable`: en äldre backend (deploy-skew) UTELÄMNAR nyckeln helt, och
   * ett hårt parse-fel skulle fälla HELA åtgärdskortet — saknad nyckel är samma
   * ärliga "inte beräknat" som null (öppet additivt fält; de nio boolarna förblir
   * strikta när nyckeln finns). Transformen normaliserar till `null` så
   * konsumenterna slipper `undefined`-grenen. */
  gaps: parsedGapSummarySchema
    .nullish()
    .transform((v) => v ?? null),
  /** A missing or unknown value never says that the CV was read. */
  reading: pendingCvReadingSchema.catch("PartlyRead"),
});
export type PendingParsedResumeSummary = z.infer<
  typeof pendingParsedResumeSummarySchema
>;

/** Wire-svaret är ANTINGEN summeringen ELLER literal `null` (HTTP 200 i båda fall
 * — inget pending CV ger `null`, inte 404). Schemat är därför nullable. */
export const pendingParsedResumeResponseSchema =
  pendingParsedResumeSummarySchema.nullable();

/** The import the match setup's proposals come from (#2369): the backend's `CvProposalSourceDto`, or a
 * literal `null` when there is none. The two flags say what the proposal reads will return. */
export const cvProposalSourceResponseSchema = z
  .object({
    parsedResumeId: z.string(),
    sourceFileName: z.string(),
    isSaved: z.boolean(),
    hasOccupationProposals: z.boolean(),
    hasSkillProposals: z.boolean(),
    /** False when the file is not stored because the reader could not read all of it (#2556). */
    canStoreOriginal: z.boolean().default(true),
    unread: unreadPartsDtoSchema,
  })
  .nullable();
export type CvProposalSource = NonNullable<
  z.infer<typeof cvProposalSourceResponseSchema>
>;

// --- CV-granska (F4-9) ------------------------------------------------------

/** Renderingsprofil. Backend-validatorn är case-sensitive (`Ats`|`Visual`) — dessa
 * exakta värden går i `?profile=`-searchParam:n på granska-vyn. */
export const renderProfileSchema = z.enum(["Ats", "Visual"]);
export type RenderProfile = z.infer<typeof renderProfileSchema>;

/** Det LÅSTA fyra-värdes-verdiktet (paritet `MatchDimensionVerdict`). `NotAssessed`
 * = determinismen kan inte bedöma i v1 — aldrig ett påhittat Pass/Fail (§5-ärlighet). */
export const criterionVerdictSchema = z.enum([
  "Pass",
  "Warn",
  "Fail",
  "NotAssessed",
]);
export type CriterionVerdict = z.infer<typeof criterionVerdictSchema>;

export const rubricCategorySchema = z.enum([
  "Content",
  "Structure",
  "Language",
  "AtsParsability",
  "VisualQuality",
]);
export type RubricCategory = z.infer<typeof rubricCategorySchema>;

/** Sekundär, data-härledd bandetikett (ej en opak siffra — Goodhart-skydd). */
export const scoreBandLabelSchema = z.enum([
  "NotReady",
  "NeedsRework",
  "Competitive",
  "TopTier",
]);
export type ScoreBandLabel = z.infer<typeof scoreBandLabelSchema>;

/** Taggad transportform av evidensen: `TextSpan` (citerat span ur CV-texten,
 * redan pnr-redigerat vid motorns choke point) eller `Structural` (observation
 * om frånvaro/struktur). */
export const citedEvidenceDtoSchema = z.object({
  kind: z.enum(["TextSpan", "Structural"]),
  start: z.number().int().nullable(),
  length: z.number().int().nullable(),
  quote: z.string().nullable(),
  note: z.string().nullable(),
  observation: z.string().nullable(),
  /** `quote` är ett UTDRAG ur en längre textmassa, inte hela den citerade texten
   * (#1062 B2). Motorn skriver ALDRIG in "…" i citatet — två pinnade invarianter
   * backend-sidan kräver att citatet förblir ett verbatimt substräng av CV-texten —
   * så markören ritas här. `false` som default (fail-closed) när nyckeln saknas: en
   * äldre backend (deploy-skew) får hellre visa citatet omarkerat än att en klient
   * påstår att ett komplett citat är ett utdrag. */
  isExcerpt: z
    .boolean()
    .nullish()
    .transform((v) => v ?? false),
});
export type CitedEvidenceDto = z.infer<typeof citedEvidenceDtoSchema>;

/** The codes a NotAssessed verdict's reason is classed by (#2083); the review tags each Ej bedömt
 * row with its kind and never groups on the reason's free text. */
export const NOT_ASSESSED_KINDS = [
  "TextOnly",
  "InsufficientData",
  "NotInVersion",
  "RequiresJobAd",
  "BeyondLimit",
  "HeldAsFreeText",
] as const;
export type NotAssessedKind = (typeof NOT_ASSESSED_KINDS)[number];

function isNotAssessedKind(value: string): value is NotAssessedKind {
  return (NOT_ASSESSED_KINDS as readonly string[]).includes(value);
}

export const cvCriterionVerdictDtoSchema = z.object({
  criterionId: z.string(),
  /** Mänsklig svensk rubrik-rubrik (t.ex. "Mätbara resultat"), single source of
   * truth backend-sidan. Bär rad-rubriken i UI; `criterionId` ("A1") demoteras
   * till en dämpad sekundär referens (B.3). */
  name: z.string(),
  category: rubricCategorySchema,
  verdict: criterionVerdictSchema,
  evidence: z.array(citedEvidenceDtoSchema),
  notAssessedReason: z.string().nullable(),
  /** The class of `notAssessedReason` (#2083); null on an assessed verdict. Fail-closed: an older
   * backend omits the key and a code this client does not know maps to null, so the row shows its
   * reason without a tag instead of the whole review failing. */
  notAssessedKind: z
    .string()
    .nullish()
    .transform((v): NotAssessedKind | null => (v != null && isNotAssessedKind(v) ? v : null)),
  /** The rubric's "Godkänns när" clause (#2083). The server sends it only on a Fail or Warn verdict,
   * so a row shows it whenever it is present. */
  passCriterion: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  /** Den bevarade användarbeslut-overlayen på den KANONISKA granskningen (Fas 4b
   * PR-4, D2(e)): status-namnet ("Open"/"Resolved"/"Ignored") som användaren
   * registrerade, plus stale-stämpeln (ISO) när CV:t ändrats under ett Resolved-
   * beslut vars anmärkning fortfarande finns kvar ("markerad åtgärdad, finns kvar").
   * `null` på staging-granskningen och när inget (kvarvarande) beslut finns. Öppen
   * sträng (status-mängden speglas inte som en låst `z.enum` här — okänt värde
   * renderas neutralt i stället för att fälla hela granskningen). `nullish` +
   * transform: en äldre/staging-backend utelämnar nyckeln → normaliseras till null. */
  userStatus: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  userStatusStaleAt: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  /** Speglar kriteriets versionerade StyleOnly-rubrikflagga (Fas 4b PR-8.4, CTO-bind
   * Q1) så att granska-UI:t ärligt kan gate:a "Ignorera regeln (stilfråga)"-kontrollen
   * till enbart stilkriterier — samma mängd som backend upprätthåller (400
   * `FindingNotIgnorable` på övriga). `false` som default (fail-closed) när nyckeln
   * saknas: en äldre backend (deploy-skew) döljer hellre Ignorera-knappen än visar
   * den optimistiskt (§5 — aldrig ett erbjudande servern nekar). */
  isIgnorable: z
    .boolean()
    .nullish()
    .transform((v) => v ?? false),
});
export type CvCriterionVerdictDto = z.infer<typeof cvCriterionVerdictDtoSchema>;

export const cvReviewCategoryDtoSchema = z.object({
  category: rubricCategorySchema,
  passCount: z.number().int().nonnegative(),
  warnCount: z.number().int().nonnegative(),
  failCount: z.number().int().nonnegative(),
  notAssessedCount: z.number().int().nonnegative(),
  /** `null` när kategorin inte har ETT ENDA bedömt kriterium (#1062 B1) — ett
   * OBANDAT tillstånd, inte ett lågt. Nämnaren är tom, så varje etikett rubriken
   * erbjuder vore ett påstående om en mätning som aldrig gjordes, och bottenetiketten
   * läses dessutom som lägsta graden — precis det CLAUDE.md §5 förbjuder. `nullish` +
   * transform: en äldre backend utelämnar aldrig nyckeln, men en som gör det
   * normaliseras till "ingen bedömning" i stället för att fälla hela granskningen. */
  band: scoreBandLabelSchema
    .nullish()
    .transform((v) => v ?? null),
});
export type CvReviewCategoryDto = z.infer<typeof cvReviewCategoryDtoSchema>;

export const cvReviewDtoSchema = z.object({
  rubricVersion: z.string(),
  profile: renderProfileSchema,
  categories: z.array(cvReviewCategoryDtoSchema),
  verdicts: z.array(cvCriterionVerdictDtoSchema),
  criticalFails: z.array(cvCriterionVerdictDtoSchema),
  assessedCount: z.number().int().nonnegative(),
  totalCount: z.number().int().nonnegative(),
});
export type CvReviewDto = z.infer<typeof cvReviewDtoSchema>;

// --- CV-förbättra (F4-10, propose-and-approve) ------------------------------

/** Den LÅSTA mängden ändringstyper (paritet `ProposedChangeKind`). Strikt `z.enum`
 * → drift fail-loud:ar (DtoParseError → `kind: "error"`). `SectionReorder`/`PhotoStrip`
 * är "ej bedömt v1" (motorn emitterar dem ev. inte), men är legala wire-värden →
 * måste finnas med för forward-compat. */
export const proposedChangeKindSchema = z.enum([
  "ClicheReplacement",
  "WeakVerbUpgrade",
  "DateNormalization",
  "SectionReorder",
  "HeadingNormalization",
  "PersonnummerStrip",
  "PhotoStrip",
  "GpaStrip",
  "AtsSanitization",
]);
export type ProposedChangeKind = z.infer<typeof proposedChangeKindSchema>;

/** Den LÅSTA mängden strukturella transform-typer (paritet `StructuralTransformKind`).
 * Strikt `z.enum` (samma drift-fail-loud-motiv). Bär både `operation.kind` och
 * `provenance.transform`. */
export const structuralTransformKindSchema = z.enum([
  "ReformatDate",
  "NormalizeHeadingCase",
  "RemovePersonnummer",
  "RemovePhotoReference",
  "RemoveGpa",
  "StripNonStandardChars",
  "ReorderSection",
]);
export type StructuralTransformKind = z.infer<
  typeof structuralTransformKindSchema
>;

/** En före→efter-textändring (`null` när ändringen är en ren strukturell borttagning).
 * Öppna strängar (motorns redigerade CV-text — redan pnr-redigerad vid choke point). */
export const proposedReplacementDtoSchema = z.object({
  before: z.string(),
  after: z.string(),
});
export type ProposedReplacementDto = z.infer<
  typeof proposedReplacementDtoSchema
>;

/** En strukturell operation (`null` när ändringen är en ren textersättning). `target`
 * är ett öppet fält (sektion-/fält-referens). */
export const structuralOperationDtoSchema = z.object({
  kind: structuralTransformKindSchema,
  target: z.string(),
});
export type StructuralOperationDto = z.infer<
  typeof structuralOperationDtoSchema
>;

/** Taggad transportform av proveniensen: `KnowledgeBank` (kunskapsbank-källa +
 * version + key) eller `StructuralTransform` (deterministisk regel + transform-namn).
 * `kind` är låst; övriga fält är öppna strängar och nullable (bara delmängden för
 * respektive `kind` är satt). Detta är förklarbarhets-kontraktet. */
export const changeProvenanceDtoSchema = z.object({
  kind: z.enum(["KnowledgeBank", "StructuralTransform"]),
  source: z.string().nullable(),
  version: z.string().nullable(),
  key: z.string().nullable(),
  transform: structuralTransformKindSchema.nullable(),
});
export type ChangeProvenanceDto = z.infer<typeof changeProvenanceDtoSchema>;

/** Ett föreslaget förbättringsförslag med citerad evidens + proveniens. `evidence`
 * är ETT objekt (inte en array, till skillnad från granska-DTO:n). En ändring är
 * ANTINGEN ersättnings-baserad (`replacement` satt, `operation` null) ELLER
 * strukturell (`operation` satt, `replacement` null). Återanvänder
 * `citedEvidenceDtoSchema` + `rubricCategorySchema` verbatim. */
export const proposedChangeDtoSchema = z.object({
  targetId: z.string(),
  kind: proposedChangeKindSchema,
  category: rubricCategorySchema,
  criterionId: z.string().nullable(),
  evidence: citedEvidenceDtoSchema,
  replacement: proposedReplacementDtoSchema.nullable(),
  operation: structuralOperationDtoSchema.nullable(),
  rationale: z.string(),
  provenance: changeProvenanceDtoSchema,
});
export type ProposedChangeDto = z.infer<typeof proposedChangeDtoSchema>;

/** Resultatet av ett CV-förbättringspass (F4-10). Display-only i v1: varje förslag
 * visas read-only som vägledning — inget apply-endpoint, ingen tyst omskrivning
 * (CLAUDE.md §5). Ingen opak totalsumma (Goodhart) — bara per-kategori-räkning som
 * skanninfo. Versions-fälten bär determinismens proveniens. */
export const cvImprovementDtoSchema = z.object({
  clicheListVersion: z.string(),
  verbMappingVersion: z.string(),
  rubricVersion: z.string(),
  profile: renderProfileSchema,
  changes: z.array(proposedChangeDtoSchema),
});
export type CvImprovementDto = z.infer<typeof cvImprovementDtoSchema>;

/** Yrkesstyrda sektionsförslag för Slutför-guidens "Lägg till sektion" (8b.4a, ADR 0107).
 * MEDVETET utanför `cvImprovementDtoSchema`: ett sektionsförslag är ingen `ProposedChange`
 * — det har inget Before, inget After och ingen transform, alltså ingen diff. En egen
 * läs-slice, inte en ändring i förbättrings-pipelinen.
 *
 * `branschgrupp` är en STABIL slug (`it`/`vard`/`skola`/`ovriga`) — nyttolasten bär ingen
 * UI-etikett (paritet `cvTemplateCatalogDto`). `heading` är däremot INNEHÅLL, inte krom:
 * det är rubriken som skrivs IN i användarens CV, och backend garanterar att parsning-
 * lexikonet känner igen den (annars sväljs sektionens text vid nästa import, #815). Därför
 * kommer den från servern och inte från `messages/sv/`. */
export const sectionSuggestionDtoSchema = z.object({
  sectionId: z.string(),
  heading: z.string(),
  isStandard: z.boolean(),
});
export type SectionSuggestionDto = z.infer<typeof sectionSuggestionDtoSchema>;

/** `hasOccupationPreference` skiljer TVÅ tomma lägen som aldrig får slås ihop: `false` =
 * användaren har inte angett något yrke (visa generisk rad OCH fråga efter yrket); `true`
 * med `branschgrupp: "ovriga"` = hon HAR angett ett yrke, det landar bara i de 17 områden
 * som saknar egen regeltabell (62,1 %-majoriteten) — samma förslag, men fråga INTE igen. */
export const cvSectionSuggestionsDtoSchema = z.object({
  branschgrupp: z.string(),
  hasOccupationPreference: z.boolean(),
  rationale: z.string(),
  suggestions: z.array(sectionSuggestionDtoSchema),
});
export type CvSectionSuggestionsDto = z.infer<typeof cvSectionSuggestionsDtoSchema>;
