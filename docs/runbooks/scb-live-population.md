# Runbook: the SCB company-register sync

> **Decision record:** ADR 0198 (`docs/decisions/0198-*`), which partially supersedes ADR 0091 (a
> local file).
> **Scope:** the sync that fills the local
> `company_register` replica from SCB's API-key API (`apiafr.scb.se`, header `X-API-Key`).
> **Who runs it:** in dev the stack-owner session, against the dev database, with a key Klas has put
> in a file of his own (§§1–7). On the box the Worker runs it once it is switched on there; until
> then the box makes no call. Switching it on and off there, and the key, are §10.
> **Related:** `docs/runbooks/local-dev-setup.md` (stack start, §7 trap 8),
> `tools/scb-afr-recording/README.md` (test fixtures).

`ScbRegister:Enabled` ships `false`, so CI and every session that has not set it make no call to
SCB. Switching it on is a deliberate act by whoever holds the key.

---

## 0. What the run does

One run reads the whole register, legal form by legal form:

1. `api-info`, for the date of SCB's dataset.
2. `kodtabeller/jurformkoder` and `kodtabeller/kommunkoder`: the legal forms that exist, and the
   municipality names.
3. `juridiskaenheter/juridiskform/{code}/count` for **every** legal form, and
   `juridiskaenheter/count` for the register. If the legal forms' counts do not sum to the
   register's, some entity has a legal form the table does not list, and the run is marked
   incomplete.
4. `juridiskaenheter/juridiskform/{code}/full`, page by page on SCB's cursor, for every legal form
   **except 10 (natural persons), 21 (enkla bolag), 22 (partrederier) and 91 (estates)**. Of
   those four the run asks for a count and nothing else. No request for the register unfiltered is
   ever made.
5. `api-info` again. A dataset date that changed during the walk marks the run incomplete.

What keeps a run safe:

- **Pace: one call every two seconds**, one call in flight at a time.
  SCB's stated quota is 5 calls per second per key, and a key over it gets 429 with a
  `Retry-After` of ten minutes.
- **401, 403 and 429 stop the run on the spot.** No further call is made, none of the three is
  retried, and the audit row carries the status as `SweepSkipReason` (`source-stopped-401` and so
  on). A 401 or 403 means SCB no longer accepts the key; see §6.
- **No false deregistration.** The deregister sweep runs only after a complete run. Anything that
  makes a run incomplete (a failed legal form, a count that does not match the rows received, a row
  of another legal form than the one asked for, a response this build does not read) skips it.
- **Rows of forms 21 and 22 stored before they were excluded.** A table filled before
  2026-12-15 holds them, and the table has no legal-form column to find them by. The first complete
  run that leaves the two forms out does not refresh those rows, so its sweep marks them
  Deregistered and its `deregistered` count includes them. Klas decided on 2026-12-15 that they are
  deleted; the decision is in ADR 0198, Amendment 2026-12-15, point 6, the procedure and what was
  measured in its Amendment 2026-12-15 (2), and the commands in §9 below.
- **No natural persons.** Legal forms 10, 21, 22 and 91 are never requested.
  `ScbLegalEntityFilter` drops a row whose org.nr is personnummer-shaped, whose own legal form is
  one of the four, or whose `peOrgNr` is not a legal entity's. A run in which the filter
  drops more rows than `ScbSweepGate.MaxFilterExclusions` does not sweep.
- **No retry of the job.** `AutomaticRetry(Attempts = 0)`: a failed run lands in **Failed**
  (`GET /api/v1/admin/jobs/failed`). Recovery is the next weekly run or a deliberate re-trigger.
- **The key is never logged.** The client logs a status, a call kind and a legal form code. It logs
  no URL, no header, and nothing of a 401 or 403 body. The `HttpClient` loggers are removed for
  this client.

---

## 1. Preconditions

1. **The key file exists.** Klas places the key himself, alone on one line, in a file outside every
   repository and worktree. Check that the file exists and is not empty. Never open it, print it,
   or pass its content on a command line.
2. **Not during SCB's nightly update.** SCB states the API is unavailable for 30 minutes from 04:00
   each night while its data is updated, without naming the time zone, and that the data is updated
   every night except the night between Saturday and Sunday. Do not start a run that will be in
   flight between 01:45 and 04:45 UTC: that covers 04:00 in UTC and in Swedish time, winter and
   summer.
3. **Dev Postgres up** (Docker Compose, port 5435). The same database holds `company_register` and
   the Hangfire storage.
4. **One stack-owner** (CLAUDE.md §6.5): exactly one Worker against the dev database, and no manual
   triggering of other heavy jobs while the run is in flight (#688, §6).

---

## 2. Configure the Worker

Two variables in the Worker's environment, added to the ones `local-dev-setup.md` §7 already sets:

```bash
export ScbRegister__Enabled=true
export ScbRegister__ApiKey_FILE="<absolute path to the key file>"
```

`ScbRegister__ApiKey_FILE` is a path. The Worker reads the file at configuration build and trims
it. Do not set `ScbRegister__ApiKey` itself, and do not put the key in any `appsettings` file.

With `Enabled=true` the Worker refuses to start when the key is missing, when it holds a space or
a non-ASCII character, or when `ScbRegister:BaseUrl` is set to anything but SCB's own host over
https. Each refusal names the setting and never its value.

While these variables are set, do not print the Worker's environment (`printenv`, `env`,
`Get-ChildItem Env:`), and do not dump its options.

---

## 3. Start the stack

Start the Worker as in `local-dev-setup.md` §7, with its console captured to a file outside the
repository. That file is the run's record.

- The recurring job id is **`sync-scb-company-register`**.
- It is `DisableConcurrentExecution(4h)`-guarded: a second execution waits up to 4 h for the lock
  and then fails. `DistributedLockTimeout` is 12 h, so a held lock is not taken over mid-run (#693).
- With `Enabled=true` there is **no** `ScbRegister:Enabled=false, nothing to do` line (5711) when
  the job runs.

The Api is needed only for the admin trigger (§4, path B).

---

## 4. Trigger the run

**First, check that no run is already in flight.** Hangfire starts a job at Worker boot when a
cron occurrence passed while the Worker was down:

```sql
SELECT id, statename, createdat FROM hangfire.job ORDER BY id DESC LIMIT 5;
```

If a run is `Processing`, do not trigger another.

### Path A: cron-nudge (Worker only)

Set `ScbRegister__SyncCadenceCron` to a minute one or two minutes ahead, **in UTC**, and start the
Worker. Hangfire fires the job within about a minute of the matched minute. After the run, remove
the override so it does not fire again the next day.

### Path B: admin trigger (needs the Api and an Admin account)

```
POST /api/v1/admin/jobs/recurring/sync-scb-company-register/trigger
```

The id is on the closed allowlist. The call is audited and rate-limited.

### Watch the start

Stay with the run until its first lines are in: `started` (5710), then the client's plan line
(5720) with the number of legal forms, how many it will walk, the register's total and the dataset
date. A `stops here` line (5722) instead means SCB refused the key or the rate; go to §6.

---

## 5. Read the outcome

### While it runs

- `running. batches=…, upserted=…, fetched=…, elapsedMin=…` (5715), about once a minute.

### When it ends

- **5719**, one line per legal form: SCB's count, the rows received, and what the filter dropped,
  by cause. Forms 10, 21, 22 and 91 show their count and `fetched=0`.
- **5714**, only when the extract was incomplete: the status that stopped it, failed legal forms,
  reconciliation gaps, misrouted rows, unreadable rows.
- **5713**, only when the sweep was skipped, with the reason.
- **5712**, the summary: `upserted`, `deregistered`, the four `excluded…` counts, `fetched`,
  `pages`, `sweepApplied`, `failedLegalForms`, `durationMin`.
- **5718**, last: `planner statistics refreshed (ANALYZE company_register)`.

Read the duration and the page count from the run's own 5712 line. Neither is restated here.

### What to report, and what never to

Report counts only: per legal form `counted` and `fetched`, the `excluded…` counts, the number of
each HTTP status the client logged, the number of failed legal forms, the sweep decision and the
duration. Never a row, a name or an org.nr.

Two checks on the captured console file, each printing one number, and each must print 0:

```bash
# Occurrences of the key in the log. The key is read from its file inside the command.
grep -c -F -f <(tr -d '\r\n' < "$KEY_FILE") "$LOG" || true
# Lines holding ten digits in a row: an org.nr or a personnummer. A logger's header line
# ("info: Some.Category[1234567890]") is left out first: other jobs' event ids are ten digits long.
grep -v -E '^[a-z]{4}: [A-Za-z0-9_.]+\[[0-9]+\][[:space:]]*$' "$LOG" | grep -c -E '[0-9]{10}' || true
```

The Worker runs every other recurring job too, and all of them write to the same console. If the
second check prints a number above 0, count the lines per logger before reading any of them.

### If a walked legal form reports `excludedPnr` above 0

Stop and report it. Legal forms other than the four excluded ones are not expected to hold
personnummer-shaped org.nrs. Do not raise `ScbSweepGate.MaxFilterExclusions` and do not add the
form to `ScbExcludedLegalForms` without a review: both are reviewed constants, and widening either
silently is the failure this check exists to stop.

### Verification queries (psql against the dev DB)

```sql
-- 1. Rows, and the lifecycle split. Deregistered appears only when a sweep ran.
SELECT status, count(*) FROM company_register GROUP BY status ORDER BY 2 DESC;

-- 2. Personnummer check. MUST be 0. It mirrors IsPersonnummerShaped in all three branches: not
--    ten characters, not all ASCII digits, or a third digit below '2'. [0-9] is the narrowest
--    class, so any deviation can only flag more rows, never fewer.
SELECT count(*) AS pnr_shaped
FROM company_register
WHERE organization_number !~ '^[0-9]{10}$' OR substring(organization_number, 3, 1) < '2';

-- 3. The audit row. audit_log is day-partitioned (ADR 0024).
SELECT occurred_at, payload
FROM audit_log
WHERE event_type = 'System.CompanyRegisterSynced'
ORDER BY occurred_at DESC
LIMIT 1;
```

A complete run has `SweepApplied=true`, `SweepSkipReason` null and `FailedLegalFormCount=0` in the
audit row, and query 2 returns 0.

### Why a sweep is skipped

In this order, and the first that applies is the `SweepSkipReason`:

| Reason | Meaning |
|---|---|
| `source-stopped-401`, `-403`, `-429` | SCB refused the key or the rate, and the run stopped |
| `truncated-or-errored` | the extract was incomplete; 5714 says how |
| `filter-exclusions-above-threshold` | the filter dropped more rows than `MaxFilterExclusions` |
| `below-absolute-floor` | fewer rows persisted than `FloorAbsolute` (500 000) |
| `below-relative-floor` | fewer than `FloorRelativeRatio` (0.80) of the largest prior run |

A skipped sweep deregisters nothing. The rows the run did fetch are still upserted.

---

## 6. Abort and failure

### Clean abort

Stop the Worker process. Its HangfireServer cancels the job, which unwinds at the next page. The
sweep runs only after the whole walk, so an aborted run never sweeps. The next run starts from the
beginning; the upsert is idempotent.

### 401 or 403: SCB does not accept the key

The run stops at once and every later run will stop the same way. Do not re-trigger. The key is
Klas's: he checks it at SCB (it has a limited lifetime) and replaces the file (on the box: §10).
Nothing in the repository changes.

### 429: SCB refused the rate

The run stops at once and is not retried. Do not re-trigger immediately. The log line carries
SCB's `Retry-After` in seconds when SCB sent one. Find out why before running again: is another
process using the same key, or has SCB changed its quota? Changing the pace is a reviewed
change to `DependencyInjection.cs`, not a setting.

### A failed legal form, a gap, or a drift line

`failedLegalForms` above 0, a `reconciliationGaps` count, or a 5723 line (`is not what this build
reads`) means SCB answered otherwise than its contract says for that call. The run goes on with
the next legal form and does not sweep. Capture the lines, compare
`https://apiafr.scb.se/swagger/v1/swagger.json` with the copy the build was written against, and
open an issue before running again. A changed contract goes to dotnet-architect before any code.

### DB contention (#688, first live run 2026-07-05)

`System.TimeoutException: Timeout during reading attempt` from Npgsql under a busy database. The
population path has its own command timeouts (120 s per batch, 600 s for the sweep) and the job is
not retried. If it recurs: is the run alone on the database (§1 point 4), and is the dev Postgres
healthy?

### Two SCB runs in `Processing` at once (#693)

This should not be possible: `DistributedLockTimeout` is 12 h. If it happens, a second
HangfireServer is running against the same storage, or the timeout has regressed. Capture
`SELECT resource, acquired FROM hangfire.lock WHERE resource =
'hangfire:ScbCompanyRegisterSyncWorker.RunAsync';` and investigate. Do not delete one and carry
on.

---

## 7. After the run

- **One-shot:** unset `ScbRegister__Enabled` (and the path A cron override) and restart the
  Worker so nothing fires again. The register keeps its rows.
- **Ongoing refresh:** leave `Enabled=true` with the weekly cron. The shipped default is
  **`0 6 * * 6`** (Saturday 06:00 UTC, Klas-confirmed 2026-07-09): the night between Saturday and
  Sunday is the one SCB does not update, and the slot is clear of the 02:00–05:00 UTC window in
  which the heavy daily jobs run.
- Record the counts of §5 in the session log.

### Planner statistics — automatic after a sync, and after a restore VERIFY before acting

A completed sync now runs `ANALYZE company_register` itself, as its last step
(#560, ADR 0119 — CLAUDE.md §3.6). It follows the 5712 run summary and is the
last line of a successful run:

```
ScbCompanyRegisterRefresher: planner statistics refreshed (ANALYZE company_register), 871 ms.
```

**Failed job, 5712 present, no 5718** — the extract and the sweep completed and
only the statistics refresh failed (the exception names `ANALYZE
company_register`). Run the manual `ANALYZE` in step 3 below. Do **not**
re-trigger the sync: the upsert is idempotent, but a re-run spends the metered
SCB quota again, which is why the worker carries
`AutomaticRetry(Attempts = 0)` (#688).

**Do not rely on autovacuum to cover the gaps — in the STEADY state.** Its
analyze trigger is change-driven, and its counters are discarded on an unclean
shutdown and carried by neither `pg_upgrade` nor `pg_dump`. The register is
written by one periodic job and read-only in between, so nothing re-arms that
trigger until the next sync. Full argument:
`ScbCompanyRegisterStore.AnalyzeAsync` — it is the canonical home and is not
restated here.

⚠ **A RESTORE IS NOT THE STEADY STATE, and that distinction is measured rather
than argued.** The trigger is change-driven, and a restore is the largest change
this table ever sees — so it re-arms the very trigger the paragraph above says
nothing re-arms. Measured on the box 2026-08-17: **autoanalyze fired ~60 s after
a 1,07M-row restore, unprompted**, leaving 10 rows in `pg_stats`. The steady-state
warning stands; do not carry it into the restore case, and do not carry the
restore measurement back into the steady state either.

**Know which statistics you are missing before you act** (verified against the
local PostgreSQL 18.3 binaries 2026-07-25 — an earlier draft of this section had
it wrong):

| | unclean shutdown | `pg_upgrade` (PG18) | `pg_dump` (PG18) |
|---|---|---|---|
| cumulative (`last_analyze`, autovacuum's trigger) | lost | not carried | not carried |
| optimizer (`pg_stats` — what the planner reads) | **survives** | **carried by default** | **omitted** unless `--statistics` |

So a PG18 major upgrade does **not** leave the table planning blind — it carries
the optimizer statistics over (`--no-statistics` opts out). What it does not
carry is extended statistics (`CREATE STATISTICS`), and
`vacuumdb --analyze-in-stages --missing-stats-only` is the right instrument
there. A `pg_dump` restore and a statistics reset are the cases that genuinely
leave the planner without statistics — ⚠ **but a restore leaves it blind only
until autoanalyze catches up, because the restore is itself the DML that re-arms
the trigger** (measured on the box 2026-08-17, ~60 s). A statistics reset writes
nothing and therefore re-arms nothing: **that one stays blind until somebody
acts.** The two cases sit in this sentence together and behave oppositely.

**Run this after a `pg_dump` restore or a statistics reset**, and any time the
register search is unexpectedly slow:

```sql
-- 1. Diagnose: zero rows here means the planner has NO statistics for the table.
SELECT count(*) FROM pg_stats
WHERE schemaname = 'public' AND tablename = 'company_register';

-- 2. Check when it was last refreshed (NULL on both = never, or counters reset).
SELECT last_analyze, last_autoanalyze, n_live_tup, n_mod_since_analyze
FROM pg_stat_user_tables
WHERE schemaname = 'public' AND relname = 'company_register';

-- 3. Fix. ~871 ms at 1 066 938 rows. Takes SHARE UPDATE EXCLUSIVE: it blocks
--    neither reads nor writes, but it DOES conflict with a concurrent
--    VACUUM/ANALYZE and with DDL — so do not run it against a sync in flight.
--    ANALYZE does NOT set the visibility map — only VACUUM does. Read the map
--    itself, never autovacuum_count (a resettable counter, and measured reset on
--    this database 2026-08-16): SELECT relpages, relallvisible FROM pg_class
--    WHERE relname = 'company_register'. If relallvisible is far below relpages,
--    run VACUUM too.
--
--    ⚠ AFTER A RESTORE, THIS IS NOT MANDATORY AND NOT REFLEXIVE — the opposite of
--    what this comment said until 2026-08-17. §8 reason 2 (Klas 2026-08-17)
--    retires it for the box's restore pass, on a measurement taken there:
--    autoanalyze fired ~60 s after the restore on its own. So run steps 1 and 2
--    FIRST. Non-empty pg_stats plus a stamped last_autoanalyze means the server
--    has already done it and this is a no-op; run the ANALYZE below only when
--    step 1 returns ZERO.
ANALYZE public.company_register;
```

A useful tell that the counters were reset rather than merely idle: **nearly every**
table in `pg_stat_user_tables` reads `n_live_tup = 0` with both timestamps NULL,
including ones you know hold rows. ⚠ **Not *every* — the earlier wording said so
and is falsified by the first measurement anyone took against it:** 2026-08-16 on
the dev database, **91 of 94** tables read zero while `company_register` alone
held 1 066 938 rows. Any table written *after* the reset re-arms its own counters,
so a handful reading non-zero is the normal shape of a reset, not evidence against
one. Read the pattern across tables, never one table's counter. `pg_stats`
survives a reset (it is a catalog), so step 1 and step 2 answer different
questions — run both.

---

## 8. Moving the register to the box (the one-time copy of 2026-08-17)

**Decision: option B** (`senior-cto-advisor`, 2026-08-16) — copy the populated
replica from the local dev database to the box **once**, and run **no sync on the
box**. This section is the procedure for the copy; §§0–7 remain the procedure for
the local run that produces the thing being copied. The decision's second half, no
sync on the box, ends with the activation in §10.

### Why the box does not sync until it is switched on there

- **`Enabled` is `false` in every home** — `src/Jobbliggaren.Worker/appsettings.json`,
  the C# property default on `ScbRegisterOptions`, and the compose default
  `${SCB_REGISTER_ENABLED:-false}`. ⚠ **Do not generalise this polarity to the other
  ingest gate.** `JobSourceIngestOptions.IngestEnabled` defaults **`true`** and is
  shipped off by the Worker's Production overlay.
- **Only Klas places the key there**, and with the flag on and no usable key the
  Worker refuses to start (§10).

### The three things that are easy to get wrong

**1. Dump `--data-only`. The box's schema is EF's, and one index is invisible to
EF.**

`ix_company_register_company_name_lower` is a functional btree over
`lower(company_name) text_pattern_ops`, created by **raw SQL** in migration
`20260718191128_AddCompanyRegisterNameSearchIndex`. EF cannot model an expression
index, so **the model snapshot does not know it exists** — the migration says so
itself: *"no scaffolded migration will ever restore it."*

The consequence is specific. Once the migration is stamped in
`__EFMigrationsHistory` on the box, **a later `database update` will not rebuild
that index** — there is nothing left for it to replay. Confirm rather than assume
(the conclusion holds either way; this is the measurement, not a premise) — ⚠ **on
the box, in bash, never pasted into PowerShell**, because the `\"` escaping below
is a PowerShell parse error:

⚠ **The column is `migration_id`, not `"MigrationId"`.** This repo maps through
EFCore.NamingConventions, so the box's history table carries snake_case columns
while the TABLE name stays quoted PascalCase — a mix that reads like a typo and
is not one. The earlier form of this probe used `"MigrationId"` and fails on the
box with `column "MigrationId" does not exist` (measured 2026-08-17, first time
anyone ran it).

```bash
sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -c "SELECT migration_id FROM \"__EFMigrationsHistory\" WHERE migration_id LIKE '20260718191128%';"
```

Drop or replace
the table by any route other than replaying that exact migration and the index is
simply gone, while every migration reports applied and the app starts clean. The
register search then falls back to a sequential scan over the whole table.

`CompanyRegisterSearchQueryPlanTests` pins the plan **by index name** — but it
runs on an ephemeral Testcontainers database (`WorkerTestFixture`,
`[Collection("Worker")]`), so **it cannot see the box**. Nothing in CI will tell
you this happened.

`--data-only` sidesteps the whole class: the schema on the box is never dropped,
replaced or re-derived. It also keeps the ICU `swedish` collation on
`company_name` (#884) exactly as the box's own Postgres image produced it, which
is the other thing a schema-bearing restore can silently move.

**2. `VACUUM` afterwards — and deliberately NOT `ANALYZE`. Two instruments, one
retired (Klas 2026-08-17).**

- **`VACUUM`, because only `VACUUM` sets the visibility map, and this step is the
  only one that sets it deterministically.** The pagination count runs on **every** search
  (`CompanyRegisterSearchQuery.BuildCountCommand` → `SELECT count(*) FROM
  (SELECT 1 … LIMIT @count_cap) t`), and selecting no heap column is exactly the
  shape an index-only scan serves — but the planner skips the heap only for pages
  the visibility map marks all-visible, and a `COPY`-based restore leaves that map
  empty. Measured on the dev register **2026-08-01** (#1149), on the status-only
  count `SELECT count(*) WHERE status = 'Active'`: **438 ms with the map unset
  against 26 ms after a plain `VACUUM`**, 169 321 heap fetches to 0. That number
  belongs to that query; what generalises is the **mechanism** — every index-only
  path on the table pays the same toll.

  **Run it as a GUARANTEE, not because autovacuum is proven absent.** It puts the
  map in a known state at a known moment, under the operator's eye, instead of
  leaving it to a background cycle whose behaviour on this path has never been
  measured.

  ⚠ **Do NOT upgrade that into "nothing will ever vacuum it".** Four drafts of
  this bullet said some version of it and the claim is **not supported** — three
  separate rounds of review killed three separate formulations of the same
  over-reach, and the fourth survived in this bullet's own heading while the
  paragraph beneath it retracted the claim. **Autovacuum is expected to run on the
  box.** `deploy/docker-compose.yml` budgets for it explicitly — it caps
  `autovacuum_work_mem` precisely because three workers inherit
  `maintenance_work_mem` per cycle — and no compose file in this repo disables
  autovacuum. Postgres also has an **insert-driven** vacuum trigger beside the
  dead-tuple one: measured on the dev container 2026-08-16, `autovacuum = on`,
  `autovacuum_vacuum_insert_threshold = 1000`,
  `autovacuum_vacuum_insert_scale_factor = 0.2`, which at register scale is a few
  hundred thousand inserts — well inside what a full restore does. ✅ **It fires,
  measured on the box 2026-08-17 on this exact path:** the restore completed and
  `last_autovacuum` stamped **~60 s later**, leaving `relallvisible` at 19 446 of
  19 472 pages before any operator command ran. Anti-wraparound vacuum remains a
  second, still-unmeasured route. Regenerate:
  `SELECT name, setting FROM pg_settings WHERE name LIKE 'autovacuum%';`

  ⚠ **That does not retire the step, and it does not transfer from dev.** The
  measurement above is the *box's* behaviour on a full restore; the dev register
  was found with `autovacuum_count = 0` after four weeks (#1149). Both readings
  are real and they disagree, which is exactly why this step runs as a guarantee
  rather than on an inherited belief. What the box measurement DOES retire is
  reasoning that begins *"nothing will ever vacuum it"* — on the box, something
  did, within a minute, unprompted.

  **What is actually measured is narrower, and it is enough to justify the step:**
  **no path in `src/` runs `VACUUM`**, and the dev register's map was found
  **unset** on 2026-08-01 after four weeks of life. So the map's state is not
  something this project controls or observes — which is why the operator sets it
  here rather than assuming it. ⚠ **This step does not gate traffic:** the restore
  populates the table at step 5 and the `VACUUM` runs at step 7, so a query
  arriving between them meets a populated, unvacuumed table. Ordering the two is
  the operator's job, not the procedure's guarantee.

  It also sets the per-page hint bits once under the
  operator's eye instead of charging them to whichever user query touches each page
  first — a smaller effect, and the one that would self-heal on its own.

  ⚠ **Do not reason about this from `autovacuum_count`, and do not carry the dev
  database's behaviour across.** Two measurements, both 2026-08-16 on the dev
  register: `autovacuum_count = 0` **but** 91 of 94 tables read `n_live_tup = 0`
  while holding rows, so the cumulative counters had simply been reset — the
  counter cannot tell "never vacuumed" from "counters reset" and is the wrong
  instrument. The right one is not resettable:

  ```sql
  SELECT relpages, relallvisible FROM pg_class WHERE relname = 'company_register';
  ```

  On dev that read **23830 of 23830 pages all-visible** — and a cause is on record
  rather than inferred: the **manual `VACUUM` of 2026-08-01** in #1149's own
  measurement (reason 2's first bullet above), which found the map **unset** after
  four weeks of register life and set it by hand. **No path in `src/` runs
  `VACUUM`** — `ScbCompanyRegisterStore.AnalyzeAsync` says *"never `VACUUM
  ANALYZE`"* in as many words — and the sync is not a weekly automatic job on dev
  either: `ScbRegister:Enabled` is `false` in both its homes, and when this was
  measured the run was certificate-gated and took ~11 h. ⚠ **That establishes no application path maintains
  it; it does not establish that nothing does** — see the insert-driven trigger
  named above. Dev is healthy today with a human's `VACUUM` on record a fortnight
  ago, and the box will have no such human unless this step is run.

  ⚠ **An earlier draft of this paragraph said the map was set "because the weekly
  sync upserts and arms autovacuum". That was false on three counts** — the
  measurement above, the absent `VACUUM` path, and the sync not running weekly on
  dev at all. It is recorded because it is the same error one layer on: the draft
  replaced an unsupported *statistical* claim with an unsupported *causal* one, in
  the very paragraph warning against inferring cause from an instrument that
  cannot separate two of them.
- ⛔ **`ANALYZE` is NOT run here, and that is a decision — Klas, 2026-08-17.**
  Earlier text prescribed `VACUUM ANALYZE` on the reasoning that *"the restore
  carries no statistics and no application path on the box will produce them"*.
  ⚠ **Both halves of that premise are TRUE; the conclusion drawn from them is
  what fails.** `pg_dump` does omit optimizer statistics without `--statistics`,
  and no application path on the box produces them — the sync never runs there.
  **But autoanalyze is not an application path, and it runs anyway**: measured
  2026-08-17, `last_autoanalyze` stamped **one second after** `last_autovacuum`
  and ~60 s after the restore, leaving 10 rows in `pg_stats` and
  `reltuples = 1 066 938`. The predicted re-arm threshold is
  exactly what fired — `50 + 0.1 × reltuples` against a table step 4 confirms is
  **empty**, so the threshold is 50 and ~1.07M inserts clear it by five orders of
  magnitude. So the choice is never "statistics or none"; it is only whether the
  operator re-runs what the server already did.

  **The reason not to re-run it is a measured regression on this table.** A
  correct-statistics planner binds harder to an ordered walk whose depth is
  inversely proportional to a hit count it now estimates correctly: measured
  2026-07-25 on the dev register, `ANALYZE` took a small-kommun search from
  244 ms to **3 966 ms — 16× worse** — while fixing selective name prefixes for
  free. Statistical correctness and plan strategy are orthogonal, and that finding
  carried its own sequencing rule: **the query fix must land before an ANALYZE
  fix.**

  ✅ **That sequencing rule is satisfied for `CompanyRegisterSearchQuery`**, which
  is why that surface is healthy rather than lucky. ADR 0119's `ShouldMaterialize`
  routes a small kommun to the MATERIALIZED branch (its count does not saturate
  `MaxServableRows`), so the walk that regressed is no longer the branch
  production takes for it. **Stronger than it first looks: ADR 0119's whole
  measurement table was taken POST-ANALYZE**, so the rule was designed and
  validated in exactly the statistics regime the box now sits in — not merely
  compatible with it.

  Measured on the box 2026-08-17, warm, with statistics present, running the
  shapes `CompanyRegisterSearchQuery` emits: small kommun materialized **0,15 ms**
  · big kommun walk **0,21 ms** · name prefix materialized **0,03 ms** on
  `ix_company_register_company_name_lower` · `BuildCountCommand` **0,16 ms** with
  `Heap Fetches: 0` · kommun+SNI **10,6 ms** (saturates, so production keeps the
  walk). The unmaterialized small-kommun walk still measures **65 ms** — recorded
  because it is the branch the 16× finding was about, and production no longer
  routes there. ⚠ **65 ms against dev's 3 966 ms is not a contradiction:** per-row
  walk cost is ~1,3 µs while the walk fits in `shared_buffers` and ~38 µs when it
  does not (ADR 0119), so 65 ms is a warm-cache floor, not a refutation.

  ⚠ **Scope, and it is narrower than "the box is healthy".** Those figures cover
  the shapes named above and nothing else — read the list, do not count it.
  **Three things are NOT measured here — browse-all, `BuildMagnitudeCommand`, and
  the sibling `CompanyWatchBrowseQuery` — and the three gaps are not equal.**

  **Browse-all is the quiet one.** It is the *least* statistics-sensitive shape on
  the surface — ~743k of 1,07M rows match `status='Active'`, so the 20th hit sits
  a couple of dozen index entries in whatever the planner estimates — and its
  branch choice is already pinned in CI by `CompanyRegisterSearchPlanChoiceTests`,
  whose fixture deliberately ANALYZEs and therefore runs **in the box's own
  regime**.

  **`BuildMagnitudeCommand` is the quiet one too, and by construction.** It is the
  same statement as the measured `BuildCountCommand` **modulo the cap** (2 000
  against 10 000 — `GetCompanySearchMagnitudeQueryHandler`), so the measurement
  above carries it up to that factor; and in the unfiltered case it does not run
  at all, because the handler returns early on `IsUnfiltered`.

  **The sibling is the open one.** `CompanyWatchBrowseQuery` reads the
  SAME table, has **no materialization rule at all** (`ItemsSql` is a `const`, set
  unconditionally), and is always double-filtered on kommun AND SNI — the sparse
  regime, where smaller match sets mean DEEPER walks. ADR 0119 §Växtväg leaves
  that question explicitly open. It serves the **smart watches**, which are MVP
  surface (CLAUDE.md §6.5), and the freeze makes the box's statistics regime
  permanent. **That is not a reason to run ANALYZE** — the statistics are already
  there — but it is not covered by the measurements above, and whether the sibling
  should take ADR 0119's rule is its own change-reason.

  ⚠ **Do not read this as "ANALYZE is forbidden on principle."** It is redundant
  here (the server did it) and it is the instrument a measured regression was
  attributed to, so the operator does not re-run it as housekeeping.

  **And CLAUDE.md §3.6's bulk-load ANALYZE rule does not reach this case — check
  it against the rule's own precondition rather than by interpretation.** §3.6
  binds a table *"written by one periodic job or startup seeder"*, places the call
  *"in the job, once per completed run"*, and names both its homes as code homes
  (*"fail-loud in a retry-bounded job, typed-catch-and-log at host startup"*). An
  operator's one-off `pg_restore` is none of those; the rule has no operator home
  at all. The path it actually governs is `ScbCompanyRegisterRefresher`'s
  uncaught `AnalyzeAsync` call — and that job no-ops on the box.

  ⚠ Note also that §3.6 names **this table** when it says *"check
  `last_autoanalyze`, never assume"*. Step 7b does exactly that, which is why the
  decision below is a measured no-op rather than an inherited belief.

`VACUUM` is not memory-hungry here. It sizes its dead-TID store to the
dead tuples it finds, and a freshly restored table has none, so the box's
`maintenance_work_mem` is a ceiling it never approaches; the scan reads through
VACUUM's own ring buffer rather than evicting `shared_buffers`. Regenerate:
`grep -n "maintenance_work_mem\|shared_buffers" deploy/docker-compose.yml`.

**3. Record the snapshot date. The copy's vintage is frozen from the moment it
lands.**

Until the sync is switched on there (§10) the box's register does not advance — it is a
point-in-time extract, not a replica. An undated register cannot be told from a current one by
looking at it, and the next operator has no way to recover the vintage after the
fact.

⚠ **Record it HERE, in this tracked file — not only in the session log.**
`docs/sessions/` is gitignored (`.gitignore:115`), so a vintage recorded only
there is invisible to a fresh clone, to GitHub's web view, and to any reviewer who
did not run `sync-worktree-docs`. The vintage is the one fact a later reader
cannot re-derive from the box: the rows carry `synced_at`, but nothing on the box
says what that means or that it will never move again.

**THE LOAD OF 2026-08-17.** Rows deleted since are in ADR 0198, Amendment 2026-12-15 (2), point 10:

| | |
|---|---|
| Copied | 2026-08-17 (dump, ship and restore in one operator pass) |
| Rows, source → box | 1 066 938 → **1 066 938** (exact), 743 654 `Active` |
| `pnr_shaped` invariant | **0** on both sides, re-measured on the artefact moved |
| Archive | 20 974 989 B, `sha256 5881294e…67c6f` identical on both ends |
| **Register vintage** | **2026-07-11** — `synced_at` spans 2026-07-04 16:26Z → **2026-07-11 06:30Z**, the last completed local sync |
| Frozen | Until the sync is switched on (§10). `ScbRegister:Enabled=false` on the box by decision — recorded in `release-checklist.md` §2.6 point 3.5, in the block headed *"KLAS-BESLUT 2026-08-17 — SCB-SYNKEN PAUSAS"* (that point's heading is about the corpus GO; the SCB decision is a separate change-reason living inside it) |
| Re-examined | Both conditions set for it, SCB's own API and an extract older than three months, were met by 2026-10-11. The answer is §10 |

⚠ **The two halves of the accepted margin are NOT symmetric, and only one of them
is mere absence.** A company registered after 2026-07-11 is simply missing — the
user sees nothing and infers nothing. A company **deregistered** after 2026-07-11
stays `Active` until the first complete run on the box: `ComposeFromWhere` always binds `status = @status` with
`Active`, and the deregister sweep (`DeregisterMissingAsync`) only runs inside a
sync. Until then a user can put a smart watch on a dead company and
get no explanation. Measured in the same pass: `synced_at` is **not** exposed in
any UI, so nothing on screen reveals the vintage either.

**So the data was already ~5 weeks old the day it landed, and it ages from there.**
That staleness is not a defect to fix — it *is* the margin Klas's 2026-08-17
decision accepts (newest registrations, and companies deregistered since), taken
because SCB moves to an API in 1–2 months and box-side certificate infrastructure
would be thrown away. Re-derive the vintage at any time with
`SELECT min(synced_at), max(synced_at) FROM company_register;`; there is no
`LogCompleted` line to quote, because the run predates this copy by five weeks and
the watermark in the data is the stronger evidence anyway.

### Procedure

⚠ **The two databases do not run the same role, and getting this wrong fails at
the first command.** Local is `POSTGRES_USER: jobbliggaren`; the box is
`POSTGRES_USER: postgres` (both `POSTGRES_DB: jobbliggaren`). Regenerate:
`grep -n "POSTGRES_USER" docker-compose.yml deploy/docker-compose.yml`.

⚠ **Two shells, and the document says where the boundary is.** Steps **1-3** run in
**PowerShell on Klas's machine** — step 3 *is* the crossing. Steps **4-8a** run in
**bash on the box**, after `ssh`. **Step 8b crosses back** and is PowerShell again. That is not cosmetic — `sudo`, `<`, `\`
line-continuation and `\"` escaping are all PowerShell parse or shim failures, so
a box command pasted into PowerShell fails in a way that looks like the box being
broken. **Every box command in this section, including the
`__EFMigrationsHistory` probe under reason 1, belongs on the bash side of that
line.**

⚠ **Never redirect a `-Fc` archive through PowerShell's `>`.** Measured: native
stdout through `>` gets a UTF-16LE BOM and every byte widened
(`0x0A` → `0D 00 0A 00`), which destroys the archive. The failure is **silent at
dump time** — the file exists and looks plausibly sized — and only surfaces at
**step 5**, the restore, after it has been copied to the box. Write the file
**inside** the container with `-f`, then `docker cp` it out.

`tmp/` is the destination on purpose: this repo is **public**, and `tmp/` is
gitignored (`.gitignore:64`, "aldrig in i prod-bundle eller git-historik"). The
extract is held under Klas's signed SCB terms, so committing it would breach
those terms — a one-word slip that a history rewrite cannot fully undo.

**Steps 1-3 — PowerShell, on Klas's machine:**

```powershell
# 1. Dump data only, single table. -f writes INSIDE the container, so no
#    PowerShell redirection touches the archive. Then copy it out to tmp/.
docker exec jobbliggaren-postgres-dev pg_dump -U jobbliggaren -d jobbliggaren --data-only --table=public.company_register -Fc -f /tmp/company_register.dump
docker cp jobbliggaren-postgres-dev:/tmp/company_register.dump tmp/company_register.dump

# 2. Source row count, plus the invariant that makes this dataset safe to move.
#    Expect pnr_shaped = 0 — the legal-entities-only guard, re-measured on the
#    artefact being moved rather than inherited from the last run. The predicate
#    MIRRORS OrganizationNumber.IsPersonnummerShaped() in all three of its
#    branches: not 10 chars, not all ASCII digits (its fail-safe — Arabic-Indic
#    and fullwidth digits are 10 CHARACTERS and pass a naive length test), or
#    third character < '2'. [0-9] and not \d because it is the NARROWEST class,
#    so any deviation can only flag more rows, never fewer. (The \d ban is a .NET
#    rule — #865, \p{Nd} folds fullwidth. Asserting it of Postgres did NOT
#    reproduce: 2026-08-16 on the dev container (PG 18.3 per SELECT version(),
#    though compose declares 18.4) neither \d nor [[:digit:]]
#    matched Arabic-Indic or fullwidth.) A subset predicate could not detect the
#    ingest filter's own failure, which is the only scenario this exists for.
docker exec jobbliggaren-postgres-dev psql -U jobbliggaren -d jobbliggaren -c "SELECT count(*) AS rows, count(*) FILTER (WHERE organization_number !~ '^[0-9]{10}$' OR substring(organization_number from 3 for 1) < '2') AS pnr_shaped FROM public.company_register;"

# 3. Ship it, then cross to the box. Everything after this runs in bash.
scp tmp/company_register.dump jp-vps:/tmp/company_register.dump
ssh jp-vps
```

**Steps 4-8a — bash, on the box** (step 8b crosses back to PowerShell). Note the
different role (`postgres`, not `jobbliggaren`), and one command per block:

```bash
# 4. The table must already exist and be EMPTY. It is created by the migrate
#    container; confirm rather than assume, and never DROP it (reason 1 above).
sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -c "SELECT count(*) FROM public.company_register;"
```

```bash
# 5. Restore. --single-transaction is kept for its --exit-on-error implication:
#    the default is to continue past errors and report them at the end, which is
#    the wrong posture when step 6 is a count. It is NOT here to prevent a
#    partial fill: --data-only --table on a non-partitioned table with a text PK
#    and no sequence yields ONE TABLE DATA entry = one COPY, and a COPY is
#    already atomic, so the partial branch cannot arise for this archive.
sudo docker exec -i jobbliggaren-postgres pg_restore -U postgres -d jobbliggaren --data-only --no-owner --single-transaction < /tmp/company_register.dump
```

```bash
# 6. Verify the count matches step 2 BEFORE step 7 — a short restore that is
#    then vacuumed looks healthy.
sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -c "SELECT count(*) FROM public.company_register;"
```

```bash
# 7. PLAIN VACUUM, never VACUUM ANALYZE (reason 2 above — Klas 2026-08-17).
#    VACUUM cannot run inside a transaction block, which is why this is psql -c
#    and not part of step 5. It does not touch pg_statistic (only reltuples and
#    relpages, which autoanalyze has already set correctly on this table), so it
#    cannot reach the regression ANALYZE was measured to cause here.
#    Independent of that story, the canonical home already forbids the combined
#    form: ScbCompanyRegisterStore.AnalyzeAsync says "never VACUUM ANALYZE
#    (vacuuming is autovacuum's concern and a different change-reason)".
sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -c "VACUUM public.company_register;"
```

```bash
# 7b. VERIFY the assumption step 7 rests on. Reason 2 replaces a GUARANTEE (the
#     operator ran ANALYZE) with an OBSERVATION (the server already did), and the
#     ~60 s measured on 2026-08-17 is autovacuum_naptime — a race, not a property.
#     An operator faster than the naptime, or a box with it raised, sees a
#     different state. So measure instead of inheriting:
#       stat_rows > 0 AND last_autoanalyze stamped -> done, this step is a no-op.
#       stat_rows = 0 OR last_autoanalyze NULL     -> run ANALYZE public.company_register;
#     which is SAFE post-ADR 0119 (reason 2 explains why) and is the one case the
#     decision does not cover.
sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -c "SELECT (SELECT count(*) FROM pg_stats WHERE schemaname='public' AND tablename='company_register') AS stat_rows, last_autoanalyze, n_live_tup FROM pg_stat_user_tables WHERE schemaname='public' AND relname='company_register';"
```

⚠ **Scope of the decision, so the next operator does not over-read it.** Reason 2
retires ANALYZE for **the operator's restore pass on the box**. It is not a ban on
ANALYZE for this table: if `ScbRegister:Enabled` is ever flipped true somewhere,
`ScbCompanyRegisterRefresher` calls `AnalyzeAsync` and **that is correct**
post-ADR 0119.

```bash
# 8a. Remove the box's copy. Still bash, still on the box.
rm /tmp/company_register.dump
```

**Step 8b — back in PowerShell.** The procedure creates the artefact in **three**
places, and step 8a removes one. It is an SCB extract held under Klas's terms and
has no reason to persist once the rows are in, so clear the other two:

```powershell
docker exec jobbliggaren-postgres-dev rm -f /tmp/company_register.dump
Remove-Item tmp/company_register.dump
```

*The images differ in **minor** version — local `postgres:18.4`, box
`postgres:18.3` (regenerate: `grep -n "image: postgres" docker-compose.yml
deploy/docker-compose.yml`). For a `--data-only` archive that is a non-issue: the
payload is `COPY` data and the archive format does not change within a major
version. It would stop being a non-issue across a **major** divergence, where the
dump must be taken with the older server's client.*

### Verify, and verify the index specifically

The count matching is necessary and not sufficient — the index is the thing that
fails silently.

```sql
-- a. The functional index exists and is VALID. indisvalid = false is the
--    aborted-CONCURRENTLY signature the migration documents.
SELECT i.relname, x.indisvalid, pg_get_indexdef(x.indexrelid)
FROM pg_index x JOIN pg_class i ON i.oid = x.indexrelid
WHERE i.relname = 'ix_company_register_company_name_lower';

-- b. Statistics exist. Zero rows here means step 7 did not happen.
SELECT count(*) FROM pg_stats
WHERE schemaname = 'public' AND tablename = 'company_register';

-- c. ELIGIBILITY, not choice: can the index serve the predicate's shape at all?
--    Expect an index scan naming the index above rather than a Seq Scan.
EXPLAIN SELECT organization_number, company_name FROM public.company_register
WHERE lower(company_name) LIKE lower('volvo%') ESCAPE '\' LIMIT 20;
```

⚠ **Query (c) is a hand-typed lookalike and proves eligibility only — never read
it as proof that the plan the app runs is correct.** Production emits a different
shape: `CompanyRegisterSearchQuery.BuildItemsCommand` has **two branches** —
`ShouldMaterialize` decides. **Any name prefix short-circuits to the MATERIALISED
branch**, broad ones included: the name clause is what rescues prefixes whose
counts saturate. The unmaterialised branch is taken by the sparse axes —
kommun-only, SNI-only, browse-all — **at saturation**. Query (c) above is a name
prefix, so it is the materialised branch. On that branch it wraps the predicate in a
`WITH … AS MATERIALIZED` CTE, and inside that CTE the index renders as
`Bitmap Index Scan on ix_…`, not `using ix_…`. ⚠ **The CTE carries no `ORDER BY`
and no `LIMIT`** — ordering and pagination live in the **outer** query only, and
an inner `LIMIT` would take an arbitrary subset and then order it, which
`CompanyRegisterSearchQueryCompositionTests` pins as the **broken** variant. That method is `internal` precisely so
`CompanyRegisterSearchQueryPlanTests` can EXPLAIN **the real command** rather
than a retyped one — a re-typed query is not an oracle. Plan **choice** is owned
by those tests and by `CompanyRegisterSearchPlanChoiceTests` (ADR 0119); this
runbook checks only that the box has an index the shape can use.

Query (a) is the one worth keeping: it is the only check that distinguishes "the
data arrived" from "the search still works", and those two are exactly what
`--data-only` decouples.

---

## 9. Deleting stored rows by set file (ADR 0198, Amendment 2026-12-15 (2))

Klas decided on 2026-12-15 that two kinds of stored row are deleted instead of kept as
`Deregistered`:

- **(a) `legal-forms-21-22`**: the rows of legal forms 21 and 22, stored before the sync stopped
  fetching them (§0).
- **(b) `org-nr-beginning-with-1`**: the rows whose org.nr begins with 1, the group number the
  numbering gives estates, that no run since 2026-07-11 has delivered. Rows beginning with 1 that
  a run still delivers come under a walked legal form and are kept.

The table has no legal-form column. Each kind is therefore found once, in dev, by what a complete
run at the amended head leaves on its rows, and from then on by a **set file** of their
organisation numbers. Dev deletes through the file as well, so the dev run is a rehearsal of the
box's path. What was measured is in the amendment, not here.

### The three modes

Each is a one-argument mode of `Jobbliggaren.Migrate` and prints exactly one line,
`JBL_COMPANY_REGISTER_SET {…}`: counts, timestamps and fixed strings. It writes no log line, and
of an exception only the type name.

| Mode | Does | Needs, besides the kind and the path |
|---|---|---|
| `export-company-register-set` | Writes the set file. (a): the rows whose `synced_at` equals the stamp. (b): the rows beginning with 1 whose `synced_at` is not later than the cutoff, and only when the table holds a later stamp. Refuses unless the rows are exactly the expected count and none is Active. Read-only session; never replaces a file; refuses a path inside a git tree. | `COMPANY_REGISTER_SET_EXPECTED_COUNT`; (a) `COMPANY_REGISTER_SET_STAMP`; (b) `COMPANY_REGISTER_SET_NOT_SYNCED_AFTER` |
| `measure-company-register-set` | Counts what the file reaches: matched rows, Active and Deregistered, rows synced after the cutoff when one is stated, the table's latest `synced_at`, rows of `company_watch_criterion_members`, and for (b) the rows beginning with 1 that are not in the set. Read-only session; writes nothing. | `COMPANY_REGISTER_SET_SIZE`; optional `COMPANY_REGISTER_SET_NOT_SYNCED_AFTER` |
| `delete-company-register-set` | In one transaction: locks the table, counts, deletes the rows of the set not synced after the cutoff, and writes the audit row `System.CompanyRegisterRowsDeleted` with the ground of its kind. Then a plain `VACUUM`. | `COMPANY_REGISTER_SET_SIZE`, `COMPANY_REGISTER_SET_EXPECTED_COUNT`, `COMPANY_REGISTER_SET_NOT_SYNCED_AFTER` |

Every mode requires `COMPANY_REGISTER_SET_KIND` (`legal-forms-21-22` or `org-nr-beginning-with-1`)
and `COMPANY_REGISTER_SET_PATH`, and reads the connection string from
`MIGRATE_APP_CONNECTION_STRING` or `MIGRATE_APP_CONNECTION_STRING_FILE`. The kind alone decides
the export's selection, what a line of the file may be (every line of (b) begins with 1, no line
of (a) does) and the audit row's ground. An export given the other kind's variable refuses. The
two instants are written exactly as the lines print them, `yyyy-MM-ddTHH:mm:ss.ffffff+00:00`.
`SIZE` is the number of lines the file is stated to have; `EXPECTED_COUNT` is the number of rows
the operation must find.

| Exit | Result | Meaning |
|---|---|---|
| 0 | `Exported`, `Measured`, `Deleted` | Done. After `Deleted`, read `vacuumed`: `false` means the rows are gone and the table was not vacuumed by this run. |
| 3 | `Refused` | A condition did not hold; `reason` names it. Nothing was written. Do not change a number to make it pass: stop and ask Klas with the counts. |
| 4 | `LockNotAvailable` | Another session held the table (a sync, ANALYZE, autovacuum). Nothing was written. Run it again. |
| 1 | `Failed` | `errorType` names the exception. |

A deletion refuses when a row of the set was synced after the cutoff (a later run fetched that
organisation number again, so the row is no longer one of these), when the rows it would delete
are not the expected count, or when the rows deleted are not.

### The set files

The file of (a) is personal data, since neither form is a legal person. The file of (b) is
handled as personal data; the amendment's point 5 says why. The rules are the same for both.
Neither file is printed, committed, or written into a chat, an issue or a PR, and no digest of
either is printed.

- **Never against a set file:** `Get-Content`, `cat`, `head`, `diff`, an editor.
  `Measure-Object -Line` is allowed, since it gives a count.
- **In dev** both live in one directory of their own directly under the user profile: outside
  every repository and worktree, `%TEMP%`, `C:\tmp`, OneDrive and the escrow directory. Inherited
  access is removed, only Klas's account has access, and the directory carries the "not content
  indexed" attribute. Measure before the first write: `icacls <dir>` shows that one account and no
  `CodexSandbox*` entry, `attrib <dir>` shows `I`, and the path is not under `$env:OneDrive`. After
  each export, measure `icacls <file>` and `attrib <file>` on the file itself.
- **On the box** a file is in a directory on `/run` (`findmnt -no FSTYPE /run` says `tmpfs`), mode
  `0700`, mounted into the container as one read-only file, for its step only.
- **Each dev copy outlives its box step**: until 40 days after its box deletion, the time a backup
  of the box taken before the deletion can still hold the rows (`backup-restore.md` §4 Retention). Those
  dates and the directory have one home, the SCB entry of
  `docs/runbooks/gdpr-processing-register.md`; its reader is Klas.

### In dev

Preconditions, all counts: a complete run at the amended head (§5: `sweepApplied=True`,
`failedLegalForms=0`, and `RowsMisrouted` 0 in its audit row), the Worker stopped, no run in
between, and the counts the amendment lists hold; if one differs, stop and ask Klas. Directly before each export, check
that the table's latest stamp is still that run's. One set's four steps are finished before the
next set's export begins. From the stack-owner's worktree, with the dev connection string in the
environment (never printed):

```bash
export MIGRATE_APP_CONNECTION_STRING="$ConnectionStrings__Postgres"
export COMPANY_REGISTER_SET_KIND="<kind>"
export COMPANY_REGISTER_SET_PATH="<set directory>/<file of the kind>"

# 1. Export. (a) by the stamp the amendment names:
COMPANY_REGISTER_SET_STAMP="<stamp>" COMPANY_REGISTER_SET_EXPECTED_COUNT=<count> \
  dotnet run --project src/Jobbliggaren.Migrate -- export-company-register-set
#    (b) by the cutoff: the latest stamp before the first run at the ADR 0198 head.
COMPANY_REGISTER_SET_NOT_SYNCED_AFTER="<cutoff>" COMPANY_REGISTER_SET_EXPECTED_COUNT=<count> \
  dotnet run --project src/Jobbliggaren.Migrate -- export-company-register-set

# 2. Measure through the file: matched = <count>, matchedActive = 0, syncedAfterCutoff = 0.
COMPANY_REGISTER_SET_SIZE=<count> COMPANY_REGISTER_SET_NOT_SYNCED_AFTER="<stamp or cutoff>" \
  dotnet run --project src/Jobbliggaren.Migrate -- measure-company-register-set

# 3. Delete through the file.
COMPANY_REGISTER_SET_SIZE=<count> COMPANY_REGISTER_SET_EXPECTED_COUNT=<count> \
  COMPANY_REGISTER_SET_NOT_SYNCED_AFTER="<stamp or cutoff>" \
  dotnet run --project src/Jobbliggaren.Migrate -- delete-company-register-set

# 4. Measure again: matched = 0.
COMPANY_REGISTER_SET_SIZE=<count> \
  dotnet run --project src/Jobbliggaren.Migrate -- measure-company-register-set
```

The file names are `company-register-forms-21-22.set` and
`company-register-org-nr-beginning-with-1.set`. For (a) the cutoff of steps 2 and 3 is the stamp;
for (b) it is the export's cutoff.

Then confirm the audit row by a count, never by reading it (CLAUDE.md §9.2 (b)):

```sql
SELECT count(*) FROM audit_log
WHERE event_type = 'System.CompanyRegisterRowsDeleted' AND aggregate_id = '<runId of the line>';
```

It is 1. When both sets are done, the table's row count is the one the amendment gives. Then the
member check, which needs no set file:

```sql
SELECT count(*) FROM company_watch_criterion_members m
WHERE NOT EXISTS (SELECT 1 FROM company_register r WHERE r.organization_number = m.organization_number);
```

It is taken before the deletions and is 0 then, and it must be 0 again after the next
materialisation of the smart watches (daily, 05:30 UTC). If it is not, stop and ask Klas.

### On the box — per set, one step of its own, with Klas's GO and his confirmation of the count

Each step follows its dev deletion directly and is not part of the activation. It runs in the
compose service `company-register-set` (`ops` profile, `deploy/docker-compose.yml`), which mounts one
file, `/run/jobbliggaren/company-register-set/company-register.set`, read-only; both kinds use that
name, one at a time. If the file is missing, the container does not start. `docker compose run -v` on
the `migrate` service is not the way: the compose file rejects it. Every command below is a one-off
box write except the measurements, and none runs without Klas's GO at that time.

**Before the first run:** `sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status`
says `consistent` for a release that carries the service. The service has a bridge of its own,
`br-jp-15`, and the reconcile that brings it recreates the Postgres container, once. Whether the
host's forwarding policy needs a rule for that bridge is read on the box first, and a rule is a box
write with Klas's own GO (`redis-service-boundaries.md`, "Network integration"). A run that cannot
reach Postgres ends as `Failed`.

1. **Copy** the file machine to machine into the `/run` directory, never through a clipboard, a
   chat or a repository. First the user and group the container runs as, two numbers:

   ```bash
   ssh jp-vps 'sudo flock /run/jobbliggaren-reconcile.lock /opt/jobbliggaren/deploy/systemd/jobbliggaren-runtime-ids.sh ghcr.io/klasolsson81/jobbliggaren-migrate:applied'
   ```

   Then the directory and the copy, from Git Bash. Without `CREATED`, stop: `/run` is not tmpfs, or
   the directory is left from an earlier step and is removed first (6):

   ```bash
   ssh jp-vps '[ "$(findmnt -no FSTYPE /run)" = tmpfs ] && sudo mkdir -m 0700 /run/jobbliggaren/company-register-set && echo CREATED'
   ssh jp-vps 'sudo sh -c "umask 077; cd /run/jobbliggaren/company-register-set && dd of=company-register.set status=none && chown <uid>:<gid> company-register.set && chmod 0400 company-register.set"' < "<dev file>"
   ```

   **Compare** the two copies, inside one command that prints only whether they match:

   ```bash
   sha256sum "<dev file>" | cut -d' ' -f1 | ssh jp-vps 'read -r h; printf "%s  %s\n" "$h" /run/jobbliggaren/company-register-set/company-register.set | sudo sha256sum -c --status && echo MATCH || echo MISMATCH'
   ```

   A MISMATCH is answered by copying the file again, never by printing a digest.

2. **Measure**, on the box:

   ```bash
   out=$(sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml --profile ops run --rm --pull never \
     -e COMPANY_REGISTER_SET_KIND=<kind> \
     -e COMPANY_REGISTER_SET_PATH=/run/company-register-set/company-register.set \
     -e COMPANY_REGISTER_SET_SIZE=<setSize> \
     company-register-set measure-company-register-set); rc=$?; [ "$rc" = 1 ] || printf "%s\n" "$out"; echo "exit=$rc"
   ```

   `SIZE` is the `setSize` the dev export printed, which the amendment records; a copy cut short is
   refused by that number. The line gives `matched`, `matchedActive`,
   `matchedDeregistered`, `latestSyncedAt`, `memberRows` and, for (b), `beginningWith1OutsideSet`.
   Take the member check of the dev section as well: 0.
   - `latestSyncedAt` must be the frozen copy's vintage (§8: 2026-07-11 06:30Z), and for (b) equal
     to the dev cutoff to the microsecond. A later stamp means the box has synced, and then the
     premise of neither set holds: stop.
   - For (b) `matched` must equal the set's size, since every row of (b) was in dev's table when
     the frozen copy was made from it. Any other number: no GO question, stop and put the counts
     to Klas. For (a) `matched` may be lower: a company registered after 2026-07-11 was never in
     the copy.
3. **Ask Klas**, per set, stating: what the set is and its size (for (b) also how many of its rows
   are named as an estate in dev, and that his "Radera" covered the rest); the matched rows, split
   into Active, which are shown to signed-in users on `/foretag/sok` today, and Deregistered; the
   cutoff, `latestSyncedAt`; the member rows through the set and the members without a register
   row; for (b) the rows beginning with 1 that stay on the box, and why; and that the dev file is
   kept until this date + 40 days, that the box's backups hold the rows as long, and that a
   restore is followed by the deletion again with his GO.
4. **Delete** with `EXPECTED_COUNT` = the `matched` Klas confirmed and `NOT_SYNCED_AFTER` = that
   cutoff, written as the measurement printed it:

   ```bash
   out=$(sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml --profile ops run --rm --pull never \
     -e COMPANY_REGISTER_SET_KIND=<kind> \
     -e COMPANY_REGISTER_SET_PATH=/run/company-register-set/company-register.set \
     -e COMPANY_REGISTER_SET_SIZE=<setSize> \
     -e COMPANY_REGISTER_SET_EXPECTED_COUNT=<matched> \
     -e COMPANY_REGISTER_SET_NOT_SYNCED_AFTER=<latestSyncedAt> \
     company-register-set delete-company-register-set); rc=$?; [ "$rc" = 1 ] || printf "%s\n" "$out"; echo "exit=$rc"
   ```

   On the box the cutoff is the table's maximum, so the cutoff condition fires only if a
   sync ran between the measurement and the deletion, which is what it is there to catch.
5. **Measure again** with the command of 2: `matched` = 0. Confirm the audit row by the count of the
   dev section.
6. **Remove the box's copy** of the file and its directory:

   ```bash
   sudo rm -f /run/jobbliggaren/company-register-set/company-register.set && sudo rmdir /run/jobbliggaren/company-register-set
   ```

   Confirm that no dump of the register is left from the copy of 2026-08-17, printing only present
   or absent: `/tmp/company_register.dump` on the box, and in dev `tmp/company_register.dump` and
   the Postgres container's `/tmp`.
7. **Enter** the measured counts in the amendment's last point, and in the processing register's
   SCB entry the counts and the dev file's deletion date. After the next materialisation take the
   member check on the box again: 0, or stop and ask Klas.

### After a restore of the box

A main artefact made before a box deletion still holds that set's rows (`backup-restore.md` §1).
Before the stack is opened after a restore from one, run steps 1 to 6 for each such set, with the
expected count the amendment recorded for the box. Another count means stop. Each run is a box
write and needs Klas's GO.

### What the deletion does not reach

- **Backups of the box** taken before a box deletion: about 40 days, as above.
- **Rows of forms 21 and 22 that left SCB's dataset between 2026-07-11 and the dev run.** Neither
  a stamp nor the group number singles them out, so they are in neither set; on the box they stay
  as the frozen copy has them, and ADR 0198 D12 stays open for them. Their number cannot be
  measured.
- **Rows beginning with 1 that a run still delivers.** They come under a walked legal form and are
  kept.
- **Smart-watch member rows** until the next materialisation, which removes them; the tool deletes
  none, since `member_count` would then be wrong.
- **Follows** (`company_watches`) are the users' own and are not touched. A followed company of
  either set loses its register name and falls back to the ad's employer name, or has none.
- **Dev backups:** no scheduled backup of the dev database is known; ad hoc dumps are not measured.
- **Logs:** the sync logs no row and the modes log nothing. The box's log lines from July are
  neither read nor claimed about.

`occupation_division_profiles` and the ad-hit tables are not copies of the register.

---

## 10. The sync on the box: switching it on, reading it, switching it off (#2403)

Three lines in the box's `deploy/.env` decide it. Without them the Worker makes no call to SCB and
reads no key.

| Line | What it does |
|---|---|
| `SCB_REGISTER_API_KEY_FILE=/run/worker-secrets/ScbRegister__ApiKey` | points the Worker at the key file |
| `SCB_REGISTER_KEY_EXPIRES_AT=<yyyy-MM-dd>` | the date `/admin` watches, from the key's row in `master-key-ops.md` §2 |
| `SCB_REGISTER_ENABLED=true` | the switch: `worker` acts on it, `api` only shows it |

**The key is Klas's.** He types it himself, at the script's prompt, in his own terminal, and nobody
asks him for it in a chat. An agent may check that the file exists and its size, never its content.
The file lies on `tmpfs`, in the directory only the Worker mounts. A reboot empties it, and the
inject script then asks for the key again with the other secrets, as long as the pointer is set.

Every `.env` edit and every recreate below is a box write with Klas's GO. What is read on the box is
counts, times and settings (CLAUDE.md §9.2).

### Pre-flight

Klas is shown every row, measured, before the key is placed (step 2 below). A row that does not hold
stops the activation.

| # | Condition | Measured by | Must read |
|---|---|---|---|
| 1 | The box runs a release that carries this section | `sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status`, and `grep -c SCB_REGISTER_ENABLED /opt/jobbliggaren/deploy/docker-compose.yml` | `consistent`, above 0 |
| 2 | Both sets of §9 are deleted | P1 | 2 |
| 3 | No smart-watch member lacks a register row, after a materialisation (05:30 UTC) later than the deletions | the member check of §9 "In dev" | 0 |
| 4 | The advertising-block paragraph is live | `curl -s https://jobbliggaren.se/villkor`, counting lines with "reklamspärr" | above 0 |
| 5 | `/foretag/bevakade` carries the source line (#2411) | `sudo git -C /opt/jobbliggaren merge-base --is-ancestor 6a9eb4cb1 HEAD && echo yes` | `yes` |
| 6 | SCB's answer on a rented server, SCB's role, the DPIA addendum, and where the server and the backup bucket are | ADR 0198, Amendment 2026-12-22, point 5 | recorded there |
| 7 | Nothing in the table is newer than the frozen copy | P2 | `2026-07-11 06:30:07.183651+00` |
| 8 | No run is recorded and none is in flight | P3, both queries | 0 and 0 |
| 9 | The job is on its weekly slot | P4 | `0 6 * * 6` and the coming Saturday |
| 10 | There is room for a new version of every row | P5, and `df -h /var/lib/docker` | free space many times the table |
| 11 | The containers are healthy | `sudo docker ps --format '{{.Names}} {{.Status}}'` | `(healthy)` where a check exists |

```bash
q() { sudo docker exec jobbliggaren-postgres psql -U postgres -d jobbliggaren -tAc "$1" </dev/null; }
# P1
q "SELECT count(*) FROM audit_log WHERE event_type = 'System.CompanyRegisterRowsDeleted'"
# P2
q "SELECT max(synced_at) FROM company_register"
# P3
q "SELECT count(*) FROM audit_log WHERE event_type = 'System.CompanyRegisterSynced'"
q "SELECT count(*) FROM hangfire.job WHERE statename = 'Processing' AND invocationdata::text LIKE '%ScbCompanyRegister%'"
# P4
q "SELECT max(value) FILTER (WHERE field = 'Cron'), max(value) FILTER (WHERE field = 'NextExecution') FROM hangfire.hash WHERE key = 'recurring-job:sync-scb-company-register'"
# P5
q "SELECT pg_size_pretty(pg_total_relation_size('company_register'))"
```

### Switching it on

**When:** on a Friday, or on a Saturday well before 06:00 UTC. Until the first run has completed the
card warns "Ingen avslutad körning de senaste 15 dygnen", so an earlier day only makes that warning longer.

1. **Advance the checkout** to the release and run the reconcile (`vps-deploy-stack.md` §3b).
2. ⛔ **Only Klas, in his own terminal:** place the key at the prompt
   `Value for ScbRegister__ApiKey (worker only):`. Nothing is echoed, and a value that does not have
   a key's shape is refused with nothing written.

   ```bash
   sudo JBL_INJECT_SCB_REGISTER=1 /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh
   ```
3. **The pointer and the date:** add the table's first two lines to `/opt/jobbliggaren/deploy/.env`.
   Never before step 2, since a pointer to an absent file stops the Worker. Steps 3 to 6 are done in
   one sitting: the hourly reconcile picks up an edited `.env` as well.
4. **Check** that it passes:

   ```bash
   sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-inject-secrets.sh --check
   ```
5. **The switch:** add the third line, and run `--check` again.
6. **Recreate `worker` and `api`** under the reconcile lock. Never `docker restart`, which does not
   re-read `.env`, and never without `--force-recreate`, which leaves the Worker on its old key when only
   the file has changed.

   ```bash
   sudo flock /run/jobbliggaren-reconcile.lock /bin/bash -c 'cd /opt/jobbliggaren/deploy && /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status && docker compose -f docker-compose.yml up -d --pull never --force-recreate worker api'
   ```
7. **Read back:** both containers `(healthy)`, and `true` from

   ```bash
   sudo docker exec jobbliggaren-worker printenv ScbRegister__Enabled
   ```

   Klas opens `/admin`. The row "Företagsregistret" no longer says that the sync is switched off, and
   it does not say that the key's date is missing.

**If the Worker does not come up,** count first, since the next recreate empties the log. Above 0
means that the key or its pointer is the cause:

```bash
sudo docker logs jobbliggaren-worker 2>&1 | grep -cE 'ScbRegister(:ApiKey|__ApiKey_FILE)'
```

Then remove the pointer line, set `SCB_REGISTER_ENABLED=false` and repeat step 6 at once: every
background job stands still while the Worker is down.

### The first run

It starts by itself at the next Saturday 06:00 UTC. Klas can start it from `/admin` instead, but
never so that it is in flight between 01:45 and 04:45 UTC (§1). A run in dev took 10.9 minutes
(2026-12-15). A recreate or a release that lands during a run stops it, so nothing is merged or
recreated around it.

While it runs, with `<start>` as the time it began, written as `2026-12-26T06:00:00Z`:

```bash
q "SELECT count(*) FROM company_register WHERE synced_at >= '<start>'"
sudo docker stats --no-stream --format '{{.MemUsage}}' jobbliggaren-worker
sudo docker logs --since '<start>' jobbliggaren-worker 2>&1 | grep -c '\[5722\]'
```

The first grows by whole batches. The second is read against the Worker's memory limit in the
compose file, since a run has not been measured under that limit. The third is 0 as long as SCB
has refused neither the key nor the rate.

When it is over, its outcome is read as sums over the one audit row, never the row:

```bash
q "SELECT count(*), max(occurred_at),
     count(*) FILTER (WHERE payload->>'SweepApplied' = 'true'),
     count(*) FILTER (WHERE payload->>'SweepSkipReason' LIKE 'source-stopped-%'),
     sum((payload->>'RowsUpserted')::int), sum((payload->>'RowsDeregistered')::int),
     sum((payload->>'RowsExcludedPersonnummerShaped')::int), sum((payload->>'RowsExcludedInvalid')::int),
     sum((payload->>'RowsExcludedLegalForm')::int), sum((payload->>'RowsExcludedNaturalPersonIdentity')::int),
     sum((payload->>'RowsMisrouted')::int), sum((payload->>'FailedLegalFormCount')::int)
   FROM audit_log WHERE event_type = 'System.CompanyRegisterSynced' AND occurred_at >= '<start>'"
```

**A complete run** reads: 1, its time, 1, 0, about as many upserted rows as dev's latest complete run
(ADR 0198, Amendment 2026-12-15 (2), point 9), the deregistered rows, and then six zeros. Queries 1
and 2 of §5 follow, and the personnummer check is 0. The card shows "Senaste körning" with the time
and nothing after it. The counts are entered in ADR 0198, Amendment 2026-12-22, point 6.

- The box has no earlier run to compare with, so the relative floor of §5 does not apply to the first
  one. The absolute floor, the completeness checks and the filter gate do.
- **No audit row an hour after the start:** the run did not complete. It threw, and is then among the
  failed jobs on `/admin`, or it was stopped. The rows it reached are kept and it deregistered
  nothing.
- **Another outcome:** the table of §5 names it and §6 handles it. After a 401 or 403, switch the
  sync off before the next Saturday.
- **Any personnummer-shaped row,** in the sums or in the check: switch the sync off and tell Klas at
  once.
- The smart watches see the refreshed register after the next materialisation (05:30 UTC). The member
  check is taken once more then: 0.
- **Klas alone** makes §5's check that the key is not in the log, against the Worker's log on the box:
  one number, and it is 0.

### What tells Klas that something is wrong

The row "Företagsregistret" and the attention list on `/admin`: a run that ended badly, no completed
run for more than eight days, and a key with 90 days or less left. A run that threw is also in the
failed-jobs line. The states and limits are `admin-service-observations.md` §2. **Nothing is sent**:
he sees it when he opens the page.

### Switching it off

1. Set `SCB_REGISTER_ENABLED=false` in `deploy/.env`.
2. Recreate `worker` and `api` (step 6 above). A run in flight is stopped and does not sweep.
3. Read back `false` (step 7 above). The card says "Synken är avstängd".

The register stays as the last run left it, and the job goes on firing as a no-op. To take the key
off the box too: remove the pointer line, recreate, and only then remove the file, since a pointer
whose file is gone stops the Worker at its next start.

```bash
sudo rm /run/jobbliggaren/worker-secrets/ScbRegister__ApiKey
```

### The key: expiry, renewal and suspected exposure

**Home of the date:** the key's row in `master-key-ops.md` §2. **Reader:** Klas. `/admin` warns from
90 days before the date. A key that SCB stops accepting earlier shows as "SCB nekade nyckeln" after
the next run.

**Renewal:**

1. Klas gets a new key from SCB. What SCB requires for that, and whether the old key goes on working
   beside the new one, is not known, so he asks SCB when the warning comes.
2. With no run in flight, the old file is removed, since the script skips a file that is there, and
   he places the new key at once (step 2 above).
3. The new date is written in `SCB_REGISTER_KEY_EXPIRES_AT` and in the row in `master-key-ops.md`, in
   the same sitting. A new date without a new key hides the expiry.
4. `--check`, recreate, read back (steps 4, 6 and 7), and read the next Saturday's run.
5. Klas replaces the key file on his own machine as well, for dev.

**Suspected exposure** (the value in a chat, a transcript, a log, a commit or a file it does not
belong in, or a suspected intrusion on the box or in the worker image): the same day, the sync is
switched off and the key is taken off the box as above, and Klas has SCB withdraw it. How SCB does
that is not known. Then a renewal.
