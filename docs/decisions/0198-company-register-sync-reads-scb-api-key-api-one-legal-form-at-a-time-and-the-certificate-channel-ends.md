# ADR 0198 — The company register's weekly SCB sync reads SCB's API-key API one legal form at a time on SCB's cursor: ADR 0091's certificate channel, quota basis, exclusion set and count-then-slice traversal are replaced, a 401, 403 or 429 stops the whole run, and what the guards cannot see is named

**Date:** 2026-12-15
**Status:** Accepted 2026-12-15, for the design and for the code at the head named under *Measured against*. The recording and the measured dev run of 2026-12-15 are entered under *Measured values*. The ADR does not activate the sync on the production box (D12). Amended 2026-12-15 (#2403): legal forms 21 and 22 join the excluded set; see the Amendment at the end. Amended 2026-12-15 (#2403): the form of the advertising-block information is decided; see the Amendment on it, after that one. Amended 2026-12-22 (#2403): stored rows are deleted by set file; see *Amendment 2026-12-15 (2)*. Amended 2026-12-22 (#2403): what the box needs before the sync is switched on there; see *Amendment 2026-12-22* at the end.
**Deciders:** Klas Olsson (controller and product owner: issue #2403, and the SCB terms he accepted at the BankID registration on 2026-09-30 and supplied in the chat on 2026-12-14) ·
`senior-cto-advisor` (plan-round verdicts 0–9 and the addendum of 2026-12-14, `docs/reviews/2026-12-14-2403-plan-senior-cto-advisor.md`; verdict 8 chose this form; report-only, local and gitignored) ·
`security-auditor` (the plan read with conditions B1–B6 and M1–M6, `docs/reviews/2026-12-14-2403-plan-security-auditor.md`; the answer on the count paths, `docs/reviews/2026-12-14-2403-plan-security-auditor-b2-clarification.md`; the terms review, `docs/reviews/2026-12-14-2403-terms-review-security-auditor.md`; all local and gitignored) ·
`dotnet-architect` (the plan read, `docs/reviews/2026-12-14-2403-plan-dotnet-architect.md`; local and gitignored)
**Amends:** ADR 0091, **partially superseded**: D1 (the channel), D10 (the quota basis), D11 (the exclusion set, the source-side guard and the obligations taken from the signed terms), and the count-then-slice traversal with its amendments of 2026-07-05 (#628, with the #640 partition-scoped sweep it names), 2026-07-06 and 2026-07-09 (#708) and 2026-07-11 (#712). 0091's Status line carries a pointer to this ADR; no other word of it changes. What 0091 keeps is D2–D9 as amended and D12 (D1 below).
**Related:** [#2403](https://github.com/klasolsson81/jobbliggaren/issues/2403) (the swap; the PR is not opened at the time of writing) · #2406 and its PR #2407 (the sweep floors measure rows persisted; merged, and recorded as the 2026-12-14 amendment to 0091) · #2411 (the source line missing on `/foretag/bevakade`; D11) · ADR 0088 (D7: an org.nr never travels in a URL) · ADR 0090 (the pnr-lookup posture, untouched) · ADR 0087 (D3, the org.nr value object) · ADR 0009 (no repository; no store port)
**Measured against:** branch `feat/2403-scb-api-key-source`, worktree `C:/tmp/jbl-scb-swap`, head `ff7dd6d4f`, read on 2026-12-15; SCB's OpenAPI document as read on 2026-12-14 (`docs/research/scb-api/afr-openapi-v1.read-2026-12-14.json`, 227 374 bytes, SHA-256 beginning `414af83f`); the terms copy `docs/research/scb-api/afr-terms-of-use.accepted-2026-09-30.received-2026-12-14.md` (local and gitignored; line numbers below refer to it). The tests were not run for this ADR. The recording and the dev run were made later the same day, at the heads named under *Measured values*.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The decisions are the verdicts and conditions of the three agents named under *Deciders*, executed under §9.2, and Klas reads the diff after the merge. The brief carries no answer of Klas's to quote, so none is quoted; what waits on him is in D11 and D12. The code facts were read at the head named above. The ruling files and the research copies are local and gitignored, so a reader without the main checkout cannot open them (CLAUDE.md §6.5); each rule this ADR relies on is therefore stated here.
>
> **Numbering.** 0198 was checked free on 2026-12-15 by `adr-keeper` in `docs/decisions/` of this worktree and of the main checkout; no 0199 exists either. The number had been taken on 2026-12-14 by an ADR for #2404, which sits on the branch `feat/welcome-matching-and-mail-step` in the worktree `C:/tmp/jbl-welcome-notices` and is parked with PR #2410 as a draft. The driving session's `docs/current-work.md` records that number as released. If that branch is resumed, its file must be renumbered before it merges. This ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190–0197). 0091 is not tracked in this worktree, so the pointer added to its Status line is a local edit.

---

## Context

1. **What ADR 0091 built.** The `company_register` table is a local replica of SCB's register of legal entities, filled weekly by the Worker. ADR 0091 filled it through SCB's certificate API (`privateapi.scb.se`), with a client certificate Klas held. D1 reversed ADR 0088 D3's "no certificate adapter is ever built" and rejected the alternative of waiting for SCB's API-key API, because that API was unpublished and Klas already held a working certificate. A call to the certificate API returned at most 2 000 rows, so the client counted a query and cut it into slices that fit, with protected partitions for the slices that did not (amendments #628, #640, #708, #712).
2. **What changed.** SCB now serves the register through an API-key API: all calls are `GET`, base `https://apiafr.scb.se/v1/`, the key in the header `X-API-Key`. Klas registered for it and accepted its terms on 2026-09-30. The text of the terms reached the project on 2026-12-14, pasted by Klas, with no version number and no date.
3. **What the API offers** (SCB's OpenAPI document and terms, as read on 2026-12-14). A list endpoint per legal form, `juridiskaenheter/juridiskform/{code}/full`, pages on a cursor (`cursorId`, `limit` up to 5 000). A `/count` endpoint per legal form and for the whole register. Code tables under `kodtabeller/` and `api-info`, which carries the dataset's last update date. A quota of 5 calls per second per key (terms, line 35), and a 429 with `Retry-After`. The API is unavailable for 30 minutes from 04:00 each night (the document does not state the time zone). Filters cannot be combined and there is no negation, so no request can say "every legal form except 10 and 91". The unfiltered list contains natural persons (legal form 10) and estates (legal form 91). The list endpoint the sync needs is `/full`, because the narrower list carries only the first industry code and the smart watches and the `/foretag` search match on codes one to five.
4. **Why a new ADR and not a tenth amendment.** `senior-cto-advisor` ruled (verdict 8) that 0091's amendments are drift corrections of a decision that stands, as the 2026-12-14 floor correction is. This change replaces the channel, the quota basis, the exclusion set and the traversal at once. A tenth amendment that supersedes five earlier ones would leave the current truth readable only by walking through superseded text.
5. **What this ships.** Code, behind `ScbRegister:Enabled` (false by default). With the flag off the Worker makes no call and reads no key. Nothing under `deploy/` changes and no key is on the box.

## Decision

**The weekly sync reads SCB's API-key API. A run walks the register one legal form at a time on SCB's cursor, never requests legal forms 10 and 91, proves its own coverage with counts, and stops the whole run on a 401, 403 or 429. ADR 0091 is kept where it does not depend on the channel (D1) and replaced where it does (D2). What the guards cannot see is named (D10), and what the swap leaves undecided is named (D12).**

### D1 — Inherited from ADR 0091 unchanged

- **D2** the persisted `company_register` table (migration `20260704145053_AddCompanyRegister`). This change needs no migration: the audit payload is `jsonb`, and the two counters it renames or drops (this ADR's D2) have no reader other than a docblock.
- **D3, D4** `CompanyRegistryEntry` stays a separate artifact; the register's row is an Infrastructure read-model (`ScbCompanyRegisterEntry`), not an aggregate.
- **D5** two Application ports, `IScbCompanyRegisterSource` and `IScbCompanyRegisterRefresher`, and no store port (ADR 0009). The types around the ports change with the swap (`ScbCompanyRecord` and `ScbSyncOutcome` are reworked and `ScbProtectedPartition` is removed); the split itself does not.
- **D6** the cadence is one config value; the default is weekly, Saturday 06:00 UTC, as amended on 2026-07-09 (#708 PR 2). The value is unchanged. The run's length on the new API is not measured, so the default is carried over and not re-derived.
- **D7** two-valued `status` with the raw `scb_status_raw` kept, and the floor-gated vanish-sweep that flips rows to Deregistered, never hard-deletes and resurrects a reappearing row.
- **D8** industry codes as a `text[]` of at most five.
- **D9** the `CompanyRegisterSynced` audit row as the completion watermark, **as amended on 2026-12-14 (#2406)**: both floors compare the rows persisted by the run, and the baseline is the largest `RowsUpserted` over 90 days. This ADR adds one check to the gate in front of the floors (this ADR's D6) and changes nothing in them.
- **D12** the three standing boundaries: the terms' trust does not extend to ADR 0090's pnr-lookup posture; the register never backs `ICompanyRegistry.Lookup`; the personnummer guard stays a pure function in the critical path. This ADR's D5 is the third made concrete.
- From the amendments: no from-zero retry (`AutomaticRetry(Attempts = 0)` on the sync job, #688), the 12-hour lock takeover (#693), and **#560's rule that a 429 is never retried** (this ADR's D4 re-affirms it and widens it).

### D2 — Replaced

- **D1 of 0091, the channel.** The certificate API is no longer called. 0091's rejected alternative, waiting for this API, is the decision now taken. The principle D1 kept stands: the auth seam is one place, and `AddScbCompanyRegister` branches on the single flag `ScbRegister:Enabled` between `NullScbCompanyRegisterSource` and the real client.
- **D10 of 0091, the quota basis.** See D9 below.
- **D11 of 0091, the exclusion set and the source-side guard.** The set grows from {10} to {10, 91}, and "every query excludes legal form 10" becomes "legal forms 10 and 91 are never requested" (D3). The ingest guard is widened (D5). The obligations 0091 listed at the end of D11, from the terms it had signed, are replaced by D11 below.
- **Count-then-slice and its amendments.** The partition planner, the protected partitions and their sweep, the 2 000-row cap and the end-of-run retry wave are gone, replaced by cursor paging. In the audit payload `FailedPartitionCount` becomes `FailedLegalFormCount` and `ProtectedPartitionCount` is dropped.

### D3 — The traversal

A run does the following, in order, and no row is requested before the first four steps have succeeded.

1. Reads `api-info`, which must carry the dataset's update date.
2. Reads `kodtabeller/jurformkoder`. Every code must be one to four ASCII digits and the table must not be empty.
3. Reads `kodtabeller/kommunkoder`, which must not be empty.
4. Reads `/count` for every legal form in the table, the excluded ones included, and for the whole register (`juridiskaenheter/count`).
5. If the legal forms' counts do not add up to the register's count, marks the run truncated-or-errored. The rows the run can reach are still fetched.
6. For each legal form that is not excluded, pages through `juridiskaenheter/juridiskform/{code}/full?limit=…` on `cursorId`. `limit` is `ScbRegister:PageLimit`, 1–5 000, default 5 000. A page must be well-formed: `jes` and `pagination.hasMore` present, and when `hasMore` is true the page is not empty and carries a next cursor that differs from the current one. A walk that would exceed `count / limit + 2` pages stops and the form counts as failed. A form whose count is zero is not requested at all. A failed form is recorded on the outcome and the walk goes on with the next form.
7. Reconciles each form's rows received against its count. A gap marks the run truncated-or-errored.
8. Re-reads `api-info` at the end. A changed date marks the run truncated-or-errored.

A row whose own `jurform` is not the form requested is dropped and counted, and marks the run. A row with an empty org.nr or name is passed on to the filter and marks the run. Every other row is passed on to the filter (D5).

**Never requested.** `ScbAfrPaths` builds a row-bearing path only from a `ScbTraversedLegalForm`, and that type cannot be made for a code in `ScbExcludedLegalForms`. No method builds a page path for legal form 10, for 91 or for the unfiltered register. The excluded forms and the register as a whole can only be counted. `security-auditor` bound this as condition B2, and allowed the count paths as answer B to the question whether B2 covers them, on seven conditions. The ones the code carries are: the set of paths the client can send is pinned as pairs of template and code (`ScbAfrPathsTests`); the count response is a record with exactly `count` and `path` (`ScbAfrWireContractTests`); a count response is read under a 4 KiB cap and a larger one is never parsed and counts as drift, so that a misrouted page of rows cannot be buffered through a count path. Her remaining conditions, that counts are logged and audited only as national totals and that the response's `path` echo is not logged, bind the log lines and the audit row.

**`/full` and what it carries.** A `/full` row also carries a postal address, a telephone number and an e-mail address. The wire contracts are typed records with a member for each harvested field and none for those three, with no `[JsonExtensionData]`, so their values are never held. No successful response is logged or saved. A page is read through a stream capped at 32 MiB, and a larger one is never parsed and counts as drift. The record's `ToString` redacts the name and the org.nr. This is `security-auditor`'s condition M2; the DPIA addendum it requires is a draft that she has not signed and Klas has not approved (D12).

**Forms other than 10 and 91 are traversed.** The plan read names legal forms 21, 31 and 49 among those whose rows can name a natural person. They are walked like any other form, and the filter (D5) and the typed records are what stand between their rows and the table. The fixture-recording tool, `tools/scb-afr-recording/`, never requests them, so that no such row reaches the repository.

### D4 — What stops a run, and what an incomplete run may do

- **401, 403 and 429 stop the whole run with no further call**, the closing `api-info` check included. The outcome records the status code, the run is incomplete, and the sweep gate skips with the reason `source-stopped-{code}` (D6). A 401 or 403 is logged as a status only. For a 429 the `Retry-After` value is logged as a number of seconds, bounded to one day. **A 429 is never retried**, as amendment #560 decided; the retry policy retries framework-transient failures except 429.
- **Any other non-success answer** is `Rejected`: the reason is read under a bound (at most 2 048 raw bytes and 500 characters, control and line-separator characters turned into spaces, the exact key scrubbed from it, a partial tail of it included) and logged. Before the first row is requested such an answer ends the run; on a page it marks that form failed (D3).
- **A transport failure** after the resilience handler's retries (three retries, exponential back-off) throws and fails the job. There is no automatic retry of the job (D1).
- **An incomplete run still upserts the rows it reached and never deregisters anything.** The latch is strict: nothing clears it once set. The gate's order is in D6.

### D5 — The ingest filter

`ScbLegalEntityFilter` stays a pure function, the register's GDPR foundation (D12(3) of 0091). It is never moved into the client or the mapper; the mapper maps every row, an unreadable one to an empty org.nr or name, so that the filter counts it. Every row the client yields reaches it, except the misrouted row of D3, which the client counts itself.

Per row, in this order, the first guard that fires decides:

1. the org.nr fails `OrganizationNumber.Create`: `RowsExcludedInvalid`;
2. the org.nr is personnummer-shaped: `RowsExcludedPersonnummerShaped`;
3. the name is blank: `RowsExcludedInvalid`;
4. the row's own `jurform` is in the excluded set {10, 91}: `RowsExcludedLegalForm`;
5. `HasNaturalPersonIdentity`: `RowsExcludedNaturalPersonIdentity`.

The first two guards keep the meaning and the position they had in 0091. The fifth reads SCB's `peOrgNr`: only a value that begins with `16` is a legal entity's identity, and a missing value counts as a natural person's, so the guard fails closed. The refresher applies the filter per legal form within each batch, so the drops are counted per form, and `ScbFilterResult.ExcludedTotal` is the sum of the four counters. All four counters are written to the `CompanyRegisterSynced` row as counts, never as values.

### D6 — The sweep gate's filter-exclusion threshold

`ScbSweepGate.Decide` checks, in this order: a stopped run (`source-stopped-{code}`), a truncated or errored run (`truncated-or-errored`), **the filter's exclusions against `ScbSweepGate.MaxFilterExclusions`** (`filter-exclusions-above-threshold`), the absolute floor (`below-absolute-floor`) and the relative floor (`below-relative-floor`).

`MaxFilterExclusions` is a constant in code and not an option, so that raising it is a reviewed diff and not a config change. Its value is set from the measured dev run and recorded here (next section). A run in which the filter drops more rows than the constant allows still upserts what it kept and deregisters nothing. Whether `RowsExcludedPersonnummerShaped` gets a separate threshold of zero is for the swap's panel to decide with `security-auditor` (verdict addendum); the gate has one total threshold today.

### D7 — The advertising block

`HasAdvertisingBlock` is true **unless SCB states that the entity accepts advertising by post, by telephone and by e-mail**. The three fields are `reklamSparrTyp`, `telefonSparrTyp` and `epostSparrTyp`, each read against its own code table. Each table gives `1` as the accepting code (recorded 2026-12-15, *Measured values*). A missing or unknown code counts as a block, so a code SCB adds later cannot open an entity that opted out (`ScbAdvertisingBlockCodes`, condition M5). The stored `reklamsparr` column therefore now means "blocked for post, e-mail or telephone", and no longer SCB's single `Reklam` 21/22/23 of 0091. No consumer reads the flag and no surface shows it. How the register's users are informed on onward distribution is open (D11).

### D8 — The key

- It is read through `ScbRegister__ApiKey_FILE`, the Worker's existing `_FILE` seam (`AddEnvFileSecrets()` in the Worker's `Program.cs`), from a file outside every repository and worktree. It is never written into `appsettings.Local.json`, a command line, an environment variable of its own or a chat.
- It travels in one request header, `X-API-Key`. The `HttpClient`'s loggers are removed for this client (`RemoveAllLoggers`), redirects are not followed (`AllowAutoRedirect = false`), and a 401 or 403 is logged as a status only (D4).
- With `ScbRegister:Enabled` true the Worker refuses to start, naming the setting and never the value, when the key is not usable or when `BaseUrl` is not `https` on exactly `apiafr.scb.se` (default port, no user-info, query or fragment, ending in `/`). `BaseUrl` has one home, the options class, and is removed from the Worker's `appsettings.json`.
- The key is personal to Klas (terms, line 33). Nothing under `deploy/` changes in this change and no key is on the box; how the box would hold it is the activation's (D12). The dev-boot contract (CLAUDE.md §11) is met: `appsettings.Local.json.example` and `docs/runbooks/local-dev-setup.md` name the setting and the `_FILE` route.

### D9 — The quota

SCB's stated quota is 5 calls per second per key (terms, line 35). It replaces 0091 D10's basis, a cap per API id that SCB stated as 10 calls per 10 seconds. The in-process limiter is one static `TokenBucketRateLimiter` that holds **one** permit and gets one back every two seconds (`DependencyInjection.ScbRegisterPacing`), outermost in the resilience pipeline; a retry runs inside the permit its call already holds. The client issues its calls one after another. 0091's limiter, a sliding window of 6 permits per 10 seconds, was carried over at first and did not hold: it let a run's first six calls leave within half a second, and SCB answered the sixth with 429 and `Retry-After: 600` (dev run 2026-12-15, *Measured values*). A 429 stops the run whatever the limiter says (D4).

### D10 — What the guards cannot see

The coverage checks of D3 and the filter of D5 are both relative to SCB's own classification of the register. Two cases follow from that.

1. **A legal form that SCB leaves out of `jurformkoder`, whose entities SCB also leaves out of the register's count.** The run walks the forms in the table and checks their sum against the register's own count. An entity that neither the table nor the count reflects is invisible to both, and no guard here notices it.
2. **A row with a blank `jurform`.** The filter's own check of the row's legal form (guard 4) cannot recognise a blank value as an excluded form. The client's misroute check reads it as "not the form requested" before the filter is reached, drops it and marks the run, so such a row costs the sweep and never reaches the table. That is the only reason it is not a hole, and it rests on the client's check and on no guard of the filter's.

The certificate path carried the same limit, because it too relied on SCB's own classification: a row SCB labelled with another legal form than 10 passed the query's `Juridisk form != 10`. The swap does not widen the blind spot and does not close it.

### D11 — The obligations from the terms, taken over from ADR 0091

0091 listed the obligations of the terms it had signed at the end of D11. The new terms replace them. The line numbers are those of the terms copy.

| Obligation | Terms | State |
|---|---|---|
| Name the source when the data is used or spread: "SCB" or "Statistiska centralbyrån", and "egen bearbetning" when the data has been processed | 53, 55 | The `/foretag/bevakade` view lacks a source line (terms review, Major 1; #2411). It is a front-end change of its own, to land before the box is activated. |
| An advertising block means the entity declined marketing by post, e-mail or telephone, and the user answers for informing about blocks on onward distribution | 63, 65, 67 | **Open.** Klas chooses the form of the information (the terms review's options A, B and C; `security-auditor` recommends A). It gates the box's activation (terms review, Major 2). |
| Data may move only inside the EU or EES, or to a country with an adequacy decision | 60 | Holds for the box and for the dev database today; it limits any later flow. |
| The key is personal and is not shared | 33 | D8, and the open question in D12 whether it may run on a hosted box. |
| The key is valid for two years from its issue date, which follows the registration of 2026-09-30 | SCB's approval message | A routine for the expiry is owed (condition M4, D12). |
| The user answers for the GDPR requirements; SCB may switch the service off for suspected misuse and for marketing despite a block | 58, 46–48, 67 | No action beyond the rest of this table. |

**Provenance of the terms.** Accepted on 2026-09-30 at the BankID registration; the text received on 2026-12-14. It has no version number and no date. **The lapse trigger** is that SCB tells Klas the terms have changed, and only such a message can reveal it. Its single home is the SCB entry in `docs/runbooks/gdpr-processing-register.md`; its reader is Klas, who receives SCB's mailings. From the message until `security-auditor` has reviewed the new text, no sync is run.

**SCB's role under the GDPR.** `security-auditor`'s assessment is that SCB is an independent controller, both for its register and for the disclosure to Jobbliggaren; that no personal data is sent to SCB and SCB processes none on Jobbliggaren's behalf, so SCB is not a processor and Art. 28 does not apply; and that the privacy-policy sentence in `content-legal.json` that says so stands. That is her assessment. **Klas's confirmation is pending**, and the terms review asks for it before the swap merges.

### D12 — What is not decided here and waits

- **The box's activation** is its own step with Klas's GO. It needs, at least: SCB's written answer on whether a key issued to a person may run on a hosted box; the form of the advertising-block information (D11); the key's placement on the box and a routine for its expiry (M4); and the source line of D11.
- **Rows already in the table.** Rows already present whose org.nr begins with 1 may include estates, which this change stops requesting. When the source stops listing them the sweep marks them Deregistered, and they remain. The plan read's form-91 escalation asks for a count before any decision. Counted in the dev database on 2026-12-15, totals only: 2 483 of 1 066 938 rows have an org.nr that begins with 1, 2 177 of them Active; the latest sync there is of 2026-07-11. The box held the same two totals when the plan session counted it on 2026-12-14. Whether such rows are deleted or left as Deregistered is Klas's decision, and a deletion on the box needs his GO; this ADR does not answer it.
- **The order of the steps.** Klas answered yes to making the recording and the dev run before he chooses the form of the advertising-block information (stated in his prompt for this change, 2026-12-14). The choice still gates the activation.
- **The DPIA addendum** (Part C and Part D, Art. 35(11)) is a draft in `docs/research/2026-12-15-2403-dpia-addendum-draft.md`. It is not signed by `security-auditor` and not approved by Klas.

### D13 — A limit on what may be built next

A planned per-company lookup would put an org.nr in a URL path (`juridiskaenheter/{peOrgNr}`), which ADR 0088 D7 forbids for an org.nr. It must also not share the sync's key, since the quota is per key. Neither is built here, and nothing in this ADR approves either (`security-auditor`, Minor 4 of the plan read).

## Measured values (recording and dev run, 2026-12-15)

Counts only. No row, name or org.nr was read out of the run, and none is written here.

### The recording

Twelve answers from `apiafr.scb.se`, all HTTP 200, stored by `tools/scb-afr-recording/record.sh` under `tests/Jobbliggaren.Application.UnitTests/CompanyRegister/Fixtures/scb-afr/` (commit `69562b833`). The rows are legal form 84, the regions: twenty public bodies. `ScbRecordedAnswersTests` reads every file. What the recording showed:

- **The accepting code is `1` in all three block tables.** `reklamsparrtypkoder`: 1 accepts advertising, 2 has declined it. `telefonsparrtypkoder`: 1 not blocked, 2 and 3 blocked. `epostsparrtypkoder`: 1 not blocked, 2 blocked. The code as first written read the post code as `3`, from the documentation as read on 2026-12-14, and held the other two sets empty, so every row read as blocked. All three sets are `{1}` since `2fd5834df`.
- **`ftgstatkoder` has the codes 0, 1 and 9**, and only 1 maps to Active.
- **`jurformkoder` has 35 codes**, among them 10 ("Fysiska personer") and 91 ("Oskiftade dödsbon").
- **A form's last page says `hasMore: false` and still names a cursor.** The client stops on `hasMore`.
- **Twenty rows of form 84 were 44 814 bytes as sent**, with up to 26 industry entries a row.

### The first attempt

At head `2fd5834df` SCB stopped the run with **429 and `Retry-After: 600` on its sixth call**; the five before it were 200. All six left within half a second: the limiter was 0091's sliding window of 6 permits per 10 seconds, which holds an average and allows a burst. Nothing was fetched or written, and the sweep was skipped with `source-stopped-429`. The limiter was replaced (D9, `3b5cb70f9`).

### The dev run

At head `3b5cb70f9`, by the stack-owner against the dev Postgres, the key through `ScbRegister__ApiKey_FILE`, 07:16 to 07:27 UTC:

- **302 calls, all HTTP 200.** No 429, 401 or 403. 262 pages. 10.9 minutes.
- **The legal forms' counts sum to the register's count: 1 831 625.** 35 forms counted, 33 walked, and every walked form returned exactly the rows SCB counted. The dataset date was the same at the start and at the end.
- **The ingest filter dropped no row**, on any of its four causes, in any legal form. **`ScbSweepGate.MaxFilterExclusions` therefore stays `0`**: a run in which the filter drops one row differs from the measured one, and does not sweep.
- **1 187 282 rows fetched and upserted.** The sweep ran and deregistered 8 408.
- **After the run** `company_register` holds 1 205 452 rows: 793 312 Active and 412 140 Deregistered, the latter including every entity SCB itself reports as never or no longer operating. The personnummer check of the runbook returns 0.
- **Org.nr beginning with 1:** 2 483 rows as before the run, now 107 Active and 2 376 Deregistered. The 107 were delivered in this run by a walked legal form. The table stores no legal form, so which forms is not measured.
- **The run's log:** 0 occurrences of the key; 0 lines with ten digits in a row outside logger headers. The runbook's second check counted other jobs' ten-digit event ids at first and is corrected.
- **`MaxPageBytes` (32 MiB) held for all 262 pages.** The client logs no page size, so the largest page is not measured.

| Legal form | SCB's count | Rows fetched |
|---|---:|---:|
| 10 | 642 383 | never requested |
| 21 | 7 868 | 7 868 |
| 22 | 178 | 178 |
| 23 | 1 047 | 1 047 |
| 31 | 36 160 | 36 160 |
| 32 | 0 | 0 |
| 41 | 48 | 48 |
| 42 | 94 | 94 |
| 43 | 5 | 5 |
| 49 | 833 352 | 833 352 |
| 51 | 10 970 | 10 970 |
| 53 | 33 775 | 33 775 |
| 54 | 116 | 116 |
| 55 | 2 | 2 |
| 61 | 167 769 | 167 769 |
| 62 | 40 046 | 40 046 |
| 63 | 2 142 | 2 142 |
| 71 | 628 | 628 |
| 72 | 21 367 | 21 367 |
| 81 | 256 | 256 |
| 82 | 290 | 290 |
| 83 | 178 | 178 |
| 84 | 20 | 20 |
| 85 | 0 | 0 |
| 87 | 48 | 48 |
| 88 | 1 | 1 |
| 89 | 0 | 0 |
| 91 | 1 960 | never requested |
| 92 | 102 | 102 |
| 93 | 44 | 44 |
| 94 | 52 | 52 |
| 95 | 24 | 24 |
| 96 | 27 877 | 27 877 |
| 98 | 2 766 | 2 766 |
| 99 | 57 | 57 |
| **Sum** | **1 831 625** | **1 187 282** |

Not measured: anything on the production box, which ran nothing.

## Alternatives considered

### Alt A — The chosen design
**For:** one traversal per legal form on SCB's cursor needs no slicing; coverage is proven by counts instead of assumed per slice; legal forms 10 and 91 cannot be requested because the path builder cannot be made to build the path; a run's stop conditions are explicit and each has its own skip reason; the certificate client and the whole partition machinery are removed.
**Against:** `/full` brings an address, a telephone number and an e-mail address over the wire for every row, though none is kept; the sync now depends on a key that is personal to Klas, expires and may not run on the box; the guards have a named blind spot (D10).

### Alt B — Both channels side by side behind a provider switch, or the new types merged ahead of their reader
These were weighed in the plan round as C3(b) and C3(c). A provider switch adds a path that cannot run on the box. Merging the new types dark ahead of their reader leaves types on `main` without a reader. `senior-cto-advisor` kept C3(a): the certificate path is replaced in one PR, and that PR merges only after a recording, tests on it, a measured dev run and the panel. Merging the transport and the traversal first and the mapper later was also rejected: it puts on `main` a source that cannot produce a record, with no tests on its core, and splits one change over two PRs.

### Alt C — Request the unfiltered register and filter at ingest only
Filters cannot be combined and have no negation, so this is the only way to ask for "everything" in one traversal. It was ruled out by condition B2: every list other than per legal form returns the rows of legal form 10, with personnummer, name, address, telephone and e-mail, and a row-bearing path for form 10, form 91 or the unfiltered register is a Blocker. One legal form at a time is the shape that remains.

### Alt D — Partial rows with only the primary industry code
The payload would be smaller. `senior-cto-advisor` rejected it (verdict 5): the upsert overwrites `sni_codes` unconditionally, so the first run would cut every row with several codes down to one, and the smart watches (an MVP feature) and the `/foretag` search, which both match on codes one to five, would lose every company whose match is on codes two to five. `/full` is taken under the M2 conditions.

### Alt E — No count paths for the excluded forms and the register
Answer A to the question whether B2 covers count paths would have forbidden them, and the sum check of D3 (step 5) rests on those counts. `security-auditor` answered B: a count identifies no one, so it is not a row-bearing path. Her seven conditions apply (D3). A design for answer A was prepared and is not built.

### Alt F — A tenth amendment to ADR 0091
Rejected by `senior-cto-advisor` (verdict 8), for the reason in the Context. The floor correction of 2026-12-14 stayed an amendment because it corrects a unit and holds for either channel.

## Consequences

### Positive

- The traversal's completeness is checked and not assumed: the forms' counts against the register's, each form's rows against its count, and the dataset's date at the start and the end. An incomplete run cannot deregister anything.
- A natural person's or an estate's row cannot be requested by construction, and a row of that kind that arrives anyway is dropped by two further guards, each under its own counter.
- A stop by the source is a distinct, auditable outcome, and a 429 is never retried.
- The certificate client, the partition planner, the protected-partition sweep and the retry wave are removed from `main`.

### Negative and accepted

- The wire carries personal contact details of legal entities' rows that the register does not keep, and a legal form beyond 10 and 91 may carry a natural person's. The typed records and the filter are the whole defence. The DPIA addendum that weighs this is not yet approved (D12).
- The sync depends on one key that is personal to Klas and expires. The production box serves a frozen copy and runs no sync until activation (D12).
- The blind spot of D10 is accepted. It is not measured and nothing in this change measures it.
- The threshold of D6 is `0`, so a single dropped row stops the sweep for the run.
- The terms carry no version, so a change in them is known only if SCB writes.
- One run's length is measured, in dev. How a run on the box's schedule sits against the API's nightly unavailability is not.

## Implementation

The code is the one commit named under *Measured against* on the branch `feat/2403-scb-api-key-source`: the client, `ScbAfrPaths`, the wire contracts, the row mapper, the filter, the sweep gate, the options, the refresher, the DI registration, the Worker's startup and the recording tool `tools/scb-afr-recording/`. `docs/runbooks/scb-live-population.md` is rewritten, and `local-dev-setup.md` and `appsettings.Local.json.example` name the key's setting. The SCB entry of `docs/runbooks/gdpr-processing-register.md` (local and gitignored) is rewritten for this source.

Before the PR merges (`senior-cto-advisor`, verdict 2): the recording under B5, mapper and traversal tests that rest on it, the measured dev run (the section above is then completed), and the full panel. `docs-keeper` has no step here: the README row is added with this ADR, at the driving session's instruction.

## References

- Issue #2403; its PR is not opened at the time of writing. #2406 and PR #2407; #2411.
- ADR 0091 (D1–D12 and its amendments, in particular 2026-07-05 #560 and 2026-12-14 #2406), ADR 0088 (D3, D7), ADR 0090, ADR 0087 (D3), ADR 0009.
- `docs/reviews/2026-12-14-2403-plan-senior-cto-advisor.md`, `…-plan-security-auditor.md`, `…-plan-security-auditor-b2-clarification.md`, `…-terms-review-security-auditor.md`, `…-plan-dotnet-architect.md` (local, gitignored).
- `docs/research/scb-api/afr-openapi-v1.read-2026-12-14.json` (SHA-256 beginning `414af83f`) and `docs/research/scb-api/afr-terms-of-use.accepted-2026-09-30.received-2026-12-14.md` (local, gitignored).
- `docs/runbooks/scb-live-population.md`; `docs/research/2026-12-15-2403-dpia-addendum-draft.md` (draft, unsigned).

---

## Amendment 2026-12-15 — legal forms 21 and 22 are counted and never fetched (#2403)

**Status:** Accepted 2026-12-15 (amendment to ADR 0198). It supersedes the sentences named under point 2 and nothing else; ADR 0198 remains **Accepted**. The text above is not edited, except for the pointer on the Status line.
**Source:** Klas, 2026-12-15, answering escalation 2 of `security-auditor`'s review of PR #2415 (`docs/reviews/2026-12-15-2403-pr-security-auditor.md`, local and gitignored): "A, hämta inte". Alternative (A) of that escalation is chosen.

1. **The decision.** Legal forms 21 (enkla bolag) and 22 (partrederier) are not fetched, exactly as 10 and 91 are not: the run counts them and does nothing more. The reason is `security-auditor`'s: neither form is a legal person, so recital 14 of the GDPR does not cover their rows, and a row's name can be its members' own names. The register's ground is legal persons.

2. **What it supersedes.** The excluded set is {10, 21, 22, 91}. Where this ADR names it as {10, 91} or as "legal forms 10 and 91" it now reads {10, 21, 22, 91}: the Decision paragraph; the third bullet of D2; the "Never requested" paragraph of D3; guard 4 of D5; Alt A; the first Negative consequence. Context point 3 describes what SCB's filters cannot say and is not changed. D3's paragraph "Forms other than 10 and 91 are traversed" no longer holds for 21, which is not walked; 31 and 49 are still walked, as that paragraph says. The recording tool never requests 21, 31 and 49, and now not 22 either.

3. **What changed in the code.** `ScbExcludedLegalForms` grows from {10, 91} to {10, 21, 22, 91} (the constants `SimplePartnerships = "21"` and `ShippingPartnerships = "22"`). Nothing else in `src/` changed in behaviour:
   - `ScbTraversedLegalForm` cannot be made for an excluded code, so `ScbAfrPaths.LegalFormPage` cannot be built for 21 or 22.
   - The client still counts every legal form in SCB's code table, the excluded ones included, so the count-sum check of D3 is unchanged.
   - Guard 4 of `ScbLegalEntityFilter` now also drops a row stating 21 or 22 (`RowsExcludedLegalForm`).

4. **What pins it.** Taking 21 out of the set turns 24 tests red and taking 22 out turns 23 red (both mutations run by the driving session, 2026-12-15):
   - `ScbAfrPathsTests.AnExcludedLegalForm_CanBecomeACountPath_AndNothingElse`, for 21 and 22.
   - `ScbCompanyRegisterClientTraversalTests`, the traversal against the simulated SCB: its register now holds forms 21 and 22, and its request list pins `21/count` and `22/count` and no page path for either.
   - `ScbLegalEntityFilterTests`: guard 4, whose state is declared unreachable in the form AGENTS.md §5 Tests asks for, and the exact-set test.
   - `ScbRecordedAnswersTests`: SCB's recorded code table names 21 "Enkla bolag" and 22 "Partrederier"; 35 codes, 31 walked.

5. **The rows already stored.** `company_register` has no legal-form column. It already holds rows of forms 21 and 22: SCB counted 7 868 and 178, and the dev run of 2026-12-15 fetched them all (*Measured values*). A run no longer refreshes them, so the first complete run after this change sweeps them to Deregistered (D7 of 0091 as amended 2026-12-14; the gate is D6 here). They then drop out of `/foretag/sok` and the Branschbevakning lists, which read `status = 'Active'`. `CompanyRegisterNameReader` does not filter on status, so a followed one keeps a resolvable name.
   - The floors need no change. They compare rows persisted, and the dev baseline is 1 187 282 upserted, so the next complete run upserts about 8 046 fewer (about 0.7 %), far above the relative floor (0.80) and the absolute floor (500 000).
   - `MaxFilterExclusions` stays `0` and is not touched: a row that is never requested never reaches the filter.
   - On the box nothing happens until activation. `ScbRegister:Enabled` is false there, no key is held, and the table is the frozen copy of 2026-07-11, which holds the same forms. Its first activated complete run sweeps them likewise.

6. **The stored rows are deleted** (Klas, 2026-12-15, answering `security-auditor`'s escalation in her review of the PR for this amendment, `docs/reviews/2026-12-15-2432-pr-security-auditor.md`: alternative (a)). Nothing in that PR deletes them; the procedure is hers:
   - **Dev.** After the first complete run at this amendment's head, with the sweep applied, the rows of the two forms are the rows still stamped with the run of 2026-12-15 (`synced_at = 2026-12-15 07:16:09.399899+00`): that run stored 7 868 + 178 = 8 046 of them and its filter dropped none. They are deleted only if that count is exactly 8 046; otherwise nothing is deleted and only the count is reported.
   - **Box.** No stamp singles the rows out in the frozen copy. The key is the org.nr set verified in dev, copied machine to machine and never printed (CLAUDE.md §9.2). The deletion happens at the box's activation and needs Klas's GO.
   - Rows of 21 and 22 that left SCB's dataset between July and the dev run are not in that set; they belong with the form-91 rows of D12 ("Rows already in the table"), which are still open and unchanged.

7. **Measured values.** That section records a run made before this amendment and is not edited: its table shows 21 and 22 fetched, and its 33 walked forms and 1 187 282 rows are what that head fetched. A run at this amendment's head walks 31 forms.

8. **Docs that follow, in the same PR.** `docs/runbooks/scb-live-population.md` (§0 and its 5719 and excludedPnr lines); `tools/scb-afr-recording/README.md` and `record.sh`. The processing-register entry (`docs/runbooks/gdpr-processing-register.md`) and the DPIA addendum draft (`docs/research/2026-12-15-2403-dpia-addendum-draft.md`) are local and gitignored; their wording belongs to `security-auditor` and this amendment does not touch it.

### References

- [#2403](https://github.com/klasolsson81/jobbliggaren/issues/2403), which stays open until the box's activation · PR #2415 (the swap, merged as `ee0be30a0`) · the PR for this amendment.
- `docs/reviews/2026-12-15-2403-pr-security-auditor.md` (local, gitignored).
- `src/Jobbliggaren.Infrastructure/CompanyRegister/ScbExcludedLegalForms.cs`.

---

## Amendment 2026-12-15 — the advertising-block information is one paragraph in the terms of use (#2403)

**Status:** Accepted 2026-12-15 (amendment to ADR 0198), entered 2026-12-22. It supersedes what point 2 names and nothing else; ADR 0198 remains **Accepted**. The text above is not edited, except for the pointer on the Status line.
**Source:** `security-auditor`'s re-ruling of 2026-12-15 (`docs/reviews/2026-12-15-2403-reklamsparr-form-security-auditor.md`, local and gitignored) and Klas's answer the same day to its yes-or-no question: "Ja, lägg in stycket".

1. **The decision.** Major 2 of the terms review stands with its grade and is closed by one paragraph in the terms of use, section "Vem som äger vad" (en: "Who owns what"), directly after the job-ads paragraph:

   > Uppgifterna om företag kommer från SCB:s företagsregister, där ett företag kan ha reklamspärr, det vill säga ha avsagt sig marknadsföring via post, e-post och telefon. Eftersom vi inte visar vilka företag som har reklamspärr får du inte använda uppgifterna för att marknadsföra varor eller tjänster till företagen via post, e-post eller telefon.

   Nothing is added on the list surfaces, the source lines or the privacy policy. `security-auditor` withdrew her recommendation of option A (a mark per company). The flag stays internal (DPIA #560 C-D3).

2. **What it supersedes.**
   - The state cell of D11's advertising-block row.
   - In D12, "the form of the advertising-block information (D11)" among what the activation needs: it now reads "the paragraph live on the box".
   - The last sentence of D7 ("How the register's users are informed on onward distribution is open (D11).").
   - In D12, "The order of the steps": the choice no longer gates the activation, because it is made. The paragraph being live gates it.

3. **Conditions.** `security-auditor`'s: the paragraph is in the terms version live on the box before the activation run, and `TermsAcceptance.CurrentTermsVersion` and the terms' "Senast uppdaterad" are set to the PR's merge date. By the question's own wording, Klas's yes also means that he judges the change not "mer betydande" under the terms' change clause, so users get no notice.

4. **What pins it.** `web/jobbliggaren-web/src/lib/i18n/content-legal-signed-copy.test.ts` (both languages, the whole paragraph) and `TermsAcceptanceVersionsMatchPublishedPolicyTests` (the version against the published date).

### References

- [#2403](https://github.com/klasolsson81/jobbliggaren/issues/2403), which stays open until the activation.
- `docs/reviews/2026-12-15-2403-reklamsparr-form-security-auditor.md` (local, gitignored).

---

## Amendment 2026-12-15 (2) — stored rows deleted by set file: legal forms 21 and 22, and the rows beginning with 1 that no run since 2026-07-11 has delivered (#2403)

**Status:** Accepted 2026-12-22 (amendment to ADR 0198); the heading is named for 2026-12-15, the date of the decisions. It supersedes, in point 5 of Amendment 2026-12-15, for the rows deleted here, the words "so a followed one keeps a resolvable name" and the sentences "On the box nothing happens until activation." and "Its first activated complete run sweeps them likewise."; in point 6 of Amendment 2026-12-15, the Box bullet's last sentence ("The deletion happens at the box's activation and needs Klas's GO.") and, in its third bullet, the words "which are still open and unchanged". In D12's bullet "Rows already in the table" it supersedes "and they remain" and the last sentence, for the rows of point 3(b) only. Nothing else; ADR 0198 remains **Accepted**.
**Source:** Klas, 2026-12-15. Forms 21 and 22: "(a) Direkt efter dev", answering `security-auditor`'s escalation in `docs/reviews/2026-12-15-2432-pr-security-auditor-recheck.md`, and "GO" for building the deletion and running it in dev. Rows beginning with 1: asked "Ska de avregistrerade raderna som börjar på 1 raderas, eller ligga kvar?", he answered "Radera" (escalation 3 of `docs/reviews/2026-12-14-2403-plan-security-auditor.md`). On the scope, Klas, 2026-12-22: asked "Ska sessionen radera de 2 170 som SCB inte längre levererar, eller alla 2 376?", he answered "Radera de 2 170". The procedure is `security-auditor`'s (`docs/reviews/2026-12-15-2403-deletion-plan-security-auditor.md` and `docs/reviews/2026-12-15-2403-deletion-plan-security-auditor-estates.md`). The review files named here are local and gitignored.

1. **Two sets.** Two kinds of stored row are deleted, each by its own set file, its own deletion and its own audit row. (a) The rows of legal forms 21 and 22 (point 6 of Amendment 2026-12-15). (b) The rows whose org.nr begins with 1, the group number the numbering gives estates, that no run since 2026-07-11 has delivered. The table stores no legal form, so the group number is the only key, and it is not SCB's classification: in dev 3 of the 2 170 rows of (b) are not named as an estate, and the decision covers them. The ground of (b): an estate is not an employer, and the reason the sync does not request form 91 holds equally against keeping its rows. Rows beginning with 1 that a run still delivers come under a walked legal form, none is named as an estate, and they are kept (dev, 2026-12-15: 107 Active, 206 Deregistered).

2. **When.** On the box each set is deleted as a step of its own directly after its dev deletion, not at the activation. Until then the rows are in the frozen copy of 2026-07-11, and those Active there are shown to signed-in users on `/foretag/sok` and in a Branschbevakning's company list. Each step needs Klas's GO and his confirmation of the count measured on the box.

3. **Selection.** In dev each set is exported once, org.nr only, to a set file of its own.
   - (a) The rows still stamped `2026-12-15 07:16:09.399899+00` after a complete run at the amended head (the code of Amendment 2026-12-15). The export refuses unless they are exactly the expected count and none is Active.
   - (b) The rows whose org.nr begins with 1 (a constant in code) and whose `synced_at` is not later than the frozen copy's last stamp, which dev also holds. The export refuses unless they are exactly the expected count, none is Active, and that stamp is earlier than the table's latest.

   Every deletion, in dev and on the box, selects the rows whose org.nr is in the set and whose `synced_at` is not later than a cutoff: in dev the stamp of (a) or of (b), on the box the frozen copy's last stamp. A run refuses and deletes nothing when a row of the set is stamped later than the cutoff, when the rows it would delete differ from the expected count, or when the rows deleted differ from it. A set file whose lines do not fit its kind is refused whole: every line of (b) begins with 1, and no line of (a) does. On the box every row of (b) must be found, since each was in dev's table when the frozen copy was made from it; for (a) a lower count is expected, since rows SCB registered after 2026-07-11 were never in that copy.

4. **Record.** One line of counts on stdout; when it deletes, one `System.CompanyRegisterRowsDeleted` audit row in the same transaction: counts, the run's timestamps, the selector, the cutoff and the ground of its set, never an org.nr, a name or a digest.

5. **The set files.** The file of (a) is personal data, since neither form is a legal person. The file of (b) is handled as personal data: an estate is a legal person and the deceased is outside the GDPR (recital 27), but its name is usually the deceased's and its members are living persons, and whether a row relates to them is not settled. Neither file is printed, committed or written into a chat, issue or PR; the two machines' copies are compared by digest inside one command that prints only whether they match. In dev both are in one directory of their own under the controller's profile, outside every repository, temporary, synced and escrow folder, readable by his account alone. On the box each is on `tmpfs` for its step only.

6. **Why the dev copies outlive the box steps.** Backups of the box taken before a box deletion hold its rows until they expire, within about 40 days (`backup-restore.md` §4 Retention), and after a restore from one the set is the only way to find them. Each dev copy is deleted 40 days after its box deletion. Those dates and the directory have one home, the SCB entry of `docs/runbooks/gdpr-processing-register.md`; reader: Klas.

7. **Not reached.**
   - (a) Those backups, as in 6.
   - (b) Rows of forms 21 and 22 that left SCB's dataset between 2026-07-11 and the dev run: neither a stamp nor the group number singles them out, so they are in neither set, and D12's bullet "Rows already in the table" stays open for them.
   - (c) A smart watch's members until its next materialisation; afterwards no member may lack a register row, and that is verified.
   - (d) Follows (`company_watches`), which are the users' own; a followed row of either set loses its register name.
   - (e) No log line carries a row.
   - (f) Rows beginning with 1 that a run still delivers (point 1).

8. **What an exact count cannot see.** For (a), a row of another form that left SCB's dataset between the run of 2026-12-15 07:16 and the run at the amended head, and a row of the two forms that changed form between them, would cancel: the set would hold the first and not the second. For (b), the group number stands in for the legal form, as point 1 says. Both are named, as D10 names what the guards cannot see.

9. **Dev.** The complete run at the amended head (`48b0dffef`, 2026-12-15 16:29 UTC) upserted 1 179 236 rows, with the sweep applied, 0 failed forms and 0 misrouted rows.
   - (a) Measured 2026-12-22, before the deletion: 8 046 rows stamped `2026-12-15 07:16:09.399899+00`, 0 of them Active. On 2026-12-22, at head `b7ddf9e99`: exported 8 046 (the set size), matched through the file 8 046, deleted 8 046, afterwards matched 0; one audit row, and the table vacuumed.
   - (b) Cutoff `2026-07-11 06:30:07.183651+00`. Measured 2026-12-22, before the deletion: 2 483 rows begin with 1; of them 2 170 are not later than the cutoff, 0 of those Active and 2 167 named as an estate, and 313 are later than the cutoff. On 2026-12-22, at head `b7ddf9e99`, after (a) was finished: exported 2 170 (the set size), matched through the file 2 170, deleted 2 170, afterwards matched 0; one audit row, and the table vacuumed. Beginning with 1 afterwards: 313 rows, all later than the cutoff (107 Active, 206 Deregistered).
   - Table, measured 2026-12-22 before the deletions: 1 205 452 rows. Afterwards 1 195 236 rows.
   - Member rows without a register row, measured 2026-12-22 before the deletions: 0. Afterwards 0, both directly after the deletions and after the materialisation of 2026-12-22.

10. **Box**, entered per set when done: the date; the frozen copy's last stamp as read on the box; set size; matched, of them Active; deleted; member rows without a register row after the next materialisation. A box step runs in the `ops`-profile compose service `company-register-set` (PR #2440).

    Both sets were deleted on 2026-12-22, 17:14 to 17:15 UTC, each after Klas had confirmed its measured count. The frozen copy's last stamp, read on the box: `2026-07-11 06:30:07.183651+00`.
    - (a) Set size 8 046; matched 7 973 (6 855 Active, 1 118 Deregistered); deleted 7 973; afterwards matched 0. One audit row, run id `be22e539-19aa-40c2-aab9-6679a5ff0caf`, and the table vacuumed.
    - (b) Set size 2 170; matched 2 170 (2 070 Active, 100 Deregistered); deleted 2 170; afterwards matched 0. 313 rows beginning with 1 are outside the set and stay (point 1). One audit row, run id `143bf6d5-0d37-4d0a-a56e-262d2cce7451`, and the table vacuumed.
    - Table: 1 066 938 rows before, 1 056 795 after.
    - Member rows without a register row: 0 directly afterwards, and 0 after the materialisation of 2026-12-23 05:30 UTC (3 969 members).

### Implementation

- `Jobbliggaren.Migrate` has three modes, `export-company-register-set`, `measure-company-register-set` and `delete-company-register-set` (ADR 0033, amendment 2026-12-22). The procedure is `docs/runbooks/scb-live-population.md` §9.
- `Jobbliggaren.Infrastructure.CompanyRegister.Purge` has six public types, its contract with Migrate: `CompanyRegisterSetOperations`, `CompanyRegisterSetKind`, `CompanyRegisterSetOutcome`, `CompanyRegisterSetOperation`, `CompanyRegisterSetResult` and `CompanyRegisterSetRefusal`. Everything else in it is internal.
- The sync still never hard-deletes (ADR 0091 D7). The Purge is the one place `company_register` is hard-deleted from. Its audit row: ADR 0035, amendment 2026-12-22.
- The boundary is pinned by `CompanyRegisterSetBoundaryTests` (who reaches the Purge, which file may delete from the register, no logging surface), `ScbCompanyRegisterLayerTests` (the public types) and `AuditingLayerTests` (the auditor's consumers).
- The tool checks the counts it is given. That every row of (b) is found on the box (point 3) is a step of the procedure, not of the code.

---

## Amendment 2026-12-22 — what the box needs before the sync is switched on there (#2403)

**Status:** Accepted 2026-12-22 (amendment to ADR 0198). It answers D12's first bullet, "The box's activation", and supersedes, in D8, "Nothing under `deploy/` changes in this change and no key is on the box; how the box would hold it is the activation's (D12)" and, in the Context's point 5, "Nothing under `deploy/` changes and no key is on the box". ADR 0198 remains **Accepted**.
**Source:** Klas's GO for this change and, in advance and conditional on every other condition, for the activation (2026-12-15, session of #2403). `security-auditor`'s condition M4 (`docs/reviews/2026-12-14-2403-plan-security-auditor.md`), `senior-cto-advisor`'s verdict 6 (`docs/reviews/2026-12-14-2403-plan-senior-cto-advisor.md`) and `dotnet-architect`'s design of the visible surface (`docs/reviews/2026-12-22-2403-activation-channel-dotnet-architect.md`); all local and gitignored.

1. **A merge switches nothing on.** The switch, the key's pointer and its expiry date are three lines in the box's `deploy/.env`. The compose defaults are `false` and empty, and with no line set the Worker makes no call and reads no key. `DeployComposeScbRegisterTests` pins the defaults.
2. **The key's placement.** The key reaches the worker alone, as a file on `tmpfs` in the directory only the worker mounts, through the `_FILE` seam of D8. It is never in the secrets that api shares, and never a value in `.env` or in an environment. Klas types it at the inject script's prompt. The script asks for it only when the box is configured for it or when he asks for the prompt, says nothing about what was typed, and asks again after a reboot. Its `--check` fails when the box is configured for a key that is not there.
3. **Expiry.** The key is valid for two years from its issue. The date's home is the key's row in `docs/runbooks/master-key-ops.md` §2, with Klas as reader. Renewal and what is done on a suspected exposure are `docs/runbooks/scb-live-population.md` §10.
4. **A sync that stops is visible to Klas.** A run that ended badly, a run that has not been completed when it should have been, and an approaching expiry are shown and warned about on `/admin`. The design, its limits and what it does not reach are ADR 0159, Amendment 2026-12-22. Nothing is sent to him.
5. **The conditions from outside the code**, as they stand on 2026-12-22:
   - A key issued to a person may run on a rented server: SCB has answered yes, by e-mail to Klas on 2026-09-30. He holds the e-mail (stated by him 2026-12-15).
   - SCB is an independent controller for the disclosure and no processor of ours: confirmed by Klas as controller on 2026-12-15. This answers the pending confirmation in D11.
   - The DPIA addendum: approved by Klas on 2026-12-15 and signed by `security-auditor`. This answers D12's last bullet.
   - The form of the advertising-block information: one paragraph in the terms of use, live on 2026-12-22 (the amendment on it above).
   - The source line on `/foretag/bevakade`: delivered in PR #2433 (#2411).
   - **Inside the EU** (D11, terms line 60): the server is a Netcup virtual server in Nuremberg (`docs/runbooks/backup-restore.md`). Read on the box on 2026-12-22: the hardware vendor is `netcup`, and its outbound traffic is seen as German and enters the nearest network edge in Frankfurt. The backup bucket is in Scaleway's region `fr-par` (`backup-restore.md` §4).
6. **The first run on the box.** The sync was switched on on 2026-12-23. The run began by itself on 2026-12-26 at 06:00 UTC and was completed at 06:12:42 UTC. One audit row.
   - Upserted 1 179 326 rows, deregistered 7 427, with the sweep applied.
   - The four exclusion counts, the misrouted rows and the failed forms: 0 each.
   - Table: 1 197 098 rows (786 185 Active, 410 913 Deregistered). The personnummer check: 0.
   - Member rows without a register row: 0 directly afterwards, and 0 after the materialisation of 2026-12-27 05:30 UTC (1 707 members). The members were 3 969 before the run: of 7 watches, 3 were already over `MaxPerCriterion` (2 500), and the run's new companies took one more over it. A watch over the limit keeps no members.

### What stays open

- The Worker's peak memory during a run is not measured. The first run was completed under the box's limit without a restart of the container.
- That SCB withdraws a key on request, and how, is not tried.

The procedure, with the pre-flight's conditions and how each is measured, is `docs/runbooks/scb-live-population.md` §10 and is not repeated here.
