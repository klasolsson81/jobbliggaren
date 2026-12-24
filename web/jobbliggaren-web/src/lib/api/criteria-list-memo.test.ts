import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

vi.mock("@/lib/env", () => ({ env: { BACKEND_URL: "http://test-backend" } }));

const { getSessionIdMock } = vi.hoisted(() => ({
  getSessionIdMock: vi.fn<() => Promise<string | null>>(),
}));
vi.mock("@/lib/auth/session", () => ({ getSessionId: getSessionIdMock }));

import {
  createCriterion,
  deleteCriterion,
  getCompanyWatchCriteria,
  updateCriterion,
} from "./company-criteria";
import {
  CRITERIA_LIST_MAX_SESSIONS,
  CRITERIA_LIST_TTL_MS,
  forgetCriteriaList,
} from "./criteria-list-memo";

const ID = "11111111-1111-1111-1111-111111111111";
const PREDICATE = { sniCodes: ["62010"], municipalityCodes: ["0180"] };

const counted = {
  id: ID,
  sniCodes: ["62010"],
  municipalityCodes: ["0180"],
  label: "IT i Stockholm",
  createdAt: "2026-07-14T08:00:00+00:00",
  updatedAt: "2026-07-15T09:00:00+00:00",
  ads: { magnitude: 42, saturated: false, tooBroad: false, notMaterialised: false },
  matching: { count: 7, tooBroad: false, notMaterialised: false },
};

const json = (body: unknown, status = 200, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", ...headers },
  });

/** Every list read is a GET on the bare route; the writes answer what `write` says. */
let list: () => Promise<Response>;
let write: () => Promise<Response>;
let listReads: number;

const originalFetch = global.fetch;
const usedSessions = new Set<string>();

function asSession(id: string) {
  usedSessions.add(id);
  getSessionIdMock.mockResolvedValue(id);
}

beforeEach(() => {
  vi.useFakeTimers();
  listReads = 0;
  list = async () => json([counted]);
  write = async () => new Response(null, { status: 204 });
  global.fetch = vi.fn((_url: unknown, init?: RequestInit) => {
    if (init?.method !== undefined) return write();
    listReads += 1;
    return list();
  }) as unknown as typeof fetch;
  asSession("sess-1");
});

afterEach(() => {
  for (const id of usedSessions) forgetCriteriaList(id);
  usedSessions.clear();
  global.fetch = originalFetch;
  vi.useRealTimers();
});

describe("the kept list of Branschbevakningar (ADR 0209)", () => {
  it("serves six visits in a row from one read, one more than the route's burst", async () => {
    for (let visit = 0; visit < 6; visit += 1) {
      expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [counted] });
    }
    expect(listReads).toBe(1);
  });

  it("keeps an empty list too, the one a new user has", async () => {
    list = async () => json([]);
    await getCompanyWatchCriteria();
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [] });
    expect(listReads).toBe(1);
  });

  it("reads again when the minute has passed", async () => {
    await getCompanyWatchCriteria();
    await vi.advanceTimersByTimeAsync(CRITERIA_LIST_TTL_MS - 1);
    await getCompanyWatchCriteria();
    expect(listReads).toBe(1);

    await vi.advanceTimersByTimeAsync(1);
    await getCompanyWatchCriteria();
    expect(listReads).toBe(2);
  });

  it("never serves one session's list to another", async () => {
    await getCompanyWatchCriteria();
    asSession("sess-2");
    list = async () => json([]);
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [] });
    expect(listReads).toBe(2);
  });

  const writes = [
    ["create", () => createCriterion(PREDICATE, null)],
    ["update", () => updateCriterion(ID, { label: "Nytt namn" })],
    ["delete", () => deleteCriterion(ID)],
  ] as const;

  it.each(writes)("is dropped by a %s", async (_name, run) => {
    await getCompanyWatchCriteria();
    await run();
    await getCompanyWatchCriteria();
    expect(listReads).toBe(2);
  });

  it.each(writes)("is dropped by a %s whose answer was lost", async (_name, run) => {
    await getCompanyWatchCriteria();
    write = async () => {
      throw new Error("socket hang up");
    };
    await run();
    await getCompanyWatchCriteria();
    expect(listReads).toBe(2);
  });

  it.each([
    ["a refused read", async () => json({}, 429, { "Retry-After": "20" })],
    ["a failed read", async () => json({}, 500)],
    [
      "a list with a row whose ads are not counted yet",
      async () =>
        json([
          counted,
          {
            ...counted,
            ads: { magnitude: null, saturated: false, tooBroad: false, notMaterialised: true },
            matching: { count: null, tooBroad: false, notMaterialised: false },
          },
        ]),
    ],
    [
      "a list with a row whose matches are not counted yet",
      async () =>
        json([
          { ...counted, matching: { count: null, tooBroad: false, notMaterialised: true } },
        ]),
    ],
  ])("does not keep %s", async (_name, answer) => {
    list = answer;
    await getCompanyWatchCriteria();
    list = async () => json([counted]);
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [counted] });
    expect(listReads).toBe(2);
  });

  it("shares one read between requests that overlap", async () => {
    await Promise.all([getCompanyWatchCriteria(), getCompanyWatchCriteria()]);
    expect(listReads).toBe(1);
  });

  it("gives up on a read that never answers, so the next visit asks again", async () => {
    const limit = new AbortController();
    const timeout = vi.spyOn(AbortSignal, "timeout").mockReturnValue(limit.signal);
    const answering = global.fetch;
    global.fetch = vi.fn(
      (_url: unknown, init?: RequestInit) =>
        new Promise((_resolve, reject) =>
          init?.signal?.addEventListener("abort", () => reject(init.signal!.reason)),
        ),
    ) as unknown as typeof fetch;
    const stalled = getCompanyWatchCriteria();
    await vi.waitFor(() => expect(global.fetch).toHaveBeenCalledTimes(1));

    limit.abort();
    expect(await stalled).toEqual({ kind: "error" });
    timeout.mockRestore();
    global.fetch = answering;
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [counted] });
  });

  it("does not keep a read that was under way when the write landed", async () => {
    let answerOld: (response: Response) => void = () => {};
    list = () => new Promise((resolve) => (answerOld = resolve));
    const old = getCompanyWatchCriteria();
    await vi.waitFor(() => expect(listReads).toBe(1));

    await deleteCriterion(ID);
    list = async () => json([]);
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [] });

    answerOld(json([counted]));
    await old;
    expect(await getCompanyWatchCriteria()).toEqual({ kind: "ok", data: [] });
    expect(listReads).toBe(2);
  });

  it("lets the oldest session go when it is full", async () => {
    await getCompanyWatchCriteria();
    for (let n = 0; n < CRITERIA_LIST_MAX_SESSIONS; n += 1) {
      asSession(`other-${n}`);
      await getCompanyWatchCriteria();
    }
    expect(listReads).toBe(CRITERIA_LIST_MAX_SESSIONS + 1);

    await getCompanyWatchCriteria();
    expect(listReads).toBe(CRITERIA_LIST_MAX_SESSIONS + 1);

    asSession("sess-1");
    await getCompanyWatchCriteria();
    expect(listReads).toBe(CRITERIA_LIST_MAX_SESSIONS + 2);
  });
});
