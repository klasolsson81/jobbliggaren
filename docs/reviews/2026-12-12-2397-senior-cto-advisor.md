# senior-cto-advisor — #2397, the OAuth start and the shared start budget

Date: 2026-12-12 · Base: `origin/main` `a0dbc07f9` · Branch: `fix/oauth-start-crawler-budget` · Mode: report-only (no code edited)
Inputs: the caller's brief; the coordinator's box measurement of 2026-12-12 ~21:00Z (counts only, also posted on #2397).

## Decision

**Approach B.** Each provider row becomes a native same-origin `<form method="post">` to `/api/auth/oauth/{provider}/start`. The route
handler checks `isSameOriginRequest` (the ADR 0148 logout helper) before anything else. On success it answers **200 + the continuation
document**, whose target is the authorization URL that passed `isAuthorizationRequestFor`. The GET start mints nothing. **Add-on (i) is
in-block**, with a hotspot fallback (below). (ii) and (iii) are dropped as named skips. The api, `ExternalLoginPolicy` and the signed budget
are unchanged.

## Motivation

- **The measurement decides it.** The box shows 2 474 starts in 11 h 40 min (45 to 597 an hour, around the clock, which is not sign-in
  traffic) and 8 refusals in 11:05Z, all of them github. The client's address, user agent and Fetch Metadata are not measured. All 2 474
  passed today's `isEmbedded` check, which fits a header-less client and a headless browser equally well. A depends on which one it is. B
  depends only on the HTTP method, and a link-following client of any kind never submits a form.
- **HTTP semantics (RFC 9110 §9.2.1, safe methods; ADR 0018 rule 3).** Crawlers are entitled to treat GET as safe. B removes one of rule 3's
  two exceptions. A would make that exception permanent.
- **Reuse, don't invent (CLAUDE.md §9.1; DRY, Hunt/Thomas 1999).** B combines two patterns that are already delivered and reviewed:
  ADR 0148's native form, route handler and `isSameOriginRequest`, and the continuation document the callback and the bounce serve.
- **CSP stays as it is.** `form-action 'self'` governs the form's navigation and the redirects inside it. A 200 ends that chain, and
  `form-action` does not govern a meta refresh. The existing CSP control is kept as the premise pin (condition 7).
- **Dependency rule (Martin 2017, kap. 22).** Method semantics belong to the delivery adapter, so the fix stays in the web. Application,
  the budget and security-auditor's signature on it (ADR 0142 Amendment (17)) are untouched.

## Rejected alternatives

- **A (keep GET, require positive Fetch Metadata).** This rests on an unmeasured property of the client. By its own definition,
  `isNonCrossSiteDocumentNavigation` admits `Sec-Fetch-Site: none` + navigate/document, which is exactly what a headless browser's
  `page.goto` sends. A also takes external login away from Safari < 16.4 and keeps a GET that changes state. It is a quick fix that stops
  one class of client and leaves the rest.
- **A layered on B's POST.** Rejected. Origin is the gate, and requiring Sec-Fetch on the POST adds only the Safari cost.
- **B2 (POST + widen `form-action` to the provider origins).** `form-action` applies to every page, so this widens the policy for the whole
  app to serve one flow. Any hop in a provider's chain to an origin that is not listed is blocked silently.
- **C (Server Action + `location.assign`).** It needs JavaScript, and the path without JavaScript is dead. A Server Action's id goes stale
  after a deploy (#1948), which is the reason ADR 0148 took logout off a Server Action.
- **D (a per-source sub-budget in the api).** It would bring the client address into Application and reopen the signed budget. Amendment
  (17) already records that no per-source N holds against a second address, and AuthWrite (20/min per address) already stands in front.

## Trade-offs accepted

- Every external login gets one extra document hop. The refresh runs at 0 s, and the content stays hidden for 2 s unless the refresh is blocked.
- Each row becomes a `<button>` in a form, which is the right role for the action it performs. Tests that use `getByRole("link")` change.
- A client that forges `Origin` (curl) can still empty the budget. That is the residual Amendment (17) accepts, unchanged and not widened.
- `ContinuationDocument.target` widens from "a same-site path" to "a same-site path, or an authorization URL that has been validated".
  The docblock must say this.

## Binding conditions (each pinned by a test)

1. **GET** makes no backend fetch and sets no cookie, whatever headers it carries: none, navigate/document with each `Sec-Fetch-Site`, or a
   prefetch. A GET a browser sends gets a redirect to `/logga-in`. The 204 answer for an embedded request or a prefetch may stay.
2. **A POST whose `Origin` is missing, `null` or another origin** is refused before any backend call, with 403 as in logout. A POST from the
   same origin makes exactly one backend call.
3. **Body:** only `application/x-www-form-urlencoded` is accepted, and an oversized body is refused before it is parsed. `next` still goes
   through `safeRedirectPath` and `cookieSafeNext`.
4. **Success** answers 200 with the document. Its refresh URL and its link `href` both equal the authorization URL that was validated, and
   never a value from the request. The state cookie keeps its attributes: `__Host-`, HttpOnly, Secure, Lax, Path=/, at most 600 s. The
   response carries `no-store`, `Referrer-Policy: no-referrer` and `X-Robots-Tag: noindex`, set as a route entry like
   `OAUTH_CALLBACK_ROUTE`, because route-entry precedence is what `security-headers.spec.ts` measures.
5. **Failure** answers a 303 to `/logga-in` with the notice. The redirect is same-origin, so `form-action 'self'` allows it.
6. **The real `Origin`.** The form exists only on pages that are not served with `Referrer-Policy: no-referrer`, because under that policy
   a navigate-mode POST sends `Origin: null` (see the `LOGIN_LINK_ROUTE` docblock). An e2e test submits the real row from `/logga-in` and
   asserts that the backend was reached.
7. **`tests/e2e/oauth.spec.ts`.** "A link outside any form" becomes "a submit button in a same-origin POST form". The CSP test stays as a
   control: a form answered by a 302 to the provider (stubbed) is refused under `form-action`. Without that control, the 200-document test
   could pass for a reason that has nothing to do with the document.
8. **The strict harness, in three engines, run locally with the result recorded in the PR.** The path form → document → provider stub
   carries the state cookie. **Back** from the provider stub lands on `/logga-in`, not on a form-resubmission page. The HTML spec's
   declarative refresh navigates with historyHandling "replace" (html.spec.whatwg.org, read 2026-12-12); whether each engine conforms,
   WebKit's included, is not measured. If an engine fails, that is a STOPP back to me, not a workaround.
9. The api and `ExternalLoginPolicy` stay byte-identical.
10. ADR 0142 and ADR 0018 are amended in the same PR. In ADR 0142: D8's "never a form" at ~714 and ~890, and the Sec-Fetch bullet under
    "The start path's flood" at ~1004. In ADR 0018: rule 3 goes from two exceptions to one.
11. **After the release, take the same counts-only reading again:** `Handling StartExternalLoginCommand` per hour, dated, posted on #2397.
    The expected rate is sign-in scale. If the background rate persists, the spender is POSTing with a forged `Origin`. That is outside B
    and goes to security-auditor. It is not met by re-tuning B.

## In-block fixes

**(i), a separate notice for a start the budget refused.** B makes exhaustion rarer, but Amendment (17) accepts that it can still happen.
What the refused user is shown is the user-facing half of this incident ("as the site being down"). The api's verdict reaches the web and
is thrown away at `start/route.ts:79`.
- Set the new notice **only** on a 503 whose problem title is `Auth.ExternalLoginStartsExhausted`, read with the existing
  `readProblemTitle`. **Never on a 429:** AuthWrite is shared with `/auth/challenge` (ADR 0142 ~1004), so that visitor's code login is
  refused as well, and "logga in med en kod" would be false. A 429 and a network failure keep `externalNotCompleted`.
- The copy says the refusal is temporary and that code login works. It names no cause, does not ask the user to retry the same provider
  right away, and has no exclamation mark. The api's own sentence is the reference wording. design-reviewer reviews it.
- Update `EXTERNAL_NOTICES` together with its `refine`, `messages/{sv,en}/pages.json` and the rows in `login-panels.test.tsx`.
- **Hotspot.** Claim `hotspot:i18n`. If another session holds it, neither edit nor wait: ship B alone and make (i) the next PR in this
  lane. That is a follow-up PR, never an issue.

## Dropped (named skips for the PR body)

- **(ii) `rel="nofollow"`:** no longer applies, because no anchor to the start remains.
- **(iii) `/logga-in?next=` repeated across ~43 000 job pages:** after B, none of these page variants has a link a crawler can follow into
  the start. Their remaining crawl cost is not MVP scope and has not been verified. Not filed.

## Deliberately left unaddressed

- Who the client is (address, user agent, Fetch Metadata). B was chosen so the fix does not depend on the answer, and condition 11 tests
  the outcome instead.
- A deliberate flood from several addresses with a forged `Origin`. This is the residual ADR 0142 accepts. Changing the budget's size or
  keying reopens security-auditor's signature and is not part of this PR.
- That the edge logs no non-5xx request, which is why the client cannot be measured. Also the reconcile retry (Klas's item 2), which is a
  separate session.

## Klas

No question for Klas. B takes nothing away from an ordinary browser, and the ADR amendments fall within §9.2's autonomous authority. The
build can proceed. Review panel: security-auditor (auth flow), code-reviewer, dotnet-architect, test-writer, and design-reviewer (markup
and copy).

## References

- Robert C. Martin, *Clean Architecture* (2017), kap. 7 (SRP), kap. 13 (CCP), kap. 22 (the dependency rule)
- Hunt/Thomas, *The Pragmatic Programmer* (1999), "DRY"
- RFC 9110 §9.2.1 (safe methods); WHATWG HTML, "shared declarative refresh steps" (read 2026-12-12)
- ADR 0142 D8, "The start path's flood", Amendment (17); ADR 0018 rule 3 and Amendment 2026-09-26; ADR 0148
