# ADR 0017: Frontend Authentication Pattern (Custom, Cookie-Based)

- **Status:** Accepted
- **Date:** 2026-05-06
- **Deciders:** Klas Olsson
- **Related:** ADR 0015 (frontend-stack), ADR 0018 (cookie/CSRF strategy)

## Context

Fas 0 closes with the milestone "register + log in on dev.jobbpilot.se".
Backend authentication (ASP.NET Core Identity, password hashing, JWT issuance)
is functional and tested end-to-end against Testcontainers since STEG 3.

This ADR scopes the **frontend** authentication pattern: how the Next.js 16
App Router application acquires, maintains, and uses an authenticated session.

OAuth (Google, LinkedIn, Facebook) is explicitly **out of scope** for STEG 4b
but the design must not preclude it.

## Decision

JobbPilot will implement custom authentication in Next.js 16, **without**
Auth.js (NextAuth) or Better Auth, using:

1. **HTTP-only, Secure cookies** for session transport (set by Next.js Route
   Handler acting as proxy to .NET backend; see ADR 0018 for cookie spec).
2. **Server-side stateful sessions** stored in Redis 8.6, keyed by an opaque
   session-id. JWT is **not** used for session transport.
3. **A thin client-side session helper** (`lib/auth/session.ts` +
   `SessionProvider`) that exposes `useSession()` to Client Components by
   fetching `/api/me` on mount. The helper does **not** store or read tokens
   client-side.
4. **Server Components** read session via `getServerSession()` which calls
   `/api/me` server-to-server, cached per request via `React.cache()`.
5. **Defense-in-depth route protection:** `middleware.ts` performs cookie
   presence check (cheap, blocks unauthenticated noise), AND each protected
   layout/page re-verifies session in its Server Component. CVE-2025-29927
   demonstrated that middleware-only protection is bypassable.
6. **Backend remains cookie-agnostic.** The Next.js proxy translates the
   session cookie into an `Authorization: Bearer <session-id>` header before
   forwarding to the backend. Backend validates the bearer token against the
   Redis session store. This keeps cookie semantics confined to the Next.js
   layer and allows future non-browser clients to authenticate against the
   same backend without cookie support.
7. **OAuth-readiness without OAuth-implementation:** route group
   `(auth)/oauth/[provider]/callback/route.ts` reserved as 501 stub. Backend
   `User` entity gets `AuthProvider` enum column (Local | Google | LinkedIn |
   Facebook) and unique `(Provider, ProviderUserId)` constraint via a
   migration in this STEG. No OAuth endpoints are wired.

## Amendment 2026-07-04 (#607, PR #608): dead client-side session helper removed

*Affects Decision points 3, 4, and 6 above.*

Decision point 3's "thin client-side session helper" (`SessionProvider`
exposing `useSession()` by fetching `/api/me` on mount) was already dead code:
it had zero importers repo-wide and embodied the `useEffect`-for-data-fetching
anti-pattern CLAUDE.md §4 forbids. It was deleted on 2026-07-04, together with
its orphaned proxy route, by PR #608 ("fix(web): remove dead SessionProvider +
orphaned /api/me proxy route (#485)") — external-audit residual, epic #485
item b, surfaced by code-reviewer on PR #608 and tracked to issue #607 for
this ADR-lifecycle correction.

- **Deleted:** `src/lib/auth/session-provider.tsx` (the `SessionProvider`
  component / `useSession()` hook described in Decision point 3) and
  `src/app/api/me/route.ts` (the Next.js `/api/me` GET proxy route —
  `SessionProvider` was its only caller, so it was orphaned once
  `SessionProvider` was removed).
- **Unaffected:** Decision point 4's `getServerSession()`
  (`src/lib/auth/session.ts`, `server-only`, cached via `React.cache()`) is
  retained. Its "/api/me" shorthand denotes the **backend** `/api/v1/me`
  endpoint (server-to-server, `Authorization: Bearer <session-id>`), not the
  removed Next.js route — `getServerSession()` never depended on the deleted
  route. Decision point 6's cookie→Bearer proxy pattern is therefore intact
  and unchanged. The `/api/me` sub-routes (`match-count-preview`,
  `recent-searches/counts`) are separate route files and were untouched.
- **Net effect:** Client Components no longer have — or need — a
  client-side session helper; `getServerSession()` in Server Components
  remains the sole session-read path. The core decision (custom cookie auth,
  opaque server-side Redis sessions) is unaffected: this is dead-mechanism
  drift correction, not a decision reversal.

## Considered Alternatives

### Auth.js v5 (NextAuth)
**Rejected** because: maintenance status (Better Auth team took over Sept 2025,
in security-patch mode), opinionated session-cookie format incompatible with
our existing .NET backend, and additional dependency surface.

### Better Auth
**Rejected** because: assumes its own user table schema, requires us to
rewrite or duplicate ASP.NET Core Identity which already works.

### Stateless JWT in cookie (no Redis lookup)
**Rejected** because: cannot revoke before expiry without building a denylist
(which is just stateful sessions with extra steps), and refresh-token rotation
introduces race-condition edge cases that solo-developer cannot reasonably
test exhaustively. GDPR "delete my account" is more naturally a SQL DELETE
on a session table than a denylist insert.

### Localstorage / sessionStorage for tokens
**Rejected** because: XSS-readable. Industry consensus and Next.js
documentation explicitly warn against this pattern.

## Log and Audit Policy

Session-id values are opaque high-entropy tokens equivalent in sensitivity to
passwords. The following rules are non-negotiable:

- **Session-id and JTI MUST NOT appear in logs, error messages, exception
  details, or response bodies.** Structural enforcement: `SessionId` is a
  `readonly record struct` whose `ToString()` returns a 6-character prefix
  followed by `…`. Raw value is only accessible via the explicit `Reveal()`
  method, which must only be called at Redis key derivation and cookie write
  sites.
- Redis keys store a SHA-256 hash of the raw session-id (base64url-encoded),
  not the raw token. This ensures a Redis dump cannot be used for direct
  impersonation.
- `userId` (Guid) may appear in logs as a correlation key. It is PII under
  GDPR but pseudonymous and already present in other audit traces.
- This policy applies to both `ISessionStore` implementations (InMemory and
  Redis) and all call sites in the auth pipeline.

## Auth Audit Logging

All authentication events are recorded as structured log entries for security
observability and GDPR audit compliance.

### EventId table

| EventId | Name              | Level       | Trigger                                 |
|---------|-------------------|-------------|-----------------------------------------|
| 1001    | `LoginSucceeded`  | Information | Credentials verified; session created   |
| 1002    | `LoginFailed`     | Warning     | Bad credentials; no session created     |
| 1003    | `LogoutSucceeded` | Information | Session invalidated via `ISessionStore` |

### Structured event shape

`LoginSucceeded` and `LogoutSucceeded` log: `UserId` (Guid),
`SessionIdPrefix` (6-char prefix + `…`), `Ip`, `UserAgent` (truncated to 256
chars).

`LoginFailed` logs: `EmailHash` (SHA-256 of raw email, lowercase hex-encoded)
instead of `UserId` — no PII in warning-level logs. Raw email is **never**
logged.

### Fas 0 destination

`ILogger<AuthAuditLogger>` → Serilog → Seq (local) / CloudWatch Logs (dev,
prod). Source-generator pattern (`[LoggerMessage]` attribute on
`sealed partial class`) ensures zero-allocation structured logging; no string
allocations on hot path.

### Fas 1 upgrade path

A Postgres `auth_audit_log` table (append-only, no soft-delete, 90-day
retention) will replace or supplement the structured log as queryable audit
history. GDPR subject-access requests will query this table. Schema and
migration are out-of-scope for Fas 0.

## Consequences

### Positive
- One source of truth for session state (Redis), invalidatable on demand.
- No client-side token handling → smaller XSS attack surface.
- Backend stays bearer-token based; existing JWT validation is replaced by
  session-store lookup but the wire protocol on the backend boundary is
  unchanged from a client-API contract perspective.
- OAuth can be added in Fas 1 without schema migration (column already there).
- Backend is reusable for non-browser clients (mobile, integrations).

### Negative
- Per-request Redis lookup (~5-15ms). Acceptable for our scale.
- More moving parts than a managed library (Auth.js).
- We own all security-sensitive code: rate-limiting on `/auth/login`,
  password-reset flow, account-lockout. (Rate-limiting deferred to Fas 1;
  noted as TODO, not silently dropped.)

### Neutral
- Session helper is intentionally minimal. Future auth features (MFA,
  passkeys) will require revisiting this ADR.

## Out of Scope (Deferred)

- OAuth provider integration (Fas 1)
- MFA / passkeys (Fas 1+)
- Rate-limiting on auth endpoints (Fas 1, security-not-cost rationale,
  separate from ADR 0005 which covers cost protection)
- Password reset flow (Fas 1)
- Email verification (Fas 1)
- "Remember me" / persistent sessions (Fas 1)
- Secondary user-sessions index — efficient bulk invalidation for
  `InvalidateAllForUserAsync` (GDPR erasure via SCAN-based fallback until
  implemented), and Active-sessions UI (list all open sessions per user,
  revoke individually — requires secondary index as read model). Required
  by account-deletion flow; must be implemented synchronously before SQL
  DELETE commits.
- JTI value-object migration — coherent refactor with `SessionId` pattern,
  deferred to Fas 1. JTI is a public JWT claim (not a bearer secret), so
  raw JTI in Redis keys is acceptable; the refactor is for architectural
  consistency, not security necessity.

## Deprecated Endpoints

### POST /auth/refresh — 410 Gone (Turn 4)

The refresh endpoint was replaced by stateful session-based authentication in
Turn 4. As of this change:

- `POST /api/v1/auth/refresh` returns `410 Gone` immediately, without
  invoking `RefreshCommandHandler` or reading any cookie.
- The response body is a `ProblemDetails` object with the message:
  _"Refresh-flödet är ersatt av session-baserad autentisering. Använd
  /auth/login för ny session. Se ADR 0017."_
- `RefreshCommandHandler`, `RefreshTokenStore`, `IRefreshTokenStore`, and
  the `jobbpilot-refresh` cookie contract remain in the codebase under
  `[Obsolete(DiagnosticId = "JOBBPILOT0001")]` until Fas 1 cleanup.
- `POST /auth/refresh` will be **deleted entirely** in Fas 1, together with
  all JWT-related infrastructure.

### Amendment 2026-07-03 (#504a, epic #482): refresh-token subsystem deleted

The Fas 1 cleanup above was executed (partially) as a GDPR-Art.17 fix — the
retired `identity.refresh_tokens` table let `user_id` + `created_by_ip` (PII)
survive hard deletion (audit #482 / #504a).

- **Deleted:** `RefreshToken` entity + `RefreshTokenConfiguration` + the
  `refresh_tokens` table (migration `DropRefreshTokens`), `IRefreshTokenStore` +
  `RefreshTokenStore` + its DI registration, `RefreshCommand` +
  `RefreshCommandHandler`, `AuthTokensDto`, and the `/auth/refresh` route.
  `POST /api/v1/auth/refresh` therefore returned **404** (route removed), not 410 — the
  deletion was the intended Fas 1 end-state per the bullets above. **Corrected 2026-07-25
  (#827):** the route is live again and maps to `RefreshSessionCommand` — the opaque-session
  slide-and-rotate added by #481, a different mechanism that reuses the path. The 404 claim
  was true when written and is false at HEAD.
- **Still pending (separate Fas 1 cleanup, no #482-TD):** the JWT-related
  infrastructure — `JwtTokenGenerator`/`IJwtTokenGenerator`,
  `RedisAccessTokenRevocationStore`/`IAccessTokenRevocationStore`, `JwtSettings`
  and the design-time RSA key loading — remains `[Obsolete]` + DI-registered but
  is now consumerless (a stateless dead subsystem with no PII table). Its
  `[Obsolete]` messages still name the deleted `RefreshCommandHandler`; that
  follow-up removes those files and references wholesale.

### Amendment 2026-07-25 (#827/#569) — the "Still pending" bullet is executed

All six types are deleted, along with the singleton `RsaSecurityKey` they were the only
consumer of, their DI registrations, the four `JOBBLIGGAREN0001` suppression regions whose
justification named a handler that no longer existed, and the throwaway-keypair step in
`e2e.yml` that exported `Jwt__PrivateKeyPath`/`Jwt__PublicKeyPath` into a CI run where
nothing read them. The dead `Jwt` section in `appsettings.Development.json` and the stale
bullet in `docs/runbooks/e2e-ci.md` went with them.

BUILD.md §11.2 now describes the shipped session model instead of the RS256/refresh-token
design that was never built, and §6.1's `Authorization: Bearer <JWT>` is corrected to
`<sessionId>`. ADR 0014 is marked Superseded in the same change.

Not done here, deliberately: renaming the `"Bearer"` authentication scheme to `"Session"`
and swapping `JwtRegisteredClaimNames.Sub` for `ClaimTypes.NameIdentifier`. Both are
behavioural — the claim swap touches `CurrentUser` and the scheme rename invalidates live
sessions — so they belong in their own PR. `Microsoft.AspNetCore.Authentication.JwtBearer`
also stays: measured, it is the only package giving Infrastructure its
`Microsoft.AspNetCore.App` framework reference, so removing it breaks the build. That
coupling is honest to name but not this PR's to fix.

## Performance Budget

| Operation                   | Target (prod Redis) | Measured (Docker Redis, 2026-05-06) |
|-----------------------------|---------------------|--------------------------------------|
| `ISessionStore.GetAsync`    | p99 < 5 ms          | p50: 1,88 ms · p99: 2,42 ms         |
| `ISessionStore.CreateAsync` | not measured        | not measured                         |

The 5 ms prod budget is conservative: measured p99 of 2,42 ms on local Docker
Redis (Windows, Testcontainers) with no connection pooling optimization. In
production (ElastiCache, same-region, persistent connection) p99 is expected
to be lower.

CI guard: assertion is `p99 < 50 ms` (10× budget) to absorb Windows container
overhead and CI runner variance without masking genuine regressions. Measured
by `RedisSessionStoreTests.GetAsync_Performance_1000Calls_P99Under5ms`
(1 000 iterations, 10 warmup calls, `redis:8-alpine`).

## References

- Next.js 16 Authentication Guide: https://nextjs.org/docs/app/guides/authentication
- CVE-2025-29927 (middleware bypass)
- ADR 0015 (frontend stack)
- ADR 0018 (cookie/CSRF strategy)

## Amendment 2026-09-17 (ADR 0142, epic #1732) — point 7's OAuth-readiness executes through `AspNetUserLogins`

*Affects Decision point 7 and the Consequences bullet "OAuth can be added in Fas 1 without schema*
*migration (column already there)".*

Point 7 reserved OAuth-readiness as a single-provider pair on the user row — the `AuthProvider`
enum column and the unique `(Provider, ProviderUserId)` index. Measured at `081e4c67`, 2026-09-17:
the two columns are read **nowhere** in `src/` — declaration (`ApplicationUser.cs`), EF
configuration and migrations only — and `AspNetUserLogins` has never been written. ADR 0142 D8
executes point 7's intent through Identity's own `AspNetUserLogins` table instead (many-to-one,
provider key + subject, the table `UserManager.AddLoginAsync` already maintains), and part 6d of
#1732 drops the two columns and the index. The `(auth)/oauth/[provider]/callback` 501 stub is
replaced by the Next route handlers ADR 0142 D8 specifies. The Consequences bullet quoted above is
therefore false at HEAD: OAuth is added **with** a migration (6d removes; 6a adds nothing to the
schema). Everything else in this ADR — custom cookie auth, opaque Redis sessions, Auth.js and
Better Auth rejected — is unchanged and remains the ground ADR 0142 builds on. Additive amendment;
no text above this block was edited.

## Amendment 2026-10-11 (ADR 0165, #2090 S2) — the first protected URL with an anonymous answer

*Affects Decision point 5.*

Point 5 describes the proxy's cookie-presence check as a gate that blocks unauthenticated noise, with each protected layout
re-verifying the session. For one URL shape that check is now also a **discriminator between two pages**. `GET` and `HEAD` of
exactly `/jobb/<uuid>` (one segment, a well-formed GUID) is the first URL under a protected prefix that has an anonymous
answer, chosen at the edge by whether a session cookie is present:

- **With a cookie,** the request takes today's path byte for byte, and the `(app)` layout re-verifies the session as point 5
  says.
- **Without one,** `proxy.ts` rewrites to an internal group, `(public-job)`, which reads no session and renders only the
  anonymous DTO of ADR 0160, after one probe of that endpoint has settled the status (ADR 0165 D1, D2).

**What does not change.** `PROTECTED_PREFIXES` still mirrors the `(app)` group, and `/jobb` stays in it
(`protected-routes.test.ts`). `/jobb`, `/jobb/<not a GUID>`, `/jobb/<uuid>/extra` and every other protected path still meet the
login redirect, and so does any request that is not a `GET` or a `HEAD`. The cookie is checked for presence and not for
validity, so a person whose cookie has expired takes the signed-in path and is sent to login as before. Point 5's second
layer is untouched. The branch never calls `next()`.

**If the proxy is skipped** (the CVE-2025-29927 shape that point 5 names), a cookieless request to `/jobb/<uuid>` reaches the
`(app)` layout, which sends it to login. The internal pages become reachable under their own `/publik/**` path, because the
proxy's 404 for direct requests is the part that was skipped, and they serve only what ADR 0160's anonymous endpoint answers
anyone. This is reasoned from the code and was not measured.

Additive amendment; no text above this block was edited.

## Amendment 2026-12-24 (#2429) — the cookie-presence check redirects only a `GET` or a `HEAD`

*Affects Decision point 5, and supersedes one clause of the amendment of 2026-10-11 above: "and so does any request that is
not a `GET` or a `HEAD`".*

A cookieless request on a protected path was redirected to the login page whatever its method. A browser that posts a Server
Action from a page left open after the cookie has gone follows the `307` by posting the action again, to `/logga-in`, and the
page ends on its route error surface instead of the control's own signed-out text (measured 2026-12-15 on a production build).

- **A cookieless `GET` or `HEAD`** is still answered with the login redirect.
- **Any other method passes through.** The expired-session branch has held this rule since #1893.

**What carries the gate for those requests.** The proxy's check was never the authorization: it sees that a session cookie is
present, not that it is valid, and a POST with any cookie value already passed. Every Server Action that calls the backend as
the user authorizes itself: it reads the session cookie, answers with its signed-out outcome when there is none, and the
backend validates the bearer token on every call. A POST that renders a page meets the `getServerSession()` of the layout, and
of each page that reads user data; the page's own check is the one that holds when a forged router state skips the layout.

**A correction to ADR 0165 D1**, which says that an anonymous action POST already reaches every action through any public page.
Next forwards an action the page does not have to the first page that has it, by a request of its own that passes this proxy.
Where that page was protected, the redirect stopped a cookieless caller. It no longer does, and by the paragraph above no
protection is lost (`security-auditor`, read from the source and the build's manifest).

Additive amendment; no text above this block was edited.
