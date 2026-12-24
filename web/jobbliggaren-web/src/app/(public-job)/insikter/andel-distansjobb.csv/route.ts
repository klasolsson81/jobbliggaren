import { insightsCsvResponse } from "@/lib/insights/insights-csv-response";

/** The CSV behind "Andel distansjobb" on `/insikter` (#2485), read per request. */
export function GET(request: Request): Promise<Response> {
  return insightsCsvResponse("remote-share-by-week", request);
}
