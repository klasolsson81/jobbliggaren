import { describe, it, expect, vi, beforeEach } from "vitest";
import { render } from "@testing-library/react";
import { createTranslator, createFormatter } from "next-intl";
import svJobads from "../../../messages/sv/jobads.json";
import { Announcer } from "@/components/common/announcer";
import {
  ReportSearchStorability,
  SearchStorability,
  useIsSearchStorable,
} from "@/components/job-ads/search-storability";
import type { JobAdDto } from "@/lib/dto/job-ads";
import type { JobbRawSearchParams, JobbUrlState } from "@/lib/job-ads/search-params";
import { resetTotalCountForTest, useTotalCount } from "@/lib/job-ads/total-count-store";

/**
 * #1505 — the END of the load, announced. Sibling of `/foretag/sok`'s block in
 * `foretag-sok-results.test.tsx` (#1092), against the same criterion.
 *
 * These render inside `Announcer`, which is how `page.tsx` composes them. Without the wrapper
 * `Announce` is inert by design, so the assertions below would pass vacuously against a results
 * tree that announced nothing — the wrapper is the production shape, not test scaffolding.
 *
 * FOUR cases because `JobbResults` has four branches that render, and PR #1504's review found that
 * closing only the happy ones breaks the PR's own rule: a start that is never closed leaves a
 * screen reader waiting on a load that has in fact finished. `unauthorized` is the fifth branch and
 * is deliberately absent — it `redirect()`s before rendering, so it presents no status message for
 * 4.1.3 to bite on.
 */

const getJobAds = vi.fn();
const getJobAdStatusBatch = vi.fn();
const getJobAdMatchTags = vi.fn();
const getEmployerApplicationCounts = vi.fn();
const getFollowedJobAdIds = vi.fn();
const getJobsWatermark = vi.fn();
const markJobsSeen = vi.fn();
const getSessionId = vi.fn();

vi.mock("next-intl/server", () => ({
  getTranslations: async (namespace?: string) =>
    createTranslator({
      locale: "sv",
      messages: { jobads: svJobads },
      namespace: namespace as "jobads.ui" | undefined,
    }),
  // The real formatter for `sv`, so the announced number carries the same non-breaking group
  // separator production emits. A stub returning `String(n)` would let a formatting regression
  // through the one assertion written to catch it.
  getFormatter: async () => createFormatter({ locale: "sv" }),
}));

// `after()` schedules the watermark write; it is irrelevant to what is announced, and running it
// would pull a fetch into the assertion path.
vi.mock("next/server", () => ({ after: () => undefined }));
vi.mock("next/navigation", () => ({
  redirect: (url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`);
  },
}));

vi.mock("@/lib/auth/session", () => ({ getSessionId: () => getSessionId() }));
vi.mock("@/lib/api/job-ads", () => ({ getJobAds: (...a: unknown[]) => getJobAds(...a) }));
vi.mock("@/lib/api/job-ad-status", () => ({
  getJobAdStatusBatch: (...a: unknown[]) => getJobAdStatusBatch(...a),
}));
vi.mock("@/lib/api/job-ad-match", () => ({
  getJobAdMatchTags: (...a: unknown[]) => getJobAdMatchTags(...a),
}));
vi.mock("@/lib/api/employer-application-counts", () => ({
  getEmployerApplicationCounts: (...a: unknown[]) => getEmployerApplicationCounts(...a),
}));
vi.mock("@/lib/api/company-follows", () => ({
  getFollowedJobAdIds: (...a: unknown[]) => getFollowedJobAdIds(...a),
}));
vi.mock("@/lib/api/me-jobs", () => ({
  getJobsWatermark: () => getJobsWatermark(),
  markJobsSeen: (...a: unknown[]) => markJobsSeen(...a),
}));

// #2271 — where the results lead when the page asked for is past the last. The going is `go-to-page.test.tsx`'s.
const wentTo: string[] = [];
vi.mock("@/components/job-ads/go-to-page", () => ({
  GoToPage: ({ href }: { href: string }) => {
    wentTo.push(href);
    return null;
  },
}));
// #2366 — the sole employer's name, handed to the chip panel outside this boundary.
const publishedNames: Array<{ orgNr: string; name: string }> = [];
vi.mock("@/components/job-ads/sole-employer-name-publisher", () => ({
  SoleEmployerNamePublisher: (props: { orgNr: string; name: string }) => {
    publishedNames.push(props);
    return null;
  },
}));
// #2366 — the job-card link's query, which closing an ad restores the list from.
const listProps: { listQuery?: string } = {};
vi.mock("@/components/job-ads/job-ad-list", () => ({
  JobAdList: (props: { listQuery: string }) => {
    listProps.listQuery = props.listQuery;
    return null;
  },
}));
let pageHref: (page: number) => string = () => "";
vi.mock("@/components/job-ads/job-ad-pagination", () => ({
  JobAdPagination: ({ buildHref }: { buildHref: (page: number) => string }) => {
    pageHref = buildHref;
    return null;
  },
}));

const { JobbResults } = await import("./jobb-results");

const sampleAd = (id: string): JobAdDto => ({
  id,
  title: `Annons ${id}`,
  companyName: "Acme AB",
  url: `https://example.com/jobb/${id}`,
  source: "Platsbanken",
  status: "Active",
  publishedAt: "2026-04-01T08:00:00Z",
  expiresAt: null,
  createdAt: "2026-04-01T08:01:00Z",
});

const announced = () =>
  document.querySelector('p[role="status"][aria-live="polite"]');

const STATE: JobbUrlState = {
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
  matchningOff: false,
  includeRelated: false,
  hideApplied: false,
  onlyMatched: false,
  employer: [],
  sortBy: "PublishedAtDesc",
};

const renderHosted = async (
  over: Partial<JobbUrlState> = {},
  { matchActive = false, rawParams = {} }: { matchActive?: boolean; rawParams?: JobbRawSearchParams } = {},
) =>
  render(
    <Announcer>
      {await JobbResults({
        page: Number(rawParams.page ?? "1"),
        pageSize: Number(rawParams.pageSize ?? "20"),
        urlState: { ...STATE, ...over },
        matchActive,
        rawParams,
      })}
    </Announcer>,
  );

describe("JobbResults — the load's completion reaches the surface region", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    getJobsWatermark.mockResolvedValue({ kind: "error" });
    // Each stub returns the shape its REAL adapter emits on the degraded path — `EMPTY_BATCH` in
    // `job-ad-status.ts` / `employer-application-counts.ts`, `{ entries: {} }` in `job-ad-match.ts`,
    // `[]` in `company-follows.ts`. A convenience shape production never produces would make every
    // assertion below rest on a premise the app cannot reach (§5 `Tests:`), and `{}` for the
    // count batch did exactly that — it threw in `Object.entries` on the real read.
    getJobAdStatusBatch.mockResolvedValue({ savedIds: [], appliedIds: [] });
    getJobAdMatchTags.mockResolvedValue({ entries: {} });
    getEmployerApplicationCounts.mockResolvedValue({ countsByJobAdId: {} });
    getFollowedJobAdIds.mockResolvedValue([]);
    getSessionId.mockResolvedValue(null);
  });

  it("#2199: the occupation-names reach the list query", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });

    await renderHosted({ occupationName: ["z5AM_ayf_WcL"] });

    expect(getJobAds).toHaveBeenCalledWith(
      expect.objectContaining({ occupationName: ["z5AM_ayf_WcL"] }),
    );
  });

  it("#2261: the junior filter reaches the list query", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });

    await renderHosted({ junior: true });

    expect(getJobAds).toHaveBeenCalledWith(
      expect.objectContaining({ junior: true }),
    );
  });

  // The filter counts take their view from the same function, so what is pinned here is what they count (#2565).
  it.each([
    [true, { matchGrades: ["Good"], includeRelated: true, onlyMatched: true, hideApplied: true }],
    [false, { matchGrades: [], includeRelated: false, onlyMatched: false, hideApplied: true }],
  ])("#2565: with matching active %s the list query carries the view choices that apply", async (matchActive, sent) => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });

    await renderHosted(
      { matchGrades: ["Good"], includeRelated: true, onlyMatched: true, hideApplied: true },
      { matchActive },
    );

    expect(getJobAds).toHaveBeenLastCalledWith(expect.objectContaining(sent));
  });

  it("#2366: set-aside chips ride the job-card link, and never reach the list query", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });
    const parked = {
      region: [],
      municipality: ["m2"],
      occupationGroup: [],
      occupationName: [],
      employmentType: [],
      remote: false,
    };

    await renderHosted({ municipality: ["m1"], parked });

    expect(listProps.listQuery).toBe("municipality=m1&parkedMunicipality=m2");
    expect(getJobAds).toHaveBeenCalledWith(
      expect.objectContaining({ municipality: ["m1"] }),
    );
    expect(getJobAds.mock.calls.at(-1)?.[0]).not.toHaveProperty("parked");
  });

  it("#2366: one filtered employer's name is handed to the chip panel, with its org.nr", async () => {
    publishedNames.length = 0;
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });

    await renderHosted({ employer: ["5560000001"] });

    expect(publishedNames).toEqual([{ orgNr: "5560000001", name: "Acme AB" }]);
  });

  it("#2366: no name is handed over for several employers, or for an empty page", async () => {
    publishedNames.length = 0;
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });
    await renderHosted({ employer: ["5560000001", "5560000002"] });
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [], page: 1, pageSize: 20, totalCount: 0 },
    });
    await renderHosted({ employer: ["5560000001"] });

    expect(publishedNames).toEqual([]);
  });

  it("#2366: grades are read when the page says matching is active, and not otherwise", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1 },
    });
    await renderHosted({}, { matchActive: false });
    expect(getJobAdMatchTags).not.toHaveBeenCalled();
    await renderHosted({}, { matchActive: true });
    expect(getJobAdMatchTags).toHaveBeenCalledTimes(1);
  });

  it("a SEARCH announces the count — W3C's '18 results returned'", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1234 },
    });
    await renderHosted();

    // The grouped form, not "1234": the announced number is formatted by the same helper the
    // toolbar renders with, so the two can never diverge.
    expect(announced()).toHaveTextContent("1 234 träffar");
  });

  it("ZERO matches announce the empty statement — W3C's 'No results returned'", async () => {
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [], page: 1, pageSize: 20, totalCount: 0 },
    });
    await renderHosted();

    // Title AND body — `design-reviewer` Major 1: the title states the dead end, only the body
    // gives the way out, and the two error branches in this same switch already announce both.
    expect(announced()).toHaveTextContent("Inga jobb hittades");
    expect(announced()).toHaveTextContent(
      "Justera filtren eller töm sökrutan",
    );
    // Not a stray zero: the empty arm never announces "0 träffar".
    expect(announced()).not.toHaveTextContent(/\d/);
  });

  it("a RATE LIMIT announces cause AND remedy, not cause alone", async () => {
    getJobAds.mockResolvedValue({ kind: "rateLimited", retryAfterSeconds: 42 });
    await renderHosted();

    // The title alone says a load failed; only the body says what to do about it, and on a rate
    // limit the natural guess — retry now — extends the block. Both halves or neither.
    expect(announced()).toHaveTextContent("För många förfrågningar");
    expect(announced()).toHaveTextContent("42 sekunder");
    // `design-reviewer` Major 3 — the card carries NO `role="alert"`. It used to, and the two
    // channels then said the same sentence twice, one of them interrupting: an alert node inserted
    // into a live DOM with its text already in place is the case AT does announce. `Announce` is
    // the single path. Parity with `foretag-sok-results.test.tsx`, and measured there: without
    // this assertion, restoring the role kills no test.
    expect(document.querySelector('[role="alert"]')).toBeNull();
  });

  // #2373 — the filter popovers' "Visa N annonser" reads this number. A search that ended without a list
  // used to leave the last search's number on the button.
  it.each([
    ["a rate limit", { kind: "rateLimited", retryAfterSeconds: 42 }],
    ["a technical error", { kind: "error" }],
  ])("%s takes back the total the last list published", async (_case, answer) => {
    const Total = () => <output>{String(useTotalCount())}</output>;
    resetTotalCountForTest();
    const total = render(<Total />);
    getJobAds.mockResolvedValue({
      kind: "ok",
      data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1234 },
    });
    const list = await renderHosted();
    expect(total.container).toHaveTextContent("1234");
    list.unmount();

    getJobAds.mockResolvedValue(answer);
    await renderHosted();
    expect(total.container).toHaveTextContent("null");
  });

  it("a TECHNICAL ERROR announces too, where it previously reached a screen reader through nothing", async () => {
    // This card carries no role at all.
    getJobAds.mockResolvedValue({ kind: "error" });
    await renderHosted();

    expect(announced()).toHaveTextContent("Kunde inte ladda jobbannonser");
    expect(announced()).toHaveTextContent("Försök ladda om sidan");
  });
});

/** #2271 — `.jp-results` lays the count, the sort select and the list out by these classes. */
describe("JobbResults — the count beside the sort select", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    getJobsWatermark.mockResolvedValue({ kind: "error" });
    getJobAdStatusBatch.mockResolvedValue({ savedIds: [], appliedIds: [] });
    getEmployerApplicationCounts.mockResolvedValue({ countsByJobAdId: {} });
    getFollowedJobAdIds.mockResolvedValue([]);
  });
  const answered = async (answer: unknown) => {
    getJobAds.mockResolvedValue(answer);
    return (await renderHosted()).container;
  };

  it("shows the grouped number of hits, and is no live region of its own", async () => {
    const shown = await answered({ kind: "ok", data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1234 } });
    const count = shown.querySelector(".jp-results-count");
    expect(count).toHaveTextContent(/^1\s234 träffar$/);
    // #1505 — an element mounted with its text is no reliable live region, and it would double the announcement.
    expect(count?.closest("[role], [aria-live]")).toBeNull();
    expect(count?.querySelector("[role], [aria-live]")).toBeNull();
    expect(shown.querySelector(".jp-results__list")).not.toBeNull();
  });

  it("says so when there is no hit", async () => {
    const shown = await answered({ kind: "ok", data: { items: [], page: 1, pageSize: 20, totalCount: 0 } });
    expect(shown.querySelector(".jp-results-count")).toHaveTextContent(/^Inga träffar$/);
  });

  it.each([
    ["a rate limit", { kind: "rateLimited", retryAfterSeconds: 42 }],
    ["a technical error", { kind: "error" }],
  ])("marks %s, which takes the sort select away, and has no count", async (_case, answer) => {
    const shown = await answered(answer);
    expect(shown.querySelector("[data-results-failed]")).not.toBeNull();
    expect(shown.querySelector(".jp-results-count")).toBeNull();
  });
});

/** #2271 — ads end every day, so an address can name a page that is gone; "Inga jobb hittades" stood there. */
describe("JobbResults — a page past the last", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    wentTo.length = 0;
    getJobsWatermark.mockResolvedValue({ kind: "ok", data: { lastSeenJobsAt: "2026-04-01T08:00:00Z" } });
    getJobAdStatusBatch.mockResolvedValue({ savedIds: [], appliedIds: [] });
    getEmployerApplicationCounts.mockResolvedValue({ countsByJobAdId: {} });
    getFollowedJobAdIds.mockResolvedValue([]);
    getSessionId.mockResolvedValue("s1");
  });
  const answer = (page: number, totalCount: number, pageSize = 20) =>
    getJobAds.mockResolvedValue({ kind: "ok", data: { items: [], page, pageSize, totalCount } });

  it("leads to the last page with every parameter kept, and claims neither a count nor an empty list", async () => {
    answer(9, 41);
    const { container } = await renderHosted(
      { q: "data", region: ["r1"], sortBy: "ExpiresAtAsc" },
      { rawParams: { page: "9", q: "data", region: "r1", sortBy: "ExpiresAtAsc", parkedMunicipality: "m1", doljAnsokta: "on" } },
    );
    expect(wentTo).toHaveLength(1);
    const target = new URL(wentTo[0]!, "http://localhost");
    expect(target.pathname).toBe("/jobb");
    expect(Object.fromEntries(target.searchParams)).toEqual({
      page: "3",
      q: "data",
      region: "r1",
      sortBy: "ExpiresAtAsc",
      parkedMunicipality: "m1",
      doljAnsokta: "on",
    });
    expect(container.querySelector(".jp-results-count")).toHaveTextContent("Söker bland annonser…");
    expect(announced()).toHaveTextContent("Söker bland annonser…");
    expect(container.querySelector(".jp-job-skeleton")).not.toBeNull();
    // Nothing on a page that is gone was seen.
    expect(getSessionId).not.toHaveBeenCalled();
    expect(getJobAdStatusBatch).not.toHaveBeenCalled();
  });

  it("keeps the number of ads per page the address asks for, as the page links do", async () => {
    const rawParams = { page: "99", pageSize: "50" };
    answer(99, 1000, 50);
    await renderHosted({}, { rawParams });
    expect(wentTo).toEqual(["/jobb?page=20&pageSize=50"]);

    answer(2, 1000, 50);
    await renderHosted({}, { rawParams: { ...rawParams, page: "2" } });
    expect(pageHref(3)).toBe("/jobb?page=3&pageSize=50");
  });

  it("leads to the first page when that is all there is", async () => {
    answer(2, 7);
    await renderHosted({}, { rawParams: { page: "2" } });
    expect(wentTo).toEqual(["/jobb"]);
  });

  it.each([
    ["an empty list", 5, 0],
    ["the last page itself", 3, 41],
    // The rows and the total are two reads: every ad of the page can end in between.
    ["the first page with a total but no rows", 1, 7],
  ])("stays on %s, so nothing loops", async (_case, page, total) => {
    answer(page, total);
    await renderHosted({}, { rawParams: { page: String(page) } });
    expect(wentTo).toEqual([]);
  });
});

/**
 * #2199 PR 2b — the save verdict. Every branch that ends a load reports one for the search it fetched,
 * tagged with that search, so the hero's "Spara sökningen" answers the search on screen and nothing
 * else. Rendered inside `SearchStorability`, which is how `page.tsx` composes them.
 */
describe("JobbResults — the save verdict reaches the hero's context", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    getJobsWatermark.mockResolvedValue({ kind: "error" });
    getJobAdStatusBatch.mockResolvedValue({ savedIds: [], appliedIds: [] });
    getJobAdMatchTags.mockResolvedValue({ entries: {} });
    getEmployerApplicationCounts.mockResolvedValue({ countsByJobAdId: {} });
    getFollowedJobAdIds.mockResolvedValue([]);
    getSessionId.mockResolvedValue(null);
  });

  const stateFor = (q: string): JobbUrlState => ({
    q,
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
    sortBy: "PublishedAtDesc",
  });

  function Probe({ search }: { search: JobbUrlState }) {
    return <span data-testid="storable">{String(useIsSearchStorable(search))}</span>;
  }

  // `staleYes` seeds a yes for the shown search first, as the previous load of the same search would
  // have; a branch that reports nothing would then leave it standing.
  const renderWithProbe = async (fetched: string, shown: string, staleYes = false) =>
    render(
      <SearchStorability>
        {staleYes && <ReportSearchStorability search={stateFor(shown)} storable />}
        <Announcer>
          {await JobbResults({
            page: 1,
            pageSize: 20,
            urlState: { ...STATE, q: fetched },
            matchActive: false,
            rawParams: {},
          })}
        </Announcer>
        <Probe search={stateFor(shown)} />
      </SearchStorability>,
    );

  const page = (isStorableAsRecentSearch: boolean) => ({
    kind: "ok",
    data: { items: [sampleAd("a1")], page: 1, pageSize: 20, totalCount: 1, isStorableAsRecentSearch },
  });
  const storable = () => document.querySelector('[data-testid="storable"]');

  it("passes the backend's yes for the search it fetched", async () => {
    getJobAds.mockResolvedValue(page(true));
    await renderWithProbe("backend", "backend");
    expect(storable()).toHaveTextContent("true");
  });

  it("passes the backend's no", async () => {
    getJobAds.mockResolvedValue(page(false));
    await renderWithProbe("backend", "backend");
    expect(storable()).toHaveTextContent("false");
  });

  it("never answers for a search other than the one it fetched", async () => {
    getJobAds.mockResolvedValue(page(true));
    await renderWithProbe("backend", "imam");
    expect(storable()).toHaveTextContent("false");
  });

  it.each([
    ["a rate limit", { kind: "rateLimited", retryAfterSeconds: 42 }],
    ["a technical error", { kind: "error" }],
  ])("reports no after %s, since nothing would be stored", async (_, result) => {
    getJobAds.mockResolvedValue(result);
    await renderWithProbe("backend", "backend", true);
    expect(storable()).toHaveTextContent("false");
  });

  // #2285 — the list query stores nothing: it carries no commit flag, whatever the URL carried.
  it("never asks the list query to store the search", async () => {
    getJobAds.mockResolvedValue(page(true));
    await renderWithProbe("backend", "backend");
    expect(getJobAds).toHaveBeenCalled();
    for (const [query] of getJobAds.mock.calls) expect(query).not.toHaveProperty("commit");
  });
});
