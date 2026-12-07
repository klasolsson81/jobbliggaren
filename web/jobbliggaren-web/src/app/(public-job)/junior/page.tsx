import { notFound, permanentRedirect } from "next/navigation";
import { getLocale, getTranslations } from "next-intl/server";
import type { Metadata } from "next";
import { PublicJuniorItList } from "@/components/job-ads/public-junior-it-list";
import { getPublicJuniorItJobAds } from "@/lib/api/public-junior-it-job-ads";
import {
  isIndexableJuniorItView,
  juniorItHref,
  parseJuniorItParams,
  publicJuniorUrl,
} from "@/lib/job-ads/junior-it-params";
import { notFoundMetadata } from "@/lib/metadata/not-found-title";

interface PageProps {
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}

/**
 * The open junior IT list, `/junior` (ADR 0186): listed Data/IT ads the junior assessment admits (ADR 0187), the same
 * answer for every request that reaches it. It reads no cookie and no session, and only the keys
 * `parseJuniorItParams` names (#2297): a value that cannot be one of them is a 404 without asking the API, a value the
 * API does not know is its 404, and `sida=1` is a 308 to the same view without it.
 *
 * Only the whole list, newest first, page 1, is `index, follow`, with its canonical, and only
 * while the API says the floor holds (ADR 0166, the Amendment 2026-11-22). Every other answer is `noindex, follow` with
 * no canonical. The title, description and link preview are fixed text: no row and no count. One read per render
 * (`getPublicJuniorItJobAds` is wrapped in `cache()` and shared with `generateMetadata`). A page the API does not have is
 * a real 404; every other outcome throws and is a 5xx, so an outage never reads as a page that does not exist.
 */
export async function generateMetadata({ searchParams }: PageProps): Promise<Metadata> {
  const params = parseJuniorItParams(await searchParams);
  if (params.kind !== "query") return notFoundMetadata();

  const result = await getPublicJuniorItJobAds(params.query);
  if (result.kind === "notFound") return notFoundMetadata();
  if (result.kind === "unavailable") {
    // The page throws and the group's error boundary answers; the tab says what that page says, never "not found".
    const tFallback = await getTranslations("fallback");
    return { title: tFallback("errorTitle"), robots: { index: false, follow: true } };
  }

  const t = await getTranslations("publicjob.junior");
  const tMeta = await getTranslations("metadata");
  const locale = await getLocale();
  const title = t("metaTitle");
  const description = t("metaDescription");
  const canonical =
    isIndexableJuniorItView(params.query) && result.page.floorHolds ? publicJuniorUrl() : null;

  return {
    title,
    description,
    ...(canonical === null ? {} : { alternates: { canonical } }),
    robots: { index: canonical !== null, follow: true },
    openGraph: {
      type: "website",
      locale: locale === "sv" ? "sv_SE" : "en_US",
      siteName: tMeta("applicationName"),
      title,
      description,
      ...(canonical === null ? {} : { url: canonical }),
      // A page's own `openGraph` replaces the root's wholesale, so the shared image is named here (ADR 0165 D4).
      images: [{ url: "/opengraph-image", width: 1200, height: 630 }],
    },
  };
}

export default async function PublicJuniorItPage({ searchParams }: PageProps) {
  const params = parseJuniorItParams(await searchParams);
  if (params.kind === "noSuchPage") notFound();
  if (params.kind === "firstPage") permanentRedirect(juniorItHref(params.query));

  const result = await getPublicJuniorItJobAds(params.query);
  switch (result.kind) {
    case "ok":
      return <PublicJuniorItList page={result.page} query={params.query} />;
    case "notFound":
      notFound();
    case "unavailable":
      throw new Error("The junior IT list read is unavailable");
  }
}
