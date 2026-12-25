import { after } from "next/server";
import { redirect } from "next/navigation";
import { getTranslations, getFormatter } from "next-intl/server";
import { formatNumber } from "@/lib/i18n/format";
import { Announce } from "@/components/common/announcer";
import { ReportSearchStorability } from "@/components/job-ads/search-storability";
import { getSessionId } from "@/lib/auth/session";
import { getJobAds } from "@/lib/api/job-ads";
import { getJobAdStatusBatch } from "@/lib/api/job-ad-status";
import { getJobAdMatchTags } from "@/lib/api/job-ad-match";
import { getEmployerApplicationCounts } from "@/lib/api/employer-application-counts";
import { getFollowedJobAdIds } from "@/lib/api/company-follows";
import { getJobsWatermark, markJobsSeen } from "@/lib/api/me-jobs";
import type { JobAdSortBy } from "@/lib/dto/job-ads";
import type { MatchGrade, JobAdMatchBatch } from "@/lib/dto/job-ad-match";
import { assertNever } from "@/lib/dto/_helpers";
import {
  buildJobbHref,
  buildPageHref,
  DEFAULT_PAGE_SIZE,
  type JobbRawSearchParams,
  type JobbUrlState,
} from "@/lib/job-ads/search-params";
import { lastPage } from "@/lib/job-ads/last-page";
import { maxCreatedAt } from "@/lib/job-ads/seen-window";
import { JobAdList } from "@/components/job-ads/job-ad-list";
import { JobAdListSkeleton } from "@/components/job-ads/job-ad-list-skeleton";
import { GoToPage } from "@/components/job-ads/go-to-page";
import { HitCount } from "@/components/job-ads/jobb-results-count";
import { JobAdPagination } from "@/components/job-ads/job-ad-pagination";
import { SoleEmployerNamePublisher } from "@/components/job-ads/sole-employer-name-publisher";
import { TotalCountPublisher } from "@/components/job-ads/total-count-publisher";

/**
 * The results part of /jobb, and the only part of the page that depends on
 * `getJobAds()`. It is its own async Server Component so that `jobb/page.tsx` can
 * render the hero at once and wrap only this component in
 * `<Suspense fallback={<JobAdListSkeleton />}>`: during a search only the results
 * are replaced by the skeleton, and the search field the user just used stays.
 *
 * It is two children of the flex container `JobbResultsToolbar` draws: the hit count, which CSS puts beside the
 * sort select, and the list under both (`.jp-results`, #2271). One boundary, since React holds a second one's reveal
 * back for 300 ms; and around neither the sort select nor the active-filter chips (`jobb-chip-panel.tsx`, #2366),
 * which stay with the user's focus.
 */

/**
 * The page to go to when the one asked for is past the last, else null. Always a lower page than the one asked for, so
 * a total that shrinks between two reads leads further back and never round in a circle; an empty list stays put.
 */
function pageInstead(page: number, { totalCount, pageSize }: { totalCount: number; pageSize: number }): number | null {
  const last = lastPage(totalCount, pageSize);
  return totalCount > 0 && page > last ? last : null;
}

interface JobbResultsProps {
  page: number;
  pageSize: number;
  /**
   * The search's URL state, parsed and normalised by page.tsx and built there once, so the list
   * query, the job-card link, the save verdict and the chip panel read the same value (#2366).
   * `parked` is never a filter: it rides the job-card link so closing an ad keeps the chips.
   */
  urlState: JobbUrlState;
  /**
   * Whether matching is active, derived once by the page: `hasStatedDesiredOccupation &&
   * !matchningOff`. Everything below that depends on matching reads it.
   */
  matchActive: boolean;
  /**
   * The raw search params. Their shape lives with `buildPageHref` in
   * `lib/job-ads/search-params.ts`.
   */
  rawParams: JobbRawSearchParams;
}

export async function JobbResults({
  page,
  pageSize,
  urlState,
  matchActive,
  rawParams,
}: JobbResultsProps) {
  const {
    q,
    occupationGroup,
    occupationName,
    region,
    municipality,
    remote,
    junior,
    employmentType,
    worktimeExtent,
    matchGrades,
    sortBy,
  } = urlState;
  // `?relaterade=on`: also include ads graded as a related occupation, while matching is active.
  const includeRelated = urlState.includeRelated ?? false;
  // `?doljAnsokta=on`: hide ads the user has applied to, independent of matching.
  const hideApplied = urlState.hideApplied ?? false;
  // `?baraMatchade=on`: only ads with a positive grade, while matching is active.
  const onlyMatched = urlState.onlyMatched ?? false;
  // Organisation numbers validated in page.tsx; an exact filter, independent of matching.
  const employer = urlState.employer ?? [];
  const t = await getTranslations("jobads.ui");
  // The announced count is formatted by the same helper the toolbar renders with,
  // so the number a screen reader hears and the number on screen cannot diverge.
  const format = await getFormatter();
  // Both toggles are matching concepts. Their controls render only while matching
  // is on, so these guards stop a stale or edited URL from widening or narrowing
  // the list when it is off.
  const effectiveIncludeRelated = matchActive && includeRelated;
  const effectiveOnlyMatched = matchActive && onlyMatched;

  // With matching inactive, a match sort falls back to newest first. The toolbar
  // applies the same rule to its select from the same matchActive, so the order
  // shown and the order used agree; the URL may keep the inert MatchDesc until
  // the user next picks a sort.
  const effectiveSortBy: JobAdSortBy =
    !matchActive && sortBy === "MatchDesc" ? "PublishedAtDesc" : sortBy;

  // Every row links into the job modal with the current list's query string (see
  // `JobAdCard.listQuery`). With a bare `/jobb/[id]` link the list beneath the
  // modal re-rendered with empty search params, and `router.back()` restores only
  // the `@modal` slot, so closing the modal left the list unfiltered. The link
  // carries the raw URL state, not the effective values above, so the URL after
  // closing equals the URL before opening; `page` is added so deep pages survive.
  // #2199 PR 2b: the same raw state tags the save verdict below, since it is the
  // state the hero holds for this URL.
  const listHref = buildJobbHref(urlState);
  const listBaseQuery = listHref.includes("?")
    ? listHref.slice(listHref.indexOf("?") + 1)
    : "";
  const pageParam =
    rawParams.page && rawParams.page !== "1" ? `page=${rawParams.page}` : "";
  const listQuery = [listBaseQuery, pageParam].filter(Boolean).join("&");

  // The user's "seen up to" watermark is read alongside the list. "New" is judged
  // against the watermark as read, and the watermark moves forward afterwards (as
  // on /matchningar). A read error or a guest gives null, so nothing is new.
  const [result, watermarkResult] = await Promise.all([
    getJobAds({
      page,
      pageSize,
      sortBy: effectiveSortBy,
      occupationGroup,
      occupationName,
      region,
      municipality,
      remote,
      junior,
      employmentType,
      worktimeExtent,
      matchGrades,
      includeRelated: effectiveIncludeRelated,
      hideApplied,
      onlyMatched: effectiveOnlyMatched,
      employer,
      q,
    }),
    getJobsWatermark(),
  ]);

  const watermark =
    watermarkResult.kind === "ok" ? watermarkResult.data.lastSeenJobsAt : null;

  switch (result.kind) {
    case "ok": {
      // Ads end every day, so a saved or shared address can name a page that is gone. Before anything below: nothing
      // on such a page was seen.
      const instead = pageInstead(page, result.data);
      if (instead !== null) {
        return (
          <>
            <JobAdListSkeleton />
            <GoToPage href={buildPageHref(rawParams, instead, DEFAULT_PAGE_SIZE)} />
          </>
        );
      }

      // An ad is new when it was ingested (`createdAt`) after the watermark as read.
      const watermarkMs = watermark != null ? Date.parse(watermark) : Number.NaN;
      const newIdSet = new Set<string>(
        Number.isNaN(watermarkMs)
          ? []
          : result.data.items
              .filter((it) => Date.parse(it.createdAt) > watermarkMs)
              .map((it) => it.id)
      );

      // Per-card overlays for this page (at most 100 ids, the batch validator's cap;
      // page.tsx caps pageSize to match). Grades are fetched only while matching is
      // active; saved/applied status, earlier applications per employer and followed
      // employers do not depend on matching and are always fetched. Each batch
      // degrades to empty for a guest or on error, so the cards simply show no tags.
      const itemIds = result.data.items.map((it) => it.id);
      const [status, matchTags, employerApplicationCounts, followedIds] = await Promise.all([
        getJobAdStatusBatch(itemIds),
        // Only ads with a positive grade are present (ADR 0076).
        matchActive
          ? getJobAdMatchTags(itemIds, effectiveIncludeRelated)
          : Promise.resolve<JobAdMatchBatch>({ entries: {} }),
        getEmployerApplicationCounts(itemIds),
        getFollowedJobAdIds(itemIds),
      ]);
      const savedIdSet = new Set(status.savedIds);
      const appliedIdSet = new Set(status.appliedIds);
      const followedIdSet = new Set(followedIds);
      // Only positive counts are present, so a missing key means no badge.
      const employerApplicationCountById = new Map<string, number>(
        Object.entries(employerApplicationCounts.countsByJobAdId)
      );
      const matchGradeById = new Map<string, MatchGrade>(
        Object.entries(matchTags.entries).map(
          ([id, entry]) => [id, entry.grade] as const
        )
      );

      // Move the watermark forward only now that "new" has been judged against the
      // old one, so the next visit shows only what arrived since this one. It moves
      // to the newest `createdAt` on this page, not to the current time, so an ad
      // ingested in between stays new; the maximum is taken over the whole page
      // because /jobb can be sorted by relevance or match. The original ISO string
      // keeps full precision, and an empty page sends undefined, which the backend
      // reads as now. It moves only after a successful read, so a transient error
      // cannot clear "new". The write runs after the response via `after()`; the
      // session is read during render, because an `after()` callback in a Server
      // Component cannot read cookies. A failed write leaves the watermark as it was.
      if (watermarkResult.kind === "ok") {
        const seenThrough = maxCreatedAt(result.data.items);
        const sessionId = await getSessionId();
        if (sessionId) {
          after(() => markJobsSeen(seenThrough, sessionId));
        }
      }

      // `?employer=` is an exact filter on organisation number, so when exactly one
      // employer is filtered, every row belongs to it and its `companyName` is the
      // employer's name. The chip panel shows that name without a lookup service and
      // without putting the name in the URL (#2366: through the sole-employer store,
      // since the panel renders outside this boundary). On an empty page the chip
      // falls back to the organisation number.
      const soleEmployerName =
        employer.length === 1
          ? [...new Set(result.data.items.map((it) => it.companyName))]
              .sort((a, b) => a.localeCompare(b, "sv"))[0]
          : undefined;

      return (
        <>
          {/* #1505 — the sentence that ends the load, announced through the page's persistent
              region. Both arms are already on screen — the count in the toolbar, the empty pair in
              `JobAdList`'s `.jp-empty` — so nothing is invented here and Understanding 4.1.3's
              caveat about not forcing new status messages is respected by construction.
              The empty arm carries title AND body for the same reason the two error branches do:
              the title states the dead end and only the body gives the way out. */}
          <Announce
            message={
              result.data.totalCount === 0
                ? `${t("list.emptyTitle")} ${t("list.emptyBody")}`
                : `${formatNumber(format, result.data.totalCount)} ${t("toolbar.hits", { count: result.data.totalCount })}`
            }
          />
          {/* #2199 PR 2b — whether this search may be stored, for the hero's
              "Spara sökningen". The backend's capture gate decides; the frontend never does. */}
          <ReportSearchStorability
            search={urlState}
            storable={result.data.isStorableAsRecentSearch}
          />
          {soleEmployerName !== undefined && employer[0] !== undefined && (
            <SoleEmployerNamePublisher orgNr={employer[0]} name={soleEmployerName} />
          )}
          <TotalCountPublisher totalCount={result.data.totalCount} />
          <div className="jp-results-count">
            <HitCount totalCount={result.data.totalCount} />
          </div>
          <div className="jp-results__list flex flex-col gap-2.5">
            <JobAdList
              jobAds={result.data.items}
              newIdSet={newIdSet}
              savedIdSet={savedIdSet}
              appliedIdSet={appliedIdSet}
              followedIdSet={followedIdSet}
              matchGradeById={matchGradeById}
              employerApplicationCountById={employerApplicationCountById}
              listQuery={listQuery}
            />
            <JobAdPagination
              page={result.data.page}
              pageSize={result.data.pageSize}
              totalCount={result.data.totalCount}
              buildHref={(targetPage) =>
                buildPageHref(rawParams, targetPage, DEFAULT_PAGE_SIZE)
              }
            />
          </div>
        </>
      );
    }
    case "unauthorized":
      redirect("/logga-in");
    case "rateLimited":
      return (
        // #2271 — `data-results-failed` hides the sort select: a list that could not be read has no order to choose.
        <div
          data-results-failed=""
          className="rounded-md border border-warning-700/30 bg-warning-50 px-6 py-4"
        >
          {/* #1505 — a start that is never closed leaves a screen reader waiting on a load that
              has in fact finished, which is worse than the silence it replaced. Title AND body,
              because the title alone says an error occurred and only the body says what to do
              about it. */}
          <Announce
            message={`${t("results.rateLimitedTitle")} ${t("results.rateLimitedBody", { seconds: result.retryAfterSeconds })}`}
          />
          {/* #2199 PR 2b — no verdict came back, and a save here would re-run a list that
              does not answer, so nothing would be stored. */}
          <ReportSearchStorability search={urlState} storable={false} />
          <TotalCountPublisher totalCount={null} />
          <p className="text-body font-medium text-warning-700">
            {t("results.rateLimitedTitle")}
          </p>
          <p className="mt-1 text-body-sm text-warning-700">
            {t("results.rateLimitedBody", {
              seconds: result.retryAfterSeconds,
            })}
          </p>
        </div>
      );
    // The list endpoint cannot return 404 (responseToResult is not asked to map it)
    // and has no 403 today, so all three share the technical-error copy.
    case "notFound":
    case "forbidden":
    case "error":
      return (
        <div
          data-results-failed=""
          className="rounded-md border border-danger-600/30 bg-danger-50 px-6 py-4 text-danger-700"
        >
          {/* #1505 — same reason as the rate-limit branch: every branch that ends a load closes
              its own announcement. This card carries no role at all, so before this it reached a
              screen reader through nothing. */}
          <Announce
            message={`${t("results.errorTitle")} ${t("results.errorBody")}`}
          />
          <ReportSearchStorability search={urlState} storable={false} />
          <TotalCountPublisher totalCount={null} />
          <p className="text-body font-medium">{t("results.errorTitle")}</p>
          <p className="mt-1 text-body-sm">{t("results.errorBody")}</p>
        </div>
      );
    default:
      return assertNever(result);
  }
}
