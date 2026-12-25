import { afterEach, describe, it, expect, vi, beforeEach } from "vitest";
import { act, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { renderToString } from "react-dom/server";
import { NextIntlClientProvider } from "next-intl";
import messages from "../../../messages/sv";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { JobbResultsToolbar, SETTLE_MS } from "./jobb-results-toolbar";
import { useJobbNavigation } from "./jobb-navigation";
import type { JobbUrlState } from "@/lib/job-ads/search-params";

const { push: pushMock, replace: replaceMock } = jobbRouter;

// #2285 — the Server Action a toolbar action stores its search through.
const captureMock = vi.fn<(search: unknown) => Promise<{ stored: boolean }>>(
  async () => ({ stored: true }),
);
vi.mock("@/lib/actions/recent-searches", () => ({
  captureRecentSearchAction: (search: unknown) => captureMock(search),
}));

vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router };
});

// The toolbar on the page at a search.
type ToolbarOverrides = Partial<JobbUrlState> &
  Partial<
    Pick<
      React.ComponentProps<typeof JobbResultsToolbar>,
      "hasStatedDesiredOccupation" | "matchActive"
    >
  >;

function toolbar({
  hasStatedDesiredOccupation = true,
  matchActive = true,
  ...state
}: ToolbarOverrides = {}) {
  return (
    <JobbPage urlState={state}>
      <JobbResultsToolbar
        hasStatedDesiredOccupation={hasStatedDesiredOccupation}
        matchActive={matchActive}
      >
        <div>5 träffar</div>
      </JobbResultsToolbar>
    </JobbPage>
  );
}

function renderToolbar(over: ToolbarOverrides = {}) {
  return render(toolbar(over));
}

beforeEach(() => {
  resetJobbRouter();
  captureMock.mockClear();
});

// 2026-06-30 — Matchning + Dölj ansökta flyttade till hero-filterraden
// (jobb-hero-filters.test.tsx täcker dem). Since #2366 the chips live in the chip panel
// (jobb-chip-panel.test.tsx); the toolbar has the sort, and a place for the count (jobb-results-count.test.tsx).

describe("JobbResultsToolbar — sort", () => {
  it("sort-alternativen bär labels (Relevans / Sortera efter matchning / Datum (nyast) / Ansökningsdatum (sista ansökan))", () => {
    renderToolbar({ q: "ab" });
    expect(screen.getByRole("option", { name: "Relevans" })).toBeInTheDocument();
    expect(
      screen.getByRole("option", { name: "Sortera efter matchning" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("option", { name: "Datum (nyast)" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("option", { name: "Ansökningsdatum (sista ansökan)" }),
    ).toBeInTheDocument();
  });

  it("match-sort-alternativet visas och är ALDRIG disablat utan söktext (F4-14, till skillnad från Relevance)", () => {
    renderToolbar();
    const opt = screen.getByRole("option", {
      name: "Sortera efter matchning",
    }) as HTMLOptionElement;
    expect(opt.disabled).toBe(false);
  });

  it("match-sort-byte commit:ar sortBy=MatchDesc och bevarar q + filter (F4-14)", async () => {
    const user = userEvent.setup();
    renderToolbar({
      occupationGroup: ["MVqp_eS8_kDZ"],
      q: "data",
    });
    await user.selectOptions(
      screen.getByLabelText("Sortera"),
      "Sortera efter matchning",
    );
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?occupationGroup=MVqp_eS8_kDZ&q=data&sortBy=MatchDesc",
      { scroll: false },
    );
  });

  it("Relevance-alternativet är disablat utan söktext (ADR 0042 Beslut D)", () => {
    renderToolbar();
    const opt = screen.getByRole("option", {
      name: "Relevans",
    }) as HTMLOptionElement;
    expect(opt.disabled).toBe(true);
  });

  it("Relevance-alternativet är aktivt med q ≥ 2 tecken", () => {
    renderToolbar({ q: "ab" });
    const opt = screen.getByRole("option", {
      name: "Relevans",
    }) as HTMLOptionElement;
    expect(opt.disabled).toBe(false);
  });

  it("#2143: Relevance är disablat när söktexten bara utesluter ord — inget att rangordna på", () => {
    renderToolbar({ q: "-deltid -stockholm" });
    const opt = screen.getByRole("option", {
      name: "Relevans",
    }) as HTMLOptionElement;
    expect(opt.disabled).toBe(true);
  });

  it("sort-byte commit:ar sortBy och bevarar q + filter", async () => {
    const user = userEvent.setup();
    renderToolbar({
      occupationGroup: ["MVqp_eS8_kDZ"],
      q: "data",
    });
    await user.selectOptions(screen.getByLabelText("Sortera"), "Relevans");
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?occupationGroup=MVqp_eS8_kDZ&q=data&sortBy=Relevance",
      { scroll: false },
    );
  });

  // Param-bevarande: "Dölj ansökta"-toggle:n ägs nu av hero-raden, men toolbarens
  // sort MÅSTE bära ?doljAnsokta=on vidare — annars
  // återaktiveras ansökta jobb tyst (samma felklass som matchningOff, nextjs-ui-
  // engineer Major 2026-06-30).
  it("sort-byte bevarar ?doljAnsokta=on (toggle:n ägs av hero:n)", async () => {
    const user = userEvent.setup();
    renderToolbar({
      occupationGroup: ["MVqp_eS8_kDZ"],
      q: "data",
      hideApplied: true,
    });
    await user.selectOptions(screen.getByLabelText("Sortera"), "Relevans");
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?occupationGroup=MVqp_eS8_kDZ&doljAnsokta=on&q=data&sortBy=Relevance",
      { scroll: false },
    );
  });

  // issue #292 — Gate (b): match-sort-alternativet + select-koercionen styrs av
  // matchActive (matchnings-axelns huvudbrytare), inte av yrket ensamt.
  describe("match-sort-gate (issue #292)", () => {
    it("DÖLJER MatchDesc-alternativet när matchActive=false", () => {
      renderToolbar({ matchActive: false, hasStatedDesiredOccupation: false });
      expect(
        screen.queryByRole("option", { name: "Sortera efter matchning" }),
      ).toBeNull();
    });

    it("DÖLJER MatchDesc även med angivet yrke om matchningen är AV (matchActive=false)", () => {
      // Yrke angett men huvudbrytaren av → matchActive=false → ingen match-sort.
      renderToolbar({ matchActive: false, hasStatedDesiredOccupation: true });
      expect(
        screen.queryByRole("option", { name: "Sortera efter matchning" }),
      ).toBeNull();
    });

    it("coercar en aktiv MatchDesc-URL till PublishedAtDesc i select-värdet när matchActive=false", () => {
      renderToolbar({
        matchActive: false,
        hasStatedDesiredOccupation: false,
        sortBy: "MatchDesc",
      });
      // Select-värdet faller till default (Datum (nyast)) — paritet med
      // jobb-results.tsx effectiveSortBy-koercionen (URL ≠ faktisk ordning aldrig).
      const select = screen.getByLabelText("Sortera") as HTMLSelectElement;
      expect(select.value).toBe("PublishedAtDesc");
    });

    it("ERBJUDER MatchDesc när matchActive=true", () => {
      renderToolbar({ matchActive: true });
      expect(
        screen.getByRole("option", { name: "Sortera efter matchning" }),
      ).toBeInTheDocument();
    });
  });

  it("sort-byte bevarar employer (param-bevarande-basen)", async () => {
    const user = userEvent.setup();
    renderToolbar({ employer: ["5560125790"] });
    await user.selectOptions(
      screen.getByLabelText("Sortera"),
      "ExpiresAtAsc",
    );
    const pushed = pushMock.mock.calls.at(-1)?.[0] as string;
    expect(pushed).toContain("employer=5560125790");
    expect(pushed).toContain("sortBy=ExpiresAtAsc");
  });
});

describe("JobbResultsToolbar — the occupation-name axis (#2199)", () => {
  const NAME = "z5AM_ayf_WcL";

  it("a sort change keeps the names", async () => {
    const user = userEvent.setup();
    renderToolbar({ occupationName: [NAME], q: "data" });
    await user.selectOptions(screen.getByLabelText("Sortera"), "Relevans");
    expect(pushMock).toHaveBeenCalledWith(
      `/jobb?occupationName=${NAME}&q=data&sortBy=Relevance`,
      { scroll: false },
    );
  });
});

describe("JobbResultsToolbar — the junior filter (#2261)", () => {
  it("a sort change keeps junior", async () => {
    const user = userEvent.setup();
    renderToolbar({ junior: true, q: "data" });
    await user.selectOptions(screen.getByLabelText("Sortera"), "Relevans");
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?junior=on&q=data&sortBy=Relevance",
      { scroll: false },
    );
  });
});

// #2366 — the chip panel's set-aside values ride the toolbar's sort.
describe("JobbResultsToolbar — set-aside chips (#2366)", () => {
  const parked = {
    region: [],
    municipality: ["AvNB_uwa_6n6"],
    occupationGroup: [],
    occupationName: [],
    employmentType: [],
    remote: false,
  };
  const lastHref = () =>
    new URL(String(pushMock.mock.calls.at(-1)?.[0]), "http://localhost");

  it("a sort change carries them", async () => {
    const user = userEvent.setup();
    renderToolbar({ municipality: ["zHxw_uJZ_NNh"], parked });
    await user.selectOptions(
      screen.getByLabelText("Sortera"),
      "Ansökningsdatum (sista ansökan)",
    );
    expect(lastHref().searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });
});

// #2271 — the arrow keys on a closed native select change its value once per press, and each change was a search.
describe("JobbResultsToolbar — the sort from the keyboard", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  const select = () => screen.getByLabelText<HTMLSelectElement>("Sortera");
  /** What a browser sends for an arrow key on a closed select. */
  const step = (value: string) => {
    fireEvent.keyDown(select(), { key: "ArrowDown" });
    fireEvent.change(select(), { target: { value } });
  };
  const rest = (ms = SETTLE_MS) => act(async () => vi.advanceTimersByTime(ms));

  it("a run through the options searches once, for the one it rests on, and shows each on the way", async () => {
    renderToolbar({ q: "data" });
    act(() => select().focus());

    step("MatchDesc");
    expect(select()).toHaveValue("MatchDesc");
    await rest(SETTLE_MS - 1);
    step("Relevance");
    await rest(SETTLE_MS - 1);
    expect(pushMock).not.toHaveBeenCalled();

    await rest(1);
    expect(pushMock.mock.calls).toEqual([["/jobb?q=data&sortBy=Relevance", { scroll: false }]]);
    expect(captureMock).toHaveBeenCalledTimes(1);
    expect(select()).toHaveValue("Relevance");
    expect(select()).toHaveFocus();
  });

  it("a pick with the pointer searches at once, also after the keys were used", async () => {
    renderToolbar();
    fireEvent.keyDown(select(), { key: "Tab" });
    fireEvent.pointerDown(select());
    fireEvent.change(select(), { target: { value: "ExpiresAtAsc" } });
    await rest(0);
    expect(pushMock).toHaveBeenCalledTimes(1);
  });

  it("stepping away and back again searches for nothing", async () => {
    renderToolbar();
    step("ExpiresAtAsc");
    step("PublishedAtDesc");
    await rest();
    expect(pushMock).not.toHaveBeenCalled();
    expect(captureMock).not.toHaveBeenCalled();
    // The next choice is the visit's first search, so it takes over no entry of the history.
    step("ExpiresAtAsc");
    await rest();
    expect(pushMock).toHaveBeenCalledTimes(1);
    expect(replaceMock).not.toHaveBeenCalled();
  });

  it("the next change in the same visit takes over the first one's history entry; a new visit does not", async () => {
    renderToolbar();
    act(() => select().focus());
    step("ExpiresAtAsc");
    await rest();
    step("MatchDesc");
    await rest();
    expect(pushMock).toHaveBeenCalledTimes(1);
    expect(replaceMock.mock.calls).toEqual([["/jobb?sortBy=MatchDesc", { scroll: false }]]);

    act(() => select().blur());
    act(() => select().focus());
    step("ExpiresAtAsc");
    await rest();
    expect(pushMock).toHaveBeenCalledTimes(2);
  });

  it("Back ends a resting change without a search, and the select shows the list's order again", async () => {
    renderToolbar();
    step("ExpiresAtAsc");
    fireEvent.popState(window);
    await rest();
    expect(pushMock).not.toHaveBeenCalled();
    expect(select()).toHaveValue("PublishedAtDesc");
  });

  it("a resting change is dropped when the user leaves the page", async () => {
    const { unmount } = renderToolbar();
    step("ExpiresAtAsc");
    unmount();
    await rest();
    expect(pushMock).not.toHaveBeenCalled();
  });

  it("leaving the select searches at once, and only once, so a link followed afterwards is the later navigation", async () => {
    renderToolbar();
    act(() => select().focus());
    step("ExpiresAtAsc");
    act(() => select().blur());
    expect(pushMock.mock.calls).toEqual([["/jobb?sortBy=ExpiresAtAsc", { scroll: false }]]);

    await rest();
    expect(pushMock).toHaveBeenCalledTimes(1);
    expect(captureMock).toHaveBeenCalledTimes(1);
  });

  it("leaving the select on the option it had searches for nothing", async () => {
    renderToolbar();
    act(() => select().focus());
    step("ExpiresAtAsc");
    step("PublishedAtDesc");
    act(() => select().blur());
    await rest();
    expect(pushMock).not.toHaveBeenCalled();
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("another control used while a change rests adds to it", async () => {
    function JuniorButton() {
      const { state, navigate } = useJobbNavigation();
      return <button onClick={() => navigate({ ...state, junior: true }, "push")}>Junior</button>;
    }
    render(
      <JobbPage>
        <JuniorButton />
        <JobbResultsToolbar hasStatedDesiredOccupation matchActive>
          <div />
        </JobbResultsToolbar>
      </JobbPage>,
    );
    holdJobbNavigation();
    act(() => select().focus());
    step("ExpiresAtAsc");
    // A browser moves the focus before it sends the click.
    await act(async () => screen.getByRole("button", { name: "Junior" }).focus());
    await act(async () => screen.getByRole("button", { name: "Junior" }).click());
    await rest();
    expect(pushMock).toHaveBeenLastCalledWith("/jobb?junior=on&sortBy=ExpiresAtAsc", { scroll: false });
  });
});

// #2271 — the select is on screen before the page is ready for it.
describe("JobbResultsToolbar — an order picked before the page is ready", () => {
  it("gives way to the order the list has, and searches for nothing", async () => {
    const page = (
      <NextIntlClientProvider locale="sv" messages={messages} timeZone="Europe/Stockholm">
        {toolbar()}
      </NextIntlClientProvider>
    );
    const container = document.createElement("div");
    document.body.append(container);
    container.innerHTML = renderToString(page);
    const select = screen.getByLabelText<HTMLSelectElement>("Sortera");
    select.value = "ExpiresAtAsc";

    render(page, { container, hydrate: true });
    expect(screen.getByLabelText("Sortera")).toBe(select);
    expect(select).toHaveValue("PublishedAtDesc");
    expect(pushMock).not.toHaveBeenCalled();
  });
});
