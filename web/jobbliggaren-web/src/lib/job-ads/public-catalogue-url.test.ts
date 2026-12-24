import { describe, expect, it } from "vitest";
import { absoluteUrl } from "@/lib/site-url";
import { FILTER_AXES } from "./job-ad-url-contract";
import {
  isIndexableCatalogueView,
  parsePublicCatalogueParams,
  PUBLIC_CATALOGUE_PATH,
  publicCatalogueHref,
  publicCatalogueUrl,
  publicCatalogueViewHref,
  showsFilterForm,
  WHOLE_CATALOGUE,
  type PublicCatalogueQuery,
} from "./public-catalogue-url";

describe("publicCatalogueHref / publicCatalogueUrl (ADR 0176 F1)", () => {
  it("is the bare path on page 1 and carries sida from page 2", () => {
    expect(PUBLIC_CATALOGUE_PATH).toBe("/lediga-jobb");
    expect(publicCatalogueHref(1)).toBe("/lediga-jobb");
    expect(publicCatalogueHref(2)).toBe("/lediga-jobb?sida=2");
    expect(publicCatalogueHref(2112)).toBe("/lediga-jobb?sida=2112");
  });

  it("makes the absolute form of the same address", () => {
    expect(publicCatalogueUrl(1)).toBe(absoluteUrl("/lediga-jobb"));
    expect(publicCatalogueUrl(3)).toBe(absoluteUrl("/lediga-jobb?sida=3"));
  });
});

describe("publicCatalogueViewHref (#2394)", () => {
  it("carries the filter before the page, and leaves out every default", () => {
    expect(publicCatalogueViewHref(WHOLE_CATALOGUE)).toBe("/lediga-jobb");
    expect(
      publicCatalogueViewHref({ ...WHOLE_CATALOGUE, municipality: "PVZL_BQT_XtL", remote: true, page: 4 })
    ).toBe("/lediga-jobb?municipality=PVZL_BQT_XtL&distans=on&sida=4");
    expect(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, remote: true, sortBy: "ExpiresAtAsc", page: 4 })).toBe(
      "/lediga-jobb?distans=on&sortBy=ExpiresAtAsc&sida=4"
    );
  });

  it("asks for the form with filter=on only where no chosen filter or order brings it", () => {
    expect(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, filterForm: true })).toBe("/lediga-jobb?filter=on");
    expect(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, filterForm: true, page: 4 })).toBe("/lediga-jobb?filter=on&sida=4");
    expect(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, filterForm: true, remote: true })).toBe("/lediga-jobb?distans=on");
    expect(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, filterForm: true, sortBy: "ExpiresAtAsc" })).toBe(
      "/lediga-jobb?sortBy=ExpiresAtAsc"
    );
  });
});

describe("parsePublicCatalogueParams (#2394)", () => {
  it("reads filter=on as the whole list with its form, and an empty or absent key as without", () => {
    expect(parsePublicCatalogueParams({ filter: "on", sida: "2" })).toEqual({
      kind: "query",
      query: { ...WHOLE_CATALOGUE, filterForm: true, page: 2 },
    });
    for (const params of [{}, { filter: "" }, { sortBy: "" }, { sortBy: "PublishedAtDesc" }]) {
      expect(parsePublicCatalogueParams(params), JSON.stringify(params)).toEqual({ kind: "query", query: WHOLE_CATALOGUE });
    }
  });

  it.each([[{ filter: "x" }], [{ filter: ["on", "on"] }], [{ sortBy: "Relevance" }], [{ filter: "on", sida: "0" }]])("refuses %j as no such page", (params) => {
    expect(parsePublicCatalogueParams(params)).toEqual({ kind: "noSuchPage" });
  });
});

describe("showsFilterForm", () => {
  it("is true where the form was asked for or a filter or the other order is chosen", () => {
    expect(showsFilterForm(WHOLE_CATALOGUE)).toBe(false);
    expect(showsFilterForm({ ...WHOLE_CATALOGUE, filterForm: true })).toBe(true);
    expect(showsFilterForm({ ...WHOLE_CATALOGUE, remote: true })).toBe(true);
    expect(showsFilterForm({ ...WHOLE_CATALOGUE, sortBy: "ExpiresAtAsc" })).toBe(true);
  });
});

describe("isIndexableCatalogueView (ADR 0166 trigger 12, #2394)", () => {
  it("is true for every page of the whole catalogue and false under any filter or the other order", () => {
    for (const page of [1, 2, 2112]) expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, page })).toBe(true);
    for (const axis of FILTER_AXES) {
      expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, [axis]: "PVZL_BQT_XtL" }), axis).toBe(false);
    }
    expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, remote: true })).toBe(false);
    expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, filterForm: true })).toBe(false);
    for (const page of [1, 2]) {
      expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, sortBy: "ExpiresAtAsc", page })).toBe(false);
    }
  });

  it("is false for a member the whole list does not have, so a new one is noindex without an edit", () => {
    expect(isIndexableCatalogueView({ ...WHOLE_CATALOGUE, added: "x" } as PublicCatalogueQuery)).toBe(false);
  });
});
