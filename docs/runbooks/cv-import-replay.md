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
6. **The never-proposed membership is the previous `Completed` run's, or security-auditor has answered for the change in writing.**
   Read the digest in `NeverProposedSkillConceptsArtefactTests.TheMembership_IsTheSignedOne` in the repository, never on the box, at
   the commit you will state and at the previous `Completed` run's commit. A commit with no artefact is a different membership. If
   they differ, there is no run until her written answer, given at her review of the membership change (L3-4), says whether the two
   releases otherwise read skills alike. `584d0d3a0` has no artefact, so this gate applies to the first run after the 2026-12-06
   line.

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
| `processed`, `skippedNoKey`, `failedOpen`, `failedAnalysis`, `failedTimedOut` | Add up to `eligible`. `failedOpen` is a file that was no longer eligible when its bytes were read, or whose envelope or owner's key did not open. From the first release with ADR 0197's Amendment of 2026-12-27, the files the import refuses are here: one whose reader reached its deadline in `failedTimedOut`, and one whose reader stopped, that has too many pages, more text than the reader takes, or a text longer than a CV may be in `failedAnalysis`. Before it they were processed: the last kind under the class of its Skills section, the others under `noUsableText`. |
| `personnummerFoundNowCleanAtImport` | Files the import stored as clean in which this release's extraction finds a personnummer. A file that is not `processed` is not in it. |
| `skillsSection` | `noUsableText`, `notFound`, `degraded`, `readUnresolved`, `readResolved`; they add up to `processed`. They describe the declared Skills section only, never the reserve (ADR 0210). |
| `skillProposalsEmpty` / `NonEmpty`, `occupationProposalsEmpty` / `NonEmpty` | What the chain proposes now. For skills that includes the reserve, from the first release with ADR 0210. |
| `occupationTransitions` | Now against the stored occupation proposals: `nonEmptyToEmpty`, and `noParseRow` where the import's parse row is gone. The stored side is behind the never-proposed filter (ADR 0197, Amendment 2026-12-23): it is non-empty only when the stored list holds at least one group that may be proposed. |
| `skillTransitions` | `nonEmptyToEmpty` and `noParseRow` only (security-auditor's allowance under D6, 2026-12-14). The stored side is behind the never-proposed filter (K3 (A)): it is non-empty only when the stored list holds at least one concept that may be proposed. |

**For skills, `nonEmptyToEmpty` above zero is a regression** of the release under measure: fix forward or revert in the same session
(senior-cto-advisor, Addendum 1 to the #2365 ruling). **For occupations it is read against the previous line** (Klas, 2026-12-24;
gate G0b below).

A total is a count of files. It may be written down, in an issue or a PR too. The whole line goes in the processing register's run
log and to Klas in chat. Nothing else comes out of a run, and nothing else is read from the box for it.

**No figure is formed across a membership boundary** (security-auditor, P3, 2026-12-14; the boundary is defined below). Nobody
computes a figure from skill-dependent members of lines on both sides of one, and such a figure is written down nowhere: not in the
register, an issue, a PR, a commit, the chat, a review or memory.

## Comparing a line with the one before it

senior-cto-advisor's rule of 2026-12-14 (ADR 0197, Amendment 2026-12-14). The skills `nonEmptyToEmpty` is read
within one run and needs no earlier line. Everything else below is about two lines.

**The boundary.** Two lines lie across a boundary when their stated commits carry different never-proposed memberships. The
membership is the digest pinned in `NeverProposedSkillConceptsArtefactTests.TheMembership_IsTheSignedOne`, read from the repository
at each commit and never from the box. A commit with no artefact counts as a different membership. The 2026-12-06 line
(`584d0d3a0`) has none, so it is the last line of the unfiltered instrument, and the first line after it is the first of the
filtered one. "The previous line" is always the previous `Completed` line: a `BelowFloor` or `Failed` line has no totals. The
boundary is also a run gate: gate 6 under "Before a run". A change to `skill-additions.v30.json` (ADR 0213) is no boundary, and
a rise in `skillProposalsNonEmpty` after one is expected.

**The allowance, A.** The previous line's `cohort` minus its `processed`: files of that cohort that reached no outcome class. For
the 2026-12-06 line, A is 0.

From the first line with ADR 0197's Amendment of 2026-12-27, a file the import refuses is not `processed`. In that first line, G3 is
therefore read against the files the release before it already refused: such a file is no regression. And a file that is refused in
every run counts in A in every later comparison, where it lets one real loss per file pass the gates that add A.

**Validity.** `cohort` must not exceed the previous line's `cohort`. The cutoff is code, so a cohort can only shrink. If it rises,
nothing is compared and it goes to Klas (below).

**The gates.** Each is a regression of the release under measure: fix forward or revert in the same session.

| Gate | Fires when | Against the 2026-12-06 line |
|---|---|---|
| G0a, skills | `skillTransitions.nonEmptyToEmpty` is above zero | within the run |
| G0b, occupations | `occupationTransitions.nonEmptyToEmpty` is above the previous value plus A | not across the occupation boundary |
| G1, a lost section | `noUsableText + notFound + degraded` is above the previous sum plus A | above 34 |
| G2, lost occupations | `occupationProposalsEmpty` is above the previous value plus A | above 23 |
| G3, the chain no longer completes | `failedAnalysis + failedTimedOut` is above A | above 0 |
| G4, a declared section that no longer resolves | `noUsableText + notFound + degraded + readUnresolved` is above the previous sum plus A | not across a boundary |
| G5, lost skill proposals | `skillProposalsEmpty` is above the previous value plus A | not across a boundary |

G4 and G5 apply only between two lines on the same side of a boundary. A gate that fires is certain: a file that leaves the cohort and a
file that gains both lower these counts. A gate that does not fire does not prove there was no loss.

**What is not compared across a boundary:** `readUnresolved` and `readResolved` each alone, and `skillProposalsEmpty` and
`skillProposalsNonEmpty`. The 2026-12-06 line's `skillTransitions` `emptyToNonEmpty`, `stayedEmpty` and `stayedNonEmpty` have no
counterpart in a later line. No figure is formed from any of them across a boundary (P3). Every other field compares as it stands;
the sections read with entries compare as `processed − (noUsableText + notFound + degraded)`. From the second line on one side of a
boundary, every field compares again.

**Under the filter**, `readResolved` is a Skills section with entries, at least one of which resolves to a concept that may be
proposed, and `readUnresolved` one with entries, none of which does.

**The reserve** (ADR 0210; ADR 0197, Amendment 2026-12-24 (ADR 0210)). When the declared Skills section gives
nothing that may be proposed, the import proposes skills from the text about the user's own work.

- **Before that release,** in a filtered line, a file had skill proposals exactly when its section was `readResolved`, so
  `skillProposalsEmpty` equals G4's sum. That sum is the baseline G4 compares with.
- **From that release on,** a file whose proposals all come from the reserve stays `notFound`, `degraded` or `readUnresolved`
  and counts in `skillProposalsNonEmpty`. Within one line, `skillProposalsNonEmpty − readResolved` is the number of such files.
- **Why G4 reads the sum:** the reserve can hide a lost reading of the declared section from G0a and G5.
- **It is no boundary.** The skills members compare across that release as they stand. A rise in `skillProposalsNonEmpty` there
  is the reserve's effect together with any better reading; a rise in `readResolved` is better reading alone.

**Expected, and no gate:** `notFound` falls and `processed − (noUsableText + notFound + degraded)`, the sections read with entries,
rises when a release reads more sections.

**The skills fix signal, and no gate.** Between two lines on the same side of a boundary, `skillProposalsNonEmpty` above the previous
value plus A is certain: a file the previous line counted without skill proposals now has some. It is net of losses and departures,
so if it does not fire, that proves nothing. `skillTransitions` carries no `emptyToNonEmpty`, so this is the skills fix signal.

**Attribution under G0a.** A skills `nonEmptyToEmpty` in a filtered line can be a file whose stored proposals mixed a never-proposed
concept with another, where an earlier release lost the other one: the unfiltered instrument could not see that loss. The gate
fires as written. Revert is the remedy once the cause is shown to be the release under measure, and otherwise fix forward. The
cause is shown on the code and the corpus, never by a further read of the box and never by a figure formed across the boundary (P3).

**The occupation boundary** (senior-cto-advisor, 2026-12-15; ADR 0197, Amendments 2026-12-15 (#2367) and (#2418)). A boundary of
its own, beside the one above, with **five keys**. Two lines lie across it when their stated commits differ in at least one of them:
the head-rule, source-policy, proposal-rule, word or title-form digest. The head-rule digest is the one pinned in
`OccupationNameHeadRuleArtefactTests.TheRule_IsTheRecordedOne`; the source-policy digest is the one pinned in
`OccupationDerivationSourcesTests.ThePolicy_IsTheRecordedOne` (ADR 0202); the proposal-rule digest is the one pinned in
`ProposableOccupationsTests.TheRule_IsTheRecordedOne` (ADR 0197, Amendment 2026-12-23, and the two of 2026-12-24 on the list of occupations that are never proposed); the word digest is the one pinned in
`OccupationWordsArtefactTests.TheWords_AreTheRecordedOnes` and the title-form digest the one pinned in
`OccupationTitleFormTests.TheForm_IsTheRecordedOne` (both ADR 0180, Amendment 2026-12-24). Each is read from the repository at each
commit and never from the box. A commit with no artefact counts as a different rule, and a commit with no source-policy pin counts as a
different policy: `bb1e8e325` and every earlier commit have no head-rule artefact, so every line made before the head bound lies
across it from a line made after; `d0c4e04de` and every earlier commit have no source-policy pin, so every line made before the
policy change lies across it from a line made after; `3dbf6cfac` and every earlier commit have no proposal-rule pin, so every line
made before that rule lies across it from a line made after; a commit without
`occupation-words.v30.json` and `occupation-title-form.v1.json` counts as different words and a different form, so every line made
before them lies across it from a line made after. The head-rule and word files carry `taxonomyVersion`, so a snapshot refresh is a
boundary too. "The previous line" is the previous `Completed` line, as above.

- **G2 is not compared across it.** It applies again from the second line on one side of the boundary.
- **No figure is formed across it** from `occupationTransitions`, `occupationProposalsEmpty` or `occupationProposalsNonEmpty` of
  lines on both sides, and such a figure is written down nowhere (the occupation analogue of P3; approved by
  security-auditor on 2026-12-23).
- **An earlier line's `occupationTransitions` `emptyToNonEmpty`, `stayedEmpty` and `stayedNonEmpty`** have no counterpart in a
  line made after the Amendment of 2026-12-23. The fix signal for occupations is `occupationProposalsNonEmpty`, between two lines
  on the same side.
- **It covers proposals, not years.** The years pass is not in the replay's container, so a replay line says nothing about years.
- **G0b is not compared across it** (Klas, 2026-12-24; ADR 0197, Amendment 2026-12-24). The first line on one side of the boundary
  is the new baseline: write its `nonEmptyToEmpty` for occupations down, and it fires nothing. From the second line on that side, G0b
  applies. This holds for every later change that makes the occupation proposals stricter on purpose, once its PR has moved one of
  the pinned digests the boundary reads.
- **What the first line cannot show.** A real loss of occupation proposals that arrives together with such a change is not told
  apart from the change. G0a, G1 and G3 still apply to that line, and the change's own tests are the evidence for the rest.
- **A stored list that rests only on a role name without a trade** ("Teamledare") passes the stored side's filter and gets no
  proposal now, so it is counted in the occupations' `nonEmptyToEmpty`. That is intended (ADR 0197, Amendment 2026-12-23).

## What is escalated to Klas

Each of these, before anything else is done with the run:

- `personnummerFoundNowCleanAtImport` above zero: a stored file holds a personnummer the import did not flag. The first run
  after a change that makes the reader read more of a file (#2556) can show it for files from before the change.
- `skippedNoKey` or `excludedOwnerMissing` above zero: files without their owner's key or without their owner. The account deletion removes
  keys, files and owner in one transaction, so either number points at a fault in that cascade.
- `cohort` above the previous line's `cohort`, whatever the size of the rise: the cutoff is fixed, so no later run can hold more
  files than an earlier one. Nothing is compared until it is explained.

## After a run

1. **The processing register's run log** (the entry "Original-CV-filer"; the register is local and never committed, ADR 0072): the
   date, Klas's GO word for word, the release, and the run line. That entry is the durable record; the audit rows expire with the
   audit log's retention.
2. The run left two rows in `audit_log`, `System.CvImportReplayStarted` and `System.CvImportReplayCompleted`, with the run id as
   their aggregate id. A start row without its end row means the process was killed (out of memory, `SIGKILL`), or the end row could
   not be written, in which case the run line says `Failed`; say so in the run log. On `docker stop` the run stops at its next file and writes its end row, if it gets there within the stop's grace period.
3. Compare with the previous line under "Comparing a line with the one before it", and write each gate's outcome, G0a to G3, and G4 and G5
   where they apply, in the run log's notes. The series never extends any retention: a file its owner deleted, or the retention sweep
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
