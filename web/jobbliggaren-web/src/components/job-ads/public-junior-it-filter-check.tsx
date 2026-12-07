"use client";

// "use client": the box shows the form's chosen state, which follows the view, Back and Forward included.

import { useJuniorItFilterChoice } from "@/components/job-ads/public-junior-it-filter-form";
import { DISTANS_ON_VALUE, DISTANS_PARAM } from "@/lib/job-ads/job-ad-url-contract";

/** The distans box of `/junior`'s filters (#2297). */
export function PublicJuniorItFilterCheck() {
  const { chosen, choose } = useJuniorItFilterChoice();
  return (
    <input
      type="checkbox"
      name={DISTANS_PARAM}
      value={DISTANS_ON_VALUE}
      checked={chosen.remote}
      onChange={(event) => choose(event.currentTarget)}
    />
  );
}
