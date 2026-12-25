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
import type { JobbUrlState } from "@/lib/job-ads/search-params";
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

// The toolbar is a client island needing router context, and it renders the count VISUALLY. What
// is measured here is the ANNOUNCED sentence, which `jobb-results.tsx` owns — so the island is
// stubbed rather than mounted. Its own visual rendering is covered by `jobb-results-toolbar.test.tsx`.
vi.mock("@/components/job-ads/jobb-results-toolbar", () => ({ JobbResultsToolbar: () => null }));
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
vi.mock("@/components/job-ads/job-ad-pagination", () => ({ JobAdPagination: () => null }));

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
  { matchActive = false }: { matchActive?: boolean } = {},
) =>
  render(
    <Announcer>
      {await JobbResults({
        page: 1,
        pageSize: 20,
        urlState: { ...STATE, ...over },
        hasStatedDesiredOccupation: matchActive,
        matchActive,
        rawParams: {},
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
            hasStatedDesiredOccupation: false,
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
