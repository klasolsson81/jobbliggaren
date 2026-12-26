import { beforeEach, describe, expect, it, vi } from "vitest";
import { NextRequest } from "next/server";

const { getFacetCounts } = vi.hoisted(() => ({ getFacetCounts: vi.fn() }));
vi.mock("@/lib/api/job-ads", () => ({ getFacetCounts }));
import { GET } from "./route";

function request(query: string) {
  return new NextRequest(`http://localhost/api/jobb/facet-counts?${query}`);
}

beforeEach(() => {
  getFacetCounts.mockReset().mockResolvedValue({ kind: "ok", data: {} });
});

describe("GET /api/jobb/facet-counts — the occupation-name axis (#2199)", () => {
  // The hook appends one key per name; the route must hand every one of them on,
  // or the counts beside the other dimensions ignore a name pick.
  it("forwards every repeated occupationName", async () => {
    const response = await GET(
      request(
        "dimension=Municipality&occupationName=z5AM_ayf_WcL&occupationName=1jm3_XFQ_TdJ",
      ),
    );

    expect(response.status).toBe(200);
    expect(getFacetCounts).toHaveBeenCalledTimes(1);
    expect(getFacetCounts).toHaveBeenCalledWith(
      "Municipality",
      expect.objectContaining({
        occupationName: ["z5AM_ayf_WcL", "1jm3_XFQ_TdJ"],
      }),
    );
  });

  it("accepts the OccupationName dimension itself", async () => {
    await GET(request("dimension=OccupationName&occupationGroup=DJh5_yyF_hEM"));

    expect(getFacetCounts).toHaveBeenCalledWith(
      "OccupationName",
      expect.objectContaining({
        occupationName: [],
        occupationGroup: ["DJh5_yyF_hEM"],
      }),
    );
  });
});

describe("GET /api/jobb/facet-counts — the junior filter (#2261)", () => {
  // The hook writes junior=true, and the other dimensions' counts must count the list's own WHERE.
  it("forwards junior=true as on", async () => {
    await GET(request("dimension=Municipality&junior=true"));
    expect(getFacetCounts).toHaveBeenCalledWith(
      "Municipality",
      expect.objectContaining({ junior: true }),
    );
  });

  it.each(["", "junior=on", "junior=1", "junior=false"])(
    "treats anything but 'true' as off (%s)",
    async (query) => {
      await GET(request(`dimension=Municipality&${query}`));
      expect(getFacetCounts).toHaveBeenCalledWith(
        "Municipality",
        expect.objectContaining({ junior: false }),
      );
    },
  );
});

describe("GET /api/jobb/facet-counts — the employer filter (#2073)", () => {
  it("forwards every repeated employer", async () => {
    await GET(request("dimension=Municipality&employer=5566010101&employer=5566020202"));
    expect(getFacetCounts).toHaveBeenCalledWith(
      "Municipality",
      expect.objectContaining({ employer: ["5566010101", "5566020202"] }),
    );
  });
});

describe("GET /api/jobb/facet-counts — the view choices (#2565)", () => {
  it("forwards every one of them", async () => {
    await GET(
      request(
        "dimension=Municipality&matchGrades=Good&matchGrades=Strong&includeRelated=true&onlyMatched=true&hideApplied=true",
      ),
    );
    expect(getFacetCounts).toHaveBeenCalledWith(
      "Municipality",
      expect.objectContaining({
        matchGrades: ["Good", "Strong"],
        includeRelated: true,
        onlyMatched: true,
        hideApplied: true,
      }),
    );
  });

  it.each(["", "includeRelated=on&onlyMatched=1&hideApplied=false"])(
    "treats anything but 'true' as off (%s)",
    async (query) => {
      await GET(request(`dimension=Municipality&${query}`));
      expect(getFacetCounts).toHaveBeenCalledWith(
        "Municipality",
        expect.objectContaining({ matchGrades: [], includeRelated: false, onlyMatched: false, hideApplied: false }),
      );
    },
  );
});

// #2073 put the chosen employers in this URL, so no cache may keep an answer.
describe("GET /api/jobb/facet-counts — never stored by a cache", () => {
  it.each([
    ["the counts", { kind: "ok", data: {} }, 200],
    ["a missing session", { kind: "unauthorized" }, 401],
    ["a rate limit", { kind: "rateLimited", retryAfterSeconds: 7 }, 429],
    ["a backend error", { kind: "error" }, 502],
  ])("%s", async (_case, result, status) => {
    getFacetCounts.mockResolvedValue(result);
    const response = await GET(request("dimension=Municipality&employer=5560125790"));
    expect(response.status).toBe(status);
    expect(response.headers.get("Cache-Control")).toBe("private, no-store");
    expect(response.headers.get("Retry-After")).toBe(status === 429 ? "7" : null);
  });

  it("an unknown dimension", async () => {
    const response = await GET(request("dimension=Nope&employer=5560125790"));
    expect(response.status).toBe(400);
    expect(response.headers.get("Cache-Control")).toBe("private, no-store");
  });
});
