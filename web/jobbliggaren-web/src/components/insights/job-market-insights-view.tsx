import type { ReactNode } from "react";
import { useFormatter, useLocale, useTranslations } from "next-intl";
import { JsonLdScript } from "@/components/seo/json-ld-script";
import { periodRange, type InsightsCell, type InsightsWeek, type JobMarketInsights } from "@/lib/dto/job-market-insights";
import { formatDate, formatNumber, formatTime } from "@/lib/i18n/format";
import { insightsDatasetJsonLd } from "@/lib/insights/insights-dataset-json-ld";
import {
  INSIGHTS_QUERY_URL,
  INSIGHTS_SOURCE_URL,
  insightsCsvHref,
  insightsLicenseDeedUrl,
  type InsightsFigure,
} from "@/lib/insights/insights-urls";
import { OccupationList } from "./occupation-list";
import { Bar, WeekChart, type WeekChartItem } from "./week-chart";
import styles from "./insights.module.css";

const exact = (cell: InsightsCell): number | null => (cell.state === "exact" ? cell.value : null);

/** A share or a difference exists only between two exact cells; anything else would work out what the API hid. */
function shareOf(part: InsightsCell, whole: InsightsCell): number | null {
  const [some, all] = [exact(part), exact(whole)];
  return some === null || all === null || all === 0 ? null : some / all;
}
function differenceOf(now: InsightsCell, before: InsightsCell): number | null {
  const [current, previous] = [exact(now), exact(before)];
  return current === null || previous === null ? null : current - previous;
}

/** A date, a range or a time never breaks across lines: its spaces hold, and a word joiner follows the range's dash. */
const unbroken = (text: string) => text.replace(/[ \u2009]/g, "\u00A0").replace(/–/g, "–\u2060");

/** The texts the figures share, in the active locale. */
function useInsightsText() {
  const t = useTranslations("insights");
  const format = useFormatter();

  const dates = (startDate: string, endDate: string) =>
    unbroken(
      format.dateTimeRange(new Date(startDate), new Date(endDate), { day: "numeric", month: "short", year: "numeric" })
    );
  const week = ({ isoWeek }: InsightsWeek) => t("week", { week: String(isoWeek) });
  const weekSpan = (from: InsightsWeek, to: InsightsWeek) => {
    if (from === to) return week(to);
    if (from.isoYear === to.isoYear) {
      return t("weekSpanSameYear", { from: String(from.isoWeek), to: String(to.isoWeek) });
    }
    const withYear = ({ isoWeek, isoYear }: InsightsWeek) =>
      t("weekWithYear", { week: String(isoWeek), year: String(isoYear) });
    return t("weekSpan", { from: withYear(from), to: withYear(to) });
  };

  return {
    dates,
    week,
    weekSpan,
    number: (value: number) => formatNumber(format, value),
    cell: (cell: InsightsCell) =>
      cell.state === "exact" ? formatNumber(format, cell.value) : t(`cell.${cell.state}`),
    difference: (value: number) => format.number(value, { signDisplay: "exceptZero" }),
    share: (value: number) =>
      format.number(value, { style: "percent", minimumFractionDigits: 1, maximumFractionDigits: 1 }),
    dayAndMonth: (date: string) => format.dateTime(new Date(date), { day: "numeric", month: "short" }),
    computedAt: (instant: string) => ({
      date: unbroken(formatDate(format, instant) ?? ""),
      time: formatTime(format, new Date(instant)),
    }),
  };
}

/** One figure: its heading, what it shows, its method, and its period, source and file. `period` is what is shown. */
function Figure({
  id,
  heading,
  method,
  period,
  file,
  children,
}: {
  id: string;
  heading: string;
  method: string;
  period: string;
  file: { readonly figure: InsightsFigure; readonly label: string };
  children: ReactNode;
}) {
  const t = useTranslations("insights.facts");
  return (
    <section className={styles.section} aria-labelledby={id}>
      <h2 id={id} tabIndex={-1} className={styles.heading}>
        {heading}
      </h2>
      {children}
      <p className={styles.method}>{method}</p>
      <dl className={styles.facts}>
        <div>
          <dt>{t("period")}</dt>
          <dd>{period}</dd>
        </div>
        <div>
          <dt>{t("source")}</dt>
          <dd>{t("sourceName")}</dd>
        </div>
        <div>
          <dt>{t("file")}</dt>
          <dd>
            <a href={insightsCsvHref(file.figure)}>{file.label}</a>
            <a href="#anvand">{t("license")}</a>
          </dd>
        </div>
      </dl>
    </section>
  );
}

/**
 * The job market figures at `/insikter` (#2485), server-rendered whole: no number waits for JavaScript, and the län lists
 * are native `<details>`, so they are in the document while folded. A cell the API hides reads as its state everywhere,
 * and no share or change is worked out from it. Every date is written out, because a published figure can be days old.
 */
export function JobMarketInsightsView({ insights }: { insights: JobMarketInsights }) {
  const t = useTranslations("insights");
  const tMeta = useTranslations("metadata");
  const locale = useLocale();
  const text = useInsightsText();
  const { weeks, national, regions, unspecifiedRegion } = insights;

  const firstWeek = weeks[0]!;
  const lastWeek = weeks.at(-1)!;
  const previousWeek = weeks.at(-2)!;
  const window = {
    weeks: text.weekSpan(firstWeek, lastWeek),
    dates: text.dates(firstWeek.startDate, lastWeek.endDate),
  };
  // The schema has checked that the period is a run of `weeks`.
  const range = periodRange(insights)!;
  const periodWeeks = text.weekSpan(weeks[range.first]!, weeks[range.last]!);
  const windowText = t("facts.periodValue", window);
  const period = { weeks: periodWeeks, dates: text.dates(insights.period.startDate, insights.period.endDate) };
  const periodText = t("facts.periodValue", period);
  const computedAt = text.computedAt(insights.computedAt);
  const lastWeekText = { week: text.week(lastWeek), dates: text.dates(lastWeek.startDate, lastWeek.endDate) };

  const chartItems = (valueOf: (index: number) => Pick<WeekChartItem, "value" | "text">): WeekChartItem[] =>
    weeks.map((week, index) => ({
      key: week.startDate,
      label: `${text.week(week)}, ${text.dates(week.startDate, week.endDate)}`,
      shortLabel: t("weekShort", { week: String(week.isoWeek) }),
      startDate: text.dayAndMonth(week.startDate),
      ...valueOf(index),
    }));

  const newest = national.weekly.at(-1)!;
  const newestAds = exact(newest.newAds);
  const newestDifference = differenceOf(newest.newAds, national.weekly.at(-2)!.newAds);
  const newestShare = shareOf(newest.remoteAds, newest.newAds);
  const periodShare = shareOf(national.period.remoteAds, national.period.newAds);

  const half = Math.ceil(regions.length / 2);
  const highestRegion = Math.max(0, ...regions.map((region) => exact(region.period) ?? 0));
  const regionCells = [...regions, unspecifiedRegion, { weekly: national.weekly.map((week) => week.newAds), period: national.period.newAds }];
  const hidesARegionNumber = regionCells.some(
    ({ weekly, period: total }) =>
      total.state === "withheld" || differenceOf(weekly.at(-1)!, weekly.at(-2)!) === null
  );
  const regionRow = (name: string, weekly: readonly InsightsCell[], total: InsightsCell, bar: boolean) => {
    const difference = differenceOf(weekly.at(-1)!, weekly.at(-2)!);
    const totalValue = exact(total);
    return (
      <>
        <th scope="row">{name}</th>
        <td>
          <CellText cell={weekly.at(-1)!} text={text.cell} />
        </td>
        <td>
          {difference === null ? (
            <>
              <span aria-hidden="true">–</span>
              <span className="sr-only">{t("cell.noChange")}</span>
            </>
          ) : (
            text.difference(difference)
          )}
        </td>
        <td>
          <span className={styles.periodCell}>
            <span className={styles.periodValue}>
              <CellText cell={total} text={text.cell} />
            </span>
            {bar && totalValue !== null && highestRegion > 0 && (
              <span className={styles.periodBar}>
                <Bar share={totalValue / highestRegion} />
              </span>
            )}
          </span>
        </td>
      </>
    );
  };

  const files: Record<InsightsFigure, string> = {
    "new-ads-by-week": t("weekly.file"),
    "new-ads-by-region-and-week": t("regions.file"),
    "new-ads-by-region-and-occupation-group": t("occupations.file"),
    "remote-share-by-week": t("remote.file"),
  };
  const contents = [
    ["nya-annonser", t("weekly.heading")],
    ["lan", t("regions.heading")],
    ["yrken", t("occupations.heading")],
    ["distans", t("remote.heading")],
    ["metod", t("about.heading")],
    ["anvand", t("use.heading")],
  ] as const;

  return (
    <main id="main" tabIndex={-1} className="focus:outline-none">
      <JsonLdScript
        data={insightsDatasetJsonLd(insights, {
          name: t("title"),
          description: t("meta.description"),
          creator: tMeta("applicationName"),
          source: t("facts.sourceName"),
          files,
        })}
      />
      <section className="jp-pagehero">
        <div className="jp-pagehero__inner">
          <div className="jp-pagehero__main">
            <h1 className="jp-pagehero__title">{t("title")}</h1>
            <p className="jp-pagehero__lede">{t("lede")}</p>
          </div>
        </div>
      </section>

      <div className="jp-container jp-page">
        <p className={styles.scope}>{t("scope", { ...window, ...computedAt })}</p>
        <nav aria-label={t("contents")} className={styles.contents}>
          <ul role="list">
            {contents.map(([id, label]) => (
              <li key={id}>
                <a href={`#${id}`}>{label}</a>
              </li>
            ))}
          </ul>
        </nav>

        <Figure
          id="nya-annonser"
          heading={t("weekly.heading")}
          method={t("weekly.method")}
          period={windowText}
          file={{ figure: "new-ads-by-week", label: files["new-ads-by-week"] }}
        >
          {newestAds !== null && (
            <p className={styles.headline}>
              <span className={styles.number}>{text.number(newestAds)}</span>{" "}
              <span>
                {t("weekly.headline", lastWeekText)}
                {newestDifference !== null && (
                  <>
                    {" "}
                    {t("weekly.change", {
                      direction: newestDifference > 0 ? "more" : newestDifference < 0 ? "fewer" : "same",
                      difference: text.number(Math.abs(newestDifference)),
                      previous: text.week(previousWeek),
                    })}
                  </>
                )}
              </span>
            </p>
          )}
          <WeekChart
            labelledBy="nya-annonser"
            items={chartItems((index) => {
              const cell = national.weekly[index]!.newAds;
              return { value: exact(cell), text: text.cell(cell) };
            })}
          />
        </Figure>

        <Figure
          id="lan"
          heading={t("regions.heading")}
          method={t("regions.method", { count: weeks.length, ...window })}
          period={t("regions.period", { week: lastWeekText.week, weekDates: lastWeekText.dates, ...period })}
          file={{ figure: "new-ads-by-region-and-week", label: files["new-ads-by-region-and-week"] }}
        >
          <table className={styles.regions}>
            <caption className="sr-only">
              {t("regions.caption", {
                week: text.week(lastWeek),
                previous: text.week(previousWeek),
                period: periodWeeks,
              })}
            </caption>
            <thead>
              <tr>
                <th scope="col">{t("regions.region")}</th>
                <th scope="col">
                  {text.week(lastWeek)} <span className={styles.columnDates}>{lastWeekText.dates}</span>
                </th>
                <th scope="col">
                  {t("regions.change")}{" "}
                  <span className={styles.changeFrom}>{t("regions.changeFrom", { previous: text.week(previousWeek) })}</span>
                </th>
                <th scope="col">
                  {periodWeeks} <span className={styles.columnDates}>{period.dates}</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {regions.map((region) => (
                <tr key={region.conceptId}>{regionRow(region.name, region.weekly, region.period, true)}</tr>
              ))}
              <tr>{regionRow(t("regions.unspecified"), unspecifiedRegion.weekly, unspecifiedRegion.period, false)}</tr>
            </tbody>
            <tfoot>
              <tr>
                {regionRow(
                  t("regions.national"),
                  national.weekly.map((week) => week.newAds),
                  national.period.newAds,
                  false
                )}
              </tr>
            </tfoot>
          </table>
          {hidesARegionNumber && <p className={styles.note}>{t("regions.hidden")}</p>}
        </Figure>

        <Figure
          id="yrken"
          heading={t("occupations.heading")}
          method={t("occupations.method")}
          period={periodText}
          file={{
            figure: "new-ads-by-region-and-occupation-group",
            label: files["new-ads-by-region-and-occupation-group"],
          }}
        >
          <p className={styles.period}>{t("occupations.period", period)}</p>
          <h3 id="yrken-hela-landet" className={styles.subheading}>
            {t("occupations.nationalHeading")}
          </h3>
          <OccupationList groups={national.topOccupationGroups} region={null} labelledBy="yrken-hela-landet" bars />
          <h3 className={styles.subheading}>{t("occupations.regionsHeading")}</h3>
          <div className={styles.regionLists}>
            {[regions.slice(0, half), regions.slice(half)].map((column, index) => (
              <div key={index}>
                {column.map((region) => (
                  <details key={region.conceptId} className={styles.regionList}>
                    <summary>
                      <span id={`yrken-${region.conceptId}`}>{region.name}</span>
                    </summary>
                    <OccupationList
                      groups={region.topOccupationGroups}
                      region={region.conceptId}
                      labelledBy={`yrken-${region.conceptId}`}
                    />
                  </details>
                ))}
              </div>
            ))}
          </div>
        </Figure>

        <Figure
          id="distans"
          heading={t("remote.heading")}
          method={t("remote.method")}
          period={windowText}
          file={{ figure: "remote-share-by-week", label: files["remote-share-by-week"] }}
        >
          {newestShare !== null && (
            <p className={styles.headline}>
              <span className={styles.number}>{text.share(newestShare)}</span>{" "}
              <span>
                {t("remote.headline", {
                  ...lastWeekText,
                  remote: text.cell(newest.remoteAds),
                  total: text.cell(newest.newAds),
                })}
                {periodShare !== null && (
                  <> {t("remote.period", { period: periodWeeks, share: text.share(periodShare) })}</>
                )}
              </span>
            </p>
          )}
          <WeekChart
            labelledBy="distans"
            items={chartItems((index) => {
              const { newAds, remoteAds } = national.weekly[index]!;
              const share = shareOf(remoteAds, newAds);
              if (share !== null) return { value: share, text: text.share(share) };
              const small = newAds.state === "exact" && remoteAds.state === "belowThreshold";
              return { value: null, text: t(small ? "remote.belowThreshold" : "cell.withheld") };
            })}
          />
        </Figure>

        <section className={styles.section} aria-labelledby="metod">
          <h2 id="metod" tabIndex={-1} className={styles.heading}>
            {t("about.heading")}
          </h2>
          <dl className={styles.about}>
            {(["ad", "weeks", "revised", "small", "code", "source"] as const).map((item) => (
              <div key={item}>
                <dt>{t(`about.items.${item}.term`)}</dt>
                <dd>
                  {t.rich(`about.items.${item}.text`, {
                    count: weeks.length,
                    periodCount: insights.period.weekCount,
                    period: periodWeeks,
                    query: (chunks) => <a href={INSIGHTS_QUERY_URL}>{chunks}</a>,
                    source: (chunks) => <a href={INSIGHTS_SOURCE_URL}>{chunks}</a>,
                  })}
                </dd>
              </div>
            ))}
          </dl>
        </section>

        <section className={styles.section} aria-labelledby="anvand">
          <h2 id="anvand" tabIndex={-1} className={styles.heading}>
            {t("use.heading")}
          </h2>
          <p className={styles.method}>
            {t.rich("use.terms", {
              license: (chunks) => (
                <a href={insightsLicenseDeedUrl(locale)} rel="license">
                  {chunks}
                </a>
              ),
            })}
          </p>
          <p className={styles.method}>{t("use.scope")}</p>
          <p className={`${styles.method} ${styles.cite}`}>{t("use.cite", { date: computedAt.date })}</p>
        </section>
      </div>
    </main>
  );
}

function CellText({ cell, text }: { cell: InsightsCell; text: (cell: InsightsCell) => string }) {
  return cell.state === "exact" ? text(cell) : <span className={styles.state}>{text(cell)}</span>;
}
