import type { Metadata } from "next";
import { getLocale, getTranslations } from "next-intl/server";
import { JobMarketInsightsView } from "@/components/insights/job-market-insights-view";
import { getJobMarketInsights } from "@/lib/api/job-market-insights";
import { insightsUrl } from "@/lib/insights/insights-urls";

/**
 * The page of job market figures, `/insikter` (#2485): new ads per week, län and occupation group, and the share of
 * remote ads. It reads no cookie, no session and no query, so every visitor gets the same answer.
 *
 * It sits in this group for the group's contract: no `loading.tsx` and no Suspense boundary, so a read that fails
 * throws before the first byte and is a real 5xx, never zeros and never a 404. The title, description and link preview
 * are fixed text and carry no number (ADR 0120).
 */
export async function generateMetadata(): Promise<Metadata> {
  const result = await getJobMarketInsights();
  if (result.kind === "unavailable") {
    const tFallback = await getTranslations("fallback");
    return { title: tFallback("errorTitle"), robots: { index: false, follow: true } };
  }

  const t = await getTranslations("insights.meta");
  const tMeta = await getTranslations("metadata");
  const locale = await getLocale();
  const title = t("title");
  const description = t("description");
  const canonical = insightsUrl();

  return {
    title,
    description,
    alternates: { canonical },
    robots: { index: true, follow: true },
    openGraph: {
      type: "website",
      locale: locale === "sv" ? "sv_SE" : "en_US",
      siteName: tMeta("applicationName"),
      title,
      description,
      url: canonical,
      // A page's own `openGraph` replaces the root's wholesale, so the shared image is named here (ADR 0165 D4).
      images: [{ url: "/opengraph-image", width: 1200, height: 630 }],
    },
  };
}

export default async function InsightsPage() {
  const result = await getJobMarketInsights();
  if (result.kind === "unavailable") throw new Error("The job market figures read is unavailable");
  return <JobMarketInsightsView insights={result.insights} />;
}
