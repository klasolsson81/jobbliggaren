"use client";

import { useSyncExternalStore } from "react";

/**
 * #2366 — the name of the one filtered employer, from the result rows to the chip panel. The rows
 * are inside the results Suspense and the panel is outside it, so the two share no client parent;
 * this is `total-count-store.ts`'s shape for the same reason.
 *
 * The entry carries the org.nr it names, and the panel reads it only for that org.nr, so a name
 * from an earlier search never labels another employer. It lives in this module's memory only and
 * is never written to storage. Publishing happens in an effect, never during render, and the
 * server snapshot is always `undefined`: module state on the server is shared by every request.
 */
export interface SoleEmployerName {
  readonly orgNr: string;
  readonly name: string;
}

let current: SoleEmployerName | null = null;
const listeners = new Set<() => void>();

export function publishSoleEmployerName(entry: SoleEmployerName): void {
  if (current?.orgNr === entry.orgNr && current.name === entry.name) return;
  current = entry;
  for (const listener of listeners) listener();
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

function getSnapshot(): SoleEmployerName | null {
  return current;
}

function getServerSnapshot(): SoleEmployerName | null {
  return null;
}

/** The published name of `orgNr`, or `undefined` when none was published for it. */
export function useSoleEmployerName(orgNr: string | undefined): string | undefined {
  const entry = useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);
  return orgNr !== undefined && entry?.orgNr === orgNr ? entry.name : undefined;
}

// Tests only — resets module state between cases.
export function resetSoleEmployerNameForTest(): void {
  current = null;
  listeners.clear();
}
