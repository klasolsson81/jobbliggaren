import type { EdgeLogVerdict, EdgeLogVerdicts } from "@/test/edge-log-pin";
import { EDGE_LOG_VERDICT as JOBB } from "./edge-log-verdicts";

/**
 * The edge-log verdict for every query key the open junior list, `/junior`, puts on a request line (#2297): its
 * addresses (`juniorItHref`) and its GET form's fields. The axes, `distans` and `sortBy` carry the values `/jobb`
 * carries under the same names (`job-ad-url-contract`), so they take `/jobb`'s verdicts, the same objects, and a
 * change there is a change here. `sida` is the public lists' own page key.
 *
 * Not one of `app-surface-coverage.test.ts`'s surfaces: every name here but `sida` is judged there through `/jobb`,
 * and `sida` is kept, so it puts nothing on the pin's array.
 */
export const EDGE_LOG_VERDICT: EdgeLogVerdicts = {
  occupationGroup: asOnJobb("occupationGroup"),
  region: asOnJobb("region"),
  municipality: asOnJobb("municipality"),
  employmentType: asOnJobb("employmentType"),
  worktimeExtent: asOnJobb("worktimeExtent"),
  distans: asOnJobb("distans"),
  sortBy: asOnJobb("sortBy"),
  sida: {
    verdict: "kept",
    reason: "A page ordinal, the same class as /jobb's page. It carries no user content.",
  },
};

function asOnJobb(key: string): EdgeLogVerdict {
  const verdict = JOBB[key];
  if (verdict === undefined) throw new Error(`/jobb's edge-log verdicts judge no "${key}"`);
  return verdict;
}
