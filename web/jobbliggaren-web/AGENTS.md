<!-- BEGIN:nextjs-agent-rules -->

# This is NOT the Next.js you know

This version has breaking changes — APIs, conventions, and file structure may all differ from your training data. Read the relevant guide in `node_modules/next/dist/docs/` (resolved from this file's directory; in monorepos the `next` package may not be visible from the repo root) before writing any code. Heed deprecation notices.

This block is written and re-added by `next dev` — verify at `node_modules/next/dist/server/lib/generate-agent-files.js`. Removing it from a diff only re-creates the uncommitted change; committing it with your work keeps the tree clean.

<!-- END:nextjs-agent-rules -->

# Frontend checks

The rules are in `CLAUDE.md` and `.claude/rules/web.md` in the repository root.

- **New or larger UI is checked on screenshots**, not on the diff: run `pnpm visual-verify`
  ([`frontend-visual-verification.md`](../../docs/runbooks/frontend-visual-verification.md)).
  `design-reviewer` reviews them and Klas approves them before the merge.
- **Run `pnpm build` before pushing a change across the server/client boundary**: props into a
  `"use client"` component, slots, or server-rendered children. Only the build catches a value
  that cannot be serialised, such as a function. Vitest, `tsc` and ESLint do not. CI runs it too.
- **A green build does not prove that `next dev` compiles.** Turbopack rejects some invalid
  `"use server"` exports that the production build lets through.
- **A `"use server"` module exports only async functions**, written directly as
  `export async function foo() {}`. Never `export { x }`, `export type { X }` or `export *`:
  lint catches those. It does not catch `export const x = 1` or a synchronous function. Shared
  types go in a module without the directive, such as `src/lib/actions/_action-result.ts`.
