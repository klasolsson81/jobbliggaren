import "server-only";
import { getTranslations } from "next-intl/server";
import { getInsightsCsv } from "@/lib/api/job-market-insights";
import { pickForwardedHeaders } from "@/lib/http/forwarded-headers";
import { INSIGHTS_CSV_FILES, type InsightsFigure } from "./insights-urls";

/**
 * One figure's CSV as a download (#2485): the API's bytes unchanged. `noindex`, so a search lands on the page that
 * explains the figure and not on the file. `figure` is the route file's own and never read from the request. A file that
 * cannot be read is a 503 with `Retry-After` and a line of plain text, because a browser shows its own error page for an
 * empty one.
 */
export async function insightsCsvResponse(figure: InsightsFigure, request: Request): Promise<Response> {
  const result = await getInsightsCsv(figure, pickForwardedHeaders(request.headers));
  const headers = { "Cache-Control": "no-store", "X-Robots-Tag": "noindex" };

  if (result.kind === "unavailable") {
    const t = await getTranslations("insights");
    return new Response(t("csvUnavailable"), {
      status: 503,
      headers: {
        ...headers,
        "Content-Type": "text/plain; charset=utf-8",
        "Retry-After": String(result.retryAfterSeconds),
      },
    });
  }
  return new Response(result.bytes, {
    status: 200,
    headers: {
      ...headers,
      "Content-Type": "text/csv; charset=utf-8",
      "Content-Disposition": `attachment; filename="jobbliggaren-${INSIGHTS_CSV_FILES[figure]}"`,
    },
  });
}
