"use client";

// "use client": it publishes to a client-side store from an effect.

import { useEffect } from "react";
import { publishTotalCount } from "@/lib/job-ads/total-count-store";

/**
 * Renders nothing; hands the results' total to the filter popovers' "Visa N annonser". `null` when the
 * results have no total to give (an error, a rate limit), so the button never repeats the last search's.
 */
export function TotalCountPublisher({ totalCount }: { totalCount: number | null }) {
  useEffect(() => {
    publishTotalCount(totalCount);
  }, [totalCount]);
  return null;
}
