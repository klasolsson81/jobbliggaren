import { insightsCsvResponse } from "@/lib/insights/insights-csv-response";

/** The CSV behind "Nya annonser per län" on `/insikter` (#2485), read per request. */
export function GET(request: Request): Promise<Response> {
  return insightsCsvResponse("new-ads-by-region-and-week", request);
}
