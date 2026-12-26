import { useTranslations } from "next-intl";
import type { PublicFilterListName } from "@/lib/job-ads/public-filter-lists";

/**
 * What a public list covers and how it is narrowed or chosen, after the list (#2486; ADR 0176 D9). It stands OUTSIDE the
 * list's `data-nosnippet` block, so a search result or an AI answer may quote it. It is therefore fixed copy: no ad
 * value, no option name, no number and no date can reach it, since the list's name is all it is given.
 */
export function PublicListAbout({ list }: { list: PublicFilterListName }) {
  const t = useTranslations("publicjob");
  const titleId = `${list}-about`;

  return (
    <section className="jp-section" aria-labelledby={titleId}>
      <h2 id={titleId} className="jp-section__title">
        {t(`${list}.about.title`)}
      </h2>
      <p className="jp-detail-prose mt-2">{t(`${list}.about.body`)}</p>
    </section>
  );
}
