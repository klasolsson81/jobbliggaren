"use client";

// "use client": the select shows the form's chosen value, which follows the view, Back and Forward included.

import type { ReactNode } from "react";
import { usePublicFilterChoice } from "@/components/job-ads/public-job-ad-filter-form";
import type { FilterAxis } from "@/lib/job-ads/job-ad-url-contract";

/** One select of a public list's filters (#2297): an axis, or `/junior`'s order. The server renders its options. */
export function PublicJobAdFilterSelect({
  id,
  name,
  children,
}: {
  id: string;
  name: FilterAxis | "sortBy";
  children: ReactNode;
}) {
  const { chosen, choose } = usePublicFilterChoice();
  return (
    <select
      id={id}
      name={name}
      className="jp-sortfield__select"
      value={name === "sortBy" ? (chosen.sortBy ?? "") : (chosen[name] ?? "")}
      onChange={(event) => choose(event.currentTarget)}
    >
      {children}
    </select>
  );
}
