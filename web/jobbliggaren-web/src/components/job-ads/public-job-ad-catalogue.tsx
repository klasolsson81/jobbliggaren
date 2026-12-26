import { useFormatter, useTranslations } from "next-intl";
import { PublicCataloguePageFocus } from "@/components/job-ads/public-catalogue-page-focus";
import { JobAdPagination } from "@/components/job-ads/job-ad-pagination";
import { clearedHref, PublicJobAdFilters } from "@/components/job-ads/public-job-ad-filters";
import { PublicJobAdList } from "@/components/job-ads/public-job-ad-list";
import { PublicListAbout } from "@/components/job-ads/public-list-about";
import type { PublicJobAdCataloguePage } from "@/lib/dto/public-job-ad-catalogue";
import { formatNumber } from "@/lib/i18n/format";
import { JUNIOR_IT_PATH } from "@/lib/job-ads/junior-it-params";
import { publicCatalogueViewHref, showsFilterForm, type PublicCatalogueQuery } from "@/lib/job-ads/public-catalogue-url";
import { hasPublicFilter } from "@/lib/job-ads/public-list-query";

const COUNT_ID = "catalogue-count";

/**
 * One page of the public catalogue at `/lediga-jobb` (ADR 0176). The heading, the lede, the sentence that links to the
 * junior list and the passage after the list (#2486) carry no number and stay true at every tick, so they may be quoted
 * in a search result or an AI answer. The filters (#2394), the count line, the list and the pager sit in ONE
 * `data-nosnippet` block: a quoted count or row goes stale within minutes in a copy we cannot update, and a row can
 * carry a sole trader's name (ADR 0166 W2, W4). Nothing else may stand outside it (`public-lists-quotable.test.tsx`).
 * Three states, as on `/junior`: ads; no ad under a filter, where the form stays and a link clears it; and no ad at all,
 * which is the empty state alone, with no link, form, count line, list, pager or passage (ADR 0190 D5).
 */
export function PublicJobAdCatalogue({ page, query }: { page: PublicJobAdCataloguePage; query: PublicCatalogueQuery }) {
  const t = useTranslations("publicjob.catalogue");
  const tLanding = useTranslations("landing");
  const tFilters = useTranslations("publicjob.filters");
  const format = useFormatter();
  const { rows } = page;
  const hasList = rows.totalCount > 0;
  const filtered = hasPublicFilter(query);
  const count = formatNumber(format, rows.totalCount);
  const countWord = t("count", { count: rows.totalCount });
  const status = hasList ? `${count} ${countWord}` : t("emptyFiltered.title");

  return (
    <main id="main" tabIndex={-1} className="focus:outline-none">
      <PublicCataloguePageFocus page={rows.page} view={publicCatalogueViewHref({ ...query, page: 1, filterForm: false })} />
      <section className="jp-pagehero">
        <div className="jp-pagehero__inner">
          <div className="jp-pagehero__main">
            <h1 className="jp-pagehero__title">{tLanding("common.catalogueLink")}</h1>
            <p className="jp-pagehero__lede">{t("lede")}</p>
          </div>
        </div>
      </section>

      <div className="jp-container jp-page">
        {!hasList && !filtered ? (
          <div className="jp-empty">
            <h2 className="jp-empty__title">{t("empty.title")}</h2>
            <p className="jp-empty__body">{t("empty.body")}</p>
          </div>
        ) : (
          <>
            <p className="mb-6">
              {t.rich("juniorLink", {
                link: (chunks) => (
                  <a href={JUNIOR_IT_PATH} className="underline">
                    {chunks}
                  </a>
                ),
              })}
            </p>
            <div data-nosnippet="">
              <PublicJobAdFilters
                list="catalogue"
                options={showsFilterForm(query) ? page.options : null}
                query={query}
                open={showsFilterForm(query)}
                showClear={hasList}
                status={status}
              />
              {hasList ? (
                <>
                  <p id={COUNT_ID} className="jp-results-count">
                    <b>{count}</b> {countWord}
                  </p>
                  <PublicJobAdList rows={rows.items} labelledBy={COUNT_ID} headingLevel={2} idPrefix="catalogue" />
                  <div className="mt-6">
                    <JobAdPagination
                      page={rows.page}
                      pageSize={rows.pageSize}
                      totalCount={rows.totalCount}
                      buildHref={(target) => publicCatalogueViewHref({ ...query, page: target })}
                      showTotalCount={false}
                      prefetch={false}
                    />
                  </div>
                </>
              ) : (
                <div className="jp-empty">
                  <h2 className="jp-empty__title">{t("emptyFiltered.title")}</h2>
                  <p className="mt-4">
                    <a href={clearedHref("catalogue", query)} className="jp-btn jp-btn--secondary">
                      {tFilters("clear")}
                    </a>
                  </p>
                </div>
              )}
            </div>
            <PublicListAbout list="catalogue" />
          </>
        )}
      </div>
    </main>
  );
}
