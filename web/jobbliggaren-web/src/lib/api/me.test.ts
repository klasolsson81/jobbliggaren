import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";

vi.mock("@/lib/env", () => ({
  env: { BACKEND_URL: "http://test-backend" },
}));

const { getSessionIdMock } = vi.hoisted(() => ({
  getSessionIdMock: vi.fn<() => Promise<string | null>>(),
}));
vi.mock("@/lib/auth/session", () => ({
  getSessionId: getSessionIdMock,
}));

import {
  updateDigestCadence,
  updateMailChoices,
  updateNotificationConsent,
  updateNotificationFeedCriterionAds,
  updateNotificationFeedFollowedAds,
  updateNotificationFeedMatches,
} from "./me";
import { MAIL_NAMES } from "@/lib/dto/me";

const originalFetch = global.fetch;

beforeEach(() => {
  getSessionIdMock.mockResolvedValue("sess-1");
});
afterEach(() => {
  global.fetch = originalFetch;
  vi.restoreAllMocks();
  getSessionIdMock.mockReset();
});

describe("updateNotificationConsent (ADR 0080 Vag 4 PR-6)", () => {
  it("utan session → unauthorized utan backend-rundtur", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;

    const result = await updateNotificationConsent({ enabled: true });

    expect(result).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("204 → ok (consent sparat)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));

    const result = await updateNotificationConsent({ enabled: true });

    expect(result).toEqual({ kind: "ok", data: undefined });
  });

  it("PUT mot samtyckes-endpointen med Bearer + en body som bär {enabled} och INGEN kadens", async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    global.fetch = fetchMock;

    await updateNotificationConsent({ enabled: true });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe(
      "http://test-backend/api/v1/me/background-match-notification-consent"
    );
    expect(init.method).toBe("PUT");
    expect(
      (init.headers as Record<string, string>).Authorization
    ).toBe("Bearer sess-1");
    expect(
      (init.headers as Record<string, string>)["Content-Type"]
    ).toBe("application/json");
    const body = JSON.parse(init.body as string) as Record<string, unknown>;
    expect(body).toEqual({ enabled: true });
    expect(body).not.toHaveProperty("cadence");
  });

  it("bygger bodyn av det namngivna fältet: en extra nyckel i indata följer aldrig med", async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    global.fetch = fetchMock;

    await updateNotificationConsent({
      enabled: false,
      cadence: "Daily",
    } as unknown as { enabled: boolean });

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({ enabled: false });
  });

  it("401 → unauthorized", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 401 }));
    expect(await updateNotificationConsent({ enabled: true })).toEqual({
      kind: "unauthorized",
    });
  });

  it("403 → forbidden", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 403 }));
    expect(await updateNotificationConsent({ enabled: true })).toEqual({
      kind: "forbidden",
    });
  });

  it("429 → rateLimited med Retry-After", async () => {
    global.fetch = vi
      .fn()
      .mockResolvedValue(
        new Response("", { status: 429, headers: { "Retry-After": "30" } })
      );
    expect(await updateNotificationConsent({ enabled: true })).toEqual({
      kind: "rateLimited",
      retryAfterSeconds: 30,
    });
  });

  it("400 (Problem) → error (body läses aldrig)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 400 }));
    expect(await updateNotificationConsent({ enabled: true })).toEqual({
      kind: "error",
    });
  });

  it("404 (en backend som ännu inte har vägen) → error", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 404 }));
    expect(await updateNotificationConsent({ enabled: false })).toEqual({
      kind: "error",
    });
  });

  it("409 (en samtidig skrivning vann alla omförsök, ADR 0146) → conflict, så att ett vägrat tillbakadragande syns", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 409 }));
    expect(await updateNotificationConsent({ enabled: false })).toEqual({
      kind: "conflict",
    });
  });

  it("network-fail → error (kastar aldrig)", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("ENETUNREACH"));
    expect(await updateNotificationConsent({ enabled: true })).toEqual({
      kind: "error",
    });
  });
});

// ADR 0217 (#1665): the six mails share one write, which names the mails it changes and no other.
describe("updateMailChoices", () => {
  const YES = { mails: ["topMatch"], enabled: true, grantsWatch: true } as const;
  const answers = (response: Response) => {
    const fetchMock = vi.fn().mockResolvedValue(response);
    global.fetch = fetchMock;
    return fetchMock;
  };

  it("makes no request without a session", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = answers(new Response(null, { status: 204 }));

    expect(await updateMailChoices(YES)).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it.each(
    MAIL_NAMES.flatMap((mail) => [
      { mails: [mail], enabled: true, grantsWatch: true, body: { [mail]: true, grantsWatch: true } },
      { mails: [mail], enabled: false, grantsWatch: false, body: { [mail]: false, grantsWatch: false } },
    ]),
  )("PATCHes $body to the one route, with the session", async ({ body, ...input }) => {
    const fetchMock = answers(new Response(null, { status: 204 }));

    expect(await updateMailChoices(input)).toEqual({ kind: "ok", data: undefined });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://test-backend/api/v1/me/mail-choices");
    expect(init.method).toBe("PATCH");
    expect((init.headers as Record<string, string>).Authorization).toBe("Bearer sess-1");
    expect((init.headers as Record<string, string>)["Content-Type"]).toBe("application/json");
    expect(JSON.parse(init.body as string)).toEqual(body);
  });

  it("sends several mails in one request", async () => {
    const fetchMock = answers(new Response(null, { status: 204 }));

    await updateMailChoices({
      mails: ["topMatchInReport", "strongMatchInReport", "goodMatchInReport"],
      enabled: true,
      grantsWatch: true,
    });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({
      topMatchInReport: true,
      strongMatchInReport: true,
      goodMatchInReport: true,
      grantsWatch: true,
    });
  });

  it.each([
    [400, { kind: "error" }],
    [401, { kind: "unauthorized" }],
    [403, { kind: "forbidden" }],
    [404, { kind: "error" }],
    [409, { kind: "conflict" }],
    [500, { kind: "error" }],
  ])("%i → %o", async (status, expected) => {
    answers(new Response("", { status }));
    expect(await updateMailChoices(YES)).toEqual(expected);
  });

  it("429 → rateLimited with Retry-After", async () => {
    answers(new Response("", { status: 429, headers: { "Retry-After": "30" } }));
    expect(await updateMailChoices(YES)).toEqual({ kind: "rateLimited", retryAfterSeconds: 30 });
  });

  it("never throws when the network fails", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("ENETUNREACH"));
    expect(await updateMailChoices(YES)).toEqual({ kind: "error" });
  });
});

// ADR 0168 (#2130), ADR 0175 D8 (#1663): the bell switches. Each has its own route under the bell's, and the
// statuses map through the same helper as the e-mail switches above.
describe.each([
  ["updateNotificationFeedMatches", updateNotificationFeedMatches, "/api/v1/me/notification-feed/matches"],
  [
    "updateNotificationFeedFollowedAds",
    updateNotificationFeedFollowedAds,
    "/api/v1/me/notification-feed/followed-company-ads",
  ],
  [
    "updateNotificationFeedCriterionAds",
    updateNotificationFeedCriterionAds,
    "/api/v1/me/notification-feed/company-watch-criterion-ads",
  ],
])("%s (ADR 0168, ADR 0175)", (_name, update, path) => {
  it("utan session → unauthorized utan backend-rundtur", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;

    expect(await update({ enabled: false })).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it.each([true, false])(
    "PUT mot sin egen route med Bearer och bodyn {enabled: %s}, inget annat",
    async (enabled) => {
      const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
      global.fetch = fetchMock;

      expect(await update({ enabled })).toEqual({ kind: "ok", data: undefined });

      expect(fetchMock).toHaveBeenCalledTimes(1);
      const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
      expect(url).toBe(`http://test-backend${path}`);
      expect(init.method).toBe("PUT");
      expect((init.headers as Record<string, string>).Authorization).toBe("Bearer sess-1");
      expect(JSON.parse(init.body as string)).toEqual({ enabled });
    },
  );

  it("bygger bodyn av det namngivna fältet: en extra nyckel i indata följer aldrig med", async () => {
    const fetchMock = vi.fn().mockResolvedValue(new Response(null, { status: 204 }));
    global.fetch = fetchMock;

    await update({ enabled: true, backgroundMatchNotificationsEnabled: true } as unknown as { enabled: boolean });

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({ enabled: true });
  });
});

describe("updateDigestCadence (ADR 0087 D2)", () => {
  it("utan session → unauthorized utan backend-rundtur", async () => {
    getSessionIdMock.mockResolvedValue(null);
    const fetchMock = vi.fn();
    global.fetch = fetchMock;

    const result = await updateDigestCadence({ cadence: "Daily" });

    expect(result).toEqual({ kind: "unauthorized" });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("PUT mot kadens-endpointen med Bearer + en body som bär {cadence} och INGET samtycke", async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    global.fetch = fetchMock;

    const result = await updateDigestCadence({ cadence: "Daily" });

    expect(result).toEqual({ kind: "ok", data: undefined });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe("http://test-backend/api/v1/me/digest-cadence");
    expect(init.method).toBe("PUT");
    expect((init.headers as Record<string, string>).Authorization).toBe(
      "Bearer sess-1"
    );
    // Wire-värdena är PascalCase-strängarna (JsonStringEnumConverter), aldrig
    // ordinaler eller de svenska etiketterna.
    const body = JSON.parse(init.body as string) as Record<string, unknown>;
    expect(body).toEqual({ cadence: "Daily" });
    expect(body).not.toHaveProperty("enabled");
  });

  it("bygger bodyn av det namngivna fältet: ett samtycke i indata följer aldrig med", async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValue(new Response(null, { status: 204 }));
    global.fetch = fetchMock;

    await updateDigestCadence({
      cadence: "Weekly",
      enabled: true,
    } as unknown as { cadence: "Weekly" });

    const [, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(JSON.parse(init.body as string)).toEqual({ cadence: "Weekly" });
  });

  it("429 → rateLimited med Retry-After", async () => {
    global.fetch = vi
      .fn()
      .mockResolvedValue(
        new Response("", { status: 429, headers: { "Retry-After": "30" } })
      );
    expect(await updateDigestCadence({ cadence: "Daily" })).toEqual({
      kind: "rateLimited",
      retryAfterSeconds: 30,
    });
  });

  it("400 (Problem) → error (body läses aldrig)", async () => {
    global.fetch = vi.fn().mockResolvedValue(new Response("", { status: 400 }));
    expect(await updateDigestCadence({ cadence: "Daily" })).toEqual({
      kind: "error",
    });
  });

  it("network-fail → error (kastar aldrig)", async () => {
    global.fetch = vi.fn().mockRejectedValue(new Error("ENETUNREACH"));
    expect(await updateDigestCadence({ cadence: "Daily" })).toEqual({
      kind: "error",
    });
  });
});
