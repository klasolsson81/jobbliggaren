import { useFormatter, useTranslations } from "next-intl";
import { JobAdPagination } from "@/components/job-ads/job-ad-pagination";
import { PublicCataloguePageFocus } from "@/components/job-ads/public-catalogue-page-focus";
import { clearedHref, PublicJobAdFilters } from "@/components/job-ads/public-job-ad-filters";
import { PublicJobAdList } from "@/components/job-ads/public-job-ad-list";
import { PublicListAbout } from "@/components/job-ads/public-list-about";
import type { PublicJuniorItJobAdsPage } from "@/lib/dto/public-junior-it-job-ads";
import { formatNumber } from "@/lib/i18n/format";
import { juniorItHref, type JuniorItQuery } from "@/lib/job-ads/junior-it-params";
import { hasPublicChoice, hasPublicFilter } from "@/lib/job-ads/public-list-query";

const COUNT_ID = "junior-count";

/**
 * The open junior IT list at `/junior` (ADR 0186). The heading and the lede carry no number. Three states (#2297):
 * - **ads:** the filters, the count, the list and the pager;
 * - **no ad and no filter:** the empty state alone, since there is nothing to narrow;
 * - **no ad under a filter:** the filters, open, and an empty state whose link clears them.
 *
 * The count reads the same in every view: the chosen values are in the form above it. The filters, the count line, the
 * list and the pager sit in one `data-nosnippet` block, as in the catalogue: a quoted count or row goes stale, and a
 * row can carry a sole trader's name. The heading, the lede and the passage after the list (#2486) are all that may
 * stand outside it (`public-lists-quotable.test.tsx`). The filters stand at one place in both states that carry them,
 * so a choice that empties the list keeps the form, its open state and its status region mounted. Focus moves to the
 * page on a page turn, never on a change of filter.
 *
 * Nothing here reads a session.
 */
export function PublicJuniorItList({ page, query }: { page: PublicJuniorItJobAdsPage; query: JuniorItQuery }) {
  const t = useTranslations("publicjob.junior");
  const tFilters = useTranslations("publicjob.filters");
  const format = useFormatter();
  const { rows } = page;
  const hasList = rows.totalCount > 0;
  const filtered = hasPublicFilter(query);
  const view = juniorItHref({ ...query, page: 1 });
  const countLine = `${formatNumber(format, rows.totalCount)} ${t("count", { count: rows.totalCount })}`;

  return (
    <main id="main" tabIndex={-1} className="focus:outline-none">
      <PublicCataloguePageFocus page={rows.page} view={view} />
      <section className="jp-pagehero">
        <div className="jp-pagehero__inner">
          <div className="jp-pagehero__main">
            <h1 className="jp-pagehero__title">{t("title")}</h1>
            <p className="jp-pagehero__lede">{t("lede")}</p>
          </div>
        </div>
      </section>

      <div className="jp-container jp-page">
        {!hasList && !filtered && (
          <div className="jp-empty">
            <h2 className="jp-empty__title">{t("empty.title")}</h2>
            <p className="jp-empty__body">{t("empty.body")}</p>
          </div>
        )}

        {(hasList || filtered) && (
          <div data-nosnippet="">
            <PublicJobAdFilters
              list="junior"
              options={page.options}
              query={query}
              open={hasPublicChoice(query)}
              showClear={hasList}
              status={hasList ? countLine : t("emptyFiltered.title")}
            />
            {hasList ? (
              <>
                <p id={COUNT_ID} className="jp-results-count">
                  <b>{formatNumber(format, rows.totalCount)}</b> {t("count", { count: rows.totalCount })}
                </p>
                <PublicJobAdList rows={rows.items} labelledBy={COUNT_ID} headingLevel={2} idPrefix="junior" />
                <div className="mt-6">
                  <JobAdPagination
                    page={rows.page}
                    pageSize={rows.pageSize}
                    totalCount={rows.totalCount}
                    buildHref={(target) => juniorItHref({ ...query, page: target })}
                    showTotalCount={false}
                    prefetch={false}
                  />
                </div>
              </>
            ) : (
              <div className="jp-empty">
                <h2 className="jp-empty__title">{t("emptyFiltered.title")}</h2>
                <p className="mt-4">
                  <a href={clearedHref("junior", query)} className="jp-btn jp-btn--secondary">
                    {tFilters("clear")}
                  </a>
                </p>
              </div>
            )}
          </div>
        )}
        {(hasList || filtered) && <PublicListAbout list="junior" />}
      </div>
    </main>
  );
}
