import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import enPublicJob from "../../../messages/en/publicjob.json";
import svPublicJob from "../../../messages/sv/publicjob.json";

/**
 * Fitness functions for the anonymous job-ad surface's route group (ADR 0165, ADR 0176): the public job page and its
 * states, the public lists, and the page of job market figures (#2485). Derived from the filesystem.
 *
 * What these protect is what a Server Component page cannot recover once it has started to stream: a
 * `loading.tsx` or a Suspense boundary above a `notFound()` or a thrown error commits a 200 first, so the
 * 404 and the 5xx become a 200 with a noindex tag, and an outage reads to a crawler as a page that is
 * simply there (Next streaming guide, "Status codes"). And what keeps the page per-request: ISR or a
 * static render would hand out a copy of an ad after its erasure (ADR 0160 D6, D9.4).
 */
const GROUP = resolve(dirname(fileURLToPath(import.meta.url)));
const SRC = resolve(GROUP, "..", "..");
const toPosix = (p: string) => p.split(sep).join("/");
const isTestFile = (name: string) => /\.(test|spec)\.(ts|tsx)$/.test(name);

function files(dir: string, acc: string[] = []): string[] {
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) files(full, acc);
    else acc.push(full);
  }
  return acc;
}

const groupFiles = files(GROUP).filter((f) => !isTestFile(f));
const groupSources = groupFiles.filter((f) => /\.(ts|tsx)$/.test(f));
const read = (file: string) => readFileSync(file, "utf8");

/** Everything that decides what the public page shows or reads, beyond the group itself. */
const PUBLIC_SURFACE = [
  ...groupSources,
  resolve(SRC, "components/job-ads/public-job-ad.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-catalogue.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-list.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-requirements.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-filter-check.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-filter-form.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-filter-select.tsx"),
  resolve(SRC, "components/job-ads/public-job-ad-filters.tsx"),
  resolve(SRC, "components/job-ads/public-junior-it-list.tsx"),
  resolve(SRC, "components/job-ads/public-list-about.tsx"),
  resolve(SRC, "components/job-ads/strip-bounce-marker.tsx"),
  resolve(SRC, "components/insights/job-market-insights-view.tsx"),
  resolve(SRC, "components/insights/occupation-list.tsx"),
  resolve(SRC, "components/insights/week-chart.tsx"),
  resolve(SRC, "lib/api/job-market-insights.ts"),
  resolve(SRC, "lib/insights/insights-csv-response.ts"),
  resolve(SRC, "lib/insights/insights-dataset-json-ld.ts"),
  resolve(SRC, "lib/insights/insights-urls.ts"),
  resolve(SRC, "lib/api/public-job-ad.ts"),
  resolve(SRC, "lib/api/public-job-ad-catalogue.ts"),
  resolve(SRC, "lib/api/public-job-ad-probe.ts"),
  resolve(SRC, "lib/api/public-job-ad-related.ts"),
  resolve(SRC, "lib/api/public-junior-it-job-ads.ts"),
  resolve(SRC, "lib/auth/public-job-ad-route.ts"),
  resolve(SRC, "lib/auth/junior-it-signed-in-route.ts"),
  resolve(SRC, "lib/job-ads/job-posting-json-ld.ts"),
  resolve(SRC, "lib/job-ads/catalogue-page-param.ts"),
  resolve(SRC, "lib/job-ads/job-ad-url-contract.ts"),
  resolve(SRC, "lib/job-ads/public-catalogue-url.ts"),
  resolve(SRC, "lib/job-ads/public-list-query.ts"),
  resolve(SRC, "lib/job-ads/public-filter-lists.ts"),
  resolve(SRC, "lib/job-ads/junior-it-params.ts"),
  resolve(SRC, "lib/job-ads/junior-it-handover.ts"),
];

describe("(public-job) route group", () => {
  it("finds the group's pages (the derivation is not vacuous)", () => {
    const pages = groupFiles.map((f) => toPosix(relative(GROUP, f))).filter((f) => f.endsWith("/page.tsx"));
    expect(pages.sort()).toEqual([
      "insikter/page.tsx",
      "junior/page.tsx",
      "lediga-jobb/page.tsx",
      "publik/borttagen/page.tsx",
      "publik/jobb/[id]/page.tsx",
      "publik/overbelastad/page.tsx",
    ]);
  });

  it("has no loading.tsx anywhere: a Suspense fallback commits 200 before the status can be settled", () => {
    expect(groupFiles.filter((f) => /(^|[\\/])loading\.(tsx|ts|jsx|js)$/.test(f))).toEqual([]);
  });

  it("uses no Suspense boundary of its own above the ad", () => {
    expect(PUBLIC_SURFACE.filter((f) => /<Suspense\b|from "react".*\bSuspense\b/.test(read(f)))).toEqual([]);
  });

  it("never renders ad text as HTML; the JobPosting and Dataset blocks go through JsonLdScript alone (ADR 0171)", () => {
    expect(PUBLIC_SURFACE.filter((f) => read(f).includes("dangerouslySetInnerHTML"))).toEqual([]);
    const withJsonLd = PUBLIC_SURFACE.filter((f) => /ld\+json|JsonLdScript/.test(read(f))).map((f) => toPosix(relative(SRC, f)));
    expect(withJsonLd).toEqual([
      "components/job-ads/public-job-ad.tsx",
      "components/insights/job-market-insights-view.tsx",
    ]);
    for (const file of withJsonLd) {
      expect(read(resolve(SRC, file)), file).toMatch(/import \{ JsonLdScript \} from "@\/components\/seo\/json-ld-script"/);
    }
  });

  it("builds the JobPosting from the DTO alone: no clock, no status, no fetch, no request state (ADR 0171)", () => {
    const mapper = read(resolve(SRC, "lib/job-ads/job-posting-json-ld.ts"))
      .replace(/\/\*[\s\S]*?\*\//g, "")
      .replace(/^\s*\/\/.*$/gm, "");
    expect(mapper).not.toMatch(/Date\.now\(|new Date\(\)|fetch\(|headers\(|cookies\(|\bstatus\b|expiresAt\s*[<>]/);
  });

  it("is rendered per request: no ISR, no static params, no force-static, no fetch revalidation", () => {
    const offenders = PUBLIC_SURFACE.filter((f) =>
      /export const (revalidate|dynamic)\b|generateStaticParams|revalidate\s*:|next:\s*\{|force-cache|export const dynamicParams/.test(
        read(f).replace(/\/\*[\s\S]*?\*\//g, "").replace(/^\s*\/\/.*$/gm, "")
      )
    );
    expect(offenders.map((f) => toPosix(relative(SRC, f)))).toEqual([]);
  });

  it("reads the API through its own cached readers and nowhere else", () => {
    const readers = PUBLIC_SURFACE.filter((f) => /\/api\/v1\/public\/job-ads/.test(read(f))).map((f) => toPosix(relative(SRC, f)));
    expect(readers.sort()).toEqual([
      "lib/api/public-job-ad-catalogue.ts",
      "lib/api/public-job-ad-probe.ts",
      "lib/api/public-job-ad-related.ts",
      "lib/api/public-job-ad.ts",
      "lib/api/public-junior-it-job-ads.ts",
    ]);
  });

  it("creates nothing below /lediga-jobb: no segment, no slug, no place (stage-A constraint 1)", () => {
    const below = groupFiles
      .map((f) => toPosix(relative(GROUP, f)))
      .filter((f) => f.startsWith("lediga-jobb/") && f.split("/").length > 2);
    expect(below).toEqual([]);
  });

  it("lets no catalogue link prefetch and renders each row as a plain anchor (ADR 0176 F10)", () => {
    const list = read(resolve(SRC, "components/job-ads/public-job-ad-list.tsx"));
    expect(list).not.toMatch(/from "next\/link"/);
    const catalogue = read(resolve(SRC, "components/job-ads/public-job-ad-catalogue.tsx"));
    expect(catalogue).toMatch(/prefetch=\{false\}/);
    const segmentNotFound = read(resolve(GROUP, "lediga-jobb/not-found.tsx"));
    expect(segmentNotFound).not.toMatch(/from "next\/link"/);
    expect(segmentNotFound).not.toMatch(/getPublicJobAdCatalogue|fetch\(/);
  });

  it("indexes only the junior list's default view while its floor holds; plain anchors on its rows, no prefetch (ADR 0186, ADR 0166)", () => {
    const page = read(resolve(GROUP, "junior/page.tsx"));
    expect(page).toMatch(/isIndexableJuniorItView\(params\.query\) && result\.page\.floorHolds \? publicJuniorUrl\(\) : null/);
    expect(page).toMatch(/robots: \{ index: canonical !== null, follow: true \}/);
    expect(page).toMatch(/robots: \{ index: false, follow: true \}/);
    expect(page).not.toMatch(/index: true/);
    const rows = read(resolve(SRC, "components/job-ads/public-job-ad-list.tsx"));
    expect(rows).not.toMatch(/from "next\/link"/);
    const list = read(resolve(SRC, "components/job-ads/public-junior-it-list.tsx"));
    expect(list).toMatch(/prefetch=\{false\}/);
    for (const file of [
      list,
      page,
      rows,
      read(resolve(SRC, "components/job-ads/public-job-ad-filters.tsx")),
      read(resolve(GROUP, "junior/not-found.tsx")),
      read(resolve(SRC, "lib/api/public-junior-it-job-ads.ts")),
    ]) {
      expect(file).not.toMatch(/cookies\(|getSession|auth\(|getCurrentUser/);
    }
    const segmentNotFound = read(resolve(GROUP, "junior/not-found.tsx"));
    expect(segmentNotFound).not.toMatch(/from "next\/link"/);
    expect(segmentNotFound).not.toMatch(/getPublicJuniorItJobAds|fetch\(/);
  });

  it("renders the job market figures on the server alone, with plain anchors (#2485)", () => {
    for (const file of ["job-market-insights-view.tsx", "occupation-list.tsx", "week-chart.tsx"]) {
      expect(read(resolve(SRC, "components/insights", file)), file).not.toMatch(/["']use client["']|from "next\/link"/);
    }
  });

  it("renders the requirement quotes on the server alone: no client component, no toggle and no link (ADR 0214)", () => {
    expect(read(resolve(SRC, "components/job-ads/public-job-ad-requirements.tsx"))).not.toMatch(
      /["']use client["']|<details|<a\s|from "next\/link"|InformationLink|\buse(State|Effect)\b/
    );
  });

  it("logs nothing on the page's own path: no console call carries an ad's title, company or description", () => {
    const withConsole = PUBLIC_SURFACE.filter((f) => /console\.(log|info|warn|error|debug)/.test(read(f)));
    expect(withConsole.map((f) => toPosix(relative(SRC, f)))).toEqual([]);
  });

  it("gives the 410 page no way to know which ad it answers for", () => {
    const gone = read(resolve(GROUP, "publik/borttagen/page.tsx"));
    expect(gone).not.toMatch(/params|getPublicJobAd|searchParams|headers\(|cookies\(/);
  });
});

/**
 * The route group's import graph, walked from its own modules through every runtime import into `src/` (#2297, D12;
 * security-auditor's m1 on the plan). A public list that reaches a session, a Server Action, a cookie read or the
 * recent-search capture can start reading or writing per visitor without any of the group's own files changing, so
 * the walk follows what the group runs, not only what it names. A type-only import runs nothing and is not followed.
 *
 * One Server Action is reached on purpose: the locale switcher's, which writes the locale cookie and nothing else. It
 * is allowed by its exact path, and its content is pinned below.
 */
const LOCALE_ACTION = resolve(SRC, "i18n/set-locale-action.ts");
const FORWARDED_HEADERS = resolve(SRC, "lib/http/forwarded-headers.ts");
const IMPORT =
  /\b(?:import|export)\s+(type\s+)?((?:[^;'"])*?)\s*from\s*["']([^"']+)["']|\bimport\s*\(?\s*["']([^"']+)["']/g;
const withoutComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, "").replace(/^\s*\/\/.*$/gm, "");

interface ImportEdge {
  readonly specifier: string;
  readonly clause: string;
  readonly typeOnly: boolean;
}

function importsOf(source: string): ImportEdge[] {
  return [...withoutComments(source).matchAll(IMPORT)].map((match) => ({
    specifier: match[3] ?? match[4]!,
    clause: match[2] ?? "",
    typeOnly: match[1] !== undefined,
  }));
}

function resolveModule(from: string, specifier: string): string | null {
  const base = specifier.startsWith("@/")
    ? resolve(SRC, specifier.slice(2))
    : specifier.startsWith(".")
      ? resolve(dirname(from), specifier)
      : null;
  if (base === null) return null;
  const found = [base, `${base}.ts`, `${base}.tsx`, join(base, "index.ts"), join(base, "index.tsx")].find(
    (candidate) => existsSync(candidate) && statSync(candidate).isFile()
  );
  return found !== undefined && /\.(ts|tsx)$/.test(found) && !isTestFile(found) ? found : null;
}

function walk(entries: readonly string[]): Map<string, ImportEdge[]> {
  const reached = new Map<string, ImportEdge[]>();
  const queue = [...entries];
  while (queue.length > 0) {
    const file = queue.pop()!;
    if (reached.has(file)) continue;
    const edges = importsOf(read(file));
    reached.set(file, edges);
    for (const edge of edges) {
      if (edge.typeOnly) continue;
      const target = resolveModule(file, edge.specifier);
      if (target !== null) queue.push(target);
    }
  }
  return reached;
}

const namesFrom = (edges: readonly ImportEdge[], specifier: string) =>
  edges
    .filter((edge) => edge.specifier === specifier && !edge.typeOnly)
    .flatMap((edge) => edge.clause.replace(/[{}]/g, " ").split(/[\s,]+/))
    .filter((name) => name !== "" && name !== "type");

describe("(public-job) import graph", () => {
  const entries = groupSources;
  const graph = walk(entries);
  const reached = [...graph.keys()];
  const named = (files: readonly string[]) => files.map((f) => toPosix(relative(SRC, f))).sort();

  it("starts from the group's own modules and reaches the public lists' modules (the walk is not vacuous)", () => {
    expect(entries.length).toBeGreaterThan(0);
    expect(named(entries)).toEqual(named(groupSources));
    for (const entry of [
      "components/job-ads/public-job-ad-filters.tsx",
      "lib/job-ads/junior-it-params.ts",
      "lib/job-ads/job-ad-url-contract.ts",
      "lib/api/public-junior-it-job-ads.ts",
      "lib/api/public-job-ad-catalogue.ts",
    ]) {
      expect(named(reached), entry).toContain(entry);
    }
  });

  it("reaches no Server Action but the locale switcher's", () => {
    const actions = reached.filter((f) => /["']use server["']/.test(withoutComments(read(f))));
    expect(named(actions)).toEqual(named([LOCALE_ACTION]));
  });

  it("reaches no session, no authenticated fetch and no recent-search capture", () => {
    expect(named(reached.filter((f) => /\b(authedFetch|getSession)\b/.test(withoutComments(read(f)))))).toEqual([]);
    expect(named(reached.filter((f) => /[\\/]lib[\\/]auth[\\/]session/.test(f)))).toEqual([]);
    expect(named(reached.filter((f) => /recent-search/.test(f)))).toEqual([]);
  });

  it("reads no cookie, and the request's headers only through the forwarding relay", () => {
    const cookieReaders = reached.filter((f) => namesFrom(graph.get(f)!, "next/headers").includes("cookies"));
    expect(named(cookieReaders)).toEqual(named([LOCALE_ACTION]));
    const headerReaders = reached.filter((f) => namesFrom(graph.get(f)!, "next/headers").includes("headers"));
    expect(named(headerReaders)).toEqual(named([FORWARDED_HEADERS]));
  });

  it("pins the locale action to writing the locale cookie and nothing else", () => {
    const action = withoutComments(read(LOCALE_ACTION));
    expect([...action.matchAll(/export\s+(?:async\s+)?(?:function|const)\s+(\w+)/g)].map((m) => m[1])).toEqual([
      "setLocaleAction",
    ]);
    expect(action).toMatch(/if \(!isLocale\(next\)\) \{\s*return;\s*\}\s*const cookieStore = await cookies\(\);/);
    expect(action).toMatch(/cookieStore\.set\(LOCALE_COOKIE, next,/);
    expect(action).toMatch(/httpOnly: true,/);
    expect(action).toMatch(/secure: true,/);
    expect(action).toMatch(/sameSite: "lax",/);
    expect(action).not.toMatch(/\.get\(|\.getAll\(|\.delete\(|fetch\(|authedFetch|getSession|headers\(/);
  });
});

describe("publicjob messages", () => {
  const leaves = (node: unknown, prefix = ""): string[] =>
    node !== null && typeof node === "object"
      ? Object.entries(node).flatMap(([k, v]) => leaves(v, prefix ? `${prefix}.${k}` : k))
      : [prefix];

  it("have the same keys in Swedish and English and no empty value", () => {
    expect(leaves(enPublicJob).sort()).toEqual(leaves(svPublicJob).sort());
    for (const catalogue of [svPublicJob, enPublicJob]) {
      expect(JSON.stringify(catalogue)).not.toMatch(/:\s*""/);
    }
  });
});
