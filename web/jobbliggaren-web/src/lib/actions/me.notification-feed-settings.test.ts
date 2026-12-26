import { describe, it, expect, vi, beforeEach } from "vitest";

// ADR 0168 (#2130), ADR 0175 D8 (#1663): the three switches for what reaches the bell. They are delivery choices,
// never consents (security V3): each action forwards only its own `{ enabled }`, refuses a body carrying anything
// else (a Server Action is a public endpoint, and a tab on an earlier build can post a combined body), and touches
// no consent's or mail pause's write. Since #2402 they sit in the bell's own settings view, which reads the feed
// again itself, so none revalidates a page. The translator mock returns `namespace.key`.

const {
  matchesApiMock,
  followedApiMock,
  criterionApiMock,
  consentApiMock,
  followConsentApiMock,
  mailApiMock,
  revalidatePathMock,
} = vi.hoisted(() => ({
  matchesApiMock: vi.fn(),
  followedApiMock: vi.fn(),
  criterionApiMock: vi.fn(),
  consentApiMock: vi.fn(),
  followConsentApiMock: vi.fn(),
  mailApiMock: vi.fn(),
  revalidatePathMock: vi.fn(),
}));

vi.mock("next/headers", () => ({ cookies: vi.fn() }));
vi.mock("next/navigation", () => ({ redirect: vi.fn() }));
vi.mock("next/cache", () => ({ revalidatePath: revalidatePathMock }));
vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace: string) => (key: string) => `${namespace}.${key}`,
}));
vi.mock("@/lib/auth/session", () => ({
  getSessionId: vi.fn(async () => "sess-current"),
  deleteSessionCookie: vi.fn(),
  getServerSession: vi.fn(),
  setSessionCookie: vi.fn(),
}));
vi.mock("@/lib/http/authed-fetch", () => ({ authedFetch: vi.fn() }));
vi.mock("@/lib/api/me", () => ({
  updateNotificationFeedMatches: matchesApiMock,
  updateNotificationFeedFollowedAds: followedApiMock,
  updateNotificationFeedCriterionAds: criterionApiMock,
  updateNotificationConsent: consentApiMock,
  updateFollowedCompanyNotificationConsent: followConsentApiMock,
  updateNotificationMailConsent: mailApiMock,
  updateDigestCadence: vi.fn(),
  updateTopMatchMail: vi.fn(),
  updateMatchSummaryMail: vi.fn(),
  updatePeriodicReportMail: vi.fn(),
}));

import {
  updateNotificationFeedCriterionAdsAction,
  updateNotificationFeedFollowedAdsAction,
  updateNotificationFeedMatchesAction,
} from "./me";

type BellInput = Parameters<typeof updateNotificationFeedMatchesAction>[0];

const OTHER_WRITES = [consentApiMock, followConsentApiMock, mailApiMock];

beforeEach(() => {
  vi.clearAllMocks();
  for (const api of [matchesApiMock, followedApiMock, criterionApiMock, ...OTHER_WRITES]) {
    api.mockResolvedValue({ kind: "ok", data: undefined });
  }
});

describe.each([
  [
    "updateNotificationFeedMatchesAction",
    updateNotificationFeedMatchesAction,
    matchesApiMock,
    [followedApiMock, criterionApiMock],
    "backgroundMatch",
  ],
  [
    "updateNotificationFeedFollowedAdsAction",
    updateNotificationFeedFollowedAdsAction,
    followedApiMock,
    [matchesApiMock, criterionApiMock],
    "followedCompanyNotifications",
  ],
  // Its failures read as the background-match copy, which names no purpose.
  [
    "updateNotificationFeedCriterionAdsAction",
    updateNotificationFeedCriterionAdsAction,
    criterionApiMock,
    [matchesApiMock, followedApiMock],
    "backgroundMatch",
  ],
])("%s", (_name, action, api, siblingApis, copy) => {
  it.each([true, false])(
    "forwards exactly {enabled: %s} through its own write alone and revalidates nothing",
    async (enabled) => {
      expect(await action({ enabled })).toEqual({ success: true });

      expect(api).toHaveBeenCalledExactlyOnceWith({ enabled });
      for (const other of [...siblingApis, ...OTHER_WRITES]) expect(other).not.toHaveBeenCalled();
      expect(revalidatePathMock).not.toHaveBeenCalled();
    },
  );

  it.each([
    ["a consent", { enabled: true, backgroundMatchNotificationsEnabled: true }],
    ["another bell switch", { enabled: true, followedAdsEnabled: false }],
    ["a mail pause", { enabled: true, mailEnabled: false }],
  ])("refuses a body that also carries %s, and sends nothing", async (_extra, body) => {
    const result = await action(body as unknown as BellInput);

    expect(result).toEqual({ success: false, error: `settings.${copy}.errors.invalidInput` });
    for (const candidate of [api, ...siblingApis, ...OTHER_WRITES]) expect(candidate).not.toHaveBeenCalled();
  });

  it("refuses a body without enabled, never reading it as false", async () => {
    const result = await action({} as unknown as BellInput);

    expect(result).toEqual({ success: false, error: `settings.${copy}.errors.invalidInput` });
    expect(api).not.toHaveBeenCalled();
  });

  it.each([
    ["unauthorized", { kind: "unauthorized" }, "notLoggedIn"],
    ["rateLimited", { kind: "rateLimited", retryAfterSeconds: 30 }, "tooManyAttempts"],
    ["error", { kind: "error" }, "saveFailed"],
  ])("maps %s to its copy and does not revalidate", async (_kind, apiResult, key) => {
    api.mockResolvedValue(apiResult);

    expect(await action({ enabled: false })).toEqual({ success: false, error: `settings.${copy}.errors.${key}` });
    expect(revalidatePathMock).not.toHaveBeenCalled();
  });
});
