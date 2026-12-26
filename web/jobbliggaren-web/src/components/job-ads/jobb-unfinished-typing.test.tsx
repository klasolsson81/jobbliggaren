import { afterEach, beforeEach, describe, expect, it, onTestFinished, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";
import type { RecentJobSearchDto } from "@/lib/dto/recent-searches";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";
import { EMPTY_PARKED, type JobbUrlState } from "@/lib/job-ads/search-params";
import type { OccupationSearchResolver } from "@/lib/occupation-search/resolve-occupation-search";
import { nameId, ruleAnswer, UX_GROUP } from "@/test/fixtures/occupation-search";
import { JobbPage } from "@/test/jobb-page";
import { holdJobbNavigation, jobbRouter, resetJobbRouter } from "@/test/jobb-router";
import { queryLabel } from "@/test/recent-search-label";
import { JobbChipPanel } from "./jobb-chip-panel";
import { JobbHeroFilters } from "./jobb-hero-filters";
import { JobbHeroSearch } from "./jobb-hero-search";
import { JobbResultsToolbar } from "./jobb-results-toolbar";

/**
 * #2579 — /jobb's controls on one page, used with a word still unfinished in the search field. What a choice does to
 * the text and the search, case by case, is in `lib/job-ads/finish-typing.test.ts`. Rendering the page again with
 * another `urlState` means that a search arrived from outside the controls.
 */

const { push: pushMock, replace: replaceMock } = jobbRouter;
vi.mock("next/navigation", async () => {
  const { jobbRouter: router } = await import("@/test/jobb-router");
  return { useRouter: () => router, usePathname: () => "/jobb" };
});
const captureMock = vi.fn<(search: JobbUrlState) => Promise<{ stored: boolean }>>(async () => ({ stored: true }));
vi.mock("@/lib/actions/recent-searches", () => ({
  captureRecentSearchAction: (search: JobbUrlState) => captureMock(search),
}));
const isStorableMock = vi.fn<(search: JobbUrlState) => boolean>(() => true);
vi.mock("./search-storability", () => ({
  useIsSearchStorable: (search: JobbUrlState) => isStorableMock(search),
}));
const { resolveSearchMock } = vi.hoisted(() => ({ resolveSearchMock: vi.fn<OccupationSearchResolver>() }));
vi.mock("@/lib/occupation-search/resolve-occupation-search", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/occupation-search/resolve-occupation-search")>()),
  resolveOccupationSearch: resolveSearchMock,
}));

const VG = "zdoY_6u5_Krt";
const GOTEBORG = "PVZL_BQT_XtL";
const MOLNDAL = "mc45_ki9_Bv3";
const PARTILLE = "CCiR_sXa_BVW";
const HELTID = "6YE1_gAC_R2G";
const DELTID = "947z_JGS_Uk2";
const VIKARIAT = "gro4_cWF_6D7";
const taxonomy: TaxonomyTree = {
  employmentTypes: [{ conceptId: VIKARIAT, label: "Vikariat" }],
  worktimeExtents: [
    { conceptId: HELTID, label: "Heltid" },
    { conceptId: DELTID, label: "Deltid" },
  ],
  regions: [
    {
      conceptId: VG,
      label: "Västra Götalands län",
      municipalities: [
        { conceptId: GOTEBORG, label: "Göteborg" },
        { conceptId: MOLNDAL, label: "Mölndal" },
        { conceptId: PARTILLE, label: "Partille" },
      ],
    },
  ],
  occupationFields: [
    {
      conceptId: "apaJ_2ja_LuF",
      label: "Data/IT",
      occupationGroups: [
        { conceptId: "MVqp_eS8_kDZ", label: "Systemutvecklare" },
        { conceptId: "Q5DF_juj_8do", label: "Mjukvaruarkitekt" },
      ],
    },
  ],
};

function recentSearch(q: string): RecentJobSearchDto {
  return {
    id: "11111111-1111-1111-1111-111111111111",
    q,
    occupationGroupList: [],
    occupationNameList: [],
    municipalityList: [],
    regionList: [],
    employmentTypeList: [],
    worktimeExtentList: [],
    employerList: [],
    remote: false,
    occupationGroupLabels: [],
    occupationNameLabels: [],
    municipalityLabels: [],
    regionLabels: [],
    sortBy: "PublishedAtDesc",
    label: queryLabel(q),
    currentCount: 0,
    newCount: 0,
    lastViewedAt: "2026-06-27T10:00:00Z",
    isQuickLink: false,
  };
}

interface PageProps {
  urlState?: Partial<JobbUrlState>;
  recentSearches?: ReadonlyArray<RecentJobSearchDto>;
  tree?: TaxonomyTree | null;
}

function Page({ urlState, recentSearches, tree = taxonomy }: PageProps) {
  return (
    <JobbPage urlState={urlState} recentSearches={recentSearches}>
      <JobbHeroSearch taxonomy={tree} />
      <JobbHeroFilters taxonomy={tree} hasStatedDesiredOccupation hasSeeker />
      <h2 id="results-title" tabIndex={-1}>
        Annonser
      </h2>
      <JobbChipPanel taxonomy={tree} labels={{}} parents={{}} matchActive fallbackFocusId="results-title" />
      <JobbResultsToolbar hasStatedDesiredOccupation matchActive>
        {null}
      </JobbResultsToolbar>
    </JobbPage>
  );
}

const field = () => screen.getByRole("combobox", { name: /^Sök efter yrke/ });
const announced = () => document.querySelector("form > p[role=status]")?.textContent;
const pushed = () => pushMock.mock.calls.map(([href]) => href);
const storedQ = () => captureMock.mock.calls.map(([search]) => search.q);

async function openOrt(user: UserEvent) {
  await user.click(screen.getByRole("button", { name: /^Ort/ }));
  const dialog = screen.getByRole("dialog", { name: "Ort" });
  await user.click(within(dialog).getByText("Västra Götalands län"));
  return within(dialog);
}
async function openYrke(user: UserEvent) {
  await user.click(screen.getByRole("button", { name: /^Yrke/ }));
  const dialog = screen.getByRole("dialog", { name: "Yrke" });
  await user.click(within(dialog).getByRole("button", { name: "Data/IT" }));
  return within(dialog);
}
async function openFilter(user: UserEvent) {
  await user.click(screen.getByRole("button", { name: /^Filter/ }));
  return within(screen.getByRole("dialog", { name: "Filter" }));
}
const menu = () => within(screen.getByRole("dialog"));
const focus = (element: HTMLElement) => act(() => element.focus());

/** The number on every row, one for each search, so that an answer to another search is seen as such. */
const THE_CHOICE_ALONE = "(70)";
const WITH_VOLVO = "(40)";
const WITH_A_HALF_TYPED_WORD = "(91)";
const numberFor = (q: string | null) => (q === null ? 70 : q === "volvo" ? 40 : 91);
const COUNTED_IDS = [VG, GOTEBORG, MOLNDAL, PARTILLE, "MVqp_eS8_kDZ", "Q5DF_juj_8do", HELTID, DELTID, VIKARIAT];

/** Collects what the open menu says after every change on the page, so that a number shown for a moment is seen. */
function watchMenu(): ReadonlySet<string> {
  const seen = new Set<string>();
  const observer = new MutationObserver(() => seen.add(document.querySelector("[role=dialog]")?.textContent ?? ""));
  observer.observe(document.body, { childList: true, subtree: true, characterData: true });
  onTestFinished(() => observer.disconnect());
  return seen;
}
/** Longer than the 300 ms debounce, so a request would have gone out and been answered. */
const numbersHaveHadTime = () => act(async () => new Promise((done) => setTimeout(done, 400)));

/** The searches the numbers in the menus were asked for, by dimension. */
let countRequests: URLSearchParams[] = [];
const countedQ = (dimension: string) =>
  countRequests.filter((params) => params.get("dimension") === dimension).map((params) => params.get("q"));

beforeEach(() => {
  resetJobbRouter();
  captureMock.mockReset();
  isStorableMock.mockReset();
  resolveSearchMock.mockReset();
  resolveSearchMock.mockResolvedValue({ kind: "ok", result: ruleAnswer.ux });
  countRequests = [];
  vi.stubGlobal(
    "fetch",
    vi.fn(async (input: RequestInfo | URL) => {
      const url = new URL(String(input), "http://localhost");
      if (url.pathname !== "/api/jobb/facet-counts") return new Response("[]", { status: 200 });
      countRequests.push(url.searchParams);
      const number = numberFor(url.searchParams.get("q"));
      return new Response(JSON.stringify(Object.fromEntries(COUNTED_IDS.map((id) => [id, number]))), { status: 200 });
    }),
  );
});
afterEach(() => vi.unstubAllGlobals());

describe("a choice searches the unfinished word in the same navigation", () => {
  it("volvo, then Göteborg ticked: Volvo in Göteborg", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    const ort = await openOrt(user);
    expect(pushMock).not.toHaveBeenCalled();
    await user.click(ort.getByText("Göteborg"));

    expect(pushed()).toEqual([`/jobb?municipality=${GOTEBORG}&q=volvo`]);
    expect(replaceMock).not.toHaveBeenCalled();
    expect(field()).toHaveValue("Göteborg volvo");
    expect(announced()).toBe("Lade till volvo");
    expect(ort.getByRole("checkbox", { name: /^Göteborg/ })).toHaveFocus();
    expect(captureMock).not.toHaveBeenCalled();
  });

  it("java replaced by python, then Göteborg ticked: python only", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.clear(field());
    await user.type(field(), "python");
    await user.click((await openOrt(user)).getByText("Göteborg"));

    expect(pushed()).toEqual([`/jobb?municipality=${GOTEBORG}&q=python`]);
    expect(field()).toHaveValue("Göteborg python");
    expect(announced()).toBe("Lade till python. Tog bort java");
  });

  it("java made javascript, then Göteborg unticked: javascript everywhere", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ municipality: [GOTEBORG], q: "java" }} />);
    await user.type(field(), "script");
    await user.click((await openOrt(user)).getByText("Göteborg"));

    expect(pushed()).toEqual(["/jobb?q=javascript"]);
    expect(field()).toHaveValue("javascript");
  });

  it("a word too short to search stays in the field with its notice", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "x");
    await user.click((await openOrt(user)).getByText("Göteborg"));

    expect(pushed()).toEqual([`/jobb?municipality=${GOTEBORG}`]);
    expect(field()).toHaveValue("Göteborg x");
    expect(field()).toHaveAccessibleDescription(/Sökordet ”x” är kortare än 2 tecken/);
    expect(announced()).toMatch(/Sökordet ”x” är kortare än 2 tecken/);
  });

  it("a new sort stores the finished search once, and leaves the text as typed", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await user.selectOptions(screen.getByLabelText("Sortera"), "ExpiresAtAsc");

    expect(pushed()).toEqual(["/jobb?q=java+volvo&sortBy=ExpiresAtAsc"]);
    expect(field()).toHaveValue("java volvo");
    expect(storedQ()).toEqual(["java volvo"]);
  });

  it("choices made while the page loads keep every word typed between them", async () => {
    const letArrive = holdJobbNavigation();
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    // Clicks in an async `act`: see `holdJobbNavigation`.
    await act(async () => screen.getByRole("switch", { name: "Dölj ansökta" }).click());
    await user.type(field(), " lastbil");
    await act(async () => {
      const sort = screen.getByLabelText<HTMLSelectElement>("Sortera");
      Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, "value")?.set?.call(sort, "ExpiresAtAsc");
      sort.dispatchEvent(new Event("change", { bubbles: true }));
    });
    const last = "/jobb?doljAnsokta=on&q=volvo+lastbil&sortBy=ExpiresAtAsc";
    expect(pushed()).toEqual(["/jobb?doljAnsokta=on&q=volvo", last]);

    await act(async () => letArrive());
    expect(field()).toHaveValue("volvo lastbil");
    expect(screen.getByRole("switch", { name: "Dölj ansökta" })).toBeChecked();
    expect(storedQ()).toEqual(["volvo lastbil"]);
  });
});

/** Every control that names a value must pass that name, or its beginning is searched as a word beside it. */
describe("a word that is only the beginning of the value clicked is not searched", () => {
  interface Row {
    readonly from?: Partial<JobbUrlState>;
    readonly keys: string;
    readonly click: (user: UserEvent) => Promise<void>;
    readonly href: string;
    readonly text: string;
  }
  it.each<[string, Row]>([
    [
      "a kommun",
      {
        keys: "göte",
        click: async (user) => user.click((await openOrt(user)).getByText("Göteborg")),
        href: `/jobb?municipality=${GOTEBORG}`,
        text: "Göteborg",
      },
    ],
    [
      "a whole län",
      {
        keys: "västra göt",
        click: async (user) => user.click((await openOrt(user)).getByText("Hela Västra Götalands län")),
        href: `/jobb?region=${VG}`,
        text: "Västra Götalands län",
      },
    ],
    [
      "Distans",
      {
        keys: "dist",
        click: async (user) => user.click((await openOrt(user)).getByRole("checkbox", { name: "Distans" })),
        href: "/jobb?distans=on",
        text: "",
      },
    ],
    [
      "a yrkesgrupp",
      {
        keys: "systemutv",
        click: async (user) => user.click((await openYrke(user)).getByText("Systemutvecklare")),
        href: "/jobb?occupationGroup=MVqp_eS8_kDZ",
        text: "Systemutvecklare",
      },
    ],
    [
      "every yrkesgrupp of a yrkesområde",
      {
        keys: "data",
        click: async (user) => user.click((await openYrke(user)).getByText("Välj alla yrkesgrupper")),
        href: "/jobb?occupationGroup=MVqp_eS8_kDZ.Q5DF_juj_8do",
        text: "Systemutvecklare Mjukvaruarkitekt",
      },
    ],
    [
      "every yrkesgrupp of a yrkesområde, one of them begun",
      {
        keys: "mjukv",
        click: async (user) => user.click((await openYrke(user)).getByText("Välj alla yrkesgrupper")),
        href: "/jobb?occupationGroup=MVqp_eS8_kDZ.Q5DF_juj_8do",
        text: "Systemutvecklare Mjukvaruarkitekt",
      },
    ],
    [
      "an occupation name",
      {
        keys: "ux",
        click: async (user) => {
          await openYrke(user);
          await user.type(screen.getByRole("searchbox", { name: "Sök yrke" }), "ux");
          await user.click(await screen.findByRole("checkbox", { name: "UX-designer" }));
        },
        href: `/jobb?occupationName=${nameId("UX-designer")}`,
        text: "",
      },
    ],
    [
      "a yrkesgrupp in the answer to a search for a yrke",
      {
        keys: "övriga",
        click: async (user) => {
          await openYrke(user);
          await user.type(screen.getByRole("searchbox", { name: "Sök yrke" }), "ux");
          // The number after the name is there already.
          await user.click(await screen.findByRole("checkbox", { name: (name) => name.startsWith(UX_GROUP.label) }));
        },
        href: `/jobb?occupationGroup=${UX_GROUP.id}`,
        // The names on this page do not have the yrkesgrupp, so the field cannot write it.
        text: "",
      },
    ],
    [
      "the junior filter",
      {
        keys: "junior",
        click: async (user) => {
          await openFilter(user);
          await user.click(screen.getByRole("checkbox", { name: "Juniora IT-jobb" }));
        },
        href: "/jobb?junior=on",
        text: "",
      },
    ],
    [
      "an omfattning",
      {
        keys: "helt",
        click: async (user) => {
          await openFilter(user);
          await user.click(screen.getByRole("radio", { name: /^Heltid/ }));
        },
        href: `/jobb?worktimeExtent=${HELTID}`,
        text: "Heltid",
      },
    ],
    [
      "an anställningsform",
      {
        keys: "vik",
        click: async (user) => {
          await openFilter(user);
          await user.click(screen.getByRole("checkbox", { name: /^Vikariat/ }));
        },
        href: `/jobb?employmentType=${VIKARIAT}`,
        text: "Vikariat",
      },
    ],
    [
      "a chip of the place row",
      {
        from: { municipality: [GOTEBORG, MOLNDAL] },
        keys: " göte",
        click: (user) =>
          user.click(within(screen.getByRole("group", { name: "Ort" })).getByRole("button", { name: "Göteborg" })),
        href: `/jobb?municipality=${GOTEBORG}&parkedMunicipality=${MOLNDAL}`,
        text: "Göteborg",
      },
    ],
    [
      "Alla in the place row",
      {
        from: { municipality: [GOTEBORG], parked: { ...EMPTY_PARKED, municipality: [MOLNDAL] } },
        keys: "{Backspace}",
        click: (user) =>
          user.click(within(screen.getByRole("group", { name: "Ort" })).getByRole("button", { name: "Alla 2" })),
        href: `/jobb?municipality=${GOTEBORG}.${MOLNDAL}`,
        text: "Göteborg Mölndal",
      },
    ],
    [
      "× on a word",
      {
        from: { q: "java" },
        keys: "{Backspace}",
        click: (user) => user.click(screen.getByRole("button", { name: "Ta bort sökordet java" })),
        href: "/jobb",
        text: "",
      },
    ],
  ])("%s", async (_name, { from, keys, click, href, text }) => {
    const user = userEvent.setup();
    render(<Page urlState={from} />);
    await user.type(field(), keys);
    await click(user);
    expect(pushed()).toEqual([href]);
    expect(field()).toHaveValue(text);
  });
});

describe("what does not search the word", () => {
  it("leaving the field, and opening or closing a menu", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    await user.tab();
    await openOrt(user);
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    expect(screen.queryByRole("dialog", { name: "Ort" })).toBeNull();

    expect(pushMock).not.toHaveBeenCalled();
    expect(replaceMock).not.toHaveBeenCalled();
    expect(field()).toHaveValue("volvo");
  });

  it("a click on the omfattning already on", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "heltid");
    await user.click((await openFilter(user)).getByRole("radio", { name: "Alla" }));

    expect(pushMock).not.toHaveBeenCalled();
    expect(replaceMock).not.toHaveBeenCalled();
    expect(field()).toHaveValue("heltid");
  });

  it("Rensa sökord och filter clears it", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volv");
    await user.click(screen.getByRole("button", { name: "Rensa sökord och filter" }));

    expect(pushed()).toEqual(["/jobb"]);
    expect(field()).toHaveValue("");
  });

  it("a search that arrives from elsewhere replaces it", async () => {
    const user = userEvent.setup();
    const { rerender } = render(<Page urlState={{ municipality: [GOTEBORG], q: "java" }} />);
    await user.type(field(), " volv");
    rerender(<Page urlState={{ q: "java" }} />);
    expect(field()).toHaveValue("java");
  });
});

it("Spara sökningen searches and stores the text on screen, and focus moves to the search button", async () => {
  const user = userEvent.setup();
  render(<Page urlState={{ q: "java" }} />);
  await user.type(field(), " volvo");
  await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

  expect(replaceMock.mock.calls.map(([href]) => href)).toEqual(["/jobb?q=java+volvo"]);
  expect(pushMock).not.toHaveBeenCalled();
  await waitFor(() => expect(storedQ()).toEqual(["java volvo"]));
  expect(screen.getByRole("button", { name: "Sök" })).toHaveFocus();
});

describe("Spara sökningen with an unfinished word says how it went", () => {
  const STORED = "Sökningen är sparad i Senaste sökningar";
  const NOT_STORED = "Sökningen kunde inte sparas. Försök igen.";
  const save = () => screen.queryByRole("button", { name: "Spara sökningen" });
  const clickSave = (user: UserEvent) => user.click(screen.getByRole("button", { name: "Spara sökningen" }));
  /** The store holds its answer until the test gives it. */
  function holdStore() {
    let answer: (stored: boolean) => void = () => {};
    captureMock.mockImplementationOnce(() => new Promise((done) => (answer = (stored) => done({ stored }))));
    return (stored: boolean) => act(async () => answer(stored));
  }

  it.each([
    [true, STORED],
    [false, NOT_STORED],
  ])("once the store has answered (stored: %s)", async (stored, answer) => {
    const answerStore = holdStore();
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    expect(announced()).toBe("Lade till volvo");
    expect(screen.queryByText(answer)).toBeNull();

    await answerStore(stored);
    expect(announced()).toBe(answer);
    expect(screen.getAllByText(answer), "seen and announced").toHaveLength(2);
    expect(save() === null).toBe(stored);
    expect(storedQ()).toEqual(["java volvo"]);
    expect(replaceMock).toHaveBeenCalledTimes(1);
  });

  it("a call that fails stored nothing", async () => {
    captureMock.mockRejectedValueOnce(new Error("network"));
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await waitFor(() => expect(announced()).toBe(NOT_STORED));
  });

  it("and so does the next try, with or without another word", async () => {
    captureMock.mockResolvedValueOnce({ stored: false }).mockResolvedValueOnce({ stored: false });
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await waitFor(() => expect(announced()).toBe(NOT_STORED));

    const answerStore = holdStore();
    captureMock.mockResolvedValueOnce({ stored: true });
    await user.type(field(), " bil");
    expect(screen.queryAllByText(NOT_STORED), "an edit takes the line away").toHaveLength(1);
    await clickSave(user);
    await waitFor(() => expect(announced()).toBe(NOT_STORED));
    await clickSave(user);
    expect(announced()).toBe("");
    await answerStore(true);
    expect(announced()).toBe(STORED);
    expect(storedQ()).toEqual(["java volvo", "java volvo bil", "java volvo bil"]);
  });

  it.each([
    [true, STORED],
    [false, NOT_STORED],
  ])("and that a word is not part of it (stored: %s)", async (stored, answer) => {
    const answerStore = holdStore();
    const full = `${"a".repeat(48)} ${"b".repeat(48)}`;
    const user = userEvent.setup();
    render(<Page urlState={{ q: full }} />);
    // Pasted, since a space typed after "x" would search it.
    await user.click(field());
    await user.paste(" x göteborgsposten");
    await clickSave(user);
    const notice = "Söktexten är full (max 100 tecken). Ta bort en tagg för att lägga till fler ord.";
    expect(announced()).toBe(`Lade till x. ${notice}`);
    await answerStore(stored);
    expect(announced()).toBe(`${notice} ${answer}`);
    expect(screen.getByText(notice)).toBeInTheDocument();
    expect(storedQ()).toEqual([`${full} x`]);
  });

  it("but not about a search the user has left", async () => {
    const answerStore = holdStore();
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await user.click((await openOrt(user)).getByText("Göteborg"));
    await answerStore(true);
    expect(screen.queryByText(STORED)).toBeNull();
    expect(announced()).toBe("");
  });

  it.each([
    ["with an unfinished word", { q: "java" }, " volvo", "Lade till volvo"],
    ["without one", { q: "java volvo" }, "", ""],
  ])("but does not say saved under a text changed since, %s", async (_name, urlState, typed, said) => {
    const answerStore = holdStore();
    const user = userEvent.setup();
    render(<Page urlState={urlState} />);
    if (typed) await user.type(field(), typed);
    await clickSave(user);
    await user.type(field(), " bil");
    await answerStore(true);
    expect(storedQ()).toEqual(["java volvo"]);
    expect(screen.queryByText(STORED)).toBeNull();
    expect(announced()).toBe(said);
  });

  it("and still says that nothing was stored under a text changed since", async () => {
    const answerStore = holdStore();
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await user.type(field(), " bil");
    await answerStore(false);
    expect(announced()).toBe(NOT_STORED);
    expect(save()).toBeInTheDocument();
  });

  it("but not that a search in the list already could not be saved", async () => {
    const answerStore = holdStore();
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} recentSearches={[recentSearch("java volvo")]} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await answerStore(false);
    expect(storedQ()).toEqual(["java volvo"]);
    expect(screen.queryByText(NOT_STORED)).toBeNull();
    expect(save()).toBeNull();
  });

  it("but asks for no other try of a search that may not be stored", async () => {
    isStorableMock.mockImplementation(({ q }) => q === "java");
    captureMock.mockResolvedValueOnce({ stored: false });
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    await user.type(field(), " imam");
    await clickSave(user);
    await waitFor(() => expect(storedQ()).toEqual(["java imam"]));
    await act(async () => {});
    expect(screen.queryByText(NOT_STORED)).toBeNull();
    expect(announced()).toBe("Lade till imam");
    expect(save()).toBeNull();
  });

  it("and holds no line for it when every word was erased", async () => {
    isStorableMock.mockImplementation(({ q }) => q === "java");
    const answerStore = holdStore();
    const user = userEvent.setup();
    const { container } = render(<Page urlState={{ q: "java" }} />);
    await user.clear(field());
    await clickSave(user);
    await answerStore(false);
    expect(announced()).toBe("Tog bort java");
    expect(container.querySelector(".jp-hero__searchsaveslot")).toBeNull();
  });

  it("also when the page says later than the store that the search may be stored", async () => {
    isStorableMock.mockImplementation(({ q }) => q === "java");
    captureMock.mockResolvedValueOnce({ stored: false });
    const user = userEvent.setup();
    const urlState = { q: "java" };
    const { rerender } = render(<Page urlState={urlState} />);
    await user.type(field(), " volvo");
    await clickSave(user);
    await waitFor(() => expect(storedQ()).toEqual(["java volvo"]));
    await act(async () => {});
    expect(announced()).toBe("Lade till volvo");

    isStorableMock.mockReturnValue(true);
    rerender(<Page urlState={urlState} />);
    expect(announced()).toBe(NOT_STORED);
    expect(save()).toBeInTheDocument();
  });

  it.each<[string, (user: UserEvent) => Promise<void>]>([
    ["Sök", (user) => user.click(screen.getByRole("button", { name: "Sök" }))],
    ["Enter", (user) => user.type(field(), "{Enter}")],
    ["the clear button", (user) => user.click(screen.getByRole("button", { name: "Rensa sökfältet" }))],
  ])("while %s says nothing about the store", async (_name, search) => {
    const user = userEvent.setup();
    render(<Page urlState={{ q: "java" }} />);
    for (const [word, stored] of [["volvo", true], ["bil", false]] as const) {
      const answerStore = holdStore();
      await user.type(field(), ` ${word}`);
      await search(user);
      await answerStore(stored);
      expect(screen.queryByText(stored ? STORED : NOT_STORED)).toBeNull();
    }
    expect(captureMock).toHaveBeenCalledTimes(2);
  });
});

describe("the arrow keys in Omfattning, which choose every option on the way", () => {
  async function walk(user: UserEvent, keys: string) {
    await openFilter(user);
    focus(menu().getByRole("radio", { checked: true }));
    await user.keyboard(keys);
  }

  it('"hel", then two steps to Heltid: only Heltid', async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "hel");
    await walk(user, "{ArrowDown}{ArrowDown}");
    expect(pushed()).toEqual([`/jobb?worktimeExtent=${DELTID}`, `/jobb?worktimeExtent=${HELTID}`]);
    expect(field()).toHaveValue("Heltid");
    expect(menu().getByRole("radio", { name: /^Heltid/ })).toHaveFocus();
  });

  it('"hel", then up past Alla to Heltid: only Heltid', async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ worktimeExtent: [DELTID] }} />);
    await user.type(field(), " hel");
    await walk(user, "{ArrowUp}{ArrowUp}");
    expect(pushed()).toEqual(["/jobb", `/jobb?worktimeExtent=${HELTID}`]);
    expect(field()).toHaveValue("Heltid");
  });

  it("another word is still searched, with the first step", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    await walk(user, "{ArrowDown}");
    expect(pushed()).toEqual([`/jobb?worktimeExtent=${DELTID}&q=volvo`]);
    expect(field()).toHaveValue("Deltid volvo");
  });
});

/** The word changes nothing, so there is no search to submit, and the save itself has to answer (#2285). */
it.each([
  [true, "Sökningen är sparad i Senaste sökningar"],
  [false, "Sökningen kunde inte sparas. Försök igen."],
])("Spara sökningen beside a word too short to search says how it went (stored: %s)", async (stored, answer) => {
  captureMock.mockResolvedValueOnce({ stored });
  const user = userEvent.setup();
  render(<Page />);
  await user.type(field(), "x");
  await user.click((await openOrt(user)).getByText("Göteborg"));
  expect(field()).toHaveValue("Göteborg x");
  await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

  await waitFor(() => expect(announced()).toBe(answer));
  expect(screen.getAllByText(answer)).toHaveLength(2);
  expect(screen.queryAllByRole("button", { name: "Spara sökningen" })).toHaveLength(stored ? 0 : 1);
  expect(captureMock.mock.calls.map(([search]) => search.municipality)).toEqual([[GOTEBORG]]);
  expect(pushMock).toHaveBeenCalledTimes(1);
  expect(replaceMock).not.toHaveBeenCalled();
  expect(field()).toHaveValue("Göteborg x");
});

it("Spara sökningen right after a word too short to search says that the word is not used", async () => {
  const user = userEvent.setup();
  render(<Page urlState={{ municipality: [GOTEBORG] }} />);
  await user.type(field(), " x");
  expect(field()).not.toHaveAccessibleDescription(/”x”/);
  await user.click(screen.getByRole("button", { name: "Spara sökningen" }));

  await waitFor(() =>
    expect(announced()).toBe(
      "Sökordet ”x” är kortare än 2 tecken och används inte i sökningen. Sökningen är sparad i Senaste sökningar",
    ),
  );
  expect(field()).toHaveAccessibleDescription(/Sökordet ”x” är kortare än 2 tecken/);
  expect(field()).toHaveValue("Göteborg x");
  expect(replaceMock).not.toHaveBeenCalled();
});

describe("when the names of places and yrken could not be read", () => {
  const hideApplied = (user: UserEvent) => user.click(screen.getByRole("switch", { name: "Dölj ansökta" }));

  it("for a later page, the filters in the text are still filters", async () => {
    const user = userEvent.setup();
    const searched = { municipality: [GOTEBORG] };
    const { rerender } = render(<Page urlState={searched} />);
    rerender(<Page urlState={searched} tree={null} />);
    await hideApplied(user);

    expect(pushed()).toEqual([`/jobb?municipality=${GOTEBORG}&doljAnsokta=on`]);
    expect(field()).toHaveValue("Göteborg");
  });

  it("for the first page, the filters and the words stay what they are", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ municipality: [MOLNDAL], q: "göteborg" }} tree={null} />);
    await hideApplied(user);

    const q = new URLSearchParams({ q: "göteborg" });
    expect(pushed()).toEqual([`/jobb?municipality=${MOLNDAL}&doljAnsokta=on&${q}`]);
  });
});

it("focus goes to the results heading when × and the text together take the last chip away", async () => {
  const user = userEvent.setup();
  render(<Page urlState={{ q: "java volvo" }} />);
  await user.clear(field());
  await user.type(field(), "java");
  await user.click(screen.getByRole("button", { name: "Ta bort sökordet java" }));

  expect(pushed()).toEqual(["/jobb"]);
  expect(screen.getByRole("heading", { name: "Annonser" })).toHaveFocus();
});

describe("the numbers in an open menu", () => {
  const goteborgRow = () => menu().getByRole("checkbox", { name: /^Göteborg/ });

  it("count the search with the word, which the next choice searches", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    await openOrt(user);

    await waitFor(() => expect(goteborgRow()).toHaveTextContent(WITH_VOLVO));
    expect(countedQ("Municipality")).toEqual(["volvo"]);
    expect(countedQ("Region")).toEqual(["volvo"]);
    expect(pushMock).not.toHaveBeenCalled();
    expect(replaceMock).not.toHaveBeenCalled();
  });

  interface Row {
    readonly keys: string;
    readonly open: (user: UserEvent) => Promise<unknown>;
    readonly row: () => HTMLElement;
  }
  it.each<[string, Row]>([
    ["göte in Ort", { keys: "göte", open: openOrt, row: goteborgRow }],
    [
      "systemutv in Yrke",
      { keys: "systemutv", open: openYrke, row: () => menu().getByRole("checkbox", { name: /^Systemutvecklare/ }) },
    ],
    ["helt in Filter", { keys: "helt", open: openFilter, row: () => menu().getByRole("radio", { name: /^Heltid/ }) }],
  ])("are not asked for while the word begins a name in the menu, until the choice is made: %s", async (_name, on) => {
    const user = userEvent.setup();
    const seen = watchMenu();
    render(<Page />);
    await user.type(field(), on.keys);
    await on.open(user);
    await numbersHaveHadTime();
    expect(countRequests).toEqual([]);
    expect(on.row()).not.toHaveTextContent(/\d/);

    await user.click(on.row());
    await waitFor(() => expect(on.row()).toHaveTextContent(THE_CHOICE_ALONE));
    expect(countRequests.filter((params) => params.has("q"))).toEqual([]);
    expect([...seen].filter((text) => text.includes(WITH_A_HALF_TYPED_WORD))).toEqual([]);
  });

  it("are not asked for when a word over the limit and a searched one begin a name together", async () => {
    const user = userEvent.setup();
    render(<Page urlState={{ q: `${"a".repeat(92)} västra` }} />);
    await user.type(field(), " göt");
    await openOrt(user);
    await numbersHaveHadTime();
    expect(countRequests).toEqual([]);
  });

  it("do not count the word again when the choice is taken back", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "göte");
    await openOrt(user);
    await user.click(goteborgRow());
    await waitFor(() => expect(goteborgRow()).toHaveTextContent(THE_CHOICE_ALONE));

    // The search is now the one the menu opened at.
    const asked = countRequests.length;
    await user.click(goteborgRow());
    expect(field()).toHaveValue("");
    await waitFor(() => expect(countRequests.length).toBeGreaterThan(asked));
    expect(countRequests.filter((params) => params.has("q"))).toEqual([]);
  });

  it("of an earlier word do not come back when they are shown again", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    await openOrt(user);
    await waitFor(() => expect(goteborgRow()).toHaveTextContent(WITH_VOLVO));
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.clear(field());
    await user.type(field(), "göte");

    const seen = watchMenu();
    await openOrt(user);
    await user.click(goteborgRow());
    await waitFor(() => expect(goteborgRow()).toHaveTextContent(THE_CHOICE_ALONE));
    expect([...seen].filter((text) => text.includes(WITH_VOLVO))).toEqual([]);
  });

  it("are read again after the text was changed: the menu closes on the way to the field by keyboard", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    const pill = screen.getByRole("button", { name: /^Ort/ });
    focus(pill);
    await user.keyboard("{Enter}");
    expect(screen.getByRole("dialog", { name: "Ort" })).toBeInTheDocument();
    expect(pill).toHaveFocus();
    await waitFor(() => expect(countedQ("Municipality")).toEqual(["volvo"]));

    await user.tab({ shift: true });
    expect(screen.queryByRole("dialog")).toBeNull();
    focus(field());
    await user.keyboard("bil");
    expect(field()).toHaveValue("volvobil");
    focus(pill);
    await user.keyboard("{Enter}");
    await waitFor(() => expect(countedQ("Municipality")).toEqual(["volvo", "volvobil"]));
  });

  it("stay open while the focus moves between the pills", async () => {
    const user = userEvent.setup();
    render(<Page />);
    focus(screen.getByRole("button", { name: /^Ort/ }));
    await user.keyboard("{Enter}");
    await user.tab();
    expect(screen.getByRole("button", { name: /^Yrke/ })).toHaveFocus();
    expect(screen.getByRole("dialog", { name: "Ort" })).toBeInTheDocument();
  });

  it("follow a search that arrives while the menu is open, and forget the word", async () => {
    const user = userEvent.setup();
    const { rerender } = render(<Page />);
    await user.type(field(), "volvo");
    await openOrt(user);
    await waitFor(() => expect(countedQ("Municipality")).toEqual(["volvo"]));

    rerender(<Page urlState={{ q: "java" }} />);
    await waitFor(() => expect(countedQ("Municipality")).toEqual(["volvo", "java"]));
    // The search the menu opened at comes back (Forward), and the field no longer says the word.
    rerender(<Page urlState={{}} />);
    await waitFor(() => expect(countedQ("Municipality")).toEqual(["volvo", "java", null]));
  });

  it("follow a view choice that changes while the menu is open, and keep the word", async () => {
    const user = userEvent.setup();
    const { rerender } = render(<Page urlState={{ hideApplied: true }} />);
    await user.type(field(), "volvo");
    await openOrt(user);
    await waitFor(() => expect(countRequests).toHaveLength(2));
    rerender(<Page urlState={{ hideApplied: false }} />);
    await waitFor(() => expect(countRequests).toHaveLength(4));

    expect(countRequests.map((params) => [params.get("q"), params.get("hideApplied")])).toEqual([
      ["volvo", "true"],
      ["volvo", "true"],
      ["volvo", null],
      ["volvo", null],
    ]);
  });

  it("of occupation names wait until the word is searched", async () => {
    const user = userEvent.setup();
    render(<Page />);
    await user.type(field(), "volvo");
    await openYrke(user);
    await waitFor(() => expect(countedQ("OccupationGroup")).toEqual(["volvo"]));
    await user.type(screen.getByRole("searchbox", { name: "Sök yrke" }), "ux");
    const name = await screen.findByRole("checkbox", { name: /^UX-designer/ });
    await numbersHaveHadTime();
    expect(countedQ("OccupationName")).toEqual([]);
    expect(name).not.toHaveTextContent(/\d/);

    await user.click(name);
    expect(pushed()).toEqual([`/jobb?occupationName=${nameId("UX-designer")}&q=volvo`]);
    await waitFor(() => expect(countedQ("OccupationName")).toEqual(["volvo"]));
  });
});
