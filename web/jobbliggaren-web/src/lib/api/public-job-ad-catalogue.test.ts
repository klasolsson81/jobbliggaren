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

import { getPublicJobAdCatalogue } from "./public-job-ad-catalogue";
import { forwardedHeaders } from "@/lib/http/forwarded-headers";
import { WHOLE_PUBLIC_LIST, type PublicListQuery } from "@/lib/job-ads/public-list-query";

const SENTINEL_NAME = "Sentinel Namnsson";
const fetchMock = vi.fn<typeof fetch>();

const ROW = {
  id: "0b0b0b0b-1111-4222-8333-444444444444",
  title: "Sjuksköterska",
  companyName: "Region Exempel",
  municipalityName: "Umeå",
  regionName: "Västerbottens län",
  publishedAt: "2026-10-01T08:00:00+00:00",
  expiresAt: null,
};
const ROWS = { items: [ROW], totalCount: 41, page: 2, pageSize: 20, totalPages: 3 };
const OPTIONS = {
  municipalities: [{ conceptId: "PVZL_BQT_XtL", name: "Göteborg", count: 12 }],
  regions: [],
  occupationGroups: [],
  employmentTypes: [],
  worktimeExtents: [],
  remote: 3,
};
const PAGE = { rows: ROWS, options: OPTIONS };
const page = (n: number): PublicListQuery => ({ ...WHOLE_PUBLIC_LIST, page: n });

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

describe("getPublicJobAdCatalogue", () => {
  it("returns the page", async () => {
    fetchMock.mockResolvedValue(json(PAGE));

    expect(await getPublicJobAdCatalogue(page(2))).toEqual({ kind: "ok", page: PAGE });
  });

  it("parses the empty corpus's page 1, whose totalPages is 0", async () => {
    const empty = { ...PAGE, rows: { items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 } };
    fetchMock.mockResolvedValue(json(empty));

    expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "ok", page: empty });
  });

  it("reads once, per request, uncached, relaying only the forwarded headers and following no redirect", async () => {
    fetchMock.mockResolvedValue(json(PAGE));
    await getPublicJobAdCatalogue(page(2));

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] ?? [];
    expect(url).toBe("http://backend.test/api/v1/public/job-ads/catalogue?sortBy=PublishedAtDesc&page=2");
    expect(init?.cache).toBe("no-store");
    expect(init?.redirect).toBe("manual");
    expect(init?.signal).toBeInstanceOf(AbortSignal);
    expect(Object.keys(init?.headers ?? {}).sort()).toEqual(["x-forwarded-for", "x-forwarded-proto"]);
    expect(init).not.toHaveProperty("next");
    expect(forwardedHeaders).toHaveBeenCalled();
  });

  it.each([404, 400])("reads a %i as a page that does not exist", async (status) => {
    fetchMock.mockResolvedValue(new Response(null, { status }));
    expect(await getPublicJobAdCatalogue(page(9))).toEqual({ kind: "notFound" });
  });

  it.each([429, 500, 502, 503, 504, 301, 401, 403, 410])(
    "reads a %i as unavailable, never as a page that does not exist",
    async (status) => {
      fetchMock.mockResolvedValue(new Response(null, { status, headers: { "Retry-After": "9" } }));
      expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "unavailable" });
    }
  );

  it("reads a network error and a timeout as unavailable", async () => {
    fetchMock.mockRejectedValueOnce(new TypeError("fetch failed"));
    expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "unavailable" });

    fetchMock.mockRejectedValueOnce(new DOMException("timed out", "TimeoutError"));
    expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "unavailable" });
  });

  it("reads a row with a member beyond the seven as unavailable, and logs no value from it", async () => {
    const log = vi.spyOn(console, "error").mockImplementation(() => undefined);
    fetchMock.mockResolvedValue(json({ ...PAGE, rows: { ...ROWS, items: [{ ...ROW, description: SENTINEL_NAME }] } }));

    expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "unavailable" });
    expect(JSON.stringify(log.mock.calls)).not.toContain(SENTINEL_NAME);
  });

  it.each([
    ["the answer", { ...PAGE, asOf: "2026-10-18T12:00:00Z" }],
    ["the rows' page", { ...PAGE, rows: { ...ROWS, asOf: "2026-10-18T12:00:00Z" } }],
    ["the options", { ...PAGE, options: { ...OPTIONS, employers: [] } }],
  ])("reads a key %s does not have as unavailable", async (_where, body) => {
    vi.spyOn(console, "error").mockImplementation(() => undefined);
    fetchMock.mockResolvedValue(json(body));

    expect(await getPublicJobAdCatalogue(page(1))).toEqual({ kind: "unavailable" });
  });

  it("sends the chosen filter with the order and the page, distans as remote=true, and nothing for an axis without a value (#2394)", async () => {
    fetchMock.mockResolvedValue(json(PAGE));
    await getPublicJobAdCatalogue({
      occupationGroup: "Q5DF_juj_8do",
      region: "CifL_Rzy_Mku",
      municipality: null,
      employmentType: "PFZr_Syz_cUq",
      worktimeExtent: "6YE1_gAC_R2G",
      remote: true,
      sortBy: "ExpiresAtAsc",
      page: 2,
    });

    expect(fetchMock.mock.calls[0]?.[0]).toBe(
      "http://backend.test/api/v1/public/job-ads/catalogue?sortBy=ExpiresAtAsc&page=2&occupationGroup=Q5DF_juj_8do&region=CifL_Rzy_Mku" +
        "&employmentType=PFZr_Syz_cUq&worktimeExtent=6YE1_gAC_R2G&remote=true"
    );
  });

  it("lets Next's own control flow through instead of reading it as an outage", async () => {
    const bailout = Object.assign(new Error("Dynamic server usage"), { digest: "DYNAMIC_SERVER_USAGE" });
    fetchMock.mockRejectedValue(bailout);
    await expect(getPublicJobAdCatalogue(page(1))).rejects.toBe(bailout);
  });
});
