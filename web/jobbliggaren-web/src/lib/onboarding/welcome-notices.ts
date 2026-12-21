import type { ActionResult } from "@/lib/actions/_action-result";
import type { DigestCadence, JobSeekerProfileDto } from "@/lib/dto/me";

/**
 * The welcome guide's Notiser step: what it shows, and what its save writes (#2404, ADR 0204).
 *
 * The step edits five settings and writes each through its own existing server action, one PUT per
 * control (ADR 0164 D5). A control is written only when it is shown and its draft differs from the
 * value read when the guide opened, so an untouched control never resets a value another tab changed
 * (ADR 0146), and the consent is written only after the user moved its own switch.
 */
export interface NoticeSettings {
  /** Background-match consent, row 7 of ADR 0144 D4. */
  readonly matchConsent: boolean;
  /** The e-mail master pause, `true` = on (ADR 0164). */
  readonly mail: boolean;
  readonly topMatchMail: boolean;
  readonly summaryMail: boolean;
  readonly cadence: DigestCadence;
}

/**
 * The saved settings the guide opens with. `followMailConsent` (row 8) is read only to seed the
 * master switch, and it sits outside `NoticeSettings` so that no plan can ever write it.
 */
export interface PersistedNotices {
  readonly settings: NoticeSettings;
  readonly followMailConsent: boolean;
}

export type NoticeControl = keyof NoticeSettings;

/** One write, typed by its control. */
export type NoticeWrite = {
  readonly [K in NoticeControl]: { readonly control: K; readonly value: NoticeSettings[K] };
}[NoticeControl];

/** The order the save writes in: the pauses, then the cadence, and the consent last. */
export const NOTICE_WRITE_ORDER = [
  "mail",
  "topMatchMail",
  "summaryMail",
  "cadence",
  "matchConsent",
] as const satisfies ReadonlyArray<NoticeControl>;

export function persistedNoticesFromProfile(
  profile: Pick<
    JobSeekerProfileDto,
    | "backgroundMatchNotificationsEnabled"
    | "notificationMailConsentEnabled"
    | "topMatchMailEnabled"
    | "matchSummaryMailEnabled"
    | "digestCadence"
    | "followedCompanyNotificationsEnabled"
  >,
): PersistedNotices {
  return {
    settings: {
      matchConsent: profile.backgroundMatchNotificationsEnabled,
      mail: profile.notificationMailConsentEnabled,
      topMatchMail: profile.topMatchMailEnabled,
      summaryMail: profile.matchSummaryMailEnabled,
      cadence: profile.digestCadence,
    },
    followMailConsent: profile.followedCompanyNotificationsEnabled,
  };
}

/**
 * The draft the step opens with: the saved values, except that the master switch starts off while it
 * governs no mail yet. That is every new user. A user with either consent on sees the saved master,
 * so switching the match consent on never writes a pause over mails the user already gets.
 */
export function seedNoticeDraft({ settings, followMailConsent }: PersistedNotices): NoticeSettings {
  return {
    ...settings,
    mail: settings.matchConsent || followMailConsent ? settings.mail : false,
  };
}

/** Which controls the step renders. The save reads the same answer, so it writes only what is shown. */
export function noticeVisibility(draft: NoticeSettings): Readonly<Record<NoticeControl, boolean>> {
  const mailShown = draft.matchConsent;
  const typesShown = mailShown && draft.mail;
  return {
    matchConsent: true,
    mail: mailShown,
    topMatchMail: typesShown,
    summaryMail: typesShown,
    cadence: typesShown && draft.summaryMail,
  };
}

/** The writes a save makes, in `NOTICE_WRITE_ORDER`: each shown control whose draft differs. */
export function planNoticeWrites(
  draft: NoticeSettings,
  baseline: NoticeSettings,
): ReadonlyArray<NoticeWrite> {
  const shown = noticeVisibility(draft);
  return NOTICE_WRITE_ORDER.filter(
    (control) => shown[control] && draft[control] !== baseline[control],
  ).map((control) => writeFor(control, draft));
}

function writeFor(control: NoticeControl, draft: NoticeSettings): NoticeWrite {
  switch (control) {
    case "matchConsent":
    case "mail":
    case "topMatchMail":
    case "summaryMail":
      return { control, value: draft[control] };
    case "cadence":
      return { control, value: draft.cadence };
  }
}

export interface NoticeRun {
  readonly confirmed: ReadonlyArray<NoticeWrite>;
  /** The first refused write and the action's own message, or null when every write was confirmed. */
  readonly refused: { readonly write: NoticeWrite; readonly error: string } | null;
}

/** Sends the plan one write at a time and stops at the first refusal, so the consent is never sent after one. */
export async function runNoticeWrites(
  plan: ReadonlyArray<NoticeWrite>,
  send: (write: NoticeWrite) => Promise<ActionResult>,
): Promise<NoticeRun> {
  const confirmed: NoticeWrite[] = [];
  for (const write of plan) {
    const result = await send(write);
    if (!result.success) {
      return { confirmed, refused: { write, error: result.error } };
    }
    confirmed.push(write);
  }
  return { confirmed, refused: null };
}

/** The baseline after a run: only the session's own confirmed writes move it. */
export function advanceBaseline(
  baseline: NoticeSettings,
  confirmed: ReadonlyArray<NoticeWrite>,
): NoticeSettings {
  return confirmed.reduce<NoticeSettings>(
    (next, write) => ({ ...next, [write.control]: write.value }),
    baseline,
  );
}
