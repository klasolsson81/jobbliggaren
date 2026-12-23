import "server-only";
import { createHash } from "node:crypto";
import type { ApiResult } from "@/lib/dto/_helpers";
import type { ListCompanyWatchCriteriaResult } from "@/lib/dto/company-criteria";

/**
 * ADR 0209 — one session's list of Branschbevakningar, kept in this process for at most a minute, so a
 * page that is only visited again does not spend a token of the list's own rate limit (#1705).
 *
 * - **Memory only, never Next's Data Cache.** That one writes the body to disk and leaves it there; the
 *   list carries the user's own labels and match counts.
 * - **Keyed by session**, hashed so the map holds no bearer. Pages validate the session on every request
 *   before they read, so a revoked session never reaches a kept list.
 * - **The writers drop it** ({@link forgetCriteriaList}): the criteria writes and the match preferences,
 *   which are all a session can do to change a row. The rest (new ads, another device) waits out the minute.
 */
type CriteriaListResult = ApiResult<ListCompanyWatchCriteriaResult>;

type Entry = {
  readonly result: Promise<CriteriaListResult>;
  readonly expiry: ReturnType<typeof setTimeout>;
};

export const CRITERIA_LIST_TTL_MS = 60_000;

/** A full list with every code chosen is a few hundred kB, and the container has 640 MB. */
export const CRITERIA_LIST_MAX_SESSIONS = 100;

// On globalThis because a page and a Server Action may be bundled with a module instance each, and a
// write must drop what the page kept.
const STORE = Symbol.for("jobbliggaren.criteria-list-memo");
const holder = globalThis as typeof globalThis & { [STORE]?: Map<string, Entry> };
const kept: Map<string, Entry> = (holder[STORE] ??= new Map());

function keyOf(sessionId: string): string {
  return createHash("sha256").update(sessionId).digest("base64");
}

function drop(key: string, entry: Entry | undefined): void {
  if (entry === undefined || kept.get(key) !== entry) return;
  clearTimeout(entry.expiry);
  kept.delete(key);
}

/** A row that is not counted yet gets its numbers within a minute, so the next visit must ask again. */
function isKeepable(result: CriteriaListResult): boolean {
  return (
    result.kind === "ok" &&
    result.data.every((row) => !row.ads.notMaterialised && !row.matching.notMaterialised)
  );
}

/**
 * Returns the kept list, or runs `read` and keeps its answer. The promise is what is kept, so requests
 * that overlap share one read, and a read that was under way when the list was dropped is never kept.
 */
export async function rememberCriteriaList(
  sessionId: string,
  read: () => Promise<CriteriaListResult>,
): Promise<CriteriaListResult> {
  const key = keyOf(sessionId);
  const existing = kept.get(key);
  if (existing !== undefined) return existing.result;

  const oldest = kept.size >= CRITERIA_LIST_MAX_SESSIONS ? kept.keys().next().value : undefined;
  if (oldest !== undefined) drop(oldest, kept.get(oldest));

  const expiry = setTimeout(() => drop(key, entry), CRITERIA_LIST_TTL_MS);
  expiry.unref();
  const entry: Entry = { result: read(), expiry };
  kept.set(key, entry);

  try {
    const result = await entry.result;
    if (!isKeepable(result)) drop(key, entry);
    return result;
  } catch (error) {
    drop(key, entry);
    throw error;
  }
}

/** Call after every write that can change a row, whatever its answer: a lost response may be a done write. */
export function forgetCriteriaList(sessionId: string): void {
  const key = keyOf(sessionId);
  drop(key, kept.get(key));
}
