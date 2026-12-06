import { describe, expect, it } from "vitest";
import { CONCEPT_ID_PATTERN as DTO_CONCEPT_ID_PATTERN } from "@/lib/dto/job-ads";
import { CONCEPT_ID_PATTERN, DEFAULT_ORDER, DISTANS_PARAM, FILTER_AXES } from "./job-ad-url-contract";
import { buildJobbHref, DEFAULT_SORT_BY, type JobbUrlState } from "./search-params";

const empty: JobbUrlState = {
  q: "",
  occupationGroup: [],
  occupationName: [],
  region: [],
  municipality: [],
  remote: false,
  junior: false,
  employmentType: [],
  worktimeExtent: [],
  matchGrades: [],
  sortBy: "PublishedAtDesc",
};

describe("the URL contract /jobb and the public lists share (#2297)", () => {
  it("is the concept-id grammar /jobb's DTO validates with, not a copy of it", () => {
    expect(CONCEPT_ID_PATTERN).toBe(DTO_CONCEPT_ID_PATTERN);
  });

  it("is /jobb's default order", () => {
    expect(DEFAULT_SORT_BY).toBe(DEFAULT_ORDER);
  });

  it("orders /jobb's axes as the contract does, distans after them", () => {
    const href = buildJobbHref({
      ...empty,
      occupationGroup: ["g"],
      region: ["r"],
      municipality: ["m"],
      employmentType: ["e"],
      worktimeExtent: ["w"],
      remote: true,
    });

    const keys = [...new URL(href, "https://example.test").searchParams.keys()];
    expect(keys.filter((k) => (FILTER_AXES as readonly string[]).includes(k) || k === DISTANS_PARAM)).toEqual([
      ...FILTER_AXES,
      DISTANS_PARAM,
    ]);
  });
});
