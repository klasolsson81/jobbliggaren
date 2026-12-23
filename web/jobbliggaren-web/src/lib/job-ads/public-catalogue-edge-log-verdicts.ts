import type { EdgeLogVerdicts } from "@/test/edge-log-pin";
import { EDGE_LOG_VERDICT as JUNIOR } from "./junior-it-edge-log-verdicts";

/**
 * The edge-log verdict for every query key the public catalogue, `/lediga-jobb`, puts on a request line (#2394): its
 * addresses (`publicCatalogueViewHref`) and its GET form's fields. All but `filter` are `/junior`'s keys, with the same
 * values, so they take `/junior`'s verdicts, and through them `/jobb`'s, the same objects.
 */
export const EDGE_LOG_VERDICT: EdgeLogVerdicts = {
  ...Object.fromEntries(Object.entries(JUNIOR).filter(([key]) => key !== "sortBy")),
  filter: {
    verdict: "kept",
    reason: "Says that the filter form was opened. Its one value is `on`, so it carries no user content.",
  },
};
