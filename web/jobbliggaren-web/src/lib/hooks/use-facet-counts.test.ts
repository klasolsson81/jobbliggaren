import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, renderHook, waitFor } from "@testing-library/react";
import { FACET_COUNTS_DEBOUNCE_MS } from "@/lib/dto/job-ads";
import { useFacetCounts, type FacetCountsFilterState } from "./use-facet-counts";

const FILTER: FacetCountsFilterState = {
  occupationGroup: [],
  occupationName: [],
  municipality: [],
  region: [],
  employmentType: [],
  worktimeExtent: [],
  remote: false,
  junior: false,
  employer: [],
  q: "",
  matchGrades: [],
  includeRelated: false,
  onlyMatched: false,
  hideApplied: false,
};

const VIEW_KEYS = ["matchGrades", "includeRelated", "onlyMatched", "hideApplied"];

let sent: URLSearchParams[];
let respond: () => Response;

beforeEach(() => {
  sent = [];
  respond = () => new Response(JSON.stringify({ AvNB_uwa_6n6: 9 }), { status: 200 });
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      sent.push(new URL(String(input), "http://localhost").searchParams);
      return respond();
    }),
  );
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

const render = (over: Partial<FacetCountsFilterState> = {}) =>
  renderHook(({ filter }: { filter: FacetCountsFilterState }) => useFacetCounts("Municipality", filter, true), {
    initialProps: { filter: { ...FILTER, ...over } },
  });

// #2565 — a count is the ads the list shows, so each view choice is sent and a changed one asks again.
describe("useFacetCounts — the view choices", () => {
  it.each<[string, Partial<FacetCountsFilterState>, string, string[]]>([
    ["chosen grades", { matchGrades: ["Good", "Strong"] }, "matchGrades", ["Good", "Strong"]],
    ["related occupations", { includeRelated: true }, "includeRelated", ["true"]],
    ["only matched", { onlyMatched: true }, "onlyMatched", ["true"]],
    ["hidden applied ads", { hideApplied: true }, "hideApplied", ["true"]],
  ])("asks again with %s, and again without", async (_name, choice, key, values) => {
    const { result, rerender } = render();
    await waitFor(() => expect(result.current).toEqual({ AvNB_uwa_6n6: 9 }));
    expect(sent).toHaveLength(1);
    for (const viewKey of VIEW_KEYS) expect(sent[0]!.has(viewKey)).toBe(false);

    rerender({ filter: { ...FILTER, ...choice } });
    await waitFor(() => expect(sent).toHaveLength(2));
    expect(sent[1]!.getAll(key)).toEqual(values);
    expect(VIEW_KEYS.filter((viewKey) => sent[1]!.has(viewKey))).toEqual([key]);

    rerender({ filter: FILTER });
    await waitFor(() => expect(sent).toHaveLength(3));
    expect(sent[2]!.has(key)).toBe(false);
  });

  it("does not ask again for an equal filter in new arrays", async () => {
    vi.useFakeTimers();
    const { rerender } = render({ matchGrades: ["Strong"] });
    await act(() => vi.advanceTimersByTimeAsync(FACET_COUNTS_DEBOUNCE_MS));
    expect(sent).toHaveLength(1);

    rerender({ filter: { ...FILTER, matchGrades: ["Strong"] } });
    await act(() => vi.advanceTimersByTimeAsync(FACET_COUNTS_DEBOUNCE_MS * 2));
    expect(sent).toHaveLength(1);
  });

  it("shows no numbers when the answer is an error, never a zero", async () => {
    const { result, rerender } = render();
    await waitFor(() => expect(result.current).not.toBeNull());

    respond = () => new Response("{}", { status: 502 });
    rerender({ filter: { ...FILTER, hideApplied: true } });
    await waitFor(() => expect(result.current).toBeNull());
  });
});

// #2579 — a word half typed in the search field can make every row's number another search's.
describe("useFacetCounts — while no one number is right for every row", () => {
  it("asks for nothing, and forgets the answer it had", async () => {
    vi.useFakeTimers();
    const { result, rerender } = renderHook(
      ({ exact }: { exact: boolean }) => useFacetCounts("Municipality", FILTER, true, exact),
      { initialProps: { exact: true } },
    );
    await act(() => vi.advanceTimersByTimeAsync(FACET_COUNTS_DEBOUNCE_MS));
    expect(result.current).toEqual({ AvNB_uwa_6n6: 9 });

    rerender({ exact: false });
    expect(result.current).toBeNull();
    await act(() => vi.advanceTimersByTimeAsync(FACET_COUNTS_DEBOUNCE_MS * 2));
    expect(sent).toHaveLength(1);

    rerender({ exact: true });
    expect(result.current).toBeNull();
    await act(() => vi.advanceTimersByTimeAsync(FACET_COUNTS_DEBOUNCE_MS));
    expect(sent).toHaveLength(2);
    expect(result.current).toEqual({ AvNB_uwa_6n6: 9 });
  });
});
