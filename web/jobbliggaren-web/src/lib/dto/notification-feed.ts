import { z } from "zod";
import { readableInstantSchema } from "@/lib/dto/_helpers";
import { notifiableMatchGradeSchema } from "@/lib/dto/me-matches";

/**
 * #1666 — Zod mirror of `GET /api/v1/me/notification-feed` (`NotificationFeedDto`). Validated at the
 * BFF boundary and parsed again by the bell, so a field the backend adds later never reaches the
 * browser until it is named here (allow-list). Instants stay strings (ADR 0020): a token in
 * `acknowledgedThrough` carries microseconds that a JS `Date` would round away, and "Markera alla
 * som lästa" sends it back unchanged.
 */

/**
 * Why a notification exists. `CompanyWatchCriterionAd` (a new ad from a company a Branschbevakning matches) is
 * known here before the API sends it (ADR 0175, ParallelChange): a tab that is open when the API starts sending
 * a kind this list does not name fails the whole parse, and its bell goes dark until it reloads.
 */
export const notificationFeedSourceKindSchema = z.enum(["Match", "FollowedCompanyAd", "CompanyWatchCriterionAd"]);
export type NotificationFeedSourceKind = z.infer<typeof notificationFeedSourceKindSchema>;

export const notificationFeedItemSchema = z.object({
  kind: notificationFeedSourceKindSchema,
  jobAdId: z.uuid(),
  title: z.string(),
  companyName: z.string(),
  occurredAt: readableInstantSchema,
  isUnread: z.boolean(),
  /** The stored match grade on a `Match` row; `null` on every other row. */
  grade: notifiableMatchGradeSchema.nullable(),
});
export type NotificationFeedItem = z.infer<typeof notificationFeedItemSchema>;

export const notificationFeedSourceSchema = z.object({
  kind: notificationFeedSourceKindSchema,
  /** Exact, or `null` when the source refused to count past its bound (ADR 0120): no number then. */
  unreadCount: z.number().int().nonnegative().nullable(),
  /** The token: the newest instant among rows new since the watermark, read in the bell or not, sent back to the source's read-through endpoint unchanged; `null` when nothing is new. */
  acknowledgedThrough: readableInstantSchema.nullable(),
});
export type NotificationFeedSource = z.infer<typeof notificationFeedSourceSchema>;

/**
 * #2402 — what reaches the bell, as the bell's own settings view shows it. Derived values only: no stamp and no
 * consent time ever reaches the browser. `matches` and `nonTopMatches` are `null` while the matching consent is off,
 * which is how the view knows to show neither switch, with no line about why. `nonTopMatches: true` means Bra match
 * and Stark match reach the bell, so the view's "Bara Toppmatch" is checked when it is `false`.
 */
export const notificationFeedSettingsSchema = z.object({
  enabled: z.boolean(),
  matches: z.boolean().nullable(),
  nonTopMatches: z.boolean().nullable(),
  followedCompanyAds: z.boolean(),
  companyWatchCriterionAds: z.boolean(),
});
export type NotificationFeedSettings = z.infer<typeof notificationFeedSettingsSchema>;

/**
 * `settings` is optional, and stays optional (ADR 0175 D9's reason, ParallelChange): an API that does not send it yet
 * gives today's bell, without the gear, rather than a bell that fails to parse every answer.
 */
export const notificationFeedSchema = z.object({
  items: z.array(notificationFeedItemSchema),
  sources: z.array(notificationFeedSourceSchema),
  settings: notificationFeedSettingsSchema.optional(),
});
export type NotificationFeed = z.infer<typeof notificationFeedSchema>;
