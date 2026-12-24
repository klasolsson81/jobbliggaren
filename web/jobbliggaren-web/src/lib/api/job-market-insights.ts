import "server-only";
import { cache } from "react";
import { env } from "@/lib/env";
import { parseResponse } from "@/lib/dto/_helpers";
import { jobMarketInsightsSchema, type JobMarketInsights } from "@/lib/dto/job-market-insights";
import { forwardedHeaders } from "@/lib/http/forwarded-headers";
import type { InsightsFigure } from "@/lib/insights/insights-urls";
import { boundedRetryAfter, RETRY_AFTER_DEFAULT_SECONDS } from "@/lib/job-ads/public-job-ad-answer";

const JOB_MARKET_INSIGHTS_TIMEOUT_MS = 5_000;
const ENDPOINT = "/api/v1/insights/job-market";

/** What `/insikter` needs from the API: the figures, or an outage. The page takes no parameter, so nothing is a 404. */
export type JobMarketInsightsResult =
  | { readonly kind: "ok"; readonly insights: JobMarketInsights }
  | { readonly kind: "unavailable" };

/** A figure's CSV, or a wait. An outage never reads as an empty file. */
export type InsightsCsvResult =
  | { readonly kind: "ok"; readonly bytes: ArrayBuffer }
  | { readonly kind: "unavailable"; readonly retryAfterSeconds: number };

/** Next's control flow (a dynamic-rendering bailout) carries a string digest and must pass through. */
function isNextControlFlow(error: unknown): boolean {
  return typeof error === "object" && error !== null && typeof (error as { digest?: unknown }).digest === "string";
}

function read(path: string, headers: Readonly<Record<string, string>>): Promise<Response> {
  return fetch(`${env.BACKEND_URL}${path}`, {
    method: "GET",
    headers: { ...headers },
    cache: "no-store",
    redirect: "manual",
    signal: AbortSignal.timeout(JOB_MARKET_INSIGHTS_TIMEOUT_MS),
  });
}

/**
 * The figures (#2485), once per render: `generateMetadata` and the page share the call. The client address is relayed so
 * the API's per-IP budget sees the visitor. Every answer but a readable 200 is `unavailable`, the API's 503 with nothing
 * computed included.
 */
export const getJobMarketInsights = cache(async (): Promise<JobMarketInsightsResult> => {
  try {
    const res = await read(ENDPOINT, await forwardedHeaders());
    if (!res.ok) {
      await res.body?.cancel();
      return { kind: "unavailable" };
    }
    return { kind: "ok", insights: await parseResponse(res, jobMarketInsightsSchema, `GET ${ENDPOINT}`) };
  } catch (error) {
    if (isNextControlFlow(error)) throw error;
    return { kind: "unavailable" };
  }
});

/**
 * One figure's finished CSV bytes, read whole before anything is answered, so a read that breaks off is a 503 and never
 * half a file. A 429 or 503 keeps the API's wait, bounded; every other failure gets the default wait.
 */
export async function getInsightsCsv(
  figure: InsightsFigure,
  forwarded: Readonly<Record<string, string>>
): Promise<InsightsCsvResult> {
  try {
    const res = await read(`${ENDPOINT}/csv/${figure}`, forwarded);
    if (res.status === 200) return { kind: "ok", bytes: await res.arrayBuffer() };
    await res.body?.cancel();
    const keepsWait = res.status === 429 || res.status === 503;
    return {
      kind: "unavailable",
      retryAfterSeconds: keepsWait ? boundedRetryAfter(res.headers.get("retry-after")) : RETRY_AFTER_DEFAULT_SECONDS,
    };
  } catch (error) {
    if (isNextControlFlow(error)) throw error;
    return { kind: "unavailable", retryAfterSeconds: RETRY_AFTER_DEFAULT_SECONDS };
  }
}
