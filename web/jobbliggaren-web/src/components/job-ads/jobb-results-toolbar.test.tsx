import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { JobbResultsToolbar } from "./jobb-results-toolbar";
import type { JobbUrlState } from "@/lib/job-ads/search-params";

const pushMock = vi.fn();

// #2285 — the Server Action a toolbar action stores its search through.
const captureMock = vi.fn<(search: unknown) => Promise<{ stored: boolean }>>(
  async () => ({ stored: true }),
);
vi.mock("@/lib/actions/recent-searches", () => ({
  captureRecentSearchAction: (search: unknown) => captureMock(search),
}));

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: pushMock }),
}));

// The toolbar takes the search's URL state as one value (#2366). The tests below override single
// fields of it, as they overrode single props before.
type ToolbarOverrides = Partial<JobbUrlState> &
  Partial<
    Pick<
      React.ComponentProps<typeof JobbResultsToolbar>,
      "totalCount" | "hasStatedDesiredOccupation" | "matchActive"
    >
  >;

function toolbar({
  totalCount = 5,
  hasStatedDesiredOccupation = true,
  matchActive = true,
  ...state
}: ToolbarOverrides = {}) {
  return (
    <JobbResultsToolbar
      totalCount={totalCount}
      urlState={{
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
        includeRelated: false,
        matchningOff: false,
        hideApplied: false,
        onlyMatched: false,
        employer: [],
        sortBy: "PublishedAtDesc",
        ...state,
      }}
      hasStatedDesiredOccupation={hasStatedDesiredOccupation}
      matchActive={matchActive}
    />
  );
}

function renderToolbar(over: ToolbarOverrides = {}) {
  return render(toolbar(over));
}

beforeEach(() => {
  pushMock.mockClear();
  captureMock.mockClear();
});

// 2026-06-30 — Matchning + Dölj ansökta flyttade till hero-filterraden
// (jobb-hero-filters.test.tsx täcker dem). Since #2366 the chips live in the chip panel
// (jobb-chip-panel.test.tsx); the toolbar has the count and the sort.

describe("JobbResultsToolbar — träffar + sort", () => {
  it("visar mono-formaterat antal träffar", () => {
    const { container } = renderToolbar({ totalCount: 1234 });
    // sv-SE grupperar med NBSP.
    const count = container.querySelector(".jp-results-count");
    expect(count).not.toBeNull();
    expect(count).toHaveTextContent(/1\s234 träffar/);
    // #1505 — the counter is NOT a live region: it renders with its own text, which is the shape
    // ARIA22 rules out. Restoring the role here would re-create the defect AND double the
    // announcement the surface region now carries. Nothing else in the blocking suites pins this
    // (`jobb-results.test.tsx` stubs this island out), so it is pinned at the element itself.
    expect(count).not.toHaveAttribute("role");
    expect(count).not.toHaveAttribute("aria-live");
  });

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
    );
  });

  // Param-bevarande: "Dölj ansökta"-toggle:n ägs nu av hero-raden, men toolbarens
  // egna navigeringar (sort/Rensa) MÅSTE bära ?doljAnsokta=on vidare — annars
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

  // #454 PR-0 — toolbar-lokal arbetsgivar-chip (grad-chips-mönstret): renderas
  // när ?employer= är aktiv, formaterad NNNNNN-NNNN, × committar som varje annan sök-chip (#1471;
  // grad-chipsen är runtime-view-state och navigerar fortsatt utan commit).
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
