import { describe, expect, it } from "vitest";
import { SITE_URL } from "@/lib/site-url";
import { FILTER_AXES } from "./job-ad-url-contract";
import {
  DEFAULT_JUNIOR_IT_QUERY,
  JUNIOR_IT_ORDERS,
  hasJuniorItFilter,
  isIndexableJuniorItView,
  juniorItHref,
  parseJuniorItParams,
  publicJuniorUrl,
  type JuniorItQuery,
} from "./junior-it-params";

const KOMMUN = "PVZL_BQT_XtL";
const query = (changes: Partial<JuniorItQuery> = {}): JuniorItQuery => ({ ...DEFAULT_JUNIOR_IT_QUERY, ...changes });

/** Every member set off its default, one value on each axis. */
const EVERYTHING = query({
  occupationGroup: "Q5DF_juj_8do",
  region: "CifL_Rzy_Mku",
  municipality: KOMMUN,
  employmentType: "PFZr_Syz_cUq",
  worktimeExtent: "6YE1_gAC_R2G",
  remote: true,
  sortBy: "ExpiresAtAsc",
  page: 7,
});

describe("isIndexableJuniorItView", () => {
  it("is true for the default query and false with any one member off its default", () => {
    expect(isIndexableJuniorItView(DEFAULT_JUNIOR_IT_QUERY)).toBe(true);
    for (const axis of FILTER_AXES) expect(isIndexableJuniorItView(query({ [axis]: KOMMUN })), axis).toBe(false);
    expect(isIndexableJuniorItView(query({ remote: true }))).toBe(false);
    for (const sortBy of JUNIOR_IT_ORDERS.filter((order) => order !== "PublishedAtDesc")) {
      expect(isIndexableJuniorItView(query({ sortBy })), sortBy).toBe(false);
    }
    for (const page of [2, 7]) expect(isIndexableJuniorItView(query({ page })), String(page)).toBe(false);
    expect(isIndexableJuniorItView(EVERYTHING)).toBe(false);
  });

  it("is false for a member the default does not have, so a new one is noindex without an edit", () => {
    const widened = { ...DEFAULT_JUNIOR_IT_QUERY, sida: "2" } as unknown as JuniorItQuery;
    expect(isIndexableJuniorItView(widened)).toBe(false);
  });

  it("reads every spelling of the default view as that view", () => {
    for (const params of [
      {},
      { page: "3" },
      { sortBy: "PublishedAtDesc", municipality: "", region: "", distans: "" },
      { utm_source: "x", vidare: "1", q: "utvecklare", employer: "5560125790" },
    ]) {
      const parsed = parseJuniorItParams(params);
      expect(parsed.kind === "query" && isIndexableJuniorItView(parsed.query), JSON.stringify(params)).toBe(true);
    }
  });
});

describe("hasJuniorItFilter", () => {
  it("is true with a value on any axis or distans, and not for the order or the page", () => {
    expect(hasJuniorItFilter(DEFAULT_JUNIOR_IT_QUERY)).toBe(false);
    expect(hasJuniorItFilter(query({ sortBy: "ExpiresAtAsc", page: 3 }))).toBe(false);
    for (const axis of FILTER_AXES) expect(hasJuniorItFilter(query({ [axis]: KOMMUN })), axis).toBe(true);
    expect(hasJuniorItFilter(query({ remote: true }))).toBe(true);
  });
});

describe("publicJuniorUrl", () => {
  it("is the list's bare path on the site, with no query", () => {
    expect(publicJuniorUrl()).toBe(`${SITE_URL}/junior`);
  });
});

describe("parseJuniorItParams", () => {
  it("reads no parameter as the whole list, newest first, page 1", () => {
    expect(parseJuniorItParams({})).toEqual({ kind: "query", query: DEFAULT_JUNIOR_IT_QUERY });
  });

  it("reads the axes, distans and the order by the names /jobb uses, and the page from sida", () => {
    expect(
      parseJuniorItParams({
        occupationGroup: "Q5DF_juj_8do",
        region: "CifL_Rzy_Mku",
        municipality: KOMMUN,
        employmentType: "PFZr_Syz_cUq",
        worktimeExtent: "6YE1_gAC_R2G",
        distans: "on",
        sortBy: "ExpiresAtAsc",
        sida: "7",
      })
    ).toEqual({ kind: "query", query: EVERYTHING });
  });

  it("reads a concept id with a hyphen, as the taxonomy writes some", () => {
    expect(parseJuniorItParams({ municipality: "AvNB-uwa-6n6" })).toEqual({
      kind: "query",
      query: query({ municipality: "AvNB-uwa-6n6" }),
    });
  });

  it("treats an empty axis, distans and order as the defaults, as the GET form sends them", () => {
    const empty = Object.fromEntries([...FILTER_AXES, "distans", "sortBy"].map((key) => [key, ""]));
    expect(parseJuniorItParams(empty)).toEqual({ kind: "query", query: DEFAULT_JUNIOR_IT_QUERY });
  });

  it("ignores every other parameter: a stale page, a free-text query, an employer, a LinkedIn click id", () => {
    expect(
      parseJuniorItParams({ page: "3", q: "junior", employer: "5560125790", occupationName: "x", trk: "x", junior: "on" })
    ).toEqual({ kind: "query", query: DEFAULT_JUNIOR_IT_QUERY });
  });

  it("sends sida=1 on to the same view, and only after every other key passed", () => {
    expect(parseJuniorItParams({ municipality: KOMMUN, sida: "1" })).toEqual({
      kind: "firstPage",
      query: query({ municipality: KOMMUN }),
    });
    expect(parseJuniorItParams({ municipality: "Göteborg", sida: "1" })).toEqual({ kind: "noSuchPage" });
  });

  const refused: ReadonlyArray<Record<string, string | string[]>> = [
    ...FILTER_AXES.flatMap((axis) => [
      { [axis]: ["a", "b"] },
      { [axis]: "Göteborg" },
      { [axis]: "x".repeat(33) },
      { [axis]: "a.b" },
    ]),
    { distans: "true" },
    { distans: ["on", "on"] },
    { sortBy: "Relevance" },
    { sortBy: "MatchDesc" },
    { sortBy: ["ExpiresAtAsc", "ExpiresAtAsc"] },
    { sida: "" },
    { sida: "0" },
    { sida: "02" },
    { sida: "abc" },
    { sida: "99999999999999999999" },
    { sida: ["2", "3"] },
  ];
  it.each(refused.map((params) => [params]))("refuses %j as no such page", (params) => {
    expect(parseJuniorItParams(params)).toEqual({ kind: "noSuchPage" });
  });
});

describe("juniorItHref", () => {
  it("writes the bare path for the defaults", () => {
    expect(juniorItHref(DEFAULT_JUNIOR_IT_QUERY)).toBe("/junior");
  });

  it("writes only what differs from the defaults, in the contract's order with sida last", () => {
    expect(juniorItHref(EVERYTHING)).toBe(
      "/junior?occupationGroup=Q5DF_juj_8do&region=CifL_Rzy_Mku&municipality=PVZL_BQT_XtL&employmentType=PFZr_Syz_cUq" +
        "&worktimeExtent=6YE1_gAC_R2G&distans=on&sortBy=ExpiresAtAsc&sida=7"
    );
    expect(juniorItHref(query({ page: 4 }))).toBe("/junior?sida=4");
    expect(juniorItHref(query({ municipality: KOMMUN, page: 1 }))).toBe("/junior?municipality=PVZL_BQT_XtL");
  });

  it("reads back what it writes", () => {
    for (const written of [EVERYTHING, query({ remote: true, page: 2 }), DEFAULT_JUNIOR_IT_QUERY]) {
      const params = Object.fromEntries(new URL(juniorItHref(written), "https://example.test").searchParams);
      expect(parseJuniorItParams(params)).toEqual({ kind: "query", query: written });
    }
  });
});
