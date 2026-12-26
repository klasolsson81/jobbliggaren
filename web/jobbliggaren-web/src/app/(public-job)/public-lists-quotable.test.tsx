import type { ReactNode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { render } from "@testing-library/react";
import { NextIntlClientProvider } from "next-intl";
import en from "../../../messages/en";
import sv from "../../../messages/sv";
import type { PublicJobAdCatalogueResult } from "@/lib/api/public-job-ad-catalogue";
import type { PublicJuniorItJobAdsResult } from "@/lib/api/public-junior-it-job-ads";
import type { PublicJobAdOptions } from "@/lib/dto/public-job-ad-options";

// The pages' own island and pager need a router and next/link; neither carries an ad value.
vi.mock("next/link", () => ({
  default: ({ href, prefetch, children, ...rest }: { href: string; prefetch?: boolean | null; children: ReactNode }) => (
    <a href={href} data-prefetch={String(prefetch)} {...rest}>
      {children}
    </a>
  ),
}));
const router = vi.hoisted(() => ({ push: vi.fn(), replace: vi.fn() }));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => router,
}));

const getPublicJobAdCatalogue = vi.fn<() => Promise<PublicJobAdCatalogueResult>>();
const getPublicJuniorItJobAds = vi.fn<() => Promise<PublicJuniorItJobAdsResult>>();
vi.mock("@/lib/api/public-job-ad-catalogue", () => ({ getPublicJobAdCatalogue: () => getPublicJobAdCatalogue() }));
vi.mock("@/lib/api/public-junior-it-job-ads", () => ({ getPublicJuniorItJobAds: () => getPublicJuniorItJobAds() }));

import PublicCataloguePage from "./lediga-jobb/page";
import PublicJuniorItPage from "./junior/page";

/**
 * What a search result or an AI answer may quote from the two public lists (#2486; ADR 0176 D9; ADR 0166 W2, W4).
 *
 * The rule is an allow list: in every view and both languages, what stands outside the one `data-nosnippet` block EQUALS
 * the page's fixed copy. A row, a count, a place or a pager that moves out fails here, whatever its markup, and so does
 * a new sentence, which must be added to the list below by hand.
 */
const GBG = "PVZL_BQT_XtL";

/** Every member a row has, each with a value found nowhere else. */
const AD = {
  id: "5e471e10-1111-4222-8333-000000000001",
  title: "Sentineltitel Ett",
  companyName: "Sentinel Namnsson Enskild Firma",
  municipalityName: "Sentinelkommun",
  regionName: "Sentinels län",
  publishedAt: "2019-03-07T08:00:00Z",
  expiresAt: "2019-04-08T21:59:59Z",
};
/** Without a kommun a row shows its län. */
const AD_WITHOUT_KOMMUN = { ...AD, id: "5e471e10-1111-4222-8333-000000000002", title: "Sentineltitel Två", municipalityName: null };

const OPTIONS: PublicJobAdOptions = {
  municipalities: [{ conceptId: GBG, name: "Valkommun", count: 731 }],
  regions: [{ conceptId: "zdoY_6u5_Krt", name: "Valbara län", count: 732 }],
  occupationGroups: [{ conceptId: "DJh5_yyF_hEM", name: "Valbar yrkesgrupp", count: 733 }],
  employmentTypes: [{ conceptId: "kpPX_CNN_gDU", name: "Valbar form", count: 734 }],
  worktimeExtents: [{ conceptId: "6YE1_gAC_R2G", name: "Valbar omfattning", count: 735 }],
  remote: 736,
};

/** What a row or an option puts on the page; the dates are looked for by their year, which every way to write them has. */
const AD_VALUES = [
  AD.id, AD_WITHOUT_KOMMUN.id, AD.title, AD_WITHOUT_KOMMUN.title, AD.companyName, AD.municipalityName, AD.regionName, "2019",
];
const OPTION_VALUES = ["Valkommun", "Valbar", "731", "732", "733", "734", "735", "736"];

const TOTAL = 4321;
/** The total as either language groups it, or ungrouped; a no-break space is written as an entity in the markup. */
const TOTAL_WRITTEN = /4\D{0,6}321/;
const pageOf = (totalCount: number, page: number) => ({
  rows: {
    items: totalCount === 0 ? [] : [AD, AD_WITHOUT_KOMMUN],
    totalCount,
    page,
    pageSize: 20,
    totalPages: Math.ceil(totalCount / 20),
  },
  options: OPTIONS,
});

type Params = Record<string, string>;
type Messages = typeof sv;

const LISTS = {
  "/lediga-jobb": {
    page: (params: Params) => PublicCataloguePage({ searchParams: Promise.resolve(params) }),
    answer: (total: number, page: number) => getPublicJobAdCatalogue.mockResolvedValue({ kind: "ok", page: pageOf(total, page) }),
    band: (m: Messages) => [m.landing.common.catalogueLink, m.publicjob.catalogue.lede],
    quotable: (m: Messages) => [
      m.publicjob.catalogue.juniorLink.replace(/<\/?link>/g, ""),
      m.publicjob.catalogue.about.title,
      m.publicjob.catalogue.about.body,
    ],
    empty: (m: Messages) => [m.publicjob.catalogue.empty.title, m.publicjob.catalogue.empty.body],
    links: ["/junior"],
    /** The whole catalogue is sent without its form (#2394). */
    sendsForm: (params: Params) => "filter" in params || "municipality" in params || "sortBy" in params,
  },
  "/junior": {
    page: (params: Params) => PublicJuniorItPage({ searchParams: Promise.resolve(params) }),
    answer: (total: number, page: number) =>
      getPublicJuniorItJobAds.mockResolvedValue({ kind: "ok", page: { ...pageOf(total, page), floorHolds: false } }),
    band: (m: Messages) => [m.publicjob.junior.title, m.publicjob.junior.lede],
    quotable: (m: Messages) => [m.publicjob.junior.about.title, m.publicjob.junior.about.body],
    empty: (m: Messages) => [m.publicjob.junior.empty.title, m.publicjob.junior.empty.body],
    links: [],
    sendsForm: () => true,
  },
} as const;

const PATHS = ["/lediga-jobb", "/junior"] as const;
const LOCALES = [
  ["sv", sv],
  ["en", en as Messages],
] as const;

const VIEWS: ReadonlyArray<readonly [string, Params, number]> = [
  ["page 1", {}, TOTAL],
  ["a later page", { sida: "7" }, TOTAL],
  ["a filtered view", { municipality: GBG }, TOTAL],
  ["the other order", { sortBy: "ExpiresAtAsc" }, TOTAL],
  ["a filter that no ad matches", { municipality: GBG }, 0],
];
const CASES = PATHS.flatMap((path) =>
  LOCALES.flatMap(([locale, messages]) =>
    [...VIEWS, ...(path === "/lediga-jobb" ? [["the sent form", { filter: "on" }, TOTAL] as const] : [])].map(
      ([view, params, total]) => ({ path, locale, messages, view, params, total })
    )
  )
);

async function mainOf(path: (typeof PATHS)[number], locale: (typeof LOCALES)[number][0], messages: Messages, params: Params, total: number) {
  LISTS[path].answer(total, Number(params.sida ?? 1));
  const { container } = render(
    <NextIntlClientProvider locale={locale} messages={messages} timeZone="Europe/Stockholm">
      {await LISTS[path].page(params)}
    </NextIntlClientProvider>
  );
  // The page renders main and nothing beside or around it, element or bare text, where the allow list would not see it.
  expect(container.childNodes).toHaveLength(1);
  const main = container.firstElementChild!;
  expect(main.tagName).toBe("MAIN");
  return main;
}

/** The page's own text in document order, one entry per element that holds text itself or through a link. */
const textsOf = (root: Element) => [...root.querySelectorAll("h1, h2, h3, p")].map((el) => el.textContent);

beforeEach(() => {
  getPublicJobAdCatalogue.mockReset();
  getPublicJuniorItJobAds.mockReset();
});

describe("what the public lists let a search result or an AI answer quote", () => {
  it.each(CASES)("$path, $locale, $view: exactly the fixed copy, and the ads' values inside the block", async (c) => {
    const list = LISTS[c.path];
    const main = await mainOf(c.path, c.locale, c.messages, c.params, c.total);

    const blocks = main.querySelectorAll("[data-nosnippet]");
    expect(blocks).toHaveLength(1);
    const block = blocks[0]!;
    // The attribute works on div, span and section only.
    expect(block.tagName).toBe("DIV");
    const inside = block.outerHTML;
    block.remove();

    const allowed = [...list.band(c.messages), ...list.quotable(c.messages)];
    expect(textsOf(main)).toEqual(allowed);
    expect(main.textContent).toBe(allowed.join(""));
    expect([...main.querySelectorAll("a")].map((a) => a.getAttribute("href"))).toEqual(list.links);
    expect(main.querySelector("ol, ul, li, time, form, details, nav, script, template")).toBeNull();

    // The values are on the page, so their absence outside is not because the view never had them. An attribute counts too.
    const carried = [...(c.total > 0 ? AD_VALUES : []), ...(list.sendsForm(c.params) ? OPTION_VALUES : [])];
    for (const value of carried) expect(inside, `${value} inside`).toContain(value);
    for (const value of [...AD_VALUES, ...OPTION_VALUES]) expect(main.outerHTML, `${value} outside`).not.toContain(value);
    if (c.total > 0) expect(inside).toMatch(TOTAL_WRITTEN);
    expect(main.outerHTML).not.toMatch(TOTAL_WRITTEN);
  });

  it.each(PATHS.flatMap((path) => LOCALES.map(([locale, messages]) => ({ path, locale, messages }))))(
    "$path, $locale: a list with no ad at all is the empty state alone, without the passage",
    async ({ path, locale, messages }) => {
      const main = await mainOf(path, locale, messages, {}, 0);

      const allowed = [...LISTS[path].band(messages), ...LISTS[path].empty(messages)];
      expect(textsOf(main)).toEqual(allowed);
      expect(main.textContent).toBe(allowed.join(""));
    }
  );

  it.each(PATHS)("%s: the passage is a section after the block, named by its heading", async (path) => {
    const main = await mainOf(path, "sv", sv, {}, TOTAL);

    const passage = main.querySelector("[data-nosnippet]")!.nextElementSibling!;
    expect(passage.tagName).toBe("SECTION");
    expect(passage.parentElement!.lastElementChild).toBe(passage);
    const heading = passage.querySelector("h2")!;
    expect(passage.getAttribute("aria-labelledby")).toBe(heading.id);
  });

  it.each(LOCALES)("%s: the quotable copy holds no digit, which a count or a date would need", (_locale, messages) => {
    for (const path of PATHS) {
      for (const text of [...LISTS[path].band(messages), ...LISTS[path].quotable(messages)]) expect(text).not.toMatch(/\d/);
    }
  });
});
