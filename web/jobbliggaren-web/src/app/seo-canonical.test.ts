import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";
import type { Metadata } from "next";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { FILTER_AXES } from "@/lib/job-ads/job-ad-url-contract";
import { SITE_URL } from "@/lib/site-url";
import { notFoundMetadata } from "@/lib/metadata/not-found-title";
import { marketingSitemapLocs } from "@/lib/seo/marketing-sitemap";
import { metadataBlock } from "@/test/metadata-source";
import robots from "./robots";

/**
 * #2092: every indexable public page names itself as its canonical, absolutely, and no
 * layout names one that other routes would inherit.
 *
 * The indexable surface is DERIVED from the filesystem
 * and must equal the set the sitemap lists, so a new public page fails here until it is
 * both listed and self-canonical.
 */

vi.mock("next-intl/server", () => ({
  getTranslations: async () => (key: string) => key,
  getLocale: async () => "sv",
}));

// The junior list's default view is indexable only while the floor holds, which takes a whole list of at least 100 ads.
// A filtered view can hold no row while the floor holds, and the API answers a value or a page it does not have with 404.
const juniorAnswer = vi.hoisted(() => ({ holds: true, filteredToNothing: false, notFound: false }));
vi.mock("@/lib/api/public-junior-it-job-ads", () => ({
  getPublicJuniorItJobAds: async () => {
    if (juniorAnswer.notFound) return { kind: "notFound" };
    const totalCount = juniorAnswer.filteredToNothing ? 0 : juniorAnswer.holds ? 101 : 23;
    return {
      kind: "ok",
      page: {
        rows: { items: [], totalCount, page: 1, pageSize: 20, totalPages: Math.ceil(totalCount / 20) },
        options: { municipalities: [], regions: [], occupationGroups: [], employmentTypes: [], worktimeExtents: [], remote: 0 },
        floorHolds: juniorAnswer.holds,
      },
    };
  },
}));

// The catalogue's metadata reads its page through the cached reader; an empty page 1 is a real answer (a measured zero).
vi.mock("@/lib/api/public-job-ad-catalogue", () => ({
  getPublicJobAdCatalogue: async () => ({
    kind: "ok",
    page: {
      rows: { items: [], totalCount: 0, page: 1, pageSize: 20, totalPages: 0 },
      options: { municipalities: [], regions: [], occupationGroups: [], employmentTypes: [], worktimeExtents: [], remote: 0 },
    },
  }),
}));

// `/insikter` is indexable whenever its figures can be read (#2485).
vi.mock("@/lib/api/job-market-insights", async () => {
  const { jobMarketInsightsFixture } = await import("@/test/fixtures/job-market-insights");
  return { getJobMarketInsights: async () => ({ kind: "ok", insights: jobMarketInsightsFixture() }) };
});

type PageModule = {
  generateMetadata?: (props: { searchParams: Promise<Record<string, string>> }) => Promise<Metadata>;
};

const pages = import.meta.glob("./**/page.tsx");

const PUBLIC_GROUPS = new Set(["(marketing)", "(marketing-inner)"]);
const LOGIN_PAGE = "./(auth)/logga-in/page.tsx";
const JUNIOR_PAGE = "./(public-job)/junior/page.tsx";

/** `./(marketing-inner)/om/page.tsx` is `/om`: a route group adds no URL segment. */
function routeOf(key: string): string {
  return `/${key.split("/").slice(2, -1).join("/")}`;
}

const isOwnPublicJobUrl = (key: string) => key.split("/")[1] === "(public-job)" && key.split("/")[2] !== "publik";

const publicPages = Object.keys(pages)
  .filter((key) => PUBLIC_GROUPS.has(key.split("/")[1] ?? "") || isOwnPublicJobUrl(key))
  .sort((a, b) => routeOf(a).localeCompare(routeOf(b)));

const metadataByKey = new Map<string, Metadata | undefined>();
let juniorMetadata: NonNullable<PageModule["generateMetadata"]> | undefined;

beforeAll(async () => {
  // Importing a page module is slow on a cold transform, so every import happens here,
  // under one generous timeout, and the cases below only read the results.
  for (const key of [...publicPages, LOGIN_PAGE]) {
    const load = pages[key];
    if (load === undefined) throw new Error(`no page module at ${key}`);
    const { generateMetadata } = (await load()) as PageModule;
    if (generateMetadata === undefined) throw new Error(`${key} exports no generateMetadata`);
    metadataByKey.set(key, await generateMetadata({ searchParams: Promise.resolve({}) }));
    if (key === JUNIOR_PAGE) juniorMetadata = generateMetadata;
  }
}, 120_000);

describe("self-canonicals on the indexable public pages (#2092)", () => {
  it("derives exactly the pages the sitemap lists", () => {
    const listed = marketingSitemapLocs()
      .map((url) => (url === SITE_URL ? "/" : url.slice(SITE_URL.length)))
      .sort((a, b) => a.localeCompare(b));

    expect(publicPages.map(routeOf)).toEqual(listed);
  });

  it.each(publicPages)("%s names itself as its absolute canonical", (key) => {
    const route = routeOf(key);

    expect(metadataByKey.get(key)?.alternates?.canonical).toBe(
      route === "/" ? SITE_URL : `${SITE_URL}${route}`
    );
  });

  it("is declared by no layout, so no route inherits a canonical that is not its own", () => {
    const app = dirname(fileURLToPath(import.meta.url));
    const layouts: string[] = [];
    const walk = (dir: string): void => {
      for (const entry of readdirSync(dir, { withFileTypes: true })) {
        const full = join(dir, entry.name);
        if (entry.isDirectory()) walk(full);
        else if (entry.name === "layout.tsx") layouts.push(full);
      }
    };
    walk(app);

    expect(layouts.map((file) => relative(app, file))).toContain("layout.tsx");
    for (const file of layouts) {
      const block = metadataBlock(readFileSync(file, "utf8")) ?? "";
      expect(block, relative(app, file)).not.toMatch(/\b(alternates|canonical)\b/);
    }
  });
});

describe("the junior list's answers beyond its indexable view (ADR 0166, the Amendment 2026-11-22)", () => {
  const view = (searchParams: Record<string, string>) => juniorMetadata!({ searchParams: Promise.resolve(searchParams) });

  const CONCEPT = "PVZL_BQT_XtL";
  const EVERY_AXIS: Record<string, string> = {
    ...Object.fromEntries(FILTER_AXES.map((axis) => [axis, CONCEPT])),
    distans: "on",
    sortBy: "ExpiresAtAsc",
    sida: "2",
  };
  const answering = async (state: Partial<typeof juniorAnswer>, read: () => Promise<Metadata>) => {
    Object.assign(juniorAnswer, state);
    try {
      return await read();
    } finally {
      Object.assign(juniorAnswer, { holds: true, filteredToNothing: false, notFound: false });
    }
  };

  it("indexes the default view while the floor holds (the cases below are not vacuous)", async () => {
    const metadata = await view({});
    expect(metadata.robots).toEqual({ index: true, follow: true });
    expect(metadata.alternates?.canonical).toBe(`${SITE_URL}/junior`);
  });

  const filtered: Record<string, string>[] = [
    ...FILTER_AXES.map((axis) => ({ [axis]: CONCEPT })),
    { distans: "on" },
    { sortBy: "ExpiresAtAsc" },
    { sida: "2" },
    EVERY_AXIS,
  ];
  it.each(filtered.map((params) => [params]))(
    "keeps %j noindex, follow with no canonical while the floor holds",
    async (searchParams) => {
      const metadata = await view(searchParams);
      expect(metadata.robots).toEqual({ index: false, follow: true });
      expect(metadata.alternates?.canonical).toBeUndefined();
    }
  );

  it("keeps a filtered view with no row noindex, follow with no canonical while the floor holds", async () => {
    const metadata = await answering({ filteredToNothing: true }, () => view({ municipality: CONCEPT }));
    expect(metadata.robots).toEqual({ index: false, follow: true });
    expect(metadata.alternates?.canonical).toBeUndefined();
  });

  const refused: Record<string, string>[] = [
    ...FILTER_AXES.map((axis) => ({ [axis]: "Göteborg" })),
    { distans: "true" },
    { sortBy: "Relevance" },
    { sida: "0" },
    { sida: "" },
  ];
  it.each(refused.map((params) => [params]))(
    "titles %j as not found, with no canonical: the page refuses it with a real 404, which no crawler indexes",
    async (searchParams) => {
      const metadata = await view(searchParams);
      expect(metadata).toEqual(await notFoundMetadata());
      expect(metadata.alternates).toBeUndefined();
    }
  );

  it.each([[{ occupationGroup: "zzzz_zzz_zzz" }], [{ sida: "99" }]])(
    "titles %j as not found, with no canonical: the API answers it with a 404, which the page passes on",
    async (searchParams) => {
      const metadata = await answering({ notFound: true }, () => view(searchParams));
      expect(metadata).toEqual(await notFoundMetadata());
      expect(metadata.alternates).toBeUndefined();
    }
  );

  it("keeps the default view noindex with no canonical while the floor fails", async () => {
    const metadata = await answering({ holds: false }, () => view({}));
    expect(metadata.robots).toEqual({ index: false, follow: true });
    expect(metadata.alternates?.canonical).toBeUndefined();
  });
});

describe("/logga-in (#2092)", () => {
  it("is noindex", () => {
    expect(metadataByKey.get(LOGIN_PAGE)?.robots).toMatchObject({ index: false });
  });

  it("is not disallowed in robots.txt, because a crawler must fetch it to read the noindex", () => {
    const { rules } = robots();
    const everyone = (Array.isArray(rules) ? rules : [rules]).find((group) => group.userAgent === "*");
    const disallow = ([] as string[]).concat(everyone?.disallow ?? []);
    const blocks = (path: string): boolean =>
      disallow.some((entry) =>
        entry.endsWith("$") ? path === entry.slice(0, -1) : path.startsWith(entry)
      );

    expect(disallow.length).toBeGreaterThan(0);
    expect(blocks("/logga-in")).toBe(false);
  });
});
