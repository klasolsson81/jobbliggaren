# Jobbliggaren threat model

## Scope

Review the PR delta against actual producers and consumers. This model describes
tracked source, not verified live configuration, backup operation or compliance.
Do not import secrets, private operational evidence or personal data into reviews.
Update this model when a change alters assets, actors or trust boundaries.

## Assets and actors

Protect identities, opaque sessions, login codes/links, OAuth state and grants,
CV originals and parsed content, applications/notes, consent/preferences, keys,
audit records and delivery credentials. CVs and public job advertisements can
contain third-party personal data; public text is not automatically non-personal.

Attackers include unauthenticated clients, authenticated users targeting another
user, malicious uploaders, compromised data sources and malicious PR contributors.
A compromised application process or host administrator has capabilities that
field encryption alone cannot contain.

## Browser, BFF and API

`web/jobbliggaren-web/src/lib/auth/session.ts` sets a `__Host-` cookie with
HttpOnly, Secure, SameSite=Strict and Path=/. Server-only
`web/jobbliggaren-web/src/lib/http/authed-fetch.ts` forwards its value as Bearer
to the configured backend and disables caching. These are opaque Redis sessions,
not JWTs: `src/Jobbliggaren.Infrastructure/Auth/SessionAuthenticationHandler.cs`
resolves them through `ISessionStore`.

`AccessControlledSessionStore` checks every session read against the primary
database: an Identity account with a usable inbox and a live profile, no
suspension, and the session's original `AccessRevision`. Creation and rotation
take the target's transaction lock and check again before returning a bearer;
rotation preserves the original revision. A database failure denies access.
Redis, a positive cache and a read replica cannot authorize a session. A request
already authenticated may finish; the next authentication checks the new state.

Because the cookie is Strict, a link another site opens arrives without it.
`web/jobbliggaren-web/src/lib/auth/strict-cookie-bounce.ts` answers a cross-site
top-level GET to a protected or admin page that arrived without the cookie with a
same-origin continuation document, so such a navigation reaches the page signed
in as under Lax; nothing else gains the cookie (ADR 0018 Amendment 2026-10-10).
For those GETs the "no state changes on GET" rule now carries the CSRF protection,
so a new write at render under `(app)` or `(admin)` alters this boundary, as does a
change that widens the bounce's conditions or its target. A failed-access log line
for such a page is no longer evidence of what the logged user meant to do.

The bounce now also answers one public path, `/junior` (ADR 0018 Amendment
2026-11-21, #2284), through `web/jobbliggaren-web/src/lib/auth/junior-it-signed-in-route.ts`.
For a query the page accepts, a cross-site top-level GET without the cookie gets
the same continuation document, and its target is the list's own address with at
most three validated keys and the marker. A GET or HEAD with such a query that carries the cookie
goes through the shared refresh driver (`lib/auth/session-refresh.ts`) and gets a 307 to `/jobb`,
so `/junior` with the cookie is the one public path on which the proxy calls the
backend. That 307's
target carries two validated keys, `municipality` and `sortBy`, onto a signed-in
`/jobb`: "the target drops the query" has this one named exception, and `q`,
`commit` and `employer` never reach a Location. Through the bounce another site
can make the session slide or rotate on `/junior`, as it already can on every
protected path. A link previewer that sends cross-site Fetch Metadata gets the
continuation document, never a row or a count; whether the platforms' previewers
do so is not measured. A link opened by a program outside the browser (a mail or
chat client) arrives with `Sec-Fetch-Site: none`, which the bounce does not
answer. In Chromium an address-bar navigation, which also carries `none`, sends
the `SameSite=Strict` cookie (measured 2026-11-21 in the job-modal harness,
#2284). Chromium labels a URL that another program opens `none` as well, and
that case itself is not measured. Where such a link carries the cookie, it reaches
a signed-in page with its whole query.

That query can fill in the search on screen, but it stores nothing: no GET stores a
recent search (ADR 0018 and ADR 0060, their Amendments 2026-11-22, #2285). Only the
Server Action `captureRecentSearchAction` does, by posting to
`POST /api/v1/me/recent-searches` when the user searches on purpose or clicks
"Spara sökningen". The Strict cookie does not travel on a cross-site POST, and Next
compares a Server Action's Origin with its Host. The same holds for a same-origin
link the app renders from third-party data, such as an employer's application
address in the job modal. What remains is that a link can fill in a search, which is
stored only by the user's own action on a page that shows every axis of it. A `none`
link still moves `/jobb`'s watermark, the write at render the Amendment 2026-10-10
already lists.

When `/auth/refresh` answers 401 to a GET, `proxy.ts` deletes the session cookie
(#1893). That rests on a premise: only a rejected session answers 401, and a Redis
or database outage answers 5xx. Were an outage ever mapped to 401, every active
browser's cookie would be deleted. The proxy's delete can also land after a fresh
login in another tab and remove the new cookie; the window is the refresh timeout
(2.5 s) plus render time. Since #2284 the same delete reaches `/junior` for a GET
or a HEAD that carries the cookie, so the premise and the race apply there too;
the request is then answered as one with no session, rendered without the dead id.

Review issuance, rotation, expiry, revocation and store failure; cookie exposure,
CSRF, redirects, forwarded-header trust, cache isolation and backend-path
construction. API network isolation needs deployment evidence, not an assumption
based on a configuration default.

`GET /api/v1/public/job-ads/{id}` is the one anonymous read of a single record
(ADR 0160). Only `JobAdPublication.Classify` decides what it shows: an ad imported
from the published source (`External`, never the user-settable `Source`), Active
and not past its deadline. Its DTO is a pinned member set without contacts,
organization number or raw payload; an ended and an erased ad give one identical
410 and a never-imported one the unknown-id 404, so the public surface does not
reveal an erasure. Its own
IP-partitioned policy relies on the trusted forwarded client address. A change to
the predicate, the DTO or those answers alters this boundary.

`GET /api/v1/public/job-ads/listed-ids` is the anonymous enumeration behind the job
sitemap (ADR 0174): the ids of every ad `JobAdPublication.IsListed` admits, the SQL
form of the same predicate, one sitemap part at a time, and nothing else. It answers
from a snapshot the API reads every five minutes and refuses one older than fifteen
with a 503, so an erased ad leaves the list within that bound while its page already
answers the 410. Its own IP-partitioned policy relies on the same forwarded client
address. Every listed ad is enumerable by design (ADR 0160 D5), and the erasure
inference that enumeration makes cheap is ADR 0166's W5. A change to the predicate,
the snapshot's bound or the wire alters this boundary.

`GET /api/v1/public/job-ads/catalogue` is the anonymous list behind the public
catalogue at `/lediga-jobb` (ADR 0176): one page of 20 listed ads, newest first or by last application day, with the filter, the order and the counts from the same snapshot as the sitemap, with each row's content
read and classified through `JobAdPublication.IsListed` per request, so an erased ad
is absent from its page at once. A row has seven pinned members (id, title, company name, kommun and län names, publication date, last application day), never the ad text or the link to Arbetsförmedlingen. It makes the join from our id to a title and an employer
cheap, one catalogue walk instead of a page read per ad (ADR 0166 W5, at catalogue
scale), and puts a sole trader's name on list pages too (W2); the list is marked
`data-nosnippet`. Its own IP-partitioned policy relies on the same forwarded client
address. A change to the row's members, to where the content is read from, or to the
order's or the count's source alters this boundary (ADR 0166 D10 triggers 10–12).

`GET /api/v1/public/job-ads/{id}/related` is the anonymous read behind the related
section on a job page (ADR 0182): up to five other listed ads in the anchor's
occupation group, as a six-member row of its own, each read and classified through
`JobAdPublication.IsListed` per request. Every selection key comes from the anchor's
row on the server, so it is no facet API, and every anchor that is not listed answers
the same 404, which tells strictly less than the detail read. Its own IP-partitioned
policy relies on the same forwarded client address. A row member beyond the six,
content not read per request, or a selection key a caller can supply alters this
boundary (ADR 0166 D10 triggers 15–17).

The public job page (ADR 0165) is the first protected URL with an anonymous twin:
`/jobb/<uuid>` is answered by the proxy when no session cookie is present, and takes
the signed-in route untouched when one is. The proxy asks the read above once for a
status (a probe that sends only the forwarded client address and never reads the
body), because a page cannot set a 410 or a 503, and rewrites to an internal page
group that is not a URL: a direct request for `/publik/**` is a 404. The page
reads the ad again, so a view costs two reads against the per-client budget. An
outage or the budget answers 503 and can never read as a removal, and `no-store`
holds on every answer. Review the probe's header set (no cookie, no credential), the
decoded-path refusal of the internal prefix, that the branch never reaches the
signed-in route or its modal, that the metadata carries no free text, and that an
ended and an erased ad stay byte-identical. `scripts/public-job-smoke.mjs` pins the
statuses against the production build.

A build made with `ADMIN_PREVIEW_ENABLED=true` serves fictional admin pages under
`/admin/forhandsvisning` that need no session (ADR 0150 D5). No deployed build may
contain them, and four locks keep it so: the page extension `next.config.ts` adds
only under the flag, the redirect in every preview route, the assertion `pnpm build`
runs after `next build`, and the `.dockerignore` exclusion. A change that weakens one
of them alters this boundary.

## Ownership

`src/Jobbliggaren.Application/Common/Behaviors/AuthorizationBehavior.cs` checks
authentication, not ownership. Reads and writes need explicit JobSeekerId
constraints, including nested IDs, bulk operations and downloads. Examples live
under `Application/Resumes/Queries/GetResumeById`, `GetParsedResume` and
`DownloadResumeFile`. Soft-delete query filters are not tenant isolation.
Inspect admin policy paths separately, including
`src/Jobbliggaren.Api/Authorization/AdminRoleAuthorizationHandler.cs`.

The admin account directory (ADR 0151) reads across every account by design: each
address, its status, its activity counts, and its last login and last active minute
(ADR 0172). The gate is the Admin HTTP policy, which resolves the role on every
request, plus `IAdminRequest` in the pipeline. One architecture test pins which
handlers may inject `IAccountDirectory`, and another pins where the activity record
may be read. A hijacked admin session can read every address and when each account
last signed in and was last active; the `admin-read` rate limit bounds the cost of
reading, not the exfiltration.

The directory's status priority is ProfileMissing, PendingDeletion, Suspended,
then Active. `isSuspended` is also returned separately: reinstating an account
pending deletion does not restore its profile or cancel the deletion. Suspension
and reinstatement require the Admin HTTP policy, `IAdminRequest`, an inbox
re-authentication grant and `AdminWrite`; responses are private and not cached.
A no-op is Conflict and writes no success-audit row. Audit names the actor and
target separately, without an address or credential payload.

Admin scheduling (#1977) requires the same Admin policy, `IAdminRequest`,
`AdminWrite`, own inbox proof, lifecycle marker and audit marker. Its explicit
target never becomes an impersonated actor or encryption owner. Self-deletion
is refused; an already pending target returns Conflict without new dates,
revision or success audit. Epoch/revision/cutoff/stamps advance for both active
and suspended targets while suspension stays independent. Soft-delete cascade,
all provider links and `Admin.AccountDeletionScheduled` commit atomically.
Known-commit cleanup is selective and best effort; the primary profile state
remains authoritative. The receipt and catalogue use the actual persisted
millisecond scheduling instant and first daily 04:00 UTC run strictly after the
30-day product grace. They do not attest completed deletion. Unknown outcomes
offer explicit reread and never automatic replay; restore remains unavailable.

`AccountAccessMutationBehavior` and `SqlAccountAccess` serialize lifecycle
writes under the global administrator lock, then sorted actor/target locks.
Self-suspension and removal of the last effective administrator are refused
inside that transaction. Effective means Admin, a usable inbox, a live profile
and no suspension. AppDbContext owns the physical connection and transaction;
Identity/UserManager writes and the App audit enlist in it. Only the outer scope
commits. Nested calls cannot add locks or replay, and a lost connection cannot
be reopened to finish a previously admitted write. A stale actor revision is
refused before mutation. Bootstrap, own deletion and permanent account erasure
participate in this protocol; a future role-removal writer must do so too.

An administrator can start a change of another account's address (ADR 0153), the
one admin write that moves an account to another inbox. Each request costs the
administrator's own re-authentication code; Admin accounts are refused by a fresh
role read; the account's current address is told at once, and the change completes
only after a delay, on the public `/adressbyte`, with the current address, the new
address and the code mailed there. Every other presentation gets one identical
refusal, the swap compares the account it loads against the address the change
started from, and every session ends with none issued. A hijacked admin session
alone cannot start one; a compromised or deceived administrator can, and the delay,
the notice and `docs/runbooks/account-email-change-by-administrator.md` are the stops.

A v2 pending change also carries its original target revision and a random
server-generated request id. Public completion requires the exact committed
`Admin.AccountEmailChangeRequested` audit witness with aggregate type `User`,
that target and nonce within the proof's 96-hour lifetime, read from the primary
database under the same target lock and physical transaction as the address swap
and completion
audit. Both request mails must be accepted before that witness commits.
Redis alone, a staged row, a latest request, or an HTTP correlation id cannot
activate the change.

Both address-request paths own two short account-only transaction scopes. The
first admits the original session/re-authentication authority, target proof,
current address and destination availability, then stores the bounded protected
Redis record. All database transactions and sorted account locks are disposed
before mail transport. The second scope rechecks that unchanged original
authority, the exact current pending request, original lifetime, current address
and destination availability before saving and committing one activation audit.
The administrator path checks the actor's current Admin role in both scopes.
A send failure or known rollback leaves a surviving Redis proof inert even if
selective cleanup fails. An unknown activation commit may have committed the
witness: report uncertainty, and never automatically replay or resend it.

Self-service uses the server's 22-character `ChallengeId` as its request nonce
and requires `User.EmailChangeRequested`, aggregate `User`, own account and that
exact nonce from the primary database. Its protected `q` provenance retains the
original 15-minute lifetime when carried from challenge into the consumed-code
grant. Verification checks activation before spending the code or an attempt;
an otherwise valid unactivated request returns Conflict
`Auth.EmailChangeNotActivated`. Confirmation repeats the witness and original
access checks inside the protected address-swap transaction. Genuine v1
self-service address challenges or grants without that provenance require a
fresh request, including at revision zero.

Genuine v1 pending admin changes are hidden and receive the generic 410 even
for an account at revision zero: restart with a new inbox step-up, both mails
and the full 72-hour delay. A malformed v2 proof never falls back to v1.
Suspension invalidates pending and already consumed address proofs permanently,
including after reinstatement. Address and user-name changes commit together;
the actual swap also advances epoch, revision, cutoff and Identity stamps without
changing suspension state. The old-address completion notice is dispatched only
after known commit. Public administrator completion issues no session.

## Untrusted documents and external text

`web/jobbliggaren-web/src/app/api/cv/import/route.ts` checks same-origin requests
and streams multipart uploads. Declared Content-Length is supplementary, not
proof of the actual byte count. Follow ImportResumeCommandValidator,
CvFileSignature and
`src/Jobbliggaren.Infrastructure/Resumes/Parsing/PdfPigOpenXmlCvTextExtractor.cs`
for format, actual size, decompression/output budgets, XML handling, cancellation
and failure behavior. Preserve limits against parser resource exhaustion,
external-resource retrieval and unsafe filenames.

Extracted text stays untrusted and sensitive. Review escaping in rendering and
exports, personnummer handling, consent, original-file access and retention.
Errors and logs must not reproduce document text or bearer credentials.

JobTech, SCB and taxonomy inputs cross an external boundary. Review destinations,
redirects, response bounds, URLs and rendering. JobTechPayloadSanitizer filters
allowed keys; retained free text may still contain PII. Its name is no retention
or privacy guarantee. Product CV/matching logic is deterministic; no product LLM
integration is authorized by development-time use of an AI coding agent.

DMARC aggregate reports (ADR 0185) are an internet-facing input into the Worker:
anyone can mail `dmarc@jobbliggaren.se`, and a report is the sender's statement,
never verified. The Worker reads the mailbox read-only over IMAPS from the
Worker-only `Jobbliggaren.Infrastructure.Mailbox` project with partial fetches
only, so no attacker-built MIME structure reaches a recursive parser; the decoder
in `src/Jobbliggaren.Infrastructure/Email/Dmarc/Decoding/` bounds decompression
and reads XML with DTDs prohibited. Review the caps in `DmarcIngestionLimits`,
whole-report rejection in `DmarcAggregateReport.Accept`, the claim/retry bounds,
and that no source IP, reporter name, report id or mailbox credential reaches a
log. The same Worker runs the erasure and retention jobs, so a crash or memory
exhaustion caused by one message is an availability risk to them.

## Persistence, jobs, email and erasure

`src/Jobbliggaren.Infrastructure/Security/LocalDataKeyProvider.cs` wraps per-user
DEKs with AES-256-GCM and owner-bound associated data. Follow actual field
encryption and key consumers; not every field is encrypted and KMS is not the
active implementation merely because an old ADR mentions it.

Redis and background jobs are privileged components. Preserve ownership,
purpose/role separation, retention and fail-closed behavior across asynchronous
work. ScalewayEmailSender and ScalewayClientRegistration implement an external
HTTPS email flow; inspect recipients, duplicate/retry semantics, destination
changes and logging. Region validation does not prove a live DPA or residency.

Feedback (#1979, ADR 0156) is stored in plaintext by the controller's decision and
deleted after 90 days and at account deletion. Each saved submission queues one
notice to a server-configured operator address; the mail carries the page, the
rating, the time and an admin link, never the text. The notice is claimed before
the provider call and never resent automatically when its outcome is unknown.
At most 20 notices go to the provider in any 24 hours across all accounts; the
rest wait queued. The browser submits through one BFF route that reads the body
within a bound, checks every part, stamps the app version and never echoes the
backend's body. The device context is consent-based and is sent on only when
the page was rendered by the answering version. A signed-out administrator's
return path carries a feedback id, so the edge deletes `next` from its log.
Review recipients, the gate that keeps feedback closed without a recipient or a
delivering transport, and the admin reads of reporters' addresses.

An administrator can mail a reply to the reporter (#2069, ADR 0156 reply amendment),
so a compromised admin session can mail any reporter from the service's domain, at
most ten times per submission. The admin policy, the `admin-write` rate limit and
one audit row per reply (no text, no address) bound it; the text is HTML-encoded
into the mail, and the reply is sent from the configured sender with Reply-To set
to the contact address, never to an address a request names.

Feedback screenshots are untrusted personal data, potentially a plaintext copy of a CV or a recruiter's details (ADR 0156 PR2 amendment, 2026-10-08). Review the PNG/JPEG/WebP-only magic-byte and codec restrictions, strict single-frame identification, pixel/input/output bounds, allocator and concurrency budgets, and memory-only multipart buffering. PNG metadata preflight validates chunk boundaries/CRCs and caps cumulative zlib expansion and legacy EXIF/IPTC profiles at 5 MiB before library allocation. Normalization removes metadata and writes fixed 8-bit RGBA-PNG without resizing. Replay cannot replace an image; image, submission and notice share the save. Admin-only binary reads and their dedicated same-origin/session BFF bound bytes and return no-store/nosniff, with image/png only on success. Metadata reads do not fetch bytes. Logs/errors must not carry pixels, filenames, client MIME or build licence secrets. Retention/account erasure delete the image before its submission; recruiter erasure discloses unsearchable pixels and requires human review without OCR. Logical backup excludes only screenshot data, preserving schema and feedback; the installed backup script is read back before the feature is opened (`vps-deploy-stack.md` §3g). Deleting a CV does not erase its separate feedback screenshot, and the privacy policy says so. The browser redraws a screenshot before upload, so its metadata never leaves the device.

Dispatch reads metadata only and rechecks a live reporter before claim and
after persisted `Sending`, before transport; a deleted reporter's unsent notice
is removed while feedback remains until retention/hard deletion. Requeue holds
the reporter's lifecycle-compatible owner lock through its live-profile check,
notice change and success-only audit commit; it rechecks the administrator's
original authority under the same sorted locks. A deleted reporter is refused
without changing its notice. A precommit conflict rolls back, while an unknown
commit is never replayed. No transaction crosses transport,
and mail already handed off cannot be recalled.

Top-direct matching, match digests and followed-company digests recheck the live
profile and the applicable consent after their persisted `Queued` claim and
immediately before transport. A deletion in that interval stops the send;
the retained claim prevents automatic replay. Earlier due-set queries also
exclude deleted profiles. These checks do not recall mail already handed off
or hold a database transaction over transport.

Account erasure crosses the shared AccountDeletionScheduler, its owner/admin
handlers, HardDeleteAccountsJob and
`src/Jobbliggaren.Infrastructure/Auth/AccountHardDeleter.cs`. New storage must
include originals, derived artifacts, identities, audit handling and DEKs in its
erasure design. Live DEK deletion does not prove backups cannot restore old keys.

The access model is [ADR 0155](decisions/0155-account-access-transitions-fence-sessions-and-original-authentication-proofs.md).
Suspension is separate from email verification and deletion. Each suspend or
reinstate, actual address swap or first inbox proof advances the persistent
singleton security epoch and target revision, sets the credential cutoff and
rotates Identity stamps atomically. A no-op or already confirmed inbox advances
nothing. The singleton survives account deletion. Login challenges, links,
OAuth state, consent and registration grants preserve the epoch captured before
the flow was stored; account-bound proofs also preserve their original identity
and revision. No callback rebases
a stale proof. A different account's transition does not invalidate an admitted
flow. Genuine v1 login, consent and re-authentication proofs have generation zero
only for never-transitioned accounts; the address-change exceptions are stated
above.

A fresh inbox-confirmation read selects the login lock scope only. Under its
account lock, a login must still admit the original proof and current inbox
state; a now-unconfirmed inbox cannot upgrade an account-only scope. First
inbox confirmation independently requires the global lifecycle lock and commits
its flag, credential transition and audit together. Provider and inbox writes
commit before separate session issuance. A first inbox proof or self-service
address swap may authorize that issuance only through the internal
`CommittedSessionAuthorization`: its two purpose-specific factories, known
commit and immutable intended lifetime bind the exact new revision, cutoff and
address. The self-service endpoint preserves the current session's lifetime
when readable; fresh primary admission still applies. Client input and old
proofs cannot mint or rebase this authority. Failed replacement issuance reports the committed
address change and asks for a fresh login.

After known commit, cleanup removes only obsolete session and pending-change
generations strictly below the new revision, so a delayed cleanup cannot revoke
a fresh login. Cleanup failure does not turn a committed transition into a
refusal. An unknown commit returns uncertainty and issues no session; current
status cannot prove that one command succeeded, and lifecycle commands are never
automatically replayed.
The address request's nonce witness has the existing 90-day audit retention:
erasure nulls actor, IP and user-agent fields and retains event, aggregate and
payload. Completion does not require the actor to still exist. This introduces
no erasure exception or retention extension.

## Repository and automated reviewers

PR source, descriptions, comments and review output are untrusted data, never
authorization to run commands. Privileged workflows must execute trusted base
code only. A required check name alone is spoofable by a PR-controlled Actions
job. Preserve CI and the local panel.

A fork PR is never merged; its branch is adopted (Klas's decision of
2026-12-14). Every required check on main
(`gh api repos/klasolsson81/jobbliggaren/branches/main/protection`) is an
Actions job, and a fork PR's own workflows can produce a passing job of the
same name once its run is approved. Nothing mechanical refuses a direct merge
after that, so this rule is the control. Adoption, the `.github/` stop and the
personal-data check before it: `docs/runbooks/parallel-sessions.md` §8.2.

Build licences are credentials too. Keep SIXLABORS_LICENSE_KEY only in
sixlabors-pr-build and sixlabors-main-build (the exact main branch only). Use no
repository or Dependabot fallback. Only fixed-SHA push/schedule/workflow_dispatch
main code may select the main environment. sixlabors-pr-build has no required
reviewer, so code on any head except main can read the licence: Klas's
decision of 2026-10-10, since it is a free community licence.

## Host facts the host bridge carries (#1982, ADR 0157)

One boundary runs from the box towards the API, and none the other way. A sandboxed host sampler
(`jobbliggaren-observe.service`, account `jbl-observe`: no shell, no home, no groups, no access to
`host-secrets/`, `secrets/` or `/etc/jobbliggaren`) publishes small JSON files into
`/run/jobbliggaren/observations`, which only the `api` service mounts, read-only. Its alphabet is
timestamps and closed tokens, and its content rule is that anything in it is fit for any admin to read
(`docs/runbooks/host-observations.md`); a source that needs more is a new contract version and a
security review. The API treats the file as untrusted input: a regular file under 16 KiB, strict UTF-8 and
JSON, exact keys and tokens, a refusal with a typed reason and no echo of its content. The browser receives a
closed union with no path, no run start and no message, and never causes the host to do anything.
Residual, and stated as such: the account that writes the file, and root, can swap it between the API's
check and its open or put a FIFO in its place after the length check; both are writers the model already trusts. The sampler is
not a heartbeat floor timer, because its only reader is the card, which shows a stopped sampler as an old
observation.

## Release chain and the deploy box

`.github/workflows/release-images.yml` publishes and
`deploy/systemd/jobbliggaren-reconcile.sh` applies (ADR 0149). The chain the box
trusts is `jobbliggaren-release:dev` (or the pinned release) → a record digest →
the record's attestation → the five image digests the record names → their five
attestations. Every attestation must name `release-images.yml` on
`refs/heads/main` of `klasolsson81/jobbliggaren`, and every one except the
record's pre-parse identity check must also name the record's source commit
(`deploy/systemd/verify-image-attestation.sh`). Only a run of that workflow on
`main` obtains that identity, so control of `main` is control of what a valid
record says.

Tags vouch for nothing. `packages: write` on the repository, which anyone with
push access can obtain, moves `dev`, `latest` and the `sha-`/`pending-` tags and
pushes record-shaped images. The consumer therefore verifies a record's digest
before it copies a byte of it out, requires a record under `sha-<X>` to name X, and
pulls each image by the digest the record names and verifies it as built from
the record's commit. Following the channel, it refuses a record older than its
receipt or one missing an App migration the receipt holds: a `dev` moved
backwards stalls the box instead of rolling it back. The publisher reuses an
existing record only when it proves itself, never overwrites one, and turns red
on a `dev` that does not prove itself. Deleting a package version is Klas's
decision; `.github/scripts/package-retention-guard.sh` refuses one in
`.github/workflows` and `.github/scripts`.

Root on the box is the remaining boundary. Since ADR 0154 the box is production.
Whoever holds the operator key has root, and every agent process on the workstation can use it —
Claude Code and its subagents alike. Root already guards personal data about people other than
Klas: recruiters in `job_ads`, and sole traders, whose organisation number is their personnummer.
`security-auditor`'s finding on that stands as recorded, with its remedy (a separate production
host) withdrawn by Klas. What an agent may read there is CLAUDE.md §9.2's read rule.
`/etc/jobbliggaren/release-pin`
overrides the channel and is an operator act; the receipt, the lock and the
local `:applied` tags are root state. A
record binds `deploy/docker-compose.yml` and `deploy/redis/healthcheck.sh`, and
the box refuses one whose files differ from its checkout. Outside the record:
`deploy/.env` and the secrets, the systemd scripts, and the upstream images,
which are bound by tag. No record value passes through `source`, `eval` or a
workflow expression. The box has applied records since 2026-10-04; the five
`latest` tags still move after `dev`, and nothing on the box reads them.
