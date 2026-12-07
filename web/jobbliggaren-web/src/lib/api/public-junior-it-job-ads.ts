import "server-only";
import { cache } from "react";
import { env } from "@/lib/env";
import { parseResponse } from "@/lib/dto/_helpers";
import {
  publicJuniorItJobAdsPageSchema,
  type PublicJuniorItJobAdsPage,
} from "@/lib/dto/public-junior-it-job-ads";
import { forwardedHeaders } from "@/lib/http/forwarded-headers";
import { FILTER_AXES } from "@/lib/job-ads/job-ad-url-contract";
import type { JuniorItQuery } from "@/lib/job-ads/junior-it-params";

const PUBLIC_JUNIOR_IT_TIMEOUT_MS = 5_000;

/**
 * What `/junior` needs from the API (ADR 0186). Three outcomes: render, a 404, or a 5xx. `unavailable` is a throw at the
 * page and never a `notFound()`: a budget or an outage must not read as a page that does not exist.
 */
export type PublicJuniorItJobAdsResult =
  | { readonly kind: "ok"; readonly page: PublicJuniorItJobAdsPage }
  | { readonly kind: "notFound" }
  | { readonly kind: "unavailable" };

/**
 * One page of the list for a validated query (#2297). The API reads `page`, not the page's `sida`, and `remote=true` for
 * `distans`. The order and the page come first, then the chosen axes in the contract's order, so one query is one
 * request line. Nothing else the visitor sent travels.
 */
export function getPublicJuniorItJobAds(query: JuniorItQuery): Promise<PublicJuniorItJobAdsResult> {
  const search = new URLSearchParams({ sortBy: query.sortBy, page: String(query.page) });
  for (const axis of FILTER_AXES) {
    const value = query[axis];
    if (value !== null) search.set(axis, value);
  }
  if (query.remote) search.set("remote", "true");
  return readPublicJuniorItJobAds(search.toString());
}

/**
 * Once per render. `cache()` compares its arguments by identity, so it is keyed by the request's query string, and
 * `generateMetadata` and the page share one call. The client address is relayed through `forwardedHeaders()` so the
 * per-IP budget sees the visitor; `no-store` keeps an ad that has closed from being served stale. The API's 404 (past
 * the last page, or a value no kommun, län, group or code has) and 400 (a value it refuses) are both a 404 for the page.
 * Nothing here logs: not a title, a company, an id, or a value the visitor chose.
 */
const readPublicJuniorItJobAds = cache(async (search: string): Promise<PublicJuniorItJobAdsResult> => {
  try {
    const res = await fetch(`${env.BACKEND_URL}/api/v1/public/job-ads/junior?${search}`, {
      method: "GET",
      headers: await forwardedHeaders(),
      cache: "no-store",
      redirect: "manual",
      signal: AbortSignal.timeout(PUBLIC_JUNIOR_IT_TIMEOUT_MS),
    });
    if (res.status === 404 || res.status === 400) {
      await res.body?.cancel();
      return { kind: "notFound" };
    }
    if (!res.ok) {
      await res.body?.cancel();
      return { kind: "unavailable" };
    }
    return {
      kind: "ok",
      page: await parseResponse(res, publicJuniorItJobAdsPageSchema, "GET /api/v1/public/job-ads/junior"),
    };
  } catch (error) {
    // Next's control flow (a dynamic-rendering bailout) carries a string digest and must pass through.
    if (typeof error === "object" && error !== null && typeof (error as { digest?: unknown }).digest === "string") {
      throw error;
    }
    return { kind: "unavailable" };
  }
});
