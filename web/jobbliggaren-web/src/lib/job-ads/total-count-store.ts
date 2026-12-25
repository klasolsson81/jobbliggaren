"use client";

import { useSyncExternalStore } from "react";

/**
 * Fas E2c (CTO VAL 2) — the list answer's totalCount, shared between two parts of the page:
 * `TotalCountPublisher`, inside the results' Suspense boundary, publishes it, and the filter
 * popovers' "Visa N annonser", in the hero outside it, reads it. The number is PagedResult.TotalCount:
 * no extra request, and never a sum of facet counts.
 *
 * `null` = no number to show: nothing published yet, the last list answered with an error or a rate
 * limit, or the user has left the page (`jobb-navigation.tsx` clears it). The button then reads "Visa
 * annonser".
 */
let currentTotalCount: number | null = null;
const listeners = new Set<() => void>();

export function publishTotalCount(totalCount: number | null): void {
  if (currentTotalCount === totalCount) return;
  currentTotalCount = totalCount;
  for (const listener of listeners) listener();
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

function getSnapshot(): number | null {
  return currentTotalCount;
}

// Server-snapshot: hero-ön SSR:as innan något list-svar publicerats.
function getServerSnapshot(): number | null {
  return null;
}

export function useTotalCount(): number | null {
  return useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);
}

// Endast för tester — återställer modul-state mellan fall.
export function resetTotalCountForTest(): void {
  currentTotalCount = null;
  listeners.clear();
}
