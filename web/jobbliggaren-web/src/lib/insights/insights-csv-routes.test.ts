import { beforeEach, describe, expect, it, vi } from "vitest";
import { createTranslator } from "next-intl";
import sv from "../../../messages/sv";
import type { InsightsCsvResult } from "@/lib/api/job-market-insights";
import { INSIGHTS_CSV_FILES, INSIGHTS_FIGURES, occupationAdsHref } from "./insights-urls";
import { parsePublicCatalogueParams } from "@/lib/job-ads/public-catalogue-url";

const getInsightsCsv = vi.fn<(figure: string, forwarded: Record<string, string>) => Promise<InsightsCsvResult>>();
vi.mock("@/lib/api/job-market-insights", () => ({
  getInsightsCsv: (figure: string, forwarded: Record<string, string>) => getInsightsCsv(figure, forwarded),
}));

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace: string) =>
    createTranslator({ locale: "sv", messages: sv as never, namespace: namespace as never }),
}));

type RouteModule = { GET: (request: Request) => Promise<Response> };
const routes = import.meta.glob<RouteModule>("../../app/*/insikter/*/route.ts");
const fileOf = (path: string) => path.split("/").at(-2)!;
const request = () =>
  new Request("https://app.test/insikter/x.csv?figure=other", {
    headers: { "x-forwarded-for": "203.0.113.9", cookie: "a=b" },
  });

beforeEach(() => getInsightsCsv.mockReset());

describe("the CSV files under /insikter (#2485)", () => {
  it("has one route per figure, at the address the page links to", () => {
    expect(Object.keys(routes).map(fileOf).sort()).toEqual(Object.values(INSIGHTS_CSV_FILES).sort());
  });

  it.each(INSIGHTS_FIGURES)("serves %s as the API's own bytes, a noindexed download", async (figure) => {
    const file = INSIGHTS_CSV_FILES[figure];
    const { GET } = await routes[Object.keys(routes).find((path) => fileOf(path) === file)!]!();
    const bytes = new TextEncoder().encode("\uFEFFlän;antal\r\nSkåne län;12\r\n");
    getInsightsCsv.mockResolvedValue({ kind: "ok", bytes: bytes.buffer });

    const res = await GET(request());
    expect(getInsightsCsv).toHaveBeenCalledExactlyOnceWith(figure, { "x-forwarded-for": "203.0.113.9" });
    expect(res.status).toBe(200);
    expect([...new Uint8Array(await res.arrayBuffer())]).toEqual([...bytes]);
    expect(res.headers.get("content-type")).toBe("text/csv; charset=utf-8");
    expect(res.headers.get("content-disposition")).toBe(`attachment; filename="jobbliggaren-${file}"`);
    expect(res.headers.get("x-robots-tag")).toBe("noindex");
    expect(res.headers.get("cache-control")).toBe("no-store");

    getInsightsCsv.mockResolvedValue({ kind: "unavailable", retryAfterSeconds: 60 });
    const outage = await GET(request());
    expect(outage.status).toBe(503);
    expect(outage.headers.get("retry-after")).toBe("60");
    expect(outage.headers.get("x-robots-tag")).toBe("noindex");
    expect(outage.headers.get("content-type")).toBe("text/plain; charset=utf-8");
    expect(outage.headers.get("content-disposition")).toBeNull();
    expect(await outage.text()).toBe("Filen kunde inte hämtas. Försök igen om en stund.");
  });
});

describe("occupationAdsHref", () => {
  it.each([
    ["CifL_Rzy_Mku", "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx&region=CifL_Rzy_Mku"],
    [null, "/lediga-jobb?occupationGroup=Z8ci_bBE_tmx"],
  ])("with region %s is an address the open list reads as that filter", (region, href) => {
    expect(occupationAdsHref("Z8ci_bBE_tmx", region)).toBe(href);
    const params = Object.fromEntries(new URL(href, "https://app.test").searchParams);
    expect(parsePublicCatalogueParams(params)).toMatchObject({
      kind: "query",
      query: { occupationGroup: "Z8ci_bBE_tmx", region },
    });
  });
});
