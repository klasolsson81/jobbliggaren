import { useFormatter, useTranslations } from "next-intl";
import type { InsightsOccupationGroup } from "@/lib/dto/job-market-insights";
import { formatNumber } from "@/lib/i18n/format";
import { occupationAdsHref } from "@/lib/insights/insights-urls";
import { Bar } from "./week-chart";
import styles from "./insights.module.css";

/**
 * The occupation groups with the most new ads, in one län or, with `region` null, the whole country. A group the open list
 * cannot filter on is plain text. A plain `<a>`, not `next/link`: the page has some 200 of them and none may prefetch.
 */
export function OccupationList({
  groups,
  region,
  labelledBy,
  bars = false,
}: {
  groups: readonly InsightsOccupationGroup[];
  region: string | null;
  labelledBy: string;
  bars?: boolean;
}) {
  const t = useTranslations("insights.occupations");
  const format = useFormatter();
  if (groups.length === 0) return <p className={styles.emptyList}>{t("empty")}</p>;

  const highest = Math.max(...groups.map((group) => group.newAds));
  return (
    <ol className={styles.groups} role="list" aria-labelledby={labelledBy}>
      {groups.map((group) => (
        <li key={group.conceptId} className={bars ? styles.groupWithBar : styles.group}>
          <span className={styles.groupName}>
            {group.hasPublicFilter ? (
              <a href={occupationAdsHref(group.conceptId, region)}>{group.name}</a>
            ) : (
              group.name
            )}
          </span>
          {bars && (
            <span className={styles.groupBar}>
              <Bar share={highest === 0 ? 0 : group.newAds / highest} />
            </span>
          )}
          <span className={styles.groupValue}>{formatNumber(format, group.newAds)}</span>
        </li>
      ))}
    </ol>
  );
}
