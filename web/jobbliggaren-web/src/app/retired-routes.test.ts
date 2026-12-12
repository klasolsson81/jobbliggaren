import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, relative, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import {
  API_ROUTE,
  LOGIN_LINK_ROUTE,
  LOGIN_LINK_ROUTE_HEADERS,
  OAUTH_CALLBACK_ROUTE,
  OAUTH_CALLBACK_ROUTE_HEADERS,
  OAUTH_START_ROUTE,
  OAUTH_START_ROUTE_HEADERS,
  buildApiRouteHeaders,
} from "@/lib/security/security-headers";
import nextConfig from "../../next.config";

/**
 * A retired route survives as a permanent (308) redirect: a shim for bookmarks and mail already sent,
 * never a routing layer. So for each one the redirect exists, no route directory is left to shadow
 * it, and nothing in `src/` still points at it, in code or in a comment: a producer would cost a round
 * trip and show the user a URL that is not where they land.
 */
const APP = resolve(dirname(fileURLToPath(import.meta.url)));
const SRC = resolve(APP, "..");

interface RetiredRoute {
  /** The retired path, as its redirect's `source`. */
  path: string;
  destination: string;
  /** Whether the paths below it redirect too (a route that had sub-pages or was linked with one). */
  withSubpaths: boolean;
}

const RETIRED: RetiredRoute[] = [
  // ADR 0142: one page logs in and creates an account.
  { path: "/registrera", destination: "/logga-in", withSubpaths: false },
  // #1740 (ADR 0142 D7): Mina sidor replaces Inställningar. Permanent, with no removal trigger: until
  // #1740 the notification mails' withdrawal link (GDPR Art. 7(3)) pointed here, and no measurement can
  // show that no inbox still holds one.
  { path: "/installningar", destination: "/mina-sidor", withSubpaths: true },
  // ADR 0057 pointed it at /installningar; it now goes straight to where that went.
  { path: "/mig", destination: "/mina-sidor", withSubpaths: true },
];

function sourceFiles(dir: string, acc: string[] = []): string[] {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) {
      sourceFiles(full, acc);
    } else if (/\.(tsx?|css)$/.test(entry.name) && !/\.(test|spec)\.tsx?$/.test(entry.name)) {
      acc.push(full);
    }
  }
  return acc;
}

function directoryNames(dir: string, acc: string[] = []): string[] {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.isDirectory()) {
      acc.push(entry.name);
      directoryNames(join(dir, entry.name), acc);
    }
  }
  return acc;
}

/** The URL of every `page.tsx` under `dir`. Route groups add no segment; slots and private folders serve none. */
function servedRoutes(dir: string, segments: string[] = [], acc: string[] = []): string[] {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.isDirectory()) {
      if (entry.name.startsWith("@") || entry.name.startsWith("_")) continue;
      const next = entry.name.startsWith("(") ? segments : [...segments, entry.name];
      servedRoutes(join(dir, entry.name), next, acc);
    } else if (entry.name === "page.tsx") {
      acc.push("/" + segments.join("/"));
    }
  }
  return acc;
}

/** The path as a whole segment: `/mig` must not match `/migrate`, nor `/mig-x`. */
function producerPattern(path: string): RegExp {
  return new RegExp(`${path.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}(?![\\w-])`);
}

describe.each(RETIRED)("the retired route $path", ({ path, destination, withSubpaths }) => {
  it(`answers 308 to ${destination}`, async () => {
    const redirects = await nextConfig.redirects!();

    expect(redirects).toContainEqual({ source: path, destination, permanent: true });
    if (withSubpaths) {
      expect(redirects).toContainEqual({
        source: `${path}/:path*`,
        destination: `${destination}/:path*`,
        permanent: true,
      });
    }
  });

  it("has no route directory left to shadow the redirect, and a page serves the destination", () => {
    expect(directoryNames(APP)).not.toContain(path.slice(1));
    expect(servedRoutes(APP)).toContain(destination);
  });

  it("has no producer left in src/, in code or in a comment", () => {
    const files = sourceFiles(SRC);
    // A scan that read nothing would pass over zero files.
    expect(files.length).toBeGreaterThan(100);

    const pattern = producerPattern(path);
    const offenders = files
      .filter((file) => pattern.test(readFileSync(file, "utf8")))
      .map((file) => relative(SRC, file).split(sep).join("/"));

    expect(offenders).toEqual([]);
  });
});

/**
 * A deleted token route answers 404 and is NOT redirected (ADR 0142 part 5a). Its mails carried the
 * account's id (`uid`) and a token in the query, and a Next redirect keeps the query string, so a
 * 308 would republish both onto the destination's URL, into history and a same-origin Referer, for no
 * function. `/glomt-losenord` carried no query and follows the same rule so there is one rule.
 */
const DELETED = ["/glomt-losenord", "/aterstall-losenord", "/bekrafta-konto"];

describe.each(DELETED)("the deleted password route %s", (path) => {
  it("has no redirect, so it answers 404", async () => {
    const redirects = await nextConfig.redirects!();

    const matching = redirects.filter(
      (redirect) => redirect.source === path || redirect.source.startsWith(`${path}/`),
    );

    expect(matching).toEqual([]);
  });

  it("has no route directory", () => {
    expect(directoryNames(APP)).not.toContain(path.slice(1));
  });

  it("has no producer left in src/, in code or in a comment", () => {
    const files = sourceFiles(SRC);
    expect(files.length).toBeGreaterThan(100);

    const pattern = producerPattern(path);
    const offenders = files
      .filter((file) => pattern.test(readFileSync(file, "utf8")))
      .map((file) => relative(SRC, file).split(sep).join("/"));

    expect(offenders).toEqual([]);
  });
});

describe("the redirects", () => {
  it("never land on another redirect: a shim is not answered by a shim", async () => {
    const redirects = await nextConfig.redirects!();
    const sources = new Set(redirects.map((redirect) => redirect.source));

    const chained = redirects.filter((redirect) => sources.has(redirect.destination));

    expect(chained).toEqual([]);
  });

  it("see a segment only as a whole: the producer scan is not blind, and not over-eager", () => {
    const pattern = producerPattern("/mig");

    expect(pattern.test('href="/mig"')).toBe(true);
    expect(pattern.test("/mig/profil")).toBe(true);
    expect(pattern.test("/migrations")).toBe(false);
    expect(pattern.test("/mig-x")).toBe(false);
  });
});

describe("the route entries after the global block in next.config", () => {
  it("come AFTER the global block, because the later entry is the one served for a shared key", async () => {
    const entries = await nextConfig.headers!();
    const sources = entries.map((entry) => entry.source);

    expect(sources).toEqual(["/(.*)", API_ROUTE, LOGIN_LINK_ROUTE, OAUTH_CALLBACK_ROUTE, OAUTH_START_ROUTE]);
    // The static /api/* CSP (ADR 0163) sits before the two OAuth entries, which live under /api/ and
    // set other keys: they merge, they do not compete.
    expect(entries[1]!.headers).toEqual(buildApiRouteHeaders(false).map((header) => ({ ...header })));
    expect(entries[2]!.headers).toEqual(LOGIN_LINK_ROUTE_HEADERS.map((header) => ({ ...header })));
    expect(entries[3]!.headers).toEqual(OAUTH_CALLBACK_ROUTE_HEADERS.map((header) => ({ ...header })));
    expect(entries[4]!.headers).toEqual(OAUTH_START_ROUTE_HEADERS.map((header) => ({ ...header })));
  });
});
