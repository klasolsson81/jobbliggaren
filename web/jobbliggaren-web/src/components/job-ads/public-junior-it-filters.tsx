import { useTranslations } from "next-intl";
import type { PublicJuniorItOption, PublicJuniorItOptions } from "@/lib/dto/public-junior-it-job-ads";
import { DISTANS_ON_VALUE, DISTANS_PARAM, type FilterAxis } from "@/lib/job-ads/job-ad-url-contract";
import {
  DEFAULT_JUNIOR_IT_ORDER,
  DEFAULT_JUNIOR_IT_QUERY,
  hasJuniorItFilter,
  JUNIOR_IT_PATH,
  juniorItHref,
  type JuniorItQuery,
} from "@/lib/job-ads/junior-it-params";

const PLACE_HINT_ID = "junior-place-hint";
const SWEDISH = new Intl.Collator("sv");

/**
 * The open junior list's filters (#2297, ADR 0190 D1 item 3): one plain GET form inside a native `<details>`, so it
 * works without JavaScript and stays out of the way on a small screen until it is wanted. Ort groups län, kommun and
 * distans, which the list adds together, as `/jobb` does; yrkesgrupp, anställningsform and omfattning narrow it. Every
 * submission starts again from the first page, since the form carries no page.
 *
 * An option is shown with its number of ads; an option no ad carries is left out unless it is the one chosen, which
 * then reads "(0)" and stays selectable, so the next submission keeps it. Options are in Swedish alphabetical order, so
 * a select's own letter search works.
 */
export function PublicJuniorItFilters({
  options,
  query,
  open,
  showClear,
}: {
  options: PublicJuniorItOptions;
  query: JuniorItQuery;
  /** Rendered open; closed only on the whole list in its default order. */
  open: boolean;
  /** The clear link after the button; the empty filtered view carries its own. */
  showClear: boolean;
}) {
  const t = useTranslations("publicjob.junior.filters");
  const tDimension = useTranslations("jobads.dimensions");
  const tToolbar = useTranslations("jobads.ui.toolbar");
  const tHero = useTranslations("jobads.ui.heroFilters");

  const select = (axis: FilterAxis, label: string, none: string, axisOptions: readonly PublicJuniorItOption[]) => {
    const id = `junior-${axis}`;
    const chosen = query[axis];
    return (
      <div className="jp-sortfield">
        <label htmlFor={id} className="jp-sortfield__label">
          {label}
        </label>
        <select id={id} name={axis} className="jp-sortfield__select" defaultValue={chosen ?? ""}>
          <option value="">{none}</option>
          {shown(axisOptions, chosen).map((option) => (
            <option key={option.conceptId} value={option.conceptId}>
              {t("option", { name: option.name, count: option.count })}
            </option>
          ))}
        </select>
      </div>
    );
  };

  return (
    <details className="jp-junior-filters" open={open}>
      <summary className="jp-junior-filters__summary">{t("summary")}</summary>
      <form method="get" action={JUNIOR_IT_PATH} className="jp-junior-filters__form">
        <fieldset className="jp-junior-filters__place" aria-describedby={PLACE_HINT_ID}>
          <legend className="jp-sortfield__label">{tDimension("ort")}</legend>
          <p id={PLACE_HINT_ID} className="jp-hint">
            {t("placeHint")}
          </p>
          <div className="jp-junior-filters__row">
            {select("region", tDimension("lan"), t("chooseRegion"), options.regions)}
            {select("municipality", tDimension("kommun"), t("chooseMunicipality"), options.municipalities)}
            <label className="jp-junior-filters__check">
              <input type="checkbox" name={DISTANS_PARAM} value={DISTANS_ON_VALUE} defaultChecked={query.remote} />
              {t("option", { name: tDimension("distans"), count: options.remote })}
            </label>
          </div>
        </fieldset>
        <div className="jp-junior-filters__row">
          {select("occupationGroup", tDimension("yrkesgrupp"), tDimension("all"), options.occupationGroups)}
          {select("employmentType", tDimension("anstallningsform"), tDimension("all"), options.employmentTypes)}
          {select("worktimeExtent", tDimension("omfattning"), tDimension("all"), options.worktimeExtents)}
          <div className="jp-sortfield">
            <label htmlFor="junior-sort" className="jp-sortfield__label">
              {tToolbar("sortLabel")}
            </label>
            <select id="junior-sort" name="sortBy" className="jp-sortfield__select" defaultValue={query.sortBy}>
              <option value={DEFAULT_JUNIOR_IT_ORDER}>{tToolbar("sortPublishedDesc")}</option>
              <option value="ExpiresAtAsc">{tToolbar("sortExpiresAsc")}</option>
            </select>
          </div>
        </div>
        <div className="jp-junior-filters__actions">
          <button type="submit" className="jp-btn jp-btn--secondary">
            {tHero("showResultsEmpty")}
          </button>
          {showClear && hasJuniorItFilter(query) && (
            <a href={clearedHref(query)} className="jp-junior-filters__clear">
              {t("clear")}
            </a>
          )}
        </div>
      </form>
    </details>
  );
}

/** The whole list, in the order the visitor chose. */
export function clearedHref(query: JuniorItQuery): `/${string}` {
  return juniorItHref({ ...DEFAULT_JUNIOR_IT_QUERY, sortBy: query.sortBy });
}

function shown(options: readonly PublicJuniorItOption[], chosen: string | null): PublicJuniorItOption[] {
  return options
    .filter((option) => option.count > 0 || option.conceptId === chosen)
    .sort((a, b) => SWEDISH.compare(a.name, b.name));
}
