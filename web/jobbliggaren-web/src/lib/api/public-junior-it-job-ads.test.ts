import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

vi.mock("@/lib/env", () => ({ env: { BACKEND_URL: "http://backend.test" } }));
vi.mock("@/lib/http/forwarded-headers", () => ({
  forwardedHeaders: vi.fn(async () => ({ "x-forwarded-for": "203.0.113.9", "x-forwarded-proto": "https" })),
}));
// `cache()` is a request-scope memo in a Server Component; here it must not hide a second call.
vi.mock("react", async (importOriginal) => ({
  ...(await importOriginal<typeof import("react")>()),
  cache: <T,>(fn: T) => fn,
}));

import { getPublicJuniorItJobAds } from "./public-junior-it-job-ads";
import { forwardedHeaders } from "@/lib/http/forwarded-headers";
import { DEFAULT_JUNIOR_IT_QUERY, type JuniorItQuery } from "@/lib/job-ads/junior-it-params";

const query = (changes: Partial<JuniorItQuery> = {}): JuniorItQuery => ({ ...DEFAULT_JUNIOR_IT_QUERY, ...changes });
const GOTEBORG_PAGE_2 = query({ municipality: "PVZL_BQT_XtL", sortBy: "ExpiresAtAsc", page: 2 });

const SENTINEL_NAME = "Sentinel Namnsson";
const fetchMock = vi.fn<typeof fetch>();

const ROW = {
  id: "0c0c0c0c-1111-4222-8333-444444444444",
  title: "Junior utvecklare",
  companyName: "Exempel AB",
  municipalityName: "Göteborg",
  regionName: "Västra Götalands län",
  publishedAt: "2026-11-10T08:00:00+00:00",
  expiresAt: "2026-12-10T22:59:59+00:00",
};
const OPTION = { conceptId: "PVZL_BQT_XtL", name: "Göteborg", count: 41 };
const ANSWER = {
  rows: { items: [ROW], totalCount: 41, page: 2, pageSize: 20, totalPages: 3 },
  options: {
    municipalities: [OPTION],
    regions: [{ conceptId: "zdoY_6u5_Krt", name: "Västra Götalands län", count: 41 }],
    occupationGroups: [{ conceptId: "DJh5_yyF_hEM", name: "Mjukvaru- och systemutvecklare m.fl.", count: 41 }],
    employmentTypes: [{ conceptId: "PFZr_Syz_cUq", name: "Vanlig anställning", count: 41 }],
    worktimeExtents: [{ conceptId: "6YE1_gAC_R2G", name: "Heltid", count: 41 }],
    remote: 3,
  },
  floorHolds: false,
};

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json" } });
}

beforeEach(() => {
  fetchMock.mockReset();
  vi.stubGlobal("fetch", fetchMock);
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("getPublicJuniorItJobAds", () => {
  it("returns the page and the options", async () => {
    fetchMock.mockResolvedValue(json(ANSWER));

    expect(await getPublicJuniorItJobAds(GOTEBORG_PAGE_2)).toEqual({ kind: "ok", page: ANSWER });
  });

  it("parses a row without a last publication day, a kommun or a län", async () => {
    const answer = {
      ...ANSWER,
      rows: { ...ANSWER.rows, items: [{ ...ROW, expiresAt: null, municipalityName: null, regionName: null }] },
    };
    fetchMock.mockResolvedValue(json(answer));

    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "ok", page: answer });
  });

  it("reads once, per request, uncached, relaying only the forwarded headers and following no redirect", async () => {
    fetchMock.mockResolvedValue(json(ANSWER));
    await getPublicJuniorItJobAds(GOTEBORG_PAGE_2);

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] ?? [];
    expect(url).toBe(
      "http://backend.test/api/v1/public/job-ads/junior?sortBy=ExpiresAtAsc&page=2&municipality=PVZL_BQT_XtL"
    );
    expect(init?.cache).toBe("no-store");
    expect(init?.redirect).toBe("manual");
    expect(init?.signal).toBeInstanceOf(AbortSignal);
    expect(Object.keys(init?.headers ?? {}).sort()).toEqual(["x-forwarded-for", "x-forwarded-proto"]);
    expect(init).not.toHaveProperty("next");
    expect(forwardedHeaders).toHaveBeenCalled();
  });

  it("sends no kommun when every kommun is asked for", async () => {
    fetchMock.mockResolvedValue(json(ANSWER));
    await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY);

    expect(fetchMock.mock.calls[0]?.[0]).toBe("http://backend.test/api/v1/public/job-ads/junior?sortBy=PublishedAtDesc&page=1");
  });

  it("sends every axis under its own name and distans as remote=true, after the order and the page, and never sida", async () => {
    fetchMock.mockResolvedValue(json(ANSWER));
    await getPublicJuniorItJobAds(
      query({
        occupationGroup: "DJh5_yyF_hEM",
        region: "zdoY_6u5_Krt",
        municipality: "PVZL_BQT_XtL",
        employmentType: "PFZr_Syz_cUq",
        worktimeExtent: "6YE1_gAC_R2G",
        remote: true,
        page: 3,
      })
    );

    expect(fetchMock.mock.calls[0]?.[0]).toBe(
      "http://backend.test/api/v1/public/job-ads/junior?sortBy=PublishedAtDesc&page=3&occupationGroup=DJh5_yyF_hEM" +
        "&region=zdoY_6u5_Krt&municipality=PVZL_BQT_XtL&employmentType=PFZr_Syz_cUq&worktimeExtent=6YE1_gAC_R2G" +
        "&remote=true"
    );
  });

  it.each([404, 400])("reads a %i as a page that does not exist", async (status) => {
    fetchMock.mockResolvedValue(new Response(null, { status }));
    expect(await getPublicJuniorItJobAds(query({ page: 9 }))).toEqual({ kind: "notFound" });
  });

  it.each([404, 400])("writes nothing to the console on a %i, so a chosen value reaches no log line", async (status) => {
    const written = [
      vi.spyOn(console, "log"),
      vi.spyOn(console, "info"),
      vi.spyOn(console, "warn"),
      vi.spyOn(console, "error"),
      vi.spyOn(console, "debug"),
    ];
    fetchMock.mockResolvedValue(new Response(null, { status }));
    await getPublicJuniorItJobAds(query({ municipality: "Qm2297_markor_x" }));

    for (const spy of written) expect(spy).not.toHaveBeenCalled();
  });

  it.each([429, 500, 502, 503, 504, 301, 401, 403, 410])(
    "reads a %i as unavailable, never as a page that does not exist",
    async (status) => {
      fetchMock.mockResolvedValue(new Response(null, { status, headers: { "Retry-After": "9" } }));
      expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });
    }
  );

  it("reads a network error and a timeout as unavailable", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("fetch failed"));
    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });

    fetchMock.mockRejectedValueOnce(new DOMException("timed out", "TimeoutError"));
    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });
  });

  it("reads a row with a member beyond the seven as unavailable, and logs no value from it", async () => {
    const log = vi.spyOn(console, "error").mockImplementation(() => undefined);
    const answer = { ...ANSWER, rows: { ...ANSWER.rows, items: [{ ...ROW, description: SENTINEL_NAME }] } };
    fetchMock.mockResolvedValue(json(answer));

    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });
    expect(JSON.stringify(log.mock.calls)).not.toContain(SENTINEL_NAME);
  });

  it.each([
    ["an envelope key", { ...ANSWER, asOf: "2026-11-19T12:00:00Z" }],
    ["a page key", { ...ANSWER, rows: { ...ANSWER.rows, asOf: "x" } }],
    [
      "an option key keyed by employer",
      { ...ANSWER, options: { ...ANSWER.options, municipalities: [{ ...OPTION, employer: SENTINEL_NAME }] } },
    ],
    ["an axis of options keyed by employer", { ...ANSWER, options: { ...ANSWER.options, employers: [OPTION] } }],
    [
      "an option whose concept id is no concept id",
      { ...ANSWER, options: { ...ANSWER.options, municipalities: [{ ...OPTION, conceptId: "<b>x</b>" }] } },
    ],
    ["an option with a negative count", { ...ANSWER, options: { ...ANSWER.options, municipalities: [{ ...OPTION, count: -1 }] } }],
  ])("reads %s beyond the delivered set as unavailable", async (_label, answer) => {
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    fetchMock.mockResolvedValue(json(answer));

    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });
  });

  it.each([
    ["without the floor's outcome", Object.fromEntries(Object.entries(ANSWER).filter(([key]) => key !== "floorHolds"))],
    ["with a floor that is not a boolean", { ...ANSWER, floorHolds: "true" }],
    ["with a count where the floor's outcome belongs", { ...ANSWER, floorHolds: 71 }],
  ])("reads an answer %s as unavailable, so it is never indexed", async (_label, answer) => {
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    fetchMock.mockResolvedValue(json(answer));

    expect(await getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).toEqual({ kind: "unavailable" });
  });

  it("lets Next's own control flow through instead of reading it as an outage", async () => {
    const bailout = Object.assign(new Error("Dynamic server usage"), { digest: "DYNAMIC_SERVER_USAGE" });
    fetchMock.mockRejectedValue(bailout);
    await expect(getPublicJuniorItJobAds(DEFAULT_JUNIOR_IT_QUERY)).rejects.toBe(bailout);
  });
});
