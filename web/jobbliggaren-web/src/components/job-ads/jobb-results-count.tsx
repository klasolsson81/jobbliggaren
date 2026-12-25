"use client";

// "use client": `SearchingStatus` reads the last total from a client-side store.

import { useFormatter, useTranslations } from "next-intl";
import { formatNumber } from "@/lib/i18n/format";
import { useTotalCount } from "@/lib/job-ads/total-count-store";

/**
 * The row above /jobb's list, beside the sort select: the number of hits, or the "Söker bland annonser…" that stands in for it.
 *
 * #1505 — neither is a live region. The element is mounted together with its text, which ARIA22 rules out; the
 * sentences are announced through the page's own region instead (`Announce`).
 */
export function HitCount({ totalCount }: { totalCount: number }) {
  const t = useTranslations("jobads.ui");
  const format = useFormatter();
  if (totalCount === 0) return t("toolbar.noHits");
  return (
    <>
      <b>{formatNumber(format, totalCount)}</b> {t("toolbar.hits", { count: totalCount })}
    </>
  );
}

/** The width to hold before any total is known: a search without filters has tens of thousands of hits. */
const TYPICAL_TOTAL = 40_000;

/**
 * On a narrow screen the count and the sort field share a row only when both fit, so the longer sentence would move
 * the sort field and the list down on every search. An unseen count, the last one shown, therefore sizes the element.
 */
export function SearchingStatus() {
  const t = useTranslations("jobads.ui");
  const lastTotal = useTotalCount();
  return (
    <div className="jp-results-count jp-results-count--searching">
      <span className="invisible" aria-hidden="true">
        <HitCount totalCount={lastTotal ?? TYPICAL_TOTAL} />
      </span>
      <p>{t("skeleton.searching")}</p>
    </div>
  );
}
