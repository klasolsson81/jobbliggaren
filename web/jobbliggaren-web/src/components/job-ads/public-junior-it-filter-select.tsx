"use client";

// "use client": the select shows the form's chosen value, which follows the view, Back and Forward included.

import type { ReactNode } from "react";
import { useJuniorItFilterChoice } from "@/components/job-ads/public-junior-it-filter-form";
import type { FilterAxis } from "@/lib/job-ads/job-ad-url-contract";

/** One select of `/junior`'s filters (#2297): an axis, or the order. The server renders its options. */
export function PublicJuniorItFilterSelect({
  id,
  name,
  children,
}: {
  id: string;
  name: FilterAxis | "sortBy";
  children: ReactNode;
}) {
  const { chosen, choose } = useJuniorItFilterChoice();
  return (
    <select
      id={id}
      name={name}
      className="jp-sortfield__select"
      value={name === "sortBy" ? chosen.sortBy : (chosen[name] ?? "")}
      onChange={(event) => choose(event.currentTarget)}
    >
      {children}
    </select>
  );
}
