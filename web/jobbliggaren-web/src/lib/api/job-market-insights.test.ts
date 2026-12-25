import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { jobMarketInsightsFixture } from "@/test/fixtures/job-market-insights";

vi.mock("@/lib/env", () => ({ env: { BACKEND_URL: "http://backend.test" } }));
vi.mock("next/headers", () => ({
  headers: async () => new Headers({ "x-forwarded-for": "203.0.113.9", cookie: "a=b", authorization: "Bearer x" }),
}));

import { getInsightsCsv, getJobMarketInsights } from "./job-market-insights";

const fetchMock = vi.fn<typeof fetch>();
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });

beforeEach(() => {
  fetchMock.mockReset();
  vi.stubGlobal("fetch", fetchMock);
  vi.spyOn(console, "error").mockImplementation(() => {});
});
afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("getJobMarketInsights", () => {
  it("reads the figures uncached, with the visitor's address and no credential", async () => {
    fetchMock.mockResolvedValue(json(jobMarketInsightsFixture()));

    expect(await getJobMarketInsights()).toEqual({ kind: "ok", insights: jobMarketInsightsFixture() });
    const [url, init] = fetchMock.mock.calls[0] ?? [];
    expect(url).toBe("http://backend.test/api/v1/insights/job-market");
    expect(init).toMatchObject({ cache: "no-store", redirect: "manual", headers: { "x-forwarded-for": "203.0.113.9" } });
    expect(Object.keys(init?.headers ?? {})).toEqual(["x-forwarded-for"]);
  });

  it.each([503, 500, 429, 404, 302])("answers a %i as an outage", async (status) => {
    fetchMock.mockResolvedValue(new Response(null, { status }));
    expect(await getJobMarketInsights()).toEqual({ kind: "unavailable" });
  });

  it("answers a network error as an outage", async () => {
    fetchMock.mockRejectedValue(new TypeError("fetch failed"));
    expect(await getJobMarketInsights()).toEqual({ kind: "unavailable" });
  });

  const answer = jobMarketInsightsFixture();
  // The API cannot send any of these today; each row pins that a later mismatch is an outage and never a wrong number.
  it.each([
    ["a week list shorter than weeks", { ...answer, unspecifiedRegion: { ...answer.unspecifiedRegion, weekly: [] } }],
    ["a hidden cell that carries its number", { ...answer, unspecifiedRegion: { ...answer.unspecifiedRegion, period: { state: "withheld", value: 14 } } }],
    ["an unknown cell state", { ...answer, unspecifiedRegion: { ...answer.unspecifiedRegion, period: { state: "estimated" } } }],
    ["a period that starts on no week", { ...answer, period: { ...answer.period, startDate: "2026-11-10" } }],
    ["a period that ends on no week", { ...answer, period: { ...answer.period, endDate: "2026-12-07" } }],
    ["a period of another length than it says", { ...answer, period: { ...answer.period, weekCount: 5 } }],
  ])("answers %s as an outage", async (_, body) => {
    fetchMock.mockResolvedValue(json(body));
    expect(await getJobMarketInsights()).toEqual({ kind: "unavailable" });
  });
});

describe("getInsightsCsv", () => {
  it("answers the API's bytes for the figure, with only the headers it was handed", async () => {
    const bytes = new TextEncoder().encode("\uFEFFvecka;län\r\n");
    fetchMock.mockResolvedValue(new Response(bytes));

    const result = await getInsightsCsv("remote-share-by-week", { "x-forwarded-for": "203.0.113.9" });
    expect(result.kind === "ok" && [...new Uint8Array(result.bytes)]).toEqual([...bytes]);
    expect(fetchMock.mock.calls[0]?.[0]).toBe("http://backend.test/api/v1/insights/job-market/csv/remote-share-by-week");
    expect(fetchMock.mock.calls[0]?.[1]?.headers).toEqual({ "x-forwarded-for": "203.0.113.9" });
  });

  it.each([
    [503, "60", 60],
    [429, "9", 9],
    [503, "99999", 120],
    [500, "60", 30],
    [404, null, 30],
  ])("answers a %i with Retry-After %s as a wait of %i seconds", async (status, retryAfter, seconds) => {
    fetchMock.mockResolvedValue(
      new Response(null, { status, headers: retryAfter === null ? {} : { "retry-after": retryAfter } })
    );
    expect(await getInsightsCsv("new-ads-by-week", {})).toEqual({ kind: "unavailable", retryAfterSeconds: seconds });
  });

  it("answers a read that breaks off as a wait, never as part of a file", async () => {
    const broken = new ReadableStream({ start: (controller) => controller.error(new Error("reset")) });
    fetchMock.mockResolvedValue(new Response(broken));
    expect(await getInsightsCsv("new-ads-by-week", {})).toEqual({ kind: "unavailable", retryAfterSeconds: 30 });
  });
});
