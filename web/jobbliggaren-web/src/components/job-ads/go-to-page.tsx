"use client";

// "use client": it navigates once it is on screen.

import { useEffect } from "react";
import { usePathname, useRouter } from "next/navigation";
import { useJobbNavigation } from "./jobb-navigation";

/**
 * Renders nothing; leaves for `href`, a page of the search that exists, in place of the one asked for.
 *
 * Not `redirect()`: the page has begun to stream when the total is known, so Next answers it by taking the whole page
 * down, focus included. This leaves the hero standing. It replaces the history entry, so Back does not return here.
 *
 * It waits while a choice of the user's is loading: that choice wins, and Back out of it brings the turn back.
 * It waits under an open ad too: the list is read again there when the user applies, which can take its last page away,
 * and leaving would close the ad. Closing it brings the turn.
 */
export function GoToPage({ href }: { href: string }) {
  const router = useRouter();
  const { isLoading } = useJobbNavigation();
  const onList = usePathname() === "/jobb";
  useEffect(() => {
    if (onList && !isLoading) router.replace(href, { scroll: false });
  }, [href, isLoading, onList, router]);
  return null;
}
