import { notFound, permanentRedirect } from "next/navigation";
import { getLocale, getTranslations } from "next-intl/server";
import type { Metadata } from "next";
import { PublicJobAdCatalogue } from "@/components/job-ads/public-job-ad-catalogue";
import { getPublicJobAdCatalogue } from "@/lib/api/public-job-ad-catalogue";
import {
  isIndexableCatalogueView,
  parsePublicCatalogueParams,
  publicCatalogueUrl,
  publicCatalogueViewHref,
} from "@/lib/job-ads/public-catalogue-url";
import { notFoundMetadata } from "@/lib/metadata/not-found-title";

interface PageProps {
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}

/**
 * The public catalogue, `/lediga-jobb` (ADR 0176): every listed ad, 20 to a page, newest first or by last
 * application day (#2513), narrowed by the six public filters (#2394). One page for everyone: it reads no cookie and no session. Only the keys
 * `parsePublicCatalogueParams` names are read; every other parameter is ignored and kept out of the canonical. `sida=1` is a
 * 308 to the same view without it, and a value that cannot be one of the keys' is a 404 without asking the API.
 *
 * Every page of the whole catalogue is `index, follow` with its own canonical. A view with a filter or
 * the other order is `noindex, follow` with no canonical, so neither adds an address to a search engine.
 *
 * One read per render (`getPublicJobAdCatalogue` is wrapped in `cache()` and shared with `generateMetadata`). A page
 * the API does not have is a real 404; every other outcome throws and is a 5xx, so an outage never reads as a page
 * that does not exist. The title, description and preview carry no row and no count.
 */
export async function generateMetadata({ searchParams }: PageProps): Promise<Metadata> {
  const params = parsePublicCatalogueParams(await searchParams);
  if (params.kind !== "query") return notFoundMetadata();

  const { query } = params;
  const result = await getPublicJobAdCatalogue(query);
  if (result.kind === "notFound") return notFoundMetadata();
  if (result.kind === "unavailable") {
    // The page throws and the group's error boundary answers; the tab says what that page says, never "not found".
    const tFallback = await getTranslations("fallback");
    return { title: tFallback("errorTitle") };
  }

  const t = await getTranslations("publicjob.catalogue");
  const tLanding = await getTranslations("landing");
  const tMeta = await getTranslations("metadata");
  const locale = await getLocale();
  const label = tLanding("common.catalogueLink");
  const title = query.page === 1 ? label : t("titlePaged", { label, page: query.page });
  const description = t("metaDescription");
  const canonical = isIndexableCatalogueView(query) ? publicCatalogueUrl(query.page) : null;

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

export default async function PublicCataloguePage({ searchParams }: PageProps) {
  const params = parsePublicCatalogueParams(await searchParams);
  if (params.kind === "noSuchPage") notFound();
  if (params.kind === "firstPage") permanentRedirect(publicCatalogueViewHref(params.query));

  const result = await getPublicJobAdCatalogue(params.query);
  switch (result.kind) {
    case "ok":
      return <PublicJobAdCatalogue page={result.page} query={params.query} />;
    case "notFound":
      notFound();
    case "unavailable":
      throw new Error("The public catalogue read is unavailable");
  }
}
