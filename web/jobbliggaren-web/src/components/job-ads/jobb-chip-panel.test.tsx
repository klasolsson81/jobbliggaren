import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { act, render, screen, within } from "@testing-library/react";
import { render as rawRender } from "@testing-library/react/pure";
import userEvent from "@testing-library/user-event";
import { NextIntlClientProvider } from "next-intl";
import enMessages from "../../../messages/en";
import { EMPTY_PARKED, type JobbUrlState } from "@/lib/job-ads/search-params";
import {
  publishSoleEmployerName,
  resetSoleEmployerNameForTest,
} from "@/lib/job-ads/sole-employer-name-store";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { chipConceptIds } from "@/lib/job-ads/chip-models";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import { JobbChipPanel } from "./jobb-chip-panel";
import { useJobbNavigation } from "./jobb-navigation";

/**
 * #2366 — the /jobb chip panel (variant B). The row the toolbar rendered before is pinned here: the
 * Sökord, Arbetsgivare and Matchning chips and "Rensa" moved with their behaviour, and the dimension
 * chips became lens rows.
 */

const { push: pushMock } = jobbRouter;
vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router };
});

// #2285 — the Server Action a deliberate search is stored through (ADR 0060).
const captureMock = vi.fn<(search: unknown) => Promise<{ stored: boolean }>>(
  async () => ({ stored: true }),
);
vi.mock("@/lib/actions/recent-searches", () => ({
  captureRecentSearchAction: (search: unknown) => captureMock(search),
}));

const LABELS: Record<string, string> = {
  CifL_Rzy_Mku: "Stockholms län",
  zHxw_uJZ_NNh: "Solna",
  AvNB_uwa_6n6: "Sundbyberg",
  g1a_aaa_aaa1: "Systemutvecklare",
  g2b_bbb_bbb2: "Mjukvaruarkitekt",
  n1a_aaa_aaa1: "Backend-utvecklare",
  PFZr_Syz_cUq: "Vanlig anställning",
  kpPX_CNN_gDU: "Tillsvidareanställning",
  wt_heltid_01: "Heltid",
};

/** The tree as the page hands it over. It holds no occupation names. */
const TAXONOMY: TaxonomyTree = {
  regions: [
    {
      conceptId: "CifL_Rzy_Mku",
      label: "Stockholms län",
      municipalities: [
        { conceptId: "zHxw_uJZ_NNh", label: "Solna" },
        { conceptId: "AvNB_uwa_6n6", label: "Sundbyberg" },
      ],
    },
  ],
  occupationFields: [
    {
      conceptId: "apaJ_2ja_LuF",
      label: "Data/IT",
      occupationGroups: [{ conceptId: "g1a_aaa_aaa1", label: "Systemutvecklare" }],
    },
  ],
  employmentTypes: [{ conceptId: "PFZr_Syz_cUq", label: "Vanlig anställning" }],
  worktimeExtents: [{ conceptId: "wt_heltid_01", label: "Heltid" }],
};

/** The page reads names for the values of the search it renders, and for no other. */
const readFor = (search: JobbUrlState, all: Record<string, string>) => {
  const ids = chipConceptIds(search);
  return Object.fromEntries(Object.entries(all).filter(([id]) => ids.includes(id)));
};

type PanelOverrides = Partial<JobbUrlState> & {
  taxonomy?: TaxonomyTree | null;
  labels?: Record<string, string>;
  parents?: Record<string, string>;
  matchActive?: boolean;
};

function panel({ taxonomy = TAXONOMY, labels = LABELS, parents = {}, matchActive = true, ...state }: PanelOverrides = {}) {
  return (
    <>
      <h2 id="results-title" tabIndex={-1}>
        Lediga jobb
      </h2>
      <JobbPage urlState={state}>
        {(landed) => (
          <JobbChipPanel
            taxonomy={taxonomy}
            labels={readFor(landed, labels)}
            parents={readFor(landed, parents)}
            matchActive={matchActive}
            fallbackFocusId="results-title"
          />
        )}
      </JobbPage>
    </>
  );
}

const renderPanel = (over: PanelOverrides = {}) => render(panel(over));
const row = (name: string) => screen.getByRole("group", { name });
const lastHref = () => String(pushMock.mock.calls.at(-1)?.[0]);

beforeEach(() => {
  resetJobbRouter();
  captureMock.mockClear();
});
afterEach(() => resetSoleEmployerNameForTest());

describe("JobbChipPanel — rows (#2366)", () => {
  it("one named row per dimension, inside the panel's own group", () => {
    renderPanel({
      municipality: ["zHxw_uJZ_NNh"],
      occupationGroup: ["g1a_aaa_aaa1"],
      employmentType: ["PFZr_Syz_cUq"],
      worktimeExtent: ["wt_heltid_01"],
      q: "java",
    });
    const panelGroup = screen.getByRole("group", { name: "Aktiva sökord och filter" });
    for (const name of ["Ort", "Yrke", "Anställningsform", "Omfattning", "Sökord"]) {
      expect(within(panelGroup).getByRole("group", { name })).toBeInTheDocument();
    }
  });

  it("a value the labels read could not name is shown by its code, never hidden", () => {
    renderPanel({ municipality: ["gone_99"] });
    expect(within(row("Ort")).getByText("Okänd kod (gone_99)")).toBeInTheDocument();
  });

  it("a later read that failed keeps the names already known", () => {
    const { rerender } = renderPanel({ municipality: ["zHxw_uJZ_NNh"] });
    rerender(panel({ municipality: ["zHxw_uJZ_NNh"], labels: {} }));
    expect(within(row("Ort")).getByText("Solna")).toBeInTheDocument();
  });

  it("the employment row names a coded type from the catalogue, in the reader's language (#1537)", () => {
    rawRender(
      <NextIntlClientProvider locale="en" messages={enMessages} timeZone="Europe/Stockholm">
        {panel({ employmentType: ["PFZr_Syz_cUq"], municipality: ["zHxw_uJZ_NNh"] })}
      </NextIntlClientProvider>,
    );
    expect(screen.getByText("Regular employment")).toBeInTheDocument();
    // Place names are proper names and pass through untranslated.
    expect(screen.getByText("Solna")).toBeInTheDocument();
  });

  it("renders nothing for a search with no chip, such as junior alone", () => {
    renderPanel({ junior: true });
    expect(screen.queryByRole("group", { name: "Aktiva sökord och filter" })).toBeNull();
  });
});

describe("JobbChipPanel — the lens (#2366)", () => {
  const twoPlaces = { municipality: ["zHxw_uJZ_NNh", "AvNB_uwa_6n6"] };

  it("a row with two values leads with a pressed Alla, and no value is pressed", () => {
    renderPanel(twoPlaces);
    const ort = row("Ort");
    expect(within(ort).getByRole("button", { name: "Alla 2" })).toHaveAttribute("aria-pressed", "true");
    expect(within(ort).getByRole("button", { name: "Solna" })).toHaveAttribute("aria-pressed", "false");
    expect(within(ort).getByRole("button", { name: "Sundbyberg" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
  });

  it("a group chip has no remove button", () => {
    renderPanel(twoPlaces);
    expect(within(row("Ort")).queryByRole("button", { name: /Ta bort/ })).toBeNull();
  });

  it("a value click keeps only it, parks the rest, stores nothing and keeps the scroll", async () => {
    const user = userEvent.setup();
    renderPanel(twoPlaces);
    await user.click(within(row("Ort")).getByRole("button", { name: "Solna" }));
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?municipality=zHxw_uJZ_NNh&parkedMunicipality=AvNB_uwa_6n6",
      { scroll: false },
    );
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("Alla restores a narrowed row and stores nothing", async () => {
    const user = userEvent.setup();
    renderPanel({
      municipality: ["zHxw_uJZ_NNh"],
      parked: {
        region: [],
        municipality: ["AvNB_uwa_6n6"],
        occupationGroup: [],
        occupationName: [],
        employmentType: [],
        remote: false,
      },
    });
    const alla = within(row("Ort")).getByRole("button", { name: "Alla 2" });
    expect(alla).toHaveAttribute("aria-pressed", "false");
    await user.click(alla);
    expect(lastHref()).toBe("/jobb?municipality=zHxw_uJZ_NNh.AvNB_uwa_6n6");
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("Alla in the all-state does nothing", async () => {
    const user = userEvent.setup();
    renderPanel(twoPlaces);
    await user.click(within(row("Ort")).getByRole("button", { name: "Alla 2" }));
    expect(pushMock).not.toHaveBeenCalled();
  });

  it("the pressed chip keeps its DOM node and the focus, from the click through the new props", async () => {
    const user = userEvent.setup();
    const { rerender } = renderPanel(twoPlaces);
    const solna = within(row("Ort")).getByRole("button", { name: "Solna" });
    solna.focus();
    await user.keyboard("{Enter}");
    // The navigation lands: the page hands the panel the narrowed state.
    rerender(
      panel({
        municipality: ["zHxw_uJZ_NNh"],
        parked: {
          region: [],
          municipality: ["AvNB_uwa_6n6"],
          occupationGroup: [],
          occupationName: [],
          employmentType: [],
          remote: false,
        },
      }),
    );
    const after = within(row("Ort")).getByRole("button", { name: "Solna" });
    expect(after).toBe(solna);
    expect(document.activeElement).toBe(solna);
    expect(after).toHaveAttribute("aria-pressed", "true");
  });

  it("Space toggles like a click", async () => {
    const user = userEvent.setup();
    renderPanel(twoPlaces);
    within(row("Ort")).getByRole("button", { name: "Sundbyberg" }).focus();
    await user.keyboard(" ");
    expect(lastHref()).toBe("/jobb?municipality=AvNB_uwa_6n6&parkedMunicipality=zHxw_uJZ_NNh");
  });

  it("a row with one value has nothing to narrow: a plain chip, no button", () => {
    renderPanel({ occupationGroup: ["g1a_aaa_aaa1"], worktimeExtent: ["wt_heltid_01"] });
    expect(within(row("Yrke")).getByText("Systemutvecklare")).toBeInTheDocument();
    expect(within(row("Yrke")).queryByRole("button")).toBeNull();
    expect(within(row("Omfattning")).getByText("Heltid")).toBeInTheDocument();
    expect(within(row("Omfattning")).queryByRole("button")).toBeNull();
  });

  it("two clicks while the first navigation is still pending compose, the second on the first", async () => {
    holdJobbNavigation();
    const user = userEvent.setup();
    renderPanel({ municipality: ["zHxw_uJZ_NNh", "AvNB_uwa_6n6"], region: ["CifL_Rzy_Mku"] });
    const ort = row("Ort");
    await user.click(within(ort).getByRole("button", { name: "Solna" }));
    // The canary: the optimistic state is on screen while the transition is held.
    expect(within(ort).getByRole("button", { name: "Solna" })).toHaveAttribute("aria-pressed", "true");
    await user.click(within(ort).getByRole("button", { name: "Sundbyberg" }));
    expect(lastHref()).toBe(
      "/jobb?municipality=zHxw_uJZ_NNh.AvNB_uwa_6n6&parkedRegion=CifL_Rzy_Mku",
    );
  });
});

describe("JobbChipPanel — Distans is an Ort value (#2395)", () => {
  const placesAndDistans = { municipality: ["zHxw_uJZ_NNh", "AvNB_uwa_6n6"], remote: true };
  const parkedOf = (municipality: string[], remote: boolean) => ({
    region: [],
    municipality,
    occupationGroup: [],
    occupationName: [],
    employmentType: [],
    remote,
  });

  it("is a toggle after the places, counted in Alla", () => {
    renderPanel(placesAndDistans);
    const ort = row("Ort");
    expect(within(ort).getAllByRole("button").map((b) => b.textContent)).toEqual([
      "Alla 3",
      "Solna",
      "Sundbyberg",
      "Distans",
    ]);
    expect(within(ort).getByRole("button", { name: "Distans" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
  });

  it("a click on a place sets Distans aside, so the list holds that place only", async () => {
    const user = userEvent.setup();
    renderPanel(placesAndDistans);
    await user.click(within(row("Ort")).getByRole("button", { name: "Solna" }));
    expect(lastHref()).toBe(
      "/jobb?municipality=zHxw_uJZ_NNh&parkedMunicipality=AvNB_uwa_6n6&parkedDistans=on",
    );
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("a click on Distans keeps only Distans and sets the places aside", async () => {
    const user = userEvent.setup();
    renderPanel(placesAndDistans);
    await user.click(within(row("Ort")).getByRole("button", { name: "Distans" }));
    expect(lastHref()).toBe("/jobb?distans=on&parkedMunicipality=zHxw_uJZ_NNh.AvNB_uwa_6n6");
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("a set-aside Distans comes back beside the place, keeping its node and the focus", async () => {
    const user = userEvent.setup();
    const { rerender } = renderPanel({
      municipality: ["zHxw_uJZ_NNh"],
      parked: parkedOf(["AvNB_uwa_6n6"], true),
    });
    const distans = within(row("Ort")).getByRole("button", { name: "Distans" });
    expect(distans).toHaveAttribute("aria-pressed", "false");
    distans.focus();
    await user.keyboard("{Enter}");
    expect(lastHref()).toBe(
      "/jobb?municipality=zHxw_uJZ_NNh&distans=on&parkedMunicipality=AvNB_uwa_6n6",
    );
    rerender(
      panel({
        municipality: ["zHxw_uJZ_NNh"],
        remote: true,
        parked: parkedOf(["AvNB_uwa_6n6"], false),
      }),
    );
    const after = within(row("Ort")).getByRole("button", { name: "Distans" });
    expect(after).toBe(distans);
    expect(document.activeElement).toBe(distans);
    expect(after).toHaveAttribute("aria-pressed", "true");
  });

  it("a Distans-only search shows a plain Distans and Rensa", () => {
    renderPanel({ remote: true });
    const ort = row("Ort");
    expect(within(ort).getByText("Distans")).toBeInTheDocument();
    expect(within(ort).queryByRole("button")).toBeNull();
    expect(screen.getByRole("button", { name: "Rensa sökord och filter" })).toBeInTheDocument();
  });
});

describe("JobbChipPanel — a set-aside value its active parent covers (#2366)", () => {
  it("a click on a group whose own name is active parks no name", async () => {
    const user = userEvent.setup();
    renderPanel({
      occupationGroup: ["g1a_aaa_aaa1"],
      occupationName: ["n1a_aaa_aaa1"],
      parents: { n1a_aaa_aaa1: "g1a_aaa_aaa1" },
    });
    await user.click(within(row("Yrke")).getByRole("button", { name: "Systemutvecklare" }));
    expect(lastHref()).toBe("/jobb?occupationGroup=g1a_aaa_aaa1");
  });

  it("a parked municipality whose region the popover made active is not shown as set aside", () => {
    renderPanel({
      region: ["CifL_Rzy_Mku"],
      municipality: ["AvNB_uwa_6n6"],
      parents: { zHxw_uJZ_NNh: "CifL_Rzy_Mku", AvNB_uwa_6n6: "CifL_Rzy_Mku" },
      parked: {
        region: [],
        municipality: ["zHxw_uJZ_NNh"],
        occupationGroup: [],
        occupationName: [],
        employmentType: [],
        remote: false,
      },
    });
    expect(within(row("Ort")).queryByText("Solna")).toBeNull();
  });
});

// code-reviewer Major 1 (PR #2372): a click that leaves a row one value turns its buttons into a
// plain chip, so the focus moves out of the row by DESIGN.md §6's order.
describe("JobbChipPanel — a lens click that leaves the row one value", () => {
  const groupAndOwnName = {
    occupationGroup: ["g1a_aaa_aaa1"],
    occupationName: ["n1a_aaa_aaa1"],
    parents: { n1a_aaa_aaa1: "g1a_aaa_aaa1" },
  };

  it("moves the focus to the next row's first stop", async () => {
    const user = userEvent.setup();
    renderPanel({ ...groupAndOwnName, q: "java" });
    within(row("Yrke")).getByRole("button", { name: "Systemutvecklare" }).focus();
    await user.keyboard("{Enter}");
    expect(lastHref()).toBe("/jobb?occupationGroup=g1a_aaa_aaa1&q=java");
    expect(document.activeElement).toBe(screen.getByRole("button", { name: "Ta bort sökordet java" }));
  });

  it("moves it to the previous stop when no row follows", async () => {
    const user = userEvent.setup();
    renderPanel({ ...groupAndOwnName, municipality: ["zHxw_uJZ_NNh", "AvNB_uwa_6n6"] });
    within(row("Yrke")).getByRole("button", { name: "Systemutvecklare" }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(within(row("Ort")).getByRole("button", { name: "Sundbyberg" }));
  });

  it("moves it to the results heading when no other stop exists", async () => {
    const user = userEvent.setup();
    renderPanel(groupAndOwnName);
    within(row("Yrke")).getByRole("button", { name: "Systemutvecklare" }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(screen.getByRole("heading", { name: "Lediga jobb" }));
  });
});

describe("JobbChipPanel — Sökord (#2366, moved from the toolbar)", () => {
  it("a word chip × removes the word and stores the search (E2j)", async () => {
    const user = userEvent.setup();
    renderPanel({ q: "java backend", municipality: ["zHxw_uJZ_NNh"] });
    await user.click(screen.getByRole("button", { name: "Ta bort sökordet java" }));
    expect(lastHref()).toBe("/jobb?municipality=zHxw_uJZ_NNh&q=backend");
    expect(captureMock).toHaveBeenCalledWith(expect.objectContaining({ q: "backend" }));
  });

  it("#2143/#2148: an excluded word keeps its own tone and its own remove name", async () => {
    const user = userEvent.setup();
    const { container } = renderPanel({ q: "java -deltid" });
    expect(container.querySelectorAll(".jp-filterchip--excluded")).toHaveLength(1);
    await user.click(screen.getByRole("button", { name: "Ta bort det uteslutna ordet deltid" }));
    expect(lastHref()).toBe("/jobb?q=java");
  });

  it("a × carries the set-aside chips of a group that keeps an active value", async () => {
    const user = userEvent.setup();
    renderPanel({
      q: "java",
      municipality: ["zHxw_uJZ_NNh"],
      parked: {
        region: [],
        municipality: ["AvNB_uwa_6n6"],
        occupationGroup: [],
        occupationName: [],
        employmentType: [],
        remote: false,
      },
    });
    await user.click(screen.getByRole("button", { name: "Ta bort sökordet java" }));
    expect(lastHref()).toBe("/jobb?municipality=zHxw_uJZ_NNh&parkedMunicipality=AvNB_uwa_6n6");
  });
});

describe("JobbChipPanel — Rensa (#2366, moved from the toolbar)", () => {
  it("clears every filter and word, Distans, junior, names, employers and set-aside chips", async () => {
    const user = userEvent.setup();
    renderPanel({
      q: "java",
      municipality: ["zHxw_uJZ_NNh"],
      occupationName: ["n1a_aaa_aaa1"],
      worktimeExtent: ["wt_heltid_01"],
      remote: true,
      junior: true,
      employer: ["5560000001"],
      parked: {
        region: [],
        municipality: ["AvNB_uwa_6n6"],
        occupationGroup: [],
        occupationName: [],
        employmentType: [],
        remote: true,
      },
    });
    await user.click(screen.getByRole("button", { name: "Rensa sökord och filter" }));
    expect(lastHref()).toBe("/jobb");
    expect(captureMock).toHaveBeenCalledTimes(1);
  });

  it("keeps the sort and the view toggles (E2e)", async () => {
    const user = userEvent.setup();
    renderPanel({ q: "java", sortBy: "ExpiresAtAsc", hideApplied: true });
    await user.click(screen.getByRole("button", { name: "Rensa sökord och filter" }));
    expect(lastHref()).toBe("/jobb?doljAnsokta=on&sortBy=ExpiresAtAsc");
  });

  it("is not offered when only an employer or a grade is set", () => {
    renderPanel({ employer: ["5560000001"], matchGrades: ["Strong"] });
    expect(screen.queryByRole("button", { name: "Rensa sökord och filter" })).toBeNull();
  });

  it("moves focus to the results heading when it had it, since the panel goes", async () => {
    const user = userEvent.setup();
    renderPanel({ q: "java" });
    screen.getByRole("button", { name: "Rensa sökord och filter" }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(screen.getByRole("heading", { name: "Lediga jobb" }));
  });
});

describe("JobbChipPanel — focus after a ×, DESIGN.md §6 (#2366)", () => {
  it("goes to the next chip's stop", async () => {
    const user = userEvent.setup();
    renderPanel({ q: "java backend" });
    screen.getByRole("button", { name: "Ta bort sökordet java" }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(
      screen.getByRole("button", { name: "Ta bort sökordet backend" }),
    );
  });

  it("goes to the previous stop when the last chip goes, skipping chips with no control", async () => {
    const user = userEvent.setup();
    renderPanel({
      municipality: ["zHxw_uJZ_NNh", "AvNB_uwa_6n6"],
      worktimeExtent: ["wt_heltid_01"],
      q: "java",
    });
    screen.getByRole("button", { name: "Ta bort sökordet java" }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(within(row("Ort")).getByRole("button", { name: "Sundbyberg" }));
  });

  it("goes to the results heading when no chip is left to take it", async () => {
    const user = userEvent.setup();
    renderPanel({ employer: ["5560000001"] });
    screen.getByRole("button", { name: /Ta bort filter/ }).focus();
    await user.keyboard("{Enter}");
    expect(document.activeElement).toBe(screen.getByRole("heading", { name: "Lediga jobb" }));
  });

  it("leaves focus alone when the click never gave the control focus", () => {
    renderPanel({ q: "java backend" });
    const other = screen.getByRole("button", { name: "Ta bort sökordet backend" });
    other.focus();
    act(() => screen.getByRole("button", { name: "Ta bort sökordet java" }).click());
    expect(document.activeElement).toBe(other);
  });
});

describe("JobbChipPanel — Arbetsgivare (#454, #1546, #1547; moved from the toolbar)", () => {
  it("one employer shows its formatted org.nr until the results name it", () => {
    renderPanel({ employer: ["5560000001"] });
    expect(within(row("Arbetsgivare")).getByText("556000-0001")).toBeInTheDocument();
  });

  it("takes the name the results published for the same org.nr, and only for it", () => {
    publishSoleEmployerName({ orgNr: "5560000001", name: "Exempel AB" });
    const { rerender } = renderPanel({ employer: ["5560000001"] });
    expect(within(row("Arbetsgivare")).getByText("Exempel AB")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Ta bort filter Exempel AB" })).toBeInTheDocument();
    rerender(panel({ employer: ["5560000002"] }));
    expect(within(row("Arbetsgivare")).getByText("556000-0002")).toBeInTheDocument();
  });

  it("several employers are one chip that counts them", () => {
    renderPanel({ employer: ["5560000001", "5560000002"] });
    expect(within(row("Arbetsgivare")).getByText("2 arbetsgivare")).toBeInTheDocument();
  });

  it("× empties the whole axis, keeps the rest and stores the search (E2j)", async () => {
    const user = userEvent.setup();
    renderPanel({ employer: ["5560000001", "5560000002"], q: "java", hideApplied: true });
    await user.click(screen.getByRole("button", { name: "Ta bort filter 2 arbetsgivare" }));
    expect(lastHref()).toBe("/jobb?doljAnsokta=on&q=java");
    expect(captureMock).toHaveBeenCalledWith(expect.objectContaining({ employer: [] }));
  });
});

describe("JobbChipPanel — Matchning grades (#408; moved from the toolbar)", () => {
  it("one chip per narrowed grade while matching is active", () => {
    renderPanel({ matchGrades: ["Strong", "Good"] });
    expect(within(row("Matchning")).getByText("Stark match")).toBeInTheDocument();
    expect(within(row("Matchning")).getByText("Bra match")).toBeInTheDocument();
  });

  it("none while matching is off, whatever the URL carries", () => {
    renderPanel({ matchGrades: ["Strong"], matchActive: false });
    expect(screen.queryByRole("group", { name: "Matchning" })).toBeNull();
  });

  it("× navigates with the grade removed and stores nothing", async () => {
    const user = userEvent.setup();
    renderPanel({ matchGrades: ["Strong", "Good"], q: "java" });
    await user.click(screen.getByRole("button", { name: "Ta bort filter Stark match" }));
    expect(lastHref()).toBe("/jobb?matchGrades=Good&q=java");
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("a grade never lands in the Sökord row (SPOT)", () => {
    renderPanel({ matchGrades: ["Strong"], q: "java" });
    expect(within(row("Sökord")).queryByText("Stark match")).toBeNull();
  });
});

// #2373 — the search shown runs ahead of the page and the names it reads.
describe("JobbChipPanel — a value picked while its page loads", () => {
  function Pick({ change }: { change: Partial<JobbUrlState> }) {
    const { state, navigate } = useJobbNavigation();
    return <button onClick={() => navigate({ ...state, ...change }, "push")}>Välj</button>;
  }
  /** The panel at `at`, with a control elsewhere on the page that picks `change`; then what the user sees. */
  function renderWithPick(
    at: PanelOverrides,
    change: Partial<JobbUrlState>,
  ) {
    const { taxonomy = TAXONOMY, labels = LABELS, parents = {}, ...search } = at;
    render(
      <JobbPage urlState={search}>
        {(landed) => (
          <>
            <Pick change={change} />
            <JobbChipPanel
              taxonomy={taxonomy}
              labels={readFor(landed, labels)}
              parents={readFor(landed, parents)}
              matchActive
              fallbackFocusId="results-title"
            />
          </>
        )}
      </JobbPage>,
    );
    const pick = () => act(async () => screen.getByRole("button", { name: "Välj" }).click());
    const shown = () => screen.getByRole("group", { name: "Aktiva sökord och filter" }).textContent;
    return { pick, shown };
  }

  it("shows its name at once, in the place it keeps when the page lands", async () => {
    const land = holdJobbNavigation();
    const { pick, shown } = renderWithPick(
      { municipality: ["AvNB_uwa_6n6"] },
      {
        municipality: ["AvNB_uwa_6n6", "zHxw_uJZ_NNh"],
        occupationGroup: ["g1a_aaa_aaa1"],
        employmentType: ["PFZr_Syz_cUq"],
        worktimeExtent: ["wt_heltid_01"],
      },
    );
    await pick();
    const loading = shown();
    expect(loading).toBe(
      "OrtAlla 2SolnaSundbybergYrkeSystemutvecklareAnställningsformVanlig anställningOmfattningHeltidRensa sökord och filter",
    );
    await act(async () => land());
    expect(shown()).toBe(loading);
  });

  it("keeps an occupation name, which the tree does not know, out until the page lands", async () => {
    const land = holdJobbNavigation();
    const { pick, shown } = renderWithPick(
      { occupationGroup: ["g1a_aaa_aaa1"] },
      { occupationName: ["n1a_aaa_aaa1"] },
    );
    await pick();
    expect(shown()).toBe("YrkeSystemutvecklareRensa sökord och filter");
    await act(async () => land());
    expect(shown()).toBe("YrkeAlla 2SystemutvecklareBackend-utvecklareRensa sökord och filter");
  });

  it("keeps the row, its set-aside value and the focus when the last named value is set aside", async () => {
    const land = holdJobbNavigation();
    const { pick } = renderWithPick(
      {
        occupationGroup: ["g1a_aaa_aaa1"],
        parked: { ...EMPTY_PARKED, occupationGroup: ["g2b_bbb_bbb2"] },
        q: "java",
      },
      { occupationName: ["n1a_aaa_aaa1"] },
    );
    await pick();
    const chip = (name: string) => within(row("Yrke")).getByRole("button", { name });
    expect(chip("Systemutvecklare")).toHaveAttribute("aria-pressed", "true");

    // An async `act`: see `holdJobbNavigation`.
    await act(async () => {
      chip("Systemutvecklare").focus();
      chip("Systemutvecklare").click();
    });
    expect(row("Yrke").textContent).toContain("Alla 2");
    expect(chip("Systemutvecklare")).toHaveAttribute("aria-pressed", "false");
    expect(chip("Systemutvecklare")).toHaveFocus();
    const query = new URLSearchParams(lastHref().split("?")[1]);
    expect(Object.fromEntries(query)).toEqual({
      occupationName: "n1a_aaa_aaa1",
      parkedOccupationGroup: "g2b_bbb_bbb2.g1a_aaa_aaa1",
      q: "java",
    });

    await act(async () => land());
    expect(row("Yrke").textContent).toContain("Alla 3");
    expect(chip("Backend-utvecklare")).toHaveAttribute("aria-pressed", "true");
    expect(chip("Systemutvecklare")).toHaveFocus();
  });

  it("does not press Alla while a value without a chip is set aside", async () => {
    holdJobbNavigation();
    const { pick } = renderWithPick(
      { occupationGroup: ["g1a_aaa_aaa1", "g2b_bbb_bbb2"] },
      { parked: { ...EMPTY_PARKED, occupationName: ["n1a_aaa_aaa1"] } },
    );
    await pick();
    const chip = (name: string) => within(row("Yrke")).getByRole("button", { name });
    expect(chip("Alla 2")).toHaveAttribute("aria-pressed", "false");
    expect(chip("Systemutvecklare")).toHaveAttribute("aria-pressed", "true");
  });

  it("still calls a value unknown once the page has landed without a name for it, and while the next one loads", async () => {
    const land = holdJobbNavigation();
    const { pick, shown } = renderWithPick(
      { municipality: ["gone_1"] },
      { municipality: ["gone_1", "gone_2"] },
    );
    expect(shown()).toBe("OrtOkänd kod (gone_1)Rensa sökord och filter");
    await pick();
    expect(shown()).toBe("OrtOkänd kod (gone_1)Rensa sökord och filter");
    await act(async () => land());
    expect(shown()).toBe("OrtAlla 2Okänd kod (gone_1)Okänd kod (gone_2)Rensa sökord och filter");
  });

  it("drops a set-aside place its picked region covers, before the page has read which region it is in", async () => {
    const parked = { ...EMPTY_PARKED, municipality: ["zHxw_uJZ_NNh"] };
    holdJobbNavigation();
    const { pick, shown } = renderWithPick({}, { region: ["CifL_Rzy_Mku"], parked });
    await pick();
    expect(shown()).toBe("OrtStockholms länRensa sökord och filter");
  });
});
