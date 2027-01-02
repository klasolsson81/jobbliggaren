import "server-only";

import { cache } from "react";
import { getSessionId } from "@/lib/auth/session";
import { authedFetch } from "@/lib/http/authed-fetch";
import {
  jobSeekerProfileSchema,
  type DigestCadence,
  type JobSeekerProfileDto,
  type MailName,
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

// The notification-settings writes share one wire shape: `PUT` or `PATCH` + JSON body, idempotent set, 204 on
// success (the status code is the whole truth — the body is NEVER read,
// TD-10). The current state is READ via `getMyProfile()`; there is no dedicated read endpoint.
// Server-only (the Bearer session never reaches the client).

/** `conflict`: refused because of what is saved now, so the caller's page shows something older (#1665). */
export type NotificationSettingResult = ApiResult<void> | { kind: "conflict" };

function putNotificationSetting(
  path: string,
  body: Record<string, unknown>
): Promise<NotificationSettingResult> {
  return writeNotificationSetting("PUT", path, body);
}

async function writeNotificationSetting(
  method: "PUT" | "PATCH",
  path: string,
  body: Record<string, unknown>
): Promise<NotificationSettingResult> {
  const sessionId = await getSessionId();
  if (!sessionId) return { kind: "unauthorized" };

  try {
    const res = await authedFetch(sessionId, path, {
      method,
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
 * ADR 0217 (#1665) — turns the named mails on, or off, in one transaction (GDPR Art. 6(1)(a)/7, default OFF; off is the
 * Art. 7(3) withdrawal). A mail about matches needs the watch for new ads: `grantsWatch` says the user was shown the text
 * that covers it, and the same act then turns it on. Without it the API answers 409 where the watch is off.
 */
export function updateMailChoices(input: {
  mails: ReadonlyArray<MailName>;
  enabled: boolean;
  grantsWatch: boolean;
}): Promise<NotificationSettingResult> {
  return writeNotificationSetting("PATCH", "/api/v1/me/mail-choices", {
    ...Object.fromEntries(input.mails.map((mail) => [mail, input.enabled])),
    grantsWatch: input.grantsWatch,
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
 * ADR 0087 D2 — sets how often the report comes, which no consent owns. The body carries only `{ cadence }`, never a consent value.
 */
export function updateDigestCadence(input: {
  cadence: DigestCadence;
}): Promise<NotificationSettingResult> {
  return putNotificationSetting("/api/v1/me/digest-cadence", {
    cadence: input.cadence,
  });
}
