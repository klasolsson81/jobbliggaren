---
paths:
  - "web/**"
---

# Frontend

`web/jobbliggaren-web/AGENTS.md` holds the Next.js notes and the build check.
`DESIGN.md` and the `jobbpilot-design-*` skills hold the design system.

## 4. TypeScript and data

- `strict`, no `any` (use `unknown` and guards). Components `PascalCase.tsx`, tests beside
  them. Routes are Swedish nouns, component names English.
- Server Components by default. A page's first data never comes from `useEffect`.
- **Mutations go through Server Actions.** The exceptions are route handlers and are listed
  in `BUILD.md` §10.2: binary uploads, the OAuth start and callback, and logout.
- Short client reads (suggest, counts, previews): `AbortController` in a `useEffect`, with a
  debounce where typing drives it. Never for a mutation.
- Periodic refresh: a visibility-aware `setInterval` in its own client component, as in
  `shell/header-stats.tsx`.
- Forms: React Hook Form with Zod. No TanStack Query and no global state for server data.

## 5. Never

`console.log` in production, `localStorage` for sensitive data or tokens, hardcoded UI
strings (use `next-intl` and `messages/sv/`), palette defaults or hex values instead of
design tokens, gradients, glow or glassmorphism beyond the exceptions in `DESIGN.md` §3,
radius over 8px except pills and badges.

## Traps

- Unlayered CSS (every `.jp-*` rule) beats a Tailwind utility on the same element, without a
  warning. Change the rule, or add a variant beside it in `globals.css`.
- React 19 resets an uncontrolled form after every action, a failed one too. Seed the fields
  from what the action returns, as in `add-note-form.tsx`.
- The lockfile is written with pnpm 9 (`packageManager`), never 10.

## 8. Before the review

- Render the states the change touches: empty, loading, error and receipt, on desktop and
  mobile, in every colour theme a user can reach. See `docs/runbooks/frontend-visual-verification.md`.
- Measure the rendered page on a production build (`pnpm build && pnpm start`), not `pnpm dev`.
- Works by keyboard, visible focus, WCAG 2.1 AA contrast. Lighthouse above 90 on the page.

## 10. Swedish copy

- "du", never "Du" or "ni". Short and concrete: "Du har 3 aktiva ansökningar".
- No exclamation marks, no emoji, no "Hoppsan". An error says what happened and what to do.
- Do not explain what is self-evident (`DESIGN.md` §8). Decimal comma, `1 234 kr` with a
  non-breaking space, 24-hour time, dates as "14 apr 2026" or `2026-04-14`.
- `messages/sv` and `messages/en` change together.
