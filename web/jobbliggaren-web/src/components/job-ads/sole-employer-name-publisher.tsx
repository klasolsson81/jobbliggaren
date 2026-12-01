"use client";

// "use client": it publishes to a client-side store from an effect.

import { useEffect } from "react";
import { publishSoleEmployerName } from "@/lib/job-ads/sole-employer-name-store";

/** #2366 — renders nothing; hands the results' sole-employer name to the chip panel. */
export function SoleEmployerNamePublisher({ orgNr, name }: { orgNr: string; name: string }) {
  useEffect(() => {
    publishSoleEmployerName({ orgNr, name });
  }, [orgNr, name]);
  return null;
}
