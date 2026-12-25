import { Server, type IncomingMessage, type ServerResponse } from "node:http";

/**
 * What the fixture backend (`servers.ts`, same process) answers for /jobb's list, `GET /api/v1/job-ads`: slowly, with an
 * error, or as a list of any length. The harness answers that route at once and always with every ad, so a loading
 * list, an empty one and a page past the last cannot be reached through its settings.
 */
export interface ListAnswers {
  /** How long the list waits before it answers. */
  delayMs: number;
  /** How long the reads about the list's ads (their tags, saved and applied) wait before they answer. */
  tagsDelayMs: number;
  /** Answer 500, or 429 with a wait. */
  fail: false | 500 | 429;
  /** The list's total. Past its last page the answer has no ads, as the API's. Null leaves the answer to the harness. */
  total: (() => number) | null;
  /** The page numbers asked for, in order. */
  readonly pages: number[];
  reset(): void;
  stop(): void;
}

export function interceptList(): ListAnswers {
  const answers: ListAnswers = {
    delayMs: 0,
    tagsDelayMs: 0,
    fail: false,
    total: null,
    pages: [],
    reset() {
      answers.delayMs = 0;
      answers.tagsDelayMs = 0;
      answers.fail = false;
      answers.total = null;
      answers.pages.length = 0;
    },
    stop() {
      Reflect.deleteProperty(Server.prototype, "emit");
    },
  };

  const emit = Server.prototype.emit;
  Object.defineProperty(Server.prototype, "emit", {
    configurable: true,
    value(this: Server, event: string, ...args: unknown[]) {
      const pass = () => Reflect.apply(emit, this, [event, ...args]) as boolean;
      if (event !== "request") return pass();
      const [request, response] = args as [IncomingMessage, ServerResponse];
      const url = new URL(request.url ?? "/", "http://localhost");
      if (request.method === "POST" && url.pathname.startsWith("/api/v1/me/job-ad") && answers.tagsDelayMs > 0) {
        setTimeout(pass, answers.tagsDelayMs);
        return true;
      }
      if (request.method !== "GET" || url.pathname !== "/api/v1/job-ads") return pass();

      const page = Number(url.searchParams.get("page") ?? "1");
      const pageSize = Number(url.searchParams.get("pageSize") ?? "20");
      answers.pages.push(page);
      const { fail, total } = answers;
      setTimeout(() => {
        if (fail !== false) {
          response.writeHead(fail, { "Content-Type": "application/json", ...(fail === 429 && { "Retry-After": "42" }) });
          response.end(JSON.stringify({ status: fail }));
          return;
        }
        const totalCount = total?.() ?? null;
        if (totalCount !== null && (page - 1) * pageSize >= totalCount) {
          response.writeHead(200, { "Content-Type": "application/json" });
          response.end(JSON.stringify({ items: [], totalCount, page, pageSize, isStorableAsRecentSearch: false }));
          return;
        }
        pass();
      }, answers.delayMs);
      return true;
    },
  });
  return answers;
}
