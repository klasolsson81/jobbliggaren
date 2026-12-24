import type { CSSProperties } from "react";
import styles from "./insights.module.css";

export interface WeekChartItem {
  readonly key: string;
  /** What a screen reader hears for the week, with its dates. */
  readonly label: string;
  /** The week as it stands under its bar. */
  readonly shortLabel: string;
  readonly startDate: string;
  /** What the bar is drawn from, or null when there is no number to draw. */
  readonly value: number | null;
  /** The value as text: the number, or why there is none. */
  readonly text: string;
}

/**
 * One value per week, as bars from zero. The chart is a list whose rows carry every number as text, so it is its own
 * table for a screen reader and for a reader without colour or CSS. From 769 px it stands up as columns; below that each
 * week is a row, because twelve columns leave no room for a number.
 */
export function WeekChart({ items, labelledBy }: { items: readonly WeekChartItem[]; labelledBy: string }) {
  const highest = Math.max(0, ...items.map((item) => item.value ?? 0));
  return (
    // `list-style: none` drops the list role in Safari, so it is written out.
    <ol className={styles.weeks} role="list" aria-labelledby={labelledBy}>
      {items.map((item) => (
        <li key={item.key} className={styles.week}>
          <span className={styles.weekLabel}>
            <span className="sr-only">{item.label}: </span>
            <span aria-hidden="true" className={styles.weekNumber}>
              {item.shortLabel}
            </span>
            <span aria-hidden="true" className={styles.weekDate}>
              {item.startDate}
            </span>
          </span>
          <span className={styles.plot}>
            <span className={item.value === null ? styles.state : styles.weekValue}>{item.text}</span>
            {item.value !== null && <Bar share={highest === 0 ? 0 : item.value / highest} />}
          </span>
        </li>
      ))}
    </ol>
  );
}

/** A bar whose length is `share` of its room, 0 to 1. The number beside it says the same, so it is hidden from readers. */
export function Bar({ share }: { share: number }) {
  return <span aria-hidden="true" className={styles.bar} style={{ "--share": share.toFixed(4) } as CSSProperties} />;
}
