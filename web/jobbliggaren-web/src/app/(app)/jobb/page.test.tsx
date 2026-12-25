import { describe, it, expect, vi, beforeEach } from "vitest";
import { use } from "react";
import { act, render, screen } from "@testing-library/react";
import { createTranslator } from "next-intl";
import svPages from "../../../../messages/sv/pages.json";
import { JobAdList } from "@/components/job-ads/job-ad-list";
import type { JobAdDto } from "@/lib/dto/job-ads";
import type { JobbUrlState } from "@/lib/job-ads/search-params";
import JobbPage from "./page";

/**
 * /jobb — the heading outline (#1395, sibling of #1383 on `/cv`).
 *
 * `heading-order` is an axe BEST-PRACTICE rule, not `wcag2a`/`wcag2aa`, so a WCAG-tagged run
 * cannot fail on it and reported 0 violations the whole time the skip was live. The pin has
 * to be a test.
 *
 * ⚠ SCOPE, and the two seams it needs.
 *
 * `JobbResults` is an async Server Component: React refuses to render one into a client root,
 * so the page cannot be mounted with it in the tree. It is replaced here by a sync component
 * rendering the REAL `JobAdList` with real `JobAdDto`s — the same component production renders
 * inside that same section, from `getJobAds`'s items. The seam does drop two of that branch's
 * children, `JobbResultsToolbar` and `JobAdPagination`; what makes it faithful on the axis
 * measured here is that neither emits a heading, so `JobAdCard` is the whole results subtree's
 * only heading producer either way. The h3 levels below are therefore the production card's
 * own, and the wrong-fix mutation (promoting `.jp-job__title` to h2) is caught by the very
 * assertions that catch the missing h2.
 *
 * The hero islands are mocked because they are `"use client"` and need router context that
 * says nothing about the outline. That they render no heading is not assumed here — it is a
 * DOCUMENT-level property, measured live by an axe `best-practice` run on the authed page,
 * the same division of labour `/cv`'s suite draws. The live document also carries the site
 * footer's h2s AFTER the cards; a jump back up is never a skip, so the two readings agree.
 */

const redirect = vi.fn();
const getServerSession = vi.fn();
const getMyProfile = vi.fn();
const getRecentSearches = vi.fn();
const getSavedJobAds = vi.fn();
const getTaxonomyTree = vi.fn();
const getJuniorItCount = vi.fn();
// #2366 — the chip panel's labels read. A default answer, so every block below renders a page.
type LabelRow = { conceptId: string; label: string | null; widerConceptId?: string | null };
const resolveTaxonomyLabels = vi.fn<
  (ids: ReadonlyArray<string>) => Promise<{ kind: "ok"; data: LabelRow[] } | { kind: "error" }>
>(async () => ({ kind: "ok", data: [] }));

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: string) =>
    createTranslator({
      locale: "sv",
      messages: { pages: svPages },
      namespace: namespace as "pages" | undefined,
    }),
}));

vi.mock("next/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), replace: vi.fn() }),
  redirect: (url: string) => {
    redirect(url);
    throw new Error(`NEXT_REDIRECT:${url}`);
  },
}));

vi.mock("@/lib/auth/session", () => ({
  getServerSession: () => getServerSession(),
}));
vi.mock("@/lib/api/me", () => ({ getMyProfile: () => getMyProfile() }));
vi.mock("@/lib/api/recent-searches", () => ({
  getRecentSearches: () => getRecentSearches(),
}));
vi.mock("@/lib/api/saved-job-ads", () => ({
  getSavedJobAds: () => getSavedJobAds(),
}));
vi.mock("@/lib/api/taxonomy", () => ({
  getTaxonomyTree: () => getTaxonomyTree(),
  resolveTaxonomyLabels: (ids: ReadonlyArray<string>) => resolveTaxonomyLabels(ids),
}));
// ADR 0188 — the hero's fifth read, the junior quick link's count. Its own behaviour is pinned beside the reader.
vi.mock("@/lib/api/junior-it-count", () => ({
  getJuniorItCount: () => getJuniorItCount(),
}));

// Hero furniture: client islands with router/context needs, no heading of their own.
// #2199 PR 2b — the hero stand-in reads the save verdict the way the real hero does, so the provider pin
// at the bottom of this file can see whether the page carries the results' verdict up to it.
vi.mock("@/components/job-ads/jobb-hero-search", async () => {
  const { useIsSearchStorable } = await import("@/components/job-ads/search-storability");
  const { useJobbNavigation } = await import("@/components/job-ads/jobb-navigation");
  return {
    JobbHeroSearch: (props: Record<string, unknown>) => {
      heroSearchProps = props;
      sharedState = useJobbNavigation().state;
      return (
        <span data-testid="hero-storable">{String(useIsSearchStorable(probeSearch()))}</span>
      );
    },
  };
});
// #2373 — the search the page shares with its controls: the field, the filter row, the chips and the sort.
let sharedState: JobbUrlState | null = null;
let heroSearchProps: Record<string, unknown> | null = null;
let heroFiltersProps: Record<string, unknown> | null = null;
vi.mock("@/components/job-ads/jobb-hero-filters", () => ({
  JobbHeroFilters: (props: Record<string, unknown>) => {
    heroFiltersProps = props;
    return null;
  },
}));
// #2366 — what the page hands the chip panel.
let chipPanelProps: Record<string, unknown> | null = null;
vi.mock("@/components/job-ads/jobb-chip-panel", () => ({
  JobbChipPanel: (props: Record<string, unknown>) => {
    chipPanelProps = props;
    return null;
  },
}));
vi.mock("@/components/recent-searches/recent-searches-hero-chip", () => ({
  RecentSearchesHeroChip: () => null,
}));
vi.mock("@/components/saved-job-ads/saved-job-ads-hero-chip", () => ({
  SavedJobAdsHeroChip: () => null,
}));
// ADR 0188 — the stand-in shows what the page decided to pass, which is what the block at the bottom pins.
vi.mock("@/components/job-ads/jobb-quick-links", () => ({
  JobbQuickLinks: (props: {
    juniorCount: number | null;
    juniorEnabled: boolean | null;
    searches: ReadonlyArray<{ id: string }> | null;
  }) => (
    <span
      data-testid="quick-links"
      data-junior={String(props.juniorCount)}
      data-junior-enabled={String(props.juniorEnabled)}
      data-searches={props.searches === null ? "null" : props.searches.map((search) => search.id).join(",")}
    />
  ),
}));

// The async-RSC seam described above. `ads` is set per test; `resultsProps` is what the page passed.
let ads: JobAdDto[] = [];
let resultsProps: Record<string, unknown> | null = null;
// #2271 — what the page asked the list for, and the wait for it while a test holds one.
let readRequest: Record<string, unknown> | null = null;
let loading: Promise<void> | null = null;
// The sort select's Server Action, which no test here reaches.
vi.mock("@/lib/actions/recent-searches", () => ({ captureRecentSearchAction: vi.fn() }));
vi.mock("@/components/job-ads/jobb-results", async () => {
  const { ReportSearchStorability } = await import("@/components/job-ads/search-storability");
  return {
    readJobbResults: (request: Record<string, unknown>) => {
      readRequest = request;
      return Promise.resolve();
    },
    JobbResultsCount: () => {
      if (loading !== null) use(loading);
      return <span>2 träffar</span>;
    },
    JobbResults: (props: Record<string, unknown>) => {
      resultsProps = props;
      if (loading !== null) use(loading);
      return (
        <>
          <ReportSearchStorability search={probeSearch()} storable />
          <JobAdList jobAds={ads} />
        </>
      );
    },
  };
});

// A function, not a const: the mock factories above are hoisted and run before this module's body.
function probeSearch() {
  return {
    q: "backend",
    occupationGroup: [],
    occupationName: [],
    region: [],
    municipality: [],
    remote: false,
    junior: false,
    employmentType: [],
    worktimeExtent: [],
    matchGrades: [],
    employer: [],
    sortBy: "PublishedAtDesc" as const,
  };
}

// The h3's accessible name is the title and nothing else, which is what `getByRole("heading",
// { name })` below depends on: `JobAdList` is rendered with no `newIdSet`/`savedIdSet`/
// `appliedIdSet`/`followedIdSet`/`matchGradeById`, so `JobTags` returns null outright and no
// `MatchChip` renders. `publishedAt` is inert here — it renders in `.jp-job__meta`, outside the
// h3. (The freshness tag that used to make the date load-bearing was removed 2026-07-21,
// #1000-review; `job-ad-list.test.tsx` carried the same stale note and is corrected with this.)
const sampleAd = (id: string, title: string): JobAdDto => ({
  id,
  title,
  companyName: "Acme AB",
  url: `https://example.com/jobb/${id}`,
  source: "Platsbanken",
  status: "Active",
  publishedAt: "2026-04-01T08:00:00Z",
  expiresAt: null,
  createdAt: "2026-04-01T08:01:00Z",
});

/** Tag-derived levels in DOM order. An ARIA-only heading would yield NaN and pass every
 *  comparison in `firstSkip` silently, so this fails loud rather than measuring nothing. */
function outline(): number[] {
  return screen.getAllByRole("heading").map((el) => {
    const level = Number(el.tagName.slice(1));
    if (!Number.isInteger(level)) {
      throw new Error(`outline(): <${el.tagName}> has no tag-derived heading level`);
    }
    return level;
  });
}

/** The first skipped level, as a readable string — or null when the outline is sound.
 *  A fold, not an index walk: `noUncheckedIndexedAccess` types `levels[i]` as possibly
 *  undefined, and the obvious per-pair guard skips the comparison rather than making it. */
function firstSkip(levels: number[]): string | null {
  const [first, ...rest] = levels;
  if (first === undefined) return null;
  let prev = first;
  for (const [i, here] of rest.entries()) {
    if (here > prev + 1) return `h${prev} -> h${here} at position ${i + 1}`;
    prev = here;
  }
  return null;
}

const renderPage = async (params: Record<string, string> = {}) =>
  render(await JobbPage({ searchParams: Promise.resolve(params) }));

describe("/jobb — the heading outline skips no level (WCAG 1.3.1, #1395)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    ads = [];
    getServerSession.mockResolvedValue({ id: "u1", email: "u@example.test" });
    getMyProfile.mockResolvedValue({
      kind: "ok",
      data: { hasStatedDesiredOccupation: false },
    });
    getRecentSearches.mockResolvedValue({ kind: "ok", data: [] });
    getSavedJobAds.mockResolvedValue({ kind: "ok", data: [] });
    getTaxonomyTree.mockResolvedValue({ kind: "ok", data: null });
    getJuniorItCount.mockResolvedValue({ kind: "error" });
  });

  it("goes h1 -> h2 -> h3 when result cards render, and the h2 is the region's own", async () => {
    ads = [sampleAd("a1", "Backend-utvecklare"), sampleAd("a2", "Frontend-utvecklare")];

    await renderPage();

    expect(firstSkip(outline())).toBeNull();
    // The levels are NAMED, not merely counted. A bare skip check also passes the WRONG fix,
    // where the card title is promoted to h2 and the outline reads [1,2,2] with no skip in it.
    expect(screen.getByRole("heading", { level: 1, name: "Sök jobb" })).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 2, name: "Lediga jobb" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 3, name: "Backend-utvecklare" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 3, name: "Frontend-utvecklare" }),
    ).toBeInTheDocument();
  });

  it("names the results region, so the h2 is a landmark label and not loose text", async () => {
    ads = [sampleAd("a1", "Backend-utvecklare")];

    await renderPage();

    // By ROLE AND NAME, never by the attribute: a selector for `[aria-labelledby="x"]` passes
    // even when the id it points at is gone — and that is exactly the state where the region
    // loses its name and stops being a landmark.
    expect(screen.getByRole("region", { name: "Lediga jobb" })).toBeInTheDocument();
  });

  it("keeps the region labelled when the search returns nothing", async () => {
    // The empty state replaces the CARDS, not the region: the count line and the sort control
    // still render, so the heading that names them must not disappear with the results.
    // (`.jp-empty__title` stays a div — visually a heading, but the class is shared across
    // every empty state in the tree, so promoting it here would be a fix in one place out of N.)
    ads = [];

    await renderPage();

    expect(firstSkip(outline())).toBeNull();
    // Positive first: `firstSkip([])` is null, so a page rendering no headings at all would
    // pass that line on its own.
    expect(screen.getByRole("heading", { level: 1, name: "Sök jobb" })).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 2, name: "Lediga jobb" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Inga jobb hittades")).toBeInTheDocument();
  });

  it("states the heading INVARIANTLY — never the count, never the search term", async () => {
    // `foretag-sok-results.tsx`'s written rule, and here it is also what lets the heading sit
    // OUTSIDE the Suspense boundary: a count is data-bound and could not render before the
    // results land. A heading that grew a number would silently move back inside, and the
    // band `loading.tsx` reserves would stop matching.
    //
    // TWO axes, because only one of them has a reachable mutant. The result set is the axis
    // the rule is written about, but the heading receives no result data at all, so nothing
    // short of moving it inside the boundary can make it vary there. `searchParams` IS in
    // scope here, which makes "Lediga jobb för sjuksköterska" the regression this surface can
    // actually grow — so the term is varied too, and neither reading may move.
    ads = [sampleAd("a1", "Backend-utvecklare"), sampleAd("a2", "Frontend-utvecklare")];
    const { unmount: unmountA } = await renderPage();
    const withResults = screen.getByRole("heading", { level: 2 }).textContent;
    unmountA();

    ads = [];
    const { unmount: unmountB } = await renderPage();
    const withNone = screen.getByRole("heading", { level: 2 }).textContent;
    unmountB();

    ads = [sampleAd("a1", "Backend-utvecklare")];
    await renderPage({ q: "sjuksköterska" });
    const withTerm = screen.getByRole("heading", { level: 2 }).textContent;

    expect(withResults).toBe("Lediga jobb");
    // Every reading is kept: one alone cannot tell "invariant" from "measured the same state
    // twice", which is the same reason the CLS check captures each state separately.
    expect(withNone).toBe(withResults);
    expect(withTerm).toBe(withResults);
  });
});

/**
 * #1505 — the CALL SITE of the live region.
 *
 * `announcer.test.tsx` proves the mechanism works. It cannot prove this page mounts it, and
 * `Announce` is inert without a provider BY DESIGN — so deleting `<Announcer>` from `page.tsx`
 * leaves no type error, no runtime error and every other unit test green while `/jobb` announces
 * nothing at all. `code-reviewer` Major 3 on PR #1504 named this inversion on the sibling surface.
 *
 * What is asserted is PRESENCE and EMPTINESS, not placement relative to the boundary: `<Suspense>`
 * emits no DOM nodes of its own when it does not suspend, so a placement assertion would pass
 * either way and measure nothing (the vacuous pin retracted from PR #1504).
 */
describe("/jobb — the page mounts the live region itself", () => {
  it("renders the region, and renders it EMPTY", async () => {
    ads = [sampleAd("a1", "Backend-utvecklare")];
    const { container } = await renderPage();

    const live = container.querySelector('p[role="status"][aria-live="polite"]');
    expect(live).not.toBeNull();
    expect(live).toHaveAttribute("aria-atomic", "true");
    // Empty at first paint is the half ARIA22 actually requires; a region that arrives holding
    // its sentence is the defect #1505 was filed for.
    expect(live).toHaveTextContent("");
  });
});

// #2271 — a search replaces the count and the list. The sort select used to go with them, and the focus in it.
describe("/jobb — what a search leaves standing", () => {
  it("keeps the sort select, and the focus in it, while a search loads its list and when it lands", async () => {
    ads = [sampleAd("a1", "Backend-utvecklare")];
    const { rerender } = await renderPage();
    const sort = screen.getByLabelText("Sortera");
    sort.focus();

    let land = () => {};
    loading = new Promise<void>((resolve) => {
      land = resolve;
    });
    const search = await JobbPage({ searchParams: Promise.resolve({ sortBy: "ExpiresAtAsc" }) });
    // React does not come back to a boundary that suspended in a synchronous act, which `rerender` alone is.
    await act(async () => rerender(search));
    const container = document.body;
    expect(screen.getByLabelText("Sortera")).toBe(sort);
    expect(container.querySelector(".jp-job-skeleton")).not.toBeNull();
    expect(container.querySelector(".jp-results-toolbar")).toHaveTextContent("Söker bland annonser…");

    await act(async () => land());
    loading = null;

    expect(container.querySelector(".jp-job-skeleton")).toBeNull();
    expect(container.querySelector(".jp-results-toolbar")).toHaveTextContent("2 träffar");
    expect(screen.getByLabelText("Sortera")).toBe(sort);
    expect(sort).toHaveFocus();
  });

  it("asks for a page number the API can count to, whatever the address says", async () => {
    await renderPage({ page: "99999999999" });
    const page = readRequest?.page as number;
    expect(page).toBeGreaterThan(1_000_000);
    expect(page * 100).toBeLessThanOrEqual(2 ** 31 - 1);
  });
});

/**
 * #2199 PR 2b — the CALL SITE of the save-verdict provider, for the reason the block above pins the live
 * region's: the hero renders outside the results' Suspense boundary, and without `<SearchStorability>`
 * around both the verdict never reaches it, so "Spara sökningen" would never be offered with every
 * other test green.
 */
describe("/jobb — the page carries the results' save verdict to the hero", () => {
  it("lets the hero read the verdict the results report", async () => {
    ads = [sampleAd("a1", "Backend-utvecklare")];
    await renderPage();

    expect(screen.getByTestId("hero-storable")).toHaveTextContent("true");
  });
});

// #2285 — /jobb no longer reads `commit`: a planted link carries it to the page and the page passes
// nothing on, so the list query stores nothing whatever the link said.
describe("/jobb — a planted commit flag reaches nothing", () => {
  it("passes no commit on to the results", async () => {
    ads = [];
    resultsProps = null;
    await renderPage({ q: "planterad", commit: "true" });

    expect(resultsProps).not.toBeNull();
    expect(resultsProps).not.toHaveProperty("commit");
    expect(resultsProps).toHaveProperty("urlState.q", "planterad");
  });
});

// Every control writes the whole URL, so the state they share must hold each toggle or a choice switches it back.
describe("/jobb — the view toggles", () => {
  it("reach the state every control writes from", async () => {
    ads = [];
    sharedState = null;
    await renderPage({
      matchning: "off",
      relaterade: "on",
      doljAnsokta: "on",
      baraMatchade: "on",
    });

    expect(sharedState).toMatchObject({
      matchningOff: true,
      includeRelated: true,
      hideApplied: true,
      onlyMatched: true,
    });
  });
});

// #2366 — the page parses the set-aside chips once, normalised, and hands the same value to the
// results and to every control.
describe("/jobb — set-aside chips", () => {
  it("normalises them against the active values and passes them on", async () => {
    ads = [];
    resultsProps = null;
    sharedState = null;
    await renderPage({
      municipality: "m1",
      parkedMunicipality: "m2.m1",
      parkedOccupationGroup: "og2",
      parkedDistans: "on",
    });

    const expected = {
      region: [],
      municipality: ["m2"],
      occupationGroup: [],
      occupationName: [],
      employmentType: [],
      remote: true,
    };
    expect(resultsProps).toHaveProperty("urlState.parked", expected);
    expect(sharedState).toHaveProperty("parked", expected);
  });

  // #2395 — Distans is an Ort value: active, it keeps Ort's set-aside places; it is never set aside
  // beside itself.
  it("reads Distans into the Ort group", async () => {
    ads = [];
    resultsProps = null;
    await renderPage({ distans: "on", parkedMunicipality: "m1", parkedDistans: "on" });

    expect(resultsProps).toHaveProperty("urlState.remote", true);
    expect(resultsProps).toHaveProperty("urlState.parked.municipality", ["m1"]);
    expect(resultsProps).toHaveProperty("urlState.parked.remote", false);
  });
});

// #2366 — the chip panel's names and wider values are read once, on the page, for every value it
// shows; a failed read gives the panel nothing to replace what it knows, and nothing to prune by.
describe("/jobb — the chip panel", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    ads = [];
    chipPanelProps = null;
    resultsProps = null;
    getServerSession.mockResolvedValue({ id: "u1", email: "u@example.test" });
    getMyProfile.mockResolvedValue({ kind: "ok", data: { hasStatedDesiredOccupation: true } });
    getRecentSearches.mockResolvedValue({ kind: "ok", data: [] });
    getSavedJobAds.mockResolvedValue({ kind: "ok", data: [] });
    getTaxonomyTree.mockResolvedValue({ kind: "ok", data: null });
    getJuniorItCount.mockResolvedValue({ kind: "error" });
  });

  it("reads the names of the active and the set-aside values in one call, each id once", async () => {
    await renderPage({
      region: "r1",
      municipality: "m1.m2",
      worktimeExtent: "w1",
      parkedMunicipality: "m3.m1",
    });

    expect(resolveTaxonomyLabels).toHaveBeenCalledTimes(1);
    expect([...(resolveTaxonomyLabels.mock.calls[0]?.[0] ?? [])].sort()).toEqual(
      ["m1", "m2", "m3", "r1", "w1"],
    );
  });

  it("hands the panel the names and wider values the read knew, and leaves out the rest", async () => {
    resolveTaxonomyLabels.mockResolvedValueOnce({
      kind: "ok",
      data: [
        { conceptId: "m1", label: "Ale", widerConceptId: "r1" },
        { conceptId: "r1", label: "Västra Götalands län", widerConceptId: null },
        { conceptId: "gone", label: null, widerConceptId: null },
      ],
    });
    await renderPage({ municipality: "m1", region: "r1" });

    expect(chipPanelProps).toHaveProperty("labels", { m1: "Ale", r1: "Västra Götalands län" });
    expect(chipPanelProps).toHaveProperty("parents", { m1: "r1" });
  });

  it("a failed read hands over no names and no wider values", async () => {
    resolveTaxonomyLabels.mockResolvedValueOnce({ kind: "error" });
    await renderPage({ municipality: "m1" });

    expect(chipPanelProps).toHaveProperty("labels", {});
    expect(chipPanelProps).toHaveProperty("parents", {});
  });

  it("the controls and the results read the same URL state", async () => {
    await renderPage({ municipality: "m1", q: "java", sortBy: "ExpiresAtAsc" });

    expect(sharedState).toBe(resultsProps?.urlState);
    expect(sharedState).toHaveProperty("sortBy", "ExpiresAtAsc");
  });

  it("an address by relevance with no word to rank by is read as newest first", async () => {
    await renderPage({ municipality: "m1", sortBy: "Relevance" });
    expect(sharedState).toHaveProperty("sortBy", "PublishedAtDesc");
    await renderPage({ q: "-java", sortBy: "Relevance" });
    expect(sharedState).toHaveProperty("sortBy", "PublishedAtDesc");
    await renderPage({ q: "java", sortBy: "Relevance" });
    expect(sharedState).toHaveProperty("sortBy", "Relevance");
  });

  it("grade chips follow matching: on with a stated occupation, off with ?matchning=off", async () => {
    await renderPage({});
    expect(chipPanelProps).toHaveProperty("matchActive", true);
    await renderPage({ matchning: "off" });
    expect(chipPanelProps).toHaveProperty("matchActive", false);
  });

  // design-reviewer Minor 3 (PR #2372): the results heading, right above the panel, not the h1.
  it("falls back to the results heading, which can take focus, when a removal leaves no chip", async () => {
    await renderPage({ q: "java" });
    expect(chipPanelProps).toHaveProperty("fallbackFocusId", "jobb-results-title");
    expect(screen.getByRole("heading", { level: 2, name: "Lediga jobb" })).toHaveAttribute(
      "tabindex",
      "-1",
    );
  });

  // dotnet-architect (PR #2372): one rule, read where the URL is read. A set-aside value an active
  // wider value covers reaches no island, so no writer can bring it back.
  it("hands every island the set-aside values without those an active wider value covers", async () => {
    resolveTaxonomyLabels.mockResolvedValueOnce({
      kind: "ok",
      data: [
        { conceptId: "r1", label: "Västra Götalands län", widerConceptId: null },
        { conceptId: "m2", label: "Mölndal", widerConceptId: "r1" },
        { conceptId: "m1", label: "Göteborg", widerConceptId: "r1" },
      ],
    });
    await renderPage({ region: "r1", municipality: "m2", parkedMunicipality: "m1" });

    expect(resultsProps).toHaveProperty("urlState.parked.municipality", []);
    expect(sharedState).toHaveProperty("parked.municipality", []);
    expect(heroSearchProps).toHaveProperty("parents", { m2: "r1", m1: "r1" });
    expect(heroFiltersProps).toHaveProperty("parents", { m2: "r1", m1: "r1" });
  });

  it("hands the results the matching flags it derived once", async () => {
    await renderPage({ matchning: "off" });
    expect(resultsProps).toHaveProperty("matchActive", false);
    expect(readRequest).toHaveProperty("matchActive", false);
  });
});

/**
 * ADR 0188 (#2265, amended for #2275) — what the page hands the quick-link row. The junior link shows only when the
 * profile says it is on AND the count was read AND it is above 0 (security-auditor m3: hidden at 0 and on error). The
 * row gets every recent search, in the list's order, and the junior switch for its Anpassa list. The row itself is
 * pinned in jobb-quick-links.test.tsx.
 */
describe("/jobb — the quick links the hero shows", () => {
  const marked = { id: "m1", isQuickLink: true };
  const unmarked = { id: "u1", isQuickLink: false };

  beforeEach(() => {
    vi.clearAllMocks();
    ads = [];
    getServerSession.mockResolvedValue({ id: "u1", email: "u@example.test" });
    getMyProfile.mockResolvedValue({
      kind: "ok",
      data: { hasStatedDesiredOccupation: false, juniorQuickLinkEnabled: true },
    });
    getRecentSearches.mockResolvedValue({ kind: "ok", data: [unmarked, marked] });
    getSavedJobAds.mockResolvedValue({ kind: "ok", data: [] });
    getTaxonomyTree.mockResolvedValue({ kind: "ok", data: null });
    getJuniorItCount.mockResolvedValue({ kind: "ok", data: { count: 152 } });
  });

  it("passes the count, every recent search and the junior switch when everything was read", async () => {
    await renderPage();

    const row = screen.getByTestId("quick-links");
    expect(row).toHaveAttribute("data-junior", "152");
    expect(row).toHaveAttribute("data-junior-enabled", "true");
    expect(row).toHaveAttribute("data-searches", "u1,m1");
  });

  it("passes the junior switch as off when the user switched it off", async () => {
    getMyProfile.mockResolvedValue({ kind: "ok", data: { hasStatedDesiredOccupation: false, juniorQuickLinkEnabled: false } });

    await renderPage();

    expect(screen.getByTestId("quick-links")).toHaveAttribute("data-junior-enabled", "false");
  });

  it.each([
    ["could not be read", { kind: "error" }],
    ["was rate limited", { kind: "rateLimited", retryAfterSeconds: 5 }],
  ])("passes no searches when the recent searches %s, so the row offers no Anpassa", async (_case, answer) => {
    getRecentSearches.mockResolvedValue(answer);

    await renderPage();

    expect(screen.getByTestId("quick-links")).toHaveAttribute("data-searches", "null");
  });

  it("passes no junior switch when the profile could not be read, so the row offers no Anpassa", async () => {
    getMyProfile.mockResolvedValue({ kind: "error" });

    await renderPage();

    expect(screen.getByTestId("quick-links")).toHaveAttribute("data-junior-enabled", "null");
  });

  it.each([
    ["the user switched the link off", () =>
      getMyProfile.mockResolvedValue({ kind: "ok", data: { hasStatedDesiredOccupation: false, juniorQuickLinkEnabled: false } })],
    ["the profile could not be read", () => getMyProfile.mockResolvedValue({ kind: "error" })],
    ["the count could not be read", () => getJuniorItCount.mockResolvedValue({ kind: "error" })],
    ["the count was rate limited", () => getJuniorItCount.mockResolvedValue({ kind: "rateLimited", retryAfterSeconds: 5 })],
    ["the count is 0", () => getJuniorItCount.mockResolvedValue({ kind: "ok", data: { count: 0 } })],
  ])("hides the junior link when %s", async (_case, arrange) => {
    arrange();
    await renderPage();

    expect(screen.getByTestId("quick-links")).toHaveAttribute("data-junior", "null");
  });

  it("keeps the row mounted with no link to show, so a removal's status outlives the last link", async () => {
    getJuniorItCount.mockResolvedValue({ kind: "ok", data: { count: 0 } });
    getRecentSearches.mockResolvedValue({ kind: "ok", data: [unmarked] });

    await renderPage();

    const row = screen.getByTestId("quick-links");
    expect(row).toHaveAttribute("data-junior", "null");
    expect(row).toHaveAttribute("data-searches", "u1");
  });
});
