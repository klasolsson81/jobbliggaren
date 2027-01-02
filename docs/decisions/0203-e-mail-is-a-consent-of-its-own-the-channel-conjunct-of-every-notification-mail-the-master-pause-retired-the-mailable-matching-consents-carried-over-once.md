# ADR 0203 — E-mail is a consent of its own: it is the channel conjunct of every notification mail, the master pause is retired in the same release, the matching consents that could be mailed are carried over once, and a future mail type needs its own consent

**Date:** 2026-12-15
**Superseded by [ADR 0217](./0217-each-notification-mail-is-one-switch-and-one-consent-a-match-mail-gives-the-watch-it-needs-and-the-watch-ends-it.md) (2027-01-02, #1665)**, except what its Amendment 2027-01-02 keeps.
**Status:** Accepted 2026-12-15 (the form decided by `senior-cto-advisor` on 2026-12-14 under CLAUDE.md §9.2 on Klas's words of the same day, the migration's second-run
supplement ruled on 2026-12-15, and Klas's migration GO of 2026-12-15, all quoted under "Klas's decisions, verbatim").
**Deciders:** Klas Olsson (his words of 2026-12-14 on PR #2410; "Ja, GO", 2026-12-15) · `senior-cto-advisor`, "the CTO" below (decision-maker under §9.2; the ruling D1–D15, T1–T13,
M1–M8 and the binding in-block list, `docs/reviews/2026-12-14-2413-form-cto.md`; and the supplement on the migration's second run, `docs/reviews/2026-12-15-2413-mapsql-second-run-cto.md`)
· `security-auditor` (the form round: the signed texts and the conditions E1–E15, with her additions of 2026-12-15, `…-form-security-auditor.md`; and her answer on the second run,
`…-mapsql-second-run-security-auditor.md`) · `design-reviewer` (the page form, states 1–7, findings 1–16 and the renders R1–R20, `…-form-design-reviewer.md`) · `dotnet-architect`
(F-K1–F-K4, F-V1–F-V9, N-1–N-4, `…-form-dotnet-architect.md`) · `db-migration-writer` (findings 1–3 on the migration, `docs/reviews/2026-12-15-2413-db-migration-writer.md`).
**Amended by [ADR 0208](./0208-withdrawing-the-background-match-consent-deletes-the-stored-matches-and-a-new-grant-refills-seven-days-without-mailing-an-ad-twice.md) (2026-12-23, #2138):** for the background-match consent, a new grant after a withdrawal stamps `NotificationConsentAt` anew (rule 3 of its stamps). The other two consents keep their first stamp.
**Amended by its own Amendment 2026-12-24 (#1665):** D7's block [3], states 1, 3, 4 and 7, the pin P and the status line. With e-mail off, a consent that is on is a line with its own button, not a switch.
**Amended by its own Amendment 2026-12-26 (#1665):** D9 (ii) is used, and a new grant of the e-mail consent may also write the choice of Good matches.
**Amended by its own Amendment 2026-12-26 (b) (#1665):** D7: the report is one switch, and its contents and cadence show under it.
**Amended by its own Amendment 2026-12-26 (c) (#1665):** the same for the choice of Top matches in the report.
**Amends:** ADR 0164, per the part-by-part table in "Amendments to other ADRs" (D1 for mail, D3, D5, D6, D8's texts, D10, and the Negative section; D2, D4, D7 and D9 stand) ·
ADR 0161's Amendment 2026-10-11 (#2107), whose gate sentence is no longer true · ADR 0144 Decision 4: rows 7 and 14 as now signed and a new row 21 · ADR 0080 Beslut 5 (local-only;
the amendment text is in this ADR, D10) · ADR 0199 D12, the page-form statements this change replaces. Each stays as the record, carries one header line that points here and gets
one dated section at its end (ADR 0080 gets its pointer in the main copy only).
**Related:** [#2413](https://github.com/klasolsson81/jobbliggaren/issues/2413) (this decision ships under it) · #2404 (the welcome guide, which renders the e-mail consent's text from
one key, D8) · #2402 (the e-mail page this change rebuilds, ADR 0199) · #1662 (the notification epic) · #1664 and #1665 (the senders still to come, D9) · ADR 0047 (one control per
meaning) · ADR 0087 D5 (rows 7 and 8 are separate purposes) · ADR 0120 · ADR 0130 (the schema gate) · ADR 0146 (D3, Amendment R1) · ADR 0148 (stale pages) · ADR 0154 (every merge is
a deploy) · CLAUDE.md §9.2, §9.6, §6.5
**Measured against:** the worktree `C:/tmp/jbl-email-consent` (branch `feat/email-consent-of-its-own`, base `b41c9f980`, uncommitted), read on 2026-12-15; the form-round reports, read on
`bb1e8e325`. The signed strings below were compared with the delivered `messages/{sv,en}/settings.json` and `content-legal.json` on 2026-12-15 and are equal. The box figures are
aggregates, dated where they stand, and are re-read at merge (D3, "Counts").

> **Provenance.** Written by `adr-keeper` for the driving session from the CTO's ruling and supplement, the form-round reports, the migration review and the delivered code in the
> worktree (CLAUDE.md §9.2, §13); it adds no decision of its own. The decisions are the CTO's and Klas's, the conditions E1–E15 and the signed texts are `security-auditor`'s, the
> page form and findings 1–16 are `design-reviewer`'s, the names F-K/F-V/N are `dotnet-architect`'s. The reports are local files. The brief and the four form reports are **not**
> promoted (CTO D10): the brief and `security-auditor`'s section 4 hold a line that describes a single account's settings, and the repository is public (CLAUDE.md §9.2 (c)); what
> Klas must be able to read on GitHub, the signed texts and the dated aggregates, is in this ADR. The number 0203 is outside the ignored 0071–0199 range, so the ADR is tracked
> without `git add -f`.

---

## Context

ADR 0164 (2026-10-11) put the e-mail of notices **inside** the background-match consent, row 7: that consent's text names mail ("… och mejlar dig toppmatchningar direkt …"), and
the switches that decide which mail is sent, a master pause (`NotificationMailOffAt`, `null` is on) and one pause per mail type, were "delivery choices inside the consents, never a
consent or a withdrawal". Row 8, mail about new ads from followed companies, has been a purpose of its own since ADR 0087 D5. ADR 0199 (#2402, 2026-12-15) made the page that holds
them "E-postnotiser" and labelled the master "Få e-postnotiser".

On 2026-12-14 Klas saw the render of PR #2410 (#2404), a welcome-guide step that asks about matching and e-mail together, and answered: "Nej, e-post ska bli eget samtycke" and
"matchning och epost är 2 skilda saker!". That rejects the guide's variant 4 and settles the model: matching and e-mail are two things, each with its own consent, its own text, its
own evidence and its own withdrawal.

A pause is not a consent. It is on by default, it stamps no grant and no withdrawal, and it cannot be the control for a processing whose basis is Art. 6(1)(a): the consent must be
given by an act, default off, with the moment recorded (Art. 7(1)), and withdrawn as easily (Art. 7(3)). So the master cannot be relabelled into the consent. The consent needs its own
keys and its own text, the accounts that can be mailed today must keep being mailed, and every notification mail must obey the new consent, now and for the senders still to come.

Four things in the codebase and on the box shaped the form:

- **The mail is one gate.** Every sender's due set, check before the claim and fence after it goes through `NotificationMailGate` (ADR 0164 D3, ADR 0161 D4), so a channel conjunct
  added there reaches every sender, including #1664 and #1665, without a sender being edited.
- **The accounts that can be mailed today** gave their row-7 consent under a text that named mail. `security-auditor` measured it in git: row 7's text said "visar notiser i appen" at
  `f716b72aa` (2026-06-24), named "skickar notiser via e-post" from `987793f86` (2026-06-24T22:15:59Z), and every variant since (2026-09-27, 2026-10-11) names mail. Her precondition,
  that no carried account's first grant is earlier than 2026-06-26, read 0 on 2026-12-14 23:04Z (counts only).
- **The release is one unit.** The migration runs while the api, the worker and the web are down (`docs/runbooks/vps-deploy-stack.md` §3a, the schema gate), the three are released
  together, ADR 0148 means a stale page never executes a stale Server Action, and the API is reached only through Next. Old and new code never run against the same data except in a
  rollback, which D5 forbids.
- **A consent write can meet a 429.** `POST /api/v1/me/jobs/seen` fires on its own on the `me-write` policy (`MeJobsEndpoints.cs:42-52`, measured), so a session on `/jobb` could
  give a withdrawal a 429, which `RateLimitingOptions` forbids for an Art. 7(3) route.

## Decision

### D1 — The model: form C, and no Contract PR

**Form C = "S4-beside" + "S2".** The e-mail consent is a **channel conjunct on every notification mail**; row 8 stays its own purpose consent and is conjoined in
`NotificationMail.FollowedCompany`; row 7 stays the conjunct on the match mails (Toppmatch and summary); and the e-mail consent takes the master's place on the page. The mail a user
can get is therefore: the e-mail consent ∧ the purpose consent of that mail ∧ the type's own pause.

**The master pause is retired completely in this PR, and there is no Contract PR.** Removed here: `AllMailOn` from the gate, the master control, `updateNotificationMailAction` and its
`lib/api` function, `PUT /api/v1/me/notification-mail`, `SetNotificationMailCommand` and its handler, `JobSeeker.SetNotificationMail`, the DTO's `NotificationMailEnabled` (API and web)
and the CLR property `Preferences.NotificationMailOffAt`. The snapshot change rides the migration of D3.

*Grounds.* One control per meaning (ADR 0047 point 2; Martin 2017, ch. 7): the master existed only because mail lived inside row 7, and two switches with one effect drift apart.
Klas's words separate two concepts, and the model carries exactly two (Evans 2003, ubiquitous language). Under "S4-beside" #1664 and #1665 inherit the e-mail conjunct by
construction. ParallelChange (Fowler) exists for old and new code running together against the same data, and the context above shows that case does not arise; a Contract PR would
cost a second migration and GO, a second release and panel, and a dead route and a dead jsonb key in between, a key whose name invites reuse. A deleted route also fails loudly: a
stray caller gets a 404 and never a silent grant.

`dotnet-architect` and `security-auditor` wrote "Expand now, Contract later" as the timing of the form she signs; she signs
only "S4-beside" + "S2" and grades the timing in the build panel. The CTO's ruling is that contracting now is a strict superset of her F-V8 condition and removes the key her own
reasoning calls incoherent to keep alive. If she grades the timing Blocker or Major, that grade is hers and is carried verbatim into the PR.

### D2 — The keys, the spec, the gate and the names

**Four keys on `Preferences`, appended last (after #2402's two):** `NotificationMailConsentEnabled` (`bool`, default `false`), `NotificationMailConsentAt`,
`NotificationMailConsentWithdrawnAt` and `NotificationMailConsentCarriedOverAt`. Zero DDL: they live in `job_seekers.preferences` (D3). The record's docblock adds `NotificationMailOffAt`
to the three retired key names (`EmailNotifications`, `WeeklySummary`) with "never reuse any of these: a row restored from an older backup may still carry them".

| Item | Name |
|---|---|
| Spec | `NotificationConsent.NotificationMail` = `NotificationMailConsentEnabled ∧ NotificationMailConsentWithdrawnAt == null` |
| Gate conjunct | a private static `MailConsent` in `NotificationMailGate`, **by reference** to that spec; it replaces `AllMailOn` in both `Apply` and `IsSatisfiedBy`; the constructor `internal NotificationMailGate(consent, mailTypeOn)` is unchanged |
| Route | `PUT /api/v1/me/notification-mail-consent` |
| Command | `UpdateNotificationMailConsentCommand([property: JsonRequired] bool Enabled)`, the interfaces and pipeline of `UpdateNotificationConsentCommand` |
| Mutator | `JobSeeker.UpdateNotificationMailConsent(enabled, clock)` |
| Event | EventType `JobSeeker.NotificationMailConsentUpdated`, payload `{"enabled":bool}` (the act as requested, so a grant after a withdrawal is still shown) |
| DTO, action, messages | `NotificationMailConsentEnabled` (web zod `.default(false)`); `updateNotificationMailConsentAction`; `settings.notificationMailConsent.*` |
| Rate limit | `consent-write` (D4) |

**Rules this ADR states.**

1. **Evidence is read by equality, never by prefix.** `JobSeeker.NotificationMailConsentUpdated` and the historical `JobSeeker.NotificationMailUpdated` both start with
   `JobSeeker.NotificationMail`. The old rows record a **pause, never consent evidence**; a query that matches the prefix reads a pause as a grant.
2. **The mutator writes only the e-mail triple** (`Enabled`, `At`, `WithdrawnAt`). It never touches row 7 or row 8, a type value, the cadence or a bell key, and rows 7 and 8 never
   touch the e-mail triple (E4). It never writes `CarriedOverAt`.
3. **The first grant sets `ConsentAt` once and never overwrites it; a withdrawal is stamped only when the consent was on; a re-grant clears the withdrawal stamp.** The three consent
   mutators (`UpdateNotificationConsent`, `UpdateFollowedCompanyNotificationConsent` and this one) share one private `ConsentStamps` helper (the rule of three, Fowler 2018; N-2); the
   existing row 7 and row 8 domain tests pass unchanged.
4. **`ConsentAt` is never null and never `now()` for a carried row** (D3).
5. **The spec is never negated and no second inline predicate exists** (E2; F-V5): every sender reads the consent through the gate.
6. **No default-on and no derived read.** A row carrying `"EmailNotifications": true` and none of the four keys reads no e-mail consent, in memory and in the gate's SQL (F-K1, F-K2;
   test T6). The `NotificationMailConsent*` prefix, not `EmailNotification*`, is what closes the name trap.

*Rejected.* `security-auditor`'s earlier `UpdateEmailNotificationConsentCommand` and `EmailNotificationConsentUpdated`, which she withdrew herself: the `EmailNotification*` stem is the
F-K2 trap.

### D3 — Existing users: the carry-over, in one migration and three statements

**Migration `20261215075944_AddNotificationMailConsentAndRetireMailPause`**: zero DDL (the snapshot gains the four properties and loses `NotificationMailOffAt`), one `internal const
string MapSql` data step in a `DO` block, in the migration's own transaction, in this order. `Down` is a commented no-op: a purged stamp cannot be restored, and the way back is D5.

**(1) Carry.** For every row matching `CarryPredicate` (its own constant, so a counts-only read quotes the same text):

```sql
deleted_at IS NULL
AND (preferences->>'BackgroundMatchNotificationsEnabled')::boolean IS TRUE
AND preferences->>'NotificationConsentWithdrawnAt' IS NULL
AND preferences->>'NotificationMailOffAt' IS NULL
AND preferences->>'NotificationConsentAt' IS NOT NULL
AND NOT preferences ? 'NotificationMailConsentEnabled'
```

set `NotificationMailConsentEnabled` = `true`; `NotificationMailConsentAt` = the row's own `NotificationConsentAt`, **the same JSON value** (never null, never `now()`);
`NotificationMailConsentCarriedOverAt` = the migration transaction's `now()` written as UTC with an explicit `+00:00` (the shape the owned-JSON reader parses back to a
`DateTimeOffset`; a stamp without an offset would be read as local time). **No withdrawal stamp is written anywhere.** Row 7, row 8, the type pauses and the cadence are untouched.
The last conjunct is what keeps a withdrawal made after the carry from being granted again.

**(2) Hold back.** A row whose `NotificationMailOffAt` is set and that has no `NotificationMailConsentEnabled` gets `"NotificationMailConsentEnabled": false`, with no timestamp. A
missing key and an explicit `false` read alike, and "never granted" is the state those accounts already have. It exists for statement (3) and for a re-run: the pause is the one thing
the carry predicate reads that the purge erases, so without this key a second run would find a paused account looking like one that never had a pause, and carry it. That would be an
account gaining mail it never consented to, and with the hold-back **a second run changes nothing**. (Chosen by the CTO's supplement of 2026-12-15, option (a); `security-auditor` signed
(a) and (c) and refused (b), (d) and (e) as Major. Klas's GO covers it: it adds no key and no DDL and leaves the predicate unchanged.)

**(3) Purge.** `NotificationMailOffAt` is removed from every row that has the key, soft-deleted rows included. It runs last because the first two read the key. Rows written since
`AddNotificationMailPauses` carry the key as a JSON `null` when nothing was paused, so "purged N" counts the rows that **carried the key**, not the paused ones.

The `DO` block ends with one `RAISE NOTICE` naming the three counts. The purge serves Art. 5(1)(c) and (e): the pause stamp has no purpose after retirement, a backup keeps it for a
restore, and the purge makes the name-reuse trap impossible rather than unlikely.

**`CarriedOverAt` says, on the row itself, that the consent is derived** (Art. 5(1)(d); EDPB ¶108). Only `MapSql` writes it (an architecture pin, F-V3), it is never cleared or
rewritten, and it never appears in the DTO. Every e-mail `ConsentAt` earlier than the release's time is therefore a carried row-7 consent whose text is row 7's text at the grant (E10).

**Counts.** Aggregates only, dated, from a `BEGIN READ ONLY` read with the predicate text above; no line describes one account's settings.

> Carried over 4, held back 1, not carried over 154, of 158 accounts (read 2026-12-15 09:01Z, counts only). The required zeros at that read: `security-auditor`'s precondition
> (no carried account's first grant before 2026-06-26) 0; row 7 held with the master on and no `NotificationConsentAt` 0; row 8 held with the master on outside the carry set 0;
> rows carrying the retired keys `EmailNotifications` or `WeeklySummary` 0. The form round's reads of 2026-12-14 (22:33Z and 23:04Z) gave the same figures.

The line has the form the CTO fixed, "carried over N, held back H, not carried over M (read <date/time>Z, counts only)". The figures are re-counted on the merge day (M3); a figure
in this file that is not from the merge day is not evidence of the merge-day state.

**A known loss, accepted only on measured zeros** (`db-migration-writer`, finding 2). The old-gate-equals-new-gate rule per account (E5, before ⇔ after) cannot hold for two kinds
of account the predicate does not carry: a row-7 holder with a null `NotificationConsentAt`, and an account that holds row 8 with the master on and does not hold row 7. For each,
mail the old gate allowed stops (the safe direction; `before ⇒ after` is E5's Major, `after ⇒ before` its Blocker). The carry is signed only because M3 measures both sets at zero:
"carry-set rows with a null `NotificationConsentAt`" and "row 8 holds ∧ master on ∧ outside the carry predicate". **If either is not 0 at merge, it is a STOPP to `security-auditor`**;
her mapping was signed against those zeros.

*Rejected.* **No carry-over** (it stops mail that was validly consented under a text that named mail; Art. 7(1) is met by the row's own act). **A derived read** of the e-mail consent
from row 7 (F-K1, Blocker: a withdrawal could be re-derived from row 7, Art. 7(3)). **A Worker job or a lazy mapping** (F-K3, Major: a new-API write defeats its key guard and it can
re-run after a rollback). **Gating the carry on "some row still has the key"** (a hidden whole-table inference). **Purging later** (a re-run could then carry a paused account).

### D4 — The bucket: `consent-write`

An own bucket, per `sub`, anonymous `NoLimiter` (an unauthenticated call is a 401 before the endpoint). **TokenBucket: 20 tokens, `WindowSeconds` 60, `SegmentsPerWindow` 20, so one
token back every 3 seconds, `QueueLimit` 0.** `RateLimitingExtensions.ConsentWritePolicy = "consent-write"`, options `ConsentWrite`. It carries exactly three routes: row 7
(`/background-match-notification-consent`), row 8 (`/followed-company-notification-consent`) and `/notification-mail-consent`, moved off `me-write`; the type switches and the
cadence stay on `me-write`.

*Derivation* (in the `RateLimitingOptions.cs` docblock; derived, not measured). Burst from demand: a sweep is 3 controls × on/off = 6, twice a sweep is 12, rounded to 20 for #2404's
guide chain, because the error costs are asymmetric: a 429 on a withdrawal is an Art. 7(3) failure, a surplus token costs one keyed UPDATE and one audit INSERT. Sustained rate 20 per
minute. **Recompute when:** a fourth consent route is added; a write fans out; a guide chain is longer than 20 writes; a client sends a consent write on anything but a deliberate act.

*Why a bucket on its own.* The `jobs/seen` finding above is the measured reason. Moving only that route is rejected (the next automatic write lands in `me-write` unasked), and
parity with `me-write` plus a named residual is refused by `security-auditor` because the risk is measured.

`security-auditor`'s form report wrote a **FixedWindow 20 per 60 s**. The CTO chose a TokenBucket inside her bound: the
sustained rate is the same; the maximum burst is tighter (a fixed window allows up to 40 across a window boundary); recovery after exhaustion is 3 s instead of up to 60 s, which
serves "a withdrawal never meets a 429" better; and it matches the house's per-user bucket pattern and #2402's `notification-feed-settings`. She verifies the numbers (**BLOCKING**, by
the file's convention). If she holds the FixedWindow it is a two-line change, closed by her own measurement.

### D5 — Rollback across the migration is a roll-forward or a restore, never an older image against this data

**The mechanism is the existing ADR 0130 schema gate, held closed.** An image from before this migration (call the migration X) has a migrate tool that refuses a database carrying X
(exit 3), unless `MIGRATE_ALLOW_SCHEMA_AHEAD` names the exact ID set. On that refusal the api, the worker and the web stay Created and are never started
(`service_completed_successfully`), so **every mail sender stays stopped** until the roll-forward. A rollback across X therefore has two forms: (1) roll forward, or (2) restore the
pre-X backup. **Never (3): `MIGRATE_ALLOW_SCHEMA_AHEAD` must never name an ID set that contains X.** No new settable switch exists: the default is the safe state, and it can only be
made wrong by a deliberate `.env` edit, which already needs Klas's GO (CLAUDE.md §9.2); the GO on the act of rolling back is that one, and nothing is asked now.

**Why no stronger code mechanism exists.** The refusal is made by the *old* image's migrate tool, which cannot learn about X; the prohibition on overriding the gate is the only lever.

*Rejected.* Stopping the worker by hand (not durable: the hourly reconcile runs `up -d`; it also stops the 04:00 hard delete under Art. 17 and every other job). Switching
`Email:Provider` (it stops login codes). A new mail-stop switch (a new settable failure mode, which `security-auditor` excluded). The stamp route and the mirror (she dropped both: the
old master could start match mail from a control without a consent text, ADR 0164 V10).

**Residuals, named.** The box runs compose v5.4.0, which is not measured; the mechanism was measured on v2.40.3 and, across X, on v5.8.1 (M4). And a rollback across X is a **full
outage** of the site until the roll-forward or the restore.

**Measured (M4).** On 2026-12-15, on an isolated compose project (its own `-p` name, no published ports, a throwaway database, never the shared dev stack on port 5435) and local
Docker Compose v5.8.1, with X applied the pre-X migrate image (main at `b41c9f980`) exited 3, and the api, the worker and the web (stand-ins with the deploy file's gates) stayed
Created and were never started. The runbook row is "After a rollback across `AddNotificationMailConsentAndRetireMailPause`" in `docs/runbooks/vps-deploy-stack.md` §3a.

### D6 — Re-grant, recorded as fact

Saved type values and the cadence are **kept** when the e-mail consent is withdrawn and granted again (E4; design state 7: no reset). The Pending backlog is mailed while the consent
holds, with **no bound**: a Toppmatch is bounded by W = 24 h (ADR 0161 D6), and a Strong match and a follow mail carry none (ADR 0164 D7, extended to the e-mail consent). The signed
text promises no age, so no bound is required (N-4 does not arise). A bound would be a product choice nobody has made. The R1 window of ADR 0146's Amendment is **named, not closed**.

*Declined on the merits (N-1).* Moving the Toppmatch fence after `GetEmailAsync` would read the address of a recipient the fence is about to close, which is Art. 5(1)(c); the gain is
one round trip off a window ADR 0146's R1 already accepts.

### D7 — The page: the e-mail consent first, and a switch never unmounts on its own change

`/mina-sidor/notiser` keeps its route and its name "E-postnotiser" (ADR 0199 D12). This form is `design-reviewer`'s, adopted as binding by the CTO, and it supersedes ADR 0164 D6 and
ADR 0199's page form (where they differ) and #2402's `notifications-section.tsx:152` predicate. With E = the e-mail consent (the client's optimistic value), M = row 7 (read at page
load, never written here) and P = a pin (below):

1. **[1] "Få e-postnotiser", always shown.** Semibold, first, with the signed text (D8) visible without a click and in `aria-describedby`, on and off. Never hidden, locked or
   conditioned by another control; only its own pending write holds it.
2. **[2] Matchningar** (h3): the Toppmatch mail, the summary mail and the passive line "Du stänger av matchningen under Matchning.", when E ∧ M.
3. **[3] Företag du följer** (h3): row 8, when E ∨ P, with the status line "Skickas inte medan e-postnotiser är av." (in `aria-describedby` after the text) while E is off.
4. **[4] Hur ofta**: the cadence, when E ∧ ((M ∧ Sammanfattning) ∨ row 8).

States 1–7 are the form's: (1) E off, M off, row 8 off: only [1]; the page is not empty, it carries one choice with its terms. (2) E off, M on: the same, and nothing about matching
renders. (3) E off, row 8 on: [1] and [3] with the status line; nothing is mailed. (4) E on, M off: [1], [3] and, when row 8 is on, [4] with the follow variant of the hint; no line about
matching (an invitation outside the consent's home, ADR 0080 Beslut 5). (5) E on, M on: all four. (6) Switching E on mounts [2] to [4] after [1], optimistically; focus stays on [1], and a
rejected write puts [1] back, unmounts them and shows the error under [1]. (7) Switching E off unmounts [2], [4] and a row 8 that is off; a row 8 that is on stays, with the status line;
types, cadence and row 8 keep their values.

**The rule, stated:** **a switch never unmounts on its own change.** Hiding means unmounting, never `opacity`, `visibility`, `aria-hidden` or zero height; DOM order is visual order; an
h3 renders only with its content; focus never lands on `<body>`, after a reveal, after a rejected reveal with focus inside, or after E is turned off. There is **no second e-mail
control**: no pause of all mail, no "pausa", no "Stäng av allt". When E is on and M is off there is no line about matching, and Matchning carries no line about e-mail.

**The pin P** is set to row 8's value at page load and each time E changes, and row 8's own change never clears it. It exists so that withdrawing row 8 (an Art. 7(3) act) with E
off does not unmount the switch under focus. `pending` replaces `disabled` while a write is in flight (`SwitchUnit` `pending={write.saving}`, `Segment pending`), so a reveal never
sends focus through `<body>`; the #1391 focus keeper stays for the unmount path. The skeleton is `notiser: 2`. The cadence hint is an ICU `{matching, select, on {…} other {…}}`.
`notLoggedIn` reads "Du är inte inloggad längre. Logga in och försök igen." in the three consent namespaces.

*Recorded as built:*

- **Block [3] renders on E ∨ row 8's current value ∨ P**, where the form says E ∨ P. A consent that is on is therefore never hidden if row 8's withdrawal is refused after E went off.
- **The passive line sits after the two match switches**, inside the Matchningar group, as the form's diagram draws it. In #2402's merged tree it stood under the h3 before the
  switches, so it moved against that base; the stylesheet rule changed with it.

*Finding 16* (the dark `ToggleRow`'s contrast, behind `DARK_MODE_ENABLED = false`) is measured in M5's forced-dark pass. If confirmed, and no issue exists, **one** defect issue is
filed with `area:frontend`, `P3`, `FE` and no `mvp`; it is not part of this PR (a shared primitive's dark tokens are a design-token change-reason).

### D8 — The signed texts, and the policy

All texts are `security-auditor`'s signatures, given word for word in the form round; the strings are those in `messages/{sv,en}/settings.json` and `content-legal.json`.

**One key per text per surface** (E8, Major): the e-mail consent's text lives in `settings.notificationMailConsent.toggleDescription`, and #2404's guide renders that same key. A copy
in the guide's own namespace is E8 Major. The label is "Få e-postnotiser" / "Get email notifications" and may change without a new signature while the element set (a)–(f) holds.

**The e-mail consent** (ADR 0144 row 21; elements: (a) the act is a consent, (b) which grades and when, "direkt" and never a number (ADR 0120), strong matches in a summary and Good
never mailed, (c) the matching condition in state form, (d) the follow mail in state form, (e) the delivery choice, (f) withdrawal at any time):

- sv: "Slår du på det samtycker du till att vi mejlar dig toppmatchningar direkt och starka matchningar i en sammanfattning när matchningen är på, och nya annonser från företag du följer om du har valt det. Vilka mejl du får väljer du själv. Du kan stänga av det när som helst."
- en: "Turning this on means you consent to us emailing you top matches right away and strong matches in a summary while matching is on, and new ads from companies you follow if you have chosen that. You choose which emails you get. You can turn this off at any time."

The text promises no mail, gives no time, does not mention the matching consent and never names a type switch in action form. It is true on the page and in the guide, in every state.

**Row 7, narrowed to matching only** (label unchanged, "Matcha nya annonser åt mig"; elements (a) consent, (b) the processing, (c) the output and where, (d) withdrawal; no mail word,
because two texts claiming one scope would breach Art. 7(1) and 12(1)):

- sv: "Slår du på det samtycker du till att vi matchar nya annonser mot din profil och visar matchningarna i appen. Du kan stänga av det när som helst."
- en: "Turning this on means you consent to us matching new job ads against your profile and showing the matches in the app. You can turn this off at any time."

No fresh consent is needed for the narrowing: EDPB Guidelines 05/2020 ¶58 asks for one when the *purpose* changes, and here we stop using part of a consent that was given (¶57); the
mail part moves to the e-mail consent on the same evidence (D3).

**The mails (ADR 0144 row 14).** The mails exist in Swedish only, so the English versions are not binding until an English template exists. The quotation marks are ” (U+201D), in
the text part and the HTML part; the HTML part leaves out "i dina inställningar", ends the sentence at the colon and carries the link "Ändra dina inställningar" after it. Matching is in action form ("du har
slagit på"), the e-mail consent and the type in state form ("är på"), because the carried accounts never touched the switch themselves.

- Toppmatch: "Du får detta för att du har slagit på matchningen och för att både e-postnotiser och ”Toppmatchningar via e-post” är på. Du kan stänga av mejlen i dina inställningar:"
- Sammanfattning: "Du får detta för att du har slagit på matchningen och för att både e-postnotiser och ”Sammanfattning via e-post” är på. Du kan ändra hur ofta du får den, eller stänga av den, i dina inställningar:"
- Följe: "Du får detta för att du har slagit på ”Nya annonser via e-post” för företag du följer och för att e-postnotiser är på. Du kan ändra hur ofta du får dem, eller stänga av dem helt, i dina inställningar:"

The link is `{BaseUrl}/mina-sidor/notiser`: it needs a sign-in, which the proxy carries through `?next=`, and withdrawal from the mail is a click, a sign-in and a click in the surface
where the consent was given. That is enough under Art. 7(3) and EDPB ¶113–114; there is no `List-Unsubscribe`, and a one-click unsubscribe without a sign-in (RFC 8058) would be a new
write path that goes to her first. The texts are in state form, so they stay true whether or not grading yields a Strong match (the grade ladder admits it, `MatchGradeCalculator.cs:78`,
`:184` and `BackgroundMatchingJob.cs:279`; none among the 2 429 match rows read 2026-12-14, a fact about the distribution and not a defect).

**The privacy policy** (§6 paragraphs 1 and 3 and §10, sv and en). The terms are unchanged (measured: no text about notices or consent); any change to the terms is a STOPP to Klas
(E13). `TermsAcceptance.CurrentPrivacyPolicyVersion` and the policy's displayed `updated` are the merge date, 2026-12-15, changed together; if another PR changes policy text on
the merge date, this PR is dated and merged the next day. No individual notice to existing users is needed: nothing anyone receives changes, and the policy and its transfer sentence
suffice (Art. 12, 13).

- §6 st. 1, sv: "Om du vill kan du slå på tre saker, var för sig: matchning av nya annonser mot din profil, e-postnotiser och, som ett eget val under e-postnotiser, mejl om nya annonser från företag du följer. Behandlingen i det här avsnittet sker bara för det du själv aktivt slår på. Den rättsliga grunden är ditt samtycke (artikel 6.1 a). Alla tre är avstängda som standard. Slår du på något av dem sparar vi en uppgift om att och när du lämnade ditt samtycke till just det, så att vi kan visa att behandlingen är laglig. Matchningarna visas i appen. Med e-postnotiser mejlar vi dig toppmatchningar direkt och starka matchningar i en sammanfattning när matchningen är på, och nya annonser från företag du följer om du har valt det. Gav du samtycke till matchning innan e-postnotiser blev ett eget val, omfattade det samtycket redan mejlen, och därför är e-postnotiser på för dig om du inte hade stängt av dem. Nya annonser från företag du följer och från dina branschbevakningar visas i appen utan samtycke, eftersom det ingår i tjänsten. Det beskrivs i avsnittet Konto, profil och ansökningar."
- §6 st. 1, en: "If you want, you can turn on three things, each on its own: matching of new job ads against your profile, email notifications and, as a separate choice under email notifications, emails about new ads from companies you follow. The processing in this section only takes place for what you actively turn on yourself. The legal basis is your consent (Article 6(1)(a)). All three are off by default. If you turn any of them on, we store a record that you gave your consent to it and when, so that we can demonstrate that the processing is lawful. Matches are shown in the app. With email notifications, we email you top matches right away and strong matches in a summary while matching is on, and new ads from companies you follow if you have chosen that. If you consented to matching before email notifications became a choice of their own, that consent already covered the emails, so email notifications are on for you unless you had turned them off. New ads from companies you follow and from your industry watches are shown in the app without consent, because that is part of the service. This is described in the section Account, profile and applications."
- §6 st. 3, sv: "Du kan när som helst återkalla ett samtycke genom att stänga av det i dina inställningar. Återkallar du samtycket till matchning slutar vi att i bakgrunden matcha nya annonser mot din profil, och då mejlar vi dig inte heller några matchningar. Stänger du av e-postnotiser slutar vi mejla dig både matchningar och nya annonser från företag du följer, men matchningen fortsätter i appen om du har den på. Återkallar du samtycket till mejl om företag du följer slutar vi mejla dem till dig. Så länge det samtycket gäller och du har valt Endast annonser som matchar min profil för ett företag, jämför vi företagets nya annonser med din profil när mejlet skapas, även om du har återkallat samtycket till matchning. Stänger du bara av mejlen om toppmatchningar eller sammanfattningen slutar vi skicka just de mejlen, men dina samtycken står kvar. Att du återkallar ett samtycke påverkar inte att behandlingen var laglig innan du återkallade det."
- §6 st. 3, en: "You can withdraw a consent at any time by turning it off in your settings. If you withdraw your consent to matching, we stop matching new job ads against your profile in the background, and we then email you no matches either. If you turn off email notifications, we stop emailing you both matches and new ads from companies you follow, but matching continues in the app if you have it on. If you withdraw your consent to emails about companies you follow, we stop emailing them to you. As long as that consent applies and you have chosen Only ads that match my profile for a company, we compare the company's new ads with your profile when the email is created, even if you have withdrawn your consent to matching. If you only turn off the emails about top matches or the summary, we stop sending those emails, but your consents remain. Withdrawing a consent does not affect the lawfulness of the processing before you withdrew it."
- §10, sv: "Återkalla samtycke. Där behandlingen grundas på ditt samtycke kan du återkalla samtycket när som helst, utan att det påverkar lagligheten av behandlingen dessförinnan. Samtycket till matchning, samtycket till e-postnotiser och samtycket till mejl om företag du följer återkallar du genom att stänga av dem i dina inställningar. Har du skickat med teknisk information i en feedback kontaktar du oss på e-postadressen ovan, så raderar vi den."
- §10, en: "Withdraw consent. Where the processing is based on your consent, you can withdraw your consent at any time, without it affecting the lawfulness of the processing carried out beforehand. You withdraw your consent to matching, your consent to email notifications and your consent to emails about companies you follow by turning them off in your settings. If you have included technical information with feedback, contact us at the email address above and we will delete it."

The local processing register in the main copy names the e-mail consent's keys and stamps in the same session (E13, Minor if missing).

### D9 — Future notification mail

**Every mail gate is built on `NotificationMailGate`, so it inherits the e-mail conjunct and cannot opt out** (Martin 2017, ch. 8: a new sender extends the gate and never edits the
channel rule). A mail type that the e-mail consent's text **does not name, in the version in force at the account's grant**, needs one of two forms before it can be sent:

- **(i) Its own purpose consent**: its own switch, its own bound text, off by default, its own triple, like row 8. This is **required for a new purpose**; a Branschbevakning mail is
  such a purpose, since the in-app surfaces rest on Art. 6(1)(b) and the policy says "Vi mejlar inte om branschbevakningar".
- **(ii) An opt-in type switch**: a `bool`, default `false`, **never "null means on"**, plus an updated e-mail consent text and evidence (an event and the text version). Allowed only for
  a type with the **same purpose** as a mail already named.

A pause-shaped switch (null means on) is allowed only for a type the text already names. `security-auditor` decides (i) or (ii) per issue **before merge**, and a new mail type or a
changed e-mail text goes to her before merge. Pacing decides "when", never "whether" (ADR 0161 D4, ADR 0164).

**The mechanical guard (T9):** a reflection test over every public static `NotificationMailGate` on `NotificationMail` asserts that each rejects a seeker whose e-mail consent is off
(`NotificationMailTests.EveryGate_WithEveryOtherConsentAndSwitchOn_RejectsASeekerWithoutTheMailConsent`), so a gate added later is covered without anyone remembering to add it.

### D10 — What stays, and the Beslut 5 amendment

- **The scan, the bell and `/matchningar` read row 7 only** and never the e-mail consent (E3): withdrawing the e-mail consent stops mail and nothing else, and matching continues in the
  app. Row 8 stays its own purpose, conjoined in `FollowedCompany`. The type pauses stay inside the consents (ADR 0164 D2 stands), and ADR 0162 is untouched (its isolation is pinned
  by F-V5).
- **ADR 0080 Beslut 5, the amendment text** (ADR 0080 is local-only; this is the public record, and the pointer is placed in the main copy). Beslut 5's `BackgroundMatchNotificationsEnabled`
  consent remains the consent to matching new ads against the profile and to showing the matches, and **it no longer covers mail**. Notification mail is governed by the e-mail
  consent of this ADR (`NotificationMailConsentEnabled`, stamped `NotificationMailConsentAt` and `NotificationMailConsentWithdrawnAt`, off by default, Art. 6(1)(a) and 7). A match mail
  is sent only while **both** consents hold; "Existing `Pending` rows are NOT sent after withdrawal" is read for either withdrawal as "not while the consent is withdrawn" (ADR 0161,
  Consent), and the e-mail consent's re-grant mails a still-due row (D6). The accounts whose row-7 consent could be mailed on 2026-12-15 carry a one-time e-mail consent
  (`NotificationMailConsentCarriedOverAt`; D3).

## Where the ruling, the form reports and the build differ

| Point | Form report or ruling | As built |
|---|---|---|
| The master's retirement | `dotnet-architect` and `security-auditor`: Expand now, Contract later | retired completely in this PR (D1) |
| The bucket's shape | `security-auditor`: FixedWindow 20 per 60 s | TokenBucket, 20 tokens, one back per 3 s (D4) |
| Block [3]'s predicate | design: E ∨ P | E ∨ row 8's current value ∨ P (D7) |
| The passive line | design's diagram: after the two match switches | after the two switches; #2402's tree had it under the h3 (D7) |
| The migration's statements | CTO's first ruling: carry, purge, report | carry, hold-back, purge, report (D3), per the supplement of 2026-12-15 |
| The command's validator | the CTO's binding list says "with its handler and validator" | none; `[JsonRequired]` makes a missing `enabled` a 400, and the two sibling consent commands have no validator either |
| The carry's stamp | "the migration's `now()`" | the migration transaction's start time, UTC with `+00:00` |

## Alternatives considered

### Alt A — Form C: the e-mail consent beside row 7 as a channel conjunct, the master retired in the same release (chosen)
**For:** one control per meaning; one gate, so #1664 and #1665 inherit the conjunct; the only form `security-auditor` signs; no Contract PR, no dead key.
**Against:** a large PR (the gate, a migration, a route, a page, mail texts and the policy in one release); it departs from the architect's and the auditor's timing (D1).

### Alt B — S1 / form B: the master kept as a pause beside the consent
**For:** the smallest change to the page and the gate.
**Against:** a same-scope pause beside a consent is E12 Major; a hidden pause shows "on" while it blocks mail (F-V8 (ii), Art. 12(1)).

### Alt C — S3: the e-mail consent over the match mails only
**For:** the narrowest gate change.
**Against:** the follow mail of an account with a paused master would start (E5 Blocker), and every future purpose would need its own mail consent (F-V2).

### Alt D — Form A: one consent that subsumes row 8
**For:** one switch.
**Against:** it merges two purposes (ADR 0087 D5; EDPB 05/2020 ¶43–44), would stop validly consented mail, and would need Klas.

### Alt E — Expand now, Contract later (the architect's timing)
**For:** the textbook shape of ParallelChange; each PR smaller.
**Against:** its premise, old and new code running together, does not hold here (Context); it costs a second migration, GO, release and panel and a dead key whose name invites reuse.

### Alt F — A derived e-mail consent, a Worker job or a lazy mapping, no carry-over, or a later purge (D3)
**Against:** each is rejected in D3 on its measured or structural ground (F-K1 Blocker, F-K3 Major, mail stopped without cause, a re-run that grants).

## Consequences

### Positive
- E-mail is a consent of its own, default off, with evidence and an Art. 7(3) withdrawal in the surface where it was given, and the matching consent no longer claims mail.
- Every present and future notification mail obeys one channel conjunct through one gate, and a reflection test (T9) catches a gate that does not.
- The accounts that can be mailed today keep exactly that mail, on the evidence of their own act, and the row says so (`CarriedOverAt`). Nobody gains mail (E5).
- The retired master leaves no dead route, no dead key and no second control with the same effect.
- A withdrawal cannot meet a 429 from an unrelated automatic write (D4).

### Negative and risks
- **A rollback across this migration is a full outage** until a roll-forward or a restore, and the mechanism's residuals are named (D5): compose v5.4.0 on the box is not measured; the
  mechanism was measured on v2.40.3 and, across this migration, on v5.8.1 on 2026-12-15 (M4).
- **The carry is a derived consent.** The four accounts' e-mail consent is row 7's consent under a text that named mail, recorded as such and justified by evidence in git; it rests on
  the measured zeros of M3 and on `security-auditor`'s signature, and any zero that fails is a STOPP.
- **The pause stamps are deleted.** The purge removes `NotificationMailOffAt` from every row, and a stamp can be recovered only from a backup; the hold-back keeps the *effect* of a
  pause (no consent) and not its timestamp.
- **The hold-back writes one key on accounts outside the carry set**, with the value those accounts already have by default (the CTO's accepted trade-off).
- **The re-grant mails the backlog without a bound** (D6), and the R1 window of ADR 0146 is named and open.
- **A large PR.** One release carries the model, the data step, the page, the mail texts and the policy, because the policy must match the processing at merge (E13) and the gate and the
  UI must change together (F-V8); the panel is six agents and the measurements M1–M8 gate `agents-done`.

**Lapse triggers.** Single named home: this ADR. Named reader: Klas. The ADR is read again when any of these fire: a mail type is added that the e-mail consent's text does not name
(D9, E15 Blocker); the e-mail consent's text or the policy's §6 and §10 change (E13; the version rule of D8); a fourth consent route joins `consent-write`, a write fans out or a guide
chain exceeds 20 writes (D4); a merge-day zero of M3 is not 0 (D3); any account is carried by a mechanism other than the migration's carry (E5); a second e-mail control or a pause of all
mail is proposed (E12); a mail's settings link stops landing on the page that carries the switch (E9); a rollback across the migration is planned (D5). The conditions E1–E15 are
`security-auditor`'s, one line each: **E1** (Blocker) no write path sets the consent, and its default is off; **E2** (Blocker) every sender reads the e-mail consent at selection, before the
claim and in the fence after a committed claim, through one spec in the gate (a missing point is Blocker, a second inline predicate Major); **E3** (Blocker to remove, Major to read from
the scan, the bell or `/matchningar`) the match gates keep row 7; **E4** (Major) no cross-writes between the e-mail triple and rows 7 and 8, the types, the cadence and the bell; **E5**
(Blocker for after ⇒ before, Major for before ⇒ after) the carry is exact, `ConsentAt` is copied, no withdrawal is stamped, and the precondition is 0; **E6** (changed) forward is the
runbook's mechanism with `service_completed_successfully`, rollback is senders stopped and no mirror or stamp route (D5); **E7** (changed) the carry is an idempotent EF-migration data step
(a derived read is Blocker, a re-runnable step, job or lazy mapping Major); **E8** (Major) the texts are verbatim, one key per text per surface; **E9** (Major) row 14 is verbatim and
links to the page that carries the switch; **E10** (Major) an own command and event, this ADR records the carry rule, the migration id, the dated counts and the `ConsentAt` rule;
**E11** (changed) an own bucket `consent-write` (D4); **E12** (changed) no master pause beside the consent, and the consent switch is visible and usable in every state (hiding or locking
it is Blocker); **E13** the policy changes in the same PR with the same version and date (a register left stale is Minor, a terms change a STOPP); **E14** the tests (Major if a
Blocker-condition test is missing); **E15** (Blocker) future senders (D9).

## Amendments to other ADRs

Each target stays as the record, gets one dated header line that points here and one dated section at its end, appended last so that a parallel branch's rebase is mechanical
(ADR 0080 gets its pointer in the main copy only, as it is local-only):

- **ADR 0164**, part by part: **D1** superseded for mail (the row 8, scan and bell parts stand); **D2** the type pauses stand, the master is retired; **D3** amended: the channel conjunct
  is the e-mail consent; **D4** stands; **D5** amended: the master route is retired and the consent routes are on `consent-write`; **D6** superseded, including #2402's amendment (D7
  here); **D7** stands and is extended to the e-mail consent (D6 here); **D8** the texts are superseded (D8 here) and the merge-date version rule stands; **D9** historical; **D10**
  amended by E15 (D9 here); the **Negative** section is amended by D5 here.
- **ADR 0161**, Amendment 2026-10-11 (#2107): "`NotificationMail.TopMatch` is `NotificationConsent.BackgroundMatch` ∧ no all-mail pause ∧ the Toppmatch mail not paused" is no longer
  true: it is the e-mail consent ∧ `BackgroundMatch` ∧ the Toppmatch mail not paused. D5 and D6's use of the gate is unchanged, and the Consent section's V3 reading extends to the
  e-mail consent (D10 here).
- **ADR 0144 Decision 4:** row 7 as narrowed, row 14 as signed per mail, and a new **row 21**, `settings.notificationMailConsent.toggleDescription`, sv and en whole, one key on the
  page and in the guide (E8). Row 21 is the next free row of Decision 4 (rows 1–20 exist); the "rows 17–30" of the Amendment 2026-09-28 are that amendment's own band table and not
  Decision 4 rows.
- **ADR 0199, D12:** its page statements are replaced where D7 here differs (the master is the consent and no longer a pause; row 8 renders on E ∨ row 8's value ∨ P rather than
  always; the match group renders on E ∧ M; the passive line's place).
- **ADR 0080, Beslut 5:** the amendment text is in D10 here.

## Implementation

One PR on `feat/email-consent-of-its-own`, one session, after #2402 merged (it held the migration hotspot and `RateLimitingOptions` and `MeEndpoints`, CLAUDE.md §6.5). Nine commits in
the CTO's order: (1) Domain, including N-2; (2) the migration with `MapSql` and the snapshot; (3) command, route and DTO; (4) `consent-write`, moving rows 7 and 8; (5) sender docblocks
and the Worker tests; (6) the row 14 texts; (7) the web; (8) the policy and the pins; (9) this ADR and the runbook row.

- **Backend.** `Preferences`, `NotificationConsent`, `NotificationMail`, `JobSeeker` (D2); `UpdateNotificationMailConsent/` (command and handler; `SetNotificationMail/` removed);
  `JobSeekerProfileDto`; `MeEndpoints`; `RateLimitingOptions` and `RateLimitingExtensions` (D4); the migration and its snapshot (D3); `EmailTemplates` (D8). The two senders' code is not
  edited, only their docblocks, because the gate carries the conjunct.
- **Frontend.** `notifications-section.tsx`, `settings-control.tsx`, `mina-sidor-shell.tsx`, `notiser/page.tsx`, `app.css`, `lib/{api,actions,dto}/me*.ts`, the messages in
  `settings.json` and `content-legal.json`, and the pins in `legally-bound-copy.test.ts` (row 21 and row 7).
- **Tests.** The CTO's binding list T1–T13 is the measure (T1, T2, T3, T5 and T6, T9 and T12 carry a Blocker-class condition, and missing one is Major under E14). In the
  tree: `NotificationMailConsentMigrationTests` (the real `MapSql` run on seeded rows and read back through the DbContext), `JobSeekerNotificationMailConsentTests`,
  `NotificationMailTests` (T9), `UpdateNotificationMailConsentCommandHandlerTests`, and the e-mail template and web pins. The suites' `total:` lines are M7's evidence and are not
  recorded here.
- **Panel.** `security-auditor` (E1–E15; the bucket, BLOCKING; contracting now), `code-reviewer` and `dotnet-architect` (more than five files and architectural; the architect also
  reviews the runbook row), `design-reviewer` (after R1–R20), `db-migration-writer`, `test-writer`.
- **After the release** (the close-out, not a gate): a counts-only read of `preferences ? 'NotificationMailConsentCarriedOverAt'`, into #2413's close-out
  comment as a dated aggregate.
- **Not owed.** No latency measurement (no hot path changes; the new endpoint is a keyed UPDATE and an audit INSERT). No issue is filed except the conditional finding 16.

## Klas's decisions, verbatim

**His words of 2026-12-14** on the render of PR #2410 (#2404), in Swedish as given. They decide the model and are applied in D1:

> "Nej, e-post ska bli eget samtycke"

> "matchning och epost är 2 skilda saker!"

**The migration (2026-12-15).** The question put to him was:

> **Fråga 1:** "Ger du GO för databasändringen i #2413? Den lägger till de nya inställningarna för e-postsamtycket utan att ändra någon tabell, slår en gång på e-postsamtycket för de 4 konton som i dag kan få matchningsmejl (med deras eget matchningssamtycke som bevis) och tar bort den gamla inställningen för att pausa alla mejl."

His answer:

> **A:** "Ja, GO"

His GO covers the four keys, the one-time carry for the carry set (with the figure 4 re-counted on the merge day) and the purge of the old pause key, and the hold-back of D3, which adds no key
and no DDL (the CTO's supplement of 2026-12-15, with `security-auditor`'s "Klas GO täcker (a)"). A new key, any DDL or another transfer rule is a new GO.

**From `docs/reviews/2026-12-14-2413-form-cto.md`, "Till Klas", (b) Information (no decision):**

> - **Vad som byggs.** E-postnotiser blir ett eget samtycke. Det ligger överst på sidan E-postnotiser och är av från början. Matchningssamtycket gäller bara matchning. Den gamla brytaren för att pausa alla mejl försvinner, och samtycket tar dess plats. Allt kommer i en PR, efter att #2402 har mergats.
> - **Avvikelse från arkitekten och security.** De ville ta bort den gamla brytaren i en senare PR. Jag tar bort den i samma PR. Webben, api:t och workern släpps alltid tillsammans, så det finns inget läge där gammal och ny kod körs samtidigt. Security granskar det i panelen.
> - **Om en release måste backas.** Bara framåt eller återställning från backup, aldrig gammal kod mot de nya inställningarna. Sajten står stilla tills dess. Att byta release på lådan kräver redan ditt GO, så inget nytt frågas nu.
> - **Ingen Stark match ännu.** På lådan finns ännu ingen matchning med betyget Stark match, fast koden kan ge det. Det är inte mätt som ett fel, och inget ärende filas.
> - **Före merge** renderas sidan i alla tillstånd i 1280, 1920, 3440 och mobil, och du får se den.

**From `docs/reviews/2026-12-15-2413-mapsql-second-run-cto.md`, "Till Klas", (b) Information (no decision):**

> Konton som hade pausat alla mejl får e-postsamtycket sparat som av, så att migreringen inte kan slå på det om den körs en gång till.

## References

- Reviews (local): `docs/reviews/2026-12-14-2413-form-cto.md` (the ruling) · `docs/reviews/2026-12-15-2413-mapsql-second-run-cto.md` (the supplement) ·
  `docs/reviews/2026-12-14-2413-form-security-auditor.md` · `docs/reviews/2026-12-15-2413-mapsql-second-run-security-auditor.md` · `docs/reviews/2026-12-14-2413-form-design-reviewer.md` ·
  `docs/reviews/2026-12-14-2413-form-dotnet-architect.md` · `docs/reviews/2026-12-15-2413-db-migration-writer.md`. None is promoted (CTO D10).
- Code in the worktree: `src/Jobbliggaren.Domain/JobSeekers/{Preferences,NotificationConsent,NotificationMail,JobSeeker,NotificationFeedGate}.cs` ·
  `src/Jobbliggaren.Application/JobSeekers/Commands/UpdateNotificationMailConsent/` · `src/Jobbliggaren.Application/JobSeekers/Queries/GetMyProfile/JobSeekerProfileDto.cs` ·
  `src/Jobbliggaren.Application/Matching/Jobs/{BackgroundMatching/TopMatchMailDispatcher,DigestDispatch/DigestDispatchJob}.cs` ·
  `src/Jobbliggaren.Api/Endpoints/MeEndpoints.cs` · `src/Jobbliggaren.Api/RateLimiting/{RateLimitingOptions,RateLimitingExtensions}.cs` ·
  `src/Jobbliggaren.Infrastructure/Email/EmailTemplates.cs` ·
  `src/Jobbliggaren.Infrastructure/Persistence/Migrations/20261215075944_AddNotificationMailConsentAndRetireMailPause.cs` ·
  `web/jobbliggaren-web/src/components/settings/{notifications-section,settings-control,mina-sidor-shell}.tsx` · `web/jobbliggaren-web/messages/{sv,en}/{settings,content-legal}.json` ·
  `tests/Jobbliggaren.Api.IntegrationTests/Persistence/NotificationMailConsentMigrationTests.cs` · `tests/Jobbliggaren.Domain.UnitTests/JobSeekers/{NotificationMailTests,JobSeekerNotificationMailConsentTests}.cs`
- ADR 0047, 0080 (Beslut 5, local-only), 0087 (D5), 0120, 0130, 0144 (D4), 0146 (D3, Amendment R1), 0148, 0154, 0161, 0162, 0164, 0199 · `docs/runbooks/vps-deploy-stack.md` §3a ·
  `docs/runbooks/admin-email.md` · AGENTS.md §2.5, §5 (Tests, Comments), §7 · CLAUDE.md §6.5, §9.2, §9.6, §12
- GDPR Art. 5(1)(a), (c), (d) and (e), 6(1)(a), 7(1) to 7(3), 12(1), 13, 24(1) · EDPB Guidelines 05/2020 on consent, ¶43–44, ¶57–58, ¶108, ¶113–114
- Martin, *Clean Architecture* (2017), ch. 7, 8, 13 · Evans, *Domain-Driven Design* (2003), ch. 2 and 9 · Fowler, *Refactoring* (2nd ed. 2018), the rule of three · Fowler, bliki
  "ParallelChange" · Hunt and Thomas, *The Pragmatic Programmer* (1999), DRY · Nygard, *Release It!* (2nd ed. 2018), Bulkheads · Ford, Parsons and Kua, *Building Evolutionary
  Architectures* (2017), fitness functions

## Amendment 2026-12-24 (#1665) — with e-mail off, a consent that is on is a line and a button

Klas, 2026-12-24, on the rendered card: with "Få e-postnotiser" off, no other switch is shown. `security-auditor` refused a form that hid the consents altogether (GDPR Art. 7(3): withdrawing one
would first take granting another), and signed this one. Klas chose it the same day: "Bygg A. Kort rad med knappen 'Stäng av' per givet samtycke, inget grönt reglage."
The text above stays as the record. What D7 says, and what holds instead, with C = row 22, the Branschbevakning mail consent (ADR 0211 D6):

- **[3]**, now two groups, Företag du följer (row 8) and Branschbevakningar (row 22), renders **while E is on**, each row as a switch. While E is off, each of the two consents that is on renders as one
  line with a button "Stäng av": no heading, no switch, no signed long text. The strings are in ADR 0144's Amendment 2026-12-24 (b).
- **The button withdraws its own consent and nothing else.** The line stays, busy, until the withdrawal is saved; then it goes and focus moves to the e-mail switch, which writes nothing. A refused
  withdrawal is told under the line, also when it was asked for on the switch just before E went off.
- **[4] Hur ofta** renders when E ∧ ((M ∧ the report's matches) ∨ row 8 ∨ row 22).
- **States:** (1) and (2) also need row 22 off. (3) E off with row 8 or row 22 on: [1] and one line per consent. (7) Switching E off unmounts everything but [1], and each consent that is on becomes its line;
  every value is kept and is there when E comes back.
- **Gone:** the pin P, the status line "Skickas inte medan e-postnotiser är av." (`settings.notices.mailPaused`), and the first bullet of "Recorded as built".
- **"A switch never unmounts on its own change" stands**, now without the pin: a switch that can be changed is shown only while E is on.
- **D9 (i)** has happened: the Branschbevakning mail has its own purpose consent, C. The policy sentence it quotes, "Vi mejlar inte om branschbevakningar", is replaced in the same PR.

The rule, in `security-auditor`'s words (condition K18 for row 22), which also replaces ADR 0164's V2 for row 8:

> Whenever the e-mail consent or this consent is on, this consent is visible on `/mina-sidor/notiser` and can be withdrawn there in one act, without turning anything else on and never disabled
> by another control. While the e-mail consent is on, that is the switch with text T1. While it is off, a line with its own button is enough. The same applies to the followed-company consent
> (row 8). While both the e-mail consent and this consent are off, nothing about it needs to be shown.

## Amendment 2026-12-26 (#1665) — D9 (ii) is used for the Good matches in the report

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26. `security-auditor`, 2026-12-26: a list of Good matches has the same purpose as the Strong ones, but the e-mail consent's text promised only their number, so it needs form (ii).

- **The switch** is "Bra matchningar i rapporten" (row 23 of ADR 0144), `false` when absent, with its own three keys, gate, command and audit event.
- **The e-mail command now also writes those keys**, in one case: the e-mail consent goes from off to on, the client sends the version of the text that names a list of Good matches, and the user has not
  turned the switch off themself. Then the switch goes on and is stamped with the same time. In every other case, the off direction included, the command writes its own keys and nothing else. This is the one exception to
  "a consent writes its own keys only", and `JobSeeker` stays the only place that writes them.
- **The evidence** is the audit event: the text version, when it is one the server knows, and whether the switch was turned on.
- While e-mail is off, the switch is not shown and has no line of its own. Nothing can be mailed on it alone.

## Amendment 2026-12-26 (b) (#1665) — D7 with the report as one switch

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26 (b). With E = the e-mail consent, M = the matching consent and R = the report's switch, the card holds, in this order:

- **E**, always, with the line about Matchning just below its text when M is on too. **Toppmatchningar**, when E ∧ M. **Rapporten**, when E.
- Under Rapporten, when E ∧ R: the group "Innehåll" with Starka and Bra matchningar (also M), row 8 and row 22, and then "Hur ofta". With nothing on under "Innehåll", the line under "Hur ofta" says that no report is sent.
- When row 8 or row 22 is on and its switch is not shown, its line with the button "Stäng av". With E off it says that e-mail is off, with only R off that the report is. The button
  withdraws its own consent alone, is never locked by the write of R, and then moves focus to the switch that hides the parts.

This replaces the groups [2] to [4] and their headings in the Amendment 2026-12-24, whose rule about withdrawal now reads: "While the switch is not shown, because e-mail or the report is off, a line with its own
button is enough." Row 23 has no line: nothing can be mailed on it while either is off.

## Amendment 2026-12-26 (c) (#1665) — the Top matches in the report

[ADR 0211](./0211-one-periodic-report-mail-per-recipient-and-period-replaces-the-digests-each-section-behind-its-own-consent-sent-in-the-night-and-paced.md), Amendment 2026-12-26 (c). Everything the Amendment 2026-12-26 says of the choice of Good matches holds for the choice of Top matches (row 24 of ADR 0144): form (ii), three keys, gate, command
and audit event of its own, and turned on by a new grant of the e-mail consent under the same conditions, whether or not the Toppmatch mail is on. The audit event of that grant says for each of the two whether it was
turned on. The switch stands first under "Innehåll". The Toppmatch mail's switch is labelled "Toppmatchningar direkt", in the page and in that mail's footer.

## Amendment 2026-12-27 (#1665) — the lines are gone, and D4 has seven routes

[ADR 0164](./0164-one-switch-pauses-every-notification-mail-and-one-switch-per-mail-type-pauses-that-mail-pauses-inside-the-consents-never-a-consent-or-a-withdrawal.md), Amendment 2026-12-27. An "off" of E or R now withdraws rows 8 and 22.

- **D7:** the last bullet of the list in Amendment 2026-12-26 (b), the line with the button "Stäng av", is gone, and so is the rule about withdrawal that it rests on, here and in the Amendment 2026-12-24. When E or R is on again the two rows show off.
- **The e-mail command's off direction** writes the withdrawal of the two consents beside its own keys. That is a second exception to "a consent writes its own keys only", after the one for the Good and Top matches.
- **D4:** `consent-write` carries seven routes: the three of D4, row 22, the choices of Good and Top matches, and the report's switch, which now withdraws consents. Its numbers follow the same derivation: a sweep is 14 writes, twice that is the burst of
  **28 tokens**, and one token still comes back every 3 seconds.

## Amendment 2026-12-31 (#1665) — the elements of the e-mail consent's text

[ADR 0144](./0144-copy-density-the-self-evident-is-not-explained.md), Amendment 2026-12-31, holds the strings. The elements (a) to (f) of D8 are replaced by four: that turning the switch on is a consent; that new matches are mailed, right away and in a report; that the user chooses which emails they want; and that it can be turned off at any time.

- **"New matches" covers the grades that can be mailed today:** Good, Strong and Top. A new grade or a new kind of mail is decided anew.
- **D9 (ii) stands:** a new yes under this text still turns on the Top and the Good matches in the report, and never one the user has turned off themself. The switches show what is on directly after the yes.
- **Consents given earlier stand** and are not asked for again.

## Amendment 2027-01-02 (#1665) — superseded by ADR 0217

[ADR 0217](./0217-each-notification-mail-is-one-switch-and-one-consent-a-match-mail-gives-the-watch-it-needs-and-the-watch-ends-it.md): the e-mail consent is replaced by one consent per mail. Its three stamps are kept as evidence, and nothing reads them. The carry-over rule of D3 and the rate-limit bucket of D4 stand.
