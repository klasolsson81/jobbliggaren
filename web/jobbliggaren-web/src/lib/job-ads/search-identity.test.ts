import { describe, expect, it } from "vitest";
import { EMPTY_PARKED, type JobbUrlState } from "./search-params";
import { isOneOfSearches, searchIdentity } from "./search-identity";
import { EMPTY_SEARCH } from "@/test/jobb-page";

const search = (over: Partial<JobbUrlState> = {}): JobbUrlState => ({ ...EMPTY_SEARCH, ...over });

describe("searchIdentity — one entry in Senaste sökningar", () => {
  it("ignores the order the values were chosen in", () => {
    expect(searchIdentity(search({ municipality: ["m2", "m1"] }))).toBe(
      searchIdentity(search({ municipality: ["m1", "m2"] })),
    );
  });

  // Every axis `FilterHashCalculator` hashes. A missing one would hide the offer for a search that is not stored.
  it.each<[string, Partial<JobbUrlState>]>([
    ["q", { q: "java" }],
    ["occupationGroup", { occupationGroup: ["x"] }],
    ["occupationName", { occupationName: ["x"] }],
    ["region", { region: ["x"] }],
    ["municipality", { municipality: ["x"] }],
    ["employmentType", { employmentType: ["x"] }],
    ["worktimeExtent", { worktimeExtent: ["x"] }],
    ["employer", { employer: ["5560125790"] }],
    ["remote", { remote: true }],
    ["junior", { junior: true }],
    ["sort", { sortBy: "ExpiresAtAsc" }],
  ])("tells two searches apart by %s", (_axis, over) => {
    expect(searchIdentity(search(over))).not.toBe(searchIdentity(search()));
  });

  it("leaves out what the backend does not store: the view choices and the match grades", () => {
    const viewed = search({
      q: "java",
      matchGrades: ["Good"],
      matchningOff: true,
      includeRelated: true,
      hideApplied: true,
      onlyMatched: true,
      pageSize: "50",
    });
    expect(searchIdentity(viewed)).toBe(searchIdentity(search({ q: "java" })));
  });

  // RecentSearchCaptureGate stores the sort that ran.
  it.each<[string, Partial<JobbUrlState>]>([
    ["by match", { q: "java", sortBy: "MatchDesc" }],
    ["by relevance with only excluded words", { q: "-java", sortBy: "Relevance" }],
  ])("reads a sort %s as newest first", (_case, over) => {
    expect(searchIdentity(search(over))).toBe(
      searchIdentity(search({ ...over, sortBy: "PublishedAtDesc" })),
    );
  });

  it("keeps a sort by relevance that has a word to rank by", () => {
    expect(searchIdentity(search({ q: "java", sortBy: "Relevance" }))).not.toBe(
      searchIdentity(search({ q: "java" })),
    );
  });
});

describe("isOneOfSearches", () => {
  const listed = [
    searchIdentity(search({ municipality: ["m1", "m2"], remote: true, occupationGroup: ["g1"] })),
  ];

  it("finds a listed search with some of its values set aside", () => {
    const narrowed = search({
      municipality: ["m2"],
      occupationGroup: ["g1"],
      parked: { ...EMPTY_PARKED, municipality: ["m1"], remote: true },
    });
    expect(isOneOfSearches(narrowed, listed)).toBe(true);
  });

  it("does not find a listed search with a value removed", () => {
    expect(isOneOfSearches(search({ municipality: ["m2"], occupationGroup: ["g1"] }), listed)).toBe(false);
  });
});
