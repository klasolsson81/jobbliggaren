import "server-only";

import { cache } from "react";
import { getSessionId } from "@/lib/auth/session";
import { authedFetch } from "@/lib/http/authed-fetch";
import {
  jobSeekerProfileSchema,
  type DigestCadence,
  type JobSeekerProfileDto,
} from "@/lib/dto/me";
import {
  parseRetryAfter,
  responseToResult,
  type ApiResult,
} from "@/lib/dto/_helpers";

export const getMyProfile = cache(
  async (): Promise<ApiResult<JobSeekerProfileDto>> => {
    const sessionId = await getSessionId();
    if (!sessionId) return { kind: "unauthorized" };

    try {
      const res = await authedFetch(sessionId, "/api/v1/me/profile");
      return await responseToResult(
        res,
        jobSeekerProfileSchema,
        "GET /api/v1/me/profile"
      );
    } catch {
      return { kind: "error" };
    }
  }
);

// The notification-settings writes share one wire shape: `PUT` + JSON body, idempotent set, 204 on
// success (the status code is the whole truth — the body is NEVER read,
// TD-10). The current state is READ via `getMyProfile()`; there is no dedicated read endpoint.
// Server-only (the Bearer session never reaches the client).

/** `conflict`: refused because of what is saved now, so the caller's page shows something older (#1665). */
export type NotificationSettingResult = ApiResult<void> | { kind: "conflict" };

async function putNotificationSetting(
  path: string,
  body: Record<string, unknown>
): Promise<NotificationSettingResult> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };

  try {
    const res = await authedFetch(sessionId, path, {
      method: "PUT",
      body: JSON.stringify(body),
    });

    if (res.status === 204) return { kind: "ok", data: undefined };
    if (res.status === 401) return { kind: "unauthorized" };
    if (res.status === 403) return { kind: "forbidden" };
    if (res.status === 429) {
      return {
        kind: "rateLimited",
        retryAfterSeconds: parseRetryAfter(res.headers.get("Retry-After")),
      };
    }
    if (res.status === 409) return { kind: "conflict" };
    return { kind: "error" };
  } catch {
    return { kind: "error" };
  }
}

/**
 * ADR 0080 Vag 4 PR-6 — sets the current user's background-match notification
 * consent (GDPR Art. 6(1)(a)/7, default OFF; turning it off is the Art. 7(3)
 * withdrawal). The body carries only `{ enabled }`: the digest cadence has its
 * own write, `updateDigestCadence`.
 */
export function updateNotificationConsent(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting(
    "/api/v1/me/background-match-notification-consent",
    { enabled: input.enabled }
  );
}

/**
 * Bevakning F4 (#803, CTO RF-12=12C) — sets the current user's consent for the
 * followed-company email digest (GDPR Art. 6(1)(a)/7, default OFF; turning it
 * off is the Art. 7(3) withdrawal). A DISTINCT purpose from the background-match
 * consent above, hence its own endpoint. The body carries only `{ enabled }`.
 */
export function updateFollowedCompanyNotificationConsent(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting(
    "/api/v1/me/followed-company-notification-consent",
    { enabled: input.enabled }
  );
}

/**
 * #2413 — sets the current user's e-mail consent, the channel every notification mail passes
 * through (GDPR Art. 6(1)(a)/7, default OFF; turning it off is the Art. 7(3) withdrawal). A
 * consent of its own beside the two above, hence its own endpoint. Turning it off also withdraws the followed-company
 * and the Branschbevakning mail consents, which cannot be given while it is off (ADR 0164). The body carries `{ enabled }` and, when the
 * caller has one, the version of the text it was given under (#1665).
 */
export function updateNotificationMailConsent(input: {
  enabled: boolean;
  textVersion?: string;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/notification-mail-consent", {
    enabled: input.enabled,
    ...(input.textVersion !== undefined && { textVersion: input.textVersion }),
  });
}

/** #1665 — whether the report lists the current user's good matches (default OFF). Its own choice, hence its own endpoint. */
export function updateGoodMatchReportMail(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/good-match-report-mail", {
    enabled: input.enabled,
  });
}

/** #1665 — whether the report lists the current user's top matches (default OFF). Its own choice, hence its own endpoint. */
export function updateTopMatchReportMail(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/top-match-report-mail", {
    enabled: input.enabled,
  });
}

/**
 * #1665 — sets the current user's consent to new ads from their Branschbevakningar in the report (GDPR Art. 6(1)(a)/7,
 * default OFF; turning it off is the Art. 7(3) withdrawal). Never the follow consent, hence its own endpoint.
 */
export function updateCriterionAdMailConsent(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/criterion-ad-mail-consent", {
    enabled: input.enabled,
  });
}

/** ADR 0164 (#2107) — the Toppmatch mail on or off, inside the background-match consent. */
export function updateTopMatchMail(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/top-match-mail", {
    enabled: input.enabled,
  });
}

/** ADR 0164 (#2107) — the summary mail on or off, inside the background-match consent. */
export function updateMatchSummaryMail(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/match-summary-mail", {
    enabled: input.enabled,
  });
}

/**
 * #1665 — the periodic report on or off. The match choices under it keep their values. Off also withdraws the consents to
 * mail about followed companies and Branschbevakningar, and on restores neither (ADR 0164).
 */
export function updatePeriodicReportMail(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/periodic-report-mail", {
    enabled: input.enabled,
  });
}

/**
 * ADR 0168 (#2130) — whether new matches reach the bell. A delivery choice, never a consent: the body
 * carries only `{ enabled }`. Turning it on first marks what arrived while it was off as read in the bell,
 * on the API's side, so nothing from that period floods the bell.
 */
export function updateNotificationFeedMatches(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/notification-feed/matches", {
    enabled: input.enabled,
  });
}

/** ADR 0168 (#2130) — whether new ads from followed companies reach the bell. Same shape and rule. */
export function updateNotificationFeedFollowedAds(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/notification-feed/followed-company-ads", {
    enabled: input.enabled,
  });
}

/** ADR 0175 D8 (#1663) — whether new ads from Branschbevakningar reach the bell. Same shape and rule. */
export function updateNotificationFeedCriterionAds(input: {
  enabled: boolean;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/notification-feed/company-watch-criterion-ads", {
    enabled: input.enabled,
  });
}

/**
 * ADR 0087 D2 — sets the digest cadence the two notification consents share and
 * neither owns. The body carries only `{ cadence }`, never a consent value.
 */
export function updateDigestCadence(input: {
  cadence: DigestCadence;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/digest-cadence", {
    cadence: input.cadence,
  });
}
