import { beforeEach, describe, expect, it, vi } from "vitest";
import { act, render, screen } from "@testing-library/react";
import type { RecentJobSearchDto } from "@/lib/dto/recent-searches";
import type { JobbUrlState } from "@/lib/job-ads/search-params";
import {
  publishTotalCount,
  resetTotalCountForTest,
  useTotalCount,
} from "@/lib/job-ads/total-count-store";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { useJobbNavigation, type StoreSearch } from "./jobb-navigation";

/** #2373 — the one owner of /jobb's URL state. Next's own router is in `tests/job-modal/jobb-navigation.spec.ts`. */

vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router };
});

const store = vi.fn<StoreSearch>();
beforeEach(() => {
  resetJobbRouter();
  resetTotalCountForTest();
  store.mockReset();
  store.mockResolvedValue({ stored: true });
});

/** A control that changes its own part of the shared state, as the four on the page do. */
function Control({
  name,
  change,
  mode = "push",
  deliberate = false,
}: {
  name: string;
  change: Partial<JobbUrlState>;
  mode?: "push" | "replace";
  deliberate?: boolean;
}) {
  const { state, navigate } = useJobbNavigation();
  return (
    <button onClick={() => navigate({ ...state, ...change }, mode, deliberate ? store : undefined)}>
      {name}
    </button>
  );
}

function Shown() {
  const { state, isSaved } = useJobbNavigation();
  return <output>{`${state.q}|${state.sortBy}|${isSaved ? "saved" : "not saved"}`}</output>;
}
const shown = () => screen.getByRole("status").textContent;
// An async `act`: see `holdJobbNavigation`.
const press = (name: string) =>
  act(async () => screen.getByRole("button", { name }).click());

function page(extra: { recentSearches?: ReadonlyArray<RecentJobSearchDto>; urlState?: Partial<JobbUrlState> } = {}) {
  return (
    <JobbPage {...extra}>
      <Control name="word" change={{ q: "java" }} mode="replace" />
      <Control name="enter" change={{ q: "java" }} mode="replace" deliberate />
      <Control name="sort" change={{ sortBy: "ExpiresAtAsc" }} />
      <Shown />
    </JobbPage>
  );
}

const listed = (q: string) =>
  ({
    q,
    occupationGroupList: [],
    occupationNameList: [],
    municipalityList: [],
    regionList: [],
    employmentTypeList: [],
    worktimeExtentList: [],
    employerList: [],
    remote: false,
    sortBy: "PublishedAtDesc",
  }) as unknown as RecentJobSearchDto;

describe("JobbNavigation — one state for every control", () => {
  it("shows a choice at once, and a second one while it loads builds on it", async () => {
    holdJobbNavigation();
    render(page());
    await press("sort");
    expect(shown()).toBe("|ExpiresAtAsc|not saved");
    await press("word");
    expect(shown()).toBe("java|ExpiresAtAsc|not saved");
    expect(jobbRouter.push).toHaveBeenLastCalledWith("/jobb?q=java&sortBy=ExpiresAtAsc", { scroll: false });
  });

  it("a replace that takes over a push still loading pushes, and replaces again once it has arrived", async () => {
    const letArrive = holdJobbNavigation();
    render(page());
    await press("sort");
    await press("word");
    expect(jobbRouter.push).toHaveBeenCalledTimes(2);
    expect(jobbRouter.replace).not.toHaveBeenCalled();
    await act(async () => letArrive());

    await press("word");
    expect(jobbRouter.replace).toHaveBeenCalledTimes(1);
  });

  // The API answers 400 to a list by relevance with no text to rank by, and the page then has no sort to change.
  it.each([
    ["no word", ""],
    ["only a word to leave out", "-java"],
  ])("leaves the sort by relevance when %s is left", async (_name, q) => {
    render(
      <JobbPage urlState={{ q: "java", municipality: ["PVZL_BQT_XtL"], sortBy: "Relevance" }}>
        <Control name="without the word" change={{ q }} />
        <Shown />
      </JobbPage>,
    );
    await press("without the word");
    expect(shown()).toBe(`${q}|PublishedAtDesc|not saved`);
    expect(jobbRouter.push).toHaveBeenLastCalledWith(expect.not.stringContaining("sortBy"), { scroll: false });
  });

  it("keeps the sort by relevance while a word is left", async () => {
    render(
      <JobbPage urlState={{ q: "java backend", sortBy: "Relevance" }}>
        <Control name="one word less" change={{ q: "java" }} />
        <Shown />
      </JobbPage>,
    );
    await press("one word less");
    expect(shown()).toBe("java|Relevance|not saved");
  });

  it("refuses to work without the page's state above it", () => {
    const quiet = vi.spyOn(console, "error").mockImplementation(() => {});
    expect(() => render(<Shown />)).toThrow(/useJobbNavigation/);
    quiet.mockRestore();
  });
});

describe("JobbNavigation — storing a deliberate search", () => {
  it("waits until the page has arrived", async () => {
    const letArrive = holdJobbNavigation();
    render(page());
    await press("enter");
    expect(store).not.toHaveBeenCalled();
    await act(async () => letArrive());
    expect(store).toHaveBeenCalledTimes(1);
    expect(store).toHaveBeenCalledWith(expect.objectContaining({ q: "java" }));
  });

  it("stores each of two searches made while the page loads", async () => {
    const letArrive = holdJobbNavigation();
    render(
      <JobbPage>
        <Control name="first" change={{ q: "java" }} deliberate />
        <Control name="second" change={{ sortBy: "ExpiresAtAsc" }} deliberate />
      </JobbPage>,
    );
    await press("first");
    await press("second");
    await act(async () => letArrive());
    expect(store.mock.calls.map(([search]) => [search.q, search.sortBy])).toEqual([
      ["java", "PublishedAtDesc"],
      ["java", "ExpiresAtAsc"],
    ]);
  });

  it("stores it when the user leaves before the page arrived", async () => {
    holdJobbNavigation();
    const { unmount } = render(page());
    await press("enter");
    unmount();
    expect(store).toHaveBeenCalledTimes(1);
  });

  it("counts it as saved from the start, and not when the answer is no or never comes", async () => {
    let answer: (stored: boolean) => void = () => {};
    store.mockImplementation(
      () => new Promise((resolve) => (answer = (stored) => resolve({ stored }))),
    );
    render(page());
    await press("enter");
    expect(shown()).toBe("java|PublishedAtDesc|saved");
    await act(async () => answer(false));
    expect(shown()).toBe("java|PublishedAtDesc|not saved");

    store.mockRejectedValue(new Error("network"));
    await press("enter");
    expect(shown()).toBe("java|PublishedAtDesc|not saved");
  });

  it("leaves it to the list once the list holds the search, so a removal there is seen", async () => {
    const search = { q: "java" };
    const { rerender } = render(page({ urlState: search }));
    await press("enter");
    expect(shown()).toBe("java|PublishedAtDesc|saved");
    rerender(page({ urlState: search, recentSearches: [listed("java")] }));
    expect(shown()).toBe("java|PublishedAtDesc|saved");
    rerender(page({ urlState: search, recentSearches: [] }));
    expect(shown()).toBe("java|PublishedAtDesc|not saved");
  });
});

describe("JobbNavigation — leaving /jobb", () => {
  it("takes the last search's total with it, so the next visit does not show it", () => {
    function Total() {
      return <output>{String(useTotalCount())}</output>;
    }
    const { unmount } = render(page());
    act(() => publishTotalCount(123));
    unmount();
    render(<Total />);
    expect(shown()).toBe("null");
  });
});
