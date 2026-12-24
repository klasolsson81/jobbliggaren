import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { render } from "@testing-library/react";
import { PublicJobAdFilters } from "@/components/job-ads/public-job-ad-filters";
import type { PublicJobAdOptions } from "@/lib/dto/public-job-ad-options";
import { PIN_LIST, PIN_RELATIVE, emittedKeys, keysJudged, pinnedAppSurfaceParameters } from "@/test/edge-log-pin";
import { EDGE_LOG_VERDICT as JOBB } from "./edge-log-verdicts";
import { FILTER_AXES } from "./job-ad-url-contract";
import { EDGE_LOG_VERDICT } from "./public-catalogue-edge-log-verdicts";
import { publicCatalogueViewHref, WHOLE_CATALOGUE, type PublicCatalogueQuery } from "./public-catalogue-url";

/**
 * The public catalogue's half of the edge-log question (#2394), measured as `/junior`'s is
 * (`junior-it-edge-log-inventory.test.ts`): every query key `/lediga-jobb` puts on a request line, through its addresses
 * and its GET form, has a verdict, and a key judged must-not-reach is on the C# pin's app-surface list, which the
 * Caddyfile is checked against. What is asserted is the set of key names; the values only clear the emission gates.
 */
vi.mock("next/navigation", () => ({ useRouter: () => ({ push: vi.fn() }) }));

const MAXIMAL: PublicCatalogueQuery = {
  occupationGroup: "occu_aaa_bbb",
  region: "regi_aaa_bbb",
  municipality: "muni_aaa_bbb",
  employmentType: "empl_aaa_bbb",
  worktimeExtent: "work_aaa_bbb",
  remote: true,
  sortBy: "ExpiresAtAsc",
  filterForm: true,
  page: 3,
};

const OPTIONS: PublicJobAdOptions = {
  municipalities: [],
  regions: [],
  occupationGroups: [],
  employmentTypes: [],
  worktimeExtents: [],
  remote: 0,
};

// `filter` is written only where no filter is chosen, so the writer's keys are read from two views.
const HREF_KEYS: ReadonlySet<string> = new Set([
  ...emittedKeys(publicCatalogueViewHref(MAXIMAL)),
  ...emittedKeys(publicCatalogueViewHref({ ...WHOLE_CATALOGUE, filterForm: true })),
]);
const FORM_KEYS: ReadonlySet<string> = new Set(
  [
    ...render(
      createElement(PublicJobAdFilters, { list: "catalogue", options: OPTIONS, query: MAXIMAL, open: true, showClear: true, status: "" })
    ).container.querySelectorAll("form [name]"),
  ].map((field) => field.getAttribute("name")!)
);
const EMITTED: ReadonlySet<string> = new Set([...HREF_KEYS, ...FORM_KEYS]);

describe("/lediga-jobb key inventory — an edge-log verdict per emitted query key", () => {
  it("emits the axes, distans, sortBy, sida and filter from its writer, and all but sida from its form", () => {
    expect([...HREF_KEYS]).toEqual([...FILTER_AXES, "distans", "sortBy", "sida", "filter"]);
    expect([...FORM_KEYS].sort()).toEqual([...FILTER_AXES, "distans", "sortBy", "filter"].sort());
  });

  it("gives every emitted key a verdict, /jobb's own for all but sida and filter, and keeps none for a key it does not emit", () => {
    expect(Object.keys(EDGE_LOG_VERDICT).sort()).toEqual([...EMITTED].sort());
    for (const key of [...EMITTED].filter((k) => k !== "sida" && k !== "filter")) {
      expect(EDGE_LOG_VERDICT[key], key).toBe(JOBB[key]);
    }
  });

  it("judges the occupation group must-not-reach, since some of its values reveal a faith (#2294), and pins it", () => {
    const mustNotReach = keysJudged(EDGE_LOG_VERDICT, "must-not-reach-a-stored-log-post");
    expect(mustNotReach).toContain("occupationGroup");
    const pinned = pinnedAppSurfaceParameters();
    for (const key of mustNotReach) {
      expect(pinned, `"${key}" is judged must-not-reach but ${PIN_RELATIVE} does not list it in ${PIN_LIST}`).toContain(key);
    }
    for (const name of pinned.filter((n) => EMITTED.has(n))) expect(mustNotReach, name).toContain(name);
  });
});
