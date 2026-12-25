import { useTranslations } from "next-intl";
import { Announce } from "@/components/common/announcer";
import { SearchingStatus } from "./jobb-results-count";

/**
 * The loading state of /jobb's results: "Söker bland annonser…" in the count's place and rows with the measures of the
 * ad cards, as the two children of `.jp-results` that `JobbResults` puts there. The sort field beside the count is not
 * part of it: on the page it stands outside the Suspense boundary, and `loading.tsx` draws its own.
 *
 * Full rows rather than a spinner, in flat grey without motion. The rows are `aria-hidden`; `aria-busy` describes this
 * subtree's own state and is not an announcement. #1505 — this element is no live region: it is mounted with its text
 * in place, which ARIA22 rules out, so `Announce` hands the sentence to the region in `Announcer`.
 */

// Antal skeleton-rader. Fyller resultat-ytan utan att bli en lång
// platshållar-vägg. Inte prop-styrt: ingen anropare behöver variera
// antalet, och resultat-ytan har en stabil default-pageSize (YAGNI).
const SKELETON_ROWS = 6;

export function JobAdListSkeleton() {
  // Synchronous next-intl translator — keeps JobAdListSkeleton a non-async RSC.
  const t = useTranslations("jobads.ui");
  return (
    <>
      <Announce message={t("skeleton.searching")} />
      <SearchingStatus />
      <div className="jp-results__list" aria-busy="true">
        <ul className="jp-jobs" aria-hidden="true">
          {Array.from({ length: SKELETON_ROWS }, (_, i) => (
            <li key={i}>
              <div className="jp-job-skeleton">
                <div className="jp-skeleton jp-skeleton--title" />
                <div className="jp-skeleton jp-skeleton--company" />
                <div className="jp-job-skeleton__meta">
                  <div className="jp-skeleton jp-skeleton--meta" />
                  <div className="jp-skeleton jp-skeleton--meta" />
                </div>
              </div>
            </li>
          ))}
        </ul>
      </div>
    </>
  );
}
