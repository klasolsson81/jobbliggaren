import { createElement } from "react";
import { describe, expect, it, vi } from "vitest";
import { render } from "@testing-library/react";
import { PublicJuniorItFilters } from "@/components/job-ads/public-junior-it-filters";
import type { PublicJuniorItOptions } from "@/lib/dto/public-junior-it-job-ads";
import {
  PIN_LIST,
  PIN_RELATIVE,
  emittedKeys,
  keysJudged as keysJudgedIn,
  pinnedAppSurfaceParameters,
} from "@/test/edge-log-pin";
import { EDGE_LOG_VERDICT as JOBB } from "./edge-log-verdicts";
import { FILTER_AXES } from "./job-ad-url-contract";
import { EDGE_LOG_VERDICT } from "./junior-it-edge-log-verdicts";
import { DEFAULT_JUNIOR_IT_QUERY, juniorItHref, type JuniorItQuery } from "./junior-it-params";

/**
 * The open junior list's half of the edge-log question (#2297): every query key `/junior` puts on a request line has
 * a verdict, and a key judged must-not-reach is on the C# pin's app-surface list, which the Caddyfile is checked
 * against. The list puts keys on a request line two ways, so both are measured: its addresses, written by
 * `juniorItHref` (the pager, the clear link, the bounce's hop), and its GET form, whose submission the browser writes
 * from the fields' `name`s.
 *
 * On the premise (CLAUDE.md §5 `Tests:`): what is asserted is the set of key names, which are literals in the writer
 * and the form; the values only clear the writer's emission gates (a value on every axis, distans on, a non-default
 * order, a page past the first), which is the state the form produces with every field set.
 */
vi.mock("next/navigation", () => ({ useRouter: () => ({ push: vi.fn() }) }));

const MAXIMAL: JuniorItQuery = {
  ...DEFAULT_JUNIOR_IT_QUERY,
  ...Object.fromEntries(FILTER_AXES.map((axis) => [axis, `${axis.slice(0, 4)}_aaa_bbb`])),
  remote: true,
  sortBy: "ExpiresAtAsc",
  page: 3,
};

const OPTIONS: PublicJuniorItOptions = {
  municipalities: [],
  regions: [],
  occupationGroups: [],
  employmentTypes: [],
  worktimeExtents: [],
  remote: 0,
};

const HREF_KEYS = emittedKeys(juniorItHref(MAXIMAL));
const FORM_KEYS: ReadonlySet<string> = new Set(
  [
    ...render(createElement(PublicJuniorItFilters, { options: OPTIONS, query: MAXIMAL, open: true, showClear: true, status: "" }))
      .container.querySelectorAll("form [name]"),
  ].map((field) => field.getAttribute("name")!)
);
const EMITTED: ReadonlySet<string> = new Set([...HREF_KEYS, ...FORM_KEYS]);

const keysJudged = (verdict: "must-not-reach-a-stored-log-post" | "kept") => keysJudgedIn(EDGE_LOG_VERDICT, verdict);

describe("/junior key inventory — an edge-log verdict per emitted query key", () => {
  it("emits the axes, distans, the order and sida from its writer, and all but sida from its form", () => {
    expect([...HREF_KEYS]).toEqual([...FILTER_AXES, "distans", "sortBy", "sida"]);
    expect([...FORM_KEYS].sort()).toEqual([...FILTER_AXES, "distans", "sortBy"].sort());
    expect(EMITTED.size).toBe(8);
  });

  it("gives every emitted key a verdict, and keeps none for a key it does not emit", () => {
    expect([...EMITTED].filter((key) => EDGE_LOG_VERDICT[key] === undefined)).toEqual([]);
    expect(Object.keys(EDGE_LOG_VERDICT).filter((key) => !EMITTED.has(key))).toEqual([]);
    for (const [key, decision] of Object.entries(EDGE_LOG_VERDICT)) {
      expect(decision.reason.trim().length, `"${key}" has an empty reason`).toBeGreaterThan(0);
    }
  });

  it("takes /jobb's verdict, the same object, for every key /jobb emits under the same name", () => {
    for (const key of [...EMITTED].filter((k) => k !== "sida")) {
      expect(EDGE_LOG_VERDICT[key], key).toBe(JOBB[key]);
    }
    expect(JOBB.sida).toBeUndefined();
  });

  it("judges the occupation group must-not-reach, since some of its values reveal a faith (#2294)", () => {
    expect(EDGE_LOG_VERDICT.occupationGroup?.verdict).toBe("must-not-reach-a-stored-log-post");
  });

  it("has every must-not-reach key on the pin's app-surface list, and judges every pinned key it emits", () => {
    const pinned = pinnedAppSurfaceParameters();
    const mustNotReach = keysJudged("must-not-reach-a-stored-log-post");
    expect(mustNotReach.length).toBeGreaterThan(0);
    for (const key of mustNotReach) {
      expect(pinned, `"${key}" is judged must-not-reach but ${PIN_RELATIVE} does not list it in ${PIN_LIST}`).toContain(
        key
      );
    }
    for (const name of pinned.filter((n) => EMITTED.has(n))) {
      expect(mustNotReach, `${PIN_RELATIVE} filters "${name}", /junior emits it, and this file keeps it`).toContain(name);
    }
  });
});
