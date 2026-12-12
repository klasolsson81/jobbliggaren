import path from "node:path";
import type { NextConfig } from "next";
import createNextIntlPlugin from "next-intl/plugin";
import {
  API_ROUTE,
  buildApiRouteHeaders,
  buildSecurityHeaders,
  LOGIN_LINK_ROUTE,
  LOGIN_LINK_ROUTE_HEADERS,
  OAUTH_CALLBACK_ROUTE,
  OAUTH_CALLBACK_ROUTE_HEADERS,
  OAUTH_START_ROUTE,
  OAUTH_START_ROUTE_HEADERS,
} from "./src/lib/security/security-headers";
import { pageExtensionsFor } from "./src/lib/admin-preview/gate.cjs";

// next-intl without i18n routing: the plugin wires the request config at
// `src/i18n/request.ts` (locale resolved from the `NEXT_LOCALE` cookie). See ADR 0078.
const withNextIntl = createNextIntlPlugin("./src/i18n/request.ts");

const nextConfig: NextConfig = {
  // Remove the `X-Powered-By: Next.js` fingerprint (information disclosure).
  poweredByHeader: false,

  // The admin preview's compile lock (ADR 0150 D5): `page.preview.tsx` and `layout.preview.tsx`
  // are route files only when ADMIN_PREVIEW_ENABLED is exactly "true" at build time.
  pageExtensions: pageExtensionsFor(process.env),

  // `next dev` prints every Server Action call with its arguments unless this is off, and the
  // arguments carry sign-in and re-authentication codes (security-auditor, #1740 S6).
  logging: {
    serverFunctions: false,
  },

  // Leaving a /mina-sidor section must unmount it, so a re-authentication challenge in flight is
  // dropped (#1740 S1, ADR 0145 D1). Set explicitly: an explicit value wins over both Next's default
  // and its `__NEXT_CACHE_COMPONENTS` override.
  cacheComponents: false,

  // The FE container (#196): emit `.next/standalone` with a self-contained
  // `server.js` and only the traced runtime dependencies, so the image does not
  // ship the whole `node_modules`. The trace root comes from `turbopack.root`
  // below — which is why that pin stopped being cosmetic the moment this landed.
  output: "standalone",

  // #1046: the repo carries two lockfiles (repo root + this app), so Next's root
  // inference walks up and selects the repo root, then warns that it may be wrong.
  // Pin it to this app instead. Restored from the form `63ea6683` removed when it
  // opted out of Turbopack.
  //
  // Two clarifications, both measured rather than assumed. The multi-lockfile warning
  // is NOT Turbopack-specific — `find-root.js` emits it bundler-independently, and the
  // webpack branch points at `outputFileTracingRoot` instead; it simply was not visible
  // while we were on the opt-out path. And this pin is not cosmetic: Next's config
  // resolution also sets `outputFileTracingRoot` from it, so it becomes load-bearing the
  // day `output: "standalone"` lands (TD-106, the FE container that ADR 0050 Beslut 3
  // decides but nothing builds yet).
  turbopack: {
    root: path.resolve(__dirname),
  },

  // #748 (perf-audit epic #737, finding b7): rewrite `radix-ui` barrel imports
  // (`import { Dialog as DialogPrimitive } from "radix-ui"`) to direct per-module
  // imports at compile time. The unified barrel re-exports ~35 @radix-ui/react-*
  // namespaces.
  //
  // The finding that put this here was measured **on the webpack path, 2026-07-10**:
  // despite `sideEffects: false` a route chunk carried Menubar/NavigationMenu/Toast/
  // Slider/ScrollArea that no code imports. The durable reason it stays is bundler-
  // independent: `radix-ui` is absent from Next's default optimizePackageImports list
  // (which ships lucide-react, date-fns, lodash-es …), so nothing prunes the barrel
  // for us either way.
  //
  // #1046 re-measured across the bundler flip and found delivered JS within 45 B per
  // route — the move off webpack did not regress what #748 achieved. Note the shape of
  // that comparison: it was with-option-on-webpack vs with-option-on-Turbopack. Whether
  // Turbopack would prune the barrel *without* the option was not measured, so do not
  // read this as proof the option is still load-bearing.
  experimental: {
    optimizePackageImports: ["radix-ui"],
  },

  // Browser security headers on every response — issue #591 (epic #485).
  // Policy + rationale live in `src/lib/security/security-headers.ts`. The page CSP is NOT here:
  // it carries a per-request nonce and is written by `src/proxy.ts` (ADR 0163). `/api/*` is outside
  // the proxy matcher and gets the static policy below. Env branch resolves once at config
  // load: `next dev` → development, `next build`/`next start` → production.
  async headers() {
    const isDev = process.env.NODE_ENV === "development";
    return [
      {
        source: "/(.*)",
        headers: buildSecurityHeaders(isDev).map((h) => ({ ...h })),
      },
      {
        source: API_ROUTE,
        headers: buildApiRouteHeaders(isDev).map((h) => ({ ...h })),
      },
      // AFTER the global block on purpose: for a key two entries both set, the later entry is
      // the one served, and this route overrides `Referrer-Policy`. Measured, not assumed, in
      // `tests/e2e/security-headers.spec.ts`.
      {
        source: LOGIN_LINK_ROUTE,
        headers: LOGIN_LINK_ROUTE_HEADERS.map((h) => ({ ...h })),
      },
      {
        source: OAUTH_CALLBACK_ROUTE,
        headers: OAUTH_CALLBACK_ROUTE_HEADERS.map((h) => ({ ...h })),
      },
      {
        source: OAUTH_START_ROUTE,
        headers: OAUTH_START_ROUTE_HEADERS.map((h) => ({ ...h })),
      },
    ];
  },

  // Retired routes, each a permanent (308, method-preserving) shim for bookmarks and mail already
  // sent, never a routing layer: nothing in `src/` points at them (`retired-routes.test.ts`).
  // `/registrera` → `/logga-in` (ADR 0142): one page logs in and creates an account.
  // `/installningar` → `/mina-sidor` (#1740, ADR 0142 D7), and `/mig`, which ADR 0057 had pointed at
  // `/installningar`, straight to the new route: a shim never answers with another shim.
  async redirects() {
    return [
      {
        source: "/registrera",
        destination: "/logga-in",
        permanent: true,
      },
      {
        source: "/installningar",
        destination: "/mina-sidor",
        permanent: true,
      },
      {
        source: "/installningar/:path*",
        destination: "/mina-sidor/:path*",
        permanent: true,
      },
      {
        source: "/mig",
        destination: "/mina-sidor",
        permanent: true,
      },
      {
        source: "/mig/:path*",
        destination: "/mina-sidor/:path*",
        permanent: true,
      },
    ];
  },
};

export default withNextIntl(nextConfig);
