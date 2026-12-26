import type { ActionResult } from "@/lib/actions/_action-result";
import { assertNever } from "@/lib/dto/_helpers";
import type { DigestCadence, JobSeekerProfileDto } from "@/lib/dto/me";

/**
 * The welcome guide's matching and e-mail step: what it shows, and what the guide's save writes and
 * in what order (#2404, ADR 0204).
 *
 * The step asks for two consents, and neither is ever derived from the other. A control is written
 * only when it is shown and its draft differs from the ledger, so an untouched control never resets
 * a value another tab changed (ADR 0146).
 */
export interface NoticeSettings {
  /** The background-match consent, row 7 of ADR 0144 D4. */
  readonly matchConsent: boolean;
  /** The e-mail consent, row 21 of ADR 0144 D4. */
  readonly mailConsent: boolean;
  readonly topMatchMail: boolean;
  readonly summaryMail: boolean;
  readonly cadence: DigestCadence;
}

export type NoticeControl = keyof NoticeSettings;

/** The step's order. The chips, the alert and the plan read it. */
export const NOTICE_CONTROLS = [
  "matchConsent",
  "mailConsent",
  "topMatchMail",
  "summaryMail",
  "cadence",
] as const satisfies ReadonlyArray<NoticeControl>;

/** Each control's name, as a key in the `settings` namespace: one name on every surface. */
export const NOTICE_LABEL_KEY = {
  matchConsent: "backgroundMatch.toggleLabel",
  mailConsent: "notificationMailConsent.toggleLabel",
  topMatchMail: "backgroundMatch.topMatchLabel",
  summaryMail: "backgroundMatch.summaryLabel",
  cadence: "backgroundMatch.cadenceLabel",
} as const satisfies Record<NoticeControl, string>;

export const CADENCE_LABEL_KEY = {
  Daily: "backgroundMatch.cadenceDaily",
  Weekly: "backgroundMatch.cadenceWeekly",
} as const satisfies Record<DigestCadence, string>;

/**
 * The saved settings the guide opens with. `otherReportMail` (row 8 or row 22) decides only whether the
 * cadence hint shows, and it sits outside `NoticeSettings` so that no plan can write it.
 */
export interface PersistedNotices {
  readonly settings: NoticeSettings;
  readonly otherReportMail: boolean;
}

export function persistedNoticesFromProfile(
  profile: Pick<
    JobSeekerProfileDto,
    | "backgroundMatchNotificationsEnabled"
    | "notificationMailConsentEnabled"
    | "topMatchMailEnabled"
    | "matchSummaryMailEnabled"
    | "digestCadence"
    | "followedCompanyNotificationsEnabled"
    | "criterionAdMailConsentEnabled"
  >,
): PersistedNotices {
  return {
    settings: {
      matchConsent: profile.backgroundMatchNotificationsEnabled,
      mailConsent: profile.notificationMailConsentEnabled,
      topMatchMail: profile.topMatchMailEnabled,
      summaryMail: profile.matchSummaryMailEnabled,
      cadence: profile.digestCadence,
    },
    otherReportMail: profile.followedCompanyNotificationsEnabled || profile.criterionAdMailConsentEnabled,
  };
}

/** The consents are literally `true`: a condition on either does not compile. */
export type NoticeVisibility = {
  readonly matchConsent: true;
  readonly mailConsent: true;
} & Readonly<Record<Exclude<NoticeControl, "matchConsent" | "mailConsent">, boolean>>;

/** Which controls the step renders. Granska and the plan read the same answer. */
export function noticeVisibility(draft: NoticeSettings): NoticeVisibility {
  const matchMails = draft.matchConsent && draft.mailConsent;
  return {
    matchConsent: true,
    mailConsent: true,
    topMatchMail: matchMails,
    summaryMail: matchMails,
    cadence: matchMails && draft.summaryMail,
  };
}

/** One notice write, typed by its control. */
export type NoticeWrite = {
  readonly [K in NoticeControl]: { readonly control: K; readonly value: NoticeSettings[K] };
}[NoticeControl];

/** One write of the guide's save. The preferences go as one, identified by their serialised payload. */
export type SaveWrite = NoticeWrite | { readonly control: "preferences"; readonly value: string };

export type SaveControl = SaveWrite["control"];

const PHASES = ["withdraw", "setting", "grant"] as const;

/** Where a write goes in the save. A withdrawal is told from a grant by its own value. */
function phaseOf(write: SaveWrite): (typeof PHASES)[number] {
  switch (write.control) {
    case "matchConsent":
    case "mailConsent":
      return write.value ? "grant" : "withdraw";
    case "preferences":
    case "topMatchMail":
    case "summaryMail":
    case "cadence":
      return "setting";
    default:
      return assertNever(write);
  }
}

/**
 * What the save knows is stored. It starts as the snapshot the guide opened with, and only this
 * opening's own attempts move it, never a later read (ADR 0146). `null` is an attempt whose outcome
 * is unknown: it equals no draft, so the control is written again even if the user moved it back.
 */
export interface SaveLedger {
  readonly notices: { readonly [K in NoticeControl]: NoticeSettings[K] | null };
  /** The serialised payload last confirmed, or `null` when none is. */
  readonly preferences: string | null;
}

export function openLedger(notices: NoticeSettings): SaveLedger {
  return { notices, preferences: null };
}

/** The writes a save makes, in the order they are sent: withdrawals, then settings, then grants. */
export function planSave(
  draft: NoticeSettings,
  preferences: string,
  ledger: SaveLedger,
): ReadonlyArray<SaveWrite> {
  const shown = noticeVisibility(draft);
  const writes: ReadonlyArray<SaveWrite> = [
    ...(preferences === ledger.preferences
      ? []
      : [{ control: "preferences" as const, value: preferences }]),
    ...NOTICE_CONTROLS.filter(
      (control) => shown[control] && draft[control] !== ledger.notices[control],
    ).map((control) => noticeWrite(control, draft)),
  ];
  return PHASES.flatMap((phase) => writes.filter((write) => phaseOf(write) === phase));
}

function noticeWrite(control: NoticeControl, draft: NoticeSettings): NoticeWrite {
  return control === "cadence"
    ? { control, value: draft.cadence }
    : { control, value: draft[control] };
}

export type WriteOutcome =
  | { readonly write: SaveWrite; readonly kind: "confirmed" }
  | { readonly write: SaveWrite; readonly kind: "refused"; readonly error: string }
  | { readonly write: SaveWrite; readonly kind: "threw"; readonly cause: unknown }
  | { readonly write: SaveWrite; readonly kind: "notSent" };

/**
 * Sends the plan one write at a time and returns one outcome per write. A withdrawal is always
 * attempted (Art. 7(3)). Every other write is sent only when everything before it is confirmed, so
 * no grant follows a write that did not land.
 */
export async function runSave(
  plan: ReadonlyArray<SaveWrite>,
  send: (write: SaveWrite) => Promise<ActionResult>,
): Promise<ReadonlyArray<WriteOutcome>> {
  const run: WriteOutcome[] = [];
  let blocked = false;
  for (const write of plan) {
    if (blocked && phaseOf(write) !== "withdraw") {
      run.push({ write, kind: "notSent" });
      continue;
    }
    const outcome = await attempt(write, send);
    if (outcome.kind !== "confirmed") blocked = true;
    run.push(outcome);
  }
  return run;
}

async function attempt(
  write: SaveWrite,
  send: (write: SaveWrite) => Promise<ActionResult>,
): Promise<WriteOutcome> {
  try {
    const result = await send(write);
    return result.success
      ? { write, kind: "confirmed" }
      : { write, kind: "refused", error: result.error };
  } catch (cause) {
    return { write, kind: "threw", cause };
  }
}

/** The ledger after a run. A write that was never sent leaves it as it was. */
export function settle(ledger: SaveLedger, run: ReadonlyArray<WriteOutcome>): SaveLedger {
  return run.reduce<SaveLedger>((next, { write, kind }) => {
    if (kind === "notSent") return next;
    const confirmed = kind === "confirmed";
    return write.control === "preferences"
      ? { ...next, preferences: confirmed ? write.value : null }
      : {
          ...next,
          notices: { ...next.notices, [write.control]: confirmed ? write.value : null },
        };
  }, ledger);
}

/** What the alert says after a save that was not confirmed whole. */
export interface SaveFailure {
  /** The first unconfirmed attempt's own message, or `null` when that attempt threw. */
  readonly error: string | null;
  /** Every planned write that is not confirmed, sent or not, in Granska's order. */
  readonly unconfirmed: ReadonlyArray<SaveControl>;
}

export function failureOf(run: ReadonlyArray<WriteOutcome>): SaveFailure | null {
  const first = run.find((outcome) => outcome.kind !== "confirmed");
  if (first === undefined) return null;
  const open = new Set(
    run.filter((outcome) => outcome.kind !== "confirmed").map((outcome) => outcome.write.control),
  );
  return {
    error: first.kind === "refused" ? first.error : null,
    unconfirmed: (["preferences", ...NOTICE_CONTROLS] as const).filter((control) =>
      open.has(control),
    ),
  };
}
