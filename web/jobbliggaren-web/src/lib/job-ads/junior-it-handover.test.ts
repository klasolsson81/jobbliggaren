import { describe, expect, it } from "vitest";
import { juniorItHandover } from "./junior-it-handover";
import { DEFAULT_JUNIOR_IT_QUERY, juniorItHref, parseJuniorItParams, type JuniorItQuery } from "./junior-it-params";
import { buildJobbHref } from "./search-params";

const GOTEBORG = "PVZL_BQT_XtL";
const EVERY_AXIS =
  "occupationGroup=Q5DF_juj_8do&region=CifL_Rzy_Mku&municipality=PVZL_BQT_XtL&employmentType=PFZr_Syz_cUq" +
  "&worktimeExtent=6YE1_gAC_R2G";

const handover = (pathAndQuery: string) => juniorItHandover(new URL(pathAndQuery, "https://app.test"));

describe("juniorItHandover", () => {
  it("sends the bare list to its own address and to /jobb with the filter alone", () => {
    expect(handover("/junior")).toEqual({ junior: "/junior", jobb: "/jobb?junior=on" });
  });

  it("carries the kommun and the order to /jobb, and the page only on the list's own address", () => {
    expect(handover(`/junior?sida=3&sortBy=ExpiresAtAsc&municipality=${GOTEBORG}`)).toEqual({
      junior: `/junior?municipality=${GOTEBORG}&sortBy=ExpiresAtAsc&sida=3`,
      jobb: `/jobb?municipality=${GOTEBORG}&junior=on&sortBy=ExpiresAtAsc`,
    });
  });

  it("carries every axis and distans to /jobb under /jobb's names (#2297)", () => {
    expect(handover(`/junior?${EVERY_AXIS}&distans=on&sortBy=ExpiresAtAsc&sida=2`)).toEqual({
      junior: `/junior?${EVERY_AXIS}&distans=on&sortBy=ExpiresAtAsc&sida=2`,
      jobb: `/jobb?${EVERY_AXIS}&distans=on&junior=on&sortBy=ExpiresAtAsc`,
    });
  });

  it("sends sida=1 on with the list's address on its first page", () => {
    expect(handover(`/junior?municipality=${GOTEBORG}&sida=1`)).toEqual({
      junior: `/junior?municipality=${GOTEBORG}`,
      jobb: `/jobb?municipality=${GOTEBORG}&junior=on`,
    });
  });

  it("writes neither address with the default order, an empty axis or an empty distans", () => {
    expect(handover("/junior?sortBy=PublishedAtDesc&municipality=&region=&distans=")).toEqual({
      junior: "/junior",
      jobb: "/jobb?junior=on",
    });
  });

  it("leaves behind every key the page does not read: the bounce's marker, a click id, a campaign tag", () => {
    expect(handover(`/junior?vidare=1&fbclid=IwAR0abc&utm_source=linkedin&municipality=${GOTEBORG}`)).toEqual({
      junior: `/junior?municipality=${GOTEBORG}`,
      jobb: `/jobb?municipality=${GOTEBORG}&junior=on`,
    });
  });

  it.each([
    "q=utvecklare",
    "employer=5560125790",
    "occupationName=rQds_YGd_quU",
    "parkedOccupationGroup=Q5DF_juj_8do",
    "parkedOccupationName=rQds_YGd_quU",
    "parkedRegion=CifL_Rzy_Mku",
    "parkedMunicipality=PVZL_BQT_XtL",
    "parkedEmploymentType=PFZr_Syz_cUq",
    "parkedDistans=on",
    "matchGrades=Strong",
    "commit=1",
    "page=4",
    "pageSize=50",
    "junior=off",
    "okand=1",
  ])("never carries %s to /jobb", (extra) => {
    const result = handover(`/junior?municipality=${GOTEBORG}&${extra}`);
    expect(result?.jobb).toBe(`/jobb?municipality=${GOTEBORG}&junior=on`);
    expect(result?.junior).toBe(`/junior?municipality=${GOTEBORG}`);
  });

  it.each([
    ["a repeated kommun", `/junior?municipality=${GOTEBORG}&municipality=AvNB_uwa_6n6`],
    ["a repeated group", "/junior?occupationGroup=Q5DF_juj_8do&occupationGroup=Q5DF_juj_8do"],
    ["a repeated distans", "/junior?distans=on&distans=on"],
    ["a repeated order", "/junior?sortBy=ExpiresAtAsc&sortBy=ExpiresAtAsc"],
    ["a kommun id with other characters", "/junior?municipality=G%C3%B6teborg"],
    ["a group id with other characters", "/junior?occupationGroup=a.b"],
    ["distans with another value", "/junior?distans=true"],
    ["sida 0", "/junior?sida=0"],
    ["an empty sida", "/junior?sida="],
    ["a sida that is not a whole number", "/junior?sida=2.5"],
    ["an order /junior does not offer", "/junior?sortBy=PublishedAtAsc"],
  ])("refuses %s, as the page does with its 404", (_label, pathAndQuery) => {
    expect(handover(pathAndQuery)).toBeNull();
    const url = new URL(pathAndQuery, "https://app.test");
    const nextShape = Object.fromEntries(
      [...new Set(url.searchParams.keys())].map((key) => {
        const values = url.searchParams.getAll(key);
        return [key, values.length === 1 ? values[0] : values];
      })
    );
    expect(parseJuniorItParams(nextShape).kind).toBe("noSuchPage");
  });

  it.each(["/junior/x", "/juniorjobb", "/admin/juniorjobb", "/jobb", "/Junior", "/"])("ignores %s", (path) => {
    expect(handover(path)).toBeNull();
  });

  it("builds the list's address with the page's own writer and /jobb's with /jobb's own", () => {
    const query: JuniorItQuery = {
      ...DEFAULT_JUNIOR_IT_QUERY,
      region: "CifL_Rzy_Mku",
      municipality: GOTEBORG,
      remote: true,
      sortBy: "ExpiresAtAsc",
      page: 2,
    };
    const result = handover(juniorItHref(query));

    expect(result?.junior).toBe(juniorItHref(query));
    expect(result?.jobb).toBe(
      buildJobbHref({
        q: "",
        occupationGroup: [],
        occupationName: [],
        region: ["CifL_Rzy_Mku"],
        municipality: [GOTEBORG],
        remote: true,
        junior: true,
        employmentType: [],
        worktimeExtent: [],
        matchGrades: [],
        sortBy: query.sortBy,
      })
    );
  });

  it("puts no key on /jobb but the six axes, the filter and the order", () => {
    const jobb = new URL(
      handover(`/junior?${EVERY_AXIS}&distans=on&sortBy=ExpiresAtAsc&sida=9&q=x&employer=5560125790`)?.jobb ?? "",
      "https://app.test"
    );

    expect(jobb.pathname).toBe("/jobb");
    expect([...jobb.searchParams.keys()].sort()).toEqual(
      ["occupationGroup", "region", "municipality", "employmentType", "worktimeExtent", "distans", "junior", "sortBy"].sort()
    );
  });
});
