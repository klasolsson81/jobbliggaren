"use server";

import { getTranslations } from "next-intl/server";
import { z } from "zod";
import type { ActionResult } from "@/lib/actions/_action-result";
import type { ApiResult } from "@/lib/dto/_helpers";
import {
  dismissNotification,
  dismissNotificationsThrough,
  markNotificationRead,
  markNotificationsReadThrough,
  updateNotificationFeed,
  updateNotificationFeedNonTopMatches,
} from "@/lib/api/notification-feed";
import { notificationFeedSourceKindSchema, type NotificationFeedSourceKind } from "@/lib/dto/notification-feed";

/** A token as the API writes a `DateTimeOffset`; anything else never reaches the backend. */
const tokenSchema = z.iso.datetime({ offset: true });

/** A Server Action is a public endpoint: exactly a source and an ad id, nothing else (the read mark and the X share it). */
const rowActionSchema = z.strictObject({
  kind: notificationFeedSourceKindSchema,
  jobAdId: z.uuid(),
});

/**
 * #2130 — a click on one notification in the bell: marks that row read, in the bell and nowhere else. The
 * write sets the bell's own flag; it moves no watermark, so Översikt, `/matchningar` and
 * `/foretag/bevakade/nya` keep their numbers (Klas 2026-10-11). The API answers 204 whether or not the row
 * exists, so the outcome says nothing about anyone's rows.
 *
 * Fired WITHOUT waiting from a click that also opens the ad, often as the intercepted job modal. It does no
 * re-rendering work (`revalidatePath`, `refresh`, `updateTag`, a cookie write, `redirect`) and returns only its
 * own value. Measured 2026-10-12 (`tests/job-modal/notifications-bell.spec.ts`): the modal opens at once and
 * stays mounted while the answer is held 0 and 5 000 ms, and the write lands. Next dispatches actions one at a time.
 */
export async function markNotificationReadAction(input: {
  kind: string;
  jobAdId: string;
}): Promise<ActionResult> {
  const t = await getTranslations("common.notifications");
  const parsed = rowActionSchema.safeParse(input);
  if (!parsed.success) return { success: false, error: t("markReadFailed") };

  const result = await markNotificationRead(parsed.data.kind, parsed.data.jobAdId);
  return result.kind === "ok" ? { success: true } : { success: false, error: t("markReadFailed") };
}

/**
 * #2151 — the X on one notification in the bell: takes that notification out of the bell, and out of nothing else.
 * It sets the bell's own flags; it moves no watermark and deletes nothing, so Översikt, `/matchningar` and
 * `/foretag/bevakade/nya` keep their rows and numbers (Klas 2026-10-11, 2026-10-12). The API answers 204 whether or
 * not the row exists, so the outcome says nothing about anyone's rows.
 *
 * Fired WITHOUT waiting, like `markNotificationReadAction`: it does no re-rendering work (`revalidatePath`, `refresh`,
 * `updateTag`, a cookie write, `redirect`) and returns only its own value. A click on the X triggers it and nothing
 * else: never a render, an effect, a hover or a focus.
 */
export async function dismissNotificationAction(input: {
  kind: string;
  jobAdId: string;
}): Promise<ActionResult> {
  const t = await getTranslations("common.notifications");
  const parsed = rowActionSchema.safeParse(input);
  if (!parsed.success) return { success: false, error: t("dismissFailed") };

  const result = await dismissNotification(parsed.data.kind, parsed.data.jobAdId);
  return result.kind === "ok" ? { success: true } : { success: false, error: t("dismissFailed") };
}

/**
 * #1666, #2130 — "Markera alla som lästa" in the bell: marks each source's whole counted set read, with the
 * token the feed returned for it, through that source's own bell endpoint. An explicit act over a number
 * the user has seen. Since #2130 it writes only the bell's flags: it no longer acknowledges the sources'
 * `/seen` watermarks, so it no longer clears Översikt's count or the lists' "new" marks (Klas 2026-10-11).
 *
 * The token is sent as the original string: the API stores microseconds and a JS `Date` keeps
 * milliseconds, so a re-serialised token would land just below its own row and the badge would never
 * reach zero. A null or malformed token sends nothing for that source.
 *
 * Runs on a click only. The calls are sequential and independent: one may succeed while another
 * fails, and the bell fetches the feed again afterwards, so it shows what actually happened.
 */
export async function markAllNotificationsReadAction(tokens: {
  match: string | null;
  followedCompanyAd: string | null;
  companyWatchCriterionAd: string | null;
}): Promise<ActionResult> {
  const t = await getTranslations("common.notifications");
  const sends = [
    { kind: "Match", token: tokens.match },
    { kind: "FollowedCompanyAd", token: tokens.followedCompanyAd },
    { kind: "CompanyWatchCriterionAd", token: tokens.companyWatchCriterionAd },
  ] as const;

  let failed = false;
  for (const { kind, token } of sends) {
    if (token === null) continue;
    if (!tokenSchema.safeParse(token).success) {
      failed = true;
      continue;
    }
    const result = await markNotificationsReadThrough(kind, token);
    if (result.kind !== "ok") failed = true;
  }

  return failed ? { success: false, error: t("markReadFailed") } : { success: true };
}

/** "Rensa alla"'s input: a key per source the bell listed, its token or `null`. An absent key sends nothing for that source. */
const dismissAllSchema = z.strictObject({
  match: tokenSchema.nullable().optional(),
  followedCompanyAd: tokenSchema.nullable().optional(),
  companyWatchCriterionAd: tokenSchema.nullable().optional(),
});

/**
 * #2402 — "Rensa alla" in the bell, after its inline confirm: takes every notification the bell can list, beyond the 20
 * it shows, out of the bell, one POST per source the bell listed, each bounded by that source's token. A `null` token is
 * sent as `null` (the API bounds the clear by its own watermark then). It sets the bell's own flags and deletes nothing,
 * so Översikt, `/matchningar` and the lists keep their rows and numbers.
 *
 * The bell's confirm button is its only caller (security V39): never a render, an effect, a timer or a switch. Like
 * "Markera alla som lästa" it does no re-rendering work, the calls are sequential and independent, and the bell reads
 * the feed again afterwards so it shows what actually happened. A malformed input sends nothing; a 429 stops the rest,
 * because they share one bucket.
 */
export async function dismissAllNotificationsAction(tokens: {
  match?: string | null;
  followedCompanyAd?: string | null;
  companyWatchCriterionAd?: string | null;
}): Promise<ActionResult> {
  const t = await getTranslations("common.notifications");
  const parsed = dismissAllSchema.safeParse(tokens);
  if (!parsed.success) return { success: false, error: t("clearFailed") };

  const sends: ReadonlyArray<{ kind: NotificationFeedSourceKind; token: string | null | undefined }> = [
    { kind: "Match", token: parsed.data.match },
    { kind: "FollowedCompanyAd", token: parsed.data.followedCompanyAd },
    { kind: "CompanyWatchCriterionAd", token: parsed.data.companyWatchCriterionAd },
  ];

  let failed = false;
  for (const { kind, token } of sends) {
    if (token === undefined) continue;
    const result = await dismissNotificationsThrough(kind, token);
    if (result.kind === "rateLimited") return { success: false, error: t("clearTooManyAttempts") };
    if (result.kind !== "ok") failed = true;
  }

  return failed ? { success: false, error: t("clearFailed") } : { success: true };
}

/** A Server Action is a public endpoint: exactly `{ enabled }`, nothing else. */
const bellSettingSchema = z.strictObject({ enabled: z.boolean() });

/**
 * #2402 — "Visa notiser" in the bell's settings view: whether the bell shows anything at all. A delivery choice, never a
 * consent, and it writes only its own key. Turning it on first marks what arrived while it was off as read in the bell,
 * on the API's side, so nothing from that period floods the badge.
 *
 * It does no re-rendering work (`revalidatePath`, `refresh`): the control sits in the shell's bell, which reads the feed
 * again itself. Its failures read as the background-match settings' copy.
 */
export async function updateNotificationFeedAction(input: { enabled: boolean }): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const parsed = bellSettingSchema.safeParse(input);
  if (!parsed.success) return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  return bellSettingOutcome(await updateNotificationFeed(parsed.data.enabled), ts);
}

/**
 * #2402 — the bell's "Bara Toppmatch", sent as what reaches the bell: `enabled: true` lets Bra match and Stark match
 * through, `false` keeps only Toppmatch. Same rules as `updateNotificationFeedAction`.
 */
export async function updateNotificationFeedNonTopMatchesAction(input: { enabled: boolean }): Promise<ActionResult> {
  const ts = await getTranslations("settings");
  const parsed = bellSettingSchema.safeParse(input);
  if (!parsed.success) return { success: false, error: ts("backgroundMatch.errors.invalidInput") };
  return bellSettingOutcome(await updateNotificationFeedNonTopMatches(parsed.data.enabled), ts);
}

function bellSettingOutcome(
  result: ApiResult<void>,
  ts: Awaited<ReturnType<typeof getTranslations<"settings">>>,
): ActionResult {
  switch (result.kind) {
    case "ok":
      return { success: true };
    case "unauthorized":
      return { success: false, error: ts("backgroundMatch.errors.notLoggedIn") };
    case "rateLimited":
      return { success: false, error: ts("backgroundMatch.errors.tooManyAttempts") };
    default:
      return { success: false, error: ts("backgroundMatch.errors.saveFailed") };
  }
}
