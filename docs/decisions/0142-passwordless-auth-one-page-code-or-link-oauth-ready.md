# ADR 0142 — Passwordless auth: one page, code or link, OAuth-ready

**Status:** Accepted for D1–D10 and the parts sequence · **D10's three questions answered by Klas on
2026-09-18** (mail outage = total login stop accepted, no break-glass, 5b deletes before launch — verbatim
under "Open — Klas decides") · **Part 1a delivered in two PRs, #1755 and the #1735 feature PR — the form as
delivered and the corrections it made are the amendment under D10** · **Date:** 2026-09-17 ·
**Deciders:** Klas (the directive 2026-09-16; the four answers 2026-09-17: consent as a checkbox in
its own step after the code, `/logga-in` as the single URL, provider buttons visible but inactive,
the CV name optional with no confirm step), `senior-cto-advisor` (D8 Variant B, D1 Redis, D5 (ii),
the parts order — `docs/reviews/2026-09-17-auth-epic-cto.md`), `dotnet-architect` (the ports and
signatures — `…-architect.md`), `security-auditor` (the attempt budget, the D4 legal basis, the
bindings under "Security bindings" — `…-security.md`), `design-reviewer` (the page form and the
seven code-step states — `…-design.md`)
**Related:** epic [#1732](https://github.com/klasolsson81/jobbliggaren/issues/1732) and its parts
#1733–#1747 · ADR 0017 (custom cookie auth; amended by this ADR: point 7's OAuth-readiness executes
through `AspNetUserLogins`) · ADR 0018 (cookie/CSRF; amended by this ADR: persistent-by-default and
the two dead `ADR 0093` pointers) · ADR 0012/0013 (Identity, separate `AppIdentityDbContext`) ·
ADR 0023 (the Worker has no `ISessionStore`) · ADR 0083 (`RegistrationsOpen` is the kill-switch) ·
ADR 0103 / 0124 (claim-then-send and the cooldown gate are the anti-abuse controls, never a
provider key) · ADR 0132 (the bearer-absence lapse trigger this ADR shares) · ADR 0137 (sv and en
are both product locales) · ADR 0071 (the CV engine stays deterministic; D7 touches only a
requirement) · #1494 (closed by the D4 analysis below) · #1484 (consent never recorded; closed by 1b)
**Measured against:** `C:/tmp/jbl-1733` at `081e4c67`, 2026-09-17; every `file:line` in the four
reports was re-run by the driving session before transcription.

---

## Context

Jobbliggaren's auth is ASP.NET Core Identity with a password, a required display name, a consent
checkbox whose value is discarded (#1484), an email-confirmation link, and opaque Redis sessions
(ADR 0017/0018). Two pages (`/registrera`, `/logga-in`), one "Håll mig inloggad" checkbox, and
re-authentication by password for change-email and delete-account.

Klas's directive of 2026-09-16: *"Vi ska göra om hela auth … Därför ska vi ha en auth sida, inte
2."* One page, OAuth buttons plus one email field, a one-time code or magic link instead of a
password, consent for a new address, no name, "Mina sidor", stay logged in on the same device, OAuth
wired last, *"så få klick och info som möjligt"*. The plan session of 2026-09-17 measured what
exists (the table in #1732), filed the epic and fifteen parts, and took Klas's four answers.

This ADR is part 0: the panel ratifies or amends the ten design decisions D1–D10 before any code
is written, and the later parts cite it. Three things it must carry that the epic could not:

1. **A reversal with conditions.** `DependencyInjection.cs:1658-1676` rejected Identity's
   6-digit "Email" TOTP provider as *"short-lived … and brute-forceable (10^6, stateless)"*. This
   ADR introduces a 6-digit code. The word that carried that rejection was **stateless**, and the
   reversal is a reversal of statelessness, not of the digit count (see "Attempt budget").
2. **The legal basis for persistent login by default.** ADR 0018's amendment of 2026-07-05 chose
   opt-in and cited an "ADR 0093" for the analysis; that number holds a different ADR and the
   analysis exists nowhere (#1494). D4 reverses the opt-in, so the analysis is owed here.
3. **The lapse conditions** for the attempt budget, which is sized for the product as it is today:
   not launched, two accounts, both Klas's, registration closed.

The panel found two epic-body claims false and they are corrected here rather than carried:
`proxy.ts:88-96` documents `Referer` leakage on a page-level `redirect()`, not the SameSite shape
D8 needs; and `IPasswordResetDispatcher.TryEnqueue`'s `bool` does not mean "queued" — under
`BoundedChannelFullMode.DropWrite` it returns `true` on a full queue
(`PasswordResetDispatchChannel.cs:64,83`).

## Decision

### D1 — Challenge, grant and OAuth state live in Redis behind Application ports

**Redis, TTL ≤ 15 min, behind `ILoginChallengeStore`; the consent stamp on `job_seekers` and
provider links in Identity's `AspNetUserLogins` are Postgres.** (CTO: the artefacts' whole
semantics is expiry; `INCR`-before-compare, `DEL` returning 1 on success and `SET NX` on claim are atomic
*because* of Redis; Redis is already the availability dependency of every authenticated request,
so a Postgres challenge would widen the failure surface, not narrow it; and under Art. 5(1)(e)
a self-expiring encrypted address is the data-minimising choice *(false as 1a delivered it; true from Amendment 2026-09-19 (2) on)*.)

**The port exposes the invariant, never the verbs** (architect, CLAUDE.md §2 axis 3):

```csharp
public readonly record struct ChallengeId;                        // SessionId's shape: 128 bit, Base64Url, Reveal()
public enum ChallengeOutcome { Verified, Wrong, Burned, Missing } // expired == Missing
public sealed record ChallengeVerdict { … }                       // factories only: Proof non-null iff Verified,
                                                                  // AttemptsRemaining in 1..MaxAttempts-1 iff Wrong

Task<IssuedCredentials> PutAsync(NewLoginChallenge challenge, CancellationToken ct);
Task<ChallengeVerdict> ConsumeCodeAsync(ChallengeId id, LoginCode presented, CancellationToken ct);
Task<LoginChallengeProof?> ConsumeLinkAsync(LoginLinkToken token, CancellationToken ct);
```

`ConsumeCodeAsync`'s contract, in its XML doc: the counter is incremented **before** the compare, by a
script that does nothing when the record is absent; the record is deleted on a hit and only a `DEL`
that returns 1 yields the proof; `Proof` is non-null **only** on `Verified`; a dummy compare is paid
even when no record exists; a record carrying no code answers like one whose code is wrong. Minting,
hashing, protecting and comparing live in the adapter. How `Wrong/Burned/Missing` are presented is the
handler's policy (see D3). `TryClaimAsync` is 1c's, with `complete`, its only caller, and it is a port of its
own, `IRegistrationClaim`, never a member of `ILoginChallengeStore` (Amendment 2026-09-20).

**`TryClaimAsync` is its own atomic `SET NX`** (`StringSet(..., When.NotExists)` on the registered
`IConnectionMultiplexer` *— from Amendment 2026-09-19 (2) on: `VolatileRedisConnection`*). It **never** reuses `ICooldownGate`: `RedisCooldownGate.cs:26-27` is
read-then-write and says so — a race there costs one extra mail; at `complete` it would cost two
accounts on one address. `RedisCooldownGate` is not changed. The claim is not the home of
uniqueness either: that is the UNIQUE index on the normalised USER NAME, which holds the address only
because both creation paths set `UserName = email`. `RequireUniqueEmail` is a validator that reads before it
writes, and the index on the normalised address is not unique (measured on the box 2026-09-20: `EmailIndex`
non-unique, `UserNameIndex` unique). So D3's registered-meanwhile arm handles the duplicate error even when
the claim was won.

**Record shape:** a Redis hash of two fields — `p`, the DataProtector-protected payload `{email, code,
linkTokenHash}` (`email` is the address the challenge is addressed to, D2; the code and the hash null where
the record carries none), and `a`, the attempt counter. No branch flag is stored: the mail is chosen when the record is written and the outcome is
resolved at proof time (D3). Expiry is the key's TTL.
**Threat model, chosen (security Major 2):** a Redis reader IS in scope. A 6-digit code has a
10⁶ preimage, so an unsalted hash protects nothing against the same reader the address is
encrypted against; therefore **the code is protected with the same DataProtector purpose as the
address**, and only the 128-bit link token is hashed, its hash inside the same protected payload. The
protected code is a confidentiality control and is written as one.
**Keys** follow the delivered cooldown form, versioned: `auth/challenge/v1/{b64url(sha256(id))}` and
its address index `auth/challenge-by-address/v1/{hex}` (1a), `auth/grant/v1/{b64url(sha256(token))}` and
`auth/registration-claim/v1/{hex}` (1c), `auth/challenge-bound/v1/{b64url(sha256(id))}` and its index
`auth/challenge-by-user/v1/{purpose}/{hex}` (3a), `auth/oauth-state/v1/{b64url(sha256(state))}` (6a), `budget/{scope}/v1/{hex}`. No new root
segment beside `session:`; a record-shape change costs a new segment, never a decode crash on live
records.

*(Pointer, 2026-10-05, #1975: two families join this list, `auth/account-email-change/v1/{hex}` and its account index
`auth/account-email-change-by-user/v1/{hex}`, held by a store of their own (ADR 0153 D3). Their record lives 96 hours, so
the TTL in the next paragraph is the login and re-authentication challenges' and is not edited.)*

**TTL 15 min** for code and link (one expiry state). **3 attempts, then the code is burned** — a state of
the code arm only: the record stays until its TTL and its link still signs in (Klas's (A),
security-auditor Q-S1). Code and link share one record, so consuming either removes both — but a wrong
link never consumes the code's three attempts (128 bits needs no attempt budget, and a POSTing scanner
must not burn the user's code), and a record for a subject without an account carries **no link**, so
`/auth/link` cannot succeed for one by construction (magic link for existing accounts only — the
defence is in the record, not in the mail's content).
**The cookie's address is an echo, never an input** (CTO bind 1; security Minor 4): `complete`
uses the proven address from the record. The pin is a test that sends a cookie whose address
differs from the record's and asserts the account is created on the **record's** address — the
reachable bug is a user who changed address in a second tab and would otherwise get an account on
the wrong one.
**`DataProtection:KeyPath` is measured set on the box before 1a goes live** (CTO bind 3). Today
`CreateProtector(` has zero call sites in `src/`; keys persist only when the path is set
(`DependencyInjection.cs:1609-1611`) and persist **unprotected** on the file system (no
`ProtectKeysWith*`), so whoever reads the keyring volume reads every live challenge's address and
code. A lost keyring degrades every live record to the uniform "expired" answer, which is the
right failure. `AddApiDataProtection`'s doc sentence "three token kinds" becomes false in 1a and is
corrected there.
**The mint budget is a counter, not a cooldown:** a small port `IRateBudget.TryConsumeAsync(RateBudgetScope
scope, string subject, ct)`, the scope carrying name, limit and window (Redis `INCR` + `EXPIRE NX` in one
transaction, one key per window, so no key ever exists without a TTL). **The address normaliser has ONE
home:** `RedisCooldownGate.Key`'s `Trim().Normalize().ToUpperInvariant()` is lifted to an internal
shared function that the shipped gate delegates to, and every new hashing site calls it (security
Major 3) — a copy that forgets `ToUpperInvariant` gives 2^k independent windows for one account
(U+017F / NFD, `RedisCooldownGate.cs:43-64`). The lift is pinned by the existing
`RedisCooldownGateTests` sweep, **extended to the new keys** in 1a. `ICooldownGate.cs:16`'s
"lower-invariant" is a wrong comment and is corrected in the same PR.

### D2 — The request path never reads the account

`POST /auth/challenge {email}` = `CanDeliver` → mint `ChallengeId` → **three `IRateBudget` scopes, each
consulted only when the one before admitted, none reading the account** (so they burn at the same rate
for known and unknown addresses): the silent per-address cooldown (a limit-1 scope over
`AuthEmailCooldownOptions.LoginChallengeWindowSeconds`), then the mail budget (refused → no record, no
mail), then the code budget (refused → the request goes on, and the mail carries no code — Klas's (A),
2026-09-19) → `ILoginChallengeDispatcher.Enqueue({challengeId, email, codeBudget, anonIp, ua})` →
uniform 202 `{challengeId}` for known, unknown, cooled and budget-exhausted alike.

**The dispatcher is a second port and a second channel, and it returns `void`** (CTO bind 2,
architect): `ILoginChallengeDispatcher { void Enqueue(LoginChallengeDispatch) }`, its own bounded
channel instance with its own capacity and its own drop log event-id, so a forgot-password flood
cannot silently drop logins now that mail is a hard dependency of login. `IPasswordResetDispatcher`
is untouched; the DRY lives in Infrastructure as an `internal abstract BoundedDispatchChannel<T>`.
No endpoint branches on an enqueue result — there is none.

**The consumer always writes a record** (otherwise "burned" vs "never existed" is an oracle), before it
sends, classifies the address (`LoginSubjectResolver`: no account, active, pending deletion, profile
missing) and sends at most ONE mail. **The record and the mail are addressed to the account's OWN stored
spelling when a row holds the submitted address, and to the submitted spelling otherwise** (Amendment
2026-09-21). An active account within its code budget → code + link; past it → link
only; no account → the closed-registration notice, no credential, in 1a — the
new-account code arm is 1c's (#1737); a missing profile → its record and no mail (Amendment 2026-09-20);
pending deletion → the pending-erasure notice, no credential (amended by #1977 below). Redis down →
uniform 503 through `StoreUnavailableException` (`Program.cs`, the shipped pattern).

**The consumer registers in the Api composition only** (ADR 0023): inside `AddIdentityAndSessions`,
never `AddCoreIdentityForWorker`. Two structural reasons, both measured: it needs
`IDataProtectionProvider` (only `AddApiDataProtection` registers one) and `ISessionStore`. **No
existing guard catches a mis-registration** — `WorkerLayerTests` scans the Worker assembly, the
consumer lives in Infrastructure, and the Worker runs `ValidateOnBuild = false`
(`Worker/Program.cs:50`). 1a adds the test pair from `AuthOptionsValidatorTests.cs:220-241` for the
new port and its hosted service: positive on `AddIdentityAndSessions`, negative on
`AddCoreIdentityForWorker`. The
residual — a hand-written line in `Worker/Program.cs` — is caught by nothing but a reader.

The flow's position lives in `__Host-jobbliggaren_login`, an httpOnly `SameSite=Strict` cookie set
only by Server Actions and never in a URL: in its code phase the `challengeId` and the address as
typed, for at most 15 minutes (Amendment 2026-09-21 (3) has the phases). The link path carries its
own token, and its GET never reads this cookie; the press, a same-site POST, reads it for the return path only
(narrowed by Amendment 2026-10-10, #2094).

### D3 — Verify, then branch after proof

`POST /auth/challenge/verify {challengeId, code}`. **The cookie holder is told which of
`wrong` / `expired` / `burned` happened** (design B1, option (a)): the holder minted the challenge
themselves, a record was always written, so the distinction carries no account-existence
information — that branch stays hidden until the inbox is proven. `Missing` is presented as
`expired`, and expiry is not its only cause: a successful consume on either arm, a newer challenge the
code budget admitted, a cooled or over-budget request whose id never had a record, a dropped enqueue,
a verify that outruns the consumer, and a lost keyring all answer the same way. A dummy constant-time
compare is paid on every path. **Success is resolved at proof time, by one function the code and the
link share:** an active account whose own stored address is the proven one → `{outcome:"signedIn",
sessionId}`, a `Persistent` session; pending deletion → `{outcome:"pendingDeletion",
permanentDeletionDate}`; no account or a missing profile → `{outcome:"registrationClosed"}`, both without a
session (1a). A proof whose address is another spelling than the resolved account's own is answered like an
address that can neither log in nor register: `registrationClosed` while registration is closed
(Amendment 2026-09-21), `accountUnavailable` while it is open. 1c adds, while registration is open:
`{outcome:"consentRequired", grantToken}` for an address without an account proven by its CODE, and
`{outcome:"accountUnavailable"}` for a missing profile on either arm and for an address without an account
proven by a LINK (the table is in Amendment 2026-09-20).
`pendingDeletion` never restores the account through login. The 30-day product grace is untouched;
restoration and cancellation are unavailable (#1977 amendment below).

**Grants are ONE port with `purpose` as an enum, the bindings asserted inside `Redeem`**
(architect). `IssueAsync(GrantSubject subject)` returns a minted `GrantToken` (the adapter mints, protects and
fixes the TTL, as `PutAsync` does); `RedeemAsync(token, GrantAssertion expected)` does `GETDEL` and returns
`null` for unknown, expired, unreadable, wrong purpose and wrong binding alike, so no handler compares and none
can forget. A purpose whose whole job is to CARRY its binding — `LoginComplete`, whose proven address the caller
of `complete` does not hold (D1's "the record's address wins over the cookie's") — is redeemed with
`GrantAssertion.Bearer(purpose)`, which refuses any purpose not declared bearer-bound; every other purpose is
redeemed with `GrantAssertion.Of(binding)` and asserted by record equality. `GrantPurpose` shipped in 1c with its
one member, `LoginComplete = 1`; 3a added `Reauthentication(userId) = 2` and `ChangeEmail(userId, newEmail) = 3`. TTL
10 min, single use.

`POST /auth/challenge/complete {grantToken, acceptTerms}` → the kill-switch, before any Redis call → redeem
the grant → `TryClaimAsync`, AFTER the redeem (a loser still holding a live grant could retry into the winner's
account) → re-check existence through `LoginSubjectResolver` (registered meanwhile → the outcome function
answers for that account; the duplicate error is handled even when the claim was won) →
`CreatePasswordlessUserAsync` → `JobSeeker.Register(userId, TermsAcceptance, clock)` → one explicit
save of the profile and the `User.AccountCreated` audit row → the outcome function, so a `Persistent` session.
**No `AspNetUsers` or `job_seekers` row is written before the acceptance exists — on the code path
and on the OAuth path** (security Major 6): an external identity waits in the grant record and
expires with it if the user abandons the consent step. Holding `sub` + address before acceptance is
Art. 6(1)(b) second limb (steps at the data subject's request prior to a contract) and holds only
while nothing is written durably.

`POST /auth/link {token}` consumes the link and ends in the same outcome function. A session is
audited as today's login audits one, with the method (`Code`/`Link`) added to `login_succeeded`;
`login_challenge_issued` only for an address with an account, off the request path; a first proof of
an unconfirmed inbox also writes an `audit_log` row (D10).

**The challenge path never calls `IsLockedOutAsync` / `AccessFailedAsync`** — its anti-automation
is the 3-attempt burn plus the mint budget, never Identity's lockout. And **1c closes three holes the
password surface leaves open until 5a** (architect, security Major 11; the third bound by
`security-auditor` in 1c's pre-code form round, 2026-09-20): `ValidateCredentialsAsync` returns
`InvalidCredentials` on a null `PasswordHash` **before** `IsLockedOutAsync`/`CheckPasswordAsync`, paying
the timing equalizer (before 1c the failure was counted, and anyone who knew the address could lock a
passwordless account for 15 min); `TryPreparePasswordResetAsync` returns `null` for a null-hash user
(before 1c it would have given a passwordless account a password, making "passwordless" a starting
state rather than an invariant); and `ResetPasswordAsync` refuses a null-hash user with the uniform
token failure, so the invariant does not rest on every password-removal path rotating the security
stamp. Byte-identical responses; no new oracle.

### D4 — Sessions persistent by default

Every passwordless login issues `Persistent` (30 d sliding / 180 d cap / 24 h rotation,
`SessionStoreOptions.cs`); the cookie always carries Max-Age 180 d; the "Håll mig inloggad" checkbox
goes. **The effective default for an inactive device is 30 days, not 180**. **The disclosure sits on
every step that creates a session** — `/logga-in/kod`, `/logga-in/villkor` and the link landing
`/logga-in/lank` — directly above the primary button,
`text-body-sm text-text-primary`, never in a footer and never behind a link (design B3):
*"Du förblir inloggad på den här enheten i upp till 180 dagar. Logga ut finns på varje inloggad
sida."* Backend issues `Persistent` in 1a; `setSessionCookie(id, true)` and
the cookie-policy copy (`content-legal.json:330`) land together in **part 2**, and 1a does not claim
persistent-by-default is delivered (CTO's wording correction). The `Session` profile becomes dead and
is retired in a later PR; `Legacy` untouched. Logout stays the shared-device remedy.

**Legal-basis analysis (security-auditor's text, verbatim — this is what closes #1494):**

> **Frågan.** ADR 0018 `Amendment 2026-07-05` gjorde persistent login till ett opt-in med hänvisning till Art. 25(2) och till en "ADR 0093" som aldrig skrevs (#1494). D4 vänder valet till persistent-by-default på controller-beslut (Klas 2026-09-16). Grunden nedan är den som saknades.
>
> **1. Kakans existens har aldrig varit frågan.** Sessionskakan är *strikt nödvändig* för en tjänst användaren uttryckligen begärt — ePrivacy Art. 5(3)/LEK 6 kap. 18 § andra stycket *(corrected in Amendment 2026-09-27 (19): that is the repealed Act (2003:389); the provision now sits in lagen (2022:482) om elektronisk kommunikation, section not cited)*, WP29 WP194 kriterium B (authentication cookies). Inget samtycke, ingen banner. Det som 2026-07-05 låg till grund för opt-in är **varaktigheten**: WP194 §3.2 undantar autentiseringskakan som *sessionskaka*, och behandlar en kvarstående "kom-ihåg-mig"-kaka som något som kräver en informerad, positiv handling av användaren.
>
> **2. Den positiva handlingen finns kvar, den har bytt form.** Under passwordless är själva inloggningen en aktiv handling per enhet (adress + kod ur egen inkorg). Kravet uppfylls om — och bara om — persistensen **uppges där handlingen görs**: kodsteget och samtyckessteget säger i klartext att man förblir inloggad på enheten i upp till 180 dagar och att Logga ut är kvar på varje sida. Detta är en argumenterbar position, inte en självklar; ADR 0142 ska skriva den som argumenterbar.
>
> **3. Art. 25(2) besvaras, inte kringgås — för att ändamålet har bytts ut.** 25(2) mäter nödvändighet mot ändamålet, inklusive lagringstid. Under lösenord kostade en ominloggning noll extra behandling, och 24 h var därför det minimerande valet. **Under D4 kostar varje ominloggning ett mejl med adressen genom biträdet (Scaleway, fr-par), en ny PII-post i Redis, och en klickträning på inloggningslänkar som ökar phishing-känsligheten.** En 24-timmarsdefault innebär ≈1 kodmejl per användare och dygn; 180 dagar innebär ≈1/180. Persistens är därmed **det dataminimerande valet under det nya ändamålet** — och det är precis den omvändning 25(2) kräver att man motiverar snarare än påstår.
>
> **4. Proportionaliteten bärs av levererade, mätta kontroller.** `Persistent` = 30 d **glidande** fönster + 180 d absolut tak + rotation av session-id var 24:e timme (`SessionStoreOptions.cs:39-43`); `__Host-` + HttpOnly + Secure + SameSite=Strict (`session.ts:88-93`); serverside-återkallelse med per-user-index och tombstone. **Den effektiva defaulten för en inaktiv enhet är 30 dagar, inte 180** — och 30, inte 180, är talet analysen ska föra fram.
>
> **5. Residualen, namngiven.** En användare på delad dator som inte loggar ut är inloggad i upp till 30 dagars inaktivitet, där hen tidigare loggades ut vid webbläsarstängning. Remedy är **copyn plus Logga ut på varje sida**, och copyn (`content-legal.json` rad 330 + inloggningssidan) landar i **samma PR som `setSessionCookie(id, true)`** (del 2, per CTO:ns formuleringsrättelse). Beslutet fattas under Art. 24(1) med risken utskriven; det är inte ett påstående om att opt-in var fel.
>
> **6. ADR 0018 rättas, inte bara upphävs.** Amendmentets **två** `ADR 0093`-pekare (rad 155 och 179) pekar på en fil som inte finns. ADR 0142:s 0018-amendment ska **stryka eller peka om båda** — ett upphävt beslut med död pekare till sin motivering är sämre än endera.

The position in point 2 is argued, not self-evident, and this ADR records it as argued. The two
numbers the 2026-07-05 amendment pointed at "ADR 0093" for are carried here: 180 days is the
absolute cap because it sits under CNIL's 13-month cookie ceiling (`SessionStoreOptions.cs`, web-check
2026-07-04), and rotation every 24 h is the condition under which a reach above 30 days was
accepted at all (security C3/COND-1, #481) — a captured token's replay window collapses to the
rotation interval.

### D5 — Re-authentication by code, not password: two codes, two inboxes

**Option (ii)** (CTO): a re-auth code to the **current** address (`GrantPurpose.Reauthentication`,
bound to `userId`) **and** a code to the new address (bound to `(userId, newEmail)`), plus the notice
to the old address as the detection channel. After D4 the session cookie is the only credential and
it lives 180 days; option (i) — one code to the new address — would let a stolen session repoint the
recovery vector to the attacker's inbox, which is permanent takeover with detection sold as
prevention. Option (iii) — re-auth plus today's DataProtector confirmation link — would keep two
inbox-proof mechanisms and leave #706 open. Between PR 3's deploy and PR 4's the delivered state WAS
(iii), transiently: a grant re-authentication in front of the old mailed link. PR 4 removed it; the
rejection stands on DRY and is not reopened by the interval.

Order: re-auth against the current address runs **first** and refuses before anything is minted.
`IReauthenticatingRequest.Password` is renamed to a purpose-scoped grant (`string? ReauthGrant`);
`ReauthenticationTripwireTests` pins nothing about the member name (its three assertions are the
marker, the validator, and the behavior's namespace — measured) and only its prose is corrected.
`ReauthenticationService.VerifyCurrentUserPasswordAsync` → `VerifyCurrentUserGrantAsync`; the
soft-delete gate (#1349) stays verbatim; the `EmailNotConfirmed` normalisation sentence is deleted,
not rewritten. The marker has THREE implementers, not two: `DeleteAccountCommand`, `ChangeEmailCommand`
and `ChangePasswordCommand`, on which `ReauthenticationTripwireTests`' name pattern forces the marker;
that one carries `ReauthGrant` BESIDE `CurrentPassword`, because Identity's `ChangePasswordAsync`
requires the argument, until 5a removes the surface. "Så få klick som möjligt" is the directive about the
login funnel; changing the recovery vector is rare and its failure is permanent — two inboxes is two
sends, which is arithmetic.

#### Amendment 2026-09-21 (4) (#1739, part 3a) — the form as decided, and the substrate as delivered

*Decided before code by `dotnet-architect`, `security-auditor` and `senior-cto-advisor`
(`docs/reviews/2026-09-21-1739-form-{architect,security,cto}.md`, local review files).* The sentences in D1, D3,
"Attempt budget" and "Implementation status" that the round contradicted were corrected in place; this block records
why. What PRs 3 and 4 deliver is written into this ADR when they deliver it.

**Four PRs, the order binding (CTO).** 1. The address-swap write order, alone and first, as a repair to delivered
code (#1790, below). 2. The substrate: purpose-bound challenges, the two grant purposes, the budget scopes. It is
inert when deployed, because nothing consumes it. 3. Re-authentication becomes a grant; from its deploy until 3b's,
the delivered frontend's delete-account, change-password and change-email will answer 400, because it still sends a
password. The box holds two accounts, both the controller's own, and registration is closed (measured 2026-09-21),
so no data subject meets that window; it is declared here and is not an accepted risk. 4. Change-email proves both
inboxes with codes and retires the mailed link. `POST /auth/verify` is to be retired in PR 3 (D9's migration rule
already named 3a for it). `IReauthenticatingRequest` has THREE implementers, not the two D5 names: `ChangePasswordCommand`
is the third, the tripwire's name pattern forces the marker on it, and it is to carry the grant beside the current
password until 5a removes the surface.

**The address swap takes the unique index first (#1790).** The unique index is on the normalised user name; the
e-mail index is not unique, `RequireUniqueEmail` reads before it writes, and login resolves an account by its
e-mail. `ConfirmChangeEmailAsync` wrote the address first and the user name last, and only logged a failed second
write, so two swaps racing to one address could both take it (`security-auditor`, Blocker against this part's form;
the race predates 3a). The user name is now written first and its refusal is fatal, and the mailed token is verified
explicitly before any write, because the user-name write rotates the security stamp. Measured: a real race reaches
the index and arrives as a `DbUpdateException`.

**A bound challenge carries the user id, in a key family of its own** (`dotnet-architect`). With no user id in the
record, the holder of a
hijacked session for a victim could present the challenge id and code of the attacker's OWN re-authentication,
proven in the attacker's own inbox, and be granted the victim's. So the record changes shape, and D1's rule applies:
a record-shape change costs a new segment. `auth/challenge/v1/` keeps its exact form, so a rollback cannot read a
bound record as a login record. The payload has no link field, so a bound challenge cannot carry one; each purpose
protects under its own sub-purpose; and the STORE compares the record's user id with the caller's. Another purpose
and another user are both answered `Missing`, never `Wrong`, because `Wrong` carries the owner's remaining attempts;
the attempt is spent either way, since the counter is incremented before anything is compared and the user id sits
inside the protected payload. The index is keyed on the user and the purpose, never on the address, so an anonymous
`POST /auth/challenge` for an account's address cannot burn its owner's re-authentication, nor the reverse. The port
gained two members beside the login challenge's three, whose signatures are unchanged; a third kind of challenge is
the signal to split the port.

**The budgets (security-auditor).** Under "same store, same budget" anyone who knows an address could
spend its ten daily login codes anonymously; past that budget the mail carries a link only (Klas's (A)), and a link
yields a session, never a re-authentication. The owner's account deletion (Art. 17) and address change (Art. 16)
would be blockable for a day by a stranger. So the cooldown and the code budget of a re-authentication are keyed by
the USER id, which only a holder of the session can spend. A per-user daily cap on new target addresses (5 / 24 h) bounds the
bounce surface the 60-second cooldown alone would leave at one made-up address a minute. `VolatileAclBudgetScopeParityTests` fails when the scopes the application declares and
the families in `deploy/redis/volatile.acl.template` differ.

**Lapse trigger 5 fires, and was re-run before first use.** `reauth-codes` is a new mint budget. Per account: at most
10 re-authentication codes per 24 h, 3 attempts each, 10⁻⁶ per attempt, so **0.003 %/day and 1.089 %/year**, the
login arm's own figures (`security-auditor`'s arithmetic, 2026-09-21). What differs is the attacker's position: the
guess is only available to someone who ALREADY holds a live session on the account, so the code is a second factor
on a sensitive operation and not a way in. The figure is arithmetic for an account under sustained attack from
inside its own session, not an observation.

**The acceptance line of #1739 that asked for "audit rows as today (`reauth_succeeded` / `_failed`)" rested on a
false premise:** no such event existed anywhere, and a failed re-authentication deliberately writes nothing, since
the behavior sits before the unit of work and the audit stage. PR 3 added two ops-log lines, written from the
service and never from the behavior, carrying the user id and the purpose and never an address, a code or a token
(`security-auditor`): `reauthentication_succeeded` and `reauthentication_failed`. `audit_log` rows were ruled out: a
failure row contradicts the behavior's placement, and a success row duplicates the operation's own.

**Re-authentication is a grant (PR 3).** Two authenticated routes, `POST /auth/reauth` and `POST /auth/reauth/verify`:
the first reads the account's own address from the session's user, never from the client, and answers only the
challenge id, which appears in no log line and no URL; the second presents the code with the binding
`(Reauthentication, userId)` and answers a grant, never a session — the handlers reach neither the outcome
function nor the session store (`ReauthenticationChainTests`). The gates on the request, cheapest first and each
spent only when the one before admitted: the sender's capability (503), the per-user cooldown (409), the shared
per-address mail budget (409 with the cooldown's own code, on purpose), the per-user code budget (409, terminal:
no link to fall back to), then the record and a synchronous send. The two per-user budgets are keyed by the user
id and never the address, pinned on the handler. `IReauthenticatingRequest.Password` became `ReauthGrant` on all
three implementers; `ReauthenticationService` takes `IGrantStore` in place of `IUserAccountService` and redeems
with `GrantAssertion.Of(new Reauthentication(userId))`, so it compares nothing itself; the grant payload is padded
to one ceiling for every purpose. **The declared window, and why it is a non-finding.** From this PR's deploy
until 3b's, the delivered frontend still sends a password on three flows — delete-account, change-email and
change-password — and each answers 400 (`ReauthGrant` binds null; the validator refuses before anything is
redeemed), never a false wrong-password claim. The box holds two accounts, both the controller's own, and
registration is closed; that reading was taken 2026-09-21 and re-taken at this PR, read-only on the box
2026-09-22T00:23:31Z: 2 rows in `AspNetUsers`, 2 the controller's; `Auth__RegistrationsOpen=false`, 1 line. No
data subject meets the
window, so it is a non-finding: no §9.6 (3) acceptance, no Klas grant, no signature. The three Playwright
tests of the delete flow were `test.fixme` naming #1740 until 3b's PR B (Amendment 2026-09-23 (6)).

**Change-email proves both inboxes (PR 4).** Three authenticated routes. `POST /auth/change-email` redeems a
re-authentication grant in the behavior, as before; the handler then runs, each gate spent only when the one before
admitted: the sender's capability (503), the per-user cooldown (409), the per-user daily cap on new addresses,
5 / 24 h (409, its own code), the per-address target cooldown and the per-address daily cap, 3 codes / 24 h, both shared
between users (409 with the user cooldown's code, so the caller is not told that someone else asked for the
address), the address storable (400) and free as an
address or as a user name (409 `Auth.EmailTaken`), then a record bound to `(ChangeEmail, userId)` and addressed to the
new address, and the `AddressChangeCode` mail, synchronously; the answer is 202 with the challenge id. The login arm's
per-address mail budget is not consulted, because the public login arm spends it anonymously before any lookup
(`security-auditor`). `POST /auth/change-email/verify` presents the code with that binding and answers a
`ChangeEmail(userId, provenAddress)` grant, never a session. `POST /auth/change-email/confirm` redeems it with
`GrantAssertion.Of(new ChangeEmail(userId, newEmail))`, moves the account through `SwapConfirmedAddressAsync` in
#1790's order, verifying no token of its own, notifies the old address, and then, as `/change-password` does,
invalidates every session and issues this device a fresh one with its lifetime. An address taken by then is 409
`Auth.EmailTaken`; an unusable grant is 410. `AddressSwapCallerTests` pins the three files that name the swap.

*(Pointer, 2026-10-05, #1975: "the three files" named the port, the adapter and the confirm handler. Since the swap's
caller was extracted, the third is `ConfirmedAddressSwap`, the one caller every completed address change goes through,
and `AddressSwapCallerTests` also pins by constructor the two handlers that take it: this step's confirm, and the
completion of an address change an administrator started (ADR 0153 D7). The sentence above is not edited.)*

**The mailed link is retired, and the re-authentication request's mail-budget gate with it.** The public
`POST /auth/confirm-email-change`, the `/bekrafta-epost` page, `SendEmailChangeConfirmationAsync` and its template are
deleted, so the token in a query string that #706 tracked is no longer minted. `delete email` stays in the
Caddyfile's query filter for good: a link sent before the retirement can still be opened from an old inbox, and no
measurement can show that none is left (`security-auditor`). `CaddyfileTokenScrubbingPinTests` holds it as a retired
parameter. The re-authentication request no longer consults the per-address mail budget either (`security-auditor`,
a Minor against PR 3, routed into this PR by `senior-cto-advisor`): anyone who knows the address could spend it
anonymously and hold the owner's re-authentication off. The two change-email `cd/` cooldowns left the persistent
Redis and its ACL. The privacy policy said the new address gets a confirmation link; it now says a code, and
`privacy.updated` and `TermsAcceptance.CurrentPrivacyPolicyVersion` moved together (`security-auditor`).

**Lapse trigger 5 fired again, and was re-run (PR 4).** Two mint budgets changed. Re-authentication lost the
per-address mail cap; `reauth-codes`, 10 / 24 h per user, was already the binding one, so the figures stand at
0.003 %/day and 1.089 %/year. The change-email code is new, and a correct guess would attach an address whose owner
never read the code to the guesser's account. Per new address, whoever asks, at most 3 codes per 24 h, 3 attempts
each: 9 guesses a day, so 0.0009 %/day and 0.328 %/year however many accounts guess (`security-auditor`, PR 4's
panel). Arithmetic, re-taken 2026-09-22, not an observation.

### D6 — The consent record: a contract stamp, not Art. 7 consent

`TermsAcceptance` is a Domain value object (`JobSeekers/TermsAcceptance.cs`, a `sealed record`,
with the version constants and one total factory, `AcceptCurrent(IDateTimeProvider clock)` —
corrected 2026-09-17, amendment below). `JobSeeker.Register(Guid userId, TermsAcceptance acceptance,
IDateTimeProvider clock)` (its name parameter left in 4a's PR B, D7) **replaces** the current signature — not an
overload, so the consent-less path stops being callable (§2.2); the cost is one call site in `src/`
(`RegisterCommandHandler.cs`) plus every test call site, swept by the compiler in one mechanical
commit and counted in the PR body with `git grep -c 'JobSeeker\.Register(' -- src tests` plus the calls split before `.Register(`,
`git grep -n -B1 -E '^\s*\.Register\(' -- src tests` read for `JobSeeker`. Mapped as
`OwnsOne(...)` + `Navigation(...).IsRequired(false)` →
three nullable columns `terms_accepted_at`, `terms_version`, `privacy_policy_version` on
`job_seekers` (parity with `Preferences`; not `ToJson` — an Art. 7(1)-grade record is queryable).
Nullable only for the two pre-existing rows; **NOT NULL for every row written after 1b** is a
property the write paths must hold, not a factory convention (security Major 6).

**Naming is deliberate:** `terms_accepted_at` is right — this is contract formation (Art. 6(1)(b)),
not consent in the Art. 7 sense, and `consent_*` would imply an Art. 7(3) withdrawal right that does
not exist. `privacy_policy_version` stamps an **Art. 13 notice version** for Art. 5(2)
accountability, never an acceptance fact: the checkbox accepts **the terms**; the privacy policy is
linked as read in a sibling sentence, never "godkänner … och integritetspolicyn".

**The versions live in Domain** as constants on `TermsAcceptance` (Domain reads no files; the
aggregate is the only thing that can refuse an old version). The value is the ISO date already in
the copy. Parity with `messages/{sv,en}/content-legal.json` (`terms.updated`, `privacy.updated`) is
pinned by a test in the form of `ContactAddressMatchesPublishedContactTests` — walk to the repo root,
parse the prose, assert it **ends with** the Domain constant, both locales.

**The Art. 13 notice moves with the collection point** (security Major 8, design Minor 1): the
address is collected on `/logga-in`, so the same link line the `/registrera` checkbox carries today
sits under the email field as a second hint row — *"Så behandlar vi din e-postadress:
integritetspolicyn."* — no new separate notice.

#### Amendment 2026-09-17 (#1736, part 1b) — the form as delivered, and three corrections above

*Decided by `dotnet-architect` (`docs/reviews/2026-09-17-1736-architect-form.md`) and
`senior-cto-advisor` (`docs/reviews/2026-09-17-1736-cto-signature.md`), both before code.*

**Three sentences in D6 were corrected in place today, and this records why.** (1) The value object is
a `sealed record`, not the `readonly record struct` first written: `OwnsOne` requires a reference type,
so the two halves of the sentence could not both hold, and D6's own "parity with `Preferences`" ground
— `Preferences` is a `sealed record` — picks the class. (2) The factory is **total**:
`TermsAcceptance.AcceptCurrent(IDateTimeProvider clock)` stamps the two Domain constants at the clock's
now. No request in this epic carries the version the user saw — registration and the code-step
`complete` both send a bool — so a `Result`-returning `Create(termsVersion, privacyPolicyVersion,
acceptedAt)` would ship with one caller passing the constants and a failure branch no caller reaches;
it is **deferred to the part that first carries a version, as scheduling, not omitted**. The known-set
refusal has nothing to refuse until then. (3) The cost sentence counted `src/` and called the test side
one file; every test call site is swept, by the compiler, in one mechanical commit, and the count is a
PR-body fact with its regeneration command rather than a number frozen here.

**Also bound.** `Register` refuses a null acceptance with `JobSeeker.TermsAcceptanceRequired` after the
`userId` guard — the non-nullable parameter is defended at runtime the way `Guid.Empty` already is.
The API refuses `acceptTerms=false` in `RegisterCommandValidator` (`Equal(true)`, no default on the
command member, so an omitted field binds to `false` and is refused): the validation behavior runs
before the handler and so before `CreateUserAsync`, leaving no Identity user behind and reading nothing
but the flag. The aggregate's refusal and the validator's are two propositions, not one rule in two
homes. `JobSeekerRegisteredDomainEvent` carries no versions: **the row is the Art. 5(2) accountability
record**, the event announces that a registration happened. The three columns are all-or-nothing at
the database (`ck_job_seekers_terms_all_or_none`, `num_nonnulls(…) IN (0, 3)`): the optional owned
mapping reads "no stamp" from all three NULL, and the constraint holds that sentinel where raw SQL
lives (security-auditor, PR #1751). When the terms change, re-acceptance is recorded **append-only** —
a row per acceptance — never by overwriting these three columns; the shape is named here so the first
terms bump does not reach for the overwrite that would delete the earlier Art. 5(2) evidence. The
parity pin lives in Domain.UnitTests
with the walk-up shared through `tests/Shared/ContentLegalMessages.cs`; it reads `terms.updated` and
`privacy.updated` by path, never by a file-wide sweep — the file carries five `updated` dates.

**The signature conflict with the issue bodies is resolved for this ADR.** #1736's body and #1741's
body wrote `Register` without `displayName`; both were filed before this ADR was ratified. The ADR
governs and the bodies were corrected on 2026-09-17: `DisplayName` stays required and validated until
4a, which also owns the fate of the parameter and of the event's non-nullable `DisplayName`. *(From #1737's
second PR on, 2026-09-21: the EXPAND half moved into 1c — see D7. From 4a's PR B on, `Register` takes no
name and the event carries none: Amendment 2026-09-23 (7).)*

### D7 — The account has no name and the CV stops requiring one

`Resume.FullNameRequired` is removed from `Create`/`ValidateContent`; auto-promote maps `null`;
B3's canonical arm stops grading a name the system never stores; the `PersonnummerInAccountName`
arm becomes unreachable; the parsed contact name is still never used (the 2026-07-16 bind stands).
Nullable-first (4a), drop (4b). The avatar becomes a neutral account icon labelled "Mina sidor"
(form in "Page form").

**The expand half ships with 1c, not 4a** (`senior-cto-advisor`, 2026-09-20; Klas the same day: "Ja – egen
liten PR 2"). `complete` carries no name and `JobSeeker.Register` refused a blank one, while 4a was sequenced
after 1c, so the epic's own order could not be built. 1c's second PR therefore makes
`job_seekers.display_name` nullable (migration `DisplayNameNullable`), lets `Register` store an absent name
while a given name still runs `ValidateDisplayName` inside the aggregate, makes the event's and
`JobSeekerProfileDto`'s name nullable, and makes the FE profile read tolerate `null`. At 1c `ValidateDisplayName`
still refused an absent name, so the password path and `UpdateDisplayName` were unchanged. Everything in the
paragraph above stays 4a's. Until 4a, an account without a name cannot promote an imported CV: the gate
answers `IncompleteContent`, and the only copy the user is shown for it tells her to complete the entries
in the file and upload it again, while the file is clean. 4a closes
that; it is a #734 launch condition, written into #734's table (row 7, 2026-09-21) and into #1741.

#### Amendment 2026-09-22 (#1741, part 4a) — the CV half, and how 4a ships

4a ships in eight PRs (`senior-cto-advisor`, #1741's form round; the ruling is #1741 comment 5783718789, and its
follow-ups added DX and DX2; PR B's form round added B0, #1741 comment 5796245153):
**A0** the frontend's read schema accepts an absent name, merged first so that a revert of the writer cannot
leave the CVs it wrote unreadable; **V1** the preamble's hard cut never ends inside a digit run; **DX** a DOCX line
break ends a line and a tab separates its neighbours, a Major security-auditor found in V1's review, merged
before A; **DX2** (#1801) a DOCX text box starts its own line and an inline object separates its neighbours, a
Major security-auditor found in DX's review, merged before A; **A** the CV half
below, merged once V1 is merged and A0 is live; **RP** the verbatim period strings join the personnummer guard's
field list, independent of the rest; **B0** the frontend's profile read accepts a payload without the `displayName` key, merged and live
before B, since the release builds each image in its own cell and the box can run a new api beside an old web;
**B** the account half, after 3b (#1740). No part of 4a carries a migration:
the CV content is the encrypted `content_enc` shadow, and `display_name` has been nullable since 1c's second PR.

The CV half, as delivered:

1. **The token is retired in two steps.** The backend member `AutoPromoteBlockReason.PersonnummerInAccountName`
   is deleted in A. The frontend's zod member and its copy follow in B, since they sit in 3b's
   files, so between A and B the frontend accepts a superset of what the backend sends (the
   `UnclassifiedPreamble` precedent).
2. **The DQ6 guard stays, and a hit reports `PersonnummerPresent`.** D7's "unreachable" applies to the token,
   not to the guard: the gate runs today's scanner over a parse whose stored scan outcome is the import-time one,
   so a widened scanner can flag an older parse. Every `CreateFromParsed` caller must also call the guard (the
   architecture tripwire).
3. **V1 is closed at its source, as a precondition of A.** The preamble's hard cut at `MaxPreambleChars` could
   end inside a digit run that the whole-text scan had rejected, and leave a personnummer in the carrier that the
   import scan never saw. With point 2, that would have reported a personnummer the file does not hold as one.
4. **The review stops grading a name on the canonical arm.** B3 neither misses nor claims a name there. B1 reads
   the contact section each arm detected (the linearizer's on the canonical arm, the parse's contact confidence
   on the staging arm) instead of `FullName || Email`.

**#734 row 7 is met by A** (Klas, 2026-09-22: "Uppfylld efter PR A"), measured live by a NEW import from an
account without a name, since auto-promote runs only in the import request. The 4b gate below still covers all
of 4a, B included.

#### Amendment 2026-09-23 (7) (#1741, part 4a, PR B) — the account half, and the corrections above

*Decided in PR B's own form round: `dotnet-architect`, `security-auditor` and `design-reviewer`, then
`senior-cto-advisor`, who decided without escalation (#1741 comment 5796245153).* The sentences above that B
made false were corrected in place; this block records why. With B, all of 4a is merged.

**What the account half removes.** `JobSeeker.Register(Guid userId, TermsAcceptance acceptance,
IDateTimeProvider clock)` takes no name, and `JobSeekerRegisteredDomainEvent` carries none. `UpdateDisplayName`,
`ValidateDisplayName`, `MaxDisplayNameLength` and the three `JobSeeker.DisplayName*` codes went with their last
callers; so did the password path's `RegisterCommand.DisplayName`, its validator rule and its pre-check.
`UpdateMyProfileCommand` takes the language only, `JobSeekerProfileDto` carries no name, and the web neither
reads nor shows one. The `/oversikt` kicker is removed rather than rewritten to the address (`design-reviewer`:
a mono, uppercase, 11 px address fails WCAG 1.4.10 at 320 px and the 14 px floor, and the shell's Mina sidor
popup already shows it). The frontend's `PersonnummerInAccountName` left with it (point 1 above). The
personnummer scan on the name left in the same commit as the last writer, never before it (`security-auditor`).
The `DisplayName` property and its EF row left in 4b's first PR, one deploy before the column (Amendment
2026-09-24 (8)), and the one test seam that writes a legacy name (`tests/Shared/LegacyAccountName.cs`) names
`JobSeekerTests.DisplayName_HasNoWritePathOnTheAggregate` and the retired actors. The
password path's frontend (`RegisterForm`, `registerAction`) stays until 5a (C1) and sends a key the endpoint
ignores.

**B0 went first** (#1816). A new api beside an old web is a reachable state: `release-images.yml` builds each
image in its own matrix cell and the box runs `:latest`. So the web's profile read accepted a payload without
`displayName` before the backend stopped sending it, and B's `agents-done` waited until B0's web image was
measured running on the box.

**Copy follows data, refined** (`senior-cto-advisor`, Q2 (c); the strings are `security-auditor`'s): a mention
of data follows the data, and a mention of a purpose follows the purpose. B strikes "Visningsnamn" from the
privacy policy's purpose sentence, since its purpose, the greeting, ends here; `privacy.updated` and
`CurrentPrivacyPolicyVersion` moved to 2026-09-23 together. The stored-data sentence keeps "visningsnamn" and
the Art. 30 register keeps `display_name` until 4b drops the column.

**Legacy CVs: no scrub.** CVs auto-promoted before PR A carry the account name in their encrypted content and
render it. The set is closed, since nothing has written the name into a CV since `69983af5`, and a scrub would
rewrite CV content without a propose-and-approve diff (AGENTS.md §5). **The reading**, read-only on the box,
counted and never printed, 2026-09-23T12:49:27Z: 6 `resumes` rows with `origin = 'Import' AND created_at <
2026-09-23T08:47:47Z`, 1 live and 5 soft-deleted, each with its auto-promote audit row, none created after
PR A, all the controller's. The selector is the origin and the date, never the audit event, whose partitions
drop after 90 days. A soft-deleted CV keeps its content until the account is deleted, which is #1528.

**From B's deploy to 4b: a declared non-finding, not an acceptance** (no §9.6 (3), no Klas grant, no
signature). (a) No writer of `job_seekers.display_name` exists after B, whatever the #734 flip does. (b) **The
reading**, taken fresh at the end of B's content, read-only, counted and never printed, 2026-09-23T16:26:27Z:
`identity."AspNetUsers"` 2 rows, both the controller's; `job_seekers` 2, both named; 0 named rows whose
account is not the controller's; `Auth__RegistrationsOpen=false`, 1 line and the only one. This block is its
home. (c) Any non-null `display_name` whose account is not the controller's stops B and returns this entry to
`security-auditor`. A matched legacy name keeps B5's flow, a human with the holder in the loop; no domain
method nulls it, since that would add a writer in the PR that removes the last one. C2 (Amendment 2026-09-22
(5)) was about the CV gate reading the name; it closes at B's deploy as written.

**DoD 8.** No new personal data: B removes the name's collection, write and display. No new logging.
Retention unchanged until 4b drops the column. No DPIA.

**The 4b gate** (Klas, 2026-09-23): B counts as measured live when Klas himself has checked /oversikt and
/mina-sidor behind basic_auth. The session's read of the box is necessary, not the gate.

#### Amendment 2026-09-24 (8) (#1742, part 4b) — the drop ships as unmap, then drop

*Decided in 4b's form round: `db-migration-writer`, `security-auditor` and `dotnet-architect`, then
`senior-cto-advisor`. 4b opened on the gate above: Klas checked /oversikt on 2026-09-23 and /mina-sidor on
2026-09-24 himself.*

**4b is two PRs, a Parallel Change.**
- **U** removes `JobSeeker.DisplayName` and its EF row through the migration `UnmapJobSeekerDisplayName`. Its
  `Up`/`Down` are empty, so the snapshot forgets a column that stays in the database.
- **D** drops the column with a hand-written `DropColumn` (`DropJobSeekerDisplayName`). The recruiter-erasure
  search over the column goes in the same PR, together with the privacy copy and the runbooks:
  they describe the data, so they follow it.

**Why two PRs: the release pipeline, not the column.**
- `release-images.yml` publishes each image in its own matrix cell, and the box's reconcile does not check
  that its images come from one commit (#1238).
- So a new `migrate` beside an old api or worker is a reachable state. The old model would select the dropped
  column: 42703 on every `JobSeeker` entity load, while `/api/ready` stays green.
- After U, neither skew can fail a `JobSeeker` load. This is Amendment (7)'s B0 → B ruling applied to migrate
  versus api/worker.

**Rejected:**
- One PR with a dispatch-and-verify window: it detects the mixed state and prevents nothing.
- Pinning `IMAGE_TAG` on the box before the merge: a root operation standing in for a design step, on the lever
  #1759's hold also uses.
- Keeping the property mapped but inert (`PropertySaveBehavior.Ignore`): a mapped property is still selected.

**Measured for the choice, 2026-09-24**, with a minimal fixture on local Docker Compose v5.5.1 (the box runs
v5.4.0, not re-measured):
- When every image changes, compose stops the old api before the new migrate starts.
- When only migrate's image changes, the old api keeps running while migrate re-runs.

**D merges only when all three hold:**
1. api's and worker's `latest` digests equal their `sha-<X>` digests for an X at or after U's merge, with
   attestation verified.
2. U is measured live on the box, Klas's own /mina-sidor load included. This is waived while #1759's hold
   is active; U and D then ride its release together.
3. Klas has given the merge GO for the irreversible migration.

**Rollback.** From U on, a pin to an older tag makes `migrate` refuse (exit 3, `vps-deploy-stack.md` §3a),
unless `MIGRATE_ALLOW_SCHEMA_AHEAD` names the exact set of ids it refuses. From D on, the override cannot bring back code older than U: its model selects the dropped column (above). U's tag with the override is the only rollback by tag, and on it the recruiter-erasure search fails with 42703.

**Klas answered two questions from the round on 2026-09-24.** He chose from AskUserQuestion options, and each
question was quoted to him verbatim first.
1. **B5.** `security-auditor` offered: "**(b)** B5 tas bort, och en träff i användarnas profiluppgifter
   besvaras med B2. B2:s text ändras inte." or "**(a)** B5 står kvar med bara de två osanna delarna
   strukna …". Klas: "(b) B5 bort, B2 svarar". D deletes B5 and routes `matched.jobSeekerProfiles > 0` to B2.
2. **#1759's hold.** `dotnet-architect` asked: "Får 4b:s kolumndrop, som inte går att backa med en tagg, ingå
   i den release som din fortsättnings-GO för #1759-holdet deployar? Eller ska 4b vänta med merge tills
   holdet är hävt eller avskrivet?" Klas: "4b får ingå i releasen". The hold was not active when he
   answered.

**DoD 8.** No new personal data: 4b removes a stored category. No new logging. Row versions and WAL are not claimed erased, and nothing is said about backups (STOPP-4). Legacy CVs keep the name in their encrypted content (Amendment (7)). No DPIA.

### D8 — OAuth hand-rolled behind a port, last: Variant B

`POST /auth/oauth/{p}/start` and `POST /auth/oauth/{p}/callback {code, state}` exchange via
`HttpClient` behind `IExternalIdentityProvider` (Google OIDC userinfo, GitHub `/user/emails` with
`primary && verified` **only**, as parsing and never as an inbox proof, since GitHub is never the mailbox *(corrected in
Amendment 2026-09-26 (16): GitHub's address only chooses where a code goes; reversed by Klas's decision in Amendment
2026-09-27 (18): GitHub's verified primary address binds a login as Google's does, and `security-auditor`'s M-1
stands)* — `/user`.`email` is the public profile
field and may be unverified, LinkedIn OIDC userinfo). **What userinfo buys is no JWKS fetch, no key-rotation cache and no
signature-validation path of our own** — a real reduction of security-critical surface. (The
epic's "so no JWT package" is struck: `Microsoft.AspNetCore.Authentication.JwtBearer` already sits
in Infrastructure as the package that gives it its framework reference, ADR 0017 amendment
2026-07-25.) No ASP.NET remote-auth handlers: they own the callback URL and set correlation cookies
on responses that must reach the browser, which ADR 0018's trust model forbids — Variant A is a
topology change needing a new CSRF analysis, not a code saving. Variant C (Arctic/oslo or an
Auth.js adapter in Next) moves the client secret and the identity assertion into the transport
layer, so Next becomes the authority over who the user is; rejected on the dependency rule.

**Contract:** `ExternalIdentity(string ProviderKey, string Subject, VerifiedEmail? Email)` with
`readonly record struct VerifiedEmail(string Value)` *(typed further, and `VerifiedEmail` given no public
constructor, in Amendment 2026-09-25 (14))* — "provider asserts verified" is carried by
the **type**, so no caller can read the string and forget the bool. Every adapter parses the
verified claim **fail-closed** (LinkedIn returns `email_verified` as a string in some responses;
missing or unparsable = not verified) *(corrected in Amendment 2026-09-28 (20): LinkedIn's flag counts only as the
JSON `true`, and a string is refused under a cause of its own, `FlagIsString`)* *(answered in Amendment 2026-10-03 (22): at each of the four LinkedIn logins read back at 2026-10-02T22:11:57Z userinfo carried `email_verified` as the JSON `true`, with 0 × EventId 1023, so no string form has been seen and (20)'s follow-up does not arise)*. Linking to an existing account by email
happens ONLY on a `VerifiedEmail`, else refuse. PKCE `S256` only *(corrected in Amendment 2026-09-28 (20): PKCE S256
where the provider supports it; LinkedIn binds the code by an OIDC nonce)* *(corrected in Amendment 2026-09-29 (21): LinkedIn echoes no nonce, measured on the box 2026-09-29, so neither PKCE nor a nonce binds its code, and code injection is a declared residual)*. `redirect_uri` is **not** a parameter — the adapter
builds it from `EmailOptions.BaseUrl`, the one home of the public base URL (CTO bind 3; no
`OAuth:RedirectBaseUrl`). `GET /auth/oauth/providers` = the registered `IExternalIdentityProvider`s'
keys; a provider without keys is not registered — fail-closed, no flag. Links via Identity
`AspNetUserLogins` (ADR 0017 point 7 amended); first sign-in goes through the consent step
(security Major 6).

**Next route handlers.** `GET /api/auth/oauth/{p}/start` → 302 to the IdP; **initiated only by an
`<a href>` navigation, never a `<form>` or a Server Action** — `form-action 'self'`
(`security-headers.ts:74`) is enforced across redirects by Chromium and Firefox, so a form submit
whose 302 targets `accounts.google.com` is blocked by CSP; pinned in 6a's Playwright test.
*(Superseded in Amendment 2026-12-12 (#2397): the start is a form post answered by a document.)*
`GET /api/auth/oauth/{p}/callback` answers **200 + a document with a "Fortsätt" continuation, never
a 302**: the session cookie is `SameSite=Strict` (ADR 0018's cookie table), and a cross-site-initiated
redirect chain does not carry it. **The state cookie is mandatory, not complementary** (security
Major 5): `__Host-` `SameSite=Lax` ≤ 10 min — Lax because the callback arrives as a
cross-site-initiated top-level navigation and a Strict cookie would not be sent; the callback
**refuses** when the cookie is missing or does not match, never falling back to the Redis record
alone (login CSRF: an attacker completes their own IdP flow and feeds the victim the callback URL).
The cookie binds the *browser* to the flow; the Redis record (`GETDEL`) is the lookup key for the
PKCE verifier, provider and `next` — two roles, not double storage.

**Provider marks:** none on an inactive row (Amendment 2026-09-21 (3)). An active row carries the provider's
official mark, unmodified, under DESIGN.md §3's scoped exception (Klas, 2026-09-25; Amendment 2026-09-26 (15)).

**Privacy policy and Chapter V, in the same PR as the first live provider** (security Major 10):
the IdPs enter "Mottagare" as **independent controllers, not processors** (Art. 13(1)(e) with source);
the third-country sentence (`content-legal.json:101`) is rewritten; Chapter V is answered **per
provider with a dated measurement** (EU establishment and/or Art. 45 adequacy, CLAUDE.md §9.5) in
the processing register; a provider that is not covered does not ship; Art. 49 derogations do not
apply to a login path.

#### Amendment 2026-09-25 (14) (#1744, part 6a, PR S) — the external-login spine, inert, and the corrections above

*Decided before code in one form round: `security-auditor`, `dotnet-architect`, `design-reviewer` and `test-writer`,
then `senior-cto-advisor` (`docs/reviews/2026-09-25-1744-form-{security-auditor,dotnet-architect,design-reviewer,test-writer,cto}.md`,
and the targeted answers `…-security-auditor-s1-s4.md` and `…-design-reviewer-d1-d2.md`). D1's key and D8's contract
are corrected in place; this block records why.*

**6a is three PRs.**
- **PR 0** (#1859, merged `2118a7b3`) closed an open redirect in `safeRedirectPath`, a defect in delivered code that
  the round found.
- **PR S, this one, is the spine:**
  - it contains the ports, the value types, the Google adapter, the stores, the endpoints and the outcome function's
    external entry;
  - it registers no provider in any composition;
  - that is pinned three ways: the Api and Worker compositions with a full Google client, a Production and a
    Development host with one, and a scan of `src/`.
- **PR G is the first PR that can register a provider.** It carries the privacy copy, Chapter V, the DESIGN.md
  exception, the web and lapse trigger 4. security-auditor (S4) reads "the same PR as the first live provider" as the
  first PR that can make one live.

**The types refine D8's contract.**
- `ExternalIdentity(ExternalProviderKey Provider, ExternalSubject Subject, VerifiedEmail? Email)`.
- `ExternalProviderKey` is a closed set, with Google alone in 6a.
- `ExternalSubject` holds OIDC's bound: at most 255 visible ASCII characters.
- `VerifiedEmail` has no public constructor. Its factory requires one local part, one domain and the address bound,
  and only an adapter decides that an address qualifies.
- `PkceVerifier` (256 bits) and
  `AuthorizationCode` print none of their value, and neither does the subject or the address.

**Google is authoritative only for Gmail and Workspace.**
- An address becomes a `VerifiedEmail` only when `email_verified` is the JSON `true` AND the address ends in
  `@gmail.com` (ordinal) or `hd` names a Workspace domain (Google, "Verify the Google ID token", read 2026-09-25).
  A verified third-party address may have changed hands since Google checked it.
- `googlemail.com` is refused, because Google's rule does not name it.
- `hd` is read from userinfo and fails closed; no id_token is read.
- The rule applies to linking and to a new account alike.
- The adapter logs the refusal's closed cause class (EventId 1023: `NotBoolean`, `False`, `AddressUnparsable`,
  `NotAuthoritative`) and never the address.

**Address first, then the identifier (`security-auditor` M-1).**
- Every provider session, a found link included, needs a `VerifiedEmail` that is the account's own address at that
  login.
- A provider identifier linked to another account than the address names is refused and never moved (EventId 1024).
- The match is `ExternalAddressMatch`: case-blind only when both spellings are pure ASCII, and ordinal otherwise.
  `security-auditor` signed the rule on 2026-09-25 (S3). The characters Unicode folds onto ASCII never reach the
  case-blind branch, so #1779 stays closed. A code and a link keep the ordinal rule.
- So a link is validated again at every login, and a login whose address changed at the provider is refused.
- No self-service unlink exists in 6a. That is scheduling, not verified.

**One outcome function, one switch.** The entry point decides what a proof of a new address earns:
- a code earns a `LoginComplete` grant;
- a link earns none;
- a provider's proof earns a `LoginCompleteExternal` grant.

On an existing account's first provider login, the link and its `User.ExternalLoginLinked` audit row commit before
`PasswordlessSessionGrant` runs. The row's payload is the provider key, never the identifier. A link that another
account won in the meantime opens no session (EventId 1025). `IInboxProofRecorder`'s contract names this third proof.
`LoginMethod.Google = 3`: the form `External` plus a provider field was declined, because it makes
`Method=Code Provider=google` expressible.

**Grants (D1, D3).**
- Purpose 4, `LoginCompleteExternal(ProvenEmail, Provider, Subject)`, is bearer-bound.
- `complete` redeems with `GrantAssertion.Bearer(LoginComplete, LoginCompleteExternal)`: ONE `GETDEL`, then each
  asserted purpose's protector. EventId 1017 is written only when none of them opens the payload.
- No live record changes shape, so no new segment is owed:
  - the new payload members are nullable and omitted when null, so purposes 1–3 serialise byte-identically before
    padding (pinned);
  - no member is renamed, and the number is never reused;
  - the padding ceiling now counts every field at its bound, so every grant stored from now on is padded to one new
    common length.
- `complete`'s external arm checks the identifier's link before `AccountRegistrar.OpenAsync`, so the ordinary case
  never opens an account it cannot link. Then it lets the outcome function link and sign in.

**The state store (D1's key, corrected in place).**
- The key is `auth/oauth-state/v1/{b64url(sha256(state))}` on `redis-volatile`.
- It is written with one `SET NX EX 600` and read with one `GETDEL`.
- The `GETDEL` runs before the provider is compared, so a flow presented to another provider's callback is spent.
- The protected payload holds the provider, the verifier and the path (protector `Jobbliggaren.Auth.OAuthState.v1`).
- The volatile ACL template admits the family's two commands and nothing else (`RedisAclContractTests`).
- The provider-mismatch branch is unreachable while Google is the only key. It becomes a row in 6b.

**The callback's order** (see the row after it for each refusal):
1. The provider must be registered. Otherwise 404, and the state is untouched.
2. The state must name a live flow for that provider. Otherwise `Auth.ExternalLoginUnusable` 410 (EventId 1021).
3. The provider must accept the code with the flow's verifier. Otherwise the same 410; the adapter logs the cause
   (EventId 1022). *(Corrected in Amendment 2026-09-28 (20): with the flow's verifier, or, for LinkedIn, its nonce in
   the id_token.)* *(Corrected in Amendment 2026-09-29 (21): LinkedIn's code is accepted with no value of the flow's; see D8.)*
4. The address must be verified. Otherwise `Auth.ExternalEmailUnverified` 400.

Each refusal the page words differently gets its own wire code; the cause lives only in the log.

**Bounds.**
- `next` is a same-site path of at most 512 characters, with no control character and no backslash.
- The code is at most 512 characters.
- The state is exactly the minted 43-character Base64Url.

The volatile instance refuses writes when it is full, so no unbounded value reaches it.

**Lapse triggers, read for PR S: none fires.**
- 1–3 and 5–7 are untouched.
- Trigger 4 ("an IdP goes live") does not fire in PR S: no composition can register a provider, as the three pins
  above measure. It is read in PR G.

**DoD 8.** In PR S no new personal data reaches production: without a registered provider no flow can complete. The
processing-register entries land with PR G.

#### Amendment 2026-09-26 (15) (#1744, part 6a, PR G) — Google login, and the corrections above

*Built to `senior-cto-advisor`'s PR G order (`docs/reviews/2026-09-25-1744-form-cto.md` F9–F13) on the form round's
reports (Amendment (14)). D8's marks paragraph, "Page form" and the Open block are corrected in place; this block
records why.*

**Klas answered on 2026-09-25**, each question put to him verbatim through AskUserQuestion. They gate this PR's
form; none of them is re-asked.
1. `design-reviewer`'s colour question (the Open block): **"(b) Officiella märken"**.
2. `design-reviewer`'s gradient branch: *"Googles officiella märke kräver mer än märket: en gradient i G:et, som
   AGENTS.md §5 bara tillåter på hero-plattan. Ditt (b) gav ett scopat undantag för märkena, inte för en andra
   gradient eller för knappens typsnitt och färger. Vill du (a) utvidga undantaget till det Google kräver, eller (b)
   låta Google-raden stå inaktiv tills vidare?"* Klas: **"(a) Utvidga undantaget"**.
3. The download of Google's `signin-assets.zip` (855 303 bytes, developers.google.com, last modified 2026-06-29):
   **"Ja, ladda ner"**. The option he chose said the G's SVG would be copied into the repo unmodified. F9 then chose
   the archive's PNG of the same variant instead, because only a raster could be pinned byte-identical and rendered
   the same in every engine. Both are Google's own files from that archive, unmodified.
4. `security-auditor`'s Chapter V question: *"Frågan: accepterar du, innan du lägger in nycklarna, att
   Google-inloggningen vilar på DPF-beslutet och får den följden?"* The consequence was stated beside it: Google login
   closes, by Klas removing the keys on the box, if (EU) 2023/1795 falls, with no fallback basis. Klas: **"Ja, jag
   accepterar"**. It gates activation, not merge.

**The mark.**
- The file is the archive entry "Android + Web/PNG @4x/Light/Theme=Light, Show text=No, Shape=Square,
  Platform=Android+Web@4x.png", 160×160. It is committed byte-identical as
  `public/provider-marks/google-g-light-square-4x.png`. `provider-marks.test.ts` pins its sha256, its size and its
  one consumer outside the tests, `provider-buttons.tsx`.
- It renders 40×40 in a 20×20 `overflow-hidden` window, offset −10 px, so the asset's own frame falls outside by
  layout. The window is `aria-hidden` and the image has `alt=""`; `next/image` serves it `unoptimized`, byte for
  byte. Measured rendered in chromium at 1280 on 2026-09-26: window 20×20, image 40×40 at −10/−10, natural 160×160.
- DESIGN.md §3 carries the scoped exception and §7 its one line. AGENTS.md §5's gradient ban names it beside the hero
  plate. The design skills say the same.
- The row keeps the app's font and colours. Google Sans, `#747775` and `#1F1F1F` describe Google's own rendered
  button, not a MUST for a custom one (branding guidelines, read 2026-09-25). The row's hover shows on its border, so
  the mark's white ground matches the row at rest and in hover (`design-reviewer` D2).

**The page, as delivered** (corrected in place in "Page form").
- With a live provider the order is: h1, then a notice, then the persistence line, then the provider rows, then the
  divider "Eller fortsätt med e-post", then the lede, the field and Fortsätt. *(Corrected in Amendment 2026-09-27 (19):
  the persistence line was removed from `/logga-in` by Klas's decision at a §12 STOPP, `security-auditor` Major 4
  standing; the lede is struck and the divider reads "eller".)*
- Each active row is described by the persistence line (`aria-describedby`). A provider login creates the persistent
  session without passing a step that shows it, so the line stands where the action is taken (D4 point 2,
  `security-auditor` S1). *(Removed with the line in Amendment (19).)*
- The list is read from `GET /auth/oauth/providers` with a five-minute revalidate. Any failure reads as `[]`, and a
  key this build does not know is dropped. With `[]` the page is unchanged.
- An active row is an `<a href>` to `/api/auth/oauth/{provider}/start?next=…`. It is never a form, which the CSP's
  `form-action 'self'` refuses once the start redirects to the provider. It is never `next/link`, because a prefetch
  must not mint a flow. *(Superseded in Amendment 2026-12-12 (#2397): the start is a form post answered by a document.)*

**The web's two route handlers.**
- **The start** refuses a provider segment it does not know before interpolating it, and guards `next` twice. It
  answers 204 and mints nothing for a prefetch, and for a request that is not a click on the row: a `Sec-Fetch-Mode`
  other than `navigate` or a `Sec-Fetch-Dest` other than `document`. *(Superseded in Amendment 2026-12-12 (#2397): the start is a form post answered by a document.)*
- Otherwise it calls the api with the forwarded headers. It checks that the authorization request points at the
  provider's one endpoint and carries the state the api returned. Then it sets `__Host-jobbliggaren_oauth` (HttpOnly,
  Secure, Lax, Path=/, 600 s) and answers a 302 to the provider with `no-store`. Any failure sends the browser to
  `/logga-in` with a notice. *(Superseded in Amendment 2026-12-12 (#2397).)*
- **The callback** answers every branch with 200 and the continuation document, never a 3xx and never a 5xx. It
  compares the state cookie with the query's state through equal-length SHA-256 digests in constant time, and clears
  the cookie on every branch. A provider's `error`, or a missing or mismatched cookie, reaches no backend.
- The callback's response is `no-store`, `Referrer-Policy: no-referrer` and `X-Robots-Tag: noindex`, set by the
  handler and by `next.config`. The served policy is exactly one value (`security-headers.spec.ts`).
- Where the document sends the browser:
  - `signedIn`: `safeRedirectPath(next)`. The persistent session cookie is set on that same response and the flow
    cookie is cleared.
  - `consentRequired`: `/logga-in/villkor`, with the consent phase.
  - `registrationClosed`, `accountUnavailable` and `pendingDeletion`: `/logga-in/kod`, with the outcome phase.
  - `Auth.ExternalEmailUnverified`: `/logga-in`, with the notice `externalUnverified`.
  - Every other refusal: `/logga-in`, with the notice `externalNotCompleted`.

**The continuation document** (F13.4).
- `<meta charset>` comes first, then `<meta name="referrer" content="no-referrer">`, before any element that fetches
  or navigates.
- The document is `<meta http-equiv="refresh" content="0;url=…">` plus a "Fortsätt" link, with the target
  attribute-escaped, `lang` set, and an empty icon so no favicon is fetched.
- It has no subresource and no script. *(Corrected in Amendment 2026-09-27 (19): it now carries one constant style,
  DESIGN.md §11.6.)*
- **The ratified deviation:** it renders in the user agent's font and link colour, with no 44 px target. That is the
  price of zero subresources, which keeps the callback URL's code and state out of every Referer. Rendered at 375
  and 1280 on 2026-09-26. *(Superseded in Amendment (19): the document paints the app's canvas, holds its content for
  two seconds and gives its link 44 px, still with zero subresources.)*

**`via` and the two notices.**
- The flow cookie's consent and outcome phases carry `via`, a closed provider key. It is an echo for display, never
  an input (F13.5): `complete` redeems both grant purposes whatever `via` says, and the account is made on the
  grant's address.
- With `via` set, the consent step says *"Kontot skapas på e-postadressen i {provider}-kontot du valde."*. An outcome
  on the code step is titled *"Logga in med {provider}"*, in its h1 and its title (`design-reviewer` Blocker 1, M7).
- The two external notices name their provider: *"{provider} kan inte intyga din e-postadress"* and
  *"Inloggningen med {provider} slutfördes inte"*. The flow schema admits a provider on a notice exactly when it is
  one of these two. *(Superseded in Amendment 2026-12-12 (#2397).)*

**Chapter V: this product's one transfer to a third country.**
- Google is an independent controller, never a processor.
- For an account holder in the EEA or Switzerland it is Google Ireland Limited (Google Privacy Policy, effective
  2026-04-02, read 2026-09-26).
- The counterparty of the server's token and userinfo calls is Google LLC, USA. The Google APIs Terms of Service say
  *"Google" means Google LLC*; last modified 2021-11-09, read 2026-09-26.
- Chapter V applies, in a conservative reading, because the code and the access token are tied to an identified
  person.
- **Basis: Art. 45**, Commission Implementing Decision (EU) 2023/1795 (EU-US Data Privacy Framework), marked
  "In force" on EUR-Lex, read 2026-09-26. Art. 49 is no basis (D8).
  - Google LLC on the DPF List: EU-U.S. Data Privacy Framework **Active**, data collected **"HR and Non-HR Data"**,
    original certification 2016-09-22, next certification due 2027-09-13 (dataprivacyframework.gov, read
    2026-09-26).
  - The appeal C-703/25 P, *Latombe v Commission* (from T-553/23), lodged 2025-10-31, is a pending case on InfoCuria,
    read 2026-09-26. An order of 2026-06-04 (ECLI:EU:C:2026:465) is listed there and was not read.
- **Lapse, on any of:**
  1. Google LLC is no longer Active, or Non-HR data is no longer covered.
  2. (EU) 2023/1795 is annulled, repealed or amended.
  3. The Google APIs Terms of Service name another contracting party.
  4. A scope beyond `openid email` is requested, or a Google token is stored.
- On (1) or (2) the keys are removed on the box (`vps-deploy-stack.md` §3d). Without them no provider is registered.
  No code change follows, and there is no fallback basis. Klas accepted this consequence (above).
- **Home:** the processing register's Chapter V entry. **Reader:** Klas Olsson. Nothing detects a lapse
  automatically.

**Lapse trigger 4, "an IdP goes live": the reading.**
- It fires at activation, not at merge: without keys the api registers no provider and the list is `[]`. It is read
  here because activation has no PR, and the reading holds for the merged code.
- A later change to the `VerifiedEmail` rule, the address invariant (M-1) or the outcome table fires it again, in
  that change's own PR.
- `security-auditor`, 2026-09-25:
  - **(a)** The guessing arithmetic stands. The OAuth path mints no secret that can be guessed into a session: the
    state is at least 128 bits, single-use and bound to a `__Host-` cookie; the code is Google's; the PKCE verifier is
    256 bits. 0.003 %/day and 1.089 %/year stand, and trigger 5's quantities are untouched.
  - **(b)** The path adds a second proof of the same thing. Under the authoritative rule and M-1, a Google session
    exists only where Google is authoritative for an address that is verbatim the account's own. For `@gmail.com` the
    Google account is the mailbox; with `hd` the domain's administrator controls the mailbox. Whoever passes could
    have received the code, so the set that can obtain a session does not change. Without M-1, or without the rule
    on both arms, the equivalence does not hold.
  - **(c)** The DoS reading improves for Google-authoritative addresses: a third party that spends the mint budget no
    longer locks out a Gmail or Workspace holder. It is unchanged for every other address.
  - **(d)** Declared residual, not measured: the equivalence rests on Google's own verification.
  - **(e)** A bearer reading, with instrument and date, at merge and again at activation, never inherited.
- **(e) before merge, 2026-09-26T06:23Z,** read-only on the box over `ssh jp-vps` (`docker exec` into the running
  containers):
  - `Auth__RegistrationsOpen` in the running api container is `false`, and no `Auth__OAuth__` variable is set.
  - The providers list, read from inside the web container, answers `200 []`.
  - There are 2 accounts, both the controller's own address.
  - `identity."AspNetUserLogins"` has 0 rows.

  At activation the reading goes, dated, as a comment on #1732 (`vps-deploy-stack.md` §3d). The next amendment of
  this ADR, 6b's at the latest, transcribes it (F13.6).
- **The start path's flood** (`security-auditor` PR S m3; the form chosen by `dotnet-architect`, 2026-09-26):
  - The start is a GET any page can reach, and each start writes a record to `redis-volatile`, which refuses every
    write, a login code's included, once it is full. *(Superseded in Amendment 2026-12-12 (#2397): the start is a
    form post; each start still writes that record.)*
  - `ExternalLoginPolicy.StartBudget` admits 60 starts per minute *(30 since Amendment (17))*, every provider
    together. It is consumed in the start handler after the provider is found and before anything is written. Past
    it the start answers `Auth.ExternalLoginStartsExhausted` with 503 (EventId 1027), so a flood stops external login
    and never code login.
  - The counter lives on the same instance as the flows, so a restart resets both together.
  - Bound: a flow lives ten minutes, so at most 60 × (10 + 1) = 660 are live. Written through the production store,
    each with the longest path the validator admits in the character the JSON writer escapes to six bytes, they took
    2 442 304 of 67 108 864 bytes (3.6 %) on the deploy compose's own Redis. Measured 2026-09-26; regenerated by
    `dotnet test --project tests/Jobbliggaren.Api.IntegrationTests -- --filter-method "*The_start_path_at_its_budget_bound*" --report-xunit`.
    The row asserts at most a sixteenth, and that a login challenge is still written afterwards. *(Superseded in
    Amendment 2026-09-27 (17): with GitHub's pending-link grants the budget is 30 per minute and the bound 3.5 %,
    regenerated by the command given there.)*
  - The web start's `Sec-Fetch` refusal (above) keeps an embedded request from spending both this budget and the
    visitor's own `AuthWrite` bucket, which `/auth/challenge` shares. *(Superseded in Amendment 2026-12-12 (#2397):
    no GET reaches the api.)*
- **The other triggers for 6a:**
  - 1: the gate is untouched.
  - 2 and 3: no account is added. A Google login on an address without an account answers `registrationClosed` while
    the gate is shut, with no grant and no row.
  - 5: code length, attempts and mint budget are untouched.
  - 6: spent in Amendment (13).
  - 7: untouched.

**A login over an existing session** (`security-auditor` S2, parity with the code path). A login in a browser that
already holds a session leaves the old one alive without a holder. It expires after 30 days unused. Harm
presupposes an id already stolen, which the overwrite does not create.

**The Strict-premise instrument** (F10).
- The instrument is `web/jobbliggaren-web/playwright.oauth-strict.config.ts` with `tests/oauth-strict/`, run by
  `pnpm exec playwright test -c playwright.oauth-strict.config.ts`.
- It serves a production build behind an https proxy that records each request's cookies and Referer, with a stub
  api and a provider stub on `http://127.0.0.1`. A browser follows a 3xx without asking Playwright's routes, so the
  proxy rewrites the start's redirect to the stub and refuses any other redirect off the machine.
- The branches:
  - (i) the session cookie rides the continuation hop;
  - (ii) control: a Strict cookie set on a 302 inside the cross-site chain is not sent on the next hop, and was
    stored;
  - (iii) control: the same 302 without the provider's hop carries it;
  - (iv) mutant: a Strict state cookie never reaches the callback, which refuses;
  - (v) the consent step renders on the Strict flow cookie;
  - (vi) no request after the callback carries its code or state in a Referer, or leaves the app;
  - (vii) with the refresh's navigation answered 204, the link is hidden during the hold, visible after it, and its
    click carries the Strict session cookie *(added in Amendment 2026-09-27 (19))*.

**The Strict premise, per engine (F10), measured 2026-09-26.** `pnpm exec playwright test -c playwright.oauth-strict.config.ts`, Playwright 1.62.1, Windows 11, production build behind an https proxy with a throwaway localhost certificate. chromium (v1234) and firefox 153.0 (v1538): all six branches pass, controls (ii) and (iv) included; the design rests on these two readings. webkit 26.5 (v2336), Playwright's Windows port: **void for the Strict premise** — (ii) failed (a `SameSite=Strict` probe set on a 302 inside the cross-site chain was sent on the next hop) and (iv) failed at its precondition (the state cookie rewritten to `Strict` was reported as `sameSite: "None"`), so (i), (iii) and (v) passed without measuring. (vi) does not rest on SameSite and stands as a reading of that port only.

**Residual: the premise is unmeasured in Apple's WebKit** (Safari, iOS and macOS). F10's "three engines before merge" is revised (CTO, 2026-09-26). A failure is fail-closed and is rolled back by deactivation (vps-deploy-stack.md §3d). **Closing measurement:** the first external login that succeeds on the box in Safari, with Google or GitHub *(corrected in Amendment 2026-09-26 (16): the continuation hop is provider-neutral, and the first Google login was taken in Brave)*; landing signed in on `/oversikt` is Apple WebKit's reading of (i), and (v) rests on the same mechanism. The date, device, OS and Safari version go into a dated comment on #1732, and the next amendment transcribes it. If the login fails: deactivate, and file the defect.

**Re-measure (F10's triggers, revised):** on any trigger, the harness is re-run in that change's PR. *(Amendment 2026-09-27 (19): the triggers, in `senior-cto-advisor`'s words of 2026-09-25, are "callbackens svarsform, SameSite eller prefix på någon av de tre kakorna, eller fortsättningshoppet ändras".)* chromium and firefox are owed with both controls green. A WebKit reading counts only where (ii) passes and (iv)'s precondition holds; otherwise it is recorded as void, with its port and version, and never as a pass. The same triggers void the Safari reading, which is owed again at the first login after that change deploys.

**The gate and the box.**
- **Registration** (F11c). The client id is read raw: a blank one, which is what compose's `:-` passes, registers
  nothing and never throws. A registered client needs its secret (`ValidateOnStart`). The redirect URI is built once
  from the raw `Email:BaseUrl`. At start it must be absolute, with no userinfo, query or fragment; outside
  Development it must be https, and in Development http is allowed to loopback only. A failure names the key, never
  the value. The Worker never registers a provider. The named client `google-oauth` has a 10 s timeout, follows no
  redirect and has no resilience handler.
- **Compose and secrets.** Only the api gets `Auth__OAuth__Google__ClientId` and `…ClientSecret_FILE`, both with
  `:-`, never `:?`, which would break the hourly reconcile. `inject-secrets.sh` writes the secret under
  `JBL_INJECT_GOOGLE=1`, and its `--check` refuses a client id without its secret.
- **m-4(d), accepted.** The client secret lands on the secrets mount every container already carries for the
  field-encryption master key. A separate api-only mount would touch tmpfiles, inject-secrets, the reconcile gate and
  their tests (#1295) for a gain near zero. **Lapse:** if the master key leaves the worker or migrate-rewrap, or the
  api gets a mount of its own for another reason, the Google secret moves with it.
- **m-8.** A separate Google client for localhost, so the box's secret never sits on a developer machine. It is a
  console action outside the repo; the activation runbook recommends it. *(corrected in Amendment 2026-10-03 (22): measured 2026-10-02 not to hold, since the box's Google client is the developer machine's; Klas decided on 2026-10-03 that the box shares it)*
- **`+` aliases.** Both accounts on the box are `+` aliases, and Google returns the primary address without a tag. A
  Google login therefore answers `registrationClosed` until an account's address is changed to the Google account's.
  That fires no trigger.
- **Activation and deactivation** are `vps-deploy-stack.md` §3d. Before the keys, the volatile ACL must carry both
  the flow-store selector and the start budget's; without either every start answers 503. On deactivation, starts are
  refused at once, and the button may show for up to five minutes of cache, where a click is refused with no transfer.

**The edge.** Caddy's query filter deletes `code`, `state`, `hd` and `error_description` from the one line it
writes, on a 5xx (`CaddyfileTokenScrubbingPinTests`). `oauth-callback-edge-log-verdicts.ts` records the callback's
inventory, and `app-surface-coverage.test.ts` joins it. The callback never answers 5xx anyway.

**DoD 8** (`security-auditor`, 2026-09-25).
- **New personal data:**
  - `AspNetUserLogins.provider_key`, Google's `sub`, durable with the account;
  - the OAuth-state record, 10 min;
  - the external-login grant (address and `sub`), 10 min;
  - Google as a new source (Art. 14(2)(f)), and as an independent-controller recipient of the knowledge of the login;
  - one third-country transfer (above).
- The category was already declared (D8, and the privacy policy's "identifierare från en extern inloggningstjänst").
- The privacy and cookie policies describe the path, dated 2026-09-26 with `CurrentPrivacyPolicyVersion`.
- **Art. 15:** there is no self-service export; the manual channel answers from the register.
- **Art. 17:** the foreign-key cascade removes the link with the account. No self-service unlink exists in 6a; a
  request for the link alone is handled manually. That is scheduling, not verified.
- **No new notice:** the login row is on `/logga-in` before the click.
- **No DPIA:** Art. 35(3)(a)–(c) are all negative.
- **Not Art. 22:** when the authoritative rule refuses, the code path remains.
- **The register** (`docs/runbooks/gdpr-processing-register.md`, gitignored, written in the main copy) gains the
  OAuth-state keys, `provider_key`, the grant sentence, Google as an independent controller, and the Chapter V entry
  with its lapse set.

#### Amendment 2026-09-26 (16) (#1745, part 6b, PR 1) — GitHub's address is asserted, and the first link needs a code

*Decided before code in a form round (`security-auditor`, `dotnet-architect`, `design-reviewer`, `test-writer`), routed
by `senior-cto-advisor`, and read again by the first three and `test-writer` against the ruling
(`docs/reviews/2026-09-26-1745-form-{security-auditor,dotnet-architect,design-reviewer,test-writer,cto}.md` and
`…-form-reading-{security-auditor,dotnet-architect,test-writer}.md`). D8's GitHub parenthesis and the Apple-WebKit
residual's closing measurement are corrected in place; this block records why. The form below is superseded by Klas's
decision in Amendment 2026-09-27 (18); it stays here as the record of what #1882 built.*

**Klas answered on 2026-09-26.** Each question was put to him verbatim through AskUserQuestion, and the sent text was
measured as a substring of its source.
1. `security-auditor`'s question A (M-1, below), with option (b) worded by `senior-cto-advisor`: **"(b) Kod första
   gången"**. Option (a) was to pause 6b.
2. `security-auditor`'s question B, GitHub's Chapter V: **"(a) Ja, jag accepterar"**. GitHub login rests on Art. 45
   ((EU) 2023/1795, the EU-US Data Privacy Framework). If GitHub is no longer certified, or the decision falls, the
   GitHub keys are removed on the box, and there is no fallback basis. It gates activation, not merge; the Chapter V
   entry lands with PR 2.
3. The download of `GitHub_Logos.zip` (499 228 bytes, brand.github.com, Last-Modified 2026-07-28): **"Ja, ladda ner"**.

**Why GitHub is not Google (`security-auditor` M-1, 2026-09-26).**
- D8 accepted GitHub's primary, verified address. Amendment (14) then made authority the contract, because a verified
  third-party address may have changed hands.
- GitHub is never the mailbox for any address. Its `verified` records that someone once followed a mailed link, and
  GitHub documents no re-verification. An address that changes hands and still receives mail keeps the flag, so a
  former holder would log in to the new holder's account. Enterprise Managed Users' addresses were verified without a
  mail until 2024-08-01.
- The invariant: GitHub's flag never alone binds an identifier, creates an account or opens a session. A GitHub
  identifier opens a session only in an account where a present-time inbox proof bound it. *(Withdrawn by Klas's
  decision in Amendment 2026-09-27 (18), and never met: `security-auditor`'s M-1 stands.)*
- `security-auditor` did not sign a §9.6 (3) acceptance: its bound falls at the first test user.

**The form (`senior-cto-advisor`, 2026-09-26): the first link needs a code** *(superseded, Amendment (18))*.
- **The type carries it.** The adapter never makes a `VerifiedEmail`. It makes an `AssertedEmail`, which chooses where
  a login code is sent and is compared with an address an account holds or a code proved; no account, link or inbox
  proof is made from it.
  - `ExternalIdentity` carries `ExternalAddress`, a closed choice of `Authoritative(VerifiedEmail)` and
    `Asserted(AssertedEmail)`.
  - `ExchangeAsync` returns the closed `ExternalExchange`: `Identified`, `AddressRefused` (400) or `Failed` (410).
    Google's behaviour is unchanged.
- **A found link** (`LoginProofOutcome.ResolveFoundLinkAsync`). The link is read first, then Google's checks run: the
  address names the account (`ExternalAddressMatch`), and the identifier is linked to that account. It creates or moves
  no link and issues no grant. It passes `SessionEvidence.BoundLink`, so it never confirms an address. The session is
  recorded as `LoginMethod.GitHub = 4`.
- **No link.** No account is read.
  - `PendingLinkChallenge` sends a code to the address through `LoginChallengeAdmission`: the gates `POST
    /auth/challenge` has always used (capability, cooldown, mail budget, code budget), moved out of its handler.
  - It issues grant purpose 5, `PendingExternalLink` (address, provider, id), whatever the gates decided.
  - The callback answers `codeRequired` with the challenge id, the grant and the address as an echo. The answer is the
    same whether the address has an account.
- **The code, typed in the same browser.**
  - `/auth/challenge/verify` takes the optional grant and redeems it only after the code has verified.
  - The link is bound only when the grant's address is the address the code proved (`ExternalAddressMatch`), on an
    active account, before the session. The session is `LoginMethod.Code`, and the `User.ExternalLoginLinked` row is
    written.
  - A new address earns purpose 6, `LoginCompleteWithLink`. `complete` opens the account on the code-proven address
    and binds the link. `complete` never redeems purpose 5.
- **The pending link only adds a link** (`security-auditor` V-2). In every other case exactly the code's outcome
  stands, and a new address then earns purpose 1. EventId 1029 names which case it was:
  - the addresses do not match;
  - the identifier is linked to another account, or another account linked it meanwhile;
- **The mailed link never binds.** A link is consumed in any browser, and the pending link lives only in the browser
  that completed GitHub's flow (RFC 6749 §10.12). Two named UX residuals follow:
  - A user who clicks the link instead of typing the code is signed in without GitHub linked, and is asked for a code
    again next time. The code step via GitHub says that the code links GitHub.
  - Grant 5 lives 10 minutes and the code 15, so a code typed after 10 minutes signs in without the link.
- `unverified_user_email` at GitHub's token endpoint is `AddressRefused`: 400 `Auth.ExternalEmailUnverified`
  (`design-reviewer` Major 2). GitHub documents that a user without a verified primary address gets no token.
- **Rejected:**
  - linking only from a signed-in session: a session is no present-time proof, and it needs a re-authentication code,
    a new flow type and a Mina sidor surface;
  - a code at every GitHub login;
  - the pending link in the challenge record, or in the unsigned flow cookie;
  - a boolean on the provider instead of a type.

**`ExternalAddressMatch` on code-bound links (`security-auditor`, signed 2026-09-26).**
- Under this form the case-blind ASCII branch rests on the code-bound link, not on mailbox semantics. The code went to
  the account's own stored spelling, and the comparison only decides that the grant and the code concern the same
  account.
- The signature covers code-bound links only. It requires four things:
  - (a) the challenge's issuer;
  - (b) the comparison against the challenge's proven address, never the cookie's;
  - (c) the ASCII guard standing, so #1779 stays closed;
  - (d) the found path never creating or moving a link.
- A provider that is to bind without a code is read again from the start.

**The adapter** (`GitHubIdentityProvider`; docs.github.com, read 2026-09-26).
- **Authorize:** `https://github.com/login/oauth/authorize`, PKCE S256 and scope `user:email` alone, never `read:user`
  or `offline_access`. There is no `response_type`.
- **Token:** `POST https://github.com/login/oauth/access_token` with `Accept: application/json`. An `error` member wins
  over a token beside it, and is mapped to a closed cause; its text is never logged.
- **Identity:** `GET /user` for the numeric `id` only, as a positive JSON integer written in invariant decimal. `login`
  and `email` are never read.
- **Address:** `GET /user/emails?per_page=100`. It takes the list's one primary entry, whose `verified` is the JSON
  `true`, which is not `@users.noreply.github.com` and which is storable. Any other shape refuses the whole list.
- **Headers:** every API call carries `User-Agent`, `Accept: application/vnd.github+json` and
  `X-GitHub-Api-Version: 2026-03-10`.
- **Revocation:** the token is revoked (`DELETE /applications/{client_id}/token`) on every path that holds one. A failed
  revocation (EventId 1028) never changes the outcome.
- **Client:** the named client `github-oauth`: 10 s, no redirect, no resilience handler. Its registration is shared with
  Google's through `ExternalLoginRegistration`. EventIds 1022 and 1023 name the provider in both adapters.

**The grant store.**
- Purposes 5 and 6 are bearer-bound and reuse purpose 4's fields.
- The padding ceiling is computed from `ExternalProviderKey.MaximumLength` and the highest purpose number, so a new
  provider moves nothing. Every grant written from this build on is padded to the new common length.
- A build without purpose 6 refuses its record at `complete` (410).

**PR 1 is inert for GitHub; PR 2 activates.**
- In PR 1, `AddExternalIdentityProviders` composes Google's gate only, and no composition can register GitHub. That is
  pinned three ways: in the compositions, in a Development and a Production host, and in a scan of `src/`.
- PR 2 carries the rest, with Amendment (17): GitHub's gate, the privacy and cookie copy, the register, Chapter V,
  `vps-deploy-stack.md` §3d and the deploy mirror.

**Lapse trigger 4, read for PR 1 (`security-auditor`, 2026-09-26).** It fires in this PR: the port and the outcome
table change for a live provider.
- **(a)** The guessing arithmetic stands. The code step goes through the same issuer and the same per-address budgets.
- **(b)** For Google the outcome is unchanged, and GitHub is unreachable in PR 1. Under the form, the set that can
  obtain a first session does not grow, since a code is required. After that, the code-bound link is a durable login
  path, declared in (d)(2).
- **(c)** A GitHub link needs a code. Past the code budget it does not bind until the budget resets. For a linked
  account the improvement returns.
- **(d) Declared residuals, not measured:**
  1. A code handed over by its recipient, or guessed within the per-address budget, binds a durable GitHub login to
     the account, not only a session. It ends when the account's address changes (M-1 then refuses) or the link is
     removed on request. No mail tells the account holder that a login path was linked (OWASP ASVS 4.0.3 V2.2.3;
     `security-auditor`, Minor, 2026-09-26; read again at the #734 flip).
  2. A bound link outlives its binder's control of the inbox, as a session does, but without the session's 180-day
     bound.
  3. The link's value rests on the security of the GitHub account that holds it.
- **(e)** A bearer reading is owed before PR 1 merges, because a merge reaches the box without an activation step. It is
  taken again before PR 2 merges and at activation, and is never inherited. **Before PR 1, 2026-09-26T21:21:39Z**,
  read-only on the box over `ssh jp-vps` (`docker exec` into the running containers):
  - `Auth__RegistrationsOpen` in the running api container is `false`. Two `Auth__OAuth__Google__` variables are set
    and no `Auth__OAuth__GitHub__` one.
  - The providers list, read from inside the web container, answers `200 ["google"]`.
  - There are 2 accounts, 0 created after 2026-09-26T19:14Z, and both are the controller's own (counted against a hash
    of his address's local part, never printed).
  - `identity."AspNetUserLogins"` holds `google` 1 and `github` 0.

**The 6a activation readings, transcribed** (Amendment (15): "the next amendment … transcribes it"). Counts only.
- **#1732, 2026-09-26T19:09:23Z, measured 19:09:10Z: activation.**
  - The box ran images of `40b73f81` with its git at `066a7fbf`. The deploy trees are identical.
  - Chapter V was read that day. The volatile ACL was re-published from Klas's escrow, with the same seven values and a
    matching hash for each. `ACL DRYRUN` passes both selectors, and the control `GET` is refused.
  - The Google client is a separate one for the box. *(corrected in Amendment 2026-10-03 (22): this was Klas's answer of 2026-09-26, not a hash reading. Measured 2026-10-02, the box's Google client id and secret equal the developer machine's, and the client accepts the localhost callback; whether the sentence held that day is not known)*
  - `Auth__RegistrationsOpen` `false`; 2 accounts, 0 created after 2026-09-21, both the controller's;
    `AspNetUserLogins` 0; providers `200 ["google"]`.
  - The web start answers 302 to Google's authorize endpoint with the box's callback, `openid email`, S256 and no
    `access_type`. The cookie is `__Host-jobbliggaren_oauth`: Secure, HttpOnly, Lax, `Max-Age=600`.
- **#1732, 2026-09-26T19:14:54Z, measured 19:14:23Z: the first successful Google login.**
  - It was taken in Brave (Chromium) on Windows, after one account's address was changed from its `+` alias to the
    plain address.
  - `AspNetUserLogins` 1 (`google`). The audit log holds `User.EmailChangeRequested`, `User.EmailChanged` and
    `User.ExternalLoginLinked`, one each.
  - The log holds `login_succeeded … Method=Google` and no EventId 1023. `email_verified` arrived as the JSON `true`.
- **The Apple-WebKit residual stays open.** Its closing measurement is corrected in place above (`security-auditor`
  Q7): the premise is the continuation hop from our own origin, which is provider-neutral. So the first successful
  external login in Safari, with Google or GitHub, closes it, provided none of F10's re-measure triggers has fired
  since. PR 1 fires none: the callback still answers 200 with the continuation document, and the three cookies keep
  their prefixes and SameSite values.

**The mark** (`design-reviewer`, 2026-09-26).
- The file is `GitHub Logos/PNG/GitHub_Invertocat_Black.png` from the archive, 294×288. It is committed byte-identical
  as `public/provider-marks/github-invertocat-black.png` and pinned by sha256 in `provider-marks.test.ts`.
- It renders whole in the row's 20×20 slot with `object-contain`. There is no window, because the asset has no frame.
- DESIGN.md §3 already admits the mark. The design-principles skill's ban on a "monokromt" mark becomes a ban on a
  variant the provider does not publish itself.

**DoD 8 for PR 1.** No new personal data reaches production: GitHub cannot be registered, so no flow reaches purposes
5 or 6, and Google's path is unchanged. PR 2's DoD 8 is Amendment (17)'s.

#### Amendment 2026-09-27 (17) (#1745, part 6b, PR 2) — GitHub login activatable, and its Chapter V

*Built to `senior-cto-advisor`'s split (`docs/reviews/2026-09-26-1745-form-cto.md` 1f and point 4) on the form
reports, with `security-auditor`'s final strings (`…-form-security-auditor.md` questions 4, 5 and 9;
`…-form-reading-security-auditor.md` point 4). Amendment (16) holds the form; this block records what makes GitHub
possible to switch on.*

**What PR 2 adds.**
- `AddExternalIdentityProviders` composes GitHub's gate after Google's, the login page's order.
  `GitHubIdentityProviderRegistration` is Google's gate for another key: the client id is read raw, a blank one
  registers nothing and never throws, and a configured client is validated at start, naming the key and never the
  value. Amendment (16)'s three inertness pins are turned round: the compositions, a Development and a Production
  host, and the source scan now assert that every adapter is registered through its gate.
- The test hosts' neutraliser neutralises every provider's options, measured against each gate (`test-writer`
  Major 6).
- **The deploy mirror.** Only the api gets `Auth__OAuth__GitHub__ClientId` and `…ClientSecret_FILE`, both with `:-`,
  never `:?`. `inject-secrets.sh` holds one row per provider and writes GitHub's secret under
  `JBL_INJECT_GITHUB=1`; its `--check` refuses a client id without its secret or its pointer, per provider.
  `deploy/.env.example` offers both lines. `DeployComposeExternalLoginTests` pins the defaults, the api-only
  carriers and that every provider variable compose reads is offered in `.env.example`.
- **The copy.** The privacy policy gains GitHub in "Konto, profil och ansökningar" and "Mottagare av uppgifter", and
  "Överföring till tredje land" names both transfers; the cookie policy's `__Host-jobbliggaren_login` names the
  GitHub case. Both are dated 2026-09-27, with `CurrentPrivacyPolicyVersion`. A row keyed on the providers the gates
  register (never on the web's keys) requires each of them named in those three privacy sections, in both catalogues
  (`test-writer` Major 8).
- `vps-deploy-stack.md` §3d gains GitHub's activation and deactivation.

**Chapter V: GitHub, the second transfer** (`security-auditor`, 2026-09-26).
- GitHub is an independent controller, never a processor. For the account holder's GitHub account the GitHub
  Privacy Statement (effective 2026-04-27, read 2026-09-26) names *"GitHub, Inc. or GitHub B.V."* with no
  geographic split, and none is claimed here.
- The counterparty of the server's calls to the token endpoint, `/user`, `/user/emails` and the revocation endpoint
  is GitHub, Inc., USA. The GitHub Terms of Service (effective 2026-04-27, section H, read 2026-09-26): *"'GitHub,'
  'We,' and 'Us' refer to GitHub, Inc."*
- Chapter V applies, in a conservative reading: the code and the access token are tied to an identified person.
- **Basis: Art. 45**, (EU) 2023/1795, the same decision and the same reading of its validity as Google's
  (Amendment (15)). The DPF List entry "GitHub", San Francisco: EU-U.S. Data Privacy Framework **Active**, "Non-HR
  Data", original certification 2017-01-26, next certification due 2027-08-03 (read in a browser on 2026-09-26).
  That the entry is GitHub, Inc. is read from its address and from certification being open only to US
  organisations; the list's legal name was not read.
- Art. 49 is no basis (D8). GitHub's policy mentions standard contractual clauses; none exist between Jobbliggaren
  and GitHub, so they are no fallback.
- **Lapse, on any of:**
  1. GitHub is no longer Active on the DPF List, or Non-HR data is no longer covered.
  2. (EU) 2023/1795 is annulled, repealed or amended (the same event fires Google's (2)).
  3. GitHub's Terms of Service name another contracting party than GitHub, Inc.
  4. A scope beyond `user:email` is requested, `offline_access` included, or a GitHub token is stored.
  5. The adapter calls a GitHub endpoint other than the token endpoint, `/user`, `/user/emails` and the revocation
     endpoint, since the scope does not bound the reading of public data.
- On (1) or (2) the keys are removed on the box (`vps-deploy-stack.md` §3d). No code change follows, and there is no
  fallback basis. Klas accepted this on 2026-09-26: **"(a) Ja, jag accepterar"** (Amendment (16)).
- **Home:** the processing register's GitHub Chapter V entry. **Reader:** Klas Olsson. Nothing detects a lapse
  automatically.

**m-4(d), extended by name** (`security-auditor` m-5). The GitHub client secret lands on the same secrets mount as
Google's, under the same acceptance. **Lapse:** if the master key leaves the worker or migrate-rewrap, or the api
gets a mount of its own for another reason, both secrets move with it.

**The box's OAuth App** (`security-auditor` m-4). A separate OAuth App for the box, never a developer's *(corrected in
Amendment 2026-09-28 (20), `security-auditor` Minor 3: the box shares the local development client, by Klas's
acceptance of 2026-09-27, "varför kan jag inte använda samma nyckel som i appsettings ? Jag accepterar risken";
Amendment (19) records the hash reading)*; its callback
URL is exactly the box's `/api/auth/oauth/github/callback`, and any wildcard or subdirectory matching is off. *(corrected in Amendment 2026-10-03 (22): the app lists three redirect URIs, localhost's, dev's and the apex's, not the box's alone, and GitHub sends every refusal to the first by order of entry; (22) holds the order and the wildcard readings)* Klas
sets these in GitHub's console at activation, and §3d's reading records them.

**The start path's flood, with GitHub's grants** (`dotnet-architect` N4c).
- A callback for an address with no account, while registration is open, writes one consent grant (purpose 4) to
  `redis-volatile` *(corrected in Amendment 2026-09-27 (18): this sentence named a GitHub pending-link grant, purpose
  5, which (18) retires)*. It takes its flow first (GETDEL) and issues at most one grant per taken flow, so a start
  holds one record at a time: the flow, then the grant. The records live at once are
  N × (⌈(StateTtl + GrantTtl) / Window⌉ + 1) for a budget of N starts per window, each counted at the larger measured
  size. Every grant is padded to one ceiling.
- At 60 starts per minute that is 1260 records at the 3731 bytes that run measured, 4 701 060 bytes, 7.0 % of
  67 108 864, over the row's sixteenth.
  **The sixteenth stands and `StartBudget` drops to 30 per minute** (`security-auditor`, 2026-09-27,
  `docs/reviews/2026-09-27-1745-pr2-budget-security-auditor.md`). The ceiling is the fixed quantity, since it is what
  reserves fifteen sixteenths for the code path's live data, and N is derived from it. N stays above AuthWrite's
  per-source limit (20 per minute, configured in `RateLimitingOptions`) as an average rate, not at a window edge: both
  windows are fixed, so one client address can spend up to twice that limit inside one budget window and empty the
  budget for the rest of it. That stops external login and never code login, as the budget is built to, and no N the
  ceiling admits holds against a second address. If legitimate load needs more starts, `maxmemory` is raised under
  trigger 5's sizing relation; the fraction is never raised.
- Measured 2026-09-27 at 30 per minute, through the production stores: 330 flows took 1 211 864 bytes and 330 grants
  1 232 032, so 630 records at 3733 bytes bound 2 351 790 of 67 108 864 (3.5 %). Regenerated after a build by
  `dotnet tests/Jobbliggaren.Api.IntegrationTests/bin/Debug/net10.0/Jobbliggaren.Api.IntegrationTests.dll -method "*The_start_path_at_its_budget_bound*" -showLiveOutput`.
- **The bound covers the start's own records.** *(Corrected in Amendment 2026-09-27 (18): this bullet said a
  callback without a link let a challenge record and per-address keys into the code path; that path is retired, and
  a callback writes nothing into the code path.)*

**Lapse trigger 4, read for PR 2.** It fires at activation, not at merge: without GitHub's keys the api registers no
GitHub and the list stays `["google"]`. It is read here because activation has no PR.
- **(a)–(d)** Amendment (16)'s reading stands. This PR changes no login's outcome: it makes GitHub registrable, and
  the lower start budget only refuses a flood of starts sooner.
- **(e) before merge, 2026-09-27T00:28:49Z,** read-only on the box over `ssh jp-vps` (`docker exec` into the running
  containers, which were created 2026-09-26T20:48Z from images built before PR 1 merged):
  - `Auth__RegistrationsOpen` in the running api container is `false`. Two `Auth__OAuth__Google__` variables are set
    and no `Auth__OAuth__GitHub__` one.
  - The providers list, read from inside the web container, answers `200 ["google"]`.
  - There are 2 accounts, 0 created after 2026-09-26T19:14Z, and both are the controller's own, counted against a
    hash of the whole normalised address, the `+` tag stripped and the domain included (`security-auditor` m-4 on
    #1882), never printed.
  - `identity."AspNetUserLogins"` holds `google` 1.
- **(e) at activation** is §3d's reading, as a dated comment on #1732. The next amendment transcribes it.

**DoD 8 for PR 2** (`security-auditor`, 2026-09-26).
- **New personal data, reached only once GitHub is activated:**
  - `AspNetUserLogins` rows with `login_provider = github`. `provider_key` is GitHub's numeric `id`, written in
    invariant decimal and kept as long as the account; never the login name, which can be changed and then taken by
    someone else. The id can be looked up publicly against the GitHub profile, so it is an identifier across
    services (Art. 4(1)).
  - the OAuth-state record, 10 min;
  - the pending-link grant (address and GitHub id, 10 min), written at every GitHub login whose identifier is not
    yet linked, with or without an account;
  - the consent grant after the code (address and GitHub id, 10 min), only for an address without an account while
    registration is open;
  - GitHub as a new source (Art. 14(2)(f)), and as an independent-controller recipient of the knowledge of the
    login;
  - received but not stored: the public profile, and every address on the account with its flags;
  - a second third-country transfer (above).
- The category was already declared (D8, and the privacy policy's external-login identifier).
- **Logging:** never the id, the login, an address, the code, a token, `error_description` or `error_uri`.
- **Art. 15:** the manual channel answers from the register. **Art. 17:** the foreign-key cascade removes the link
  with the account, whatever the provider.
- **No new notice:** the row is on `/logga-in` before the click. **No DPIA:** Art. 35(3)(a)–(c) are all negative.
  **Not Art. 22:** where the address rule refuses, the code path remains.
- **The register** (`docs/runbooks/gdpr-processing-register.md`, gitignored, written in the main copy) gains GitHub as
  a source, the `github` rows of `AspNetUserLogins`, the grant sentence for purposes 5 and 6, and the GitHub Chapter
  V entry with its lapse set.

#### Amendment 2026-09-27 (18) (#1745, part 6b, PR 3) — GitHub login in one click, by Klas's decision; the findings stand

*Klas reopened Amendment (16)'s form after PR 2 (#1883) merged and before GitHub was activated. A form round
(`security-auditor`, `dotnet-architect`; `docs/reviews/2026-09-27-1745-one-click-{security-auditor,dotnet-architect,dotnet-architect-s6}.md`),
routed by `senior-cto-advisor` (`…-one-click-cto.md`), put the choice to him. He decided; `senior-cto-advisor`
ruled the build (`…-1745-s1-cto.md`) and `security-auditor` wrote the copy, the register text and the security
part below (`…-1745-s1-security-auditor.md`). D8's GitHub parenthesis, Amendment (16)'s invariant and form, and
Amendment (17)'s start-path sentences are corrected in place; this block records why.*

**Klas's words, verbatim.** Each is a substring of the session transcript, read back by script.
1. **The reopening, 2026-09-27T02:30Z,** typed in chat:

   > Jag har en synpunkt sedan. Jag tror jag gjorde fel val. Hela poängen med OAuth är att man kan logga in med ett klick. Dvs. Jag vill inte att man får en 6 siffrig kod första gången med GitHub.  Man ska precis som med Google loggas in direkt

   Put to him through AskUserQuestion, "Hur vill du gå vidare med GitHub-inloggningens första gång?", he chose
   **"Utred ett klick (Rekommenderad)"**.
2. **Question C, as it was sent, 2026-09-27T03:01Z.** The chat text before it:

   > Du vill att GitHub ska logga in direkt, som Google. Det går inte fullt ut, och skälet är GitHub, inte vårt bygge. Google är självt brevlådan för en Gmail-adress, och för en företagsadress i Google Workspace styr företaget både brevlådan och Google-kontot. När Google säger att adressen är din vet vi att du har tillgång till den just nu, precis som när du skriver in en kod. GitHub har bara noterat att någon en gång klickade på en länk i ett mejl till adressen, och kontrollerar det inte igen. Om adressen har bytt ägare sedan dess, till exempel när en arbetsgivare ger en tidigare anställds adress till en ny person, skulle ett klick med GitHub släppa in fel person i ett konto. Det skulle också låta någon skapa ett konto som den verkliga ägaren sedan lägger sitt cv i. Ett klick utan kod för alla går därför inte att bygga säkert. En riskaccept kan inte heller bära det, eftersom den bara gäller så länge du är ende användaren och upphör före första testanvändaren.
   >
   > Det här går att bygga säkert: en ny användare loggar in med GitHub utan kod, godkänner villkoren och kan direkt titta på jobb och företag. Första gången hen sparar något, till exempel laddar upp ett cv, sparar en ansökan eller en bevakning, skickar vi en kod till adressen. Ett konto som aldrig bekräftas raderas efter några dagar. Om adressen redan har ett konto krävs fortfarande en kod en gång, som i dag, eftersom det kontot har innehåll. Ändringen gör skillnad först när registreringen öppnas, och för ditt eget konto ändras ingenting. Det är ett större bygge, och LinkedIn ärver samma form. Den som har en Gmail-adress kan redan i dag logga in med Google med ett klick.
   >
   > Tillägg från senior-cto-advisor: Koden försvinner inte för en ny användare, den kommer senare: första gången hen sparar något, till exempel ett cv, en ansökan eller en bevakning. Bygget är uppskattningsvis tre gånger så stort som den första GitHub-PR:en (#1882): fyra PR:er, en databasmigrering och en spärr som varje kommando i appen, också framtida, måste klassas mot. Läget där man kan titta men inte spara liknar gästläget som du tog ur MVP 2026-08-30. Med (b) väntar registreringen och testanvändarna på bygget, med (c) gör de inte det.

   The question, "Frågan: hur ska GitHub-inloggningen fungera för nya användare?", with the options:
   - **(a) Som i dag (rekommenderas)**: "(a) Som i dag: en kod första gången per GitHub-konto, därefter ett klick. GitHub kan aktiveras nu. (rekommenderas)"
   - **(b) Bygg före registreringen**: "(b) GitHub aktiveras nu som i dag. Innan registreringen öppnas byggs en ändring så att en ny användare kommer in med ett klick och får koden först när hen sparar något."
   - **(c) Bygg efter registreringen**: "(c) GitHub aktiveras nu som i dag. Ändringen byggs efter att registreringen har öppnats och efter LinkedIn-inloggningen, så att testanvändarna inte väntar på den. Fram till dess får en ny användare koden första gången, som i dag."

   **His answer, 2026-09-27T03:07Z:** "Nu överdriver ni säkerheten igen. Detta handlar om en App där man kan söka och följa upp jobb. Ingen bank, eller annan viktig känslig app. Jag har på flera andra sidor, med ännu mer känslig data, t ex Vercel, alltid kunnat registrera mig med ett klick via GH OAuth. Vi ska göra det enkelt inte onödigt krångligt.  Detta är mitt beslut och jag accepterar risken!"
3. **The scope, 2026-09-27T03:19Z.** "Frågan: ska ett klick gälla alla inloggningsleverantörer?" He chose **"(a) Ja, alla (rekommenderas)"**, whose text
   was "(a) Ja, alla: LinkedIn byggs med ett klick, och Google släpper in alla adresser Google har verifierat, i en egen ändring. (rekommenderas: en regel för samma sak)"

**What the decision is, and what it is not.**
- It is Klas's override at a §12 STOPP (AGENTS.md §12; CLAUDE.md §9.6). `security-auditor`'s M-1 and Major 2 stand,
  not re-graded and not signed. It is not an acceptance under §9.6 (3), whose bound is neither claimed nor measured,
  and the findings are not resolved by acceptance. This PR therefore carries `blocked` and neither `automerge` nor
  `agents-done`, and Klas merges it himself.
- Question C told him that the risk continues past the first test user, and his words name registering in one click,
  which is Major 2's case. No further question is owed. The M-7 grant of the registration flip points here.

**The form (`senior-cto-advisor`, 2026-09-27).**
- The GitHub adapter makes a `VerifiedEmail`, as Google's does, and `ExternalIdentity` is
  `(Provider, Subject, VerifiedEmail Email)`. `ExternalAddress`, `AssertedEmail` and `AssertedLoginProof` are
  deleted: a union with one live arm is collapsed. Which address qualifies is each adapter's own rule: Google's is
  authority (Amendment (14)), GitHub's is Klas's decision.
- GitHub's rule is unchanged and fail-closed, and it is now the whole gate: the list's one primary entry, `verified`
  the JSON `true`, never `@users.noreply.github.com`, storable. `unverified_user_email` is `AddressRefused`, 400.
- A GitHub login takes Google's path through `LoginProofOutcome.ResolveExternalAsync` unchanged: the address names
  the account (`ExternalAddressMatch`), an identifier linked to another account is refused and never moved, the first
  login links before the session and records the inbox proof, and a new address earns purpose 4 and waits for the
  terms. The session is `LoginMethod.GitHub = 4`.
- **Deleted in the same PR, nothing left dormant:** `PendingLinkChallenge`, the callback's `codeRequired` answer, the
  found-link and code-bound resolution in `LoginProofOutcome`, `SessionEvidence`, grant purposes 5 and 6, the verify
  request's `LinkGrant`, the web's provider code step and its copy, and `GitHubFirstLoginTests` (replaced by
  `GitHubLoginTests`). Keeping them would have meant tests stubbing a port with a value no adapter makes (AGENTS.md
  §5 `Tests:`), or security code without tests; both are §12 classes. `LoginChallengeAdmission` stays, with the code
  request as its one consumer. `ffc781c7` (#1882) is the archive if a provider ever needs the code-bound form again.
- **Retired numbers, never reused:** grant purposes 5 and 6 (`GrantAssertionTests` pins both undefined), and EventId
  1029.
- **Rejected:** a handler branch treating an asserted address as authoritative, which moves the decision out of the
  adapter (Amendment (16) already refused a provider flag); keeping the union with "authoritative" false for GitHub;
  a third arm with no behaviour of its own; dormant machinery for 6c; two PRs; relaxing Google's rule in this PR.

**The asymmetry with Google, named.** Until a follow-up lands, Google is stricter than GitHub: it admits only an
address it is authoritative for (Gmail, Workspace), and a Google account with any other address is refused and uses
a code. Klas's scope answer (3) removes the asymmetry in a separate change, "Google admits every address Google has
verified", with its own `security-auditor` reading, merged by Klas. 6c (#1746) is built in one click, and its form
comment 5849749630 is superseded.

**Residuals the ruling adds** (`senior-cto-advisor`, from Major 2):
- An account created through GitHub on an address its creator does not hold cannot re-authenticate, since D5's codes
  go to that inbox (Major 2 (iii)).
- GitHub's flag confirms an older unconfirmed account and revokes its sessions, as Google's authority does: one proof
  has one meaning.

**`security-auditor`, 2026-09-27: the findings, the residual and DoD 8 under the one-click form.** Nothing below
re-grades or withdraws a finding, and none of it is a §9.6 (3) acceptance.

**The findings stand as graded.**
- **M-1 (2026-09-26, `docs/reviews/2026-09-26-1745-form-security-auditor.md`): Major, GDPR-implicated**
  (Art. 5(1)(f), 32(1)(b)). GitHub's `verified` flag now alone links an identifier, creates an account and opens a
  session, which Amendment (16)'s invariant forbade.
- **Major 2 (2026-09-27, `docs/reviews/2026-09-27-1745-one-click-security-auditor.md`): Major, GDPR-implicated**
  (Art. 5(1)(f), 32(1)(b), 25(1); 5(1)(d) and 12(2) for an account that cannot re-authenticate). One click for an
  address without an account is account pre-hijacking (Sudhodanan & Paverd, USENIX Security 2022, §4.5), with a
  stale flag where the paper has an unverified one. This PR builds it. It is Major because it is dormant while
  registration is closed; **its grade makes it Blocker class once registration opens (#734)**, PII exposure, the
  rule applied to M-2 on #1783. That is the grade's own schedule, not a later re-grade, and a Blocker has no §9.6
  route.
- **No acceptance exists.** Klas decided at a §12 STOPP and merges this PR himself. `security-auditor` did not sign.
  The bound of §9.6 (3) is neither claimed nor measured. The decision withdraws the remedy only: not the findings,
  not their grades, not what is unmeasured.

**The residual, in plain words.**
1. **A reassigned address opens another person's account.** GitHub's `verified` records that someone once followed a
   mailed link. GitHub does not check it again while mail still arrives, and `/user/emails` carries no date. When an
   address passes to a new holder (an employer or school reissuing it, a recycled mailbox, a lapsed domain registered
   again), the former holder's GitHub account keeps the flag. With one click it opens a session of up to 180 days in
   the account the new holder has here, and reads everything in it, CVs and their original files included.
2. **Account pre-hijacking.** Once registration is open, the same GitHub account can create the account first. It is
   born `email_confirmed = true`, so when the address's holder later logs in with a code, no session is revoked and
   the link stays. What the holder then adds, the GitHub account reads.
3. **Without an attacker.** A user whose GitHub primary is a work address creates an account and uploads a CV. The
   address passes to a colleague, who logs in with a code and reads it. The first user can neither delete the
   account nor change its address without the inbox, since D5 sends the re-authentication code there; Art. 16 and
   17 then go through kontakt@ by hand.
4. Enterprise Managed Users' addresses were verified without a mail until 2024-08-01. Whether an administrator's
   address change yields a verified address today is unmeasured.

**What still bounds it.**
- Amendment (14)'s address invariant (`security-auditor` M-1, 2026-09-25) stands: GitHub's primary address must be
  the account's own at each login, and an identifier linked to another account is refused and never moved.
- For one account the residual ends when its address changes: the GitHub login is then refused, and
  `/auth/change-email/confirm` logs every session out. For every account it ends when GitHub's keys are removed
  (`vps-deploy-stack.md` §3d). A single link is removed by hand; there is no self-service unlink.
- Nothing tells an account holder that a GitHub account was linked (OWASP ASVS 4.0.3 V2.2.3; `security-auditor`
  Minor, 2026-09-26, read again at the #734 flip). Under this form that mail would be the only way the holder of an
  address learns of (1) or (2).
- `security-auditor`'s `ExternalAddressMatch` signature (Amendment (16)) covers code-bound links only and requires a
  provider that binds without a code to be read again from the start. That reading is not done, so the case-blind
  branch carries no signature for GitHub. It falls under M-1 and is no separate finding.

**Lapse trigger 4 fires in this PR** (the `VerifiedEmail` rule and the outcome table change for a live provider).
- **(a)** stands: the path mints no secret that can be guessed, and the code arm's 0.003 %/day and 1.089 %/year are
  unchanged.
- **(b)** does not hold for GitHub. The set that can obtain a session grows from those who can receive the code to
  those who hold GitHub's flag, so "mail is the only way in" is false for every address GitHub has marked verified.
  Nothing is guessed, so the arithmetic does not bound that set.
- **(c)** For a GitHub-flagged address, a third party spending the mint budget no longer locks its holder out.
- **(d)** The residual above: declared, not measured.
- **(e)** Before merge, because a merge reaches the box without an activation step, and again at activation, never
  inherited: `Auth__RegistrationsOpen` in the running api container, whether any `Auth__OAuth__GitHub__` variable is
  set, the providers list from inside the web container, the accounts and whether each is the controller's (the hash
  of (17)), and `identity."AspNetUserLogins"` by provider.

**When it reaches someone other than the controller:** trigger 1 (#734) or trigger 2 (the first account that is not
Klas's). At either, `security-auditor` reads this amendment again, and Major 2 is reported as a Blocker. **Home:**
this amendment. **Reader:** Klas Olsson. Nothing detects trigger 2 automatically.

**DoD 8, as it changes for GitHub** (Amendment (17)'s list).
- **No longer written:** the pending-link grant (purpose 5); the consent grant after the code (purpose 6); the login
  challenge, its address index and its per-address budget keys for GitHub's address; the login mail to that address;
  the login cookie carrying it.
- **Written instead:** the external-login grant (purpose 4: address and GitHub id, 10 min), only for an address
  without an account while registration is open; the `github` row in `AspNetUserLogins` at the first login, without
  a code; an account born `email_confirmed = true` on GitHub's flag.
- **A new data subject:** the holder of an address a GitHub account asserts, who may not hold that GitHub account.
  Their address becomes an account's address, or links a GitHub account to theirs, and they are told nothing: we
  cannot know that the two differ (Art. 14(5)(b)). Declared, not measured.
- **Unchanged:** the category (D8); Chapter V, since the endpoints, the scope `user:email` and the absence of a
  stored token are the same, so the register's GitHub entry and its lapse set stand; no DPIA (Art. 35(3)(a)–(c));
  not Art. 22, since the code path remains where GitHub's address is refused; Art. 15 from the register; the cascade
  under Art. 17; the logging rule of (17).
- The privacy policy's GitHub paragraph and the cookie policy's `__Host-jobbliggaren_login` change, with
  `CurrentPrivacyPolicyVersion`.

**The start path's bound, re-measured 2026-09-27** at 30 per minute with purpose-4 grants, through the production
stores: 330 flows took 1 211 832 bytes and 330 consent grants 1 231 936, so 630 records at 3733 bytes bound 2 351 790
of 67 108 864 (3.5 %). Amendment (17)'s command regenerates it.

**(e) before merge, 2026-09-27T03:48:37Z,** read-only on the box over `ssh jp-vps` (`docker exec` into the running
containers), with the box's git at `066a7fb`:
- `Auth__RegistrationsOpen` in the running api container is `false`. Two `Auth__OAuth__Google__` variables are set
  and no `Auth__OAuth__GitHub__` one.
- The providers list, read from inside the web container, answers `200 ["google"]`.
- There are 2 accounts, 0 created after 2026-09-27T00:28:49Z, and both are the controller's own, counted against a
  hash of the whole normalised address as in Amendment (17), never printed.
- `identity."AspNetUserLogins"` holds `google` 1.
- `public.job_seekers` holds 0 rows whose `privacy_policy_version` is `2026-09-27`, so the version that now names
  two texts is carried by no row (`security-auditor` (3)). If the merge day is later, the dates and
  `CurrentPrivacyPolicyVersion` move to it.
- **(e) at activation** is §3d's reading, as a dated comment on #1732, and the next amendment transcribes it.

#### Amendment 2026-09-27 (19) (#1746, part 6c, PR P) — the login page per Klas's notes, and a quiet continuation hop

*After the first GitHub login Klas left three notes on `/logga-in` for 6c. A form round took them together with
LinkedIn (`security-auditor`, `dotnet-architect`, `design-reviewer`, `test-writer`;
`docs/reviews/2026-09-27-1746-form-{security-auditor,dotnet-architect,design-reviewer,test-writer}.md`), and
`senior-cto-advisor` routed it (`…-1746-form-cto.md`). This amendment is PR P's: the page and the hop. LinkedIn is PR
L's, with its own amendment. "Page form", Amendment (15)'s page and continuation-document bullets, Amendment (11)'s
lede sentence, D4's citation of a repealed Act and the References are corrected in place; this block records why.*

**Klas's words, verbatim.**
1. **His notes**, as #1746 comment 5854069081 records them (2026-09-27): *"När jag loggar  in ser jag någon sida-
   flasha förbi väldigt snabbt, mindre än en sekund, innan jag kommer till Översikt."* · *"Logga in sidan har för
   mycket brus..."*, naming two sentences: *"Du förblir inloggad på den här enheten i upp till 180 dagar. Logga ut finns på
   varje inloggad sida." helt onödig.* and *"Du loggar in med en kod som vi skickar till din e-postadress." Helt
   onödig....* · *"Knapparna fortsätt med google.. osv käns för mycket whitspace, ev. kan vi göra dom mer anpassade
   till sidan."*, with Claude's own login page as his reference.
2. **`security-auditor`'s question D**, put through AskUserQuestion on 2026-09-27, as it was sent: "Du vill ta bort
   raden "Du förblir inloggad på den här enheten i upp till 180 dagar. Logga ut finns på varje inloggad sida." från
   inloggningssidan. Den kan inte tas bort helt utan att ett säkerhetsfynd står kvar, men den kan bli kortare. Enligt
   reglerna för kakor (lagen om elektronisk kommunikation) och EU-myndigheternas vägledning räknas en inloggning som
   finns kvar efter att webbläsaren stängts inte som strikt nödvändig, så användaren måste godta den. När du valde att
   alla ska förbli inloggade utan kryssruta byggde vi på att själva inloggningen är det godtagandet, men bara om raden
   står där man loggar in. Att cookiepolicyn säger 180 dagar räcker inte, eftersom den inte står där. Kod- och
   länkinloggningen visar raden på sina egna steg. Den som loggar in med Google, GitHub eller LinkedIn i ett konto som
   redan finns ser inget annat steg, så där är inloggningssidan det enda stället. Det här signerar jag nu: raden blir
   "Du förblir inloggad i upp till 180 dagar, eller tills du loggar ut." och får stå direkt ovanför eller direkt under
   knapparna. Samma kortare rad gäller då också på kod-, villkors- och länksteget. Frågan: vad ska hända med raden på
   inloggningssidan?" His answer: **"(b) Ta bort raden"**, whose text was "(b) Raden tas bort från inloggningssidan. Då
   står mitt fynd kvar osignerat, som fynden för GitHub. Det gäller bara dina egna konton i dag, men raden måste
   tillbaka innan det första kontot som inte är ditt." Her (a), the shorter string, was declined, so the string is
   unchanged on the three other steps.
3. **`senior-cto-advisor`'s question on the PR form**, the same day: "Frågan: ska 6c bli en eller två PR:er? Du bad om
   en PR. Jag föreslår två. …" His answer: **"(a) Två PR:er, sidan först"**.
4. **`dotnet-architect`'s measurement question**, the same day ("vill du göra en mätinloggning med LinkedIn innan
   bygget?"): **"(b) Nej, vi mäter vid aktiveringen"**. It concerns PR L.

**What PR P changes.**
- **The continuation document** paints the app's canvas and holds its content invisible for two seconds
  (DESIGN.md §11.6, `design-reviewer` Major 5). The document gains one constant
  `<style>`: the light values of `--jp-canvas`, `--jp-ink-1`, `--jp-heading-1` and `--jp-accent-700`, joined to
  `globals.css` by a test, and the system tail of `--jp-font-sans`. The content is hidden only inside the keyframes.
  The refresh stays `0`, the same target as the link, and the link is 44 px high. Amendment (15)'s "no style" and its
  "ratified deviation" are corrected in place.
- **`/logga-in`.** The lede is struck in both orders and its key deleted (ADR 0144 lists it as not bound). The
  persistence line leaves the page by Klas's answer (2), and the rows lose their `aria-describedby` with it; the line
  stays unchanged on `/logga-in/kod`, `/villkor` and `/lank`. The divider reads "eller" / "or", since the label under
  it names the way.
- **The provider rows** are centred, 40 px high and 8 px apart. At ≤768 px the Button primitive's floor (#1899) lifts
  them to 44 px. An inactive row keeps its "Kommer snart" at the far end.
- **`design-reviewer` Major 2 does not hold** (`senior-cto-advisor`). Klas's answer of 2026-09-17 (this ADR's header)
  keeps a provider row without keys visible and inactive, and every state that renders one lacks keys. So LinkedIn
  shows "Kommer snart" between the two live rows until it is activated.

**The persistence line on `/logga-in`: Klas's decision, and the finding stands.** `security-auditor`'s text for this
outcome, verbatim (`…-1746-form-security-auditor.md`, (8)):

> Removed from `/logga-in` by Klas's decision; `security-auditor`'s Major 4 stands unsigned. A provider login into
> an existing account creates the persistent session with the persistence stated nowhere on its path, the condition D4
> point 2 sets for persistent-by-default (ePrivacy Art. 5(3); WP194 §3.2). Dormant while every account is the
> controller's; Blocker class at trigger 1 or 2. The line returns before either trigger.

- It is Klas's override at a §12 STOPP, not a §9.6 (3) acceptance, so this PR carries `blocked` and neither
  `automerge` nor `agents-done`, and it is merged on Klas's "GO merga".
- **Binding:** the line returns on `/logga-in`, in the form `security-auditor` then signs, before trigger 1 (#734) or
  trigger 2 (the first account that is not Klas's). The option Klas chose says the same. **Home:** this amendment,
  and a row in #734's condition table written when this PR merges. **Reader:** Klas Olsson. Nothing detects trigger 2
  automatically.
- **"Dormant", measured before merge, 2026-09-27T10:54:26Z,** read-only on the box over `ssh jp-vps` (`docker exec`
  into the running containers): `Auth__RegistrationsOpen` `false`; 2 accounts, 0 created after 2026-09-27T08:00:43Z,
  both the controller's own by the whole-address hash of (17), never printed; `AspNetUserLogins` `github:1,google:1`.
  If the merge is on a later day, the reading is taken again that day.
- D4 and its point 2 are unchanged: D4 lists the steps that create a session, and point 2 is `security-auditor`'s
  argument. ADR 0144 row 2 never bound the placement on `/logga-in`, and DESIGN.md §8 rule 7 is not rewritten for one
  owner's decision (the precedent is (18), where M-1's invariant was withdrawn, not rewritten).

**`security-auditor` on the continuation document**, verbatim except for the sentence on F10's scope, which is
`senior-cto-advisor`'s to rule (below):

> **The continuation document.** 6a's m-1 holds with one inline `<style>`; F13.4's unstyled form was the design's, not a
> security requirement. The style is a constant: nothing interpolated; no `url(`, `@import`, `image-set(`, `@font-face`
> and no backslash; after the `charset` and `referrer` metas; no script, no subresource but the `data:` icon; the reveal
> is CSS only. The Strict harness runs in the PR (chromium and firefox, both controls green), and branch (vi) measures
> that the document fetches nothing.

**F10 fires** (`senior-cto-advisor`, 2026-09-27). The trigger "fortsättningshoppet ändras" covers any change to the
document's elements, attributes or head order, a `<style>` included.
- **Measured 2026-09-27T10:37Z:** `pnpm exec playwright test -c playwright.oauth-strict.config.ts`, Playwright
  1.63.0, Windows 11. chromium 153.0.8010.12 and firefox 155.0 passed all seven branches, both controls green. webkit
  26.6 (Playwright's Windows port) failed (ii) and (iv)'s precondition, as it did in 6a, and is void for the Strict
  premise.
- **New branch (vii)** (`test-writer` Major 3): with the refresh's navigation answered 204, the "Fortsätt" link is
  hidden during the hold, visible after it, and its click carries the Strict session cookie to the target. The actor
  in operation is a browser that blocks the refresh, such as Firefox's `accessibility.blockautorefresh`; 204 is the
  test's mechanism.
- **The Safari reading is void.** It has never been taken (Amendment (15)). It is owed at the first successful
  external login in Safari after this PR deploys, with any provider, as a dated comment on #1732.

**Rendered 2026-09-27** (production build of this PR over a stub api; `C:/tmp/jobbliggaren-visual/1746/r2p/`).
- `/logga-in` at 375, 1280, 1920 and 3440, both orders:
  - rows 40 px at 1280 and above, 44 px at 375 and 320, 8 px apart;
  - active rows centred, the inactive row `space-between`;
  - no description on any row, no lede, no persistence line;
  - at 1280 the address form starts at 475 px, against 626 px before.
- No horizontal scroll at 320 px. At 188 px (200 % zoom of 375), the site header's language switcher and the footer's
  brand column overflow by 23 px; this PR changes neither.
- **The hop:**
  - A chromium video with a target that answers after 800 ms shows 880 ms of canvas colour, then the target, and no
    frame with content.
  - With a target that answers after 3 s: about 2 040 ms of canvas, then the fallback for about 1 s, then the target.
  - Firefox with `accessibility.blockautorefresh` stays on the callback and shows the link after the hold.
  - A CSP without `'unsafe-inline'` refuses the style and shows the 6a document, whose link takes Tab.
  - During the hold the accessibility tree is empty and Tab reaches nothing.

**The 6b activation readings, transcribed** (Amendments (17) and (18): "the next amendment … transcribes it"). Counts
only.
- **#1732, 2026-09-27T06:59:30Z, measured 06:57:48Z: activation.**
  - PR #1888 merged as `c2050e8f` at 06:23:46Z, on Klas's GO; image build run 36299991393. The box's git was
    fast-forwarded `066a7fb` → `c2050e8`, the deploy tree equal to the merge, and the ACL templates showed a diff of 0
    against `066a7fbf`, so no ACL republish. The reconcile at 06:48:33Z recreated api, web and worker on the merge's
    `sha-c2050e8` images.
  - The secret was injected with `JBL_INJECT_GITHUB=1` (40 characters, mode 400). The two `.env` lines first landed
    only in nano's `.env.save`; they were verified masked and moved in place, with `.env.bak.20260927-pre-github`
    kept. The client id: 20 characters, `Ov` prefix. `--check` exited 0, and api was recreated under the reconcile
    lock at 06:57:12Z.
  - `Auth__RegistrationsOpen` `false`; 2 Google and 2 GitHub variables; providers `200 ["google","github"]`. The web
    start answered 302 to `https://github.com/login/oauth/authorize` with exactly `client_id`, `code_challenge`,
    `code_challenge_method`, `redirect_uri`, `scope` and `state`: `scope=user:email`, S256, the box's callback, and no
    `offline_access`. The flow cookie: `Path=/; Max-Age=600; Secure; HttpOnly; SameSite=lax`.
  - 2 accounts, 0 created after 2026-09-27T00:28Z, both the controller's; `AspNetUserLogins` `google:1`;
    `privacy_policy_version = '2026-09-27'` 0 rows.
  - **Chapter V was re-read after the keys were placed, not before, as §3d orders.** The miss is recorded here; no
    lapse had fired (DPF "GitHub" Active, Non-HR; (EU) 2023/1795 in force; C-703/25 P pending; the GitHub ToS and
    Privacy Statement of 2026-04-27 unchanged in the points (17) relies on).
- **#1732, 2026-09-27T08:06:06Z, measured 08:00:43Z: the first GitHub login.**
  - Klas used "Fortsätt med GitHub"; GitHub's consent screen asked only for "Email addresses (read-only)". He landed
    on `/oversikt` in one click, with no code.
  - `AspNetUserLogins` `github:1,google:1`; the `github` row is the controller's account, its `provider_key` numeric,
    `provider_display_name` NULL. `User.ExternalLoginLinked` `{"provider":"github"}` 1 after activation.
    `User.InboxProvenByLogin` since activation 0 (the account was already confirmed). The log since 06:57Z: one
    `login_succeeded … Method=GitHub`; EventId 1022, 1023 and 1028 zero; no fail, crit or unhandled.
  - **The box shares the local OAuth client (`security-auditor` m-4, Amendment (17)), by Klas's acceptance.** Its
    client id and secret are hash-equal to the local development client's, compared by hash, never printed. Klas,
    2026-09-27, verbatim: "varför kan jag inte använda samma nyckel som i appsettings ? Jag accepterar risken". The
    first reading's sentence that a separate app was created is superseded by this one. If the local secret is rotated,
    the box's secret file is replaced too. Whether the app issues expiring user tokens was not read. The tracked
    sentences that still describe a separate box app are corrected in PR L (`security-auditor` Minor 3).
  - The Apple-WebKit residual stayed open (the login was not taken in Safari). M-1 and Major 2 stand unsigned
    (Amendment (18)).

**Lapse triggers, read for PR P.** Trigger 4 does not fire: no provider, `VerifiedEmail` rule or outcome changes.
1–3 and 5–7 are untouched. The persistence line's removal is recorded above, with its own binding.

**DoD 8.** No new personal data. The privacy policy does not change; the cookie policy still states the 180 days and
does not change.

#### Amendment 2026-09-28 (20) (#1746, part 6c, PR L) — LinkedIn login in one click, by Klas's decision; the findings stand

*PR L is the second of 6c's two PRs (Amendment (19), Klas's answer 3). LinkedIn joins the one-click rule in the form
`senior-cto-advisor` routed (`docs/reviews/2026-09-27-1746-form-cto.md`), and `security-auditor`'s Minor 2 lands for every
provider in `dotnet-architect`'s form (`docs/reviews/2026-09-28-1746-l-minor2-form-dotnet-architect.md`). D8's contract
paragraph, Amendment (14)'s callback order and Amendment (17)'s "The box's OAuth App" are corrected in place; this block
records why.*

**What PR L delivers.**
- `LoginMethod.LinkedIn = 5` and `ExternalProviderKey.LinkedIn` (`linkedin`). `Known` is Google, LinkedIn, GitHub, the
  page's order; the providers list and the web mirror follow it.
- `LinkedInIdentityProvider`, registered only through its gate from a full `Auth:OAuth:LinkedIn` client
  (`client_secret_post`), behind the same port, callback and outcome function as Google's and GitHub's.
- LinkedIn's row on `/logga-in` carries no mark (DESIGN.md §3; `design-reviewer`: LinkedIn's rules do not list sign-in).
- The privacy policy names LinkedIn in its three sections, and says for every provider that the identifier is kept until
  deletion of the account is requested.
- The deploy mirror (compose, `.env.example`, `inject-secrets.sh`, joined to one another by
  `DeployComposeExternalLoginTests`) and `vps-deploy-stack.md` §3d's activation, with Chapter V read before the keys.

**The adapter's form** (`senior-cto-advisor`, binding).
- **The code is bound by the nonce** (form (b)), as `security-auditor`'s text below states it. *(corrected in Amendment 2026-09-29 (21): it is not; LinkedIn echoes no nonce, and form (a) stands as a declared residual)*
- **The flag counts only as the JSON `true`** (J). A string, `"true"` included, is refused with a cause of its own,
  `FlagIsString`, so the activation's reading of EventId 1023 shows from the log, without PII, whether D8's sentence
  about a string form still describes LinkedIn. If it does, accepting the string is a follow-up PR on a measured premise.
- **Apple's relay domain** (`privaterelay.appleid.com`) is refused as `NotAMailbox` before `VerifiedEmail.TryCreate`
  (`security-auditor` Minor 1). Whether LinkedIn can hand one over is unmeasured; the row asserts the refusal only.
- **The identity comes from userinfo**, and its `sub` must equal the id_token's (`SubjectMismatch`). `iss` and `exp`
  are not read (`senior-cto-advisor` 7.2 and 7.3).
- Every refusal has a closed cause: `ExchangeFailure` under EventId 1022, `EmailRefusal` under 1023. The two templates
  are byte-identical across the three adapters (`ExternalLoginLogTemplatesTests`).

**`security-auditor`'s text** (`…-1746-form-security-auditor.md`, (8)), verbatim except where noted: its placeholders
are resolved as PR L built it, and the copy question's (8a)–(8e) are applied
(`docs/reviews/2026-09-28-1746-l-copy-question-security-auditor.md`). Its paragraphs on the persistence line and the
continuation document are PR P's and stand in Amendment (19).

**`security-auditor`, 2026-09-27: LinkedIn under the one-click form, and the login page.** Nothing below re-grades or
withdraws a finding, and none of it is a §9.6 (3) acceptance (`docs/reviews/2026-09-27-1746-form-security-auditor.md`).

**The findings stand as graded.**
- **M-1 (LinkedIn), 2026-09-27: Major, GDPR-implicated** (Art. 5(1)(f), 32(1)(b)). LinkedIn is never the mailbox. Its
  `email_verified` is an "Indicator that Member's primary email has been verified" (Sign In with LinkedIn using OpenID
  Connect, updated 2024-08-08, read 2026-09-27): a past event, without a date. Under this form the flag alone links an
  identifier, creates an account and opens a session.
- **Major 2 (LinkedIn), 2026-09-27: Major, GDPR-implicated** (Art. 5(1)(f), 32(1)(b), 25(1); 5(1)(d) and 12(2) for an
  account that cannot re-authenticate): account pre-hijacking, as Amendment (18) records it for GitHub. Major because it
  is dormant while registration is closed; **its grade makes it Blocker class once registration opens (#734)**. That is
  the grade's own schedule, and a Blocker has no §9.6 route.
- **No acceptance exists.** Klas's scope answer (Amendment (18), point 3) makes LinkedIn one click, and this PR takes
  #1888's §12 STOPP shape. `security-auditor` did not sign; the bound of §9.6 (3) is neither claimed nor measured. The
  decision withdraws the remedy only.

**The residual** is Amendment (18)'s (1)–(3) with LinkedIn's flag. Declared, not measured: a LinkedIn member's primary
address is often a work address, so an address that has changed hands is likelier than for GitHub; and a job seeker
whose primary is a current employer's address has the search in the employer's mailbox, since codes and notices go
there and the employer's administrator can log in with a code. The consent step names "the primary email address" and
does not show it (#1888's named skip, Major 2 (iii)). **What still bounds it** is (18)'s list, with LinkedIn's keys in
§3d. `ExternalAddressMatch` carries no signature for LinkedIn and falls under M-1 (LinkedIn).

**The code is bound by an OIDC nonce, not PKCE.** LinkedIn documents PKCE for native clients only, and a
`code_verifier` fails its confidential token exchange (a third-party measurement, 2026-09-21). RFC 9700 §2.1.1 lets a
confidential OpenID Connect client use `nonce` instead, transaction-specific and bound to the user agent. *(corrected in Amendment 2026-09-29 (21): LinkedIn echoes no nonce, measured on the box 2026-09-29, so this form was not kept. No nonce is sent or checked, which withdraws the nonce clauses of the three bullets below. The id_token is still read, for `aud` our client alone (OIDC Core §3.1.3.7 (3)) and the `sub` equality (§5.3.2), and neither limits code injection.)*
- The authorization request carries `nonce` = the flow's S256 challenge, derived from the verifier in the protected
  state record. No `code_challenge` is sent, and no `code_verifier`.
- The id_token is read only from the token endpoint's response, over TLS to the pinned endpoint (OIDC Core §3.1.3.7
  (6)): no signature check, no JWKS. Before either token is used (RFC 9700 §4.5.3.2): `nonce` present and equal, `aud`
  our client id. `iss` is not gated: LinkedIn's documentation and its discovery document (read 2026-09-27) name
  different issuers, and TLS to the pinned endpoint authenticates it. If userinfo supplies the identity, its `sub`
  equals the id_token's (§5.3.2).
- An absent nonce is refused (§3.1.3.7 (11)). A refusal drops both tokens and logs EventId 1022 with a closed cause; no
  token, nonce or claim is logged.
- *(Placeholder resolved: not measured before merge, by Klas's answer 4 in Amendment (19), "(b) Nej, vi mäter vid
  aktiveringen". The first login on the box reads it.)* If LinkedIn does not echo the nonce: the check is deleted, the
  state and the `__Host-` Lax cookie bind the flow alone, and code injection is a declared residual, bounded by what
  keeps a code out of other hands: the callback's `no-referrer` and zero subresources, no 5xx line, exact redirect
  matching, and a provider-bound state taken once. *(corrected in Amendment 2026-09-29 (21): this is the measured case. Three logins on the box on 2026-09-29 read an id_token present, readable and for our client alone, with no `nonce` claim (#1732, comment 5884698337). The parameter goes with the check. The state and the cookie bind the flow to the browser, never the code, and (21) restates the bound.)*
- D8's "PKCE `S256` only" is corrected in place: PKCE S256 where the provider supports it; LinkedIn binds the code by
  the nonce. *(corrected in Amendment 2026-09-29 (21): by neither; see D8)*

**The access token** lives 60 days at LinkedIn, which documents no revocation. It is used at most once, against
userinfo, dropped, and never stored or logged. Lapse, on any of: it is stored or logged; a scope beyond `openid email`;
a LinkedIn endpoint other than the token endpoint and userinfo; LinkedIn documents revocation, which is then called on
every path that holds a token.

**Chapter V does not apply.** The counterparty of the server's calls is LinkedIn Ireland Unlimited Company, Dublin (API
Terms of Use, last revised 2022-12-13, for an individual residing in the Designated Countries), which is also the
controller for members in the EU/EEA and Switzerland (Privacy Policy, effective 2025-11-03). The BD DPA (2021-10-28)
makes the parties independent controllers here and applies SCCs only to a transfer out of the EEA. LinkedIn Ireland's
own transfers to LinkedIn Corporation are not ours and no basis we rest on. The register's LinkedIn entry holds the
reading of 2026-09-27 and the lapse set. No acceptance by Klas is owed; the readings are taken again at activation,
never inherited.

**LinkedIn's API Terms.** `provider_key` is the pairwise `sub`, the Terms' "Member Token", which §4.2 expressly lets us
store. §4.4: it is deleted upon the user's request or when the user closes the account with us, not at LinkedIn. The
account's links, for every provider, are deleted at the deletion request, both on the self-service path and when an
operator deletes on a mailed request (`account-deletion.md` §4.3) (`security-auditor` Minor 2). An account created
through LinkedIn keeps LinkedIn's address through that window; a question of the LinkedIn contract, not a GDPR finding.
§4.3's profile data is neither stored nor, under `openid email`, received.

**m-4, by Klas's answer.** For GitHub Klas accepted that the box shares his local OAuth client, 2026-09-27: "varför kan
jag inte använda samma nyckel som i appsettings ? Jag accepterar risken". The approved plan applies it to LinkedIn, and
it was not asked again. Residual: the box's LinkedIn secret also sits in a developer's `appsettings.Local.json`, and
the localhost redirect is registered on the client the box uses. Measured 2026-09-27: LinkedIn matches the redirect
exactly and refuses a subpath. Amendment (15)'s m-4(d) extends by name to LinkedIn's secret, with its lapse.
`vps-deploy-stack.md` §3d point 4, `deploy/.env.example` and Amendment (17)'s "The box's OAuth App" are corrected in
place to record GitHub's shared client (`security-auditor` Minor 3).

**Lapse trigger 4 fires in this PR** (a provider joins the `VerifiedEmail` rule and the outcome table).
- **(a)** stands: the path mints no guessable secret; the state is 256 bits, single use and cookie-bound, the nonce
  derives from a 256-bit verifier, the code is LinkedIn's. 0.003 %/day and 1.089 %/year unchanged; trigger 5 untouched. *(corrected in Amendment 2026-09-29 (21): no nonce is sent, and the verifier binds nothing for LinkedIn; the rest of (a) stands)*
- **(b)** does not hold for LinkedIn: the set that can obtain a session grows from those who can receive the code to
  those who hold LinkedIn's flag. Nothing is guessed, so the arithmetic does not bound it.
- **(c)** For a LinkedIn-flagged address, a third party spending the mint budget no longer locks its holder out.
- **(d)** The residual above, and code injection if the nonce is not echoed: declared, not measured. *(corrected in Amendment 2026-09-29 (21): the nonce is not echoed, measured 2026-09-29; code injection is the declared residual)*
- **(e)** Before merge, since a merge reaches the box without an activation step, and again at activation, never
  inherited: `Auth__RegistrationsOpen` in the running api container; whether any `Auth__OAuth__LinkedIn__` variable is
  set; the providers list from inside the web container; the accounts and whether each is the controller's (the hash of
  (17)); `identity."AspNetUserLogins"` by provider; the links held by accounts in their restore window (0, or removed
  in the same step); `public.job_seekers` rows carrying the new `privacy_policy_version`. At activation also: the web
  start (302 to `https://www.linkedin.com/oauth/v2/authorization` with `response_type=code`, `scope=openid email`, the
  box's callback, `state`, `nonce` and no `code_challenge`; the flow cookie's attributes); the LinkedIn app's
  registered redirects; the Chapter V readings; and, unless measured before merge, the first login's classes (nonce
  echoed, `email_verified`'s form, `sub` and `email` under the scope). *(corrected in Amendment 2026-09-29 (21): the web start carries `state` and neither `nonce` nor `code_challenge`. The nonce was measured not echoed on 2026-09-29, and the other two classes are read at the first login after (21)'s merge.)*

**When it reaches someone other than the controller:** trigger 1 (#734) or trigger 2. At either, `security-auditor`
reads this amendment again, and Major 2 (LinkedIn) and, under Klas's answer (b) to question D, Major 4 (Amendment
(19)) are reported as Blockers. **Home:** this amendment. **Reader:** Klas Olsson. Nothing detects trigger 2
automatically.

**DoD 8.**
- **New personal data, reached only once LinkedIn is activated:** `AspNetUserLogins` rows with `login_provider =
  linkedin`, `provider_key` LinkedIn's pairwise `sub`, kept until deletion of the account is requested; the OAuth-state
  record, 10 min; the external-login grant (address and `sub`, 10 min), only for an address without an account while
  registration is open; an account born `email_confirmed = true` on LinkedIn's flag; LinkedIn as a new source (Art.
  14(2)(f)), and LinkedIn Ireland as an independent-controller recipient of the knowledge of the login.
- **Received, not stored:** the id_token and a 60-day access token.
- **A new data subject:** the holder of an address a LinkedIn account asserts, who may not hold that account; told
  nothing (Art. 14(5)(b)). Declared, not measured.
- **No third-country transfer.** **Unchanged:** the category (D8); no DPIA (Art. 35(3)(a)–(c)); not Art. 22, since the
  code path remains where LinkedIn's address is refused; Art. 15 from the register; the cascade under Art. 17, except
  that every provider's links now go at the deletion request (`security-auditor` Minor 2); the logging rule of (17),
  which never admits the `sub`, an address, the code, a token, the id_token or a claim of it, the nonce, or
  `error_description`.
- The privacy policy names LinkedIn in its three sections and says, for Google, GitHub and LinkedIn, that the
  identifier is kept until deletion of the account is requested, with `privacy.updated` and
  `CurrentPrivacyPolicyVersion` on the merge day. The cookie policy does not change.

*(End of `security-auditor`'s text.)*

**Minor 2 as built** (`dotnet-architect`'s form; ADR 0146 D3 holds unchanged, so it needs no amendment).
- `IExternalLoginEraser.EraseAllAsync(userId)` deletes the account's rows in `identity."AspNetUserLogins"` in one
  statement keyed on the account, for every provider. It is registered outside the provider gate, since a provider
  whose keys were removed keeps its rows, and it takes no provider (a form pin, said to be one).
- `POST /me/delete` calls it after the commit and last, after the session teardown, on `CancellationToken.None`; never
  in `DeleteAccountCommandHandler`, whose command replays on a concurrency conflict (D3). Its one consumer is pinned.
  If it fails, the answer is 500 with the account deleted, signed out and its links kept.
- `HardDeleteAccountsJob` gains Steg 3, last and on every run: every login held by a soft-deleted account.
  Above 0 it warns with the count alone (EventId 2505). A failure there propagates and never delays a hard delete.
- `account-deletion.md` §4.3's operator path sets the deletion trigger and deletes the links in one statement; §3.3
  gains the standing query, expected 0.
- **Declared, for `security-auditor`:** a login that read the account as active before the soft delete committed can
  write its link after the erasure. The link grants nothing, since `PendingDeletion` is decided before any link is read
  (`LoginProofOutcome`), and Steg 3 deletes it at the next run. It is the one exception to the register's sentence that
  an account in the deletion window gets no new link; whether that sentence changes is hers to rule.

**Measured 2026-09-28.**
- The start path's bound (`senior-cto-advisor` 7.6), with `linkedin` now the longest key:
  `VolatileRedisOutOfMemoryTests.The_start_path_at_its_budget_bound_takes_at_most_a_sixteenth_of_the_instance`, run
  with `-showLiveOutput`, bounds 630 records at 3 733 bytes to 2 351 790 of 67 108 864 bytes (3.5 %; the limit is a
  sixteenth).
- A failure in the erasure answers 500 with the account deleted, signed out and its links kept (`DeleteMeTests`), and
  Steg 3 then takes them while the account waits for its hard delete (`HardDeleteAccountsJobIntegrationTests`).

**(e), read before merge, 2026-09-28T12:07:23Z**, read-only on the box over `ssh jp-vps` (`docker exec` into the
running containers). Counts only.
- `Auth__RegistrationsOpen` `false`; no `Auth__OAuth__LinkedIn__` variable; providers `200 ["google","github"]`.
- 2 accounts, 0 created after Amendment (19)'s reading. One is the controller's by the whole-address hash of (17). The
  other's address changed at 04:29:58–04:31:11Z that day, and the hash knows only the earlier address, so Klas's own
  confirmation of 2026-09-28 is its record: "Det var jag, och den nya adressen är min. Båda kontona är mina." No
  account event has followed.
- `AspNetUserLogins` `github:1,google:1`; 0 accounts in their restore window, so 0 links held by one (V3); 0
  `public.job_seekers` rows on privacy version `2026-09-28`.
- If the merge is on a later day, the reading is taken again that day.

**LinkedIn's subject ids are pairwise** (`dotnet-architect` N4): each app gives a member its own `sub`. A new client id,
including a move of the box to an app of its own, means deleting the `linkedin` rows first; each member's next login
links again through the address. The secret can be rotated freely. §3d carries the step.

**The activation** (`vps-deploy-stack.md` §3d) reads Chapter V first, then places the keys. If the first login logs
EventId 1022 with `NonceAbsent`, `IdTokenSubjectUnusable`, `SubjectUnusable` or `UserInfoRefused`, or 1023 with
`AddressAbsent`, `FlagAbsent`, `FlagIsString` or `FlagNotBoolean`, the keys come off until the follow-up PR has merged
(`senior-cto-advisor` 7.7). The follow-up is, for `NonceAbsent`,
deleting the nonce check, and, where `sub` or `email` needs `profile`, the scope `openid profile email`, each in
`security-auditor`'s form and each followed by a new activation. *(Amendment 2026-09-29 (21): the first login logged `NonceAbsent`, Klas kept the keys, and (21) is that follow-up.)*

**GitHub's logo rules, read 2026-09-28** (`design-reviewer` Minor 7, brand.github.com "Logo"; the page shows no date).
They permit a GitHub logo "to inform others that your project integrates with GitHub", and forbid modifying it, which
they say includes changing its colour or dimensions or combining it with other words or design elements. Whether the
Invertocat beside the row's label, `aria-hidden`, stays within that is `design-reviewer`'s to rule; if it does not,
DESIGN.md §3's rule for LinkedIn applies to GitHub in this PR.

**Lapse triggers, read for PR L.** Trigger 4 fires, as `security-auditor`'s text above reads it. 1–3 and 5–7 are
untouched.

#### Amendment 2026-09-29 (21) (#1746, part 6c, the follow-up PR) — LinkedIn echoes no nonce: the check and its parameter go, and code injection is a declared residual

*The follow-up Amendment (20) named for `NonceAbsent`, in the form `security-auditor` pre-signed in 6c's form round and
`senior-cto-advisor` routed ("Följd-PR", `docs/reviews/2026-09-27-1746-form-cto.md`). `dotnet-architect` ruled the form
and `security-auditor` signed it before code (`docs/reviews/2026-09-29-1746-nonce-form-{dotnet-architect,security-auditor}.md`).
D8's contract paragraph, Amendment (14)'s callback order and Amendment (20) are corrected in place; this block records
why.*

**The activation, 2026-09-29** (#1732 comment 5884618928, in substance).
- PR L #1919 merged as `ffeeec9d` at 04:31:41Z on Klas's GO, after the merge-day (e) reading (PR comment 5883681070).
  On his GO the box's git was fast-forwarded `c2050e8` → `ffeeec9` at 05:39:19Z; the reconcile at 05:48:26Z rolled out
  `sha-c464667` (#1924, `deploy/` unchanged since the merge), each running digest equal to that tag's on GHCR.
- Chapter V was read before the keys, as §3d orders: the API Terms of Use (last revised 2022-12-13), the Privacy Policy
  (effective 2025-11-03) and the BD DPA (effective 2021-10-28; §4, §10, Schedule A.2) name LinkedIn Ireland Unlimited
  Company as they did on 2026-09-27; the app's holder is Klas, a private individual residing in Sweden; none of the
  register's lapse conditions (1)–(5) had fired.
- The app answered the box's callback with `scope=openid email` by a 303 to its sign-in, and an unregistered control
  callback with its redirect_uri-mismatch page (05:46:04Z).
- The secret was injected at 05:51:34Z, sha256-equal to the local client's (m-4 by analogy, Amendment (20)). The two
  `.env` lines first landed only in nano's `.env.save`, as in 6b; they were verified masked and moved in place at
  05:57:46Z on Klas's GO. `--check` exited 0 and api was recreated at 05:57:59Z, healthy.
- Read at 06:00:47Z: registration `false`; providers `200 ["google","linkedin","github"]`; the web start a 302 to
  LinkedIn's authorization endpoint with exactly `client_id`, `nonce`, `redirect_uri`, `response_type`, `scope` and
  `state`, `scope=openid email`, a 43-character nonce distinct from the state and no `code_challenge`;
  `__Host-jobbliggaren_oauth` with `Path=/; Max-Age=600; Secure; HttpOnly; SameSite=lax`; 2 accounts, both the
  controller's by the two hashes of 2026-09-29; `AspNetUserLogins` `github:1,google:1`; 0 accounts in their restore
  window; 0 rows on privacy version `2026-09-29`.

**The first login, 2026-09-29** (#1732 comment 5884698337, in substance).
- Klas, in Brave on Windows, so Amendment (15)'s Apple-WebKit residual stays open. Three attempts, at 06:03:10Z,
  06:03:27Z and 06:03:38Z; each time the token exchange answered 200, then EventId 1022 `Provider=linkedin
  Cause=NonceAbsent Status=200`, and the page showed "Inloggningen med LinkedIn slutfördes inte".
- The adapter checks in a fixed order (`TryBindToThisFlow` at `ffeeec9d`), so that cause means LinkedIn's id_token was
  present, readable and for our client alone, with no `nonce` claim. **LinkedIn does not echo the nonce.** Userinfo was
  never called: `email_verified`'s form, and `sub` and `email` under `openid email`, are still unmeasured.
- Read back at 06:08:56Z: `AspNetUserLogins` `github:1,google:1`; 2 accounts, none new; no account event; 3 × EventId
  1022, all `NonceAbsent`, 0 × 1023 and 0 `login_succeeded`.

**What LinkedIn documents, read 2026-09-29** (CLAUDE.md §9.5).
- "Sign In with LinkedIn using OpenID Connect" (Microsoft Learn, updated 2024-08-08,
  https://learn.microsoft.com/en-us/linkedin/consumer/integrations/self-serve/sign-in-with-linkedin-v2): the word
  "nonce" does not occur, and the ID Token Payload table lists `iss`, `sub`, `aud`, `iat` and `exp`.
- "LinkedIn 3-Legged OAuth Flow" (Microsoft Learn, updated 2026-05-15,
  https://learn.microsoft.com/en-us/linkedin/shared/authentication/authorization-code-flow): the authorization request
  takes `response_type`, `client_id`, `redirect_uri`, `state` (not required) and `scope`, and no `nonce`.
- The discovery document (https://www.linkedin.com/oauth/.well-known/openid-configuration, read 11:51:08Z): no `nonce`
  in `claims_supported`.
- The measurement and the documentation agree. The echo was never documented; OIDC Core §2 was its only ground.

**Klas's decision, 2026-09-29, verbatim:** *"varför måste du ta bort, vi är fortfarande i dev-läge, inga riktiga konton,
kan inte allt vara kvar, och du ger mig startprompt för följd-PR ??"* The keys and the two `.env` lines stayed, against
§3d's "deactivate at once, and keep the keys out until the follow-up PR has merged". LinkedIn stayed in the providers
list and failed closed, since the check refused every login. It overrode the deactivation step once and left the rule
in §3d as written. Because the keys stayed, **this PR's merge is the re-activation**: the image build rolls it out, so
(e) is read before it merges.

**`security-auditor`'s pre-signature** (`docs/reviews/2026-09-27-1746-form-security-auditor.md`, verbatim): "Visar den
`NonceAbsent` förhandssignerar jag form (a): bara nonce-kontrollen raderas, och residualtexten i (19) gäller." Her
"(19)" is Amendment (20) as merged.

**The form** (`dotnet-architect`, binding).
- The `nonce` parameter leaves the authorization request as well: a nonce sent and never checked is what OIDC Core
  §3.1.3.7 (11) forbids, and nothing is left dormant (#1888's precedent, Amendment (18)). The request carries
  `response_type`, `client_id`, `redirect_uri`, `scope` and `state`, the five parameters LinkedIn documents.
- The port, both handlers and the state store do not change. The handler still mints and stores a verifier for every
  flow, and the LinkedIn adapter reads neither the challenge nor the verifier.
- The id_token path stays: `IdTokenAbsent`, `IdTokenMalformed`, `AudienceMismatch` (our client alone),
  `IdTokenSubjectUnusable`, and userinfo's `sub` equal to the id_token's (`SubjectMismatch`). The first login measured
  the first three. None of it limits the residual: an injected code still yields an id_token for our client, with the
  victim's own `sub`.
- `NonceAbsent` and `NonceMismatch` are deleted from the closed causes. EventId 1022 and its template do not change,
  and the two names are not reused, since three lines on the box carry one of them.

**`security-auditor`'s text** (`docs/reviews/2026-09-29-1746-nonce-form-security-auditor.md`, Q4a), verbatim except its
one placeholder, the report file, resolved:

**`security-auditor`, 2026-09-29: LinkedIn without the nonce, as pre-signed.** Nothing below re-grades a finding, and
none of it is a §9.6 (3) acceptance (`docs/reviews/2026-09-29-1746-nonce-form-security-auditor.md`).

**Major 3 (conditional), 2026-09-27: closed by the measurement, not by a fix.** Its premise was that LinkedIn's code
can be bound to the flow. It cannot:
- Three logins on the box on 2026-09-29 (06:03:10Z, 06:03:27Z, 06:03:38Z; #1732, comment 5884698337) each received a
  200 token response. Its id_token was present, readable and addressed to our client alone, and carried no `nonce`
  claim (EventId 1022 `NonceAbsent`).
- LinkedIn documents no `nonce` in two places: among the authorization parameters ("3-Legged OAuth Flow", updated
  2026-05-15), and in the id_token's payload ("Sign In with LinkedIn using OpenID Connect", updated 2024-08-08). Its
  discovery document lists none in `claims_supported`.
- It documents PKCE only for native clients, on an endpoint of its own that LinkedIn enables per app ("Authenticating
  with OAuth 2.0 for Native Clients", updated 2023-04-03).
- All four web readings are of 2026-09-29.
The finding closes as pre-signed in 6c's form round. Form (a) stands as a declared residual. The premise returns, and
the binding is owed again, if LinkedIn documents or echoes `nonce`, or accepts PKCE on its confidential web flow.
**Home:** this amendment. **Reader:** Klas Olsson. Nothing detects it automatically.

**Signed: `dotnet-architect`'s R1–R4 (`docs/reviews/2026-09-29-1746-nonce-form-dotnet-architect.md`), which are
form (a).**
- The authorization request carries exactly `response_type`, `client_id`, `redirect_uri`, `scope` and `state`, and
  neither `nonce` nor `code_challenge`.
  - A nonce that is sent and never checked breaks OIDC Core §3.1.3.7 (11)'s MUST and binds nothing. §3.1.2.1 makes
    the nonce optional in this flow.
  - A pin asserts the five keys, and asserts that the URL carries neither the flow's challenge nor its verifier.
- The port, both handlers and the state store are unchanged. The verifier is still minted and stored for every flow.
  LinkedIn's adapter uses neither it nor the challenge.
- The id_token path stays, which is what "only the nonce check" meant.
  - The id_token is read only from the token endpoint, over TLS. `aud` must be our client alone, checked before
    `sub`, and userinfo's `sub` must equal the id_token's (§5.3.2).
  - That is OIDC conformance for a token we receive. It limits nothing about code injection: an injected code yields
    a valid id_token for our client, carrying the victim's `sub`. No text may say that it binds the flow.
- `NonceAbsent` and `NonceMismatch` are deleted and never reused. Three historical 1022 lines on the box carry the
  first of them.

**The residual, as it now stands:** declared, not measured.
- **Nothing binds LinkedIn's code to the flow.**
  - The state and the `__Host-` Lax cookie bind the flow to the browser that started it. That stops login CSRF, but
    they do not bind the code.
  - Whoever obtains another member's unredeemed code for our client can therefore redeem it in a flow of their own
    and log in as that member (RFC 9700 §4.5).
- **What keeps a code out of other hands:**
  - the callback's `Referrer-Policy: no-referrer` and its zero subresources;
  - no log line that carries a code: the edge deletes `code` and `state` from the one line it writes, on a 5xx, and
    the callback never answers 5xx;
  - exact redirect matching at the authorization endpoint (measured 2026-09-27 and 2026-09-29). *(Amendment 2026-10-03 (23): measured at `www.linkedin.com`; our client also answers at `api.linkedin.com`, measured to match exactly on 2026-10-03)*
- **What confines a code that lands elsewhere:**
  - LinkedIn's token endpoint refuses a code whose redirect does not match (its documented `invalid_redirect_uri`;
    not measured);
  - a redemption needs the client secret.
  - The client the box uses also registers two other redirects (measured 2026-09-27): localhost (m-4) and the apex,
    `https://jobbliggaren.se/api/auth/oauth/linkedin/callback`. The box does not serve the apex, which completed no
    TLS handshake on 2026-09-29.
- **The code's own life:**
  - 30 minutes, as documented.
  - Single use is RFC 6749 §4.1.2's MUST, not measured for LinkedIn.
  - A member who has granted the app before is sent on without a consent screen (documented). A crafted request
    therefore mints a code for a signed-in member without prompting.

**The findings stand as graded.** M-1 (LinkedIn), Major 2 (LinkedIn) and Major 4 (Amendment (19)) are unsigned.
- Before this merge every LinkedIn login on the box failed closed at the nonce check, before userinfo, so LinkedIn's
  flag had bound nothing.
- This merge makes M-1 (LinkedIn) and Major 2 (LinkedIn) reachable there for the first time, and adds LinkedIn to
  Major 4's paths.
- It therefore takes #1888's §12 STOPP shape and is merged on Klas's "GO merga".
- No acceptance exists. The bound of §9.6 (3) is neither claimed nor measured.

**Lapse trigger 4 fires at this merge.** The keys stayed on the box by Klas's decision of 2026-09-29, so the merge is
the activation.
- **(a)** stands. The path mints no guessable secret: the state is 256 bits, single use and cookie-bound, and the
  code is LinkedIn's. 0.003 %/day and 1.089 %/year are unchanged, and trigger 5 is untouched.
- **(b)** does not hold for LinkedIn, as (20) reads it, and code injection widens the set: besides those who hold
  LinkedIn's flag, it includes whoever obtains another member's unredeemed code. Nothing is guessed, so the
  arithmetic bounds neither.
- **(c)** is unchanged from (20).
- **(d)** Two residuals, both declared and not measured: (20)'s, and code injection above.
- **(e)** is read on the merge day before merge, and again at the first login after the rollout. It is never
  inherited.
  - Before merge:
    - `Auth__RegistrationsOpen` and the `Auth__OAuth__LinkedIn__` variables in the running api container;
    - the providers list from inside the web container;
    - the accounts, and whether each is the controller's;
    - `identity."AspNetUserLogins"` by provider, and the accounts in their restore window;
    - `User.*` and `Account.*` audit events since the last reading;
    - EventId 1022 by cause, 1023, and `Method=LinkedIn` logins since the api started;
    - `public.job_seekers` rows on the current privacy version;
    - the running api image, as the `sha-` tag whose digest it equals;
    - the app's registered redirects: the box's callback accepted, a control refused, and whether the localhost
      and apex redirects are still registered.
    - On a merge day after 2026-09-29, also §3d condition 1 (Chapter V).
  - At the first login after the rollout:
    - the running api digest is the merge's `sha-` tag, read before the login;
    - the web start: a 302 with exactly the five keys above, `scope=openid email`, and the flow cookie's attributes;
    - the login's classes: `email_verified`'s form, and whether `sub` and `email` arrive under the scope.

**When it reaches someone other than the controller:** trigger 1 (#734) or trigger 2. At either, `security-auditor`
reads (20) and this amendment again. Major 2 (LinkedIn) and Major 4 are reported as Blockers, and the code-injection
residual is read with them. **Home:** this amendment. **Reader:** Klas Olsson. Nothing detects trigger 2
automatically.

**DoD 8.** No new personal data.
- The id_token and the access token are received and not stored, as in (20). The id_token never carried a `nonce`,
  and none is sent.
- No new endpoint, scope, recipient or source. Chapter V is unchanged, and its lapse conditions (3) and (4) do not
  fire.
- The privacy policy and the cookie policy do not change: neither names the nonce or PKCE.
- The register's LinkedIn entry loses its nonce clause, and its delivered line records the code's binding as not
  delivered.

*(End of `security-auditor`'s text.)*

**(e), read before the panel, 2026-09-29T15:15:41Z**, read-only on the box over `ssh jp-vps` (`docker exec` into the
running containers). Counts only.
- The running api, web and worker are GHCR's `sha-c464667` (their RepoDigests equal the tag's manifest digests,
  `8148576a…`, `472421c0…` and `44a0053e…`), healthy; the box's git is `ffeeec9`.
- `Auth__RegistrationsOpen` `false`; 2 `Auth__OAuth__LinkedIn__` variables; providers `200
  ["google","linkedin","github"]`.
- Since the api's recreate at 05:57:59Z: 3 × EventId 1022, all `NonceAbsent`; 0 × 1023; 0 logins with
  `Method=LinkedIn`.
- 2 accounts, 0 created after the first login's read-back (06:08:56Z); 2 of 2 match the controller hash set, one each
  of its two hashes; no `User.*` or `Account.*` event since 06:08:56Z.
- `AspNetUserLogins` `github:1,google:1`; 0 accounts in their restore window, so 0 links held by one; 0
  `public.job_seekers` rows on privacy version `2026-09-29`, which this PR does not move.
- The app's redirects (15:15:44Z, with the local client the box shares): the box's callback accepted (a 303 to
  LinkedIn's sign-in), an unregistered control refused (LinkedIn's mismatch page), and localhost and the apex still
  registered (a 303 each).
- The reading is taken again on the merge day right before merge, and at the first login after the rollout.

**Lapse triggers, read for this PR.** Trigger 4 fires at this merge, as `security-auditor`'s text above reads it. 1–3
and 5–7 are untouched.

#### Amendment 2026-10-03 (22) (#1926, epic #1732) — Google and GitHub ask for the account and the permission at every login; LinkedIn cannot be asked; GitHub's Cancel goes to its first redirect URI

*#1926, by Klas's directive of 2026-09-29. Decided before code in one form round: `security-auditor` and
`dotnet-architect`, routed by `senior-cto-advisor` (`docs/reviews/2026-10-03-1926-form-{security-auditor,dotnet-architect,cto}.md`).
D8's string-form sentence, Amendment (15)'s m-8, Amendment (16)'s Google-client sentence and Amendment (17)'s "The
box's OAuth App" are marked in place; this block records why. `security-auditor`'s text below joins her form report
and her follow-up batch after Klas's answers (`docs/reviews/2026-10-03-1926-form-security-auditor-batch2.md`, which
supersedes the first hand-back in `…-batch.md`).*

**Klas's words, verbatim.**
- #1926, 2026-09-29, after logging in with Google and GitHub on dev.jobbliggaren.se:
  - *"Google loggar in, utryckligen på ett klick. Med ett klick menar jag såklart inte ett klick, den måste ju fråga
    vilket google konto osv, som vanligt. Så det blir mer 2-3 klick. GitHub frågar..."*
  - *"Dock, om jag trycker på cancel, så kommer jag till en localhost callback. Alla 3 nycklarna har 3 st call back
    känkar, en för localhost, en för dev.jobbliggaren.se och en för jobbliggaren.se"*
  - *"stopp. den skall fråga om tillåtelse, det är google som gör fel"*
  - *"t ex, 2 st använder samma dator, med olika google eposter, då går det inte välja vem som loggar in"*

  So "one click" in Amendments (18) and (20) means no code step, never no questions. Their headings stand.
- 2026-10-03, after he had moved the apex first in the GitHub app: *"jag har lagt jobbliggaren.se överst och hamnade
  här:"* followed by the landing's URL (its keys are in `security-auditor`'s text below; no value of `state` is
  recorded), and then *"avbryt landade på jobbliggaren.se eftersom den är överst, inte dev"*.
- His answers to `security-auditor`'s three questions, each relayed to him verbatim (AskUserQuestion, 2026-10-03), are
  recorded in her text below with the question and the text of the option he chose. He chose those texts; they are
  not words he wrote.

**6c's re-activation reading, transcribed** (#1732 comment 5962295677, 2026-10-02, in substance; Amendment (21)'s "(e)
… at the first login after the rollout"). Counts only.
- PR #1929 merged as `9171326f` at 2026-09-29T17:44:04Z on Klas's GO, after the merge-day (e) reading (PR comment
  5894059638). The keys had stayed on the box by his decision of 2026-09-29, so the merge was the re-activation.
- At 2026-10-02T22:08:12Z the api ran `sha-5307e37` (#1930): its RepoDigest `727a8bc7…` equals that tag's, and the
  reconcile had recreated it at 16:48:29Z. `5307e37` descends from `9171326f`, and the LinkedIn adapter is unchanged
  between them.
- Before the login (22:08:12–22:08:55Z):
  - registration `false`; 2 `Auth__OAuth__LinkedIn__` variables; providers `200 ["google","linkedin","github"]`;
  - 2 accounts, both the controller's by the two hashes of 2026-09-29, none created after 2026-09-29T16:10:11Z;
  - `AspNetUserLogins` `github:1,google:1`, and no `User.*` or `Account.*` event since then;
  - 0 rows on privacy version `2026-09-29`, and 0 accounts in their restore window;
  - the web start: a 302 to LinkedIn's authorization endpoint with exactly `client_id`, `redirect_uri`,
    `response_type`, `scope` and `state`; `scope=openid email`, the box's callback and a 43-character state; no
    `nonce` and no `code_challenge`; the client id equal to the api's configuration (sha256); the flow cookie
    `__Host-jobbliggaren_oauth` with `Path=/; Max-Age=600; Secure; HttpOnly; SameSite=lax`.
- The login: Klas signed in with LinkedIn into his existing account at about 22:09Z, then logged out and in with
  LinkedIn again.
- Read back at 22:11:57Z:
  - `AspNetUserLogins` `github:1,google:1,linkedin:1`; the `linkedin` row's `provider_display_name` NULL and its
    account the controller's;
  - exactly one `User.ExternalLoginLinked`, at 22:09:57Z, with payload `{"provider": "linkedin"}`;
  - since the api's recreate, 4 × `login_succeeded … Method=LinkedIn`, 0 × EventId 1022 and 0 × 1023;
  - 2 accounts, 0 created, both the controller's.
- By the adapter's fixed order, the login measured that LinkedIn's token response carried an id_token for our client
  alone with a usable `sub`, and that userinfo answered for the same `sub` with `email` under `openid email` and
  `email_verified` as the JSON `true`. So the scope needs no `profile`, and `senior-cto-advisor`'s second branch
  (`openid profile email`) does not apply.
- Klas did not state the browser, so Amendment (15)'s Apple-WebKit residual stays open. The repeat login asked for
  neither the account nor permission (#1926, comment 5962296021).

**What else the providers document, read 2026-10-02 and 2026-10-03** (CLAUDE.md §9.5), beyond the quotes in
`security-auditor`'s text below:
- OIDC Core 1.0 §3.1.2.1 defines `prompt` (`none`, `login`, `consent`, `select_account`), and §15.1 lists it among
  the features every OpenID Provider must implement. LinkedIn already fails the same standard's nonce rule (Amendment
  (21)), so §15.1 predicts nothing about LinkedIn.
- LinkedIn's discovery document (www.linkedin.com/oauth/.well-known/openid-configuration) carries no
  `prompt_values_supported` and no key naming `prompt` or `max_age`. "Sign In with LinkedIn using OpenID Connect"
  (updated 2024-08-08) says nothing of a prompt, a permission page or account choice. No app-side revocation endpoint
  is documented on learn.microsoft.com.
- GitHub, "Creating an OAuth app": *"You can enter up to 10 callback URLs."* It says nothing of their order.

**Measured, beyond `security-auditor`'s text below.** Read-only. Client ids and secrets were compared by sha256
prefix and never printed.
- **The box, 2026-10-02T22:54:48Z:**
  - git `ffeeec9`; api, web and worker `sha-aedfb7e`;
  - registration `false`; providers `200 ["google","linkedin","github"]`;
  - 2 accounts, both the controller's; `AspNetUserLogins` `github:1,google:1,linkedin:1`;
  - 0 × EventId 1022, 1023 and 1028 since the api's recreate at 22:48:17Z;
  - the web start's keys: Google's seven and GitHub's six, neither with `prompt`, and LinkedIn's five; each client id
    equal to the api's configuration.
- **GitHub, anonymously:** an authorization request with the shared client answers a 302 to `github.com/login` for
  every redirect tried (the box's callback, a subdirectory of it, localhost, the apex, a foreign host, and none).
  GitHub reads `redirect_uri` only after sign-in, so its registered set and its first URI are read from the app page
  and by a Cancel, never anonymously.
- **LinkedIn's sign-in Cancel**, for an anonymous flow started on the box's callback (2026-10-02T22:58:11Z):
  `/oauth/v2/login-cancel` answers a page that names the box's callback and `user_cancelled`, that is, the request's
  `redirect_uri`.

**The form** (`dotnet-architect`, binding; `docs/reviews/2026-10-03-1926-form-dotnet-architect.md` R1–R4).
- Each adapter carries its own `internal const string Prompt` beside `Scope`, sent directly after `scope`: Google
  `select_account consent`, GitHub `select_account`.
  - Nothing is shared, since each value carries only its own provider's documented meaning.
  - It is neither a port parameter nor an `IOptions` value: like the scope and the endpoints, it is a protocol
    constant. A setting would let one environment stop asking.
  - The space travels as `%20`, as the scope's already does.
- The exact-key pins carry `prompt` and assert its literal value, never the constant; GitHub's pin drops its "no
  prompt" clause. LinkedIn's five-key pins stay as the guard. The web start test's GitHub mirror and one e2e line
  follow.
- Nothing else changes: the port, the handlers, the api, the web start, and the callback, whose `error` branch answers
  every provider's refusal the same way.

**`security-auditor`, 2026-10-03: the account and the permission at the provider, and where a Cancel lands.**
Nothing below re-grades a finding, and none of it is a §9.6 (3) acceptance
(`docs/reviews/2026-10-03-1926-form-security-auditor.md`).

**`prompt` governs our own requests, and only them.**
- Google's authorization request carries `prompt=select_account consent` and GitHub's `prompt=select_account`, each
  a constant in its adapter. Google documents `prompt` as "A space-delimited, case-sensitive list of prompts to
  present the user", of which `none` "Must not be specified with other values", and its absence as prompting "only
  the first time your project requests access" ("Using OAuth 2.0 for Web Server Applications", read 2026-10-03).
  GitHub documents `select_account` as forcing "the account picker to appear" ("Authorizing OAuth apps", read
  2026-10-03; the page carries no date).
- Neither value is personal data. Neither changes the scope, an endpoint or what the callback reads. `access_type`
  stays absent, so Google's documented default, `online`, holds and no refresh token is issued.
- `prompt` is a parameter of a request, not a setting of the client. A request that someone else builds for our
  client carries whatever parameters its builder chose, or none. So `prompt` closes no residual and moves no bound:
  - LinkedIn: (21)'s sentence stands as written. A member who has granted the app before is sent on without a
    consent screen, so a crafted request mints a code for a signed-in member without prompting.
  - Google: the same shape. For a request without `prompt`, an account that has consented to our client is not
    prompted again, as Google documents it. Declared, not measured.
  - GitHub: a crafted request still needs a click on GitHub's authorization page. The revocation gives that, by
    leaving no authorization for GitHub to skip; `prompt` does not. A failed revocation (EventId 1028) leaves one,
    so 1028 stays in every reading.
  - What keeps such a code out of other hands is unchanged: the provider's redirect matching, the callback's
    `no-referrer` and zero subresources, and no log line that carries a code.
- What it buys is for the requests our start builds. At Google and GitHub, a person at a shared computer sees which
  account is about to be used before any session exists, instead of being signed silently into the account whose
  provider session is still open in that browser (Art. 25(1), 32(1)(b)). A measure, not a closed finding.
- A provider's permission page is the provider's authorization of our client, not consent to our processing. The
  login's legal basis stays Art. 6(1)(b), as the privacy policy states it.

**LinkedIn has no documented lever and honoured no undocumented one, so its behaviour is recorded as LinkedIn's
limitation.** *(corrected in Amendment 2026-10-03 (23): the probe tried parameters only. An undocumented host, `api.linkedin.com`, was measured on 2026-10-03 to show LinkedIn's sign-in page to a member signed in at www, and our authorization request goes there since (23))* *(Amendment 2026-10-25 (24): the request is back on the www host)*
- Klas's answer, put through AskUserQuestion on 2026-10-03 ("Hur ska LinkedIn-inloggningen fungera för den som har
  loggat in förut?"): **"(b) Prova först (rekommenderas)"**, whose text was "Du öppnar sessionens fyra länkar, en
  utan inställning och en för varje kandidat. Visar LinkedIn en sida för någon av dem byggs just den, och den tas
  bort igen om LinkedIn senare slutar visa sidan. Visar LinkedIn ingen sida gäller (a), utan att du behöver svara
  igen." Option (a), which therefore applies, was "(a) Som i dag", whose text was "LinkedIn frågar bara första
  gången. Sitter två personer vid samma dator loggas den som klickar på LinkedIn in direkt i kontot för den som
  fortfarande är inloggad på LinkedIn i den webbläsaren, utan någon sida emellan, och ser det kontots cv och
  ansökningar. Den som vill använda ett annat LinkedIn-konto loggar först ut från LinkedIn. Det skrivs in som en
  begränsning hos LinkedIn."
- LinkedIn's authorization request takes five parameters and no `prompt`, and a member with an existing grant is
  sent on without a screen ("3-Legged OAuth Flow", updated 2026-05-15, read 2026-10-03). Measured 2026-10-02: a
  repeat login on the box asked for neither the account nor permission (#1926, comment 5962296021).
- **The probe, 2026-10-03** (#1926, comment 5965185247). Klas, in Brave and signed in to LinkedIn, where the app was
  granted on 2026-10-02, opened four authorization URLs the session built by hand: our client, the box's callback,
  `response_type=code`, `scope=openid email` and a fresh random 43-character state that no flow held. The control,
  without `prompt`, came first, then `prompt=login`, `prompt=consent` and `prompt=select_account`. None of the four
  showed a LinkedIn page, and each landed on dev's `/logga-in` with "Inloggningen med LinkedIn slutfördes inte". So
  the control is valid and no value was honoured. RFC 6749 §3.1 has an unrecognised parameter ignored, so the probe
  could only show a page or not.
- **Read back on the box** at 2026-10-03T03:33:15Z, over the api's log from its recreate at 2026-10-02T23:48:42Z
  (onto `sha-0d1b94a`), which the earlier container's lines do not reach. The sitting followed his renewed request
  for the links at 03:28Z; the web keeps no request log, so its own time is not on the server.
  - 0 × EventId 1021: no probe reached the api, where a state that names no flow can only be answered with 1021.
  - 0 × 1022 and 0 × 1023; no `User.*` or `Account.*` event; `AspNetUserLogins` unchanged at
    `github:1,google:1,linkedin:1`.
  - One `login_succeeded … Method=LinkedIn`, at 03:30:41Z, was Klas's own login with the button (his
    confirmation, 2026-10-03). A probe cannot produce one, since its state names no flow.
- Declared, not measured: at a shared computer, a person who chooses LinkedIn is signed into the account of whoever
  is still signed in to LinkedIn in that browser, with no page in between, and sees that account's CVs and
  applications. Choosing another LinkedIn account means signing out of LinkedIn first. *(corrected in Amendment 2026-10-03 (23): no longer for a login through our button, which shows LinkedIn's sign-in page; still for a request edited back to the www host)* *(restored in Amendment 2026-10-25 (24): it holds again for a login through our button)* It reaches someone other than
  the controller at trigger 1 or 2.
- The question returns if LinkedIn documents a parameter that asks again. *(answered in Amendment 2026-10-03 (23) by an undocumented host; (23)'s lapse set replaces this trigger)* *(live again since Amendment 2026-10-25 (24))* **Home:** this amendment. **Reader:** Klas
  Olsson. Nothing detects it automatically.

**GitHub sends a refusal to its app's first redirect URI by order of entry, not to the request's.**
- GitHub documents a refused authorization as redirecting "to the registered callback URL" with `error`,
  `error_description`, `error_uri` and `state` ("Troubleshooting authorization request errors", read 2026-10-03),
  and a request without `redirect_uri` as going to "the first callback URL configured in the OAuth app settings"
  ("Authorizing OAuth apps"). RFC 6749 §4.1.2.1 and OIDC Core §3.1.2.6 return a refusal to the request's own
  redirect URI, and Google and LinkedIn document that form.
- The app the box shares with localhost (m-4) listed three redirect URIs, each ending in
  `/api/auth/oauth/github/callback`: `http://localhost:3000`, `https://dev.jobbliggaren.se` and
  `https://jobbliggaren.se`, in that order. "Allow wildcard matching" was unchecked on all three, and "Enable Device
  Flow" was unchecked (Klas's screenshot of the app page, 2026-10-03, kept local). #1732 holds no earlier reading of
  the wildcard setting. The one measured Cancel, on dev on 2026-09-29, landed on the first of them. That order was
  also the alphabetical one, so the page could not show whether GitHub's first follows the order of entry; a Cancel
  measures it.
- The first redirect URI is where every refusal lands, from every host, and where GitHub sends a code for a request
  that names no redirect. `security-auditor` asked for a host this box serves.
- Klas's answer, put through AskUserQuestion on 2026-10-03 ("Hur ska GitHub-appen se ut fram till lanseringen?"):
  **"(d) jobbliggaren.se först nu"**, whose text was "Avbryt på dev hamnar på en adress som inte svarar förrän
  jobbliggaren.se pekar på servern, och fram till dess skickar GitHub en kod utan adress till en server vi inte
  kör." He removed the localhost and dev redirect URIs and added them again, so the apex has been on the app
  longest. A Cancel on GitHub's authorization page, in a login started on dev on 2026-10-03, then landed on
  `https://jobbliggaren.se/api/auth/oauth/github/callback` with the query keys `error` (`access_denied`),
  `error_description`, `error_uri`, `iss` and `state`, no other value recorded. GitHub's first is therefore the
  first by order of entry. Read from the app page after the change, 2026-10-03: "Allow wildcard matching" unchecked on
  all three.
- **What (d) leaves until the apex is the box,** declared, not measured. The apex is not the box. It completed no
  TLS handshake over IPv4 on 2026-10-02T23:04:44Z, and none over IPv6 on 2026-10-03.
  - A GitHub Cancel on dev or on localhost lands on a host that does not answer. #1926's Cancel criterion is
    therefore read for GitHub on the production host (#734 row 12), not on dev.
  - Every GitHub refusal carries its flow's `state` to that host, and the flow cookie stays set in that browser for
    up to ten minutes, since our callback never ran. A request that names no redirect sends a code there, after a
    click.
  - Both are inert while no TLS handshake completes there: a browser sends no request line, and so no query, over a
    handshake that fails.
  - **Lapse:** the apex completes a TLS handshake while it is not this box. The apex then stops being the app's
    first redirect URI that day (Klas, in the app's settings), and `security-auditor` reads Minor 1 (2026-09-29,
    extended below) again. **Home:** this amendment. **Reader:** Klas Olsson. Nothing detects it automatically.
- GitHub's page says wildcard matching "allows tokens to be sent to all subdomains and additional paths of the
  redirect URI", and its documentation that "Apps that had a single callback URL enabled prior to August 3, 2026
  have wildcard matching enabled for that callback URL". §3d point 4 keeps it off on every redirect URI, read on
  the day, and reads a redirect URI added again as a new one.
- At the flip: #734 row 12 reads it on the production host.

**The Google client the box uses is the developer machine's: m-8 (2026-09-25, Minor) does not hold.**
- Measured 2026-10-02 by the session, compared by sha256 prefix and never printed: the box's Google client id and
  secret equal those under `Auth:OAuth:Google` in the main copy's `appsettings.Local.json`. Probed from the box, the
  client accepts the localhost and the apex callbacks besides the box's, and refuses an unregistered control.
- Amendment (16)'s "The Google client is a separate one for the box" rested on Klas's answer of 2026-09-26 (#1732,
  comment 5849039714), not on a hash reading. Whether it held that day is not known.
- Klas's answer, put through AskUserQuestion on 2026-10-03 ("Ska servern dela Google-nyckel med din dator?"):
  **"(a) Ja, som GitHub och LinkedIn"**, whose text was "Jag accepterar risken. Kommer någon åt din
  appsettings.Local.json får hen också serverns Google-hemlighet, och byter du den lokala hemligheten byts serverns
  också. Det gäller också riktiga användares inloggningar efter lanseringen, om du inte ändrar det då. Dokumenten
  skrivs om med dina ord." The box shares the Google client with the developer machine, as it shares GitHub's and
  LinkedIn's (m-4); that covers real users' logins after the flip unless it is changed then. If the local secret is
  rotated, the box's secret file is replaced too. m-8 stands as graded, and the decision is Klas's.

**The apex redirect.** All three clients the box uses register the apex's callback (Google and LinkedIn by probe on
2026-10-02, GitHub from the app page on 2026-10-03), and the box does not serve the apex. At Google and LinkedIn a
crafted request can send a code there with no click, at GitHub after one, and under Klas's (d) above every GitHub
refusal goes there too. It is inert while the apex completes no TLS handshake (above). `security-auditor`'s Minor 1
(2026-09-29, LinkedIn) extends by name to Google and GitHub and stands as graded: remove the apex redirect from each
client until the apex is the box. For GitHub, Klas's (d) keeps the apex as the first redirect URI instead. For Google
and LinkedIn the recommendation was put to him on 2026-10-03 as information, with no decision asked. Klas's portal
settings.

**Lapse triggers, read for this PR: none fires.**
- 4: no provider joins or leaves, and neither the `VerifiedEmail` rule, the address invariant nor the outcome table
  changes. `prompt` changes which provider pages a flow passes, not who can obtain a session.
- F10's re-measure triggers: the callback's response form, the three cookies' SameSite and prefixes and the
  continuation hop are unchanged, and no commit has touched the callback route, the continuation document or the
  cookie and flow helpers since PR P (`cb9f00bb`). The Safari reading stays owed; a successful login in Safari after
  this PR deploys takes it.
- 1–3 and 5–7: untouched. Registration is closed and both accounts are the controller's (read
  2026-10-02T22:54–22:58Z).
- Chapter V: no scope, endpoint or stored token changes, so Google's (4), GitHub's (4)–(5) and LinkedIn's (3)–(4)
  do not fire. (21)'s binding trigger has not fired either.

**The findings stand as graded.** M-1 (GitHub), M-1 (LinkedIn), Major 2 (GitHub), Major 2 (LinkedIn) and Major 4
stand unsigned, and no acceptance exists. This PR touches none of them: no line they cite moves, no provider or path
joins, and no outcome changes. It therefore rides `agents-done` on `security-auditor`'s verdict against the final
diff, not #1888's §12 STOPP shape.

**(21)'s reading at the first login after the rollout is discharged** by #1732's comment of 2026-10-02, transcribed
above. The api ran `sha-5307e37`, not the merge's tag, and the reading is still one of the merged code: `git diff
9171326f 5307e37` over the three adapters, the Application port and the web start and callback routes is empty, as
it is from there to `0d1b94ae3` (`security-auditor`, 2026-10-03). The start carried exactly the five keys, and the
login measured `email_verified` as the JSON `true`, and `sub` and `email` under `openid email`. The Apple-WebKit
residual stays open, since no browser was stated.

**DoD 8.** No new personal data. `prompt` carries none, and the scopes, the endpoints, what is received and what is
stored are unchanged. Google may echo `prompt` and `authuser` on the callback; both are judged "kept" in the
edge-log inventory, and the callback reads neither. No new log line, recipient, source or transfer, and Chapter V
is unchanged. The privacy and cookie policies describe no provider page, so neither changes. The register does not
change.

*(End of `security-auditor`'s text.)*

**Lapse triggers, read for this PR.** None fires, as `security-auditor`'s text above reads it.

#### Amendment 2026-10-03 (23) (#1945, follow-up to #1926, epic #1732) — LinkedIn's authorization request goes to its api host, so LinkedIn asks for the account at every login

*#1945, by Klas's word of 2026-10-03 after #1926's PR had merged. Decided before code in one form round:
`security-auditor` and `dotnet-architect`, routed by `senior-cto-advisor`
(`docs/reviews/2026-10-03-1926b-linkedin-api-host-form-{security-auditor,security-auditor-batch,dotnet-architect,cto}.md`).
Amendment (22)'s LinkedIn heading, its shared-computer sentence and its "The question returns" trigger, and Amendment
(21)'s redirect-matching bound, are marked in place; this block records why. `security-auditor`'s text below is her
form report's (i) with its Variant A and Close A in place and her batch's answers applied.*

**Klas's words, verbatim.**
- 2026-10-03, on Yobber's LinkedIn login asking for the password at every login although he was signed in to LinkedIn:
  *"vi kanske ska undersöka detta i ny session, nu när PR är mergad ?"* That behaviour is Supabase issue #50831's: its
  `linkedin_oidc` sends the authorization to `api.linkedin.com`.
- 2026-10-03, in the session that measured it: *"varför testar vi inte live i din browser istället"*. The readings
  below were taken in the session's browser pane where it could reach, and in his own browser where it could not, with
  him signing in himself at every sign-in page; the session entered no credential.
- His answer to `security-auditor`'s question, relayed verbatim (AskUserQuestion, 2026-10-03), is recorded in her text
  below with the question and the text of the option he chose. He chose that text; it is not words he wrote.
  `dotnet-architect`'s third option, deactivating LinkedIn, was not put: he had received and declined it the same day as
  (c) in #1926's form-round question 1 (`senior-cto-advisor`, decision 1).

**What else the providers and Supabase document, read 2026-10-03** (CLAUDE.md §9.5), beyond the quotes in
`security-auditor`'s text below:
- LinkedIn's "3-Legged OAuth Flow" (updated 2026-05-15) documents a query parameter `enable_extended_login=true` for
  social and passkey sign-in on further platforms. It is not a way to ask again, and the request does not carry it.
- `supabase/auth` (master, `internal/api/provider/linkedin_oidc.go`): `defaultLinkedinOIDCAPIBase = "api.linkedin.com"`
  feeds both `AuthURL` and `TokenURL`, with no `prompt`. Supabase issue #50831 (opened 2026-09-24) carries no comment and
  no answer.

**Measured, beyond `security-auditor`'s text below.** Counts, keys and page types only; no value of `state`, `code` or
`error_description` and no address is recorded.
- **The morning's pane probes** (four hand-built requests, signed out and in, www and api, with the box's window clean)
  are #1926's comment 5967746641, which her text cites.
- **The api host's redirect matching** (her Minor 6; anonymous, 2026-10-03T09:44:36Z, controls on dev only): the box's
  callback answered a 303 to LinkedIn's sign-in page; `…/api/auth/oauth/linkedin/callback/x` and `…/callbackx` answered
  LinkedIn's mismatch page (title "Authorize | LinkedIn") with no redirect. The www host answered each arm identically.
- **The local reading before merge, form (a)** (her (i), 2026-10-03, through the button on the stack-owner's stack at
  `bd1bb249c`, Klas's own browser signed in to LinkedIn at www; the local client is the box's, sha256-equal): her sentence
  below carries the counts. Beyond it: the first sign-in page showed the e-mail field prefilled and the second showed it
  empty; each login landed signed in on `/oversikt`; the first login linked LinkedIn to the controller's local account
  (`AspNetUserLogins` `linkedin:1`, one `User.ExternalLoginLinked`) and the second wrote no link; 0 × EventId 1021, 1024
  and 1025; no account was created (139 before and after). A first www control in the session's pane had shown the
  sign-in page because the pane's LinkedIn session had expired, so that sitting was void and the reading was taken again
  in his own browser, as her text requires.
- **The no-grant path** (`dotnet-architect`'s N2, the path a first-time user meets): Klas removed Jobbliggaren under
  LinkedIn's "Godkända tjänster" and logged in once through the button. The api host showed the sign-in page and then
  LinkedIn's permission page for Jobbliggaren (the primary e-mail address; Avbryt / Tillåt), and Tillåt returned a code:
  the third `login_succeeded … Method=LinkedIn`, 0 × EventId 1021, 1022 and 1023, the link unchanged (`linkedin:1`, the
  same pairwise `sub`), no account created.
- **The merge-day reading on the box** is in her Close A below.

**The form** (`dotnet-architect`, binding; `docs/reviews/2026-10-03-1926b-linkedin-api-host-form-dotnet-architect.md`
R1–R4; the pair measured by (i)).
- `LinkedInIdentityProvider.AuthorizationEndpoint` keeps its name and home and moves to
  `https://api.linkedin.com/oauth/v2/authorization` under its own pointer comment; the discovery-document comment now
  covers `TokenEndpoint` and `UserInfoEndpoint`, which stay on their documented hosts. Form (a): the documented token
  endpoint redeemed every code minted on the api host in (i), so Supabase's pair, form (b), was not built.
- The web start's one LinkedIn entry moves with it, and a start answers no other LinkedIn host. Neither side is a setting,
  and neither carries a www fallback.
- The four pins assert the api host by literal: the unit pin, the integration pin, the architecture literal (renamed; the
  mirror theory alone would pass a consistent revert of both sides) and the web start test's fixture, which also gains
  the rollout-skew row: an api image from before this change answering the www endpoint fails closed with LinkedIn's
  notice and no state cookie. The five-key pins stay as #1926's guard.
- Mutations against the committed change: every mutant red (the adapter alone, the web alone,
  both, a path typo on either side, the token endpoint moved to the api host, `prompt` added), with the controls green
  before and after.
- Nothing else changes: the port, the handlers, the exchange, userinfo, the callback and every scope.

**`security-auditor`, 2026-10-03: LinkedIn's api host, the one lever that asks.**
Nothing below re-grades a finding, and none of it is a §9.6 (3) acceptance
(`docs/reviews/2026-10-03-1926b-linkedin-api-host-form-security-auditor.md`).

**Measured, 2026-10-03** (#1926, comment 5967746641). Authorization URLs built by hand: our client, the box's
callback, `response_type=code`, `scope=openid email` and a fresh state that no flow held, opened in the session's
browser pane. Klas signed in himself wherever a sign-in page appeared; the session entered no credential.
- Signed in to LinkedIn, `https://www.linkedin.com/oauth/v2/authorization` showed no LinkedIn page and returned a
  code at once. `https://api.linkedin.com/oauth/v2/authorization`, with the same five parameters, showed LinkedIn's
  sign-in page on `www.linkedin.com/uas/login` with the e-mail field prefilled. After Klas signed in there, the
  callback carried `code` and `state`, and no permission page came between.
- No code was redeemed. Each callback was refused by the box's basic_auth before Next, and from 09:00:59Z to
  09:21:53Z the box logged 0 × EventId 1021, 1022, 1023 and 1028, 0 `login_succeeded` and no `User.*` or
  `Account.*` event, with the links unchanged.
- So the api host does not see the member's www session. It asks for the account's credentials and, for a member
  who has granted the app, not for permission.
- LinkedIn documents only `www.linkedin.com` for authorization ("3-Legged OAuth Flow", updated 2026-05-15). Its
  discovery document, served from both hosts, names `www` for authorization and the token and `api` for userinfo
  (read 2026-10-03). Supabase's `linkedin_oidc` sends both its authorization and its token request to the api host
  (`supabase/auth`, `internal/api/provider/linkedin_oidc.go`, read 2026-10-03), and Supabase issue #50831 (open, no
  answer, read 2026-10-03) reports the sign-in page at every login.
- LinkedIn's API Terms of Use (last revised 2022-12-13, read 2026-10-03) make the Developer Documentation part of
  the Terms (§1.3) and let LinkedIn suspend an app it believes violates them (§11.3). Whether an undocumented
  authorization host conforms is a question of the LinkedIn contract, not a GDPR finding. Login by code is
  unaffected by it.

**LinkedIn's authorization request goes to the api host, which LinkedIn does not document for it.** *(withdrawn, with its lapse set, in Amendment 2026-10-25 (24): the request is back on the www host)*
- Klas's answer, put through AskUserQuestion on 2026-10-03 ("Ska LinkedIn-inloggningen gå via api.linkedin.com, så att LinkedIn frågar efter kontot vid varje inloggning?"): **"(a) Ja, mät lokalt först (rekommenderas)"**, whose text was "Varje inloggning via vår LinkedIn-knapp visar LinkedIns inloggningssida, även för den som redan är inloggad på LinkedIn, och man loggar in på LinkedIn på nytt varje gång. Sidan visar e-postadressen för den som senast var inloggad, men ingen kommer vidare utan lösenordet. Sitter två personer vid samma dator hamnar den andra inte längre av misstag i den förstas konto. Det skyddar mot misstag, inte mot någon som medvetet ändrar adressen i webbläsaren tillbaka till www medan den första fortfarande är inloggad på LinkedIn. Adressen är odokumenterad, så LinkedIn kan när som helst sluta stödja den. Då slutar LinkedIn-inloggningen att fungera eller släpper igenom utan att fråga, och servern märker det inte själv, så det syns först när någon loggar in. LinkedIns API-villkor säger att appen ska följa deras dokumentation, och LinkedIn får stänga av en app som inte gör det. Inloggning med kod till e-posten fungerar som vanligt även då. Innan något mergas loggar du in två gånger i rad lokalt och trycker Avbryt en gång, och samma sak görs på servern efter mergen. Går det inte lokalt provas Supabases sätt, där även appens hemlighet skickas till api-adressen, och går inte heller det blir det som i dag, utan att du behöver svara igen. Slutar LinkedIn senare att fråga, eller slutar inloggningen att fungera, går inloggningen tillbaka till www.".
- Only the authorization host changes, to `https://api.linkedin.com/oauth/v2/authorization`. The request keeps its
  five parameters and their values; the scope and the callback are unchanged. The code is redeemed at the
  documented token endpoint and userinfo is read as before, so the adapter's calls to LinkedIn are unchanged.
- The host is a constant in the adapter and the web start's one LinkedIn entry: never a setting, never fetched, and
  the start answers no other LinkedIn host. The documented host, `https://www.linkedin.com/oauth/v2/authorization`
  (read 2026-10-03), is where a lapse returns it.
- **Read before merge, 2026-10-03,** through the button on the local stack at `bd1bb249c`, with the LinkedIn client
  the box shares (m-4), Klas signed in to LinkedIn at www in Brave (a first sitting in the session's browser pane was
  void: its LinkedIn session had expired, and the control showed the sign-in page): the web start a 302 to
  `https://api.linkedin.com/oauth/v2/authorization` with exactly the five keys and `scope=openid email`; a www
  control showed no page; two logins in a row through the button each showed LinkedIn's sign-in page on
  `www.linkedin.com/uas/login` and then signed him in, with no permission page; a Cancel there landed on
  `http://localhost:3000/logga-in` with "Inloggningen med LinkedIn slutfördes inte", the callback carrying `error`,
  `error_description` and `state`; for the two logins the local api logged 2 × `login_succeeded … Method=LinkedIn`
  and 0 × EventId 1021, 1022 and 1023, so the documented token endpoint redeemed codes minted on the api host.
- **What it buys, for the requests our start builds.** A member signed in to LinkedIn at www is shown LinkedIn's
  sign-in page at every login, on LinkedIn's own www origin, and enters the credentials of the account to be used. At
  a shared computer, the next person who chooses LinkedIn is no longer signed silently into the account whose
  LinkedIn session is still open in that browser (Art. 25(1), 32(1)(b)). For a member who has granted the app it asks for the account, not for permission; a member who has not is shown
LinkedIn's permission page after the sign-in, as at www (measured 2026-10-03, after Klas removed the app's grant).
Either page is LinkedIn's, never consent to our processing; the login's basis stays Art. 6(1)(b). A measure, not a closed finding.
- **What it does not change.** The host is a property of a request, not of the client, and LinkedIn still answers
  the www host for our client. A request someone else builds, or ours edited back to www in the address bar, mints a
  code for a signed-in member without prompting: (21)'s sentence stands as written, and so does (21)'s
  code-injection residual. At a shared computer it guards against a mistake, not against someone who means to use
  another member's LinkedIn session while it is open in that browser. LinkedIn's sign-in page may prefill an address: on 2026-10-03 it showed the signed-in member's own address at the
first of two logins and an empty field at the second. Whether it shows another member's address at a shared
computer is not measured. Whatever it shows is LinkedIn's page and LinkedIn's processing, and nothing of it reaches
us.
- **What a failure looks like.** Each form fails closed or falls back to (22):
  - the api host stops answering the request: the member stays on a LinkedIn page, and nothing reaches the box;
  - it answers our callback with an `error`: `/logga-in` with "Inloggningen med LinkedIn slutfördes inte", and
    nothing is logged;
  - the token endpoint refuses its code: the same notice, and EventId 1022 with a token cause;
  - the web image and the api image name different hosts: every LinkedIn start answers that notice, and nothing is
    logged;
  - the api host starts to see the www session: logins go through with no page, as in (22).
- **Lapse, any of:** (1) a login through the button, by a member signed in at www, shows no LinkedIn page; (2) a
  login through the button fails at LinkedIn or at the exchange: a LinkedIn error page, a callback `error` that is
  not a Cancel, or EventId 1022 with a token cause; (3) LinkedIn documents an authorization host or a parameter that
  asks again; (4) LinkedIn tells the app's holder that the app does not follow its Developer Documentation. At (1) or
  (3) the next PR returns the host to www or to the documented lever (nothing dormant, Amendment (18)). At (2) or (4)
  a PR does so at once, and under (2) §3d's "an active row that never works is not left standing" applies until it
  merges. **Home:** this amendment. **Reader:** Klas Olsson, at every LinkedIn login he takes on the box. Nothing
  detects it automatically: a dead api host writes no line on the box.

**Our client answers at two authorization endpoints.** The api host minted a code for our client on 2026-10-03, so
(21)'s "exact redirect matching at the authorization endpoint" covers it only as measured there: 2026-10-03, the box's
callback accepted and `…/api/auth/oauth/linkedin/callback/x` and `…/api/auth/oauth/linkedin/callbackx` on
dev.jobbliggaren.se, on a host this box serves, refused with LinkedIn's mismatch page. A crafted
request can use either host, whichever ours uses.

**The findings stand as graded.** M-1 (LinkedIn), Major 2 (LinkedIn) and Major 4 stand unsigned, and no
acceptance exists. This PR moves no line they cite: no provider or path joins, and the flag, the address invariant,
the outcome table and every outcome are unchanged. It therefore rides `agents-done` on `security-auditor`'s verdict
against the final diff, not #1888's §12 STOPP shape.

**Lapse triggers, read for this PR: none fires**.
- 4: no provider joins or leaves, and the `VerifiedEmail` rule, the address invariant and the outcome table do not
  change. The host changes which LinkedIn page a flow passes, not who can obtain a session.
- F10: the callback's response form, the three cookies and the continuation hop are unchanged.
- 1–3 and 5–7: untouched. Registration is closed and both accounts are the controller's (read on the box 2026-10-03T10:39:12Z).
- Chapter V: the authorization request is the member's browser's and carries nothing personal, and the
  adapter's calls are unchanged, so none of the register's LinkedIn conditions fires. (21)'s binding trigger has
  not fired.

**DoD 8.** No new personal data. The host carries none, and the five parameters, the scope, the callback's keys, what
is received and what is stored are unchanged. The member's browser sends LinkedIn's own cookies to whichever
LinkedIn host it is sent to; that is LinkedIn's processing, and we set and read none. No new log line, recipient,
source or transfer. The privacy policy says LinkedIn handles the login and names no host, and the cookie policy
names no LinkedIn cookie, so neither changes. The register does not change.

*(End of `security-auditor`'s text.)*

#### Amendment 2026-10-25 (24) (#2229, follow-up to #1945, epic #1732) — LinkedIn's authorization request returns to its documented www host

*#2229, by Klas's decision of 2026-10-25. It withdraws (23)'s host, and (22)'s LinkedIn limitation applies again as
written. (23)'s text above is marked in place; this block records why.*

**What a real user met.** A test user reported to Klas on 2026-10-25 LinkedIn security alerts after a sign-in with
LinkedIn through our button. Through the api host, every login through our button is a fresh LinkedIn sign-in with
the member's credentials, never a reuse of their LinkedIn session, so LinkedIn's own sign-in alerting runs at every
login. Where it raises an alert, our login reads to the member as an intrusion. (23)'s lapse set named no such outcome.

**Not measured, and written so.** Why LinkedIn raised the alerts, and how many attempts the user made.
Klas's logins through the api host on 2026-10-03 left no LinkedIn security e-mail in his inbox (read 2026-10-25),
so the alert is LinkedIn's risk decision and is not raised at every fresh sign-in. A web search on 2026-10-25 found no
LinkedIn documentation of it.

**Measured on the box, 2026-10-25** (CLAUDE.md §9.2 (a), counts only):
- `identity."AspNetUserLogins"` by `login_provider`: `github 4, google 35, linkedin 8`.
- `User.ExternalLoginLinked` with provider `linkedin`, per UTC day: 10-02 1, 10-11 1, 10-12 2, 10-13 3, 10-16 1,
  10-17 1. Logins through the api host completed.
- The api container started at 07:20:50Z; its log since then holds 0 `Method=LinkedIn` and 0 LinkedIn exchange
  failures. Whether the reporting user's attempts failed cannot be read from it, so (23)'s lapse (2) is neither shown
  fired nor shown clear.

**Klas's decision, 2026-10-25.** He approved, in chat, the plan whose recommendation was headed *"Rekommendation: tillbaka
till www, den dokumenterade värden"* and began *"Detta är den återgång som (23) själv namnger. Med riktiga användare
väger en inloggning som ser ut som ett intrång tyngre än risken att någon på en delad dator råkar logga in med fel
konto."*, and then answered *"Fortsätt enligt den godkända planen: mät på lådan först, sedan PR:en som flyttar LinkedIn tillbaka till
www."*

**The form.**
- `LinkedInIdentityProvider.AuthorizationEndpoint` returns to `https://www.linkedin.com/oauth/v2/authorization`
  under the discovery-document comment, as before (23). The web start's one LinkedIn entry moves with it, and a start
  answers no other LinkedIn host.
- The token and userinfo endpoints, the five parameters, the scope and the callback are unchanged.
- The four pins assert the www host by literal. The web start test's rollout-skew row is mirrored: an api image that
  names the api host while the web names www fails closed with LinkedIn's notice and no state cookie.
- `vps-deploy-stack.md` §3d reads the www host again.

**What returns.** (22)'s sentence applies again to a login through our button. A member who is signed in to LinkedIn
in that browser, and who has granted the app, is sent on with no LinkedIn page. Someone at a shared computer who wants
another LinkedIn account signs out of LinkedIn first. With registration open, that reaches members other than the
controller, and it is the price Klas chose. (22)'s trigger, "the question returns if LinkedIn documents a parameter
that asks again", is live again. (23)'s lapse set is retired with its host. (21)'s code-injection residual is
unchanged.

**What does not change.** No endpoint, scope, recipient or source joins. The host carries no personal data, and what
is received and stored is unchanged, so DoD 8 reads as in (23): no new personal data, the privacy and cookie policies
name no host, and the register does not change. M-1 (LinkedIn), Major 2 (LinkedIn) and Major 4 stand as graded. The
host changes which LinkedIn page a flow passes, not who can obtain a session, so lapse trigger 4 does not fire.

**After the rollout.** One login on the box through the button, by a member signed in to LinkedIn at www with a grant,
shows no LinkedIn page and logs one `login_succeeded … Method=LinkedIn`. It is read as counts and posted dated on
#2229.

### D9 — Test harness first (part 0.5)

`RegisterAndGetSessionIdAsync` becomes a service-level bootstrap in the factory (passwordless user +
`JobSeeker.Register` + `ISessionStore.CreateAsync(Persistent)`); the 187 call sites change
mechanically in one PR with zero behaviour change. It can be built today against
`IUserAccountService.CreateUserAsync`, `JobSeeker.Register` and `ISessionStore.CreateAsync`, so it
has no dependency on 1a and lands first (CTO: SRP at PR level — a 187-file refactor must land
against green main with no semantic change in flight). The bootstrap stays in the test assembly and
never becomes an `IDev*` port. 1b touches it once (the new `Register` signature).

#### Amendment 2026-09-17 (#1734, part 0.5) — two bootstraps, routed by subject

*Decided by `senior-cto-advisor` on a measurement: `docs/reviews/2026-09-17-1734-harness-form-cto.md`.*

**Measured 2026-09-17:** with the passwordless shape applied to every call site, the integration suite
went red and further tests passed vacuously, all of them on password, address-confirmation or
`Session`-profile subjects. D9's "zero behaviour change" for every call site and "built against
`IUserAccountService.CreateUserAsync`" cannot both hold with "passwordless user": that port takes a
password, and a test whose subject is a password cannot run on an account without one.

**The form.** Two service-level bootstraps in the test assembly share one core (`JobSeeker.Register`
→ save → `ISessionStore.CreateAsync(userId, lifetime)`), and neither issues an HTTP call:
`RegisterAndGetSessionIdAsync` produces D10's account shape (`UserManager.CreateAsync(user)` with
`EmailConfirmed = true`, no password) with a `SessionLifetime.Persistent` session;
`RegisterWithPasswordAndGetSessionIdAsync` produces the shape of the flag-OFF branch of
`RegisterCommandHandler` (`IUserAccountService.CreateUserAsync(email, password)`, address
unconfirmed, `SessionLifetime.Session`).

**Routing rule.** A test class uses the password bootstrap when its subject is a password surface
this ADR removes (password login, `/auth/verify`, change-password, forgot/reset-password, lockout,
breached password, the password re-auth on `/me/delete` and change-email, confirm-email-change) or
the `Session` profile. Every other class uses the passwordless one. Membership follows the subject,
never whether a class went red: a vacuous pass is green.

**Migration rule.** A class moves to the passwordless bootstrap in the PR that removes its password
or `Session` premise (3a for `/auth/verify` and `/me/delete`, 5a for the rest). In 3a `/auth/verify` is
RETIRED, not moved — the query, its handler, validator and tests are deleted, since the frontend never
called it — and `DeleteMeTests` moves with its lockout oracle rewritten as grant-refusal parity: an
unknown grant, a spent one, another user's and its owner's afterwards answer one byte-identical 401,
every premise produced by production. The password
bootstrap, `DefaultTestPassword` and `LoginAndGetSessionIdAsync` are deleted in the PR that moves the
last class, which ties them to the surfaces rather than to a part number.

**Pin.** `SessionBootstrapTests` runs both bootstraps against the registrations-closed host, whose
`/auth/register` refuses (`RegistrationsClosedTests` is the counterfactual), and asserts that the
session authenticates there and that each account shape holds (password hash, `EmailConfirmed`,
lifetime).

**Later parts.** The PR that introduces D10's `CreatePasswordlessUserAsync` replaces the passwordless
bootstrap's direct `UserManager.CreateAsync(user)` with it; 1b changes the shared core's one `Register` call. The
`.gitleaks.toml` entry matches the password value, which test files outside this part carry; it
goes when the last literal goes, not in 0.5.

### D10 — The dev seam, the mail dependency, and the boot gate

`CreatePasswordlessUserAsync(string email, ct)` → `Result<Guid>` with the same duplicate collapse
as `CreateUserAsync`; `userManager.CreateAsync(user)` (no password overload) with
`EmailConfirmed = true` and `UserName = email` set before the call; no password validators run, so
`PwnedPasswordValidator` is deliberately not engaged. Its home is the narrow port
`IPasswordlessAccountCreator`, with the compensating delete beside it, never `IUserAccountService`: `complete`
is part of the proof chain, which must not reach the password surface (Amendment 2026-09-20).

**The dev seam is `POST /api/v1/dev/login-code {email}`, mapped in `MapDevEnvironmentOnlyEndpoints`
and registered by `AddDevOnlyTestingSupport`** — the `IsDevelopment()`-only pattern, **never**
`MapDevResetMyDataEndpoint`'s configuration-gated one (security Blocker 1: `DevTools:EnableResetMyData`
is on on the box since 2026-08-29; the route hands out a live login credential for an arbitrary
address, unauthenticated, so the wrong gate is a total auth bypass). No flag may widen it.
`ProductionStartupSmokeTests` covers the route in **both** polarities of
`DevTools:EnableResetMyData`: an explicit 404 with the flag absent, and the universally quantified
route-table test with it on. The capturing decorator calls
**`ConsoleEmailSender.IsReservedRecipient`** (the same member, never a copy) and captures nothing
for a non-reserved recipient (404), size- and TTL-bounded, holding the **code**, never the body
(#1208's gate is not reopened one layer up). The code is minted with `RandomNumberGenerator` and
rejection sampling — never `Random`, never `% 1_000_000`.

**Mail is a hard dependency of login.** The delivered boot refusal (outside Development/Test when the
registered sender cannot deliver) **drops both its `RegistrationsOpen` and its
`RequireEmailConfirmation` conjuncts** (security Major 12): after 1a mail is needed for login, not only
registration. The rule keeps asking the sender's **capability** (`CanDeliver`), never the
`Email:Provider` key. The budget parameters are constants in `LoginChallengePolicy`, never
configuration; `Auth:LoginChallengeDispatch:Capacity` and
`Auth:EmailCooldown:LoginChallengeWindowSeconds` are range-validated options with code defaults, so
neither is a key a fresh dev boot needs and CLAUDE.md §11's contract is not triggered. Both existing
accounts have `EmailConfirmed=true` and log in by code with no data change. An account whose address
is unconfirmed is confirmed by its first passwordless proof, and in the same Identity write its
password is removed and its security stamp rotated; its earlier sessions are revoked before the new
one exists, and a `User.InboxProvenByLogin` `audit_log` row is written (security-auditor Q21/Q-S3).

#### Amendment 2026-09-19 (#1735, part 1a) — the form as delivered, and the corrections above

*Decided before code by `dotnet-architect` (`docs/reviews/2026-09-19-1735-form-architect.md`),
`security-auditor` (`…-form-security.md` and the scoped `…-form-security-qs.md`) and
`senior-cto-advisor` (`…-form-cto.md`), and by Klas on security's escalation.* The sentences in D1, D2,
D3, D10, "Attempt budget", "Page form", "Processing register", "Consequences" and "Implementation status"
that the form contradicted were corrected in place today; this block records why.

**Klas's answer on the budget drain, and the reorder it rests on.** `security-auditor` (Q18) found that
D2's budget, in any gate order, lets anyone who knows an address spend its code budget and — with no
break-glass — keep the owner out for most of a day, every day. Klas, 2026-09-19 (#1735, comment
5737130338): **(A), build the protection in 1a.** Past the code budget an existing account's mail
carries a link and no code; a record is written for every admitted request, known or unknown, and a
record with no code answers Wrong, then Burned, exactly as a wrong code does; the gates run cooldown →
mail budget → code budget, each only when the one before admitted; and a budget key never exists without
a TTL. The link is a 128-bit bearer credential with no attempt budget, so the owner always holds a link
under ten minutes old or can request one. security's condition (iii) stays a named Minor: once
registration opens, a new address's registration can still be drained, with no account or data at
stake.

**Lapse trigger 7 fired and was re-run before first use.** The budget branch changed behaviour: over
the code budget is no longer a no-op, and the counter now counts admitted mints only. security's re-run:
still at most 10 code-bearing mints and so 30 guesses per address per 24 h, **0.003 %/day and
1.089 %/year — identical**; trigger 5's three quantities are unchanged. Trigger 7 fired a second time on
PR #1756 (security-auditor Major 2): mails to addresses without an account are capped globally at 20 per
24 h (`LoginChallengePolicy.UnknownAddressMailBudget`, pinned by `LoginChallengePolicyTests` and
`LoginChallengeIssuerTests`), and above the cap such an address gets its record and no mail, so the
resting copy's premise does not hold for it. Part 2 (#1738) re-binds that copy with design-reviewer.

**Outcomes at proof time; the 1a/1c line (CTO Q1).** The mail is chosen at issue time and the outcome at
proof time, by one function the code and the link share, so an account deleted or a kill-switch thrown
inside the 15 minutes is honoured. 1a never mints a code for a subject without an account, whatever
`RegistrationsOpen` says.
1c adds the open-registration arm in one piece.

**"Missing is shown as expired" (CTO Q2(a)).** D3's *"only expiry removes it"* was false and is replaced
by the list of causes. The hint *"Har du redan begärt en kod nyss kan det vara den som gäller"* and
Page-form state iv are deleted: both were false in every case they were written for. Two Minors from
`security-auditor` are accepted as named residuals: an **address-activity signal** (a no-record
"expired" tells a prober the address was submitted within the cooldown or is over budget), and a
**conditional existence signal** (a prober holding a challenge for an existing account sees "expired"
early if the owner clicks the link in the mail — it needs the owner's click, and the mail alerts them).

**Constants and options (CTO Q3).** The budget is policy: `LoginChallengePolicy` holds code length,
attempts, TTL and both windows as constants, pinned to this ADR's literals with trigger 5 in the failure
message, because a value an env var can move would lapse the acceptance with no PR. Capacity and the
cooldown window are `[Range]` options with code defaults; neither is a key a fresh boot needs, so
CLAUDE.md §11 is not triggered, and D10's sentence saying it was is corrected above.

**Faults (CTO Q5, architect R12).** Redis faults become `LoginChallengeStoreUnavailableException` *(superseded by `VolatileRedisUnavailableException`, Amendment 2026-09-19 (2))*, a
`StoreUnavailableException` that carries the inner exception's type name only — never the exception,
whose message can hold a key and so an address fingerprint — and the Api answers one fixed 503 body. The
reach is the three new routes; the cooldown moved onto `IRateBudget` so its faults are translated too. A
payload that cannot be unprotected or read (a lost keyring) is `Missing`, or no proof on the link path,
logged with its exception type.

**The address index (security Q-S1, Q-S2).** The index swap is keyed on the request path's code-budget
decision, never on whether the record carries a code: keyed on the code, whether an earlier challenge was
burned would tell a prober whether the address has an account. Records minted past the code budget are
not indexed, so a link-only record never burns the live code challenge. **Named residual (Minor):** up
to 8 records can be live for one address inside 15 minutes, at most one of them code-bearing — more
single-use links exposed to scanners and forwarding, still under the reset path's rate.

**The first inbox proof (security Q21/Q-S3).** For an account with `EmailConfirmed=false`, the first proof sets the flag and rotates the stamp in one Identity write (until 5b the same write also removed the password); a write that did not persist throws and nothing follows it; earlier sessions are revoked before the new one is created; and a `User.InboxProvenByLogin` `audit_log` row is written. Only `PasswordlessSessionGrant` can reach
that write, and only the two proof handlers can reach the grant — pinned by reflection. **Residual (Minor):** a squatter's password on an account its
owner already confirmed survives a code login until 5b. Nobody can be in that position while
registration stays closed. **If the #734 flip happens before 5b, this becomes a Major at the flip.**

**Majors 11 and 12 under "no break-glass".** Major 12 is delivered here: the boot refusal asks
`CanDeliver` alone outside Development/Test, and the five Production test hosts register a delivering
fake so a developer's `Local.json` can neither refuse their boot nor make them send. Major 11 stays in
1c as D3 binds it. `security-auditor` confirms both dispositions in her review of this PR.

**The dev seam.** Captured by a decorator over the composed sender, for reserved recipients only, the
code only, once, for at most the challenge's lifetime, bounded in size; composed by one internal
extension whose one production caller runs under `IsDevelopment()`. Every integration host replaces the
sender, so the production wiring is pinned on the unswapped composition in both environments. The
dev-seam types are named `Dev*`/`IDev*`, and `release-checklist.md` §2.7's teardown grep finds them by
that name.

#### Amendment 2026-09-19 (2) (#1735, part 1a-store) — the challenge's keys move to a Redis that cannot persist

**What was wrong as 1a delivered it (security-auditor, Major 1 on #1756).** D1 placed the challenge
record, the address index and the budget keys on "Redis", and 1a composed them on the registered
`IConnectionMultiplexer`: the durable instance, which runs an append-only file. There an expired key
stays in the file until the next rewrite, so the TTL was not the key's whole lifetime. The
closed-registration mail tells its recipient how long the address is kept ("Därefter finns den inte kvar
hos oss") and the processing register said the same; both were false against the file. No recipient has
been sent that sentence: the registration gate is closed and the route has no caller before #1738
(security-auditor, 2026-09-19).

**Decision.** The keys move; the sentence is not rewritten. A second Redis instance, `redis-volatile`
(`redis-volatile-dev` in the root compose), holds them, and nothing it holds can reach a disk:

- `--save ""` and `--appendonly no` write nothing by themselves, but both are runtime-mutable. Measured
  on 8.6.5 and 8.10.1, 2026-09-19: any client on the network can `CONFIG SET appendonly yes`. So the
  MOUNT carries the guarantee: `CONFIG SET dir` is a protected config, `/data` is therefore Redis's only
  write path, and it is a sized tmpfs under a read-only root. There is no `volumes:` key, and the image
  declares no volume.
- In the deploy stack `mem_limit >= 2 x maxmemory + the tmpfs size`, with `memswap_limit = mem_limit`.
  The dataset cannot reach a disk through swap, and a flood meets Redis's own `noeviction` refusal before
  the cgroup's SIGKILL.

The form is pinned by `DeployComposeVolatileRedisTests`. What the form DOES is measured by
`VolatileRedisPersistenceProbeTests` and `VolatileRedisOutOfMemoryTests`, on a container built from the
compose file's own fields.

**The class on the volatile instance: auth keys whose whole lifetime is their TTL.** Today that is the
challenge record and the address index (15 minutes) and the rate budgets (their windows, at most
24 hours). D1's `TryClaimAsync` (1c) and the OAuth state (6a) join them when they land: where D1 says "the
registered `IConnectionMultiplexer`", it means `VolatileRedisConnection` from this amendment on. Sessions
and `RedisCooldownGate`'s remaining surfaces stay on the durable instance and are not changed here
(#1757).

*(Pointer, 2026-10-05, #1975: the longest-lived key on the volatile instance is now an administrator-minted one, the
pending address change's record and index at 96 hours (ADR 0153 D2, D3), where this paragraph names 24 hours at most. The
anonymous-flood bound in the trigger-5 quotation below is untouched, because only an administrator can mint it: the Admin
policy, a re-authentication grant of their own under `reauth-codes` (10 per 24 h), `AdminWrite`, and at most one live
record per account and per new address. The paragraph above is not edited.)*

**How code reaches it (dotnet-architect F1–F6).** `VolatileRedisConnection` is internal and owns a
PRIVATE multiplexer that is never registered as `IConnectionMultiplexer`: an unkeyed second registration
is last-wins and would move every session onto an instance that forgets them at a restart.
`ExecuteAsync` is the only route to the database.
`AbortOnConnectFail = false` with an eager connect; a `Lazy<T>` would cache a first failed attempt for
the life of the process. Its consumers are exactly the two stores and the readiness check *(from Amendment
2026-09-20 on: those two, the grant store and the registration claim)* (`VolatileRedisIsolationTests`), and which instance each key class lands on is pinned through the
production entry point (`VolatileRedisPlacementTests`). The connection string is
`ConnectionStrings:VolatileRedis`, not `RedisVolatile`: `ConnectionStrings__Redis` would be a strict
prefix of that, and the compose pins scan lines. The Api refuses to boot without the key in every
environment. The refusal enforces where the keys live, not rollout discipline, and an exemption for an
environment no host runs would be a way round it. The Worker composes neither store and needs no key.
`/api/ready` gains the check `redis-volatile`.

**Faults.** The first 2026-09-19 amendment's "Redis faults become
`LoginChallengeStoreUnavailableException`" is superseded. The type is
`VolatileRedisUnavailableException`, named for the instance: a rate budget is not a challenge store, and
the instance is what an operator looks at. `StoreUnavailableException` carries `Store`, and the 503 log is
`StoreUnavailableLog`, `event_name=store_unavailable store=… inner_type=…`, throttled per store. Two
instances are two failure domains, and one shared window would let either outage hide the other's first
entry. The old event name had no consumer outside the log class and its tests.

**Measured, R6 (2026-09-19).** At `noeviction` OOM
`transaction.ExecuteAsync()` THROWS `EXECABORT` rather than returning `false`, both stores
answer the translated fault, and no key is left without a TTL. The branch dotnet-architect bound for the
other outcome (assert the bool) does not apply.

**Two corrections above.** D1's ground "under Art. 5(1)(e) a self-expiring encrypted address is the
data-minimising choice" and the rejected-Postgres ground "PII moved from volatile to durable" were both
false as 1a delivered them, for the reason in the first paragraph. They hold from this PR on, for the
class named above and for no other key.

**Security-auditor's position on lapse trigger 5, VERBATIM from her pre-code form round (F9, 2026-09-19):**

> **Lapse trigger 5 and the volatile store (security-auditor, pre-code form round, 2026-09-19).**
> Moving the challenge, index and budget keys to a non-persisted Redis instance does **not** fire trigger 5: code length, attempt count and the mint budgets are unchanged as parameters, so the arithmetic above — 30 guesses per address per 24 h, 0.003 %/day, 1.089 %/year — is re-affirmed unchanged. What changes is the **premise under the 24-hour window**, and it is written here rather than left to be rediscovered.
> A restart of `redis-volatile` resets every budget counter — cooldown, mail budget, code budget and the global unknown-address cap — because the instance holds no AOF and no RDB. The 24-hour window is therefore an **uptime window**, and the arithmetic reads "per uptime window", not "per day", for as long as a restart can be caused by anyone but the operator. Three causes, measured on `redis:8.6-alpine` = 8.6.5 on 2026-09-19:
> 1. **Operator-caused** — a deploy, an image-pin move, a host reboot. Not attacker-timed, infrequent, and accepted: the reset returns budget the operator did not spend.
> 2. **cgroup OOM-kill, attacker-caused through the API** — a flood that pushes the container past `mem_limit` is SIGKILL plus `restart: unless-stopped` plus a fresh counter set: the attacker-chosen budget reset that `noeviction` exists to exclude. **This cause is removed by sizing, and the sizing is a condition of the acceptance, not a tuning choice:** `mem_limit ≥ 2 × maxmemory` with the tmpfs size counted inside it, and `memswap_limit = mem_limit`. Delivered as `maxmemory 64mb` · `tmpfs /data:size=16m` · `mem_limit 160m` · `memswap_limit 160m`. Sized this way the instance meets the flood at the Redis level — measured: `INCR` is refused at queue time with `OOM command not allowed`, `EXEC` answers `EXECABORT`, the transaction is discarded whole, no key is created, and a pre-existing budget key keeps its value and its TTL — so the counters survive the flood that was meant to clear them.
> 3. **A client on the internal bridge** — measured: an unauthenticated peer on the same Docker network answers `ACL WHOAMI` = `default`, lists `budget/*`, and `SHUTDOWN NOSAVE` restarts the container with no memory pressure at all, after which `DBSIZE` = 0. **Sizing does not close this cause and nothing in this PR does.** It is parity with the durable `redis`, which has held every session on the same terms since ADR 0122, and it belongs to #1759 (Redis identities, ACLs, command allowlists), which waits for this PR. Until #1759 lands, the budget guarantee — and the retention guarantee this store exists to make true — hold **against the internet, not against a compromised container on the stack network**. Recorded here because "the TTL is the whole lifetime" is otherwise read as unconditional.
>
> **Trigger 5 gains one operative clause:** it fires if a restart of `redis-volatile` becomes reachable by anything other than the operator — a `mem_limit` that no longer satisfies the relation above, or a bridge that gains a member outside the stack's own services. Both are measurable at the compose file; neither is a judgement call.
> **Not a new trigger, and deliberately not grafted onto trigger 5:** a flood that fills the instance to `maxmemory` refuses login writes (503) until the keys expire, at most 24 h, with sessions untouched. That is an availability loss under Art. 32(1)(b), not a change to the guess arithmetic. It is re-measured when `POST /auth/challenge` becomes reachable without basic_auth, together with the Scaleway bounce reading.

**A third residual the text above does not carry (security-auditor, review of #1773).** A client on the
bridge can `CONFIG SET appendonly yes` against the tmpfs. The file then lands in the RAM-backed `/data`,
and an expired key's payload stays there for the container's lifetime: never on a disk, and gone at a
restart. `VolatileRedisPersistenceProbeTests` measures exactly this. It is an incident surface against a
compromised container (Art. 33), not a false transparency statement, and like cause 3 it belongs to
#1759.

**Bound on #1759 (security-auditor F15, condition 2).** `redis-volatile` is to require AUTH and deny the
`api` identity the command classes that reset or persist its state — at least `CONFIG`,
`BGSAVE`/`SAVE`/`BGREWRITEAOF`, `SHUTDOWN`, `DEBUG`, `FLUSHALL`/`FLUSHDB`, `KEYS` — and #1759 says how
`aof_enabled:0` stays verifiable once those ACLs land. Once the connection string carries a credential,
the compose pin asserts its host:port part, never the whole string.

**Rollout (senior-cto-advisor, option (b)).** `release-images.yml` builds hourly on a schedule and the
box applies hourly, so a merged PR reaches the box with no dispatch, and `web` waits on a healthy api: an
api that refuses boot is the whole site down. The session can order what reaches the box, not time it.
The compose ships first (#1773). The PR that makes the key required is not armed until
`jobbliggaren-redis-volatile` is measured healthy on the box, after Klas's GO for the `git pull` there.

#### Amendment 2026-09-20 (#1737, part 1c) — the open-registration arm as delivered, and the corrections above

*Decided before code by `dotnet-architect` (`docs/reviews/2026-09-20-1737-form-architect.md`), `security-auditor`
(`…-form-security.md`) and `senior-cto-advisor` (`…-form-cto.md`, with one scoped ruling `…-cto-username.md`).* The
sentences in D1, D2, D3, D10, Amendment 2026-09-19, Amendment 2026-09-19 (2), "Attempt budget" and
"Implementation status" that the form or its review contradicted were corrected in place; this block records why.

**Three PRs (CTO), and two more the work found.** The password-surface gates (#1777) repair a surface 1a delivered
and share no type with the arm. The display name becoming optional (#1782) is a schema relaxation on a shipped
invariant and is reviewed alone. The arm is the third. Between them came two repairs to delivered code, each in its
own PR and each with its own amendment below: the challenge follows the account's own address (#1779), and what may
be stored as an address (#1781). A no-caller prep PR for the grant store and the claim was rejected for the third
time in this epic: a primitive with no caller ships its semantics untested.

**What D3 could not be built as.** `IssueAsync(purpose, subjectKey, payloadProtected, ttl)` asked the caller to
protect the payload, and Application has no DataProtection package; it asked the caller to type the lifetime a
second time; and `RedeemAsync(…, expectedSubjectKey)` asked `complete` for an address it must not supply, since D1
binds that the record's address wins over the cookie's. The port is `IGrantStore` with a closed `GrantSubject` and
a `GrantAssertion` whose `Bearer(purpose)` factory refuses every purpose not declared bearer-bound, so 3a's two
purposes stay caller-asserted by record equality. Each purpose protects under its own sub-purpose of
`Jobbliggaren.Auth.Grant.v1`, so a payload issued for one cannot be opened as another's. `security-auditor`'s
condition that no handler compares is met by `RedeemAsync` answering `null` for every refusal.

**The grant key is a hash of the token (security-auditor, Major against D1's literal `{id}`).** The token is the
whole bearer: `complete` takes nothing else. With the literal form, whoever can list the keyspace reads live tokens
out of the key names, past every DataProtector. Measured on the box 2026-09-20: `redis-volatile` runs
`user default on nopass ~* &* +@all` with no `aclfile`; the ACL template is test-only until #1759's second PR. For
the challenge record the hashed key is defence in depth; for the grant it is the only thing between a key listing
and a session.

**The claim** is its own port, `IRegistrationClaim`: on `ILoginChallengeStore` the proof-chain walk would hand it to
the verify and link handlers. Key `auth/registration-claim/v1/{hex}`, the constant value `1`, 60 seconds, never
released, and taken AFTER the grant is redeemed. The loser answers exactly like a replayed grant, so nothing says an
address is being registered. A restart of `redis-volatile` drops live claims with everything else; two completions
straddling one can both win, and Identity's unique user name is what then refuses the second.

**Outcomes, total and explicit (CTO).** `LoginProofOutcome` takes the method and the kill-switch:

| Subject | Method | Registration | Outcome |
|---|---|---|---|
| `Active` | any | any | `signedIn` |
| `PendingDeletion` | any | any | `pendingDeletion` |
| `NoAccount` / `ProfileMissing` | any | closed | `registrationClosed`, as 1a |
| `NoAccount` | `Code` | open | `consentRequired` + grant |
| `NoAccount` | `Link` | open | `accountUnavailable` |
| `ProfileMissing` | any | open | `accountUnavailable` |

A proof whose address is another spelling than the account it resolves to (Amendment 2026-09-21) is answered before
this table, by the same switch: `registrationClosed` while registration is closed, `accountUnavailable` while it is
open. Open, that tells whoever holds the colliding inbox that the address folds onto an account
(`security-auditor`, Minor, accepted: `consentRequired` there would be the squat of #1780).

A link proves an address without an account only when the account went away inside the challenge's lifetime, and no
new account rises from a bearer that has sat in a browser's history. `ProfileMissing` is never adopted and never
replaced: the row is an in-flight sibling registration or the residue of a failed hard delete, and the two cannot be
told apart at the proof. `registrationClosed` would have been the smaller diff and a false statement while
registration is open. An Identity row without a profile is written its record and mailed nothing, in either
registration state (`security-auditor`, PR #1783, M-2), for as long as the orphan sweep leaves the row — between
1 h (`AccountHardDeleter.OrphanGraceWindow`) and about 25 h (the job runs daily at 04:00 UTC), measured 2026-09-20.

**The cap is consulted before the record is written (security-auditor, Major).** In 1a the order was harmless,
because a record for an address without an account never carried a credential. In 1c it would mint a live,
account-creating code above the global cap: no mail, no signal to anyone, three guesses per record, for every
address anyone names. For `NoAccount` the issuer now asks `UnknownAddressMailBudget` first, and
a refused record carries `ChallengeCredentials.None`. `ReplacesLiveChallenge` still follows the request path's
code-budget decision alone, so a capped record displaces the address's live challenge exactly as a
closed-registration record did in 1a: the index decision must not read the account.

**Lapse trigger 7 fired and was re-run before first use (security-auditor).** Per new address: at most 10
code-bearing mints and so 30 guesses per 24 h, **0.003 %/day and 1.089 %/year — identical to 1a's.** What is not
identical is the stake. A guessed code on a new address now yields a grant, an account and a `Persistent` session
that no first-proof revocation removes, because an account created here is born confirmed; and the attacker
chooses the denominator, since any address will do. The cap-before-record order is what bounds it again: at most
20 code-bearing records per 24 h for all new addresses together, so 60 guesses per day against the whole surface,
and an attack that spends the cap stops every registration, which is visible. **`UnknownAddressMailBudget` is
therefore one of trigger 5's quantities from this amendment on.** `RegistrationClaimTtl` and `GrantTtl` are not.
Trigger 7 fires once more with the record-only arm above: for an Identity row without a profile the consumer sends
no mail. That record carries no credential, so the arithmetic does not move, and the resting copy #1738 re-binds
has to hold for it as for a capped record.

**The two mails reach recipient class (3) whenever the resolver found no account.** Both carry the whole Art. 14
notice in every send, shared with the closed-registration mail through one block each. The
retention paragraph of `NewAccountCode` is conditional, in `security-auditor`'s wording: the address is kept
protected for the challenge's lifetime, for the grant's lifetime more if the code is used, a fingerprint for the
code budget's window, and as the account's address if the account is created. The closed mail's "Därefter finns
den inte kvar hos oss" is false there and true in `NewAccountCodeLimitReached`, which carries no code and so leads
to no grant, no claim and no account. Every duration in the copy is derived from the constant that enforces it.

**`complete`.** The kill-switch is the first statement and precedes every Redis call, so a closed host reaches
neither new key family; that is what makes 1c deployable before #1759's ACL is live on the box. One `audit_log`
row, `User.AccountCreated`, written on the create arm only and committed with the profile in one explicit save: the
outcome function reads the profile back from the database, and the unit-of-work behavior saves after the handler.
No terms row: the three `job_seekers` columns are the Art. 5(2) record (D6), and the creation row already
timestamps the acceptance. The acceptance is refused in the validation behavior, so a request without it leaves
the grant usable.

**The address the account is created under is the PROVEN one**, out of the grant, and it passes
`StorableAddress.IsStorable` in `CreatePasswordlessUserAsync` like every other writer of a stored address
(Amendment 2026-09-21 (2)); `StoredAddressWriterGuardTests` fails without it.

**What 1c hands to the `RegistrationsOpen` flip (#734), after Klas's answers of 2026-09-20.** Conditions, all in
#734's table: 3a (#1739) first, since a passwordless account can neither delete itself nor change its address until
re-authentication stops asking for a password ("(a) 3a före #734"); 4a (#1741) first (D7); the accepted residual of
#1780 is read first. One more follows from this block: the cap on mails to addresses without an account is
registration's ceiling, 20 new addresses per 24 h for the whole service, and twenty made-up addresses stop every
registration for a day. **Not conditions, by his word:** a session list or an "account created" mail against a guessed
code on a new address ("för hårt säkerhetstänk"), and Redis AUTH with the ACL live on the box ("Nej inga onödiga
blockers.").

**Accepted risk (CLAUDE.md §9.6 (3)): an account created on a guessed code.** Granted by Klas Olsson 2026-09-21
("Ja, skriv in acceptansen"); signed by `security-auditor` 2026-09-21, in her scoped re-check of PR #1783 against
this text. The finding stands as she graded it, a Major (form round, M-C): a guessed code on an address without an
account yields an account and a `Persistent` session that no first-proof revocation removes, since an account
created here is born confirmed, and whoever later registers on that address logs in to the same account and is
told nothing. The acceptance withdraws the remedy only: neither discharge she named is built. It does not make the
risk measured. The 1.089 %/year above is arithmetic for an address under sustained attack, not an observation, and
whether anyone would attempt it is not known.

The bound: the only data subject whose position is affected is the controller himself, or none at all. Measured:
`Auth__RegistrationsOpen=false` on the box, and `complete`'s first statement is that switch
(`LoginChallengeCompleteTests.With_registration_closed_even_a_live_grant_creates_nothing`), so no account can be
created by this arm; `AspNetUsers` / `job_seekers` = 2 / 2, both the controller's own (`security-auditor`,
read-only, 2026-09-20 11:30Z; the driving session, read-only, 2026-09-21 06:52–06:55Z — her own reading that day
was refused by the tool, so the later figure is the session's).

**It lapses the day `Auth__RegistrationsOpen` is set to `true`, or the first account that is not Klas Olsson's is
created.** Home: #734's condition table. Reader: Klas Olsson. Nothing detects the lapse automatically.


#### Amendment 2026-09-21 (#1737) — the challenge follows the account's own address

**What was wrong as 1a delivered it (security-auditor, Blocker BA-1, 2026-09-20).** D2 said the consumer
classifies the address and sends at most one mail. It never said to which address, and 1a mailed the
submitted spelling. `LoginSubjectResolver` finds the account through Identity's lookup normaliser, which
applies NFC and upper-cases, and that lands four non-ASCII BMP code points on printable ASCII — U+017F on
`S`, U+212A on `K`, U+037E on `;`, U+1FEF on a backtick (a sweep of
`UpperInvariantLookupNormalizer.NormalizeEmail` in the shipping runtime, 2026-09-21). A challenge requested as
`ſam@…` therefore resolved `sam@…`'s account and carried its code and link to the other inbox, and the proof
resolved the record's typed spelling to the same account: a `Persistent` session for whoever receives mail
for the colliding spelling on the account's own mail domain. It did not depend on `RegistrationsOpen`.

**R1.** The consumer addresses the challenge, the record and the mail both, to the account's own stored
spelling when a row holds the submitted address, and to the submitted spelling otherwise: the rule
`TryPreparePasswordResetAsync` already applies. `ILoginAccountLookup.FindAccountAsync` returns the stored
address with the id, the three account-bearing `LoginSubject` variants carry it under `KnownAccount`, and
`NewLoginChallenge.Email` is `Recipient`. A login typed in another letter case so proves the stored spelling
and signs in as before.

**R2.** `LoginProofOutcome` refuses, before its table and on all three account-bearing arms, a proof whose
address is not ordinally the resolved account's own: no session, no
deletion date, and a Warning (event 1016) carrying the user id and the method, never an address. It is the
one place in the chain that applies no normalisation.

**Unchanged:** the by-address index and every budget key (both spellings share one `SubjectFingerprint`),
the audit line and the two issuer log lines (none carries an address), and the dev capture.

**Lapse triggers, read for this change and confirmed by security-auditor 2026-09-21: none fires.**
1: `RegistrationsOpen` is untouched. 2, 3: no account is added. 4: no IdP. 5: code length, attempts and
mint budget are unchanged, and the guard runs after the consume. 6: not 5b. 7: only the mail's recipient
changes, and the budget branch is untouched. The processing register
needs no edit: its sentence that an address with an Identity row belongs to recipient class (1), the
address on the account, was false for a folded spelling and is true after R1.

**What this change does not close (security-auditor MA-1, Major; its ground corrected 2026-09-21).**
`AllowedUserNameCharacters` validates the user name, never the address. She measured that Identity's
`SetEmailAsync` admits an address with leading whitespace, and `ConfirmChangeEmailAsync` is the delivered
writer that reaches it; Identity keeps such a row apart from the unpadded one, while
`SubjectFingerprint.Hex`, which trims, gives both one key. The storable-address predicate closes it (R3: no
control character, no `Cf` format character, no surrogate, no whitespace) at every writer of a stored
address: `CreateUserAsync`, `ConfirmChangeEmailAsync`, and 1c's `CreatePasswordlessUserAsync`. It ships with
the user-name charset change in the PR after this one. Klas, 2026-09-20: this repair in its own PR first
("(b) Egen PR först"), and `björn@…` and `o'brien@…` shall be registrable ("Ja").

#### Amendment 2026-09-21 (2) (#1737) — what may be stored as an address

**The user-name charset is empty.** The user name here IS the address (`UserName = email`), and Identity's
default `AllowedUserNameCharacters` is ASCII, so `CreateUserAsync` refused addresses both email validators
admit (`o'brien@…`, `björn@…`) with Identity's English `InvalidUserName` text, and `ConfirmChangeEmailAsync`'s
user-name sync failed for them and was swallowed, leaving the old address in `UserName`. Klas, 2026-09-20:
such addresses shall be registrable. `senior-cto-advisor` ruled the charset off in its own PR rather than a
second list of letters that drifts from the validators.

**R3, and it closes MA-1.** That charset never validated the address, only the user name. What may be stored
is one predicate, `StorableAddress.IsStorable`, beside `SubjectFingerprint`: no control character, no `Cf`
format character, no surrogate, no whitespace. A predicate over character classes, not a charset, so it bans
every astral character (deliberate). It is asked at every writer of a stored address (`CreateUserAsync`,
`ConfirmChangeEmailAsync`; 1c's `CreatePasswordlessUserAsync` joins them) and, to refuse before a dead token
is minted, at `GenerateChangeEmailTokenAsync`. Never on the request path of the login challenge, which stores
nothing, and never in the two validators. The refusal is `Auth.EmailNotStorable`, in Swedish. In the writer
behind the public confirm endpoint it is judged before the account is read: it is a property of the
submitted spelling alone, so unlike that endpoint's uniform rejections it cannot vary with the user id.
`StoredAddressWriterGuardTests` sweeps the source: no address reaches Identity outside `UserAccountService`,
and every write there follows the check in its own method.

**Accepted residual (security-auditor, Minor; #1780).** Identity's normaliser lands more than one spelling on
one account key, and the spellings are made of visible characters, so they are storable: the four folding
code points, and a decomposed (NFD) spelling of an accented address (test-writer, 2026-09-21). Whoever
registers `ſam@…` first holds `sam@…` out: Identity's unique normalised user name refuses the other
spelling, whose holder can then neither register nor log in. No session and no data cross (R1, R2). The
squat must precede the victim's account and needs mail delivery on the victim's own domain.
`StorableAddressPortTests` measures both mechanisms through real Identity. **It is inert while registration
is closed and becomes reachable at lapse trigger 1:** the `RegistrationsOpen` flip reads this paragraph and
#1780, which is public, before it is made.

**Lapse triggers, read for this change by security-auditor 2026-09-21: none fires.** 1: `RegistrationsOpen`
is untouched. 2, 3: no account is added. 4: no IdP. 5: code length, attempts and mint budget are unchanged.
6: not 5b. 7: the login challenge's request path and its budget branch are untouched.

**Identity's English description pass-through** (`CreateUserAsync`'s non-duplicate arm): its two measured
triggers, an address with an embedded CR LF (`a\r\nb@…`) and one with a trailing LF, are refused earlier by
the predicate. No reachable trigger measured after R3; not verified unreachable.

#### Amendment 2026-09-25 (10) (#1743, part 5a) — the teardown as delivered, and the corrections above

*Decided in 5a's form round: `security-auditor`, `dotnet-architect` and `test-writer`, then `senior-cto-advisor`
(`docs/reviews/2026-09-25-1743-form-{security-auditor,dotnet-architect,test-writer,cto}.md`).*

**5a is two PRs, web first.** W (#1844) took every caller off the password routes; B deletes the routes and
what stood behind them. The image cells have no fan-in (#1238), so an old web beside a new api is reachable,
and web first makes that state a web with no caller. Either order fails closed.

**Derived scope.** `POST /auth/register` is a password route too, so B deletes it with the other six (login,
change-password, verify-email, resend-confirmation, forgot-password, reset-password) and with
`/dev/confirm-email`. "No password symbol reachable" could not hold while `RegisterCommand.Password` existed;
`NoPasswordSymbolTests` now scans Domain, Application, Api and Worker for one, with no exception list.

**The seed seam.** `POST /api/v1/dev/accounts {email}` replaces `/auth/register` and `/dev/confirm-email` as
the E2E suite's seeding path: a run seeds more accounts than the code flow sends to addresses without an
account. It opens the account through `AccountRegistrar`, the writer `complete` uses, only for a reserved
address. Its second gate is `IDevSeedableAddressPolicy`, registered in `AddDevOnlyTestingSupport`. It answers
204 only when the login resolves the address to `Active`, and hands out no credential and sends no mail.

**The boot gate.** `Auth:RequireEmailConfirmation` goes with its rule. `AuthOptionsValidator` keeps one rule:
outside Development and Test, a sender that cannot deliver refuses the boot, whatever `RegistrationsOpen`
says. `RegistrationGateLog` keeps EventIds 4300 and 4301 and drops the confirmation half of its line.

**Retired EventIds, never reused:** 1002 `login_failed`, 1004 `account_locked_out`, 1005
`email_confirmation_resent`, 1006 `password_reset_requested`, 4004 (the reset's failed session invalidation),
4006 (the reset's failed `EmailConfirmed` write).

**The re-auth 401 keeps its byte-identical form** and loses its "lösenord":
`AuthErrorCodes.InvalidCredentialsMessage` is "Det gick inte att bekräfta att det är du."
(`security-auditor`'s string).

**Legal copy.** W moved the terms (:253) and `TermsAcceptance.CurrentTermsVersion` to 2026-09-25: D6's first
terms bump. Only `AcceptCurrent` reads the constant, so nothing asks for re-acceptance, and both accounts are
the controller's. The privacy line "lösenord (hash)" is struck in 5b: Klas chose "5b (Rekommenderat)" from an
AskUserQuestion on 2026-09-25.

**Corrections above.**
- D9's *"it goes when the last literal goes"* is false. The pre-push scan (`gitleaks detect --source .`) reads
  the history, where the literal stays: gitleaks 8.30.1 without the entry reports 53 `generic-api-key`
  findings, measured 2026-09-25. The entry stays, and its description now says why.
- Amendment 2026-09-17 (#1734)'s migration rule ran in B: the password bootstrap, `DefaultTestPassword` and
  `LoginAndGetSessionIdAsync` are deleted, and `SessionBootstrapTests` pins the passwordless bootstrap only.
  The box's two accounts still carry a hash until 5b, so the two proof tests about a legacy password account
  keep running on a private seed in `LoginChallengeProofTests`. The seed writes the hash at runtime, names the
  retired routes as its actors (AGENTS.md §5), and goes in 5b with `RemovePasswordAsync`.

**The Identity `bootstrap` procedure** is `vps-deploy-stack.md` §3c (Klas, 2026-09-18). Running it on the box,
which applies 6d, is a separate Klas GO.

**DoD 8.** No new personal data. Four mails end, and their purposes with them: `EmailConfirmation`,
`AccountExistsNotice`, `PasswordReset` and `PasswordChangedNotice`. The HIBP range lookup ends. The three
`cd/*` cooldown keys end, and the persistent Redis ACL template drops their patterns. The emitters of
`User.PasswordChanged`, `User.PasswordReset` and `User.EmailConfirmed` go with their operations; no reader
switches on those event types, and existing rows keep their 90-day retention and their `user_id` anonymisation.
`password_hash` is kept unchanged until 5b. No DPIA.

**Lapse triggers, read for this change by security-auditor 2026-09-25: none fires.** 1: the compose default
`${AUTH_REGISTRATIONS_OPEN:-false}` is unchanged. 2, 3: no account is added; the seed
seam exists only in Development. 4: no IdP. 5: code length, attempts and the mint budget are unchanged. 6: written
as "5b lands"; 5a removes the fallback reversibly, the hashes stay, and 5b's PR re-measures. 7: the request path
and its budget branch are untouched.

#### Amendment 2026-09-25 (13) (#1857, part 5b) — the hashes nulled in one statement, and the corrections above

*Decided in 5b's form round: `db-migration-writer`, `security-auditor`, `dotnet-architect` and `test-writer`, then
`senior-cto-advisor` (`docs/reviews/2026-09-25-1857-form-{db-migration-writer,security-auditor,dotnet-architect,test-writer,cto}.md`;
`security-auditor`'s report carries her signature on the backup decision and is promoted with this amendment).*

**The migration.** `20260925172152_NullPasswordHashes`, in the Identity context, runs one statement inside EF's
migration transaction:

```sql
UPDATE identity."AspNetUsers"
SET password_hash = NULL,
    security_stamp = gen_random_uuid()::text,
    concurrency_stamp = gen_random_uuid()::text
WHERE password_hash IS NOT NULL;
```

It touches only the rows that hold a hash, so a second run changes nothing. `concurrency_stamp` rotates with the hash
because `UserStore.UpdateAsync` writes the whole row under a check on that column: a `UserManager` instance that loaded
a row before the run and saves after it would otherwise write the old hash back, and with the rotation that save is
refused as a concurrency failure. The statement is a bare `UPDATE`, not a `DO` block, because its row count is what
the journey test reads to prove it is one statement. `Down` throws `NotSupportedException`, so no rollback script can
be generated.

**The backup decision for 5b's throwing `Down`** (`vps-deploy-stack.md` §3c precondition 5), **signed by security-auditor in 5b's form round, 2026-09-25** (`docs/reviews/2026-09-25-1857-form-security-auditor.md`): **no copy of any kind** — no dump, no Netcup snapshot, no copied table. No route has accepted a password since 5a PR B, so a restored hash is a credential nothing reads, and Klas's answer 3 is to delete it. A copy would keep, past its purpose, exactly what this part destroys (Art. 5(1)(c), (e)). The offsite backup has never run (#197). And the migration's only irreversible effect is the intended one: one `UPDATE` inside EF's migration transaction, built from the constant its test runs, alone in its §3c run, so a failed apply leaves nothing to restore. **The decision lapses if any account on the box is not the controller's when §3c runs**; 5b then waits for a new signature. Home of that check: §3c precondition 5. Reader: the operator running §3c.

**The copy precedes the data by one interval, and misinforms no one.** The struck line reaches the box with the images, and §3c applies 5b later, on its own GO; precondition 2 forbids the reverse order. In between, the policy does not name the hashes the box still stores. Every account anyone else can create is born without one, and `NoPasswordSymbolTests` pins that nothing writes one, so the new text is true of every account except the controller's own (security-auditor, 5b's form round).

**The recorder.** `IdentityInboxProofRecorder` confirms an unconfirmed address and rotates its stamp with
`UpdateSecurityStampAsync`, one save. `RemovePasswordAsync` is gone, and so is the private legacy-password seed in
`LoginChallengeProofTests`. The `FirstProofRecorded` branch stays, because rows the retired register left unconfirmed
survive 5b.

**`NoPasswordSymbolTests` scans Infrastructure.** In every assembly a type is judged by its outermost declaring type,
and a migration, a model snapshot and a design-time context factory are outside the scope; a reference to a member of
a type the module defines is judged as that type is. In Infrastructure every other member reference counts except one
declared on `StackExchange.Redis.ConfigurationOptions`. Identity members are
resolved so that their parameter names are read. This revises F3's per-assembly granularity.

**Applying it.** The merge moves no data. Only `migrate bootstrap` applies an Identity migration, and only
`vps-deploy-stack.md` §3c runs it, on Klas's GO for exactly this migration.

**DoD 8.** No new personal data, processing, recipient or transfer, and no DPIA: nothing in Art. 35(3) changes. One stored item ends: every account's password verifier. The migration sets `password_hash` to NULL and rotates `security_stamp` and `concurrency_stamp` on the rows that held one; the column stays in the schema and nothing writes it (`NoPasswordSymbolTests`, Infrastructure now included). The old values stay in dead row versions until autovacuum reclaims them, and WAL is not claimed erased. No copy was made for the run, by the decision above; the offsite backup has never run (#197), so no backup of record holds a hash; whether a Netcup snapshot from before the run exists is not measured. The migration writes no `audit_log` row: §3c's run record, here and in the session log, is the trail of an operator's bulk change, and it outlives `audit_log`'s 90 days. The privacy line "lösenord (hash)" is struck in this PR, with `privacy.updated` and `CurrentPrivacyPolicyVersion` moved together to the merge day; the register's `password_hash` field follows the data, after the run.

**Lapse trigger 6 fires in this part and is re-measured** (security-auditor, 5b's form round 2026-09-25; re-read against the final diff). The trigger reads "5b lands (no password fallback remains)". It names an event that happens once, so it is spent here and not re-armed; the acceptance lapses from now on triggers 1–5 and 7.
- **The arithmetic is unchanged.** 5b touches neither code length, attempts per challenge, challenge TTL nor the mint budget, so 30 guesses per address per day, ≈ 0.003 % per day and 1.089 % per year under sustained attack stand as written above.
- **"Mail is the only way in" did not start here.** It has held for every account since 5a PR B (`41a49394`) removed every route that accepts a password, measured live on 2026-09-25T16:51:37Z, and it holds until an IdP goes live (trigger 4). What 5b changes is reversibility: once §3c's read-back shows no row holding a hash, reverting 5a restores no way in, because no account has a password to present.
- **Evicting a session won by a guessed code** (security-auditor's #1743 form-round m-2). The owner can end every session through a confirmed address change, which invalidates all and re-issues one, or through account deletion; logout ends the current session only. A password holder could also do it by changing or resetting the password until 5a; that path went with 5a and 5b does not bring it back. Otherwise the owner contacts the controller, as the terms say. No self-service "log out everywhere" is proposed, and none is a #734 gate: Klas declined the session list on 2026-09-20. m-2 stays a Minor.
- **Bearer reading, re-taken for this part:** 2026-09-25T16:51:37Z: 2 accounts, none created after the direct reading of 2026-09-21, one in the Admin role; `Auth__RegistrationsOpen=false` in the running api container. Every consequence above is the controller's alone.

**The acceptance continues for the product as it is today.** The other triggers, read for this part: 1: the compose default `${AUTH_REGISTRATIONS_OPEN:-false}` is unchanged. 2, 3: no account is added; the migration updates existing rows only. 4: no IdP in this diff; if 6a (#1744) merges first, security-auditor re-reads triggers 4 and 6 against the merged base before this part's verdict. 5: code length, attempts and the mint budget are unchanged. 7: the request path and its budget branch are untouched; the recorder change sits after proof. No other acceptance in this ADR lapses: 5b opens nothing and adds no account.

**Corrections above.** Amendment 2026-09-19's residual — *a squatter's password on an account its owner already confirmed survives a code login until 5b* — lost its harm when 5a PR B removed every route that accepts a password (measured live 2026-09-25T16:51:37Z). It is discharged, together with its *Major at the flip* clause, at 5b's §3c read-back on the box, and not by this merge: until the run, the box still holds the hashes.

§3c precondition 2 read "carry the same revision label X". The images carry no `org.opencontainers.image.revision`
label (measured on the box at gate 0(a), 2026-09-25), so it now reads the digest the registry's `:sha-<X>` points to.

## Open — Klas decides (put to him in plain text 2026-09-17)

### Klas's answers, 2026-09-18 (verbatim; recorded on epic #1732, comment 5724716936)

| # | Question | Answer |
|---|---|---|
| 1 | Is a mail outage = a total login stop acceptable? | **Yes.** *"Ja det ärokej, mejl och OAuth är enda vägen in, vi ska inte ha lösenord."* |
| 2 | A break-glass — (a) a one-time code in the box's log, (b) a second mail provider, (c) a password kept for the admin account only? | **None.** *"ingen"* |
| 3 | Should part 5 (nulling `password_hash`) run before launch at all? | **Yes, delete.** *"Ja, radera"* |

**What the answers settle, and what they do not:**

- **The gate on 1a is met by this block**, written as the first commit of 1a's own PR (#1735) rather than in
  a standalone docs PR.
- **`security-auditor`'s Major 12 lands in 1a as D10 binds it:** the boot refusal drops its
  `RegistrationsOpen` condition and keeps asking the sender's capability (`CanDeliver`), never
  `Email:Provider`. With no break-glass, mail is a login path from 1a on and the only one once 5a removes
  the password surface, until an IdP goes live.
- **`security-auditor`'s Major 11 stays in 1c as D3 binds it.** Form (c) — a password kept for the admin
  account — was the only form that would have kept the password surface alive past 5a and reintroduced the
  lockout DoS on that account, and it was declined. 5b therefore nulls **every** `password_hash`, with
  `security_stamp` rotated in the same statement, never "all but one".
- **No break-glass is designed**; none of forms (a)–(c) is built.
- **5b still does not open until 5a is merged and measured live on `dev.jobbliggaren.se`.** Answer 3 removes
  only the Klas half of its gate.
- **The attempt budget's lapse trigger 6 is now a scheduled event**, and its re-measurement is owed in 5b's PR.
- **Klas, 2026-09-18, on the same thread (1a's plan session):** the manual Identity `bootstrap` procedure
  (parked, #1172) is written **in 5a's PR** — *"Ja, i 5a:s PR"* — because 5b is an Identity-context
  migration and that context has no automatic apply path (`migrate` runs `schema`, `AppDbContext` only).

The default and the escalations below are the record of what was asked; the answers above supersede the
default.

**The default that holds until he answers — parts 0.5 and 1b proceed, parts 1a and 5b wait:**
part 5 is split into **5a** (teardown of the password surfaces, `RequireEmailConfirmation`
retired, runbooks and BUILD.md truth-sync, #734 re-pointed) and **5b** (`password_hash` nulled).
**5b does not open until Klas has answered, and not before 5a is merged and measured live on
`dev.jobbliggaren.se`** (the same gate 4b has against 4a). **1a (#1735) does not open until the
three answers are in this ADR** — `security-auditor`'s condition below, made operative: #1735
carries `blocked` since 2026-09-17 and 0.5 (#1734) and 1b (#1736) are not gated. No break-glass is
designed until he names one. This keeps the irreversible step reversible and the two parts whose
right answer depends on his reply unopened, which is the only default that forecloses nothing.

The escalation, verbatim from `senior-cto-advisor`:

> **D10 gör e-post till ett hårt beroende av att kunna logga in — och efter del 5 finns ingen väg tillbaka.**
>
> I dag bryter ett mailavbrott (Scaleway nere, utgången API-nyckel, en avvisad avsändardomän) bara registrering och lösenordsåterställning — inloggning fungerar ändå, eftersom lösenordet finns. Efter den här epiken är kodmailet den **enda** inloggningsvägen: OAuth är blockerat på nycklar du inte har ännu, och del 5 nollar `password_hash`. Då gäller: **ingen kan logga in alls, inklusive du själv, och det finns ingen reservväg.** Adminseedern löser upp konton via e-post och hjälper inte här.
>
> Tre frågor, och jag behöver ditt svar innan ADR 0142 skrivs:
>
> 1. **Accepterar du att ett mailavbrott = totalt inloggningsstopp?** (Detta är ett tillgänglighetsbeslut med produktkonsekvens, inte ett tekniskt val — därför frågar jag.)
> 2. **Vill du ha en break-glass?** De realistiska formerna är (a) en Development/ops-gated engångskod som skrivs ut i loggen på lådan, (b) en andra mailprovider som fallback, eller (c) att lösenordet behålls för ditt eget adminkonto och bara för det.
> 3. **Ska del 5 (nollningen av `password_hash`) över huvud taget köras före lansering?** Alternativet är att låta lösenordsvägen ligga kvar inaktiv men intakt tills OAuth är live — det kostar att BUILD.md beskriver två auth-vägar ett tag till, men det gör steget reverterbart.
>
> Jag rekommenderar inget här: valet beror på hur mycket driftavbrott du tål på `jobbliggaren.se` under introduktionen av de första testanvändarna, och det är din bedömning. Frågan rör också #734 (go-live-grinden), som är din.

`security-auditor`'s cost per break-glass form (verbatim, no recommendation):

> **(a) Ops-gated engångskod i lådans logg.** Grinden kan inte vara `IsDevelopment()` (lådan kör Production) och inte en vanlig flagga — `DevTools:EnableResetMyData` är själva exemplet på en flagga som står kvar påslagen. Och koden landar då i **två loggsänkor**: Seq på lådan i **klartext, 30 dagars retention**, och Docker `json-file` som enligt behandlingsregistret har **ingen åldersgräns alls och odefinierad Art. 17-position**. Formen är alltså inte "en kod i en logg" utan en inloggningskredential persisterad i en sänka utan raderingsrutin. Kräver: engångsbruk, mycket kort TTL, audit-rad, och medveten uteslutning ur båda sänkorna — plus egen motivering eftersom den passerar #1208:s mottagargrind helt.
>
> **(b) Andra mailprovider som fallback.** Kräver ett andra Art. 28-biträdesavtal, en rad i behandlingsregistret **och** i integritetspolicyns Mottagare-avsnitt, en Kap. V-kontroll, egna credentials på lådan med egen rotation, samt en failover-regel som inte dubbelsänder — den sista finns redan (claim-then-send + `ICooldownGate`, ADR 0103). Kostnaden är nästan helt **compliance-yta**: det är den enda av de tre som lägger till en ny mottagare av varje användares adress. Säkerhetsmässigt den renaste — ingen ny kredentialklass, ingen ny bypass.
>
> **(c) Lösenord kvar enbart för adminkontot.** Kräver att 5b blir "nolla alla utom en", varmed invarianten blir *"passwordless utom ett konto"* — ett villkorat påstående ingen billig test kan uttrycka. Och det kräver att **hela lösenordsytan** lever vidare: `/auth/login`, `ValidateCredentialsAsync`, lockout-vägen, `PwnedPasswordValidator` och lösenords-UI:t. Alltså faller inte bara 5b utan **5a**. Den återinför dessutom lockout-DoS:et (Major 11) på exakt det konto vars tillgänglighet break-glassen finns för att skydda. Högst säkerhetskostnad; enda formen som varken behöver mejl eller logg.

`security-auditor`, verbatim: *"de tre svaren måste in i ADR 0142 innan del 1a öppnas, eftersom
Major 11 och Major 12 (var lockout-hålet stängs, och att boot-vägran tappar sitt
`RegistrationsOpen`-villkor) får olika rätt svar beroende på om en break-glass finns."* That is the
gate on #1735 named in the default above.

`design-reviewer`'s question, verbatim: *"provider-märkenas färgsättning saknar token och kan inte
lösas inom DESIGN.md. … Jag behöver ditt besked om du vill (a) monokromt hela vägen och avstå de
officiella märkena, eller (b) ett scopat DESIGN.md-undantag för de tre officiella märkena i 6a."*
Answered 2026-09-25, "(b) Officiella märken": the marks and their exception are in Amendment 2026-09-26 (15).

## Attempt budget

| Parameter | Value | Where enforced |
|---|---|---|
| Code length | 6 digits, CSPRNG with rejection sampling | adapter |
| Attempts per challenge | 3, counter incremented before compare, then burn (the code arm; the link lives to the TTL) | `ConsumeCodeAsync` |
| Challenge TTL | 15 min, code and link, one expiry state | Redis TTL |
| Live challenges per address | 1 live **code** challenge — a mint the code budget admits burns the previous; records minted past it are not indexed | `PutAsync` |
| Mint budget per address | cooldown first; 3 / 10 min caps mails; 10 / 24 h caps codes, and above it the mail carries no code; silent, consumed before any lookup | `IRateBudget` |
| Mails to addresses without an account | 20 / 24 h, all such addresses together; above it the record is written, carrying no credential (Amendment 2026-09-20), and no mail is sent; an account holder's mail is never counted | `IRateBudget`, in the consumer, consulted before the record is written |
| Re-authentication mint budget (3a) | per USER: `reauth-cooldown` 1 per window and `reauth-codes` 10 / 24 h; past `reauth-codes` the request is REFUSED, since a link cannot re-authenticate | `IRateBudget` |
| Change-email mint budget (3a, PR 4) | per USER: `change-email-user` 1 per window and `change-email-targets-daily` 5 / 24 h; per new address, whoever asks: `change-email-target` 1 per window and `change-email-per-target-daily` 3 / 24 h; each request also spends a re-authentication grant | `IRateBudget` |
| Address change an administrator starts (#1975, 2026-10-05, ADR 0153) | per new address, whoever asks: `change-email-target` and `change-email-per-target-daily` above, shared with self-service; per administrator: `reauth-codes` 10 / 24 h, one grant per request, and `AdminWrite`; 3 attempts per change, counted before the compare; usable for 24 h after a 72 h delay | `IRateBudget` in the request handler; `IAccountEmailChangeStore` |
| Live bound challenges | 1 per user and purpose: every mint burns the previous | `PutBoundAsync` |
| Per-IP | `AuthWrite` 20/min, unchanged | rate limiter |
| Grant TTL | 10 min, single use, purpose + subject asserted inside `Redeem` | grant port |
| OAuth state | ≤ 10 min, cookie mandatory, Redis record `GETDEL` | 6a |
| External-login starts | 60 / min, every provider together; past it a start is refused before anything is written (Amendment 2026-09-26 (15)) | `IRateBudget`, in the start handler, after the provider is found |

Success probability per targeted address (security-auditor's arithmetic): 30 guesses/day →
1 − (1 − 10⁻⁶)³⁰ ≈ **0.003 %/day**; **1.089 %/year** under sustained attack; at ≈ 92 accounts
that is one expected takeover per year if every account is attacked continuously *(the existing-account arm
only: for a new address the attacker chooses the denominator, Amendment 2026-09-20)*. This is
accepted for the product as it is today and **lapses on any of these triggers**, each requiring a
new measurement recorded in an amendment here:

1. `Auth:RegistrationsOpen=true` outside Development (the #734 flip).
2. The first registered account that is not Klas's (ADR 0132's trigger, shared, never inherited).
3. The account count passes ~90.
4. An IdP goes live (6a): the premise "mail is the only way in" falls.
5. Code length, attempt count or mint budget changes in either direction. Since Amendment
   2026-09-19 (2) it also fires if a restart of `redis-volatile` becomes reachable by anything other
   than the operator. Since Amendment 2026-09-20 the global cap on mails to addresses without an account
   is one of its quantities: it is what bounds code-bearing records for new addresses.
6. 5b lands (no password fallback remains). *(Fired and re-measured in Amendment (13); spent.)*
7. D2's "the consumer always sends a mail" premise falls or the budget branch changes behaviour —
   the code-step resting copy (below) was written on that premise (design B2). It fell three times
   (#1756, #1779, #1783), and part 2 re-bound the copy so that it rests on no such premise
   (Amendment 2026-09-21 (3)).

*(Pointer, 2026-10-05, #1975: lapse trigger 5 fired and was re-run for the address change an administrator starts (ADR
0153). It is a new minting path. The per-address bound is unchanged, because the change spends the same two per-address
scopes as self-service and its attempts are the login challenge's: per new address, whoever asks, at most 3 codes per 24 h,
3 attempts each, so at most 9 guesses a day, 9 × 10⁻⁶ = 0.0009 %/day, and 1 − (1 − 9 × 10⁻⁶)³⁶⁵, about 0.328 %/year,
however many accounts or administrators ask. The figure counts attempts, and a code's longer life adds none. It ignores the
second factor, the account's current address, so it is an upper bound. An administrator is bounded further by
`reauth-codes`, 10 per 24 h. Arithmetic, re-taken 2026-10-05, not an observation, and not inherited by a later change.)*

The rejected TOTP provider (`DependencyInjection.cs:1658-1676`) was rejected as **stateless**; the
challenge path never goes through Identity's `opts.Tokens` providers, and re-enabling the "Email"
provider would reintroduce exactly the property that was rejected.

## Page form

Bound by `design-reviewer`, and re-bound by her in part 2's form round (Amendment 2026-09-21 (3)) and in
3b's (Amendment 2026-09-22 (5));
part 2 renders every state below before a design verdict (AGENTS.md §8 point 4), in light only
while `DARK_MODE_ENABLED` is `false`.

- **Routes stay in `(auth)`:** SiteHeader/SiteFooter, centred `max-w-sm`, h1 in flow, no
  `jp-pagehero`, no hero gradient. Own `h1` per route: `/logga-in` "Logga in eller skapa konto" ·
  `/logga-in/kod` "Ange koden", or "Logga in med {provider}" for an outcome reached through a provider ·
  `/logga-in/villkor` "Skapa ditt konto" · `/logga-in/lank` "Logga in
  på Jobbliggaren", or "Du är redan inloggad" on the arm shown when the browser already holds a
  session. `{email}` in body text, never in `h1` or `<title>`. `robots: {index:false}` on
  kod/villkor/lank. `/registrera` → 308 `/logga-in`; `/installningar` and `/mig` → 308 `/mina-sidor`,
  permanent (`retired-routes.test.ts`; why, in Amendment 2026-09-22 (5)).
- *(Pointer, 2026-10-05, #1975: `/adressbyte` joins `(auth)`, a public page on which an account's owner completes an address
  change an administrator started, with no session and no address in any URL. Its form is ADR 0153 D11, and nothing above
  changes for the login routes.)*
- **`/logga-in`, two orders switched on `GET /auth/oauth/providers`** (design M1): **empty list:**
  h1 → email field + the Art. 13 line → **Fortsätt** (the only
  `variant="default"`) → hairline → `h2` "Andra sätt att logga in" → the three inactive rows, no
  divider. **At least one provider live (6a):** h1 → a notice → the provider rows → divider "eller" → field →
  Fortsätt (Amendment 2026-09-26 (15)). *(Corrected in Amendment 2026-09-27 (19): the lede is struck in both orders,
  and the persistence line, which each active row was described by, was removed by Klas's decision at a §12 STOPP;
  `security-auditor` Major 4 stands, and the line returns before trigger 1 or 2.)*
- **Provider buttons** (design M2): shadcn `Button` `variant="outline"`, never `.jp-btn` in the same
  view, never three solid fills, never a provider's brand colour as fill. Inactive =
  `aria-disabled="true"` + **kept in the tab order** + no-op click + "Kommer snart" as the visible
  text — never `disabled` (the explanation would leave the a11y tree); never `opacity` as the
  dimming (contrast ≥ 4.5:1 in both themes); `type="button"`. No provider mark while inactive: the
  row is the text "Fortsätt med {provider}" with a trailing "Kommer snart", its accessible name
  computed from that content, in the order Google, LinkedIn, GitHub. An active row is an `<a href>` to the
  start, never a form and never `next/link`, with the provider's official mark (Amendment 2026-09-26 (15)). *(Superseded in Amendment 2026-12-12 (#2397).)*
- **Code step** (design M3/M4; the boxes Klas's, Amendment 2026-09-24 (9)): ONE `<input>` with a visible label
  "Sexsiffrig kod", `autocomplete="one-time-code"`, `inputmode="numeric"`, `maxLength=6`, `pattern="^\d+$"`,
  `aria-describedby`, no placeholder, drawn as six joined `aria-hidden` boxes that hold no name, value or tab stop
  of their own. "Skicka ny kod" reuses
  `ResendConfirmationButton`'s form (disabled 60 s, countdown outside the live region, message in
  `role="status"`) and **starts in that cooldown**, with a static line beside it, *"En ny kod
  ersätter den förra."* "Byt e-postadress" is a submit
  styled as a text link, last: a GET cannot clear the typed address from the device. The primary
  is "Bekräfta koden". **The login page never states what the system did, only what the user should do**;
  the re-authentication bullet below says where a page may.
  Resting copy: *"Finns det ett mejl från Jobbliggaren följer du instruktionerna i det. Innehåller
  mejlet en kod skriver du in den här. Koden gäller i 15 minuter."* with the hint *"Titta även i
  skräpposten."* The typed address is its own statement below the field group, *"Du
  angav {email}."*, never inside a sentence about a mail. A warning before the last attempt: *"Ett
  försök kvar. Sedan behöver du begära en ny kod."*
- **The states**, channel discipline as `RegisterForm` delivers it — user-correctable →
  `role="alert"` + `aria-invalid` + focus to the field; not the user's fault but a way forward here →
  `role="status"` panel, `tabIndex=-1`, focus moved; no way forward here → the form is
  **replaced** by the panel. A panel that replaces the FORM carries an `h2`, and the `h2` is the
  panel's first sentence; one that replaces only the FIELD carries none, since the step's `h1`
  still describes the page:

  | State | Channel | Copy | Action |
  |---|---|---|---|
  | wrong code | alert under the field | "Koden stämmer inte. Kontrollera siffrorna och försök igen." | field stays |
  | expired | status, replaces the field | "Koden går inte att använda längre. Skicka en ny kod och försök igen." | "Skicka ny kod" becomes primary |
  | burned | status, replaces the field | "Du har skrivit fel kod tre gånger, så koden går inte att använda längre. Innehåller mejlet en inloggningslänk kan du använda den i stället, annars skickar du en ny kod." | "Skicka ny kod" primary |
  | registration closed | status, replaces the form, never danger colour | "Registreringen är inte öppen ännu." | link "Till startsidan" |
  | account unavailable | status, replaces the form, never danger colour | "Vi kan inte logga in på den här adressen just nu. Försök igen senare, eller kontakta oss på kontakt@jobbliggaren.se." | mail link |
  | pending deletion | status, replaces the form | Earliest permanent-erasure date; restoration and cancellation unavailable; questions contact (#1977 amendment) | mail link; no restore or cancellation action |
  | resting / sent | base render, focus h1 | the resting copy above | field + "Skicka ny kod" + "Byt e-postadress" |
  | throttled (429) or unavailable (503) | status in the form's own message slot, focus to the message, never danger colour | "För många försök. Vänta en stund och försök igen." · "Det går inte att logga in just nu. Försök igen om några minuter." | the form stays |
  | back on `/logga-in` with a notice | status panel with `h2` above the form, focus moved | "Registreringen slutfördes inte" (an unusable grant) · "Inloggningen gick ut" (a code submitted after the flow ran out) · "{provider} kan inte intyga din e-postadress" and "Inloggningen med {provider} slutfördes inte" (an external login, Amendment 2026-09-26 (15)) | the form, which is the remedy |

- **Consent step:** checkbox label *"Jag godkänner <terms>användarvillkoren</terms>."* — full stop;
  the privacy policy in a sibling sentence under the box (*"Vi behandlar dina uppgifter enligt
  integritetspolicyn."*), never inside the acceptance. "Skapa konto" the only primary. The D4
  disclosure directly above it. The step shows no address: under the `h1`, *"Kontot skapas på den
  e-postadress du nyss bekräftade med koden."*, or through a provider *"Kontot skapas på e-postadressen i
  {provider}-kontot du valde."*, and last the same submit out, *"Börja om med en
  annan e-postadress"*.
- **Link landing** (design M5): `<form action={consumeLinkAction}>` with the token in a hidden
  input and a submit button — works with JS off; no `useEffect` consumption (scanners GET); this is
the simpler form, so **a live token stays in the browser history for up to 15 min** (the 303-hop
form that moves it into a short-lived cookie was not chosen);
  `Cache-Control: no-store` on GET **and** POST; `Referrer-Policy: same-origin`, as a route header
  and as page metadata from one constant, **measured** to win over the global
  `strict-origin-when-cross-origin` rule (a route rule that does not win is a rule that does not
  exist). It is `same-origin` and not the other token pages' `no-referrer` because the two binds
  in this bullet contradict each other otherwise (Amendment 2026-09-21 (3)). When the browser
  already holds a session the page says what continuing does and asks for a choice between two
  controls, naming no address. The D4 disclosure sits directly above the primary on both arms. At rest: *"Länken gäller en gång och i 15 minuter."* and the button "Logga in"; expired and used share one sentence: *"Länken går inte att använda. Begär en ny kod på
  inloggningssidan."* The link route answers the same outcome union as the code step (D3). Why a
  login token in a URL is accepted where #706's change-email token was
  not: 15 min against 24 h, single use, one record that burns code and link together, the Caddy
  edge scrub, a referrer policy that never crosses the origin, `no-store`. **The edge-scrub pin is extended in 1a**
  (`CaddyfileTokenScrubbingPinTests`: both link-bearing login templates and `/logga-in/lank` enter
  `RenderedLinks()`
  and the `TokenLink` regex; the parameter is spelled exactly `token`, the filter is case-sensitive;
  5a adds a `ShouldNotBeEmpty` so the derived set can never pass vacuously).
- **"Mina sidor"** (design M6, part 3b): the trigger is a `.jp-icon-btn` like `NotificationsBell`
  with `<UserRound size={18} aria-hidden>` in `currentColor`; no tinted circle; `aria-label` "Mina
  sidor"; `jp-usermenu__name` (the email's local part shown as a name) removed; `initials()` deleted;
  `.jp-avatar` removed after a measured consumer count; the popup follows the bell's
  `aria-haspopup="dialog"` pattern, is `role="dialog"` named by the same label and described by its head;
  drawer and menu re-pointed to `/mina-sidor` with one label (as delivered: Amendment 2026-09-22 (5)).
- **Re-authentication by code** (design D1/D2, part 3b): the dialog only re-authenticates, by a code to
  the account's own address, and closes; change-email's second code, to the new address, is taken in the
  card, and delete-account reuses the dialog (Klas 2026-09-22). **A page may state a send only
  where three facts hold:** the 2xx follows an awaited send, every branch that sends nothing answers a
  visible refusal, and the address shown is the recipient. `POST /auth/reauth` and `POST /auth/change-email`
  meet all three, so *"Vi har skickat en kod till {email}"* is true there; `POST /auth/challenge`
  meets none, which is why the login code step never says it (Amendment 2026-09-23 (6)).
- **Copy:** every string in `messages/sv/` **and** `messages/en/` in the same PR (ADR 0137); retired
  keys deleted in the PR that removes their last consumer, never orphaned; 5a deletes those part 2
  orphaned (Amendment 2026-09-22 (5)); no em-dash, no literal `...`; English says "log in"
  throughout, the register the catalogue already had. `landing.auth.free`/`fine` are not on
  `/logga-in`: the zone above its primary belongs to the D4 disclosure on the steps that create a
  session, and `fine` moved to the landing account card beside `free`. ≤ 768 px: primary and
  provider buttons `size="lg"`.

#### Amendment 2026-09-21 (3) (#1738, part 2) — the page form as delivered, and the corrections above

*Decided before code in one form round: `design-reviewer` (five hand-backs), `security-auditor`,
`senior-cto-advisor`.* The sentences in D2,
D8, "Attempt budget" trigger 7 and this section that the round contradicted were corrected in place; this
block records why.

**The copy no longer claims a send.** Three delivered facts falsified *"Vi har skickat ett mejl till
{email}"*: the mail goes to the account's own stored spelling (#1779), and showing the real recipient would
disclose it; two branches write a challenge and send nothing (over the global cap; an Identity row without
a profile); and a request inside the cooldown or past the mail budget sends nothing new. The uniform 202
means the page cannot know which happened, so the resting copy and the resend receipt instruct and never
report. "Expired" names no cause for the same reason: the backend answers `Auth.LoginCodeExpired` for a
challenge that ran out, was used, was replaced or never had a record. "Burned" names the link, because
the burn is the code arm's alone and the record's link still logs in.

**The flow's position lives in the cookie, as a closed union of four phases** (`senior-cto-advisor`):
`code` (challenge id, the address as typed, `next`, the mint time, and `dead` once the backend has
answered 410), `consent` (the grant and `next`, no address), `outcome` (a terminal result, no address) and
`notice`. Two measured reasons. In Next 16.3.3 a Server Action that sets or deletes a cookie makes the
handler re-render the current route in the same response (`request-cookies.js`, `action-handler.js`), so a
panel held in action state is lost to a page that redirects on a missing cookie. And the grant must
survive the move from `/logga-in/kod` to `/logga-in/villkor` without entering a URL (D3). The rule that
makes the re-render harmless is pinned per action: a return that writes the cookie ends in `redirect()`,
and a state return never touches it; `resendCode` is the one exception. What must NOT survive a reload
(a wrong code, the last-attempt warning, a transport failure) stays in action state. The cookie is
unsigned: only its holder can forge it, no branch reads it as proof, every arm is a strict object so one
phase's field cannot reach another phase's reader, and `next` is re-validated when it is read
(`security-auditor`). It is deleted in the same action that sets the session cookie, on the code path and
on the link path.

Inside the server's cooldown a second
request is answered with a challenge id that has no record, and storing it would make the code already
mailed unverifiable. The rule is keyed on the cookie's own liveness, so the frontend mirrors no window for
it. The comparison is exact after `trim()`: the backend's fold (`SubjectFingerprint`, NFC then
upper-invariant) is C# in Infrastructure and unreachable from the web app, and a second fold in a second
language could over-match across exactly the territory of #1779. Another spelling simply mints, and a test
pins that the fold is absent on purpose. "Skicka ny kod" does mirror one number, the 60 seconds this
section already bound, against the default of `AuthEmailCooldownOptions.LoginChallengeWindowSeconds`; if
that default is raised, `RESEND_COOLDOWN_SECONDS` is raised with it.

**`same-origin` on the link landing, because this section's own two binds contradicted each other.** It
bound `referrer: "no-referrer"` and a form that works with JavaScript off. Measured 2026-09-21 against the
production build, JavaScript off, the policy rewritten in flight: as served the form POST carries `Origin:
http://localhost:3000` and the action runs; under `no-referrer` it carries `Origin: null`, Next answers 500
and the action does not run (a no-JS form POST is a navigate-mode request, and Next refuses a Server Action
whose `Origin` is not the host's). The other token pages post through `fetch()` and are unaffected.
`same-origin` still strips the referrer on every cross-origin request; the edge drops the whole
request-header map from its log (`CaddyfileTokenScrubbingPinTests`), and Next's production stdout carried
neither the path nor the token of a GET and a POST (measured the same day, `next start`).
`token-link-metadata.test.ts` names this page as its one exception.

**A link opened while a session exists asks first** (`security-auditor`, Major M-2). Without it the press
silently replaced the session with one for the address the link proves, so a link minted for someone
else's address and mailed to a logged-in user was a login CSRF one press long. Put to Klas Olsson
2026-09-21, her question verbatim, whether the guard is (a) two buttons or (b) one warning sentence above
the existing button: **"(a) Två knappar"**. The arm names no address, and on continue leaves the earlier
session alive on the server: revoking it would let any link sign another account out everywhere. Cancel
goes to `/oversikt`.

**No provider mark while inactive** (`design-reviewer`). lucide ships no brand icons, so a monochrome mark
would have meant hand-drawing three third parties' trademarks onto controls that log nobody in.

**The forms are `noValidate`, with `required` kept**, as ruled for the settings name field in #1782. For
the address field it is also a correctness fix. #1781 made `björn@…` registrable in the backend only: the
HTML email production is ASCII-only in the local part, so native validation refuses the address before any
submit. jsdom runs the same validation, and the test that types `björn@` and reaches the action fails with
`noValidate` removed. The input schema checks length only; what an address is stays the backend's.

**Light only.** `DARK_MODE_ENABLED` is `false`, so no user can reach a dark surface and a forced-dark
render would grade one that does not exist. Part 2 adds no colour literal. The day the flag is set, these
four routes are rendered in dark and graded before that change merges.

**The policies.** The privacy policy says that an address entered on the login page is processed and that
an account can be created from it, which bound the first caller of `POST /auth/challenge`
(`security-auditor`, her text verbatim), so `privacy.updated` and
`TermsAcceptance.CurrentPrivacyPolicyVersion` moved together; `CurrentTermsVersion` did not. The cookie
policy lists `__Host-jobbliggaren_login`, the first cookie here that holds a personal datum, and lost
three statements this part made false.

#### Amendment 2026-09-22 (5) (#1740, part 3b, PR A) — Mina sidor replaces Inställningar, and the corrections above

*Decided before code in one form round: `design-reviewer` and `security-auditor` in parallel, then
`senior-cto-advisor` (`docs/reviews/2026-09-22-1740-form-{design,security,cto}.md`).* The
sentences in D7, this section and "Implementation status" that the round contradicted were corrected in place;
this block records why. PR B adds its own block.

**Klas's ruling, and two PRs in a binding order.** Asked by the session that opened 3b, Klas chose on
2026-09-22; the choice is his, and the wording is the asking session's, as recorded in its handover: *"The
dialog is a **pure re-authentication step** — the code to the CURRENT address — and then it closes. The
change-email **card** takes the second code (to the NEW address) in its own inline step. Delete-account reuses the
same dialog unchanged. **Rejected:** one dialog carrying all steps as a three-step wizard."* `senior-cto-advisor`
split 3b in two, one change-reason each: **A**, "Mina sidor replaces Inställningar" (the route and its 308s,
the shell, the page, the copy), then **B**, "Re-authentication by code: delete and change-email", built on A
and opened only after A has merged. A 308 that every mail already sent depends on must not ride in a squash
that a custody defect might revert. 3a's declared window (D5, Amendment 2026-09-21 (4)) runs through A and
closes at B's deploy: until then `/mina-sidor` carries the delete and change-email controls of the password
era, and both answer 400.

**Password-era code goes in the PR that removes its last consumer** (C1). "Deleted in 5a" was the schedule
written for part 2's keys; "not orphaned" is the invariant, and 3b removes the last consumers. A deletes the
name card and the password card with what only they used: the change-password action, its schema and test,
the display-name arm of the profile action with `FieldScopedActionResult`, and their keys. B deletes the
password dialog, the password-era change-email keys and `errors.wrongPassword`. #1740's comment that 5a
deletes the dialog is superseded; its "do not build on it" stands. 5a keeps what part 2 orphaned and the
password surfaces still live, among them the backend's `/auth/change-password`.

**Nothing changes the account name until 4a: a declared non-finding** (C2). `PersonnummerInAccountName`
sends the user to kontakt@, as a mail link inside its sentence and with no button, since a button to
`/mina-sidor` would promise a fix the page does not have (`design-reviewer`: a Blocker if shipped;
`security-auditor`: a false Art. 16 instruction). A nameless account's `IncompleteContent` (D7) has no fix the
user can apply either. The window runs from A's deploy until 4a and is a non-finding, not an acceptance: no
§9.6 (3), no Klas grant, no signature. No data subject meets it. The name arm needs a name written before
#1117, and the nameless case needs a new account while registration is closed (#734 row 7 holds the flip
until 4a). **The reading**, read-only on the box, counted and never printed (`psql -tA` over stdin in the
postgres container; the api container's environment through `docker inspect`), 2026-09-22T22:23:36Z:
`identity."AspNetUsers"` 2 rows, 2 of them the controller's own inbox or a plus-alias of it; `job_seekers`
2; `Auth__RegistrationsOpen=false`, 1 line and the only `Auth__RegistrationsOpen` line (22:23:26Z). This block
is the reading's home. A row that is not the controller's would have stopped A and returned C2 to
`security-auditor`.

**The shell as delivered** (M6, `design-reviewer` D3). The trigger is a `.jp-icon-btn` with `UserRound`,
named by `common.nav.minaSidor` ("Mina sidor", "My pages"), with `aria-haspopup="dialog"`. On ≤ 768 px the
header's icon buttons are 44 × 44, an edit to the unlayered rule, so the bell and the drawer trigger grew
with it (Blocker 1). The popup is `role="dialog"`, the only role that matches its trigger, named by the same
key and described by its head: "Inloggad som" and the address, sans at 14 px in `--jp-ink-1`, the address
semibold and wrapping (Major 4). One key serves the trigger, the popup's name, the popup item and the drawer
item, as `nav.foretag` does; `userMenu.ariaLabel`, `userMenu.installningar` and `drawer.installningar` are
retired. English is "My pages", one concept in both catalogues.

**The page as delivered** (Majors 3 and 5, D4), until #1891 replaced its two-column layout with four routed sections (ADR 0145). `/mina-sidor` is V3-native: a `jp-pagehero` with title and
lede and no aside, the grid in `jp-container jp-page`, and `PageHeroSkeleton` while it loads. A new route that
is rebuilt is where the transitional container's allowance ends, as #515 did for `/foretag`. Column 1 is
Matchning, Matchningsnotiser and Notiser om företag du följer; column 2 is Visning, Byt e-postadress,
Sekretess och data and Logga ut. The three account cards read only the session's address and render on every
profile branch, and the branch's sentence takes the place of the cards that read the profile. There is no
branch for a missing profile: `getMyProfile` reads without `includeNotFound`, so the backend's 404 arrives as
`error`, and the branch design gave copy for could never render (measured in the rendered round). It was
deleted, per design's rule for an unreachable branch. For that 404 the error sentence advises a reload that
cannot help. Since part 2 no login
opens a session for one (`LoginProofOutcome`).

**The 308s are permanent.** The notification mails' Art. 7(3) withdrawal link was `/installningar` until
this part, and no measurement can show that no inbox still holds one (`security-auditor` S5). So
`/installningar` and `/mig` answer 308 to `/mina-sidor` with no removal trigger, pinned in
`retired-routes.test.ts`. `NotificationMailLinksLandOnServedRoutesTests` joins the two stacks: every link the
two notification mails build must be served by a page under `src/app/(app)/` (security Minor 7).

#### Amendment 2026-09-23 (6) (#1740, part 3b, PR B) — re-authentication by code for delete and change-email, and the corrections above

*Decided in (5)'s form round (`docs/reviews/2026-09-22-1740-form-{design,security,cto}.md`).* The sentences in
Amendment 2026-09-21 (4) and this section that B made false were corrected in place; this block records why.
3a's declared window closes at this PR's deploy.

**The form as delivered.** `ReAuthCodeDialog` asks for a code to the account's own address, takes it, and hands
the consumer's operation the proof. It holds the challenge in the component that renders the dialog and stays
mounted, so a close and a re-open inside the code's lifetime land on the code step. Delete-account adds the typed
address to the request step. Change-email checks the new address when "Fortsätt" is pressed, before the dialog
opens, then takes the change code in the card, with "Börja om" as the way back: a new change code needs a new
re-authentication, so the card has no resend.

**Custody** (`security-auditor` S1). No Server Action takes a grant or a session id as an argument, and none
returns one: each verifies its code and performs its operation in one request, through a verify helper that is
`server-only` in a module without `"use server"` (a test reads the module). A challenge id lives only in the
state of the component that asked for it, never in a URL, a DOM attribute, storage or an error string, and is
dropped after a verify that answered 200, on a 410, after the code's lifetime and on unmount. `next dev` prints
every Server Action call with its arguments unless `logging.serverFunctions` is off; it is, and pinned (S6).

**The re-issue** (S2). The change-email confirm sets the session cookie only from a strictly parsed 200, with both
of its values; a 200 that does not parse sets nothing and is an unknown outcome.
**What the proxy does to it, measured** 2026-09-23 with the rotation forced
(`Session:Persistent:RotationInterval` 20 s): Next 16.3.3 sends the proxy's rotated id and the re-issued one on
the confirm's response, in that order, and the browser keeps the last, which is live; the rotated one is dead,
because the confirm ends every session. The reading that the action's cookie replaces the proxy's did not hold;
its feared consequence did not follow, because the order puts the live id last. `change-email.spec.ts` pins the
order where the environment forces rotation (`E2E_ROTATION_INTERVAL_SECONDS`) and skips elsewhere.

**Three outcome classes after the operation's request** (Minor 3). A documented refusal says the operation was
not done, and that the code is spent; a 5xx, a transport failure or an unreadable 2xx claims nothing and offers a
reload; done is done. Every refusal after a verify that answered 200 says the code is spent, and no other message
does. The change-email request has no unknown class: the address can only change at the confirm, so every failure
there is "not done". Among its 409s only `EmailTaken` and `ChangeEmailTargetBudgetExhausted` are compared; every
other 409 takes the neutral copy, so no producer of the shared 409 can be told apart (S3).

**Two comparisons fold, and part 2's rule does not reach them.** Delete's typed confirmation and change-email's
same-address check compare in one form (`trim`, NFC, lower-case), in the browser and in the action. The typed
confirmation proves no identity, the code does (S4), so a loose match costs nothing, while a missed one would lock
an account out of Art. 17. The same-address check only refuses before a code is spent, and what an address is
stays the backend's. Part 2's rule keeps a fold out of the login's resend comparison, where an over-match would
decide which challenge a spelling reaches (Amendment 2026-09-21 (3)); neither comparison here reaches anything but
the caller's own account.

**DoD 8** (`security-auditor` S5). No new personal data: the flow writes nothing new on the server (its records,
grants and budgets are 3a's and registered), and the client state lives in the tab's memory.
No new logging. Retention unchanged. No DPIA. The deletion notice rides the login flow cookie's `notice`
phase with its name only, for its 120 seconds; the cookie policy says so and `cookies.updated` moved, while the
privacy policy and its version did not.

#### Amendment 2026-09-24 (9) (#1826, part 4 of epic #1822) — six boxes behind one real input

*Decided by Klas Olsson; the form graded as built, before the PR, by `design-reviewer` and `dotnet-architect`
(`docs/reviews/2026-09-24-1826-form-{design,architect}.md`).* The "Code step" bullet in "Page form" was corrected in
place; this block records why.

**Klas's answer.** Put to him 2026-09-24, verbatim: *"Kodfältet på /logga-in/kod: ett fält eller sex rutor?"* The
options were *"Ett fält med kodutseende (Recommended)"*, described as *"Behåller ADR 0142 och a11y-Blockern. Stort,
centrerat, brett teckenavstånd, numeriskt tangentbord. Ingen ny beroende."*, and *"Sex rutor, riv ADR-raden"*,
described as *"Kräver att du river ADR 0142:569-571, ett nytt bibliotek (input-otp) utanför BUILD.md §3.1 och att
design-reviewers a11y-Blocker överprövas av dig."* He chose **"Sex rutor, riv ADR-raden"**. [The line numbers refer
to the copy the question was written from, where they held the "Code step" bullet; they do not point into this
file.]

**M3's four grounds, measured against the built field.** M3 forbade six boxes because a label cannot pair with six
fields, paste breaks, a screen reader reads six nameless text boxes, and the DOM order becomes six tab stops for one
value. Measured 2026-09-24 on the production build, the built field keeps all four properties M3 protected:
`input-otp` draws the boxes as `aria-hidden` elements behind ONE real `<input>`, which carries the label, the value,
`autocomplete="one-time-code"`, the paste and the only tab stop. What Klas overruled is the visual clause alone.

**Where the library differs from a plain input.**
- Its `pattern` is a RegExp tested against the whole value and written to the attribute, so `"[0-9]*"` would filter
  nothing; the attribute is `^\d+$` and a non-digit is refused.
- A paste is tested whole. Whitespace is stripped first; anything else refuses the whole paste without a message.
  The mail sets the code alone on its line.
- It keeps a value of its own that React's form reset after an action does not reach; the field clears on its
  form's `reset`, as the input it replaces did.
- With JavaScript off the boxes never fill, so the real input is drawn as a plain field in the token colours, in the
  sans face, with the global focus ring. The library's own fallback hard-coded black and white.
- Forced colours repainted the transparent input's text over the first box. The input opts out of colour forcing;
  the boxes, their borders, the active box's outline and the caret take the system colours.

**The visual form** (`design-reviewer`). Six joined boxes, each 44×44 at every width, outer corners `--jp-r-md`;
digits 20px / 600 with `tabular-nums`; the active box carries the global focus ring's value (2px `--jp-focus`,
offset 2px); while the field is invalid every box's border is `--jp-danger-600`, and the alert is unchanged; the
caret stands still under reduced motion.

**Light only.** `DARK_MODE_ENABLED` is `false`. The boxes sit outside the dark field rule in `globals.css`, so the
day the flag is set they are rendered in dark and graded before that change merges, the error border included.

**Order.** Klas ran this part before #1824 (the copy sweep) on 2026-09-24, while #1742 held the i18n hotspot. This
part changes no string; the hint and its colour tier are #1824's.

#### Amendment 2026-09-25 (11) (#1824, part 2 of epic #1822) — the page copy under DESIGN.md §8

*Decided before code in one form round: `design-reviewer` and `security-auditor`
(`docs/reviews/2026-09-25-1824-form-{design,security}.md`, local-only).* The sentences in D4 and "Page form" that
the sweep changed were corrected in place; this block records why. ADR 0144 superseded the lede and the format
hint for the density question only.

**`/logga-in`.** The lede is one sentence *(struck in Amendment 2026-09-27 (19), on Klas's note)*. "Fortsätt" is neutral on purpose, since four of six mail variants
carry no code, so heading, label and button do not say that the code comes by mail: the case in which DESIGN.md
§8 rule 2 allows a lede (`design-reviewer`). The format hint is gone. A malformed address is answered in the
field error, *"Skriv e-postadressen i rätt format, till exempel namn@exempel.se."*, and an empty field keeps
*"Skriv in din e-postadress."*. The split reads only the typed string (`security-auditor`: it enumerates
nothing).

**The code step.** The resting copy lost its opening sentence and the word "sexsiffrig", which the label says. The
hint is *"Titta även i skräpposten."*, the line change-email's code step carries: without it a mail filtered as
spam costs a code before the page says where to look (`design-reviewer`).

**D4.** Its "30 is the number the copy leads with" was true of the cookie policy and false of the bound string,
which leads with 180 (`security-auditor` on PR #1829), so it is struck. The disclosure lost "Du kan logga ut när du
vill,"; its three bound elements stand.

**Signed.** `security-auditor` signed the shortened `persistence`, `code.resting` and `link.alreadyLoggedIn.body`,
Swedish and English (ADR 0144 Amendment 2026-09-25).

#### Amendment 2026-09-25 (12) — the link landing states the persistence too

*`security-auditor`, PR #1846 panel round 1 (`docs/reviews/2026-09-25-1824-security-auditor.md`, local-only): a
Major on repo state since part 2, routed to its own PR.* The D4 sentence and the "Link landing" bullet above were
corrected in place; this block records why.

**The link landing creates a session.** `consumeLink` sets the session cookie persistent, and D3 never routes a link
to the consent step, so for an existing account who opens the mailed link `/logga-in/lank` is where the session
begins. D4's enumeration named two steps and called the code step "the only step an existing account sees"; D4's
legal-basis point 2 holds the position only if the persistence is stated where the action is taken, which on this
path is the link landing.

**Delivered.** The existing `pages.auth.passwordless.persistence`, directly above the primary on both arms ("Logga in"
and "Fortsätt och logga in"), in the code step's form; no new string. `link-landing-form.test.tsx` pins the placement
on both arms.

## Processing register and DoD 8

In the same PR as 1a, `docs/runbooks/gdpr-processing-register.md` "Behandling: Användarkonto och
autentisering" gets a new `Datafält` bullet — *Inloggningsutmaning (Redis: `auth/challenge/v1/*` and
the address index `auth/challenge-by-address/v1/*`, TTL 15 min; the budget keys
`budget/login-challenge-{mails,codes,cooldown}/v1/*`, TTL their windows): the DataProtector-protected
address, code and link hash; the keys are SHA-256 fingerprints of the address, pseudonymised personal
data (Art. 4(5)); self-expiring, no reaper* — and its own `Retention` row. Each part records only the
keys it creates: the grant keys go in with 1c, the OAuth-state keys with 6a. The
`Sessioner` bullet's "payload carries only non-PII" gains *"this holds for the session record, not the
challenge record"*; a line records that the challenge record is practically unreachable for
Art. 15/17 because it expires within the response time. **Copy follows data, never precedes it:**
"lösenord (hash)" (`content-legal.json:33`) is struck in **5b**; "visningsnamn" leaves the purpose sentence in
**4a's PR B**, with its purpose, and the stored-data sentence in **4b**, with the data (Amendment 2026-09-23 (7)); the
register's "the operation carries a credential (the password)" in **3a**. **No DPIA is required**
(Art. 35(3)(a)–(c) all negative: no systematic evaluation with legal effect, no large-scale special
categories, no public-area monitoring) — recorded here for DoD point 8.

## Consequences

**Positive.** One page, one credential class per action, no password to breach or reset; the
request path never reads the account, which is stronger anti-enumeration than today's
`LoginTimingEqualizer` by construction; consent is recorded (#1484 closes); the persistent-login
basis is written (#1494 closes); OAuth-readiness is real (`AspNetUserLogins`) instead of two dead
columns; the CV stops requiring a name the product never needed.

**Negative, accepted.** Mail becomes a hard dependency of login — accepted by Klas on 2026-09-18
(above). Three OAuth adapters are written and tested by hand (≈ 3 × 150 lines + contract tests)
instead of configured. Two mails and two code entries for an email change. Eighteen PRs instead of
fifteen. A new PII key class in Redis for ≤ 15 min, with the keyring as its confidentiality bound.
The attempt budget is a measured acceptance with seven lapse triggers, one of them spent (6, Amendment (13)), not a permanent property.

## Amendment pointer 2026-10-07 (#1976) — account access generations and atomic Identity writes

ADR 0155 owns the suspension/session model. Login codes and links, OAuth state,
consent/registration grants, inbox proof and address-change proofs preserve the
epoch captured before storage and any original account identity/revision. Fresh
primary-database checks precede protected writes and session issuance; callback
does not rebase an old proof. Genuine v1 proofs have generation zero only for
never-transitioned accounts, except that all v1 pending admin address changes
are unusable and must restart (ADR 0153's amendment of this date). Genuine v1
self-service address challenges or grants without protected request provenance
also require a fresh request, including at revision zero. Unrelated v1 login,
consent and re-authentication retain generation-zero compatibility.

Both address-request paths now use two short account-only transaction scopes,
with every database scope and lock disposed before transport. Accepted mail is
followed by fresh admission of the unchanged original authority and exact
pending record before its activation audit commits. Self-service uses the
server's 22-character challenge id, `User.EmailChangeRequested`, aggregate
`User` and own account as its exact committed witness; protected `q` provenance
retains the original 15-minute lifetime through the grant. Verification checks
activation before code consumption and returns Conflict
`Auth.EmailChangeNotActivated` without spending a code attempt when activation
has not committed. Protected confirmation checks the witness again. A known
rollback or send failure leaves any remaining proof inert; an unknown activation
commit may have committed its witness and permits no automatic replay.

The registrar's Identity row, profile, terms stamp and account-created audit now
commit in one App-owned physical transaction. D3/1c's compensation and orphan
premises describe the retired writer. The D5 address swap still takes the unique
user-name index first, but both user-name and email writes now share the outer
transaction with audit: a failed second write rolls back the first. Provider
linking and inbox proof commit before separate session issuance. An actual
address swap or first inbox proof advances epoch, revision, cutoff and stamps
in that transaction without changing suspension state. A fresh confirmation
hint selects the login lock scope only: an account-only scope refuses a newly
needed first proof instead of upgrading its locks, and the recorder requires
the global lifecycle lock. Flows with no transition retain their original
access proof. After a known transition commit, only the two purpose-specific
internal factories of `CommittedSessionAuthorization` can authorize the exact
new revision/cutoff/address and immutable intended lifetime. Self-service
preserves its session profile; public administrator completion issues no
session. Unknown commit confirms no authorization and issues no session.
Post-commit cleanup removes only revisions below the new one; cleanup failure
does not contradict a known swap success. D5's partial-write model and the
earlier bootstrap/own-deletion boundaries are amended by ADR 0155. Existing
provider risk decisions are unchanged. This pointer records source
synchronization, not a live rollout or a green test verdict.

## Alternatives considered

- **D8 Variant A — aspnet-contrib remote-auth handlers with a proxied callback.** Rejected: the
  handler owns a browser-reachable callback and sets correlation cookies on responses that must reach
  the browser, which ADR 0018's trust model forbids; three new top-level dependencies without a §9.2
  ground. **Variant C — Arctic/oslo or an Auth.js adapter in Next.** Rejected on the dependency rule:
  the client secret and the identity assertion leave the backend, and `IExternalIdentityProvider`
  would have nothing to implement.
- **D1 — a Postgres table for challenge/grant.** Rejected on four grounds: login would need both
  stores up; a reaper, an `expires_at` index and a retention rule for 15-minute data; three atomic
  primitives traded for a hand-built transaction protocol; PII moved from volatile to durable *(false as 1a delivered it; true from Amendment 2026-09-19 (2) on)*.
- **D5 (i) — one code to the new address + notice to the old.** Rejected: a stolen 180-day session
  repoints the recovery vector; detection sold as prevention. **(iii) — re-auth code + today's
  confirmation link.** Rejected on DRY: two inbox-proof mechanisms, #706 moved rather than closed.
- **Design B1 (b) — full uniformity on verify with one sentence naming both causes and both
  remedies.** Not chosen: it would forbid the attempt counter and the pre-burn warning, and the
  disambiguation for the cookie holder leaks nothing (a record is always written).
- **Merging 4a+4b or 5a+5b into one PR each.** Rejected: an irreversible migration must not travel
  with the semantic change it might need to revert.

## Implementation status

Parts, one PR each, all `mvp`, sequence as bound by the CTO (issue numbers from #1732's first
comment):

**0** #1733 this ADR → **0.5** #1734 harness → **1b** #1736 consent seat + migration
(`Persistence`) → **1a** #1735 in four PRs: **1a-prep** #1755 (merged 2026-09-19; Klas's three D10 answers,
the normaliser's one home, `BoundedDispatchChannel/Service<T>`, `StoreUnavailableException`; no behaviour
change) and **1a** challenge/verify/link, store, both dispatchers, mail, dev seam, `IRateBudget`, the
boot-gate change, the edge-scrub pin, the register, then **1a-store** in two (#1773 the
`redis-volatile` compose, then the stores' move onto it; Amendment 2026-09-19 (2)) → **1c** #1737, preceded by the address repair (Amendment 2026-09-21), the open-registration arm (the
new-account code mail and its budget-exhausted mail, `consentRequired` + grant), `complete`,
the three `UserAccountService` gates (#1777; Amendment 2026-09-20), in five PRs → **2** #1738 the single page, 308s, copy, `setSessionCookie(id,
true)` + cookie-policy copy, Playwright → **3a** #1739 re-auth grants, in four PRs (Amendment 2026-09-21 (4)): the address-swap write order (#1790), the purpose-bound challenge substrate (#1793), re-authentication as a grant (PR 3; `/auth/verify` retired), change-email with two codes (PR 4; the mailed link and `/bekrafta-epost` retired) → **3b** #1740 in two PRs, the order binding
(Amendment 2026-09-22 (5)): Mina sidor replaces Inställningar, then re-authentication by code for delete and
change-email →
**4a** #1741 in eight PRs (Amendment 2026-09-22, #1741): A0 the tolerant reader → V1 the preamble cut → DX and DX2
the DOCX line model → A `Resume.FullName` optional, the CV half → B0 the profile read's tolerant reader → B the
account half, after 3b; RP beside them → **4b** #1742 in two PRs (Amendment 2026-09-24 (8)): U the unmap → D the drop
(opens only after all of 4a
is merged and measured live) → **5a** teardown + truth-sync + #734 re-pointed + the manual Identity `bootstrap` procedure (Klas 2026-09-18) → **5b** `password_hash`
nulled, `security_stamp` rotated in the same statement, `Down` an explicit throw (**Klas answered 2026-09-18: yes, before launch; opens only after 5a is merged and measured live on
`dev.jobbliggaren.se`**; #1857, Amendment 2026-09-25 (13)) → **6a** #1744 OAuth spine + Google, in three PRs (Amendment 2026-09-25 (14)): PR 0 #1859 · PR S #1861 · PR G (Amendment 2026-09-26 (15)), activated on the box 2026-09-26 (the readings on #1732, transcribed in Amendment (16)) · **6b** #1745 GitHub, in three PRs (Amendment 2026-09-26 (16)): PR 1 #1882 the code-bound link, inert for GitHub · PR 2 #1883 activatable (Amendment 2026-09-27 (17)) · PR 3 #1888 one click,
by Klas's decision, the code-bound link deleted (Amendment 2026-09-27 (18)), activated on the box 2026-09-27 (the
readings on #1732, transcribed in Amendment (19)) · **6c** #1746 LinkedIn, in two PRs by Klas's answer (Amendment
2026-09-27 (19)) and a follow-up: PR P #1904 the login page per his notes and a quiet continuation hop · PR L #1919
LinkedIn in one click, by Klas's decision, with a deleted account's links erased at the request for every provider
(Amendment 2026-09-28 (20)) · the follow-up #1929: LinkedIn echoes no nonce, so the check and its parameter are deleted
(Amendment 2026-09-29 (21)) · #1926: Google and GitHub ask for the account and permission at every login, LinkedIn cannot be asked, and GitHub's Cancel goes to its first redirect URI (Amendment 2026-10-03 (22)) · #1945: LinkedIn's authorization request goes to its api host, so LinkedIn asks for the account at every login (Amendment 2026-10-03 (23)) · #2229: back to the documented www host, since the api host made every login a fresh LinkedIn sign-in (Amendment 2026-10-25 (24)) →
**6d** #1747 **unblocked and moved into 1b's migration window**: the
columns are measured unused (`ApplicationUser.cs` + its configuration only; `HasConversion<string>`,
so no Postgres enum to clean).

**Migration order (single-owner, CLAUDE.md §6.5):** 1b → 6d → 1c-expand → 4b → 5b. `Persistence` context:
1b, 1c-expand (`DisplayNameNullable`), 4b (`UnmapJobSeekerDisplayName`, then `DropJobSeekerDisplayName`). 4a carries none (Amendment 2026-09-22, #1741). `Identity` context: 6d (two `DropColumn` + `DropIndex
ix_asp_net_users_provider_provider_user_id`; applied on the box through `vps-deploy-stack.md` §3c on 2026-09-25,
16:53:54–59Z, on Klas's GO, read back 1/0/0), 5b (a data migration — `password_hash` is already
nullable; applied on the box through `vps-deploy-stack.md` §3c on 2026-09-26, 06:14:39–46Z, on Klas's GO, read back
1/0/2, both stamps moved on 2 of 2 rows). Exact SQL forms are `db-migration-writer`'s.

The reports: `docs/reviews/2026-09-17-auth-epic-{cto,architect,security,design}.md`, promoted with
this ADR because production decisions point at them.

## Amendment 2026-10-08 — Truthful pending-deletion notices (#1977)

The earlier D2/D3 support-restoration promise had no implemented restore path.
Owner confirmation, post-scheduling login notice, pending-deletion proof outcome,
login email and both published policy locales now describe immediate access
denial, the existing 30-day product grace and subsequent ordinary worker cleanup.
An earliest date is not a completion promise; support answers questions without
offering restoration or cancellation. No authentication credential is issued for
a pending-deletion account and login does not move its deletion stamp.

The privacy notice's published date and `CurrentPrivacyPolicyVersion` advance
together to `2026-10-08`; terms and historical registration stamps remain unchanged.
The notice distinguishes the active database's permanent cleanup from separately
retained backups, without claiming immediate physical erasure of those copies.
ADR 0144's amended row 12 binds the whole new plain/HTML email paragraphs.
This correction changes no grace period, legal basis, restore capability or schema.

## Amendment 2026-10-10 — The login link lands on its own login's return path (#2094)

The "Link landing" bullet above sends every successful link to `/oversikt`, and `consumeLink` said the landing
"never reads the flow cookie". A user sent to the login page by a notification mail's link carries the target in
`next`, and lost it whenever they used the mail's link instead of typing the code.

The press now lands on that `next`. `consumeLink` is a same-site Server Action POST, so it carries the Strict flow
cookie the GET never sees. It uses the flow's `next` only when the flow is in the code phase **and** its
`challengeId` is the challenge the token names (the token's first 16 bytes, `link-token.ts`); any other flow, or
none, lands on `/oversikt` as before. The target passes `safeRedirectPath`, and the flow cookie is cleared as
before. The GET still reads no cookie, the link still carries no `next` of its own, and a link never leads to the
consent step. A link opened in another browser than the one that asked for it has no flow there and lands on
`/oversikt`; the code typed on the code step keeps the target in every case.

Additive amendment.

## Amendment 2026-12-12 — The start is a form post answered by a document (#2397)

**What was measured.** On 2026-12-10 and again on 2026-12-12 the api refused external-login starts with EventId
1027 for real visitors. On the box, counts only, 2026-12-12 20:58Z–21:02Z: the api container's retained log
(11 h 40 min) held 2 474 `Handling StartExternalLoginCommand` lines, up to 597 in one hour, and 8 refusals in the
minute 11:05Z. The start was a `GET` behind a plain link on `/logga-in`, and the web start refused only a request
whose Fetch Metadata said it was not a navigation; a client that sent none was let through. The client's address,
user agent and headers were not measured (the edge logs no non-5xx request).

**Decision** (`senior-cto-advisor`, 2026-12-12, `docs/reviews/2026-12-12-2397-senior-cto-advisor.md`).

- **The row is a native form.** Each active provider row is a `<form method="post">` to
  `/api/auth/oauth/{provider}/start` with one submit button. The post-login path travels in a hidden `next`
  field. No element on the page is a link to a start.
- **The start is a `POST`.** The handler checks `isSameOriginRequest` (ADR 0148's helper) before it reads
  anything and answers 403 without it. It takes a form-urlencoded body of at most 8 KiB and answers 400 to any
  other. `next` is guarded by `safeRedirectPath` and `cookieSafeNext` as before.
- **It answers 200 with the continuation document**, whose refresh and link are the authorization request that
  passed `isAuthorizationRequestFor`. The CSP's `form-action 'self'` is asked about every hop of a form's
  redirect chain, and a 200 ends that chain before the provider; the CSP is unchanged. The state cookie is
  unchanged. The route entry `OAUTH_START_ROUTE` sets `no-store`, `Referrer-Policy: no-referrer` and
  `X-Robots-Tag: noindex`.
- **A `GET` mints nothing**: it answers a 303 to `/logga-in`, or 204 to a prefetch or an embedded request, and
  reaches no api.
- **A failure answers a 303 to `/logga-in` with a notice.** A 503 whose problem title is
  `Auth.ExternalLoginStartsExhausted` shows `externalUnavailable`, which says external login is unavailable for
  the moment and that a code works. A 429 and every other failure keep `externalNotCompleted`: `AuthWrite` is
  shared with `/auth/challenge`, so on a 429 the code login is refused too.
- **The page that carries the form is never served `Referrer-Policy: no-referrer`.** Under that policy a form
  post's `Origin` is `null`, and the start refuses it.

**What does not change.** The api, `ExternalLoginPolicy.StartBudget` and its one subject, and
`security-auditor`'s signature on them (Amendment (17)). A client that posts with a forged `Origin` can still spend the budget; that is the residual Amendment (17) accepts.

**Rejected.** Requiring Fetch Metadata on the `GET` (it rests on an unmeasured property of the client, a headless
browser's own navigation passes it, and it takes external login from browsers that send none); widening
`form-action` to the providers' origins (any hop to an unlisted origin is refused without a message); a Server
Action (its id belongs to one build, ADR 0148); a per-address start budget (it puts the client address into
Application and holds against no second address).

**The harness, per engine, measured 2026-12-12.** `pnpm exec playwright test -c playwright.oauth-strict.config.ts`,
Playwright 1.65.1, Windows 11. chromium 159.0.8154.6 and firefox 159.0 passed all eleven branches, both controls
green. The four new ones: (viii) one form post is answered by the document, the provider receives the state, and
the state cookie reaches the callback; (ix) Back from the provider lands on `/logga-in`, with no second post and
no dialog; (x) with the refresh blocked, the link appears after the hold and reaches the provider; (xi) a link to
the start mints nothing. webkit 27.2 (Playwright's Windows port) failed (ii) and (iv)'s precondition, as in every
earlier reading, and is void for the Strict premise; (viii) passed there without measuring `SameSite`, and
(ix)–(xi) do not rest on it and stand as readings of that port only. The Apple-WebKit residual stays open, and the
start's document is unmeasured there too.

**Owed after the release.** The same counts-only reading, dated, on #2397. A rate that stays at this level means
a client that posts, which goes to `security-auditor`.

## References

- Robert C. Martin, *Clean Architecture* (2017) ch. 7, 11, 13, 22 · *Clean Code* (2008) "Meaningful
  Names" · Hunt/Thomas, *The Pragmatic Programmer* (1999) ch. 7 · Fowler, *Refactoring* 2nd ed
  (2018), Parallel Change
- WP29 WP194 (Opinion 04/2012 on cookie consent exemption) · GDPR Art. 5, 6(1)(b), 7, 12, 13, 24(1),
  25(2), 30, 32, 35, 45, 49 · ePrivacy Art. 5(3) / lagen (2022:482) om elektronisk kommunikation
- CSP Level 3 `form-action` — enforced across redirects (Chromium, Firefox)
- CLAUDE.md §2, §6.5, §9.2, §9.5, §9.6, §11 · AGENTS.md §2.2, §5, §8, §10 · DESIGN.md §§1, 5, 6,
  7, 9, 12
