import Link from "next/link";
import { useTranslations } from "next-intl";
import type { ApiResult } from "@/lib/dto/_helpers";
import type { CriterionNewAdCounts } from "@/lib/dto/company-criteria";

/**
 * "N nya" for one watch, linked to its new ads (ADR 0175 D7): on Översikt's card and on the watch's row, where the
 * periodic report's link lands (#1665). Renders nothing without a count above zero: an unread or refused count is no 0.
 */
export function CriterionNewAdsPill({
  criterionId,
  name,
  counts,
}: {
  readonly criterionId: string;
  readonly name: string;
  readonly counts: ApiResult<CriterionNewAdCounts>;
}) {
  const t = useTranslations("oversikt.cards");
  const count =
    counts.kind === "ok" ? counts.data.items.find((item) => item.criterionId === criterionId)?.newAds : null;
  if (typeof count !== "number" || count <= 0) return null;
  return (
    <Link
      href={`/foretag/branschbevakningar/${criterionId}/nya`}
      className="jp-ov-card__pill tabular-nums"
      // Never prefetched: rendering /nya acknowledges the window it shows.
      prefetch={false}
      // 2.5.3 Label in Name: the visible "N nya" opens the accessible name.
      aria-label={t("criterionNewPillAria", { count, name })}
    >
      {t("newPill", { count })}
    </Link>
  );
}
