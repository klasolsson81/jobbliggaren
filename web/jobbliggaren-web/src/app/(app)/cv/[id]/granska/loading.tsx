import { useTranslations } from "next-intl";
import { PageHeroSkeleton } from "@/components/skeletons/page-hero-skeleton";

/**
 * Route-level loading state for /cv/[id]/granska (#1385) — the canonical CV review.
 * Before this file the route inherited the CV hub's fallback, so a soft navigation
 * from a CV card painted the hub's three-card grid and a two-button aside, then
 * landed a review panel with neither. This is the
 * highest-traffic wrong-shape path in the issue: the review is reached from the hub's
 * own card (`components/resumes/resume-card.tsx`) and is NOT intercepted to a modal.
 *
 * The hero renders the REAL title and lede — static translations, wrapped by the
 * browser exactly as the loaded page wraps them, which is what a fixed line count
 * cannot do across viewports. `aside={null}` because this page renders no aside element
 * (see the component for why an empty one is not the same thing).
 *
 * The panel below stays flat grey: the findings are data. It re-uses the ledger's own layout
 * classes (#2083) — identity row, strip, table frame — so the gaps and the strip's
 * columns come from the same rules the loaded page uses rather than from numbers here.
 *
 * sr-only `role="status"` announces; visuals decorative. Sync RSC.
 */
const DIMENSIONS = [0, 1, 2, 3];
const ROWS = [0, 1, 2];

export default function Loading() {
  const t = useTranslations("pages");
  return (
    <>
      <span role="status" aria-live="polite" aria-busy="true" className="sr-only">
        {t("navLoading.cvGranska")}
      </span>

      <PageHeroSkeleton
        kicker={t("cv.granska.beta")}
        title={t("cv.granska.title")}
        lede={t("cv.granska.lede")}
        aside={null}
      />

      <div className="jp-container jp-page flex flex-col gap-3" aria-hidden="true">
        <span className="jp-backlink self-start">
          <span className="jp-skeleton block h-4 w-40" />
        </span>

        <div className="jp-cvledger">
          <div className="jp-cvledger__head">
            <span className="jp-skeleton block h-7 w-80 max-w-full" />
            <span className="jp-skeleton block h-10 w-56 max-w-full [@media(max-width:768px)]:h-[46px]" />
            <span className="jp-cvledger__language">
              <span className="jp-skeleton block h-10 w-72 max-w-full [@media(max-width:768px)]:h-[46px]" />
            </span>
          </div>
          <div className="jp-cvstrip">
            {DIMENSIONS.map((dimension) => (
              <div key={dimension} className="jp-cvstrip__cell">
                <span className="jp-skeleton block h-5 w-28" />
                <span className="jp-skeleton block h-6 w-36 max-w-full" />
                <span className="jp-skeleton block h-4 w-40 max-w-full" />
              </div>
            ))}
          </div>
          <span className="jp-skeleton block h-9 w-96 max-w-full" />
          <div className="jp-cvledger__frame">
            <span className="jp-skeleton block h-10 w-full" />
            {ROWS.map((row) => (
              <div key={row} className="flex flex-col gap-2 p-5">
                <span className="jp-skeleton block h-5 w-64 max-w-full" />
                <span className="jp-skeleton block h-4 w-full" />
              </div>
            ))}
          </div>
        </div>
      </div>
    </>
  );
}
