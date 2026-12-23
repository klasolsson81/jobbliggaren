import { useTranslations } from "next-intl";
import { PublicJobAdFilterCheck } from "@/components/job-ads/public-job-ad-filter-check";
import { PublicJobAdFilterForm } from "@/components/job-ads/public-job-ad-filter-form";
import { PublicJobAdFilterSelect } from "@/components/job-ads/public-job-ad-filter-select";
import type { PublicJobAdOption, PublicJobAdOptions } from "@/lib/dto/public-job-ad-options";
import type { FilterAxis } from "@/lib/job-ads/job-ad-url-contract";
import { DEFAULT_JUNIOR_IT_ORDER } from "@/lib/job-ads/junior-it-params";
import { FILTER_FORM_PARAM } from "@/lib/job-ads/public-catalogue-url";
import { PUBLIC_FILTER_LISTS, type PublicFilterListName, type PublicFilterQuery } from "@/lib/job-ads/public-filter-lists";
import { hasPublicFilter, WHOLE_PUBLIC_LIST } from "@/lib/job-ads/public-list-query";

const SWEDISH = new Intl.Collator("sv");

/**
 * A public list's filters (#2297, #2394; ADR 0190 D1 items 3 and 4): one GET form inside a native `<details>`, which stays out
 * of the way on a small screen until it is wanted. A choice applies without a button (`PublicJobAdFilterForm`). Without
 * JavaScript the form submits with the button inside `<noscript>`. Ort groups län, kommun and distans, which the list
 * adds together, as `/jobb` does; yrkesgrupp, anställningsform and omfattning narrow it. Every change starts again from
 * the first page, since the form carries no page. `/junior` also has an order to choose; the catalogue has one order.
 *
 * An option is shown with its number of ads; an option no ad carries is left out unless it is the one chosen, which
 * then reads "(0)" and stays selectable, so the next submission keeps it. Options are in Swedish alphabetical order, so
 * a select's own letter search works.
 *
 * The whole catalogue is sent without its options, which alone would put it over ADR 0045's document budget (#2394).
 * Opening the disclosure fetches the view that has them; without JavaScript it holds a link there. That link names the
 * first page and is `nofollow`, so a crawler is not led from every catalogue page to an unindexed copy of it.
 */
export function PublicJobAdFilters({
  list,
  options,
  query,
  open,
  showClear,
  status,
}: {
  list: PublicFilterListName;
  /** Null for a view sent without the form: the disclosure then holds what fetches it. */
  options: PublicJobAdOptions | null;
  query: PublicFilterQuery;
  /** Rendered open; closed only on the whole list in its default order. */
  open: boolean;
  /** The clear link at the form's end; the empty filtered view carries its own. */
  showClear: boolean;
  /** The result's count line, or the empty state's heading, spoken after a change. */
  status: string;
}) {
  const t = useTranslations("publicjob.filters");
  const tDimension = useTranslations("jobads.dimensions");
  const tToolbar = useTranslations("jobads.ui.toolbar");
  const tHero = useTranslations("jobads.ui.heroFilters");

  const { href } = PUBLIC_FILTER_LISTS[list];
  const hasOrder = query.sortBy !== undefined;
  const summary = hasOrder ? t("summaryWithOrder") : t("summary");

  if (options === null) {
    return (
      <PublicJobAdFilterForm
        list={list}
        summary={summary}
        open={open}
        query={query}
        status={status}
        unsent={{ href: href({ ...query, filterForm: true }), loading: t("loading") }}
      >
        <a href={href({ ...query, ...WHOLE_PUBLIC_LIST, filterForm: true })} rel="nofollow" className="jp-public-filters__clear">
          {t("show")}
        </a>
      </PublicJobAdFilterForm>
    );
  }

  const placeHintId = `${list}-place-hint`;

  const select = (axis: FilterAxis, label: string, none: string, axisOptions: readonly PublicJobAdOption[]) => {
    const id = `${list}-${axis}`;
    return (
      <div className="jp-sortfield">
        <label htmlFor={id} className="jp-sortfield__label">
          {label}
        </label>
        <PublicJobAdFilterSelect id={id} name={axis}>
          <option value="">{none}</option>
          {shown(axisOptions, query[axis]).map((option) => (
            <option key={option.conceptId} value={option.conceptId}>
              {t("option", { name: option.name, count: option.count })}
            </option>
          ))}
        </PublicJobAdFilterSelect>
      </div>
    );
  };

  return (
    <PublicJobAdFilterForm
      list={list}
      summary={summary}
      open={open}
      query={query}
      status={status}
    >
      {/* So clearing the last choice in the form, with or without JavaScript, lands on a view that still has it. */}
      {query.filterForm !== undefined && <input type="hidden" name={FILTER_FORM_PARAM} value="on" />}
      <fieldset className="jp-public-filters__place" aria-describedby={placeHintId}>
        <legend className="jp-public-filters__legend">{tDimension("ort")}</legend>
        <p id={placeHintId} className="jp-hint">
          {t("placeHint")}
        </p>
        <div className="jp-public-filters__row">
          {select("region", tDimension("lan"), t("chooseRegion"), options.regions)}
          {select("municipality", tDimension("kommun"), t("chooseMunicipality"), options.municipalities)}
          <label className="jp-public-filters__check">
            <PublicJobAdFilterCheck />
            {t("option", { name: tDimension("distans"), count: options.remote })}
          </label>
        </div>
      </fieldset>
      <div className="jp-public-filters__row">
        {select("occupationGroup", tDimension("yrkesgrupp"), tDimension("all"), options.occupationGroups)}
        {select("employmentType", tDimension("anstallningsform"), tDimension("all"), options.employmentTypes)}
        {select("worktimeExtent", tDimension("omfattning"), tDimension("all"), options.worktimeExtents)}
        {hasOrder && (
          <div className="jp-sortfield">
            <label htmlFor={`${list}-sort`} className="jp-sortfield__label">
              {tToolbar("sortLabel")}
            </label>
            <PublicJobAdFilterSelect id={`${list}-sort`} name="sortBy">
              <option value={DEFAULT_JUNIOR_IT_ORDER}>{tToolbar("sortPublishedDesc")}</option>
              <option value="ExpiresAtAsc">{tToolbar("sortExpiresAsc")}</option>
            </PublicJobAdFilterSelect>
          </div>
        )}
      </div>
      <noscript>
        <div className="jp-public-filters__actions">
          <button type="submit" className="jp-btn jp-btn--secondary">
            {tHero("showResultsEmpty")}
          </button>
        </div>
      </noscript>
      {showClear && hasPublicFilter(query) && (
        <div className="jp-public-filters__actions">
          <a href={clearedHref(list, query)} className="jp-public-filters__clear">
            {t("clear")}
          </a>
        </div>
      )}
    </PublicJobAdFilterForm>
  );
}

/** The whole list, in the order the visitor chose. */
export function clearedHref(list: PublicFilterListName, query: PublicFilterQuery): `/${string}` {
  return PUBLIC_FILTER_LISTS[list].href({ ...query, ...WHOLE_PUBLIC_LIST, filterForm: false });
}

function shown(options: readonly PublicJobAdOption[], chosen: string | null): PublicJobAdOption[] {
  return options
    .filter((option) => option.count > 0 || option.conceptId === chosen)
    .sort((a, b) => SWEDISH.compare(a.name, b.name));
}
