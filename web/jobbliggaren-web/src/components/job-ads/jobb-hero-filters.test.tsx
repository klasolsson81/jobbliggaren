import { Suspense, use, useState } from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, within, act, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { JobbHeroFilters } from "./jobb-hero-filters";
import type { TaxonomyTree } from "@/lib/dto/taxonomy";

const pushMock = vi.fn();

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: pushMock }),
}));

// useTransition i jsdom kör startTransition synkront nog för push-assert.
const taxonomy: TaxonomyTree = {
  // ADR 0043-amendment 2026-06-13 (Klass 2) — required; not exercised here.
  employmentTypes: [],
  worktimeExtents: [],
  regions: [
    {
      conceptId: "CifL_Rzy_Mku",
      label: "Stockholms län",
      municipalities: [
        { conceptId: "AvNB_uwa_6n6", label: "Stockholm" },
        { conceptId: "zHxw_uJZ_NNh", label: "Solna" },
      ],
    },
    {
      conceptId: "oDpK_oQy_3Zc",
      label: "Västra Götalands län",
      municipalities: [{ conceptId: "PVZL_BQT_XtL", label: "Göteborg" }],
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
    {
      conceptId: "X1bg_e2a_ABC",
      label: "Bygg och anläggning",
      occupationGroups: [{ conceptId: "Z9zz_zzz_zzz", label: "Snickare" }],
    },
  ],
};

beforeEach(() => {
  pushMock.mockClear();
});

function filters(extra?: Partial<Parameters<typeof JobbHeroFilters>[0]>) {
  return (
    <JobbHeroFilters
      taxonomy={taxonomy}
      initialOccupationGroup={[]}
      initialOccupationName={[]}
      initialRegion={[]}
      initialMunicipality={[]}
      initialRemote={false}
      initialJunior={false}
      initialEmploymentType={[]}
      initialWorktimeExtent={[]}
      initialMatchGrades={[]}
      initialMatchningOff={false}
      initialIncludeRelated={false}
      initialHideApplied={false}
      initialOnlyMatched={false}
      hasStatedDesiredOccupation={false}
      hasSeeker={false}
      q=""
      employer={[]}
      sortBy="PublishedAtDesc"
      {...extra}
    />
  );
}

function setup(extra?: Partial<Parameters<typeof JobbHeroFilters>[0]>) {
  return render(filters(extra));
}

describe("JobbHeroFilters — Ort tvåkolumns Län→Kommun (ADR 0067 Fas E2b)", () => {
  it("höger kolumn är TOM tills ett län valts (E2f Platsbanken-paritet)", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));

    const dialog = screen.getByRole("dialog", { name: "Ort" });
    expect(within(dialog).getByText("Stockholms län")).toBeInTheDocument();
    // Ingen auto-vald första grupp — tomtext + inga kommun-rader.
    expect(
      within(dialog).getByText("Välj ett län till vänster."),
    ).toBeInTheDocument();
    expect(within(dialog).queryByText("Solna")).toBeNull();

    // Klick på län → kommuner + Hela länet-raden visas.
    await user.click(within(dialog).getByText("Stockholms län"));
    expect(within(dialog).getByText("Hela Stockholms län")).toBeInTheDocument();
    expect(within(dialog).getByText("Stockholm")).toBeInTheDocument();
    expect(within(dialog).getByText("Solna")).toBeInTheDocument();
  });

  it("kommun-val commit:ar ?municipality= till URL", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));

    expect(pushMock).toHaveBeenCalledWith("/jobb?municipality=zHxw_uJZ_NNh", { scroll: false });
  });

  it("Hela länet togglar ETT region-id — aldrig materialiserade kommun-ids", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Hela Stockholms län"));

    expect(pushMock).toHaveBeenCalledWith("/jobb?region=CifL_Rzy_Mku", { scroll: false });
  });

  it("kommun-rader RENDERAS markerade när Hela länet är valt (E2f)", async () => {
    const user = userEvent.setup();
    setup({ initialRegion: ["CifL_Rzy_Mku"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));

    // Alla kommun-rader + Hela länet-raden visas ikryssade (tydligt vad
    // valet omfattar — Platsbanken-paritet).
    const dialog = screen.getByRole("dialog", { name: "Ort" });
    const checked = within(dialog)
      .getAllByRole("checkbox")
      .filter((el) => el.getAttribute("aria-checked") === "true");
    expect(checked.length).toBe(3); // Hela länet + Stockholm + Solna
  });

  it("Hela {länsnamn}-raden är tri-state 'mixed' vid partiellt val (E2d-Minor)", async () => {
    const user = userEvent.setup();
    // Bara Solna vald (inte hela länet, inte Stockholm) → partiellt.
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));

    const selectAll = screen.getByText("Hela Stockholms län").closest(
      '[role="checkbox"]',
    );
    expect(selectAll).toHaveAttribute("aria-checked", "mixed");
  });

  it("kommun-klick under helläns-val = hela länet minus den kommunen (E2f)", async () => {
    const user = userEvent.setup();
    setup({ initialRegion: ["CifL_Rzy_Mku"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));

    // Region bort; länets ÖVRIGA kommun (Stockholm) materialiseras.
    expect(pushMock).toHaveBeenCalledWith("/jobb?municipality=AvNB_uwa_6n6", { scroll: false });
  });

  it("markering som kompletterar länets alla kommuner kollapsar till Hela länet (E2f)", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["AvNB_uwa_6n6"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));

    // Stockholm + Solna = hela länet → region-id, kommun-ids bort.
    expect(pushMock).toHaveBeenCalledWith("/jobb?region=CifL_Rzy_Mku", { scroll: false });
  });

  it("Hela länet rensar länets egna kommun-val men inte andra läns", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh", "PVZL_BQT_XtL"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Hela Stockholms län"));

    // Solna (Sthlm) rensad; Göteborg (VG) kvar; region Sthlm in.
    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?region=CifL_Rzy_Mku&municipality=PVZL_BQT_XtL",
      { scroll: false },
    );
  });

  it("cross-län-mix är giltig: helt län + kommun i annat län (backend-union)", async () => {
    const user = userEvent.setup();
    setup({ initialRegion: ["oDpK_oQy_3Zc"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));

    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?region=oDpK_oQy_3Zc&municipality=zHxw_uJZ_NNh",
      { scroll: false },
    );
  });

  it("header-Rensa nollar BÅDA ort-axlarna", async () => {
    const user = userEvent.setup();
    setup({
      initialRegion: ["oDpK_oQy_3Zc"],
      initialMunicipality: ["zHxw_uJZ_NNh"],
    });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));

    const dialog = screen.getByRole("dialog", { name: "Ort" });
    // Vänster-kolumnens (header-)Rensa är den första.
    const [rensa] = within(dialog).getAllByRole("button", { name: "Rensa" });
    expect(rensa).toBeDefined();
    await user.click(rensa!);

    expect(pushMock).toHaveBeenCalledWith("/jobb", { scroll: false });
  });

  it("Ort-pillens räknare = region + kommun", () => {
    setup({
      initialRegion: ["oDpK_oQy_3Zc"],
      initialMunicipality: ["zHxw_uJZ_NNh"],
    });
    const ortBtn = screen.getByRole("button", { name: /^Ort/ });
    expect(within(ortBtn).getByText("2")).toBeInTheDocument();
  });

  it("extern URL-ändring (nya props) synkar öns val — E2g-buggen", async () => {
    // Klas-buggen 2026-06-11: toolbar-chippens × rensade filtret men
    // popovern visade länet markerat — öns gamla useState-kopia synkade
    // aldrig. useOptimistic (CTO Variant A): props är sanningen.
    const user = userEvent.setup();
    const { rerender } = render(
      <JobbHeroFilters
        taxonomy={taxonomy}
        initialOccupationGroup={[]}
        initialOccupationName={[]}
        initialRegion={["CifL_Rzy_Mku"]}
        initialMunicipality={[]}
        initialRemote={false}
        initialJunior={false}
        initialEmploymentType={[]}
        initialWorktimeExtent={[]}
        initialMatchGrades={[]}
        initialMatchningOff={false}
        initialIncludeRelated={false}
        initialHideApplied={false}
        initialOnlyMatched={false}
        hasStatedDesiredOccupation={false}
        hasSeeker={false}
        q=""
        employer={[]}
        sortBy="PublishedAtDesc"
      />,
    );
    expect(
      within(screen.getByRole("button", { name: /^Ort/ })).getByText("1"),
    ).toBeInTheDocument();

    // Extern ändring (chip-× / Rensa alla filter / recent-navigering) →
    // RSC re-render med nya props.
    rerender(
      <JobbHeroFilters
        taxonomy={taxonomy}
        initialOccupationGroup={[]}
        initialOccupationName={[]}
        initialRegion={[]}
        initialMunicipality={[]}
        initialRemote={false}
        initialJunior={false}
        initialEmploymentType={[]}
        initialWorktimeExtent={[]}
        initialMatchGrades={[]}
        initialMatchningOff={false}
        initialIncludeRelated={false}
        initialHideApplied={false}
        initialOnlyMatched={false}
        hasStatedDesiredOccupation={false}
        hasSeeker={false}
        q=""
        employer={[]}
        sortBy="PublishedAtDesc"
      />,
    );
    expect(
      within(screen.getByRole("button", { name: /^Ort/ })).queryByText("1"),
    ).toBeNull();

    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    const dialog = screen.getByRole("dialog", { name: "Ort" });
    const checked = within(dialog)
      .getAllByRole("checkbox")
      .filter((el) => el.getAttribute("aria-checked") === "true");
    expect(checked.length).toBe(0);
  });

  it("ESC stänger popovern", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    expect(screen.getByRole("dialog", { name: "Ort" })).toBeInTheDocument();

    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: "Ort" })).toBeNull();
  });
});

describe("JobbHeroFilters — Yrke tvåkolumns", () => {
  it("höger kolumn tom tills yrkesområde valts; val visar yrkesgrupperna (E2f)", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Yrke/ }));

    const dialog = screen.getByRole("dialog", { name: "Yrke" });
    expect(
      within(dialog).getByText("Välj ett yrkesområde till vänster."),
    ).toBeInTheDocument();
    expect(within(dialog).queryByText("Systemutvecklare")).toBeNull();

    await user.click(within(dialog).getByText("Data/IT"));
    expect(
      within(dialog).getByText("Välj alla yrkesgrupper"),
    ).toBeInTheDocument();
    expect(within(dialog).getByText("Systemutvecklare")).toBeInTheDocument();
    expect(within(dialog).getByText("Mjukvaruarkitekt")).toBeInTheDocument();
  });

  it("byter aktiv vänsterkolumn och commit:ar yrkes-conceptId", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Yrke/ }));

    await user.click(screen.getByRole("button", { name: /Bygg och anläggning/ }));
    await user.click(screen.getByText("Snickare"));

    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?occupationGroup=Z9zz_zzz_zzz",
      { scroll: false },
    );
  });

  it("Välj alla yrkesgrupper materialiserar höger-kolumnens ids (enaxel)", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Yrke/ }));
    await user.click(screen.getByText("Data/IT"));
    await user.click(screen.getByText("Välj alla yrkesgrupper"));

    expect(pushMock).toHaveBeenCalledWith(
      // ONE param per axis with the ids joined (2026-08-01): the repeated form
      // made two different applied states share one Next router-cache entry.
      "/jobb?occupationGroup=MVqp_eS8_kDZ.Q5DF_juj_8do",
      { scroll: false },
    );
  });

  it("bevarar q i URL:en när ett yrke väljs (param-bevarande)", async () => {
    const user = userEvent.setup();
    setup({ q: "backend" });
    await user.click(screen.getByRole("button", { name: /^Yrke/ }));
    await user.click(screen.getByText("Data/IT"));
    await user.click(screen.getByText("Systemutvecklare"));

    expect(pushMock).toHaveBeenCalledWith(
      "/jobb?occupationGroup=MVqp_eS8_kDZ&q=backend",
      { scroll: false },
    );
  });
});

describe("JobbHeroFilters — Filter (#2212)", () => {
  it("an employment-type pick commits ?employmentType= and keeps the page where it is", async () => {
    const user = userEvent.setup();
    // The real concept id from klass2-taxonomy.json, as jobb-klass2-panel.test.tsx uses: the panel
    // is fed exactly the frozen ids in production.
    setup({
      taxonomy: {
        ...taxonomy,
        employmentTypes: [{ conceptId: "PFZr_Syz_cUq", label: "Vanlig anställning" }],
      },
    });
    await user.click(screen.getByRole("button", { name: /^Filter/ }));
    const dialog = screen.getByRole("dialog", { name: "Filter" });
    await user.click(within(dialog).getByText("Vanlig anställning"));

    expect(pushMock).toHaveBeenLastCalledWith("/jobb?employmentType=PFZr_Syz_cUq", { scroll: false });
  });
});

describe("JobbHeroFilters — facet-counts + Visa N annonser (E2c)", () => {
  it("renderar per-option-counts i kommun-rader + Hela länet när fetch svarar", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input);
      const body = url.includes("dimension=Municipality")
        ? { zHxw_uJZ_NNh: 12, AvNB_uwa_6n6: 340 }
        : url.includes("dimension=Region")
          ? { CifL_Rzy_Mku: 1500 }
          : {};
      return new Response(JSON.stringify(body), { status: 200 });
    });
    vi.stubGlobal("fetch", fetchMock);

    try {
      setup();
      await user.click(screen.getByRole("button", { name: /^Ort/ }));
      await user.click(screen.getByText("Stockholms län"));

      // Debounce 300 ms → vänta in counts-renderingen.
      expect(await screen.findByText("(12)")).toBeInTheDocument();
      expect(screen.getByText("(340)")).toBeInTheDocument();
      // "Hela länet"-radens count = region-facetten för aktiva länet.
      expect(screen.getByText(/1\s500/)).toBeInTheDocument();
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it("#2261: an active junior filter reaches the facet-count fetch", async () => {
    const user = userEvent.setup();
    const urls: string[] = [];
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      urls.push(String(input));
      return new Response(JSON.stringify({}), { status: 200 });
    });
    vi.stubGlobal("fetch", fetchMock);

    try {
      setup({ initialJunior: true });
      await user.click(screen.getByRole("button", { name: /^Ort/ }));
      await waitFor(() => expect(urls.length).toBeGreaterThan(0));
      const url = new URL(urls[0]!, "http://localhost");
      expect(url.pathname).toBe("/api/jobb/facet-counts");
      expect(url.searchParams.get("junior")).toBe("true");
    } finally {
      vi.unstubAllGlobals();
    }
  });

  // #2073 — every option's number counts the chosen companies' ads only, and a changed company asks again.
  it.each([
    [/^Ort/, ["Municipality", "Region"]],
    [/^Yrke/, ["OccupationGroup"]],
    [/^Filter/, ["EmploymentType", "WorktimeExtent"]],
  ])("#2073: the chosen employers reach every facet-count fetch of %s", async (pill, dimensions) => {
    const user = userEvent.setup();
    const seen: string[] = [];
    vi.stubGlobal(
      "fetch",
      vi.fn(async (input: RequestInfo | URL) => {
        const url = new URL(String(input), "http://localhost");
        if (url.pathname === "/api/jobb/facet-counts")
          seen.push(`${url.searchParams.get("dimension")}:${url.searchParams.getAll("employer").join("+")}`);
        return new Response(JSON.stringify({}), { status: 200 });
      }),
    );

    try {
      const { rerender } = setup({ employer: ["5566010101", "5566020202"] });
      await user.click(screen.getByRole("button", { name: pill }));
      await waitFor(() =>
        expect([...seen].sort()).toEqual(dimensions.map((d) => `${d}:5566010101+5566020202`)),
      );

      seen.length = 0;
      rerender(filters({ employer: ["5566020202"] }));
      await waitFor(() =>
        expect([...seen].sort()).toEqual(dimensions.map((d) => `${d}:5566020202`)),
      );
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it("visar inga counts vid degradering (fetch saknas) — popovern användbar", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));

    expect(screen.getByText("Solna")).toBeInTheDocument();
    expect(screen.queryByText(/\(\d/)).toBeNull();
  });

  it("backend-fel (502) ger INGA '(0)'-rader — fel ≠ känd nolla (code-reviewer Major 1)", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn(
      async () => new Response(JSON.stringify({}), { status: 502 }),
    );
    vi.stubGlobal("fetch", fetchMock);

    try {
      setup();
      await user.click(screen.getByRole("button", { name: /^Ort/ }));
      await user.click(screen.getByText("Stockholms län"));

      // Vänta in debounce + svar; därefter får INGA count-parenteser finnas
      // ("(0)" vid backend-fel vore desinformation — tom dict är tvetydig).
      await vi.waitFor(() => expect(fetchMock).toHaveBeenCalled());
      expect(screen.getByText("Solna")).toBeInTheDocument();
      expect(screen.queryByText(/\(\d/)).toBeNull();
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it("Visa-knappen singular-böjs vid totalCount 1 (design-reviewer Major 1)", async () => {
    const user = userEvent.setup();
    const { publishTotalCount, resetTotalCountForTest } = await import(
      "@/lib/job-ads/total-count-store"
    );
    resetTotalCountForTest();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));

    act(() => publishTotalCount(1));
    expect(
      screen.getByRole("button", { name: "Visa 1 annons" }),
    ).toBeInTheDocument();

    act(() => publishTotalCount(2));
    expect(
      screen.getByRole("button", { name: "Visa 2 annonser" }),
    ).toBeInTheDocument();
    resetTotalCountForTest();
  });

  it("Visa annonser-knappen stänger popovern (totalCount opublicerad → utan tal)", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));

    const btn = screen.getByRole("button", { name: "Visa annonser" });
    await user.click(btn);
    expect(screen.queryByRole("dialog", { name: "Ort" })).toBeNull();
    // Stängning är navigations-fri — inga router-pushes från knappen.
    expect(pushMock).not.toHaveBeenCalled();
  });
});

describe("JobbHeroFilters — degraderad taxonomi", () => {
  it("visar civil fallback-text när trädet saknas", async () => {
    const user = userEvent.setup();
    render(
      <JobbHeroFilters
        taxonomy={null}
        initialOccupationGroup={[]}
        initialOccupationName={[]}
        initialRegion={[]}
        initialMunicipality={[]}
        initialRemote={false}
        initialJunior={false}
        initialEmploymentType={[]}
        initialWorktimeExtent={[]}
        initialMatchGrades={[]}
        initialMatchningOff={false}
        initialIncludeRelated={false}
        initialHideApplied={false}
        initialOnlyMatched={false}
        hasStatedDesiredOccupation={false}
        hasSeeker={false}
        q=""
        employer={[]}
        sortBy="PublishedAtDesc"
      />,
    );
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    expect(
      screen.getByText(/Län kunde inte laddas just nu/),
    ).toBeInTheDocument();
  });
});

// 2026-06-30 (Klas) — Matchning flyttad hit från resultat-toolbaren. Samma
// .jp-hero-pill-form som Ort/Yrke/Filter; gatad på hasStatedDesiredOccupation.
// Popover-kroppen (JobbMatchGradeFilter) är oförändrad; här verifieras hero-
// wiringen (gate, pill-state, navigering utan commit-flaggan).
describe("JobbHeroFilters — Matchning (flyttad från toolbaren)", () => {
  it("DÖLJER Matchning-pillen när hasStatedDesiredOccupation=false", () => {
    setup({ hasStatedDesiredOccupation: false });
    expect(screen.queryByRole("button", { name: /^Matchning/ })).toBeNull();
  });

  it("VISAR pillen när hasStatedDesiredOccupation=true (även när matchningen är AV)", () => {
    setup({ hasStatedDesiredOccupation: true, initialMatchningOff: true });
    expect(
      screen.getByRole("button", { name: /^Matchning/ }),
    ).toBeInTheDocument();
  });

  it("pillen är data-active=true när matchningen är PÅ", () => {
    setup({ hasStatedDesiredOccupation: true });
    expect(
      screen.getByRole("button", { name: /^Matchning/ }),
    ).toHaveAttribute("data-active", "true");
  });

  it("pillen är data-active=false när matchningen är AV", () => {
    setup({ hasStatedDesiredOccupation: true, initialMatchningOff: true });
    expect(
      screen.getByRole("button", { name: /^Matchning/ }),
    ).toHaveAttribute("data-active", "false");
  });

  it("count-badge speglar antal smalnade grad-val (2 valda → 2)", () => {
    setup({
      hasStatedDesiredOccupation: true,
      initialMatchGrades: ["Good", "Strong"],
    });
    const pill = screen.getByRole("button", { name: /^Matchning/ });
    expect(within(pill).getByText("2")).toBeInTheDocument();
  });

  it("öppnar popovern (role=dialog Matchning) med switchen", async () => {
    const user = userEvent.setup();
    setup({ hasStatedDesiredOccupation: true });
    await user.click(screen.getByRole("button", { name: /^Matchning/ }));
    expect(
      screen.getByRole("dialog", { name: "Matchning" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("switch", { name: "Matchning" }),
    ).toBeInTheDocument();
  });

  it("slå AV switchen → navigerar med ?matchning=off (utan commit-flaggan)", async () => {
    const user = userEvent.setup();
    setup({ hasStatedDesiredOccupation: true });
    await user.click(screen.getByRole("button", { name: /^Matchning/ }));
    await user.click(screen.getByRole("switch", { name: "Matchning" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb?matchning=off", { scroll: false });
  });
});

// HideApplied remains profile-gated and URL-driven.
describe("JobbHeroFilters — Dölj ansökta (hero-toggle)", () => {
  it("DÖLJER toggle:n när hasSeeker=false", () => {
    setup({ hasSeeker: false });
    expect(
      screen.queryByRole("switch", { name: "Dölj ansökta" }),
    ).toBeNull();
  });

  it("VISAR toggle:n när hasSeeker=true", () => {
    setup({ hasSeeker: true });
    expect(
      screen.getByRole("switch", { name: "Dölj ansökta" }),
    ).toBeInTheDocument();
  });

  it("aria-checked reflects the enabled state", () => {
    setup({ hasSeeker: true, initialHideApplied: true });
    expect(
      screen.getByRole("switch", { name: "Dölj ansökta", checked: true }),
    ).toBeInTheDocument();
  });

  it("klick (av → på) navigerar med ?doljAnsokta=on (utan commit-flaggan)", async () => {
    const user = userEvent.setup();
    setup({ hasSeeker: true });
    await user.click(screen.getByRole("switch", { name: "Dölj ansökta" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb?doljAnsokta=on", { scroll: false });
  });

  it("klick (på → av) navigerar till ren /jobb", async () => {
    const user = userEvent.setup();
    setup({ hasSeeker: true, initialHideApplied: true });
    await user.click(screen.getByRole("switch", { name: "Dölj ansökta" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb", { scroll: false });
  });
});

// #551 punkt 4 — Distans som ort-val på /jobb. Husets form för de två befintliga
// booleska axlarna (matchning=off, doljAnsokta=on): pinna den EMITTERADE URL:en,
// inte bara byggaren. buildJobbHref-pinnarna i search-params.test.ts täcker
// byggaren; kedjan popover → commit → push är den led där denna PR:s första
// defekt faktiskt dog (wire-emissionen tappades tyst i en avbruten patch).
describe("Distans i ort-popovern (#551 punkt 4)", () => {
  it("klick (av → på) navigerar med ?distans=on", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByRole("checkbox", { name: "Distans" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb?distans=on", { scroll: false });
  });

  it("klick (på → av) navigerar till ren /jobb", async () => {
    const user = userEvent.setup();
    setup({ initialRemote: true });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByRole("checkbox", { name: "Distans" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb", { scroll: false });
  });

  it("distans reser BREDVID ett kommun-val, aldrig i stället för det", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByRole("checkbox", { name: "Distans" }));
    const href = pushMock.mock.calls.at(-1)![0] as string;
    expect(href).toContain("municipality=zHxw_uJZ_NNh");
    expect(href).toContain("distans=on");
  });

  it("popoverns Rensa nollar distans tillsammans med de två id-axlarna", async () => {
    const user = userEvent.setup();
    setup({ initialRemote: true, initialRegion: ["i46j_HmG_v64"] });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    const dialog = screen.getByRole("dialog", { name: "Ort" });
    await user.click(within(dialog).getByRole("button", { name: /Rensa/ }));
    expect(pushMock).toHaveBeenCalledWith("/jobb", { scroll: false });
  });

  // Ort-pillens räknare är ort-dimensionens statusvisning. Utan distans i den
  // blir ett aktivt Distans-filter osynligt i stängt läge, och Distans är ett
  // ort-värde som en kommun (#2395).
  it("Ort-pillen räknar distans, så filtret syns utan att popovern öppnas", () => {
    setup({ initialRemote: true });
    expect(
      screen.getByRole("button", { name: /^Ort/ }),
    ).toHaveAttribute("data-active", "true");
  });
});


// #2261 — the junior IT filter: one checkbox in the Filter panel, carried as ?junior=on.
describe("Juniora IT-jobb in the Filter panel (#2261)", () => {
  it("a click (off → on) navigates with ?junior=on", async () => {
    const user = userEvent.setup();
    setup();
    await user.click(screen.getByRole("button", { name: /^Filter/ }));
    await user.click(screen.getByRole("checkbox", { name: "Juniora IT-jobb" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb?junior=on", { scroll: false });
  });

  it("a click (on → off) navigates to a clean /jobb", async () => {
    const user = userEvent.setup();
    setup({ initialJunior: true });
    await user.click(screen.getByRole("button", { name: /^Filter/ }));
    await user.click(screen.getByRole("checkbox", { name: "Juniora IT-jobb" }));
    expect(pushMock).toHaveBeenCalledWith("/jobb", { scroll: false });
  });

  it("keeps every other axis when it is turned on", async () => {
    const user = userEvent.setup();
    setup({ q: "java", initialMunicipality: ["zHxw_uJZ_NNh"], initialRemote: true });
    await user.click(screen.getByRole("button", { name: /^Filter/ }));
    await user.click(screen.getByRole("checkbox", { name: "Juniora IT-jobb" }));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.get("junior")).toBe("on");
    expect(url.searchParams.get("q")).toBe("java");
    expect(url.searchParams.get("municipality")).toBe("zHxw_uJZ_NNh");
    expect(url.searchParams.get("distans")).toBe("on");
  });

  // It has no chip, so the Filter pill is where an active junior filter shows while the panel is closed.
  it("the Filter pill counts it, so the filter shows without opening the panel", () => {
    setup({ initialJunior: true });
    const pill = screen.getByRole("button", { name: /^Filter/ });
    expect(pill).toHaveAttribute("data-active", "true");
    expect(pill).toHaveTextContent("1");
  });
});

describe("HideApplied keyboard navigation", () => {
  it.each([" ", "{Enter}"])("preserves the search axes when activated with %s", async (key) => {
    const user = userEvent.setup();
    setup({
      hasSeeker: true,
      hasStatedDesiredOccupation: true,
      q: "backend",
      initialRegion: ["CifL_Rzy_Mku"],
      initialOccupationGroup: ["MVqp_eS8_kDZ"],
      initialRemote: true,
      initialEmploymentType: ["gro4_cWF_6D7"],
      initialWorktimeExtent: ["6YE1_gAC_R2G"],
      initialMatchGrades: ["Good", "Strong"],
      initialIncludeRelated: true,
      employer: ["5566524301"],
      sortBy: "MatchDesc",
      pageSize: "50",
    });
    const control = screen.getByRole("switch", { name: "Dölj ansökta", checked: false });
    control.focus();
    await user.keyboard(key);
    const url = new URL(pushMock.mock.calls.at(-1)?.[0], "http://localhost");
    expect(url.searchParams.get("doljAnsokta")).toBe("on");
    expect(url.searchParams.get("q")).toBe("backend");
    expect(url.searchParams.get("region")).toBe("CifL_Rzy_Mku");
    expect(url.searchParams.get("occupationGroup")).toBe("MVqp_eS8_kDZ");
    expect(url.searchParams.get("distans")).toBe("on");
    expect(url.searchParams.get("employmentType")).toBe("gro4_cWF_6D7");
    expect(url.searchParams.get("worktimeExtent")).toBe("6YE1_gAC_R2G");
    expect(url.searchParams.get("matchGrades")).toBe("Good.Strong");
    expect(url.searchParams.get("employer")).toBe("5566524301");
    expect(url.searchParams.get("sortBy")).toBe("MatchDesc");
    expect(url.searchParams.get("pageSize")).toBe("50");
    expect(url.searchParams.has("page")).toBe(false);
    expect(screen.getByRole("button", { name: /^Matchning/ })).toBeInTheDocument();
  });
});

// #2366 — the chip panel's set-aside values ride every popover commit; the URL writer drops those
// of a group the commit leaves with no active value.
describe("JobbHeroFilters — set-aside chips (#2366)", () => {
  const parked = {
    region: [],
    municipality: ["AvNB_uwa_6n6"],
    occupationGroup: [],
    occupationName: [],
    employmentType: [],
    remote: false,
  };

  it("carries them through a pick in the same group", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Västra Götalands län"));
    await user.click(screen.getByText("Göteborg"));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  // #2395 — Distans is an Ort value: set aside, it reads as off here, like a set-aside place.
  it("a set-aside Distans shows unticked and is not counted in the pill", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked: { ...parked, remote: true } });
    const pill = screen.getByRole("button", { name: /^Ort/ });
    expect(pill).toHaveTextContent("1");
    await user.click(pill);
    expect(screen.getByRole("checkbox", { name: "Distans" })).not.toBeChecked();
  });

  it("ticking a set-aside Distans makes it active and drops the set-aside flag", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked: { ...parked, remote: true } });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByRole("checkbox", { name: "Distans" }));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.get("distans")).toBe("on");
    expect(url.searchParams.has("parkedDistans")).toBe(false);
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  it("a pick in Ort carries a set-aside Distans", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked: { ...parked, remote: true } });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Västra Götalands län"));
    await user.click(screen.getByText("Göteborg"));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.get("parkedDistans")).toBe("on");
  });

  it("an active Distans keeps Ort's set-aside places when the last place is unticked", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], initialRemote: true, parked });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.has("municipality")).toBe(false);
    expect(url.searchParams.get("distans")).toBe("on");
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  it("carries them through a toggle outside the group", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked, hasSeeker: true });
    await user.click(screen.getByRole("switch", { name: "Dölj ansökta" }));
    const url = new URL(pushMock.mock.calls.at(-1)![0] as string, "http://localhost");
    expect(url.searchParams.get("parkedMunicipality")).toBe("AvNB_uwa_6n6");
  });

  // dotnet-architect N1 (PR #2370): a second pick while the first navigation is in flight builds on
  // the first pick's set-aside values, not on the props. The real router keeps the transition
  // pending until the page arrives; here the mocked push sets a state that suspends inside the same
  // transition, which holds it open the same way.
  it("a pick in flight does not bring back the values the previous pick dropped", async () => {
    const pending = new Promise<never>(() => undefined);
    let setHref: (href: string) => void = () => undefined;
    function Navigation() {
      const [href, set] = useState("");
      setHref = set;
      if (href !== "") use(pending);
      return null;
    }
    pushMock.mockImplementation((href: string) => setHref(href));
    const user = userEvent.setup();
    render(
      <>
        <JobbHeroFilters
          taxonomy={taxonomy}
          initialOccupationGroup={[]}
          initialOccupationName={[]}
          initialRegion={[]}
          initialMunicipality={["zHxw_uJZ_NNh"]}
          initialRemote={false}
          initialJunior={false}
          initialEmploymentType={[]}
          initialWorktimeExtent={[]}
          initialMatchGrades={[]}
          initialMatchningOff={false}
          initialIncludeRelated={false}
          initialHideApplied={false}
          initialOnlyMatched={false}
          hasStatedDesiredOccupation={false}
          hasSeeker={false}
          q=""
          employer={[]}
          sortBy="PublishedAtDesc"
          parked={parked}
        />
        <Suspense fallback={null}>
          <Navigation />
        </Suspense>
      </>,
    );
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    // The first pick empties Ort, so its set-aside value goes.
    await user.click(screen.getByText("Solna"));
    expect(pushMock).toHaveBeenLastCalledWith("/jobb", { scroll: false });
    // The second pick makes Ort active again: Göteborg, which as its region's only municipality
    // collapses to the region. The props still set Stockholm aside; the first pick's overlay does not.
    await user.click(screen.getByText("Västra Götalands län"));
    await user.click(screen.getByText("Göteborg"));
    expect(pushMock).toHaveBeenLastCalledWith("/jobb?region=oDpK_oQy_3Zc", { scroll: false });
    pushMock.mockReset();
  });

  // dotnet-architect (PR #2372): the popover drops a set-aside value its pick covers, as every
  // writer does, so the URL never sets aside what the list shows.
  it("drops one the pick covers: the whole region of a set-aside municipality", async () => {
    const user = userEvent.setup();
    setup({
      initialMunicipality: ["zHxw_uJZ_NNh"],
      parked,
      parents: { AvNB_uwa_6n6: "CifL_Rzy_Mku", zHxw_uJZ_NNh: "CifL_Rzy_Mku" },
    });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Hela Stockholms län"));
    expect(pushMock).toHaveBeenLastCalledWith("/jobb?region=CifL_Rzy_Mku", { scroll: false });
  });

  it("drops them when the pick leaves their group with no active value", async () => {
    const user = userEvent.setup();
    setup({ initialMunicipality: ["zHxw_uJZ_NNh"], parked });
    await user.click(screen.getByRole("button", { name: /^Ort/ }));
    await user.click(screen.getByText("Stockholms län"));
    await user.click(screen.getByText("Solna"));
    expect(pushMock).toHaveBeenLastCalledWith("/jobb", { scroll: false });
  });
});
