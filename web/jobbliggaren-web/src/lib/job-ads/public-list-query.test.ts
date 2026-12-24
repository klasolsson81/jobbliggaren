import { describe, expect, it } from "vitest";
import { FILTER_AXES } from "./job-ad-url-contract";
import {
  hasPublicChoice,
  hasPublicFilter,
  isSameView,
  parsePublicListParams,
  publicListApiSearch,
  publicListHref,
  WHOLE_PUBLIC_LIST,
  type PublicListQuery,
} from "./public-list-query";

const KOMMUN = "PVZL_BQT_XtL";
const query = (changes: Partial<PublicListQuery> = {}): PublicListQuery => ({ ...WHOLE_PUBLIC_LIST, ...changes });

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
const EVERY_AXIS =
  "occupationGroup=Q5DF_juj_8do&region=CifL_Rzy_Mku&municipality=PVZL_BQT_XtL&employmentType=PFZr_Syz_cUq&worktimeExtent=6YE1_gAC_R2G";

describe("hasPublicFilter", () => {
  it("is true with a value on any axis or distans, and not for the page or the order", () => {
    expect(hasPublicFilter(WHOLE_PUBLIC_LIST)).toBe(false);
    expect(hasPublicFilter(query({ page: 3, sortBy: "ExpiresAtAsc" }))).toBe(false);
    for (const axis of FILTER_AXES) expect(hasPublicFilter(query({ [axis]: KOMMUN })), axis).toBe(true);
    expect(hasPublicFilter(query({ remote: true }))).toBe(true);
  });
});

describe("hasPublicChoice", () => {
  it("is true with a filter or the other order, and not for the page", () => {
    expect(hasPublicChoice(query({ page: 3 }))).toBe(false);
    expect(hasPublicChoice(query({ remote: true }))).toBe(true);
    expect(hasPublicChoice(query({ sortBy: "ExpiresAtAsc" }))).toBe(true);
  });
});

describe("parsePublicListParams", () => {
  it("reads the axes, distans, the order and sida, and an empty value as none", () => {
    expect(parsePublicListParams({})).toEqual({ kind: "query", query: WHOLE_PUBLIC_LIST });
    expect(parsePublicListParams(Object.fromEntries([...FILTER_AXES, "distans", "sortBy"].map((key) => [key, ""])))).toEqual({
      kind: "query",
      query: WHOLE_PUBLIC_LIST,
    });
    expect(parsePublicListParams(Object.fromEntries(new URLSearchParams(`${EVERY_AXIS}&distans=on&sortBy=ExpiresAtAsc&sida=7`)))).toEqual({
      kind: "query",
      query: EVERYTHING,
    });
  });

  it("sends sida=1 on to the same view, and only after every other key passed", () => {
    expect(parsePublicListParams({ municipality: KOMMUN, sida: "1" })).toEqual({
      kind: "firstPage",
      query: query({ municipality: KOMMUN }),
    });
    expect(parsePublicListParams({ municipality: "Göteborg", sida: "1" })).toEqual({ kind: "noSuchPage" });
  });
});

describe("publicListHref", () => {
  it("writes the bare path for the whole list, and only what differs from it, in the contract's order with sida last", () => {
    expect(publicListHref("/lista", WHOLE_PUBLIC_LIST)).toBe("/lista");
    expect(publicListHref("/lista", EVERYTHING)).toBe(`/lista?${EVERY_AXIS}&distans=on&sortBy=ExpiresAtAsc&sida=7`);
    expect(publicListHref("/lista", query({ page: 2 }), { filter: "on" })).toBe("/lista?filter=on&sida=2");
  });

  it("writes an address its own parser reads back as the same view", () => {
    const search = new URL(publicListHref("/lista", EVERYTHING), "https://example.test").searchParams;
    expect(parsePublicListParams(Object.fromEntries(search))).toEqual({ kind: "query", query: EVERYTHING });
  });
});

describe("publicListApiSearch", () => {
  it("writes the order and the page, then the chosen axes and remote=true", () => {
    expect(publicListApiSearch(query({ page: 3 }))).toBe("sortBy=PublishedAtDesc&page=3");
    expect(publicListApiSearch(EVERYTHING)).toBe(`sortBy=ExpiresAtAsc&page=7&${EVERY_AXIS}&remote=true`);
  });
});

describe("isSameView", () => {
  it("compares every member either view has", () => {
    expect(isSameView(EVERYTHING, { ...EVERYTHING })).toBe(true);
    expect(isSameView(EVERYTHING, { ...EVERYTHING, page: 8 })).toBe(false);
    expect(isSameView(WHOLE_PUBLIC_LIST, { ...WHOLE_PUBLIC_LIST, added: "x" } as PublicListQuery)).toBe(false);
    expect(isSameView({ ...WHOLE_PUBLIC_LIST, added: "x" } as PublicListQuery, WHOLE_PUBLIC_LIST)).toBe(false);
  });
});
