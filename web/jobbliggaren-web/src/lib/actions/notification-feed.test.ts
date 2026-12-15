import { beforeEach, describe, expect, it, vi } from "vitest";

const {
  dismissNotification,
  dismissNotificationsThrough,
  markNotificationRead,
  markNotificationsReadThrough,
  updateNotificationFeed,
  updateNotificationFeedNonTopMatches,
  rerenders,
} = vi.hoisted(() => ({
  dismissNotification: vi.fn(),
  dismissNotificationsThrough: vi.fn(),
  markNotificationRead: vi.fn(),
  markNotificationsReadThrough: vi.fn(),
  updateNotificationFeed: vi.fn(),
  updateNotificationFeedNonTopMatches: vi.fn(),
  // Every call that makes Next re-render a route or write a cookie from an action.
  rerenders: {
    revalidatePath: vi.fn(),
    revalidateTag: vi.fn(),
    updateTag: vi.fn(),
    refresh: vi.fn(),
    cookies: vi.fn(),
    redirect: vi.fn(),
  },
}));
vi.mock("@/lib/api/notification-feed", () => ({
  dismissNotification,
  dismissNotificationsThrough,
  markNotificationRead,
  markNotificationsReadThrough,
  updateNotificationFeed,
  updateNotificationFeedNonTopMatches,
}));
vi.mock("next/cache", () => ({
  revalidatePath: rerenders.revalidatePath,
  revalidateTag: rerenders.revalidateTag,
  updateTag: rerenders.updateTag,
  refresh: rerenders.refresh,
}));
vi.mock("next/headers", () => ({ cookies: rerenders.cookies }));
vi.mock("next/navigation", () => ({ redirect: rerenders.redirect }));
vi.mock("next-intl/server", () => ({
  getTranslations: async () => (key: string) => `t:${key}`,
}));
import {
  dismissAllNotificationsAction,
  dismissNotificationAction,
  markAllNotificationsReadAction,
  markNotificationReadAction,
  updateNotificationFeedAction,
  updateNotificationFeedNonTopMatchesAction,
} from "./notification-feed";

// Microseconds, as the API writes them: a JS Date would round this down to .123 and leave the
// acknowledged row itself unread.
const MATCH_TOKEN = "2026-10-11T07:14:03.123456+00:00";
const FOLLOW_TOKEN = "2026-10-11T08:00:00.000001+00:00";
const CRITERION_TOKEN = "2026-10-11T09:30:00.000002+00:00";
const AD_ID = "7b0a1c52-4a5e-4d0e-9e0a-0b5d9e2f5a11";

beforeEach(() => {
  vi.clearAllMocks();
  dismissNotification.mockResolvedValue({ kind: "ok", data: undefined });
  markNotificationRead.mockResolvedValue({ kind: "ok", data: undefined });
  markNotificationsReadThrough.mockResolvedValue({ kind: "ok", data: undefined });
  dismissNotificationsThrough.mockResolvedValue({ kind: "ok", data: undefined });
  updateNotificationFeed.mockResolvedValue({ kind: "ok", data: undefined });
  updateNotificationFeedNonTopMatches.mockResolvedValue({ kind: "ok", data: undefined });
});

describe("markNotificationReadAction (#2130)", () => {
  it("marks exactly the named row read, through its own kind", async () => {
    const result = await markNotificationReadAction({ kind: "FollowedCompanyAd", jobAdId: AD_ID });

    expect(result).toEqual({ success: true });
    expect(markNotificationRead).toHaveBeenCalledExactlyOnceWith("FollowedCompanyAd", AD_ID);
    expect(markNotificationsReadThrough).not.toHaveBeenCalled();
  });

  // A Server Action is a public endpoint: any signed-in client can post it any argument.
  it.each([
    ["an unknown kind", { kind: "Application", jobAdId: AD_ID }],
    ["no kind", { jobAdId: AD_ID }],
    ["a job ad id that is not a UUID", { kind: "Match", jobAdId: "../me/profile" }],
    ["no job ad id", { kind: "Match" }],
    ["another field", { kind: "Match", jobAdId: AD_ID, userId: "someone-else" }],
  ])("sends nothing for %s", async (_name, input) => {
    const result = await markNotificationReadAction(input as never);

    expect(result).toEqual({ success: false, error: "t:markReadFailed" });
    expect(markNotificationRead).not.toHaveBeenCalled();
  });

  it.each([["error"], ["unauthorized"], ["forbidden"], ["rateLimited"]])(
    "reports a refusal (%s) as a failure",
    async (kind) => {
      markNotificationRead.mockResolvedValue({ kind, retryAfterSeconds: 30 });

      const result = await markNotificationReadAction({ kind: "Match", jobAdId: AD_ID });

      expect(result).toEqual({ success: false, error: "t:markReadFailed" });
    },
  );

  // The write is fired without waiting on the click that opens the ad. An action that re-rendered the route
  // (revalidatePath, revalidateTag, updateTag, refresh, a cookie, a redirect) could re-render a job modal the click had
  // just opened. The Playwright spec cannot tell such an action from this one, so this is the guard.
  it("never asks Next to re-render anything or to write a cookie", async () => {
    await markNotificationReadAction({ kind: "Match", jobAdId: AD_ID });
    await markAllNotificationsReadAction({ match: MATCH_TOKEN, followedCompanyAd: FOLLOW_TOKEN, companyWatchCriterionAd: null });

    for (const call of Object.values(rerenders)) expect(call).not.toHaveBeenCalled();
  });
});

describe("dismissNotificationAction (#2151)", () => {
  it("takes exactly the named row out of the bell, through its own kind, and marks nothing read", async () => {
    const result = await dismissNotificationAction({ kind: "Match", jobAdId: AD_ID });

    expect(result).toEqual({ success: true });
    expect(dismissNotification).toHaveBeenCalledExactlyOnceWith("Match", AD_ID);
    expect(markNotificationRead).not.toHaveBeenCalled();
    expect(markNotificationsReadThrough).not.toHaveBeenCalled();
  });

  // A Server Action is a public endpoint: any signed-in client can post it any argument.
  it.each([
    ["an unknown kind", { kind: "Application", jobAdId: AD_ID }],
    ["no kind", { jobAdId: AD_ID }],
    ["a job ad id that is not a UUID", { kind: "Match", jobAdId: "../me/profile" }],
    ["no job ad id", { kind: "Match" }],
    ["another field", { kind: "Match", jobAdId: AD_ID, userId: "someone-else" }],
  ])("sends nothing for %s", async (_name, input) => {
    const result = await dismissNotificationAction(input as never);

    expect(result).toEqual({ success: false, error: "t:dismissFailed" });
    expect(dismissNotification).not.toHaveBeenCalled();
  });

  it.each([["error"], ["unauthorized"], ["forbidden"], ["rateLimited"]])(
    "reports a refusal (%s) as a failure",
    async (kind) => {
      dismissNotification.mockResolvedValue({ kind, retryAfterSeconds: 30 });

      expect(await dismissNotificationAction({ kind: "FollowedCompanyAd", jobAdId: AD_ID })).toEqual({
        success: false,
        error: "t:dismissFailed",
      });
    },
  );

  // Fired without waiting, like the read mark: an action that re-rendered the route could re-render a job modal.
  it("never asks Next to re-render anything or to write a cookie", async () => {
    await dismissNotificationAction({ kind: "Match", jobAdId: AD_ID });
    await dismissNotificationAction({ kind: "FollowedCompanyAd", jobAdId: "not-a-uuid" });

    for (const call of Object.values(rerenders)) expect(call).not.toHaveBeenCalled();
  });
});

describe("markAllNotificationsReadAction (#2130)", () => {
  it("sends each source's token as the exact string, one call after the other", async () => {
    const order: string[] = [];
    markNotificationsReadThrough.mockImplementation(async (kind: string) => {
      order.push(`${kind}:start`);
      await Promise.resolve();
      order.push(`${kind}:end`);
      return { kind: "ok", data: undefined };
    });

    const result = await markAllNotificationsReadAction({
      match: MATCH_TOKEN,
      followedCompanyAd: FOLLOW_TOKEN,
      companyWatchCriterionAd: CRITERION_TOKEN,
    });

    expect(result).toEqual({ success: true });
    expect(markNotificationsReadThrough).toHaveBeenNthCalledWith(1, "Match", MATCH_TOKEN);
    expect(markNotificationsReadThrough).toHaveBeenNthCalledWith(2, "FollowedCompanyAd", FOLLOW_TOKEN);
    expect(markNotificationsReadThrough).toHaveBeenNthCalledWith(3, "CompanyWatchCriterionAd", CRITERION_TOKEN);
    expect(order).toEqual([
      "Match:start",
      "Match:end",
      "FollowedCompanyAd:start",
      "FollowedCompanyAd:end",
      "CompanyWatchCriterionAd:start",
      "CompanyWatchCriterionAd:end",
    ]);
    expect(markNotificationRead).not.toHaveBeenCalled();
  });

  // The API reads a missing token as a malformed request, and the old `/seen` endpoints read an empty
  // body as "acknowledge through now": a null token sends nothing for that source, never an undefined one.
  it("sends nothing for a source whose token is null, and never an undefined token", async () => {
    const result = await markAllNotificationsReadAction({ match: null, followedCompanyAd: FOLLOW_TOKEN, companyWatchCriterionAd: null });

    expect(result).toEqual({ success: true });
    expect(markNotificationsReadThrough).toHaveBeenCalledExactlyOnceWith("FollowedCompanyAd", FOLLOW_TOKEN);
    for (const call of markNotificationsReadThrough.mock.calls) {
      expect(call[1]).toEqual(expect.any(String));
    }
  });

  it("sends nothing for a malformed token and reports the failure", async () => {
    const result = await markAllNotificationsReadAction({ match: "yesterday", followedCompanyAd: FOLLOW_TOKEN, companyWatchCriterionAd: null });

    expect(markNotificationsReadThrough).toHaveBeenCalledExactlyOnceWith("FollowedCompanyAd", FOLLOW_TOKEN);
    expect(result).toEqual({ success: false, error: "t:markReadFailed" });
  });

  it("still sends the second source when the first fails, and reports the failure", async () => {
    markNotificationsReadThrough.mockResolvedValueOnce({ kind: "error" });

    const result = await markAllNotificationsReadAction({ match: MATCH_TOKEN, followedCompanyAd: FOLLOW_TOKEN, companyWatchCriterionAd: null });

    expect(markNotificationsReadThrough).toHaveBeenCalledTimes(2);
    expect(result).toEqual({ success: false, error: "t:markReadFailed" });
  });

  it("is a no-op success when nothing is unread", async () => {
    const result = await markAllNotificationsReadAction({ match: null, followedCompanyAd: null, companyWatchCriterionAd: null });

    expect(result).toEqual({ success: true });
    expect(markNotificationsReadThrough).not.toHaveBeenCalled();
  });

  it("never asks Next to re-render anything or to write a cookie", async () => {
    await markAllNotificationsReadAction({ match: MATCH_TOKEN, followedCompanyAd: FOLLOW_TOKEN, companyWatchCriterionAd: null });

    for (const call of Object.values(rerenders)) expect(call).not.toHaveBeenCalled();
  });
});

describe("dismissAllNotificationsAction (#2402)", () => {
  it("sends one clear per listed source, each with its token as the exact string, one after the other", async () => {
    const order: string[] = [];
    dismissNotificationsThrough.mockImplementation(async (kind: string) => {
      order.push(`${kind}:start`);
      await Promise.resolve();
      order.push(`${kind}:end`);
      return { kind: "ok", data: undefined };
    });

    const result = await dismissAllNotificationsAction({
      match: MATCH_TOKEN,
      followedCompanyAd: FOLLOW_TOKEN,
      companyWatchCriterionAd: CRITERION_TOKEN,
    });

    expect(result).toEqual({ success: true });
    expect(dismissNotificationsThrough).toHaveBeenNthCalledWith(1, "Match", MATCH_TOKEN);
    expect(dismissNotificationsThrough).toHaveBeenNthCalledWith(2, "FollowedCompanyAd", FOLLOW_TOKEN);
    expect(dismissNotificationsThrough).toHaveBeenNthCalledWith(3, "CompanyWatchCriterionAd", CRITERION_TOKEN);
    expect(order).toEqual([
      "Match:start",
      "Match:end",
      "FollowedCompanyAd:start",
      "FollowedCompanyAd:end",
      "CompanyWatchCriterionAd:start",
      "CompanyWatchCriterionAd:end",
    ]);
    expect(dismissNotification).not.toHaveBeenCalled();
    expect(markNotificationsReadThrough).not.toHaveBeenCalled();
  });

  // Unlike "Markera alla", a listed source with no token is still cleared: the API bounds it by its own watermark.
  it("sends a null token as null, and nothing for a source the bell did not list", async () => {
    const result = await dismissAllNotificationsAction({ match: null, companyWatchCriterionAd: CRITERION_TOKEN });

    expect(result).toEqual({ success: true });
    expect(dismissNotificationsThrough).toHaveBeenCalledTimes(2);
    expect(dismissNotificationsThrough).toHaveBeenNthCalledWith(1, "Match", null);
    expect(dismissNotificationsThrough).toHaveBeenNthCalledWith(2, "CompanyWatchCriterionAd", CRITERION_TOKEN);
  });

  it("is a no-op success when the bell listed no source", async () => {
    expect(await dismissAllNotificationsAction({})).toEqual({ success: true });
    expect(dismissNotificationsThrough).not.toHaveBeenCalled();
  });

  // A Server Action is a public endpoint: any signed-in client can post it any argument.
  it.each([
    ["a malformed token", { match: "yesterday", followedCompanyAd: FOLLOW_TOKEN }],
    ["an unknown source", { match: MATCH_TOKEN, application: MATCH_TOKEN }],
    ["a token that is not a string", { match: 42 }],
  ])("sends nothing at all for %s", async (_name, input) => {
    const result = await dismissAllNotificationsAction(input as never);

    expect(result).toEqual({ success: false, error: "t:clearFailed" });
    expect(dismissNotificationsThrough).not.toHaveBeenCalled();
  });

  it("still sends the next source when one fails, and reports the failure", async () => {
    dismissNotificationsThrough.mockResolvedValueOnce({ kind: "error" });

    const result = await dismissAllNotificationsAction({ match: MATCH_TOKEN, followedCompanyAd: FOLLOW_TOKEN });

    expect(dismissNotificationsThrough).toHaveBeenCalledTimes(2);
    expect(result).toEqual({ success: false, error: "t:clearFailed" });
  });

  it("stops at a 429, since the sources share one bucket, and says to wait", async () => {
    dismissNotificationsThrough.mockResolvedValueOnce({ kind: "rateLimited", retryAfterSeconds: 30 });

    const result = await dismissAllNotificationsAction({ match: MATCH_TOKEN, followedCompanyAd: FOLLOW_TOKEN });

    expect(dismissNotificationsThrough).toHaveBeenCalledTimes(1);
    expect(result).toEqual({ success: false, error: "t:clearTooManyAttempts" });
  });

  it("never asks Next to re-render anything or to write a cookie", async () => {
    await dismissAllNotificationsAction({ match: MATCH_TOKEN, followedCompanyAd: null });

    for (const call of Object.values(rerenders)) expect(call).not.toHaveBeenCalled();
  });
});

describe.each([
  ["updateNotificationFeedAction", updateNotificationFeedAction, updateNotificationFeed],
  ["updateNotificationFeedNonTopMatchesAction", updateNotificationFeedNonTopMatchesAction, updateNotificationFeedNonTopMatches],
] as const)("%s (#2402)", (_name, action, api) => {
  it.each([true, false])("sends exactly {enabled: %s} through its own call", async (enabled) => {
    expect(await action({ enabled })).toEqual({ success: true });
    expect(api).toHaveBeenCalledExactlyOnceWith(enabled);
  });

  it.each([
    ["no value", {}],
    ["a value that is not a boolean", { enabled: "true" }],
    ["another field", { enabled: true, userId: "someone-else" }],
  ])("sends nothing for %s", async (_case, input) => {
    expect(await action(input as never)).toEqual({ success: false, error: "t:backgroundMatch.errors.invalidInput" });
    expect(api).not.toHaveBeenCalled();
  });

  it.each([
    ["unauthorized", "t:backgroundMatch.errors.notLoggedIn"],
    ["rateLimited", "t:backgroundMatch.errors.tooManyAttempts"],
    ["forbidden", "t:backgroundMatch.errors.saveFailed"],
    ["error", "t:backgroundMatch.errors.saveFailed"],
  ])("reports %s with the settings' own text", async (kind, error) => {
    api.mockResolvedValue({ kind, retryAfterSeconds: 30 });
    expect(await action({ enabled: true })).toEqual({ success: false, error });
  });

  // The control sits in the shell's bell, which reads the feed again itself.
  it("never asks Next to re-render anything or to write a cookie", async () => {
    await action({ enabled: false });
    for (const call of Object.values(rerenders)) expect(call).not.toHaveBeenCalled();
  });
});
