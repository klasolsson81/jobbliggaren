import { Bookmark, ChevronDown, Clock } from "lucide-react";
import { useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { Announcer } from "@/components/common/announcer";
import { JobAdListSkeleton } from "@/components/job-ads/job-ad-list-skeleton";
import { SearchingStatus } from "@/components/job-ads/jobb-results-count";

/**
 * What /jobb shows while it is navigated to (#739). The `<Suspense>` boundaries in page.tsx only cover a search on the
 * page; the page itself waits for the hero's reads first.
 *
 * #2271 — the page must not jump when it arrives, so nothing here has a height of its own. Every part is the real
 * part's class around the real part's text: text that never depends on data is shown, and a control is a grey block
 * with its label unseen inside, which gives it the control's size at every width, text size and language. A change to
 * the hero or the toolbar in page.tsx belongs here too; `tests/job-modal/jobb-loading.spec.ts` compares the two.
 *
 * What cannot be known here is drawn as it is for most: matching on (a stated occupation), one row of quick links
 * (ADR 0188), and no filters.
 *
 * The hero is `aria-hidden`; the one sentence for assistive technology goes to the region below.
 *
 * #1505 — this file mounts its OWN `<Announcer>`. It is a separate route-segment
 * component, so it cannot share `page.tsx`'s region: a cross-route navigation is
 * not one node, and the start and end sentences land in different regions. Both
 * are empty when they mount, which is what ARIA22 asks for; neither is one region
 * spanning the whole cycle, and this comment does not claim otherwise.
 */
export default function Loading() {
  const t = useTranslations("pages");
  const tJobAds = useTranslations("jobads");
  return (
    <>
      <section className="jp-hero" aria-hidden="true">
        <div className="jp-hero__inner">
          <div className="jp-hero__plate">
            <div>
              <h1 className="jp-hero__title">{t("jobb.title")}</h1>
              <p className="jp-hero__lede">{t("jobb.lede")}</p>
              <div className="jp-hero__quicklinks-reserve" />
            </div>

            <div className="jp-hero__panel">
              <div className="jp-hero__actions">
                <Block className="jp-hero-chip">
                  <Clock size={14} />
                  <span>{tJobAds("recent.chip.label")}</span>
                  <ChevronDown size={14} />
                </Block>
                <Block className="jp-hero-chip">
                  <Bookmark size={14} />
                  <span>{tJobAds("saved.chip.label")}</span>
                  <ChevronDown size={14} />
                </Block>
              </div>

              <div className="jp-hero__searchblock">
                <span className="jp-hero__searchlabels">{tJobAds("ui.heroSearch.fieldLabel")}</span>
                <div className="jp-hero__searchrow jp-skeleton">
                  <span className="jp-hero__input" />
                </div>
                <p className="jp-hero__searchhelp">{tJobAds("ui.heroSearch.help")}</p>
              </div>

              <div className="jp-hero__pills">
                <Pill label={tJobAds("dimensions.ort")} />
                <Pill label={tJobAds("ui.heroFilters.yrke")} />
                <Pill label={tJobAds("ui.heroFilters.filter")} />
                <Pill label={tJobAds("ui.gradeFilter.toggleLabel")} active />
                <div className="jp-hero-hide-applied jp-skeleton">
                  <div className="jp-togglerow invisible">
                    <div className="jp-togglerow__text">
                      <span className="jp-togglerow__label">{tJobAds("ui.statusFilter.hideApplied")}</span>
                    </div>
                    <span className="jp-togglerow__switch" />
                  </div>
                </div>
              </div>
            </div>
          </div>
        </div>
      </section>

      <div className="jp-container jp-page">
        {/* The results' heading, as text: the page brings the real `<h2>` (#1395). */}
        <p className="jp-h2" aria-hidden="true">
          {t("jobb.resultsHeading")}
        </p>
        <Announcer>
          <div className="jp-results-toolbar">
            <SearchingStatus />
            <div className="jp-sortfield" aria-hidden="true">
              <span className="jp-sortfield__label">{tJobAds("ui.toolbar.sortLabel")}</span>
              {/* The browser gives a select the width of its longest option, so only a select has that width. */}
              <span className="jp-skeleton block">
                <select className="jp-sortfield__select invisible" disabled>
                  <option>{tJobAds("ui.toolbar.sortExpiresAsc")}</option>
                </select>
              </span>
            </div>
          </div>
          <JobAdListSkeleton />
        </Announcer>
      </div>
    </>
  );
}

/** A control as a grey block: the control's class gives the box, and its content, unseen, the width. */
function Block({ className, children }: { className: string; children: ReactNode }) {
  return (
    <span className={`${className} jp-skeleton`}>
      <span className="contents invisible">{children}</span>
    </span>
  );
}

function Pill({ label, active = false }: { label: string; active?: boolean }) {
  return (
    <Block className="jp-hero-pill">
      {active && <span className="jp-hero-pill__dot" />}
      {label}
      <ChevronDown size={14} />
    </Block>
  );
}
