import type { JobMarketInsights } from "@/lib/dto/job-market-insights";
import { absoluteUrl, SITE_URL } from "@/lib/site-url";
import {
  INSIGHTS_FIGURES,
  INSIGHTS_LICENSE_URL,
  INSIGHTS_SOURCE_URL,
  insightsCsvHref,
  insightsUrl,
  type InsightsFigure,
} from "./insights-urls";

export interface InsightsDatasetText {
  readonly name: string;
  readonly description: string;
  readonly creator: string;
  readonly source: string;
  readonly files: Readonly<Record<InsightsFigure, string>>;
}

/** The page as one schema.org `Dataset` (#2485). Every fact in it is one the page states, and none is a count. */
export function insightsDatasetJsonLd(insights: JobMarketInsights, text: InsightsDatasetText): Record<string, unknown> {
  return {
    "@context": "https://schema.org",
    "@type": "Dataset",
    name: text.name,
    description: text.description,
    url: insightsUrl(),
    creator: { "@type": "Organization", name: text.creator, url: SITE_URL },
    license: INSIGHTS_LICENSE_URL,
    isAccessibleForFree: true,
    temporalCoverage: `${insights.weeks[0]!.startDate}/${insights.weeks.at(-1)!.endDate}`,
    dateModified: insights.computedAt,
    isBasedOn: { "@type": "CreativeWork", name: text.source, url: INSIGHTS_SOURCE_URL },
    distribution: INSIGHTS_FIGURES.map((figure) => ({
      "@type": "DataDownload",
      name: text.files[figure],
      encodingFormat: "text/csv",
      contentUrl: absoluteUrl(insightsCsvHref(figure)),
    })),
  };
}
