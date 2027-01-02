import { describe, it, expect, vi, beforeEach } from "vitest";

// The notification-settings actions behind the Notiser card. A Server Action is a public endpoint:
// any signed-in client can post it any argument, including a tab on an earlier build that still
// sends the combined `{ enabled, cadence }` body. Each action forwards only its own named field, and
// refuses a body carrying another's. The translator mock returns `namespace.key`, so assertions check
// the resolved message key.

const { consentApiMock, mailChoicesApiMock, cadenceApiMock, revalidatePathMock } = vi.hoisted(() => ({
  consentApiMock: vi.fn(),
  mailChoicesApiMock: vi.fn(),
  cadenceApiMock: vi.fn(),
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
  updateNotificationConsent: consentApiMock,
  updateMailChoices: mailChoicesApiMock,
  updateDigestCadence: cadenceApiMock,
}));

import { MAIL_NAMES } from "@/lib/dto/me";
import { updateDigestCadenceAction, updateMailChoicesAction, updateNotificationConsentAction } from "./me";

type ConsentInput = Parameters<typeof updateNotificationConsentAction>[0];
type CadenceInput = Parameters<typeof updateDigestCadenceAction>[0];
type MailInput = Parameters<typeof updateMailChoicesAction>[0];

const ALL_APIS = [consentApiMock, mailChoicesApiMock, cadenceApiMock];

beforeEach(() => {
  vi.clearAllMocks();
  for (const api of ALL_APIS) {
    api.mockResolvedValue({ kind: "ok", data: undefined });
  }
});

// ADR 0217 (#1665): one write for the six mails.
describe("updateMailChoicesAction", () => {
  const YES: MailInput = { mails: ["strongMatchInReport"], enabled: true, grantsWatch: true };

  it.each(
    MAIL_NAMES.flatMap((mail) =>
      [
        { enabled: true, grantsWatch: true },
        { enabled: true, grantsWatch: false },
        { enabled: false, grantsWatch: false },
      ].map((act) => ({ mails: [mail], ...act })),
    ),
  )("forwards $mails, on $enabled and watch $grantsWatch, as sent, and through no other write", async (input) => {
    expect(await updateMailChoicesAction(input)).toEqual({ success: true });

    expect(mailChoicesApiMock.mock.calls).toStrictEqual([[input]]);
    expect(consentApiMock).not.toHaveBeenCalled();
    expect(cadenceApiMock).not.toHaveBeenCalled();
  });

  // A match mail turns the watch on, and Matchning shows the watch.
  it("revalidates E-postnotiser and Matchning", async () => {
    await updateMailChoicesAction(YES);

    expect(revalidatePathMock.mock.calls).toEqual([["/mina-sidor/notiser"], ["/mina-sidor"]]);
  });

  it.each([
    ["the combined body of an earlier build", { enabled: true, cadence: "Daily" }],
    ["no word about the watch", { mails: ["topMatch"], enabled: true }],
    ["a mail that does not exist", { ...YES, mails: ["weeklySummary"] }],
    ["the watch's own consent", { ...YES, backgroundMatchNotificationsEnabled: true }],
  ])("refuses %s, and sends nothing", async (_what, body) => {
    expect(await updateMailChoicesAction(body as unknown as MailInput)).toEqual({
      success: false,
      error: "settings.mailChoices.errors.invalidInput",
    });
    for (const api of ALL_APIS) expect(api).not.toHaveBeenCalled();
  });

  it.each([
    ["unauthorized", { kind: "unauthorized" }, "notLoggedIn"],
    ["rateLimited", { kind: "rateLimited", retryAfterSeconds: 30 }, "tooManyAttempts"],
    ["error", { kind: "error" }, "saveFailed"],
  ])("maps %s to its copy and does not revalidate", async (_kind, apiResult, key) => {
    mailChoicesApiMock.mockResolvedValue(apiResult);

    expect(await updateMailChoicesAction(YES)).toEqual({
      success: false,
      error: `settings.mailChoices.errors.${key}`,
    });
    expect(revalidatePathMock).not.toHaveBeenCalled();
  });

  // The watch was turned off elsewhere. The page is read again, so it shows the text a new yes counts under.
  it("says on a conflict that the watch is off, and reads both pages again", async () => {
    mailChoicesApiMock.mockResolvedValue({ kind: "conflict" });

    expect(await updateMailChoicesAction({ ...YES, grantsWatch: false })).toEqual({
      success: false,
      error: "settings.mailChoices.errors.watchIsOff",
      conflict: true,
    });
    expect(revalidatePathMock.mock.calls).toEqual([["/mina-sidor/notiser"], ["/mina-sidor"]]);
  });
});

describe("updateNotificationConsentAction", () => {
  // #2402: row 7 renders on Matchning and decides what E-postnotiser shows, so both pages are revalidated.
  it("forwards exactly {enabled} and revalidates Matchning and E-postnotiser", async () => {
    const result = await updateNotificationConsentAction({ enabled: false });

    expect(result).toEqual({ success: true });
    expect(consentApiMock).toHaveBeenCalledWith({ enabled: false });
    expect(cadenceApiMock).not.toHaveBeenCalled();
    expect(revalidatePathMock.mock.calls).toEqual([["/mina-sidor"], ["/mina-sidor/notiser"]]);
  });

  it("refuses the combined body of an earlier build, in its own copy, and sends nothing", async () => {
    const result = await updateNotificationConsentAction({
      enabled: true,
      cadence: "Daily",
    } as unknown as ConsentInput);

    expect(result).toEqual({
      success: false,
      error: "settings.backgroundMatch.errors.invalidInput",
    });
    expect(consentApiMock).not.toHaveBeenCalled();
    expect(cadenceApiMock).not.toHaveBeenCalled();
  });

  it.each([
    ["unauthorized", { kind: "unauthorized" }, "settings.backgroundMatch.errors.notLoggedIn"],
    ["rateLimited", { kind: "rateLimited", retryAfterSeconds: 30 }, "settings.backgroundMatch.errors.tooManyAttempts"],
    ["error", { kind: "error" }, "settings.backgroundMatch.errors.saveFailed"],
  ])("maps %s to its copy and does not revalidate", async (_kind, apiResult, error) => {
    consentApiMock.mockResolvedValue(apiResult);

    expect(await updateNotificationConsentAction({ enabled: true })).toEqual({
      success: false,
      error,
    });
    expect(revalidatePathMock).not.toHaveBeenCalled();
  });
});

describe("updateDigestCadenceAction", () => {
  it("forwards exactly {cadence}, never a consent, and revalidates the page", async () => {
    const result = await updateDigestCadenceAction({ cadence: "Daily" });

    expect(result).toEqual({ success: true });
    expect(cadenceApiMock).toHaveBeenCalledWith({ cadence: "Daily" });
    expect(consentApiMock).not.toHaveBeenCalled();
    expect(mailChoicesApiMock).not.toHaveBeenCalled();
    expect(revalidatePathMock).toHaveBeenCalledWith("/mina-sidor/notiser");
  });

  it("refuses a body carrying a consent value and sends nothing", async () => {
    const result = await updateDigestCadenceAction({
      cadence: "Daily",
      enabled: true,
    } as unknown as CadenceInput);

    expect(result).toEqual({
      success: false,
      error: "settings.backgroundMatch.errors.invalidInput",
    });
    expect(cadenceApiMock).not.toHaveBeenCalled();
    expect(consentApiMock).not.toHaveBeenCalled();
  });

  it("maps a failed save to the settings copy", async () => {
    cadenceApiMock.mockResolvedValue({ kind: "error" });

    expect(await updateDigestCadenceAction({ cadence: "Weekly" })).toEqual({
      success: false,
      error: "settings.backgroundMatch.errors.saveFailed",
    });
  });
});
