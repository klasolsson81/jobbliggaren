# The counts-only replay of the CV import (#2365, ADR 0197)

**What it is.** One operations command that reads every stored original CV file at a fixed cutoff through the current release's
import chain, in memory, and prints **one line of totals**. It writes two audit rows and nothing else, and nothing to any user's row.
Its purpose is to find and correct faults in the CV import, and its totals are used for nothing else.

**What it is for.** A fix to the import is measured on the form of every upload, not on one file: after a release, a run shows how
many stored originals now give skill and occupation proposals, and whether any that gave some gives none.

**What it is not.** It is not a job, has no schedule and no endpoint, and nothing starts it but the command below. It does not
recompute or store anything for a user: an earlier import keeps the proposals it got.

## Before a run: every gate, every time

1. **Klas's own GO for this run**, in his words. A GO for one run is not a GO for the next (CLAUDE.md §9.2).
2. **The policy and the terms are live** (security-auditor's L8a-13, parts 1 to 3, and Klas's answer of 2026-12-01 on the terms
   sentence). The GO covers an anonymous read of the live `/integritet` and `/villkor`: write down the version and the sentence that
   names this purpose. Until that change is live, no run.
3. **No master-key rotation is under way.**
4. **The release is the one you mean to measure.** Read it on the box:
   ```bash
   sudo /opt/jobbliggaren/deploy/systemd/jobbliggaren-reconcile.sh --status
   ```
   The verdict must be `consistent`. Its source commit is what you state in the command.
5. **The host has room.** The service is limited to 1024 MiB and one CPU.

security-auditor's Blocker on informing the people who uploaded before the policy change is not a gate that can be met here: it
stands (ADR 0197).

## The command

```bash
sudo flock /run/jobbliggaren-reconcile.lock docker compose -f /opt/jobbliggaren/deploy/docker-compose.yml --profile ops run --rm --pull never \
  -e CV_REPLAY_RELEASE_COMMIT=<the source commit --status printed> \
  cv-import-replay
```

- **`--rm` is load-bearing.** The log driver keeps a container's stdout and stderr until the container is removed.
- The commit is the run's one argument, and it is **stated**: the images carry no revision label, so the tool cannot measure it.
  Seven to forty hexadecimal characters; anything else is refused and never echoed.
- The cutoff is not an argument. Every run of the series reads the originals captured at or before `2026-12-01T00:00:00Z`
  (`CvImportReplayPolicy.Cutoff`). Moving it is a reviewed code change.
- The lock keeps a reconcile from recreating containers under the run.

## Reading the line

The run prints exactly one line, `JBL_CV_IMPORT_REPLAY {json}`, and exits 0, or 1 when `result` is `Failed`.

| Field | Meaning |
|---|---|
| `runId`, `startedAt`, `completedAt`, `cutoff`, `statedReleaseCommit` | The run's identity. |
| `result` | `Completed`, `BelowFloor` or `Failed`. |
| `failure` | For a failed run, the type name of the exception, and nothing else of it. |
| `totals` | Present for `Completed` only. |

`BelowFloor` means fewer than 10 files were eligible, or fewer than 10 reached an outcome. No total is reported then, and none for a
failed run: a partial count could be subtracted from a later run to one person's file.

The totals of a completed run:

| Field | Meaning |
|---|---|
| `cohort` | Stored originals at the cutoff. |
| `excludedPnrFlagged`, `excludedDiscardedParse`, `excludedOwnerMissing`, `excludedOwnerDeleting` | Never opened. Counted in that order of precedence, so with `eligible` they add up to `cohort`. |
| `eligible` | What the run set out to read. |
| `processed`, `skippedNoKey`, `failedOpen`, `failedAnalysis`, `failedTimedOut` | Add up to `eligible`. `failedOpen` is a file that was no longer eligible when its bytes were read, or whose envelope or owner's key did not open. |
| `personnummerFoundNowCleanAtImport` | Files the import stored as clean in which this release's extraction finds a personnummer. |
| `skillsSection` | `noUsableText`, `notFound`, `degraded`, `readUnresolved`, `readResolved`; they add up to `processed`. |
| `skillProposalsEmpty` / `NonEmpty`, `occupationProposalsEmpty` / `NonEmpty` | What the chain proposes now. |
| `skillTransitions`, `occupationTransitions` | Now against what the import stored: `emptyToNonEmpty`, `nonEmptyToEmpty`, `stayedEmpty`, `stayedNonEmpty`, and `noParseRow` where the import's parse row is gone. |

**`nonEmptyToEmpty` above zero is a regression** of the release under measure: fix forward or revert in the same session
(senior-cto-advisor, Addendum 1 to the #2365 ruling).

A total is a count of files. It may be written down, in an issue or a PR too. Nothing else comes out of a run, and nothing else is
read from the box for it.

## What is escalated to Klas

Each of these, when above zero, before anything else is done with the run:

- `personnummerFoundNowCleanAtImport`: a stored file holds a personnummer the import did not flag.
- `skippedNoKey` or `excludedOwnerMissing`: files without their owner's key or without their owner. The account deletion removes
  keys, files and owner in one transaction, so either number points at a fault in that cascade.

## After a run

1. **The processing register's run log** (the entry "Original-CV-filer"): the date, Klas's GO word for word, the release, and the
   run line. That entry is the durable record; the audit rows expire with the audit log's retention.
2. The run left two rows in `audit_log`, `System.CvImportReplayStarted` and `System.CvImportReplayCompleted`, with the run id as
   their aggregate id. A start row without its end row means the process was killed (out of memory, `SIGKILL`), or the end row could
   not be written, in which case the run line says `Failed`; say so in the run log. On `docker stop` the run stops at its next file and writes its end row, if it gets there within the stop's grace period.
3. Compare with the run before it. The series never extends any retention: a file its owner deleted, or the retention sweep
   removed, is simply no longer in the cohort.

## If the run is refused or fails

| The line says | It means |
|---|---|
| `result: Failed`, `statedReleaseCommit: null`, `failure: System.FormatException` | The commit was not a commit id. Nothing was read. |
| `result: Failed`, `statedReleaseCommit: null`, another `failure` | The run could not be composed: a missing key file, an unusable master key. Nothing was read. |
| `result: Failed` with a commit and no start row in `audit_log` | The run stopped before its start row: the instrument check failed (the seeded taxonomy is not the one this release embeds), or the start row could not be written. No stored original was read. |
| `result: Failed` with a commit and both rows | The run started and stopped. No total is reported. |

Only the type name of a failure is ever printed. Do not go looking for the message in a container log: there is none, by design.

## After the PR that adds this merges

The service is declared in `deploy/docker-compose.yml`, and the reconcile script binds it to the release's `migrate` image. Both
reach the box with the checkout advance of the release path (`vps-deploy-stack.md`). Nothing starts the service then: it is under
the `ops` profile.

**That advance recreates the Postgres container, once.** The service has an internal network of its own, and postgres joins it, so
postgres's definition changes (measured 2026-12-01: `docker compose config --hash postgres` differs between the base file and this
one). The first reconcile after the checkout advance therefore stops and starts the production database. Choose the moment for the
advance with that in mind, and read `--status` afterwards.

**The new bridge, `br-jp-14`, has no host forwarding rule.** `redis-service-boundaries.md` (Network integration) requires the host's
forwarding policy to be prepared for every new bridge, and adding a rule is a write on the box under Klas's own GO. Whether the box
needs one is read on the box before the first run, and that reading stays out of this repository, as that runbook says. A run that
cannot reach Postgres ends as `Failed`, with no totals.
