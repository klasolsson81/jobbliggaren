// "use client": filväljaren behöver lokal state (vald fil, namn, klient-validering,
// samtyckesdialogens state), en submit-handler som bygger FormData + fetch:ar BFF:en,
// och programmatisk navigation efter utfallet. Inget CV-PII passerar klienten — bara
// File-objektet (bytesen), CV-ETIKETTEN när användaren SJÄLV skrivit en (#1060 — aldrig
// kontonamnet, aldrig filnamnet; utelämnad genererar servern ett icke-PII-namn) och det
// returnerade, PII-fria utfallet (ids + count/kinds-fyndet, aldrig personnummer-värdet).
"use client";

import { useEffect, useId, useRef, useState, useTransition } from "react";
import { useRouter } from "next/navigation";
import { useTranslations } from "next-intl";
import { FileText, Upload } from "lucide-react";
import { BrandSpinner } from "@/components/brand/brand-spinner";
import { PersonnummerConsentDialog } from "@/components/resumes/personnummer-consent-dialog";
import type { UnreadPartsDto } from "@/lib/dto/parsed-resume";
import { isPdf, personnummerPlace } from "@/lib/resumes/personnummer-place";
import { hasUnreadParts } from "@/lib/resumes/unread-parts";

/** Paritet med BFF:ens + backendens golv (10 MiB). */
const MAX_UPLOAD_BYTES = 10 * 1024 * 1024;

const ACCEPTED_EXTENSIONS = [".pdf", ".docx"] as const;
const ACCEPTED_MIME_TYPES = [
  "application/pdf",
  "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
] as const;

/** `accept`-attributet: tillägg + MIME (filväljaren förfiltrerar; vi
 * validerar ändå själva eftersom `accept` inte är en garanti). */
const ACCEPT_ATTR = [...ACCEPTED_EXTENSIONS, ...ACCEPTED_MIME_TYPES].join(",");

/** Fel-tillstånd som en stabil nyckel — den svenska texten resolvas via next-intl
 * i komponenten (`resumes.upload.*`). Validerings-hjälparna nedan är rena (ingen
 * `t`-bindning), så de returnerar nyckeln, inte den färdiga strängen. */
type UploadErrorKey =
  | "errorWrongType"
  | "errorTooLarge"
  | "errorNoFile"
  | "errorGeneric"
  | "errorUnauthorized";

/**
 * Det sammansatta, PII-fria utfallet FE:t rutar på (speglar BFF:ens ImportOutcomeResponse —
 * CV-pivot 5c). `promoted` = CV:t skapades direkt (auto-promote). `pending` = parsen stannade
 * för granskning; `blockReason` bär VARFÖR (copy/telemetri, aldrig ruttning), och för
 * `PersonnummerPresent` bär `personnummerCount` samtyckesdialogens antal (aldrig ett råvärde).
 * `canStoreOriginal` is false for a file the server never stores, because it could not read all of it. `unread` names
 * the pages when it knows them (#2556).
 */
export type UploadOutcome =
  | {
      readonly kind: "promoted";
      readonly resumeId: string;
      readonly parsedResumeId: string;
      readonly isPdf?: boolean;
      readonly canStoreOriginal: boolean;
      readonly unread: UnreadPartsDto;
    }
  | {
      readonly kind: "pending";
      readonly parsedResumeId: string;
      readonly blockReason: string;
      readonly personnummerCount: number;
      readonly personnummerOutsideText?: boolean;
      readonly isPdf?: boolean;
      readonly canStoreOriginal: boolean;
      readonly unread: UnreadPartsDto;
    };

/** Smal läsning av BFF-svaret (`/api/cv/import`) via type-guards — vi litar
 * aldrig på okänd shape, men drar inte in zod i klientbunten. */
function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null;
}

/** Läser det sammansatta utfallet ur BFF-svaret. Returnerar null vid oväntad shape
 * (→ generisk fel-copy). Alla lästa fält är PII-fria. */
function readOutcome(body: unknown, fileName: string): UploadOutcome | null {
  if (!isRecord(body)) return null;
  const parsedResumeId =
    typeof body.parsedResumeId === "string" ? body.parsedResumeId : null;
  if (!parsedResumeId) return null;
  const file = {
    canStoreOriginal: body.canStoreOriginal !== false,
    unread: readUnread(body),
    isPdf: isPdf(fileName),
  };

  if (body.outcome === "Promoted" && typeof body.resumeId === "string") {
    return { kind: "promoted", resumeId: body.resumeId, parsedResumeId, ...file };
  }
  if (body.outcome === "LeftPending") {
    const pnr = isRecord(body.personnummer) ? body.personnummer : {};
    return {
      kind: "pending",
      parsedResumeId,
      blockReason: typeof body.blockReason === "string" ? body.blockReason : "",
      personnummerCount: typeof pnr.count === "number" ? pnr.count : 0,
      personnummerOutsideText: pnr.foundOutsideText === true,
      ...file,
    };
  }
  return null;
}

/** What the server could not read of the file (#2556). Anything unexpected counts as read. */
function readUnread(body: unknown): UnreadPartsDto {
  const unread = isRecord(body) && isRecord(body.unread) ? body.unread : {};
  return {
    pages: Array.isArray(unread.pages)
      ? unread.pages.filter((page): page is number => typeof page === "number")
      : [],
    hasOtherPart: unread.hasOtherPart === true,
  };
}

function readRetryAfter(body: unknown): number | null {
  if (
    isRecord(body) &&
    body.error === "rateLimited" &&
    typeof body.retryAfterSeconds === "number"
  ) {
    return body.retryAfterSeconds;
  }
  return null;
}

function readErrorMessage(body: unknown): string | null {
  if (
    isRecord(body) &&
    typeof body.error === "string" &&
    body.error !== "rateLimited" &&
    body.error !== "unauthorized" &&
    body.error !== "error"
  ) {
    return body.error;
  }
  return null;
}

function hasAcceptedExtension(fileName: string): boolean {
  const lower = fileName.toLowerCase();
  return ACCEPTED_EXTENSIONS.some((ext) => lower.endsWith(ext));
}

function isAcceptedFile(file: File): boolean {
  // MIME kan vara tom eller fel beroende på OS/webbläsare → tillägg räcker
  // som komplement. Backend är den auktoritativa magic-byte-grinden.
  const mimeOk =
    file.type === "" ||
    (ACCEPTED_MIME_TYPES as readonly string[]).includes(file.type);
  return hasAcceptedExtension(file.name) && mimeOk;
}

/** Klient-validering före upload. Returnerar en fel-nyckel eller null (texten
 * resolvas i komponenten via next-intl). */
function validateFile(file: File): UploadErrorKey | null {
  if (!isAcceptedFile(file)) return "errorWrongType";
  if (file.size > MAX_UPLOAD_BYTES) return "errorTooLarge";
  return null;
}

interface CvUploadFormProps {
  /**
   * ADR 0077 STEG 5 — om satt anropas denna med det sammansatta {@link UploadOutcome}:t
   * (och det valda filnamnet) i STÄLLET för programmatisk navigation. Låter en host-modal
   * stå kvar och styra nästa steg (welcome-modalen, match-setup-railen). Utelämnat =
   * default-navigation: `promoted` → `/cv/{resumeId}/granska`, `pending` →
   * `/cv/granska/{parsedResumeId}` (5a CTO-bind §3). Samtyckesvalet (personnummer) resolvas
   * ALLTID i formuläret först — värden får det slutliga utfallet efter användarens val.
   */
  readonly onUploaded?: (outcome: UploadOutcome, fileName?: string) => void;
  /**
   * Epik #526 polish (Klas rendered-verify 2026-07-03): starta uppladdningen
   * direkt när en giltig fil valts — inget extra "Ladda upp"-klick, och
   * submit-raden döljs. I detta läge visas inget namnfält (match-setup-railen
   * behöver ingen CV-etikett — servern genererar ett icke-PII-namn när fältet
   * saknas). Default false.
   */
  readonly autoUpload?: boolean;
  /**
   * Epik #526 polish: dölj formulärets egen hjälptext när VÄRDEN redan bär
   * instruktionen. Hjälptexten förblir describedby via sr-only. Default true.
   */
  readonly showHelp?: boolean;
}

export function CvUploadForm({
  onUploaded,
  autoUpload = false,
  showHelp = true,
}: CvUploadFormProps = {}) {
  const t = useTranslations("resumes.upload");
  const tPersonnummer = useTranslations("resumes.personnummer");
  const router = useRouter();
  const [isPending, startTransition] = useTransition();
  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [name, setName] = useState("");
  // Har användaren själv rört namnfältet? Enda grinden för om `name` skickas alls: ett
  // orört fält betyder "ingen människa döpte det här", och servern genererar då etiketten.
  const [nameTouched, setNameTouched] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // #1060 PR C (CTO-bind D1.4): a personnummer in the CV LABEL is refused server-side, and
  // the refusal belongs on the FIELD that caused it. Without this the user was navigated to
  // the review, which evaluates the label channel against the GENERATED default and so has
  // nothing to say about her name — a loop with no exit.
  const [nameError, setNameError] = useState<string | null>(null);

  // Samtyckesvalet (personnummer i filen): den fil + parse + antal som väntar på
  // användarens beslut om att LAGRA originalfilen (ADR 0114). `null` = ingen väntande fråga.
  const [consent, setConsent] = useState<{
    file: File;
    parsedResumeId: string;
    count: number;
    outsideText: boolean;
  } | null>(null);
  const [consentSaving, setConsentSaving] = useState(false);

  // The name input, so a label refusal can put focus where the fix is: this is the only error
  // in the form whose remedy is editing one specific text field.
  //
  // Keyed on the REMOUNT as well as on the error, and that is not defensive — the first
  // version keyed only on `nameError` and did nothing, which the test below caught. The form
  // lives in the `else` branch of `showSpinner`, so on the render where the error is set the
  // input is still unmounted and the ref is null; the effect fired against nothing and never
  // ran again, because `nameError` did not change when the field came back.
  const nameInputRef = useRef<HTMLInputElement>(null);

  const inputId = useId();
  const nameId = useId();
  const nameHintId = useId();
  const nameErrorId = useId();
  const helpId = useId();
  const errorId = useId();

  const describedBy = [helpId, error ? errorId : null]
    .filter(Boolean)
    .join(" ");

  // Slutligt utfall: värden styr (callback) eller vi navigerar (default-flödet).
  function resolveOutcome(outcome: UploadOutcome, fileName?: string) {
    if (onUploaded) {
      onUploaded(outcome, fileName);
      return;
    }
    router.push(
      outcome.kind === "promoted"
        ? `/cv/${outcome.resumeId}/granska`
        : `/cv/granska/${outcome.parsedResumeId}`,
    );
  }

  // `name` skickas ENDAST när användaren själv skrivit det. Fältet förifylls inte alls —
  // varken ur profilen eller ur filnamnet.
  //
  // Varför inte ur filnamnet: `File.name` här är RÅTT — maskeringen av personnummer i
  // filnamn sitter server-side i `ParsedResume.Create`. Föreslog vi det skulle "CV_811218-9876.pdf"
  // bli en NameOverride som handlerns etikett-scan fäller, och FE:t skulle öppna ADR 0114:s
  // juridiskt bärande samtyckesdialog på ett fynd serverns egen kroppsscan säger inte finns
  // ("Vi hittade 0 personnummer i filen"). Det skulle dessutom falsifiera den skrivna regeln
  // i `PersonnummerScanOutcome` att ett filnamns-fynd ALDRIG blockerar promote.
  //
  // Utelämnat fält ⇒ servern genererar ett icke-PII-namn ("Importerat CV {datum}").
  // Filnamnet är inte heller en serverkandidat: ADR 0096 D-B avvisade filnamnet för
  // `Resume` (PII-nära). Etikett-kanalen bär därmed BARA text en människa skrivit, och
  // handlerns scan får göra det den är rätt för: refusera en ANVÄNDARSKRIVEN etikett.
  function submittedName(): string {
    return nameTouched ? name.trim() : "";
  }

  async function postImport(
    file: File,
    acknowledged: boolean,
  ): Promise<{ status: number; body: unknown } | null> {
    const formData = new FormData();
    formData.append("file", file);
    const trimmedName = submittedName();
    if (trimmedName) formData.append("name", trimmedName);
    // Fail-closed: vi skickar flaggan ENDAST vid ett uttryckligt samtycke (aldrig som
    // default på varje uppladdning — ADR 0114 §D3).
    if (acknowledged) formData.append("personnummerAcknowledged", "true");

    let response: Response;
    try {
      response = await fetch("/api/cv/import", { method: "POST", body: formData });
    } catch {
      setError(t("errorGeneric"));
      return null;
    }

    let body: unknown = null;
    try {
      body = await response.json();
    } catch {
      body = null;
    }
    return { status: response.status, body };
  }

  /** Statusbaserad felhantering (401/429/övrigt). Returnerar true om ett fel hanterades. */
  function handleErrorStatus(status: number, body: unknown): boolean {
    if (status === 401) {
      setError(t("errorUnauthorized"));
      return true;
    }
    if (status === 429) {
      const retryAfter = readRetryAfter(body);
      setError(
        retryAfter !== null
          ? t("errorRateLimited", { seconds: retryAfter })
          : t("errorGeneric"),
      );
      return true;
    }
    if (status !== 200 && status !== 201) {
      setError(readErrorMessage(body) ?? t("errorGeneric"));
      return true;
    }
    return false;
  }

  async function uploadFile(file: File): Promise<void> {
    const result = await postImport(file, false);
    if (!result) return;
    if (handleErrorStatus(result.status, result.body)) return;

    const outcome = readOutcome(result.body, file.name);
    if (!outcome) {
      setError(t("errorGeneric"));
      return;
    }

    // A personnummer in the CV LABEL (#1060 PR C). The error belongs on the field, and we do NOT
    // navigate: the review evaluates the label channel against the generated default, so it can
    // say nothing about the name the user typed. The label is the cause only when one was sent;
    // with none sent the outcome routes to the review like any other pending one.
    if (
      outcome.kind === "pending" &&
      outcome.blockReason === "PersonnummerPresent" &&
      outcome.personnummerCount === 0 &&
      submittedName() !== ""
    ) {
      setNameError(t("namePersonnummer"));
      return;
    }

    // Personnummer i FILEN + inget samtycke ännu → res samtyckesdialogen (ADR 0114): ska
    // originalfilen LAGRAS? Ruttningen väntar tills användaren valt. Andra pending-skäl
    // (preambel, ej pålitlig parse, ofullständigt) rutar direkt till granskningen.
    //
    // Grinden läser `personnummerCount`, INTE bara orsaks-tokenen: samma token kan komma
    // från ett fynd i CV-ETIKETTEN, och då är serverns kroppsscan ren (count = 0). Att resa
    // en juridiskt bärande samtyckesdialog som säger "Vi hittade 0 personnummer i filen"
    // vore ett felrapporterat verdikt (§5) och ett samtycke inhämtat på fel premiss
    // (GDPR art. 7(2)) — dessutom skulle ja-svaret skapa en andra, överflödig parse.
    //
    // Not asked about a file the server does not store. The review page names the personnummer and
    // says that the file is not saved. A host says it beside the CV and reads the CV's proposals.
    // When none of the CV's text was read there are no proposals, so the form says so and stays.
    if (
      outcome.kind === "pending" &&
      outcome.blockReason === "PersonnummerPresent" &&
      outcome.personnummerCount > 0
    ) {
      if (!outcome.canStoreOriginal) {
        if (onUploaded && !hasUnreadParts(outcome.unread))
          setError(
            t("errorUnreadWithPersonnummer", { found: outcome.personnummerCount }) +
              (outcome.personnummerOutsideText
                ? ` ${personnummerPlace(tPersonnummer, outcome.personnummerCount, outcome.isPdf === true)}`
                : ""),
          );
        else resolveOutcome(outcome, file.name);
        return;
      }
      setConsent({
        file,
        parsedResumeId: outcome.parsedResumeId,
        count: outcome.personnummerCount,
        outsideText: outcome.personnummerOutsideText === true,
      });
      return;
    }

    resolveOutcome(outcome, file.name);
  }

  // Samtycke JA: lagra originalfilen (re-POST med flaggan, ADR 0114 §D3 — samma bytes,
  // serverns egen scan binder samtycket till fyndet), rutta sedan till granskningen med
  // den NYA parsen (re-POST:en skapar en ny parse; den första blir en föräldralös utkast
  // som TD-111-svepet städar — accepterad ADR 0114-vårta).
  function onConsentConfirm() {
    if (!consent) return;
    const file = consent.file;
    setConsentSaving(true);
    startTransition(async () => {
      // Samma namnkälla som första försöket (`nameTouched ? name : inget`) — CV:t får
      // inte byta namn beroende på om användaren sa ja eller nej till att lagra filen.
      const result = await postImport(file, true);
      setConsentSaving(false);
      setConsent(null);
      if (!result) return;
      if (handleErrorStatus(result.status, result.body)) return;
      const outcome = readOutcome(result.body, file.name);
      if (!outcome) {
        setError(t("errorGeneric"));
        return;
      }
      resolveOutcome(outcome, file.name);
    });
  }

  // Samtycke NEJ: lagra INTE originalfilen. Gå ändå vidare till granskningen med den
  // (redan skapade) pending-parsen så att användaren kan ta bort personnumret där.
  function onConsentDecline() {
    if (!consent) return;
    const { parsedResumeId, count, outsideText } = consent;
    const inPdf = isPdf(consent.file.name);
    // The question is asked only about a file that was read whole.
    const file = { canStoreOriginal: true, unread: { pages: [], hasOtherPart: false } };
    setConsent(null);
    resolveOutcome(
      {
        kind: "pending",
        parsedResumeId,
        blockReason: "PersonnummerPresent",
        personnummerCount: count,
        personnummerOutsideText: outsideText,
        isPdf: inPdf,
        ...file,
      },
      undefined,
    );
  }

  function handleFileChange(event: React.ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0] ?? null;
    if (!file) {
      setSelectedFile(null);
      setError(null);
      return;
    }
    const validationError = validateFile(file);
    setError(validationError ? t(validationError) : null);
    setSelectedFile(validationError ? null : file);

    // Nollställ input-värdet så att SAMMA fil kan väljas om (change fyrar inte
    // på oförändrat värde) — utan detta blir en same-file-retry efter t.ex. 429
    // tyst död i auto-läget. UI:t läser `selectedFile`-staten, aldrig input-värdet.
    event.target.value = "";

    // Epik #526 polish: auto-upload — giltig fil valdes → ladda upp direkt.
    if (autoUpload && !validationError && !isPending) {
      startTransition(async () => {
        await uploadFile(file);
      });
    }
  }

  function handleSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (isPending) return;

    if (!selectedFile) {
      setError(t("errorNoFile"));
      return;
    }
    const validationError = validateFile(selectedFile);
    if (validationError) {
      setError(t(validationError));
      return;
    }

    setError(null);
    startTransition(async () => {
      await uploadFile(selectedFile);
    });
  }

  // Spinnern tar huvudytan under laddning MEN inte medan samtyckesdialogen väntar på
  // ett beslut (då bär dialogen statusen och formuläret ska stå kvar bakom scrimen).
  const showSpinner = isPending && consent === null;

  useEffect(() => {
    // The consent dialog owns focus while it is open, and it can be raised on a LATER attempt
    // while `nameError` is still set (it only clears on edit): name refused, user picks a
    // different file that does carry a personnummer, submits without touching the name. That
    // commit flips showSpinner true→false with `consent` non-null, and without this guard the
    // effect would pull focus out of a modal whose consent is legally load-bearing (ADR 0114).
    if (nameError !== null && !showSpinner && consent === null) {
      nameInputRef.current?.focus();
    }
  }, [nameError, showSpinner, consent]);

  return (
    <>
      <form onSubmit={handleSubmit} className="jp-cvupload" noValidate>
        {showSpinner ? (
          <div className="jp-cvupload__pending" role="status" aria-live="polite">
            <BrandSpinner size={48} label={t("pendingLabel")} />
            <p className="jp-cvupload__pending-text" aria-hidden="true">
              {t("pendingText")}
            </p>
          </div>
        ) : (
          <>
            {/* CV-namn = CV:ts ETIKETT (#1060), inte personens namn. Endast i
                tvåstegsläget. Rent fält utan placeholder; lämnas det tomt genererar
                servern ett icke-PII-namn (hinten säger vilket). Systemets
                .jp-field-primitiv bär label/input/hint-stacken — inte
                .jp-cvupload__field, vars enda deklaration (`position: relative`) finns
                för den absolutpositionerade filväljaren och är betydelselös här. */}
            {!autoUpload && (
              <div className="jp-field">
                <label htmlFor={nameId} className="jp-label">
                  {t("nameLabel")}
                </label>
                <input
                  id={nameId}
                  ref={nameInputRef}
                  // INTE name="name": attributet är dött här (FormData byggs
                  // programmatiskt, aldrig ur formuläret) men är en primär signal till
                  // webbläsarens autofyll-klassificering, som kan köra över
                  // autocomplete="off" på fält den tror är personnamn.
                  name="cvLabel"
                  type="text"
                  className="jp-input"
                  value={name}
                  onChange={(event) => {
                    setName(event.target.value);
                    setNameTouched(true);
                    setNameError(null);
                  }}
                  aria-invalid={nameError !== null}
                  aria-describedby={
                    nameError !== null ? `${nameHintId} ${nameErrorId}` : nameHintId
                  }
                  // INTE autoComplete="name" (#1060): fältet är CV:ts ETIKETT, inte ett
                  // personnamn. Med "name" erbjuder webbläsarens autofyll kontoinnehavarens
                  // namn — och skriver därmed in personuppgiften i den okrypterade kolumn
                  // ändringen finns till för att hålla fri från den. Risken ÖKADE av att
                  // fältet numera startar tomt. Token:et vore dessutom falskt deklarerat
                  // mot WCAG 1.3.5 (fältets syfte är inte "name").
                  autoComplete="off"
                  maxLength={200}
                />
                <p id={nameHintId} className="jp-cvupload__help">
                  {t("nameHint")}
                </p>
                {nameError !== null && (
                  <p id={nameErrorId} role="alert" className="text-body-sm text-danger-700">
                    {nameError}
                  </p>
                )}
              </div>
            )}

            <div className="jp-cvupload__field">
              <label htmlFor={inputId} className="jp-cvupload__drop">
                <span className="jp-cvupload__drop-icon" aria-hidden="true">
                  {selectedFile ? <FileText size={22} /> : <Upload size={22} />}
                </span>
                <span className="jp-cvupload__drop-text">
                  {selectedFile ? selectedFile.name : t("dropText")}
                </span>
                <span className="jp-cvupload__drop-hint">{t("dropHint")}</span>
              </label>
              <input
                id={inputId}
                name="file"
                type="file"
                accept={ACCEPT_ATTR}
                className="jp-cvupload__input"
                onChange={handleFileChange}
                aria-describedby={describedBy || undefined}
                aria-invalid={error ? true : undefined}
              />
            </div>

            {/* showHelp=false → sr-only: describedby-kedjan består (SR hör
                instruktionen) men den synliga dubbletten mot värdens brödtext försvinner. */}
            <p id={helpId} className={showHelp ? "jp-cvupload__help" : "sr-only"}>
              {t("help")}
            </p>

            {error && (
              <p id={errorId} role="alert" className="jp-cvupload__error">
                {error}
              </p>
            )}

            {/* Auto-upload-läget har ingen submit-rad: uppladdningen startar vid filval. */}
            {!autoUpload && (
              <div className="jp-cvupload__actions">
                <button
                  type="submit"
                  className="jp-btn jp-btn--primary"
                  disabled={!selectedFile}
                >
                  {t("submit")}
                </button>
              </div>
            )}
          </>
        )}
      </form>

      <PersonnummerConsentDialog
        open={consent !== null}
        count={consent?.count ?? 0}
        outsideText={consent?.outsideText ?? false}
        isPdf={isPdf(consent?.file.name ?? "")}
        saving={consentSaving}
        onConfirm={onConsentConfirm}
        onDecline={onConsentDecline}
      />
    </>
  );
}
