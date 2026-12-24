import { publicCatalogueViewHref, WHOLE_CATALOGUE } from "@/lib/job-ads/public-catalogue-url";
import { absoluteUrl } from "@/lib/site-url";

/** The page of job market figures (#2485). */
export const INSIGHTS_PATH = "/insikter" as const;

/** The page's canonical, and its `loc` in the sitemap. */
export function insightsUrl(): string {
  return absoluteUrl(INSIGHTS_PATH);
}

/**
 * Each figure by the API's name, and the file name its CSV has on the site. A folder with the same name under
 * `app/(public-job)/insikter/` serves it; `insights-csv-routes.test.ts` holds the two equal.
 */
export const INSIGHTS_CSV_FILES = {
  "new-ads-by-week": "nya-annonser-per-vecka.csv",
  "new-ads-by-region-and-week": "nya-annonser-per-lan.csv",
  "new-ads-by-region-and-occupation-group": "nya-annonser-per-yrke.csv",
  "remote-share-by-week": "andel-distansjobb.csv",
} as const;
export type InsightsFigure = keyof typeof INSIGHTS_CSV_FILES;

export const INSIGHTS_FIGURES = Object.keys(INSIGHTS_CSV_FILES) as InsightsFigure[];

export function insightsCsvHref(figure: InsightsFigure): `/${string}` {
  return `${INSIGHTS_PATH}/${INSIGHTS_CSV_FILES[figure]}`;
}

/** The open list of an occupation group's ads, in one län or the whole country, by the list's own address builder. */
export function occupationAdsHref(occupationGroup: string, region: string | null): `/${string}` {
  return publicCatalogueViewHref({ ...WHOLE_CATALOGUE, occupationGroup, region });
}

/** The query that counts every figure, in the public repository. A backend test holds it equal to what the API publishes. */
export const INSIGHTS_QUERY_URL = "https://github.com/klasolsson81/jobbliggaren/blob/main/docs/runbooks/insikter-counts.sql";
/** The licence's own address, for machines. */
export const INSIGHTS_LICENSE_URL = "https://creativecommons.org/licenses/by/4.0/";
/** The licence's summary for people, in the reader's language. */
export function insightsLicenseDeedUrl(locale: string): string {
  return `${INSIGHTS_LICENSE_URL}deed.${locale === "sv" ? "sv" : "en"}`;
}
export const INSIGHTS_SOURCE_URL = "https://arbetsformedlingen.se/platsbanken";
