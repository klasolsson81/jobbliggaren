# ADR 0197 — The CV import is replayed over every stored original by one counts-only operations command: one scope and one existing key per owner, the import's own chain, one run line, two audit rows, and a floor under every total

**Date:** 2026-12-01
**Status:** Accepted 2026-12-01 for the build, on Klas's answers K1, G1 and the terms-sentence answer (*Klas's decisions*). It is not a GO to run the replay, and nothing in it says a run is allowed: every run needs Klas's own GO (*Run gates*, none of which this PR meets). It does not close security-auditor's standing Blocker on the information to earlier uploaders, which has a section of its own and is not resolved by being recorded. The PR that carries it carries `blocked`, `agents-done` is never set on it, and Klas merges it himself.
**Deciders:** Klas Olsson (controller and product owner), by K1, K2, G1 and the terms-sentence answer, quoted word for word under *Klas's decisions* ·
`senior-cto-advisor` (Addendum 1 to the #2365 ruling, Decision 7 of 2026-11-30: L8a is built as its own PR and L8b is not, `docs/reviews/2026-11-30-2365-senior-cto-advisor.md`; local and gitignored) ·
conditions set by `security-auditor` (her pre-code sitting on L3 and L8a of 2026-11-30 with its Tillägg 1: G1, G2 and L8a-1 to L8a-15, `docs/reviews/2026-11-30-2365-l3-l8a-security-auditor.md`; her pre-code sitting on this design of 2026-12-01: M1 to M7 and m1 to m9, and her answers to five follow-up questions, `docs/reviews/2026-12-01-2365-l8a-precode-security-auditor.md`; both local and gitignored). **She has not approved this PR, and she does not sign the information leg** (*security-auditor's standing Blocker*) ·
`dotnet-architect` (pre-code sitting of 2026-12-01: V1 to V12 and N1 to N5, `docs/reviews/2026-12-01-2365-l8a-precode-dotnet-architect.md`; local and gitignored)
**Amends:** nothing in substance. Four ADRs get a dated amendment section for what this one adds to them: ADR 0033 (a mode that runs application logic and holds a key), ADR 0035 (the audit port consumed outside Hangfire, as a pair of rows, with a fail-closed start row), ADR 0049 (a second operations service that mounts the master key, and an unwrap-only path) and, as a local file, ADR 0100 (the opener's second class of caller).
**Amended:** 2026-12-06 (#2365 PR K, K3 (A)): what D2, D3 and D12 say about the chain's ports, the handler's constructor and the module's registrations, by the dated section at the end.
**Amended:** 2026-12-14 (#2365, the replay comparison): what D4, D6 and D13 say about the cohort statement's skills boolean, the skills transitions and the pins, what the 2026-12-06 "D3 now" says about the stored side, and how a filtered line is read against the unfiltered 2026-12-06 line, by the dated section at the end.
**Amended:** 2026-12-15 (#2367, ADR 0201): how a line is read across the occupation rule boundary, G0's occupation half as Klas's open question with its run gate, and what D3 and D12 say about the chain's registrations, by the dated section at the end.
**Amended:** 2026-12-24 (#2365): Klas's answer to G0's occupation half and its follow-up question, which ends run gate 7, by the dated section at the end.
**Amended:** 2026-12-24 (#2365, ADR 0210): what D2 and D3 say about the chain's ports, and how the skills members and G4 are read now that an import can propose skills its Skills section did not give, by the dated section at the end.
**Amended:** 2026-12-24 (#2365, #2213, ADR 0180): the occupation boundary has five keys, by the dated section at the end.
**Related:** [#2365](https://github.com/klasolsson81/jobbliggaren/issues/2365) (L8a is its measurement leg) · the base commit `d93236624` (#2371) · PR #2372 (merged 2026-12-01; the follow-up in D12 was gated on it) · #659 (the DPIA of the original-file store) · ADR 0033 · ADR 0035 · ADR 0049 · ADR 0100 · ADR 0101 (the DPIA #659 ruling) · ADR 0071 (deterministic engines, no AI) · ADR 0074 (Invariant 1, the personnummer guard) · ADR 0079 · ADR 0040 · ADR 0009 (not burdened, D3) · ADR 0154 (the merge is the deploy) · CLAUDE.md §9.2, §9.6, §12
**Measured against:** branch `feat/2365-cv-import-replay` in the worktree `C:/DOTNET-UTB/JobbPilot/.claude/worktrees/nifty-jennings-da25fb`, begun on `d93236624` and brought up to `b91debddc` (`origin/main`) before its first commit; the working tree (staged and modified files) read on 2026-12-01 before any commit of this PR existed, so no head is named. The numbers under *Evidence* are dated, and are the driving session's unless a row says otherwise.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The decisions are Klas's, the shape is the CTO ruling's, and the conditions are `security-auditor`'s and `dotnet-architect`'s. Each is restated here because the review files are gitignored local files that a fresh worktree does not have. Klas's words and the standing Blocker are quoted exactly, in Swedish. The code facts were read in the working tree named above, not at a commit. Where the build differs from the design file `docs/reviews/2026-12-01-2365-l8a-design.md` (revision 1), the code is what this ADR records (*Where the build differs from the design*). Nothing was run for this ADR: the test and measurement readings are the driving session's of 2026-12-01 and are dated, not live numbers.
>
> **Numbering.** 0197 was verified free on 2026-12-01 by the driving session. 0196 is taken by another session's worktree (`resume-router-incomplete-content-948a77`, `0196-the-automatic-save-keeps-…`), and 0197 is free on `origin/main` (head `b91debddc`), in every open PR and in every worktree. `adr-keeper` did not re-run that check. The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190–0195).

---

## Context

A fix to the CV import is a claim about uploads, and one file is a sample of one. senior-cto-advisor, Addendum 1 of 2026-11-30: Klas's own form appears in 2 of 36 failing PDFs, and the largest class, 19 imports with two list headings read and no skills heading, has a shape nobody has seen. A fix whose claim covers all failing uploads must be measured on all of them, and the originals that already worked must be shown not to break. Synthetic forms are a guess at that population.

1. **Who may read.** CLAUDE.md §9.2 limits what an agent may read from the production box: no row of a table that holds personal data, no decrypted content. It does not forbid the application from processing data, and the rule's own text admits a step that prints only what class (a) allows. So the agent never sees content: the application reads, and it prints counts (the CTO's ground for L8a).
2. **What exists.** The stored originals (`resume_files`) are sealed under the owner's own key (Form C, ADR 0100). The opener is owner-bound: it opens only under the key of the owner the scope is bound to. `ParsedResumeRetentionJob` runs across users and deliberately leaves the ciphertext unread. `Jobbliggaren.Migrate` holds no key except in the `rewrap-master-key` mode (ADR 0049's 2026-08-09 amendment). No path decrypts one user's original on behalf of the system. L8a adds one, and that is why the CTO gave it a PR of its own and the §12 security clause: a measuring instrument is a separate change reason from a parser fix, and putting it in the fix's PR would hold the live fix behind a legal question.
3. **What it is not.** L8b, recomputing and writing proposals for earlier imports, is not built: nothing would read what it writes, a promoted parse row is deleted after 30 days so most results would have no row to land in, and ADR 0040 leaves the re-derivation trigger undecided, which is Klas's product decision. L8a writes nothing to any user's row and changes nothing a user sees.
4. **The legal frame, and where it stops.** security-auditor's assessment of 2026-11-30 (C-77/21 Digi): testing and correcting the import is a purpose of its own, examined under Art. 6(4), and it is compatible further processing on Art. 6(1)(b) only if the policy is changed, existing uploaders are informed before the first run (Art. 13(3)), and consent-bound originals are excluded. Klas decided that existing uploaders are not informed. Her Blocker on that follows from it, and it stands. This ADR records both positions and reconciles neither.
5. **Why an ADR.** The replay is a decryption path across users that did not exist, a new kind of Migrate mode, a second reader of plaintext (so two sentences of the DPIA #659 basis become false), and it changes what four earlier ADRs say. AGENTS.md §8 point 9.

## Decision

**One operations command, `Jobbliggaren.Migrate replay-cv-import`, started only by the compose service `cv-import-replay` under profile `ops`, reads every stored original captured at or before a checked-in cutoff. It reads one owner at a time, in a scope of its own that holds that owner's existing key and no other, through the very chain the import runs (`CvImportAnalysis`). It prints one line of integers and class names (`JBL_CV_IMPORT_REPLAY`), and writes two audit rows, a start row before any table with personal data is read and an end row after the last scope has closed, and nothing to any user's row. No total is reported for a run that fails, for a run under the floor of 10 files at either of two checks, or for a run whose end row could not be written. The cutoff, the floor and the per-file limit are code. Every run needs Klas's own GO, none is given by this ADR, and the standing Blocker is not closed by it.**

### D1 — Host and layers: a mode of `Jobbliggaren.Migrate`, one compose service, and a split that follows what each part needs

- The mode `replay-cv-import` (`CvImportReplayMode`, `CvImportReplayInputs`) sits beside `rewrap-master-key`; `Program.cs` gets one arm and the usage text gets the mode's name. It is not a Hangfire job, not a hosted service, not a Mediator message, and has no endpoint.
- **The run's one argument is the stated release commit**, `CV_REPLAY_RELEASE_COMMIT`: 7 to 40 hexadecimal characters, kept in lower case, never echoed as the raw environment string. The images carry no revision label, so the commit is stated by the operator and never measured; the runbook compares it with the box's `--status`, and the record and the register call it "stated". The other inputs are the app connection string and the master key with its id, resolved through `MigrateEnv`'s `_FILE` seam.
- **Application** (`Resumes/Replay/`): `CvImportReplayRunner` orchestrates the whole run in one order: the instrument check, the start row, the cohort and the first floor, the owner loop, the second floor, the totals, the end row. `CvImportReplayClassifier` is pure and reads an analysis down to classes. Also `CvImportReplayRecord`, `CvImportReplayTotals` and `CvImportReplayLine`, the two audit events, and four ports: `ICvImportReplayPreflight`, `ICvImportReplayCohort`, `ICvImportReplayOwnerReplayer` and `ICvImportReplayAuditTrail`. The runner is a plain class with no Mediator, no logger and no auditor in its constructor.
- **Infrastructure** (`Resumes/Replay/`, `Resumes/Import/`, `Security/`): only what needs EF, SQL or an internal crypto type: the port implementations, `CvImportOwnerSession`, `CvImportReplayRegistration`, `CvImportReplaySql` and `ExistingDataKeyWarmer`, and, for the chain the hosts share with the replay, `CvImportChainRegistration` in `Resumes/Import/`.
- **Migrate:** reads the environment, composes, prints one line and sets the exit code: 0 for `Completed` and `BelowFloor`, 1 for `Failed`.
- **Why not one layer** (dotnet-architect): everything in Infrastructure would make the floors and the partitions testable only with a database; everything in Application is impossible because `ScopedUserDataKeyCache`, the warmer and `AppDbContext` are internal to Infrastructure. The port across the boundary returns classes and yes/no values and never a byte. Plaintext exists in one type, `CvImportOwnerSession`.

### D2 — One chain: `CvImportAnalysis`

- `CvImportAnalysis` is a `public sealed class` over four ports (`ICvTextExtractor`, `IResumeSegmenter`, `IOccupationCodeDeriver`, `ISkillResolver`). It runs extract, the personnummer scan of the extracted text (ADR 0074 Invariant 1), segment (or a Failed confidence where extraction gave no usable text), occupation candidates (the education-first union, at most 40 sources), and skill proposals. It was moved out of `ImportResumeCommandHandler`, which now calls it, so the replay cannot measure something the import does not do.
- It takes no file name, no clock and no logger. Its result, `CvImportAnalysisResult`, is a class whose `ToString` is its type name, so a format string that reaches it prints no CV text.
- The handler keeps what is the import's own: the file-kind gate (a validation the user sees), the layout metrics, the file-name personnummer scan and the folding of both scans into `PersonnummerScanOutcome`, the experience years and gaps, the aggregate, the capture of the original and the consent-capture audit.
- **The handler's constructor is unchanged.** It builds `CvImportAnalysis` inside `Handle` (dotnet-architect V1), so no caller that constructs the handler by hand and no existing test of the handler is edited. The driving session's reading of 2026-12-01 is that the handler's 58 existing tests pass unedited against the shared chain (*Evidence*). Two architecture pins that name the file where a thing is read were edited, because that file changed: `ExtractionProvenanceStaysAtImportTests` (the provenance types are now named by `CvImportAnalysis`, in `Application/Resumes/Import/`) and `PersonnummerGapProfileCallSiteTests` (the body scan is `CvImportAnalysis`'s call site, the file-name scan stays the handler's; seven invocations as before, in seven files). A test that had failed on call order would have meant the chain was not moved unchanged, and the order in the code would have been corrected, never the test.

### D3 — The replay's container: what it holds, and what it never holds

`AddCvImportReplay(appConnectionString, fieldEncryption)` composes the replay's own `ServiceCollection` from nothing. It never calls `AddPersistence`, `AddJobSources` or `AddMatchingEngine`, so what a replay can do is what is listed here.

- **It holds:** `NullLoggerFactory` as the logger factory and `NullLogger<>` as `ILogger<>`; the clock; one `AppDbContext` on the read-only connection below, without either field-encryption interceptor; `LocalDataKeyProvider`, constructed eagerly so that a master key the provider refuses stops the run before its start row; `IBinaryFieldEncryptor`; and, scoped, `ScopedUserDataKeyCache`, `ICurrentDataOwner`, `IBinaryFieldOpener` (the owner-bound one, unchanged), `ExistingDataKeyWarmer` and `CvImportOwnerSession`. For the chain it holds `AddCvParsing`, `AddTextAnalysis`, `AddCvImportChain` and `CvImportAnalysis`; then the preflight, the cohort reader, the owner replayer and the runner.
- **It never holds** (`CvImportReplayCompositionTests`): `IUserDataKeyStore`, the only way to create a key; `IBinaryFieldSealer`; `IAppDbContext`, so no Application code can reach the database in a replay and ADR 0009's rule is not burdened; either interceptor; `ISystemEventAuditor`; `ICvImportReplayAuditTrail`, which is handed to the runner as an argument and never resolved; `IMediator`, `ISender` and `IPublisher`; `IHostedService`; any `ILoggerProvider`; any `IValidateOptions<>` (without a host none would run, so the registration validates by hand: a provider other than empty or `Local`, and an unusable master key, are refused before anything is composed). It registers exactly one `AppDbContext`, and it builds with `ValidateOnBuild` and `ValidateScopes`.
- **The connection** is built from the app's with `NpgsqlConnectionStringBuilder`. A string that already carries `Options` is refused; a string that enables `IncludeErrorDetail` is refused too (with error detail on, a database error quotes the row it failed on); `Options` is set to `-c default_transaction_read_only=on`, `ApplicationName` to `jbl-cv-import-replay`, and GSS encryption is switched off for both connections (Npgsql otherwise tries it first, and in an image without the Kerberos library the runtime prints that it could not load it, on stderr and outside every logger; measured in the service's container on 2026-12-01, *Evidence*). **This setting is a guard against an accidental write and not a boundary: the role itself, `jobbliggaren_app`, has DML and can set the parameter back.** A test over the context an owner's scope resolves shows a write refused with SQLSTATE 25006. The audit rows are written on a different connection (D8).

### D4 — The cohort, in one statement, before any decryption; the file's eligibility is checked again at the read

- **Cohort:** `resume_files.created_at <= cutoff`, with no lower bound. **Four exclusions**, counted with precedence so they partition the cohort: (1) `pnr_flagged`; (2) the parse row's status is `Discarded`; (3) the owner row is missing; (4) the owner's `job_seekers.deleted_at` is set. Eligible is the cohort minus the four. The parse row is joined without its soft-delete filter, because a discarded or promoted row is soft-deleted and is still the row the import wrote.
- **One statement, so one snapshot:** two statements could read different states and fail the partition check falsely. Each row carries its exclusion; an excluded file's row carries no id. For an eligible file the work list holds its file id and owner id (both used inside the process and never printed), its content type, and three booleans read by SQL from the parse row: the row exists, `skill_proposals` is a non-empty array, `occupation_proposals` is a non-empty array. A `CASE` guards `jsonb_array_length`, because PostgreSQL fixes no evaluation order inside an `AND`. No aggregate is materialised. `raw_text`, `parsed_content_enc` and both file-name columns are never named by either statement (`CvImportReplaySqlTests`).
- **Eligibility is checked again at the read** (dotnet-architect V6, security-auditor's follow-up answer 2). `CvImportReplaySql` writes the exclusion `CASE` and the source join once, and the cohort statement and the read of a file's sealed bytes both embed those two fragments, so the read applies the rule from the same source and not from a copy of it. A file that stopped being eligible in between, because its owner asked for deletion after the cohort was read, returns no row: nothing is decrypted, and the file is counted under `FailedOpen`. No enum member of its own was added, because fewer members can never reveal more.
- **Two floors of 10.** Fewer than 10 eligible files is `BelowFloor` before anything is decrypted. After the loop, fewer than 10 files that reached an outcome class (`Processed`) is `BelowFloor` too (security-auditor M2c): the classes describe those files. Under either floor no class breakdown and no transition is printed or audited. The result does not say which floor.
- **The partition is checked, and a run that does not add up fails:** the runner throws if the eligible count differs from the work list, or the cohort from the exclusions plus the eligible; `CvImportReplayTotals.From` throws if the stages do not add up.

### D5 — One owner, one scope, one at a time

The runner groups the work list by owner without interleaving two owners. Nothing runs in parallel. For each owner:

1. `CvImportOwnerReplayer` opens a new DI scope and resolves `CvImportOwnerSession` (scoped), the only holder of plaintext. The session binds the owner once: it sets the scope's `ICurrentDataOwner` and calls `ExistingDataKeyWarmer.TryWarmAsync`.
2. **The warmer unwraps an owner's existing key and never creates one.** It reads the owner's key row (highest `DekVersion`) as a no-tracking projection of version and wrapped key; no row returns `false` and caches nothing. It calls `UserDataKeyStore.EnsureSupportedVersion`, which was made `internal` together with `CurrentDekVersion` so that the guard is one definition and not a copy (V12). It unwraps into the scope's cache and zeroes the clone the cache hands back. It lives in Infrastructure because the Application port `IUserDataKeyStore` is reached from the Api's prefetch behaviour and its only read also creates (security-auditor m1). Its one caller is `CvImportOwnerSession` (the registration only registers it), and that is pinned (D13).
3. **No key row means skipped; a key that does not open means `FailedOpen`.** An owner with no key row has all files counted under `SkippedNoKey`. A key that exists and does not unwrap, or is of an unsupported version (another master key, a rotation under way: a `CryptographicException` from the guard or the unwrap), has all the owner's files counted under `FailedOpen`, never as skipped. That keeps the skipped count a clean signal of a fault in the Art. 17 cascade (m7), and a wrong master key is only a count (follow-up answer 3).
4. **Per file:** read the sealed bytes (D4); open them with the unchanged `IBinaryFieldOpener` (an envelope that fails authentication is `FailedOpen`); resolve the file type from the stored content type and the bytes with `CvFileSignature.TryResolve` (the stored content type is the canonical one the import derived, so a failure is a state the import cannot have written, and is counted under `FailedAnalysis`); run `CvImportAnalysis` under the token of a `CvImportReplayTimeLimit` with the per-file limit, which is cancelled when that limit is up or the run's token is cancelled, with its callbacks run in a task (#2382); classify; and zero the replay's own buffer of the decrypted bytes in `finally`.
5. The scope is disposed, and the cache zeroes the key, before the next owner is touched.

A file whose chain throws is `FailedAnalysis`. An `OperationCanceledException` after the per-file limit has fired, while the run's own token is not cancelled, is `TimedOut`. Neither exception is read, kept or rethrown. `OutOfMemoryException` is not caught here and fails the run. The per-file limit is 60 s and **cooperative**: the extractor honours the token and the segmenter takes none (`IResumeSegmenter` has no token parameter), so `cpus: 1.0` (D11) bounds what a file that ignores the limit can burn. The import's own bounds are the extractor's and are unchanged. No temp file is written and no cache lives between files.

### D6 — What a run prints: one record of integers, class names, timestamps, the commit and a type name

The line is `JBL_CV_IMPORT_REPLAY ` and the record serialised as camel-case JSON: `runId`, `startedAt`, `completedAt`, `cutoff`, `statedReleaseCommit`, `result`, `failure` and `totals`.

- **`result`** is written by name, `Completed`, `BelowFloor` or `Failed`, in the line and in the audit payload alike, so that a reordered enum cannot change what a stored value means between releases (N1).
- **`failure`** is the outermost exception's `GetType().FullName` for a failed run and `null` for every other. It is the only string other than the commit that the line carries: no message, no stack, no inner exception. It is a field of the one line and not a second line (security-auditor's follow-up answer 5, replacing the design's `JBL_CV_IMPORT_REPLAY_FAILED`); the end audit row carries it too, because it carries the record.
- **`totals`** is present for `Completed` and for no other result. The record has a private constructor and three factories (`Completed`, `BelowFloor`, `Failed`) and one for a refused run, so a failed or below-floor record cannot carry a count that a later run could be subtracted from.
- **The totals are explicit integers**, never a dictionary keyed by a class, so a test that pins the type's members pins the set of classes too: `cohort`; the four exclusions `excludedPnrFlagged`, `excludedDiscardedParse`, `excludedOwnerMissing` and `excludedOwnerDeleting`; `eligible`; `processed`; `skippedNoKey`; `failedOpen`; `failedAnalysis`; `failedTimedOut`; `personnummerFoundNowCleanAtImport`; `skillsSection` with `noUsableText`, `notFound`, `degraded`, `readUnresolved` and `readResolved`, which partition the processed files; the skill and the occupation proposals as empty and non-empty; and, for skills and for occupations each, the transitions against the import's plain columns: `emptyToNonEmpty`, `nonEmptyToEmpty`, `stayedEmpty`, `stayedNonEmpty` and `noParseRow`. `personnummerFoundNowCleanAtImport` counts processed files, which are by construction files the import did not flag, in which this release's extraction finds a personnummer.
- **A refused run.** A run refused before it has an identity (the commit is not a commit id, a key file is missing, the services cannot be composed) prints the same line with `result: Failed`, `statedReleaseCommit: null`, the exception's type name and no totals, and writes no audit row: nothing was read.
- **Not built.** Heading forms, proposals per file in fixed intervals, and counts against pre-registered sets, which security-auditor's L8a-10 list would allow, are not built. L8a-11 is therefore vacuous: no set is registered. **Any further member of the record or of the totals is a change security-auditor reviews.** She accepted `NoUsableText`, `ReadUnresolved` and the stages `Open`, `Analysis` and `TimedOut` (built as `FailedOpen`, `FailedAnalysis` and `TimedOut`) in the exhaustive list; each further member she reviews.

### D7 — The output channel: no logger, one line, a type name

- The replay's provider has no logger provider at all: the logger factory is `NullLoggerFactory`, and `LocalDataKeyProvider` and the audit trail's auditor are given `NullLogger`. `EnableSensitiveDataLogging` is never set, and a connection string that enables `IncludeErrorDetail` is refused for the read connection and for the audit connection alike (the setter itself is never called: `IncludeErrorDetailGuardTests` forbids it in production code). A consequence is that the auditor's own critical log line on a failed write is not emitted either; the failure surfaces as `failure` in the run line.
- The mode's handler catches what escapes composition or the runner's own handling, and of an exception only its type name is printed. The runner turns its own failures into a `Failed` record. A line that cannot be written ends the mode with exit code 1.
- The mode writes exactly one stdout line and never a log line. A test over the real CLI process asserts exactly one `JBL_CV_IMPORT_REPLAY` line, an empty stderr, the sentinel string and the synthetic personnummer nowhere, exit 0 and two audit rows. Another test makes the chain throw an exception that quotes the sentinel in its `Message`, its `InnerException` and its `Data`, and finds it nowhere in the line, the output or the audit payloads.
- **The command is `docker compose … run --rm cv-import-replay`, and `--rm` is load-bearing:** the json-file log driver keeps a container's stdout and stderr until the container is removed.

### D8 — The audit rows: a start row that gates the run, an end row after the last scope

- **Two rows, two event types:** `System.CvImportReplayStarted` (cutoff and stated commit) and `System.CvImportReplayCompleted` (the record), under aggregate type `System.CvImportReplay`, with the run id as aggregate id and as correlation id. `SystemEventAuditor` skips a second row with the same (event type, aggregate id), which is why one event type would lose the second row. The payload of a system audit event is every public property of its type, so each type's property set is pinned by exact membership (`CvImportReplayAuditEventShapeTests`).
- **The start row is a gate.** It is written and committed before the first table with personal data is read, and if it cannot be written nothing is read: `SystemEventAuditor` rethrows and the replay has no Hangfire retry, so this is fail-closed where ADR 0035 §6 is best-effort with retry.
- **The end row** is written after the last owner's scope has closed and before the line is printed, for `Completed`, `BelowFloor` and `Failed` alike, under its own limit of 5 s and never under the run's token, which is already cancelled when a run is stopped. If the end row cannot be written the record becomes a `Failed` one: totals whose end row is missing are not reported. A refused run and a failed instrument check have no start row and no end row.
- **The writes are not made from an owner's scope.** `ICvImportReplayAuditTrail` is an argument to `RunAsync` and no service of the replay's container. Its implementation builds, for each row, a new `AppDbContext` on a non-pooled connection that may write, and a new `SystemEventAuditor`, and disposes both before it returns. That connection exists only before the first owner's scope and after the last, and no owner's scope can resolve it (security-auditor M5, dotnet-architect V2). The context has no field-encryption interceptor, which is correct only while `audit_log` has no encrypted field; `AnAuditRow_HasNoEncryptedField` pins that.
- **SIGTERM** is caught in the mode: a `PosixSignalRegistration` cancels the signal and the run's token. Without it .NET ends the process after its exit handlers and `docker stop` leaves no end row. The run stops at its next owner or file, ends as a `Failed` record, and writes its end row if it gets there within the stop's grace period (V4).
- **Residual.** SIGKILL, an out-of-memory kill and a stack overflow leave only the start row.
- **No per-user row.** The durable record of a run is the processing register's run log (*Run gates*), not the audit log.

### D9 — The constants are code

`CvImportReplayPolicy` holds the cutoff `2026-12-01T00:00:00Z`, the floor 10, the per-file limit 60 s and the end-row limit 5 s. A change to any of them is a reviewed change.

- **The cutoff is no input.** The whole series reads one cohort: the originals captured before the first #2365 fix went live (release 1722, 2026-12-01, in the design file's words). Two runs with different cutoffs differ by the uploads between them, and could be subtracted to one upload's outcome class. A run refuses to start if the cutoff lies after the run's start: it ends `Failed` before the instrument check, having read and written nothing (security-auditor M2a, M2b).
- The floor was chosen and not derived; Klas kept 10 (*The DPIA #659 delta screening, as adopted*, D-13.2).

### D10 — The instrument is checked before the start row

`ICvImportReplayPreflight.EnsureReadyAsync` checks that the seeded taxonomy version (`taxonomy_snapshot_meta`) equals the composite version this release embeds, that `taxonomy_concepts` holds at least one concept, and that the occupation index and the skill index are built, outside any file's time limit. An empty taxonomy, or one of another version, would give every file no occupation proposal, and the run would report a regression of the import that is a fault of the instrument (V5).

It reads reference data only. The check reads no table with personal data or keys (`resume_files`, `parsed_resumes`, `job_seekers`, `user_data_keys`, `audit_log`), and none of them is read before the start row except the lookup in `audit_log` that `SystemEventAuditor` makes in writing that row. security-auditor accepted the order on that bound (follow-up answer 4). A unit test with fakes shows that when the check throws, neither the cohort port nor the audit trail is called. A failed check ends as `Failed`, with a commit and no start row.

### D11 — The compose service

`cv-import-replay` in `deploy/docker-compose.yml`, its exact key set pinned by `DeployComposeCvImportReplayTests`:

- the release's migrate image (`ghcr.io/klasolsson81/jobbliggaren-migrate:applied`, `pull_policy: never`), `profiles: ["ops"]`, `command: ["replay-cv-import"]`, `restart: "no"`, `no-new-privileges`, no `depends_on`, no `ports`;
- **no `container_name`**: `compose run` names its container, and the log prune's array is held equal to the `container_name` set;
- **two single-file bind mounts**, read-only, with `create_host_path: false`: the master key and its id. Not the secrets directory, so the three peppers never enter the container. The environment is the app connection anchor, `FieldEncryption__Provider: Local`, the two `_FILE` pointers and `DOTNET_EnableDiagnostics: "0"`. Neither `DOTNET_DbgEnableMiniDump` nor `DOTNET_EnableCrashReport` is set;
- `read_only: true` with a 16 MiB tmpfs at `/tmp`, `ulimits core: 0`, `mem_limit` and `memswap_limit` both 1024m (equal, so the process is never paged out with the master key in it), and `cpus: 1.0`.

**The network is its own: `replay-postgres` (`internal: true`, bridge `br-jp-14`), whose only other member is postgres.** Every internal bridge in the compose file joins exactly two services (`deploy/redis/service-boundaries.json`, enforced by `.github/scripts/redis-compose-contract.test.py` and `RedisNetworkContractTests`), and the pair `cv-import-replay`/`postgres` is in that contract. **The cost is one recreation of the Postgres container:** postgres joins the new network, so its definition changes (measured by the driving session on 2026-12-01: `docker compose config --hash postgres` reads `5e79ea4e…` on the base file and `69220b7a…` on this one), and the first reconcile after the checkout advance that carries this file stops and starts the production database. That recreation has not been made on the box. `redis-service-boundaries.md` requires the host's forwarding policy to be prepared for every new bridge; the runbook carries that step.

The compose test pins that the service's only network is that one, that it is internal, and that its members are exactly `cv-import-replay` and `postgres`. The runbook says the replay is never run during a master-key rotation.

`migrate`, the schema service that runs on every `up`, stays without any mount and without `FieldEncryption`, and a test pins that. The reconcile script's `SERVICE_IMAGE` binds `cv-import-replay` to the release's `migrate` image, because both services are handed the master key and an image other than the release's own must refuse the apply; its test adds a case where the service is bound to another image.

### D12 — The taxonomy services of the chain are one module that the hosts and the replay both call, and a test holds the hosts to it

The taxonomy services the import chain reads (the read model and its alias, the occupation index and deriver, the skill index and resolver) were registered inline in `AddJobSources`, and `AddTaxonomyReadModel` is private. The replay cannot call that module, which also brings the job sources and their HTTP clients, and `DependencyInjection.cs` is a hotspot another session holds (CLAUDE.md §6.5). So `AddCvImportChain` (its own file) was written for the replay, with `TryAdd`: `TaxonomyReadModel` and its `ITaxonomyReadModel` alias, `OccupationNameIndex`, `IOccupationCodeDeriver`, `SkillTaxonomyIndex` and `ISkillResolver`. As first designed (dotnet-architect V11) that was a second registration of the same implementations beside the inline lines, which two registrations of one thing can let drift, and the removal of the inline lines was a follow-up gated on PR #2372.

`CvImportChainRegistrationParityTests` (in `Jobbliggaren.Application.UnitTests`) compares, for each service the module registers, the lifetime, the implementation type and whether it is a factory against what `AddJobSources` registers, and pins the module's six registrations by name.

**Follow-up status:** PR #2372 merged on 2026-12-01 and the follow-up is done in this PR: `AddJobSources` calls `AddCvImportChain` where its inline lines were, and the inline lines are gone (`DependencyInjection.cs`, read in the working tree on 2026-12-01). The private `AddTaxonomyReadModel`, which `AddMatchingEngine` also calls, still registers the read model and its alias first, so the module's `TryAdd` of those two is then a no-op in the hosts. Because the hosts now call the module, it lives in `Infrastructure/Resumes/Import/` and not in the replay's namespace: `CvImportReplayBoundaryTests` holds that no type outside the replay and the Migrate mode depends on `Infrastructure.Resumes.Replay`, and it failed on exactly this until the module was moved.

### D13 — The pins that enforce it

- **`CvImportReplayBoundaryTests`** (Architecture.Tests; IL dependencies over every production assembly, compiler-generated types folded into the type that declares them, so a type that resolves the opener from a scope and not from a constructor is seen):
  - the types that depend on `IBinaryFieldOpener` are exactly seven: `DownloadParsedResumeOriginalQueryHandler`, `DownloadResumeOriginalQueryHandler`, `ResumeOriginalReader`, `DependencyInjection`, `CvImportOwnerSession`, `CvImportReplayRegistration` and `BinaryFieldOpener`. A new consumer fails by name;
  - the types that depend on `ExistingDataKeyWarmer` are exactly `CvImportOwnerSession` and `CvImportReplayRegistration`;
  - the replay's Application and Infrastructure namespaces are reached from the Migrate mode (with a vacuity guard that the mode is found) and from no type of the Api, the Worker or any other part;
  - no type in those namespaces implements `IHostedService` or a Mediator interface;
  - `AuditLogEntry` has no encrypted field;
  - Migrate does not depend on `ISystemEventAuditor` itself, with a vacuity guard that the same sweep finds `SystemEventAuditor` in Infrastructure; and `AuditingLayerTests`' Infrastructure allow-list gains `CvImportReplayAuditTrail`.
- **The existing marker pin** in `FormCBinaryStoreGuardrailTests` keeps its rule and gets no exception: it sweeps constructor parameters in the Application assembly, and the replay's session is in Infrastructure.
- **Application.UnitTests, `*Resumes.Replay*` and `*Resumes.Import*`:** the container's membership (D3), the record's and the totals' members (D6), the two audit events' property sets (D8), the runner's order and both floors, the classifier, the SQL text, the stated commit, and the parity test (D12).
- **Migrate.UnitTests:** the compose service (D11).
- **Worker.IntegrationTests** (Testcontainers, a real Postgres, originals seeded through the real import handler): two owners kept apart, each in a scope with one cache holding only its own key, the caches zeroed; the exclusions never opened; an owner who asks for deletion after the cohort was read is not opened; a wrong master key opens nothing and creates no key; a write through the context an owner's scope resolves is refused; the sentinel and the audit rows; and three tests over the real CLI process. The seeding uses a fixed clock before the cutoff, because the cutoff is a constant and a file stamped with today's date would fall outside the cohort and leave every test `BelowFloor` (V9). Where a state is one no current writer in `src/` produces (an original beside a discarded parse, an owner's files without the owner's key or row, an envelope that fails authentication), the test says so, writes the row by hand and asserts only that the read side degrades safely.

## Where the build differs from the design

The design is `docs/reviews/2026-12-01-2365-l8a-design.md`, revision 1. The code wins, and these are the differences:

| The design | The build |
|---|---|
| A failed run printed a second line, `JBL_CV_IMPORT_REPLAY_FAILED <type>` | The type name is a field, `failure`, of the one line (follow-up answer 5) |
| One port `IOwnerOriginalReplayer`; the audit writes in the mode | `ICvImportReplayOwnerReplayer` over a scoped `CvImportOwnerSession` with constructor dependencies (V3); the audit rows through `ICvImportReplayAuditTrail`, an argument to the runner, built per write in Infrastructure (V2) |
| No instrument check | `ICvImportReplayPreflight` before the start row (V5) |
| Eligibility read once | Eligibility repeated at the read of a file's bytes from the same SQL source (V6) |
| An owner's unwrap failure was not specified | `FailedOpen` for every file of that owner, never skipped (V12) |
| Stage names `Open`, `Analysis`, `TimedOut` | `FailedOpen`, `FailedAnalysis`, `TimedOut` |
| A `container_name` was not discussed | None, and the reconcile script binds the service to the release's `migrate` image |
| How the replay gets the taxonomy services was an open question (a second registration, or a cleaner way) | One module, `AddCvImportChain`, called by `AddJobSources` and by the replay, held by a parity test (D12) |
| SIGTERM was not discussed | Caught in the mode; the end row has its own 5 s limit (V4) |

## Klas's decisions, verbatim

These are his words, in Swedish. None of them is a GO to run anything.

- **K1, 2026-11-30**, to the question whether the application on the production box may decrypt stored original CVs to measure whether the import works. The question, as `security-auditor` put it: "Får applikationen på produktionslådan dekryptera lagrade original-CV för att mäta om importen fungerar? Bara totaler kommer ut och ingenting sparas. Personnummerflaggade och kasserade filer läses inte, och inte heller filer från konton som håller på att raderas. Behandlingen räknas som ett förenligt vidare ändamål (art. 6(4)), och integritetspolicyn ändras och befintliga uppladdare informeras före första körningen." Option (A) read "Ja, på villkoren G1–L8a-14." His answer: **"(A) Ja, på villkoren"**. The conditions are G1 to L8a-14. It is no GO to run anything.
- **K2, 2026-11-30**, on how existing uploaders are informed: **"Inget, vi ska bara läsa nu, för att förbättra våra funktioner. Sedan tas eventuella CV kopior bort, och ingen personlig data sparas eller är kvar."** When the conflict with L8a-13 was put to him with four options: **"Ingen info, mät allt"**. Then, on security-auditor's four alternatives: **"mitt GO gäller fortfarande. Vi ska mäta utan info."**
  - The registered purpose is "hitta och rätta fel i CV-importen" (security-auditor's L8a-15), and the totals are used for nothing else. **His words "förbättra våra funktioner" are quoted as his answer and are not the registered purpose**: security-auditor read them as widening the purpose from error correction, the link Digi recognised, to feature improvement, which weakens Art. 6(4)(a).
  - The replay makes no copy of an original, so there is nothing to "tas bort" afterwards. The originals are the users' own and are not touched (security-auditor, Tillägg 1 §1).
- **G1, 2026-12-01**, the DPIA #659 delta screening, adopted in the form of *The DPIA #659 delta screening, as adopted* below: **"Ja, anta det (Rek.)"**. The floor stays 10.
- **security-auditor's escalation 1, 2026-12-01**, on the terms sentence, asked in her words: "Användarvillkoren säger i dag 'Vi använder inte ditt innehåll för något annat ändamål'. Omkörningen använder innehållet för att hitta och rätta fel i CV-importen. Hur ska meningen hanteras före första körningen?" Her alternative 1 read: "Den ändras i samma PR som integritetspolicyn, så att den nämner felrättningen. (Rek.)". His answer: **"Ändra meningen (Rek.)"**.

## security-auditor's standing Blocker, carried word for word

This is the section of `docs/reviews/2026-12-01-2365-l8a-precode-security-auditor.md` headed "Blocker (stående, oförändrad sedan Tillägg 1, 2026-11-30)", which her report asks to be carried word for word, and the closing line of her last answers in the same file:

> Omkörningen dekrypterar och parsar lagrade original. För ett original som laddades upp innan en integritetspolicy som nämner ändamålet var live, och vars uppladdare inte har informerats före körningen, bryter det mot art. 13(3), 5(1)(a) och 5(1)(b).
> - Förenligheten enligt art. 6(4) förutsatte att uppladdarna informerades.
> - Utan informationen talar 6(4)(b) och (c) emot. Den personuppgiftsansvarige gör då sitt eget publicerade löfte osant: "bara för din egen användning".
> - Jag signerar inte.
> - Det är ingen accepterad risk enligt CLAUDE.md §9.6. En GDPR-Blocker hör aldrig dit, och väg (3) är stängd eftersom registreringen är öppen. Ingen väg i husets process stänger den.
> - Sessionen sätter inte `agents-done`, och PR:en får `blocked`.
> - **Precisering 2026-12-01, ingen ny gradering:** Blockern gäller filer som laddats upp före policyändringen. Filer som laddas upp efter att policyn och villkorsmeningen (M6) är live informeras vid insamlingen (art. 13(1)(c)). De ligger utanför Blockern, som Tillägg 1 §2(e) redan säger.

> Inga nya Blocker eller Major. Den stående Blockern på informationsbenet gäller oförändrad, och preciseringen från 2026-12-01 står fast.

**What this ADR says of it, plainly:**

- She does not sign. This is not her condition closed, resolved or accepted, and recording it here does not make it so.
- It is Klas's decision as controller that existing uploaders are not informed ("Ingen info, mät allt"; "mitt GO gäller fortfarande. Vi ska mäta utan info."). The decision is his and it is a decision, not a finding that the Blocker was wrong.
- It is not an accepted risk under CLAUDE.md §9.6, and no route there closes it: a GDPR Blocker is never in any of the three categories, and route (3) fails on its own bound, because every uploader is a data subject who is not the controller and registration is open. AGENTS.md §12, as security-auditor reads it, makes an unresolved security-auditor Blocker a STOPP with no automerge.
- The session does not set `agents-done`, which attests that no Blocker is unresolved. The PR carries `blocked`, and Klas merges it himself.
- Files uploaded after the policy text and the terms sentence are live are outside the Blocker, as her 2026-12-01 clarification says: they are informed at collection (Art. 13(1)(c)). That is why those two changes are run gates and not optional.

## The DPIA #659 delta screening, as adopted

The text below is Part 2 of `docs/reviews/2026-12-01-2365-l8a-design.md`, revision 1, word for word: the screening as revised with security-auditor's replacement texts, which Klas adopted on 2026-12-01 ("Ja, anta det (Rek.)"). It is to stand as §13 of `docs/research/2026-07-10-dpia-659-original-cv-photos.md` (a local, gitignored file that is not part of this PR). Adopting it records the Blocker of 13.4 beside the decision and does not close it.

### 13.1 What is added
A counts-only replay of the CV import (#2365 L8a). The application decrypts each eligible stored original
in `resume_files`, runs the current release's extraction, segmentation and proposal chain over it in
memory, and prints one line of totals. It writes one run-level audit row at the start and one at the end,
and nothing else; nothing is written to any user's row. Unlike the processing Part A screened, this one is
started by the controller, not by the user, and covers every eligible user's file in one run. Purpose,
written narrowly: to find and correct faults in the CV import ("hitta och rätta fel i CV-importen"). The
totals are used for nothing else.

### 13.2 Whether Art. 35 now requires a full DPIA
The screening's outcome does not change for this processing. K1 stays arguable, as §1.2 counts it: the
replay runs the same deterministic evaluation of the document as the import (occupation and skill
derivation) in memory, and its per-person result is discarded inside the run and reaches no one, so it
adds no evaluative output and no audience; it does remove one of K1's mitigating premises, because the
evaluation is no longer started by the user. K2, K3, K8 and K9: no. K4: met, unchanged. K5: no — 116
stored originals on 2026-12-01, measured by one `SELECT count(*)` over `resume_files` on the box, counts
only. K6: no — the replay's results are compared only with columns the same import wrote, for the same
controller and service. K7: unchanged. The documented-exception path in §1.2 rested on user-started
storage with the data subject as the sole audience; for the replay it rests on small scale, a transient
read, counts-only output, no decision about anyone and nothing stored. §8's K5 expiry (i) has fired,
because registration is open, and the full re-run it requires has not been done; this amendment
re-measures K5 for the replay only and does not discharge that re-run.

### 13.3 The premises of the screening that no longer hold
| Premise | After L8a |
|---|---|
| Part A: "This screening covers storage + owner return only." | A second processing exists: the replay. This amendment is its screening. |
| R-F2: "no indexing/parsing of the blob" | The blob is parsed in memory during a run. Nothing parsed is stored or indexed, and nothing per file leaves the process; only the run totals do. |
| R-F3: "bytea never leaves the DB unencrypted except through the owner-scoped stream" | It is also decrypted inside the replay process, one owner at a time, and never leaves that process. |
| §3A: referee data is "never processed for any controller purpose" | It is processed, as an undifferentiated part of the document, for the controller's purpose of correcting the import. See 13.6. |
| §2: "the data subject and the sole audience are the same person … no cross-user surface" | The replay is a cross-user processing started by the controller. Its output is aggregate and reaches no user. |
| §1.2 K6: "The blob is never joined, indexed or matched; it is stored and returned." | It is parsed in memory and its outcome compared with the import's plain columns. Nothing is indexed or stored. |
| R-F7: "unparsed encrypted bytes, zero controller use" | Parsed in memory for the controller's purpose of correcting the import. See 13.6. |
| §3A: a scanner-missed personnummer is processed "solely to store/return that document intact" | It is also read by the replay. The DSL 3:10 position stays the contestable fallback §3A records, now carrying a second purpose; the replay never isolates, stores or prints the number, and a count above zero is escalated (R-L7). |
| §12, the multi-user basis of 2026-09-07: "per-ägar-DEK utan någon system-scopad öppningsväg … endast två läsare av plaintext" | Both clauses become false: the replay is a system-started path that opens every eligible owner's original, one owner per scope, and a third reader of plaintext. The basis's operative sentence — a user's stored bytes never reach another user's rendering surface — still holds, because the replay renders nothing and returns no bytes. security-auditor records the clauses as falsified by L8a; the pdf-arm signature is neither re-signed nor lapsed by it. |

### 13.4 Purpose and legal basis
security-auditor's assessment (2026-11-30, C-77/21 Digi): testing and correcting the import is a purpose
of its own, examined under Art. 6(4). It is compatible further processing on Art. 6(1)(b) only if the
policy is changed and existing uploaders are informed before the first run (Art. 13(3)), and if
consent-bound originals are excluded.

That assessment holds for files uploaded after the policy text naming this purpose, and a terms sentence
that no longer says the opposite, are live: their uploaders are informed at collection (Art. 13(1)(c)).
For files uploaded before, the information condition is unmet by the controller's decision below. The
processing register records the controller's position (Art. 6(1)(b) with Art. 6(4)) as the controller's,
beside security-auditor's; neither document records the compatibility as established for those files.

The controller's decision (Klas, 2026-11-30): the replay runs without informing existing uploaders,
verbatim "mitt GO gäller fortfarande. Vi ska mäta utan info."

security-auditor's position on that decision, unchanged: a replay without that information is in
Blocker class (Art. 13(3), 5(1)(a), 5(1)(b)); she does not sign it; it is not an accepted risk under
CLAUDE.md §9.6, and no route in the house process closes it. This amendment records both and does not
reconcile them.

### 13.5 Risks added, and what bounds them
| # | Risk | Bound | Residual |
|---|---|---|---|
| R-L1 | Plaintext of several users' documents in one process | One fresh scope per owner, one key per scope, unwrap only, the decrypted byte buffer zeroed per file — the extracted text lives as managed strings that cannot be zeroed and stays in the process heap until collected or the process ends — no temp file, no cache, `memswap_limit == mem_limit`, no egress, owners processed one at a time, no core dump, a read-only root filesystem | Low × High |
| R-L2 | The output reveals something about one person's CV (small cells, differences between runs) | Closed enums and integers only; no open key; one cutoff for the whole series, enforced in code; the floor applied again to the files that reach an outcome class; a failed run prints no totals; a floor of 10 eligible files; no per-file row | Low × Med. Membership still shrinks as users delete files and the retention sweep runs — the series never extends retention (Art. 5(1)(e), C-77/21) — so two runs whose eligible counts differ by one can be differenced to that file's outcome classes: structural classes, never content. |
| R-L3 | The decryption path is reused for another purpose | Started only by an explicit ops command; unreachable from the Api and the Worker (architecture tests); the opener stays owner-bound; the caller list is pinned | Low × High |
| R-L4 | Content reaches a log or a transcript | No logger provider on the replay's code path; the mode's own outermost handler prints an exception type name only; the container runs with --rm. An exception escaping on any thread would be printed by the .NET runtime itself, outside every logger; nothing runs off the awaited path. The read is counts-only by construction | Low × High |
| R-L5 | A consent-bound original is read outside its consent | `pnr_flagged` originals are excluded in SQL before any decryption; discarded parses and deleting owners likewise | Low × High |
| R-L6 | A data subject is not told her stored file is read for this purpose | None for files uploaded before the policy text is live, by the controller's decision (13.4). Files uploaded after it are informed at collection (L8a-13 parts 1 to 3 and the terms sentence). | Not a residual risk but certain for those files: security-auditor's Blocker (13.4). |
| R-L7 | A personnummer the import scan missed is met by the new extraction | Counted as one integer; above zero it is escalated to Klas; never printed | Low × Med |
| R-L8 | A run ends without its audit record (killed, out of memory, stack overflow) | A start row committed before the first decryption and an end row in `finally`, under two event types | Low × Med |
| R-L9 | A process artefact keeps several users' plaintext and the master key (core dump, swap, container log) | No core dump (ulimit core 0, no .NET dump settings), `memswap_limit == mem_limit`, the container run with `--rm`, nothing printed but the run line | Low × High |
| R-L10 | Moving the import chain into the shared function changes the live import's personnummer guard | The import handler's existing tests run unchanged in the same PR | Low × High |

### 13.6 Third parties (Art. 14(5)(b)), redone
A referee named in a CV is now also processed in the replay, transiently, as part of the uploader's
document. Nothing about the referee is structured, stored, indexed or printed. Informing referees
individually would require the application to find, structure and keep each referee's identity and
contact details, and to contact them — a processing the replay does not do, more intrusive for both
referee and uploader than a counts-only read. The 2026-07-10 form of the argument, that identification
would require reading the documents at all, no longer holds as written, because the replay does read
them; the reliance now rests on the remaining limbs. The protective measure is the public policy text,
which must name the replay before the first run, and no longer say that third-party details are never
used for another purpose (L8a-13).

### 13.7 Decision matrix for Klas
| # | Question | Proposed |
|---|---|---|
| D-13.1 | Is this delta screening adopted, so the code may be written? Adopting it records security-auditor's Blocker (13.4) beside the decision; it does not close it. | Yes |
| D-13.2 | The floor (10 eligible files) | 10, as security-auditor chose; Klas may move it |
| D-13.3 | The terms sentence "Vi använder inte ditt innehåll för något annat ändamål" | Changed in the policy PR (security-auditor's escalation 1) |

Not asked again: K1 (answered "(A) Ja, på villkoren") and K2 (answered; see 13.4).

**Where the build differs from the adopted text.** None of these changes a decision; each is a sentence of the adopted text that the build, or a later reading, makes more exact:

- **13.5 R-L8**, "an end row in `finally`": the end row is written after the try block that holds the run, in code that runs for every result once a start row exists, under its own 5 s limit; and the mode catches SIGTERM so that the row is written on `docker stop` (D8).
- **13.5 R-L4**, "the mode's own outermost handler prints an exception type name only": the type name is the `failure` field of the one run line and not a separate line (D6, D7).
- **13.5 R-L4**, "nothing runs off the awaited path": read exactly, nothing the replay starts off the awaited path lets an exception escape, where the runtime would print it on stderr outside every logger. The build met it only from PR #2385 (#2382). Before that, Ctrl+C and process exit (`Program.cs` cancels the process token on its handler's thread, and the run's source was linked to it), the per-file limit (`CancelAfter`) and the end row's limit (a source constructed with a delay) ran the callbacks on the work's token on a thread where nothing catches what they throw. None is known to throw, and the replay had not been run (the driving session, 2026-12-05). Now every cancellation of a token the work runs under goes through `CvImportReplayCancellation`, which runs the callbacks in a task and discards what they throw unread, and `CvImportReplayCancellationShapeTests` pins that in IL. In security-auditor's reading this was a run gate: no run is made on a release that does not carry PR #2385 (DPIA #659 §13.8).
- **13.5 R-L1**, "the decrypted byte buffer zeroed per file": what is zeroed is the replay's own buffer. The extractor's copies of those bytes are not (*Residuals*).
- **13.2 K5**, "measured by one `SELECT count(*)` over `resume_files`": the measurement is recorded under *Evidence* as one SELECT of totals over `resume_files` joined to `parsed_resumes` and `job_seekers`. It gives the same 116, and the adopted text describes it more narrowly.

## Run gates

None of these is met by this PR, and the ADR gives none of them.

1. **Every run on the box needs Klas's own GO,** in his words. A GO for one run is not a GO for the next (CLAUDE.md §9.2). The GO covers an anonymous read of the live `/integritet` and `/villkor`, with the version and the sentence that names the purpose (§9.2(a); security-auditor M6).
2. **L8a-13 parts 1 to 3, and the terms sentence.** The policy text names the purpose, "hitta och rätta fel i CV-importen", and what is not read; `privacy.sections[2].paragraphs[2]` and `list[3]` are corrected; `terms.sections[4].paragraphs[1]`, "Vi använder inte ditt innehåll för något annat ändamål", is changed (Klas's "Ändra meningen (Rek.)"); the version is raised; and the change is live. This is its own PR before the first run. It is user-facing legal copy in `content-legal.json`, an i18n hotspot another session holds, and Klas approves such copy. If the sentence stayed, new files would be collected under contradictory information (Art. 5(1)(a), 12(1)) and the Blocker would grow from the files before the policy change to all files.
3. **The command** runs with `--rm`, which is load-bearing (D7). The stated commit is compared with the box's `--status`. It is never run during a master-key rotation (D11).
4. **Escalated to Klas, before anything else is done with the run:** a `personnummerFoundNowCleanAtImport`, a `skippedNoKey` or an `excludedOwnerMissing` above zero. The first means a stored file holds a personnummer the import did not flag. The other two point to a fault in the account-deletion cascade (Art. 17), because that deletion removes keys, files and owner in one transaction (m7).
5. **The durable record of a run is the processing register's run log:** the date, Klas's GO verbatim, the release and the run line. The audit rows are the run's bookends, not that record.
6. **The series never extends any retention** (Art. 5(1)(e), C-77/21). A file its owner deleted, or the retention sweep removed, is no longer in the cohort, and nothing keeps or re-stores an original so that a later run could read it.
7. **Not a gate:** informing the existing uploaders. By Klas's decision it is not done, and *security-auditor's standing Blocker* records what follows.

## Evidence

Dated, and the driving session's unless a row says otherwise. None was re-run for this ADR.

| What | Reading |
|---|---|
| The box, 2026-12-01, counts only, one SELECT of totals over `resume_files` joined to `parsed_resumes` and `job_seekers` | 116 stored originals; 0 personnummer-flagged; 0 beside a discarded parse; 0 with the owner row missing; 0 with a deleting owner; 37 without a parse row. The adopted §13.2 gives the same 116 and describes the command more narrowly. |
| The box, 2026-12-01, settings only | `kernel.core_pattern` is `\|/bin/false` and `fs.suid_dumpable` is 0; the api and worker containers carry no ulimit (soft and hard core limit unlimited inside both). security-auditor read this as: no core file reaches disk on the box today, and the service's own `ulimits core 0` stands because the host's setting is not in the artefact. |
| `docker compose config --hash postgres`, 2026-12-01 | `5e79ea4e…` on the base file (`b91debddc`), `69220b7a…` on this one. |
| The replay process's peak working set, 2026-12-01 | 184 MiB (Windows, Debug build, eleven small PDFs). The service's limit is 1024 MiB, and the CLI test holds the process under 512 MiB. |
| The compose service itself, 2026-12-01 (a smoke run, not a run of the replay on stored uploads) | A local image built from `dotnet publish` of `Jobbliggaren.Migrate` (Debug: the Release build needs a licence only CI holds) was run through the service's own definition in `deploy/docker-compose.yml`, with only `image:` overridden, against a Testcontainers Postgres holding thirteen originals written by the real import from invented fixtures. Inside the container: uid 1654; core limit 0 soft and hard; `/` read-only and `/tmp` writable; `/run/app-secrets` held the two key files and nothing else; no egress; `postgres` resolved. The run: exit 0; one line on stdout (`Completed`: cohort 13, 1 excluded as personnummer-flagged, 12 eligible, 12 processed); two audit rows; neither the fixtures' sentinel nor their personnummer in either stream. The first smoke run printed two lines on the container's stderr, from the runtime failing to load `libgssapi_krb5.so.2` when Npgsql tried GSS encryption; with GSS encryption off the container's stderr was empty. The Windows process tests cannot see that line. |
| Mutants, 2026-12-01 | Twenty, each failing at least one test: ten of the runner (both floors, the cutoff check, both clauses of the cohort check, the end row's own limit, a failed end row keeping totals, an owner without a key counted as failed, the start row's order; a skipped pre-flight does not compile) against `CvImportReplayRunnerTests`, and ten of the SQL, the owner session and the registration (each of the four exclusions, the cutoff, the eligibility rule at the read of the bytes, an owner without a key replayed, the read-only option, a chain exception escaping, the buffer not zeroed) against the integration tests. One runner mutant first survived, because the test violated only one clause of the cohort check; the test now covers both. |
| `Jobbliggaren.Application.UnitTests`, `*Resumes.Replay*` and `*Resumes.Import*`, 2026-12-01 | 93 passed, 0 failed. The whole project: total 25835, failed 0, skipped 4. |
| The import handler's existing tests, 2026-12-01 | The 58 existing tests pass unedited against the shared chain. |
| `Jobbliggaren.Worker.IntegrationTests`, the replay classes, 2026-12-01 | 15 passed, 0 failed: 12 integration tests and 3 over the real CLI process. The whole project: total 556, failed 0, read before the last two changes (GSS encryption off, and the replay collection made non-parallel); an earlier full run had one failure in a test the run did not name, and it did not recur. |
| `Jobbliggaren.Architecture.Tests`, 2026-12-01 | Total 1101, failed 0. Four tests failed on the first full run and each was a true reading: two pins named the handler where the chain's code now is (D2), `IncludeErrorDetailGuardTests` caught the setter (D3), and the replay's own boundary test caught the hosts depending on the replay's namespace (D12). |
| `Jobbliggaren.Migrate.UnitTests`, 2026-12-01 | 202 passed, 0 failed. |
| `Jobbliggaren.Domain.UnitTests`, `Jobbliggaren.QA.Corpus`, `Jobbliggaren.Api.IntegrationTests` (`*IntegrationTests.Resumes.*`), 2026-12-01 | Domain total 4229, failed 0. QA.Corpus total 99, failed 0, skipped 1 (its harness constructs the import handler by hand, unedited). Api `Resumes.*` total 165, failed 0: the import through the real endpoint and the hosts' composition. |

The command form of the test readings is `dotnet test --project <project> -- --filter-class "<pattern>"` (these suites run on Microsoft.Testing.Platform, AGENTS.md §7). The proof that a suite ran is the `total:` line. These are the driving session's readings of a day, not live numbers.

## Residuals, and what the replay does not do

Each is accepted and known. None is a promise, and none is closed by this ADR.

- **SIGKILL, an out-of-memory kill and a stack overflow leave only the start row** (R-L8). A start row without its end row means the process was killed, and the run log says so.
- **What is zeroed is the replay's own buffer of the decrypted bytes.** The extractor's copies of those bytes (`PdfPigOpenXmlCvTextExtractor` copies the file with `ToArray()` when it opens a PDF and again when it opens a DOCX) and the extracted text are managed memory and are not zeroed; they live until collected or the process ends. The Snowball stemmer keeps a `[ThreadStatic]` instance per language whose mutable buffer holds the last stemmed word between owners. The extractor is the live import's and is not changed in this PR (dotnet-architect V8, N3).
- **`default_transaction_read_only` is a guard against an accidental write, not a boundary.** The role itself may write (D3).
- **The per-file time limit is cooperative.** The segmenter takes no token, and only `cpus` bounds a file that ignores the limit (D5).
- **Cohort membership shrinks** as users delete files and the retention sweep runs. Two runs whose eligible counts differ by one can be differenced to that file's outcome classes: structural classes, never content (R-L2). The series never extends retention, and the one cutoff keeps the cohort from growing between runs.
- **`BelowFloor` does not say why.** Both floors give it, and a run in which every file is `FailedOpen` gives it too, because no file reached an outcome class: a test shows that a wrong master key does this. The line does not tell the cases apart, and a further member that did is a change security-auditor reviews (D6).
- **A refused run and a failed instrument check leave no audit row.** Nothing personal was read. The line says `Failed` and names the type.
- **The cohort is the originals captured at or before the cutoff.** Uploads after it are outside the series. Moving the cutoff is a reviewed change, and it widens the differencing risk above.

## Alternatives considered

### Alt A — The chosen design (D1–D13)
**For:** the agent never sees content, because the application reads and prints counts; the opener stays owner-bound and its callers are pinned by exact membership; the replay measures the import's own chain; every bound that can be a test is one.
**Against:** a decryption path across users exists where none did; a second reader of plaintext; a standing Blocker on the information leg; the residuals above.

### Forward reading only (K1 option C; the CTO's "If L8a is not allowed")
Rejected by Klas's K1. After each release, take the same counts-only splits from the plain columns for imports made after that release, and compare them with the baseline of 2026-11-01 to 2026-11-30. It needs no new processing. The CTO's own caveat: it covers only new uploads, so it is slower, and it cannot prove that an earlier failing CV now passes.

### Only files uploaded after the policy change (K1 option B; security-auditor's alternative e)
Not chosen; Klas answered (A). K1's option (B) needed no information under Art. 13(3), because the information is given at collection, but it left unmeasured the 38 imports that had already failed.

### Another way to inform, or no replay (security-auditor's four alternatives of Tillägg 1)
security-auditor offered four: a short notice at the next login with only the files of accounts that saw it, only files uploaded after the policy change, no replay with a button for each user to re-read her own CV, and no replay at all. Klas's answer was "mitt GO gäller fortfarande. Vi ska mäta utan info." None is built.

### Where it runs
The CTO left the host open: Migrate, which holds no key today, or a manual Worker job. A Hangfire job, recurring or queued, a hosted service and an endpoint are excluded by L8a-1: never on a schedule and never reachable from the Api. A mount on the `migrate` service is excluded because `schema` runs on every `up` and would hand the master key to it hourly; ADR 0049's 2026-08-09 amendment reached the same conclusion for the rotation, and the replay follows it as a sibling service.

### L8b: recompute and write proposals for earlier imports
Rejected by the CTO: nothing reads what it writes, a promoted parse row is deleted after 30 days, and ADR 0040 leaves the re-derivation trigger undecided. It would add a write path across users. security-auditor, Tillägg 1 §2c: a purpose is decided by what the processing serves, and not by what it is called.

### An agent reads or summarises the failing CVs
Rejected by the CTO: CLAUDE.md §9.2 (b) forbids it, and (f) cannot be lifted by a chat message.

### L8a inside the PR that carries the fix
Rejected by the CTO: the live fix would wait on a legal question, and a measuring instrument is a separate change reason.

### Variants fixed by the pre-code sittings
Each was in the design or its first version and was replaced:

- one audit row written in `finally` (replaced by a start row and an end row, M3);
- the cutoff as an argument whose format was validated (replaced by a constant, or alternatively a refusal of a cutoff that differs from the first registered run's; the constant was chosen, M2a);
- the audit writes in the mode, which would be testable only at process level, and an auditor that lives through the loop (replaced by a port that is an argument and a context per write, V2);
- the opener resolved with `GetRequiredService` inside an async method, which the constructor sweep cannot see (replaced by a scoped session, V3);
- an unwrap method on the Application port `IUserDataKeyStore`, which the Api's prefetch behaviour reaches (replaced by an Infrastructure-internal warmer that returns a bool, m1);
- a second line for a failure (replaced by a field, follow-up answer 5);
- the existing `rewrap-postgres` network shared by three services, which the build first used (replaced by a network of its own, D11).

## Consequences

### Positive
- A fix to the import can be measured on the form of every stored upload and not on one file. After a release, `nonEmptyToEmpty` above zero is a regression of the release under measure, fixed forward or reverted in the same session (the CTO's revised order, Addendum 1).
- The agent sees counts only: the application reads and prints them, which is what §9.2 allows.
- The opener stays owner-bound with no system-scope shortcut, and its callers, and the warmer's, are pinned by exact membership.
- The replay cannot measure something the import does not do, because they run one chain.
- A run leaves two rows that bracket it, and a run that cannot write its start row reads nothing.

### Negative and accepted
- A decryption path across users exists. It is reachable only through one ops command, and a second reader of plaintext now exists: two clauses of the DPIA #659 basis of 2026-09-07 become false (13.3).
- The residuals above.

## Open, and not this ADR's

- **DPIA #659 §8's K5 expiry (i) has fired, because registration is open, and the full re-run it requires has not been done.** The adopted screening re-measures K5 for the replay only and does not discharge that re-run (13.2). security-auditor routes it to an issue without `mvp`, or to a named skip under CLAUDE.md §9.6, and records that this PR did not cause it.
- **The api and worker services carry no `ulimits core 0`.** On the box as measured no core reaches disk, so for them the same ulimit is defence in depth (security-auditor: Minor). Her routing is an issue or a named skip under §9.6, and she records that this PR did not cause it.

## Implementation

Part of the #2365 L8a PR, staged in the working tree named above.

- **Application:** `Resumes/Import/{CvImportAnalysis,CvImportAnalysisResult}`; `Resumes/Replay/{CvImportReplayRunner,CvImportReplayPolicy,StatedReleaseCommit,CvImportReplayRecord,CvImportReplayTotals,CvImportReplayOutcomes,CvImportReplayClassifier,CvImportReplayLine,CvImportReplayAuditEvents}`; `Resumes/Replay/Abstractions/{ICvImportReplayPreflight,ICvImportReplayCohort,ICvImportReplayOwnerReplayer,ICvImportReplayAuditTrail}`; `ImportResumeCommandHandler` calls the chain.
- **Infrastructure:** `Resumes/Replay/{CvImportReplayRegistration,CvImportReplayPreflight,CvImportReplayCohort,CvImportOwnerReplayer,CvImportOwnerSession,CvImportReplayAuditTrail,CvImportReplaySql}`; `Resumes/Import/CvImportChainRegistration`; `Security/ExistingDataKeyWarmer`; `Security/UserDataKeyStore` (two modifiers made `internal`); `DependencyInjection.cs` (`AddJobSources` calls `AddCvImportChain`, D12).
- **Migrate:** `CvImportReplayMode`, `CvImportReplayInputs`, an arm in `Program.cs` and the usage text in `MigrateLog`. The `Program.cs` comments that said Migrate has no DI now say that the rewrap mode builds no container.
- **Deploy:** the service `cv-import-replay` in `deploy/docker-compose.yml`; `SERVICE_IMAGE` in `deploy/systemd/jobbliggaren-reconcile.sh` and its test.
- **Tests:** `tests/Jobbliggaren.Application.UnitTests/Resumes/Replay/`; `tests/Jobbliggaren.Worker.IntegrationTests/Resumes/Replay/`; `tests/Jobbliggaren.Architecture.Tests/CvImportReplayBoundaryTests.cs` and `AuditingLayerTests.cs`; `tests/Jobbliggaren.Migrate.UnitTests/DeployComposeCvImportReplayTests.cs`. `CvPdfFixtures` moved to `tests/Shared` and is linked into the Api and Worker integration projects, its namespace unchanged, and `Jobbliggaren.Worker.IntegrationTests` gains a `QuestPDF` package reference (centrally versioned, already a product dependency).
- **Documents:** the runbook `docs/runbooks/cv-import-replay.md`; the dated amendments of ADR 0033, 0035 and 0049 and, as a local file, of ADR 0100. The doc comments of `IBinaryFieldOpener` and `BinaryFieldOpener` no longer say that no system-scope read of an original exists: they say the opener opens only under the key of the owner its scope is bound to, an owner downloading their own file or the one owner a replay scope serves (read in the working tree on 2026-12-01).

### Conditions and where each lands

security-auditor's conditions of 2026-11-30 (G1, G2, L8a-1 to L8a-15) and of 2026-12-01 (M1 to M7, m1 to m9):

| Condition | Lands in |
|---|---|
| G1, the delta screening decided by Klas before the code | *The DPIA #659 delta screening, as adopted*; adopted 2026-12-01 |
| G2, K1 and K2 | Answered (*Klas's decisions*); the answer to K2 is the standing Blocker |
| L8a-1, explicit ops command; never a job, a hosted service or reachable from the Api; `migrate` stays without a key | D1, D3, D11, D13 |
| L8a-2, a scope per owner | D5 |
| L8a-3, no key created, an owner without a key skipped | D3, D5 |
| L8a-4, the opener stays owner-bound, its callers pinned | D13 |
| L8a-5, the read-only session, a projection of plain columns | D3, D4 |
| L8a-6, plaintext only during a file, the buffer zeroed, a time limit | D5; *Residuals* for what is not zeroed |
| L8a-7, a type name and a count only | D6, D7 |
| L8a-8, the exclusions in SQL before decryption, each counted | D4 |
| L8a-9, one cutoff, no lower bound, the floor | D4, D9 |
| L8a-10, one line from a record of integers, enums, timestamps and the commit | D6 |
| L8a-11, pre-registered sets | Vacuous: none is built (D6) |
| L8a-12, audit rows | D8 |
| L8a-13, the policy and the terms | *Run gates*: parts 1 to 3 and the terms sentence; part 4 is not met (*security-auditor's standing Blocker*) |
| L8a-14, synthetic fixtures | D13 |
| L8a-15, the purpose | *Klas's decisions* |
| M1, the callers of the opener pinned by IL dependency | D13 |
| M2, a series-wide cutoff in code, not after the start, the floor again, no total on a failed or below-floor run | D4, D6, D9 |
| M3, a start row and an end row under two event types, the payload pinned | D8 |
| M4, no core dump, a read-only root, `--rm`, nothing the replay starts off the awaited chain lets an exception escape (a cancellation of the work's tokens runs in a task that discards what a callback throws, #2382), the sentinel in stdout and stderr | D7, D11; *Where the build differs from the adopted text*, 13.5 R-L4 |
| M5, the writable context outside the owner scopes | D8 |
| M6, the terms sentence as a run gate | *Run gates* |
| M7, the screening text | *The DPIA #659 delta screening, as adopted* |
| m1, a warmer that returns a bool and has one caller | D5, D13 |
| m2, two files mounted, three `FieldEncryption__*` keys | D11 |
| m3, `cpus`, and the limit recorded as cooperative | D5, D11 |
| m4, the chain's tests unedited, no file name, no logger, the result not a `record` | D2 |
| m5, no encryption interceptors on the read context | D3 |
| m6, owners and files in sequence | D5 |
| m7, a skipped count or a missing-owner count above zero is escalated | *Run gates* |
| m8, the commit is stated and normalised | D1 |
| m9, an auditor pin for the registration class and Migrate; the series extends no retention | D13; *Run gates* |

## Amendment 2026-12-06 — the chain takes the skill concepts that are never proposed from a CV (#2365 PR K, K3 (A))

Additive. D2, D3 and D12 are not rewritten: they record what PR #2381 built. This section says which of their sentences no longer describe the code, and what holds instead. It was written by `adr-keeper` for the driving session from its brief and adds no decision of its own. The code facts were read in the working tree on 2026-12-06 before any commit of PR K existed, so no commit is named. The review files it cites are local and gitignored.

### Why

Klas decided K3 on 2026-11-30. The question, as `security-auditor` put it: "Får motorn FÖRESLÅ ett kompetensbegrepp som kan avslöja religion, fackligt medlemskap, politisk åsikt, hälsa, sexuell läggning eller etniskt ursprung, när det lyfts ur erfarenhet, utbildning, projekt, uppdrag, kurser, certifikat, legitimation eller körkort?" Option (A) read "Nej, aldrig föreslaget, för både reserven och den deklarerade vägen. Användaren kan fortfarande lägga till det själv. Det rekommenderar jag." His answer: **"(A) Nej, aldrig"**.

`senior-cto-advisor` routed the filter to its own PR, PR K, merged before PR 2 of #2365 (Decision B of 2026-12-06, `docs/reviews/2026-12-06-2365-pr2-review-senior-cto-advisor.md`), and placed it at the proposal boundary in `CvImportAnalysis`, never inside `SkillTaxonomyIndex` or `SkillResolver`, which also serve the user's own additions. The rule itself is recorded in the ADR 0079 STEG 3 amendment of 2026-12-06, a local, gitignored file.

### D2 now

D2 says `CvImportAnalysis` is "over four ports". It is over five: the four D2 names and `INeverProposedSkillConcepts` (`Jobbliggaren.Application.Resumes.Abstractions`; one member, `bool Contains(string conceptId)`; a predicate only, the set is not handed out). After `ISkillResolver.ResolveDetailed(content.Skills, …)` a concept the port contains is dropped before the `ProposedSkill` projection.

D2 says "The handler's constructor is unchanged", and that no caller that constructs the handler by hand and no existing test of the handler is edited. That described PR #2381. `ImportResumeCommandHandler` now takes `INeverProposedSkillConcepts` as one more constructor parameter, directly after `ISkillResolver`, and passes it to the `CvImportAnalysis` it still builds inside `Handle` (dotnet-architect's pre-code ruling of 2026-12-06, `docs/reviews/2026-12-06-2365-prk-precode-dotnet-architect.md`). The callers that construct the handler or the analysis by hand were edited for the new parameter: `ImportResumeCommandHandlerTests` and `CvImportAnalysisTests` (`Jobbliggaren.Application.UnitTests`), `CvChainProbe` (`Jobbliggaren.QA.Corpus`), and `CvImportReplayLab` and `PnrConsentCaptureEncryptionTests` (`Jobbliggaren.Worker.IntegrationTests`). Each passes the real loaded set, never a substitute: the loader's own instance, or, in `CvImportReplayLab`, the one the chain module registers. `ImportResumeCommandHandlerTests` also gains `Handle_AResolvedConceptThatIsNeverProposed_IsNotPersistedAsASkillProposal`.

The reading in D2 and in *Evidence* that the handler's 58 existing tests pass unedited, and the *Evidence* row that the QA.Corpus harness constructs the handler "unedited", are dated readings of 2026-12-01 about PR #2381. They stay as the record of that PR and do not describe those files now.

### D3 now

D3's list of what the replay's container holds gains one entry. Through `AddCvImportChain` the container also holds `INeverProposedSkillConcepts` (`CvImportReplayCompositionTests.TheContainer_HoldsTheLoadedNeverProposedConcepts`), so a replay measures the import with the filter. Nothing else in D3's two lists changes.

### D12 now

D12 says the parity test "pins the module's six registrations by name". The module registers seven services: the six D12 names and `INeverProposedSkillConcepts`. The seventh is registered as an instance, loaded when the module is called (`services.TryAddSingleton<INeverProposedSkillConcepts>(NeverProposedSkillConceptsLoader.Load())`), so a missing or malformed artefact stops a host and the replay at composition and not at the first import. `CvImportChainRegistrationParityTests` now also compares the type of a registered instance, pins seven registrations by name, and has a test that the seventh is the loaded artefact registered as an instance.

### The read of stored proposals

`GetParsedResumeSkillsQueryHandler` (`GET /api/v1/resumes/parsed/{id}/skills`) takes the port as well and drops a stored proposal the port contains before it groups the rest (`security-auditor`'s review of PR K, Minor 1). The stored row is not rewritten. `GetParsedResumeSkillsQueryHandlerTests.Handle_ShouldNotReturnAStoredProposal_ThatIsNeverProposed` pins it.

### The data

The members are data, not C#: the embedded artefact `src/Jobbliggaren.Infrastructure/Taxonomy/never-proposed-skill-concepts.v30.json` (`listVersion`, `taxonomyVersion` "30", and per concept its `conceptId`, the taxonomy's `preferredLabel` and its Art. 9(1) `category`). `NeverProposedSkillConceptsLoader` (internal, `Infrastructure/Taxonomy/`) reads it as strict JSON and refuses a null document, a missing `listVersion` or `taxonomyVersion`, an empty list, an invalid concept id and a repeated concept id; its message names the rule and the entry's position, never the id or the label. `NeverProposedSkillConcepts` (internal sealed) holds the ids in a frozen set with ordinal comparison.

### Who decides the membership

`security-auditor` signs it (`senior-cto-advisor`'s Decision B, on her condition L3-4 of 2026-11-30 that every change of the artefact is reviewed by her, `docs/reviews/2026-11-30-2365-l3-l8a-security-auditor.md`); the session proposes and does not decide. Her signature, with its date, the reviewed head and the membership digest, is recorded in the ADR 0079 STEG 3 amendment of 2026-12-06, a local, gitignored file. The digest the signed membership must hash to is pinned in `NeverProposedSkillConceptsArtefactTests.TheMembership_IsTheSignedOne` (SHA-256 over the member concept ids, sorted ordinally and joined by a line feed), so a change to the membership fails until the reading is redone and her signature moves with it. `TheMembership_WasReadAgainstTaxonomyVersion30` fails on a taxonomy refresh until the new version has been read.

### The pins added

- `NeverProposedSkillConceptsArtefactTests` and `NeverProposedSkillConceptsLoaderTests` (`Jobbliggaren.Application.UnitTests`, `Taxonomy/`).
- `CvImportAnalysisNeverProposedSkillsTests` (`Jobbliggaren.Application.UnitTests`): the real extractor, segmenter, resolver and loaded set over synthetic DOCX files. An exact Art. 9 label as the only Skills item gives no proposal; `security-auditor`'s control D, an interests line under an inline skills heading, proposes no filtered concept; a skill beside a filtered one is still proposed; no member's label or synonym proposes a member.
- `ImportNeverProposedSkillsTests` (`Jobbliggaren.Api.IntegrationTests`): through the import endpoint to the stored `skill_proposals` column and the read the guide calls (`GET /api/v1/resumes/parsed/{id}/skills`).
- `SkillProposalBoundaryTests` (`Jobbliggaren.Architecture.Tests`): only `CvImportAnalysis` constructs a `ProposedSkill`, and only `CvImportAnalysis`, `ImportResumeCommandHandler` and `GetParsedResumeSkillsQueryHandler` take the port.

Every CV in these tests is invented.

### Outside this change

Decision B leaves these out, unless `security-auditor`'s review requires them: rows written before the filter, of which her review required the read above and no rewrite; `occupation_proposals`; and the reserve path (PR 3 of #2365). The replay-comparison change and every replay run are separate and are not part of PR K. Nothing here is a GO to run the replay.

## Amendment 2026-12-14 — the stored side of the skills comparison passes the never-proposed filter, and the skills comparison carries two members (#2365, the replay comparison)

Additive. D4, D6 and D13 are not rewritten, and nor is the 2026-12-06 amendment. This section says which of their sentences no longer describe the code, and what holds instead: D4's second boolean and its `CASE`, D6's transitions for skills, the 2026-12-06 "D3 now" (which it completes) and D13's list of pins. It was written by `adr-keeper` for the driving session from its brief and adds no decision of its own. The choice is Klas's (alternative 1 of 2026-12-06). The rule for reading a line against an earlier one is senior-cto-advisor's. The allowance on the totals and its three properties are security-auditor's. The shape of the code is dotnet-architect's. It holds from the merge commit of PR #2405. The review files it cites are local and gitignored.

### Why

Klas decided K3 (A) on 2026-11-30, and PR K (#2392) built the filter. On 2026-12-06 senior-cto-advisor put this to him as option 1 of three (`docs/reviews/2026-12-06-2365-pr2-review-senior-cto-advisor.md`): "Omkörningen tar bort samma begrepp ur de sparade förslagen innan den jämför. Då mäter den bara inläsningen av CV:t, och din regel gäller som du skrev den, efter PR 2 och efter varje senare PR." His answer: **"1. Rensa sparade förslag (CTO Rek.)"**.

The reason is in the question's premise. With the filter, a CV whose only stored proposal was a never-proposed concept goes to no proposals on purpose, and the replay could not tell the filter from a fault in PR 2. With the stored side filtered, `nonEmptyToEmpty` for skills measures only the reading of the CV, and his rule holds as he wrote it, for skills and for occupations: above zero is a regression of the release under measure, fixed forward or reverted in the same session.

The 2026-12-06 run was made before this. Its release, `584d0d3a0`, has no artefact, and its stored side was the import's raw emptiness. It is the last reading of the unfiltered instrument, and the second run is the first reading of the filtered one. *The comparison rule* says how the two are read side by side.

### D4 now

D4 says that for an eligible file the work list holds three booleans read by SQL from the parse row, the second being that `skill_proposals` is a non-empty array, and that a `CASE` guards `jsonb_array_length`. For skills that is no longer so. The first and the third boolean are unchanged. The second is one yes/no that the statement computes:

- **What it is.** `stored_skills_offered`, the work item's `StoredSkillsOffered`. The names `skills_non_empty` and `SkillsNonEmptyAtImport` are gone, because the value is no longer raw non-emptiness. It is true when the stored `skill_proposals` is an array that holds at least one element whose `conceptId` is a string outside the never-proposed membership. That is what the read of stored proposals offers from that row today: `GetParsedResumeSkillsQueryHandler` drops a stored member before it groups.
- **What reads false.** A value that is no array (no parse row, `{}`, JSON null, a scalar), and an element that is no object or has no string `conceptId`, because it names no concept. A `CASE` guards `jsonb_array_elements`, which raises on a non-array.
- **The comparison.** Exact and ordinal, as the chain's `Contains` is: case-sensitive, no normalisation, a space significant. `COLLATE "C"` makes that a property of the statement's text and not of the database's collation. The test is `IS NOT TRUE`, so a parameter that is null or holds a null never reads every file as empty. The loader refuses an empty list and an invalid id, so that case is declared unreachable and pinned only for how it degrades.
- **The ids.** One `text[]` parameter, `@never_proposed`, bound by `CvImportReplayCohort` and never interpolated into the statement text. It is named in the cohort statement only, never in `SealedContent`, `Exclusion` or `Source`, because the value is reported and never decides which file is eligible.
- **One boolean.** The raw emptiness of the stored list is not read beside it, because the two together would say of one file that its stored proposals held never-proposed concepts only. No element and no `conceptId` leaves the statement.
- **Unchanged.** `occupation_proposals` is read as before, by `jsonb_array_length` under its own `CASE`.
- **Seven columns,** in this order: `exclusion`, `file_id`, `owner_id`, `content_type`, `has_parse_row`, `stored_skills_offered`, `occupations_non_empty`. The three that had no alias now have one, so the set can be pinned.
- **Not read.** The box's collation, and whether any stored row holds a never-proposed concept (CLAUDE.md §9.2).

### D3 now

The 2026-12-06 "D3 now" says the container holds `INeverProposedSkillConcepts`, so a replay measures the import with the filter. That stays true, and it is not the whole of it. The stored side reaches the membership by a second route, and the cohort reader takes it outside the container:

- `CvImportReplayCohort` holds the ids as a field, read once through `NeverProposedSkillConceptsLoader.LoadConceptIds()` (`internal static`, `Infrastructure/Taxonomy/`). The reader is constructed when the runner is resolved, which is before the start row.
- The loader keeps one validation. It moved out of `LoadFrom` into a private `ReadConceptIds`, and `Load` (the instance `AddCvImportChain` registers), `LoadFrom` and `LoadConceptIds` all go through it. The two results are equal by construction and are not the same instance. `TheStatementsPredicate_AgreesWithTheChainsFilter_OnEveryConceptOfTheTaxonomy` closes that gap mechanically (*The pins added*).
- The ids are an input of the cohort reader beside the container, as the constants of `CvImportReplayPolicy` are. Neither of D3's two lists changes.
- The port stays a predicate, and the registered instance hands out no set. `LoadConceptIds` has one caller, `CvImportReplayCohort`, and that is pinned.

The cohort statement is thus a second read-side application of the membership, beside `GetParsedResumeSkillsQueryHandler`.

### D6 now

D6 lists the transitions of skills and of occupations alike as five integers against the import's plain columns. That holds for occupations. For skills it no longer does.

**The allowance** (security-auditor, 2026-12-14, ADR 0197 D6; `docs/reviews/2026-12-14-2365-replay-comparison-precode-security-auditor.md`):

- `totals.skillTransitions` carries exactly `nonEmptyToEmpty` and `noParseRow`. `nonEmptyToEmpty` counts a file whose stored proposals offer a skill (*D4 now*) and whose chain proposes none now. `noParseRow` counts a file whose parse row is gone.
- `emptyToNonEmpty`, `stayedEmpty` and `stayedNonEmpty` leave the record, and so the run line and the end audit row.
- This holds for every run, as structure and not only at a boundary: the line does not know where a boundary lies.
- `occupationTransitions` keeps all five. No other member of the record or the totals is added or removed.

**Why.** Filtering the stored side makes derivable, from an unfiltered line and a filtered one, the number of files whose stored proposals were only never-proposed concepts. She found that number not admissible, on four grounds. It is no Blocker: it is an aggregate over a subset of the cohort with no key to link on, so in the ordinary case it is no personal data (recital 26, and recital 162 by analogy).

1. It lies outside what K1 approved. L8a-10 is an exhaustive list, and a count against a set is allowed only on L8a-11's condition that the set holds no concept that could reveal a special category. The never-proposed set holds nothing else. A number that can be derived from the lines is output, even if nobody prints it.
2. It makes R-L2 false. The adopted DPIA text says a difference between runs gives structural classes, never content. The isolated effect of the filter is a class whose only characteristic is Art. 9 content, and making an adopted sentence untrue without a new screening conflicts with Art. 35(11) and 5(2).
3. It serves no registered purpose. senior-cto-advisor rejected a count of special-category inference on Art. 5(1)(b) and (c) (alternatives (b) and (c) under *The comparison rule*): the filter working is policy, not a fault. A subtraction that lets the number through would be (c) without review.
4. It recurs. The stored side does not depend on the parser, so the identity is exact at every later change of membership while parse rows exist, and a change of one concept would give one cell per concept: the count per skill concept she refused on 2026-11-30.

**Why this shape.** Keeping `emptyToNonEmpty` or `stayedEmpty` beside `nonEmptyToEmpty` removes the exact identity and still leaves a positive lower bound on the same number. With `nonEmptyToEmpty` alone, two things remain: an upper bound, which is harmless, and a lower bound that exists only if the number of files that now have proposals falls sharply (*Residuals added*). The cost to the purpose is the direct signal for the skills fix among files with a parse row. It falls in the same window as the risk, because all three removed classes are 0 once the parse rows have expired. senior-cto-advisor weighed that cost and accepted it (*The comparison rule*, trade-offs).

**The properties the build has** (her P1 to P3):

- **P1.** In a filtered line no field, and no combination of fields, determines the number of files with a parse row whose stored skills side is non-empty (or empty) after the filter. "Determines" means an identity that holds for all data. No member counts the stored side other than through `nonEmptyToEmpty`.
- **P2** (L8a-5). The stored side reaches the process as one filtered boolean per file, computed in SQL. The ids are bound and never interpolated, the raw emptiness is never read beside it, and no element and no `conceptId` leaves the statement.
- **P3.** No one computes a figure across a membership boundary from skill-dependent members of lines on both sides of it. Such a figure is written down nowhere: not in the register, an issue, a PR, a commit, the chat, a review or memory.

**The shape in code** (dotnet-architect, second sitting). The skills comparison has its own type, `CvImportReplaySkillTransitionCounts(NonEmptyToEmpty, NoParseRow)`, and its own enum, `CvImportReplaySkillTransition`, with the same two names. `CvImportReplayClassifier.SkillTransition(hasParseRow, storedOffered, offeredNow)` returns `NoParseRow` where there is no parse row, `NonEmptyToEmpty` where the stored side offers and the chain now proposes none, and null for every other file, so one enum member stands for one count. `CvImportReplayTotals.From` holds two counters for skills. The skills side is never classified into the three removed classes: no call of `Transition` with the stored side, no array of five for skills, and no local that holds one of the removed counts. D6 works only if the classes computed are the classes reported, and a count held in `From` is one edit from the record, which a pin on the members would not see. Occupations keep `Transition`, `CvImportReplayTransition` and `CvImportReplayTransitionCounts` unchanged. The totals member keeps the name `SkillTransitions`. In the run line it is `"skillTransitions":{"nonEmptyToEmpty":n,"noParseRow":m}`, and in the audit payload `SkillTransitions` with `NonEmptyToEmpty` and `NoParseRow`. Both keys are the two the five-member shape already wrote, so G0 reads the same key on both sides of the change.

**From which commit.** The skills transitions have these two members from the merge commit of PR #2405. A line printed, or an end audit row written, before it carries five members for skills and names its own commit in `statedReleaseCommit`. The 2026-12-06 line is such a line. dotnet-architect's grep over `src/` of 2026-12-14 found no reader of a `System.CvImportReplayCompleted` payload, so no code reads the earlier shape.

**The 2026-12-06 line is not changed.** It was admissible when written: no filter existed, and its stored side was the import's raw emptiness. With the allowance, no later line carries the other half of the subtraction, so its three skill-transition fields have no counterpart and are compared with nothing (P3). The processing register is local and never committed (ADR 0072), and so is its run log.

**L8a-11 now** (security-auditor, 2026-12-14, her review of PR #2405). D6's sentence "L8a-11 is therefore vacuous: no set is registered" and the conditions table's row "L8a-11, pre-registered sets | Vacuous: none is built (D6)" no longer describe the code from the merge commit of PR #2405. One set reaches the replay: the never-proposed membership (K3 (A)). It is applied as the import's own exclusion on both sides of the skills comparison: in the chain since PR K (#2392), and in the cohort statement's `stored_skills_offered` since PR #2405. No member of the record counts files by whether their concepts fall inside that set. P1 holds that no field and no combination of fields in a line determines the number of files whose stored skills were never-proposed concepts only. P3 forbids that figure across lines. L8a-11's condition binds any count against a set, and this set holds nothing but concepts that could reveal a special category, so a member that counted against it is not admissible (security-auditor, 2026-12-14).

### The comparison rule

senior-cto-advisor, 2026-12-14, with the amendments of his Addendum 1 (`docs/reviews/2026-12-14-2365-replay-comparison-senior-cto-advisor.md`). The operative form, with the field table, is `docs/runbooks/cv-import-replay.md`, "Comparing a line with the one before it". The rule adds no member and no code: the change of members in *D6 now* is the allowance and is separate.

The 2026-12-06 line is the last reading of the unfiltered instrument, and the second run is the first reading of the filtered one. Across that boundary a field is compared only if nothing it counts passes the never-proposed filter. From the second line on one side of a boundary, every field compares run to run again, until the membership changes. `nonEmptyToEmpty` is read within one run and needs no earlier line.

- **The boundary (R1).** Two lines lie across a boundary when their stated commits carry different never-proposed memberships. The membership is the digest pinned in `NeverProposedSkillConceptsArtefactTests.TheMembership_IsTheSignedOne`, read from the repository at each commit and never from the box. A commit with no artefact counts as a different membership, and `584d0d3a0` has none. "The previous line" is always the previous `Completed` line: a `BelowFloor` or `Failed` line has no totals. The boundary is also a run gate (*Run gates now*).
- **The allowance, A (R2).** The previous line's `cohort` minus its `processed`: files of that cohort that reached no outcome class. For the 2026-12-06 line A is 0, so every inequality below is exact for the second run.
- **Validity (R3).** `cohort` must not exceed the previous line's `cohort`, which is 115 for the 2026-12-06 line. The cutoff is code (D9), so a cohort can only shrink. If it rises, nothing is compared and it is escalated to Klas with the runbook's other escalations.

**The gates (R5).** Each is a regression of the release under measure, with Klas's remedy: fix forward or revert in the same session.

| Gate | Fires when | Against the 2026-12-06 line |
|---|---|---|
| G0 (Klas's rule, unchanged) | `nonEmptyToEmpty` is above zero, for skills or for occupations | Within the run, no baseline |
| G1, a lost section | `noUsableText + notFound + degraded` is above the previous sum plus A | Above 34 |
| G2, lost occupations | `occupationProposalsEmpty` is above the previous value plus A | Above 23 |
| G3, the chain no longer completes | `failedAnalysis + failedTimedOut` is above A | Above 0 |
| G4, lost skill proposals | `skillProposalsEmpty` is above the previous value plus A | Not across a boundary: it first applies at the third run, against the second |

A gate that fires is certain: the cohort only shrinks, and a file that leaves it and a file that gains both lower these counts, so only a loss, or a file counted in A, raises them. A gate that does not fire does not prove there was no loss. The gates see what the transitions cannot: a file without a parse row has nothing to compare with, and a file whose chain fails is classified in no transition at all.

- **Not compared across a boundary (R4, as amended).** `readUnresolved` and `readResolved` each alone, and `skillProposalsEmpty` and `skillProposalsNonEmpty`. The 2026-12-06 line's three removed skill-transition fields have no counterpart in a later line. No figure is formed from any of them across a boundary (P3). Every other field compares as it stands, and the sections read with entries compare as `processed − (noUsableText + notFound + degraded)`, which is the same number as `readUnresolved + readResolved` and is built from no skill-dependent member.
- **Observations, and no gate (R6).** `notFound` is expected to fall, which is PR 2's purpose. If it does not fall, that is information for PR 3 and no trigger to revert. The sections read with entries are expected to rise. **The skills fix signal:** between two lines on the same side of a boundary, `skillProposalsNonEmpty` above the previous value plus A is certain, because a file the previous line counted without skill proposals now has some. It is net of losses and departures, so if it does not fire, that proves nothing. `skillTransitions` carries no `emptyToNonEmpty`, so this is the skills fix signal.
- **Attribution under G0 (R7).** A skills `nonEmptyToEmpty` in a filtered line can be a file whose stored proposals mixed a never-proposed concept with another, where an earlier release lost the other one. The unfiltered instrument could not see that loss, because the never-proposed concept kept the list non-empty. The gate fires as written. Revert is the remedy once the cause is shown to be the release under measure, and otherwise the remedy is fix forward. The cause is shown on the code and the corpus, never by a further read of the box and never by a figure formed across the boundary (P3).
- **The definitions under the filter (R8).** `readResolved` is a Skills section with entries, at least one of which resolves to a concept that may be proposed. `readUnresolved` is a Skills section with entries, none of which does.

**What it rests on.** One instrument per comparison (Ford, Parsons and Kua 2017, ch. 2; Winters, Manshreck and Wright 2020, ch. 7). PR K changed the instrument for every field that depends on skill proposals, so those fields get a new baseline at the first filtered reading, and the fields the change did not touch keep the old one. Klas's rule never needed the baseline, because a transition compares now with stored inside one run.

**Not taken.** The rule is approach (a). These were weighed against it:
- **(b) Reading the class before the filter.** A pre-filter `readResolved` beside the post-filter proposals would give, by one subtraction, exactly the count the allowance closes, with no floor on it and no review under D6. It would also put a fact from before the policy on the import's shared result.
- **(c) A further count of the files whose only skills were never-proposed.** It is a count of special-category inference that answers no question about a fault.
- **(d) Re-measuring the baseline.** It would be one more decryption of every original under the standing Blocker, to buy a cleaner delta once (Art. 5(1)(c)).
- **A gate on `notFound` alone.** It is weaker than G1: it rises legitimately when extraction improves, and it misses a section that keeps its heading and loses its entries.

**Trade-offs accepted.**
- **The second run only.** Whether PR 2's newly read sections resolve to concepts that may be proposed cannot be told apart from the filter's effect. The seven corpus arms of Klas's corpus gate are the evidence for that on forms.
- **The second run only.** A lost skill proposal in a file without a parse row is invisible, unless its whole section is lost (G1). G4 covers it from the third run.
- **The net gates miss a loss that a gain offsets.** Per-file outcomes would close that, and D4 and D6 forbid them.
- **From the third run, while the cohort's parse rows exist.** security-auditor derived that window from the constants of `ParsedResumeRetentionJob`: about 120 days after the cutoff, not measured. In that window a skills fix is read net, through the skills fix signal. It is never read as the number of files the import left without skill proposals that now get some. Occupations keep that number. The cost ends when the parse rows do: every transition class except `noParseRow` is then 0.
- **Nothing compensates with a member.** Keeping `emptyToNonEmpty` beside `nonEmptyToEmpty` leaves a positive lower bound on the number she ruled inadmissible, and the gross fix signal is that bound. A member that restores it restores what she closed, and it would be hers under D6 in any case. The compensation is the net signal above, which costs nothing.

### Run gates now

*Run gates* gains one gate. The runbook numbers it 6 under "Before a run", and this ADR's own list is numbered differently. In senior-cto-advisor's words:

> **The never-proposed membership is the previous `Completed` run's, or security-auditor has answered for the change in writing.** Read the digest in `NeverProposedSkillConceptsArtefactTests.TheMembership_IsTheSignedOne` in the repository, never on the box, at the commit you will state and at the previous `Completed` run's commit. A commit with no artefact is a different membership. If they differ, there is no run until her written answer, given at her review of the membership change (L3-4), says whether the two releases otherwise read skills alike. `584d0d3a0` has no artefact, so this gate applies to the first run after the 2026-12-06 line.

The second run is the gate's first instance.

Run gate 5 stands: the processing register's run log is the durable record. The register is local and never committed (ADR 0072).

### Residuals added

Each is accepted and known, as security-auditor lists them under her condition 4. None is a promise, and none is closed by this amendment.

- **A lower bound remains if the number of files that now get proposals collapses.** With `nonEmptyToEmpty` alone, a lower bound on the number she ruled inadmissible exists only in a gross regression on the now-side. The upper bound that also remains is harmless.
- **The gate of her condition 3 covers the now-side across a membership change that two runs span.** It is a rule about when a run is made. The risk needs a coincidence, which is why she graded it Minor.
- **`readUnresolved` under R8 now also counts sections that reach only never-proposed concepts.** R-L2's residual for departures (two runs whose eligible counts differ by one can be differenced to that file's outcome classes) therefore reaches such a class. It is the same kind of residual as before and no new one.
- **The window of about 120 days.** It is derived from the constants of `ParsedResumeRetentionJob` (lines 58 to 66), if the job runs. It is not measured and not a promise.

### A forward rule for occupations

If `occupation_proposals` ever gets a never-proposed filter (the priest groups, PR P or PR 4), `occupationTransitions` shrinks in the same way, in the same PR, and security-auditor reviews it (her condition 5). Until then occupations keep five members.

### The pins added

D13 gains these. Every CV and every value in them is invented.

- **`Jobbliggaren.Application.UnitTests`, `Resumes/Replay/`:**
  - `CvImportReplayRecordTests.Totals_AreIntegersAndThreeGroupsOfIntegersAndNothingElse`: the skills group has exactly `NoParseRow` and `NonEmptyToEmpty`, the occupation group keeps its five, and the totals name each by its type.
  - `CvImportReplayRecordTests.EveryClassHasItsCount`: the names of `CvImportReplaySkillTransition` equal the members of `CvImportReplaySkillTransitionCounts`.
  - `CvImportReplayRecordTests.TheRunLine_IsOneLineOfJsonWithTheResultByName`: the keys of `skillTransitions` and of `occupationTransitions` in the line.
  - `CvImportReplayRecordTests.Totals_TheStoredSkillsSide_ReachesNonEmptyToEmptyAndNothingElse` (P1): over every combination of parse row, skills now, occupations at import and occupations now, the totals with the stored side offered everywhere equal the totals with it offered nowhere, except `SkillTransitions.NonEmptyToEmpty`. It is the pin that catches an existing member given a new meaning.
  - `CvImportReplaySqlTests`: `EachStatement_NamesExactlyTheParametersItsReaderBinds` (the cohort statement names `cutoff`, `discarded` and `never_proposed`; the content statement names `cutoff`, `discarded`, `file_id` and `owner_id`), `TheStoredSkillsPredicate_IsInTheCohortStatement_AndInNoFragmentThatDecidesEligibility`, `TheStoredSkillsPredicate_GuardsANonArray_AndReadsAnUnknownComparisonAsOffered`, `TheCohortStatement_ReadsTheStoredSkillProposalsThroughThePredicateOnly` and `TheCohortStatement_SelectsSevenColumns`, the unit twin of the Postgres pin below, which runs at pre-commit.
  - `NeverProposedSkillConceptsArtefactTests.TheIdsHandedToTheReplaysStatement_AreTheSignedMembership` (`Taxonomy/`): the digest of `LoadConceptIds()` equals the signed membership, which ties the parameter to her signature.
- **`Jobbliggaren.Architecture.Tests`:** `SkillProposalBoundaryTests.Only_the_replays_cohort_reads_the_never_proposed_concept_ids`: the call sites of `NeverProposedSkillConceptsLoader.LoadConceptIds` across the production assemblies are exactly `CvImportReplayCohort`, outermost type folded.
- **`Jobbliggaren.Worker.IntegrationTests`, `Resumes/Replay/CvImportReplayStoredSkillsTests`** (Testcontainers, a real Postgres):
  - `TheCohortStatement_ReturnsExactlySevenColumns`: the names and types of the statement's own row description, which rule out a count where a yes/no is meant (P2). It is the binding pin.
  - `TheStatementsPredicate_AgreesWithTheChainsFilter_OnEveryConceptOfTheTaxonomy`: the predicate in PostgreSQL reads a one-concept row as offered exactly when the replay container's own `INeverProposedSkillConcepts` does not contain the concept, for every concept of the taxonomy and for each member case-flipped and with a leading or trailing space. Each probe is serialised by the column's own EF converter, so a renamed JSON key would fail it. It asserts only that two implementations of one predicate agree, and nothing about which rows exist.
  - `AStoredRowHoldingOnlyNeverProposedConcepts_ReadsAsOfferingNoSkill`, `AStoredRowHoldingANeverProposedConceptAndAnother_ReadsAsOfferingSkills` and `AStoredRowWithoutANeverProposedConcept_ReadsAsItsListIsEmptyOrNot`.
  - `Run_AFileWhoseOnlyStoredProposalIsNeverProposed_AndThatGetsNoneNow_IsNoNonEmptyToEmpty`: a whole run, above both floors.
  - `AStoredValueThatIsNoArray_OrAnElementThatNamesNoConcept_ReadsAsOfferingNoSkill` and `TheStatementsPredicate_HandedANull_StillReadsAConceptThatMayBeProposedAsOffered`, both declared unreachable: the column is `NOT NULL` with the default `'[]'` and its one writer serialises a list of proposals, and the loader refuses a null. They assert only that the read side degrades safely.
- **The premise of the stored-row tests (AGENTS.md §5 `Tests:`).** A stored row that holds a never-proposed concept is one today's import does not write. The actor that wrote such rows is the import before PR #2392, which is retired. The tests rebuild its output from the live parts (`CvImportReplayLab.ProposalsOfTheImportBeforeTheFilterAsync`: the chain's own Skills items, resolved and not filtered, serialised by the column's converter), assert that it holds what the test says, and write it over the row. The pins that today's writer stores none are `SkillProposalBoundaryTests.Only_the_import_chain_constructs_a_skill_proposal`, `CvImportAnalysisNeverProposedSkillsTests`, `ImportResumeCommandHandlerTests.Handle_AResolvedConceptThatIsNeverProposed_IsNotPersistedAsASkillProposal` and `ImportNeverProposedSkillsTests`.
- **Edited, not added.** `CvImportReplayRunnerTests` and `CvImportReplayIntegrationTests` now build and read the skills totals as the two-member type, and the integration test asserts its ten compared files on `OccupationTransitions.StayedNonEmpty`. `ReplayTestData.Item` takes `storedSkillsOffered`.

### Outside this change

- security-auditor's standing Blocker on the replay (Art. 13(3), 5(1)(a) and 5(1)(b)) stands unchanged. It was not tried in her sitting of 2026-12-14, and this amendment does not touch it.
- This amendment allows no run. Every run, the second included, needs Klas's own GO, and the run gates stand, the new one among them.
- Klas's alternative 1 and his rule on `nonEmptyToEmpty` are not affected, and nothing in this amendment is put to him: the allowance fits inside security-auditor's authority under D6 and keeps R-L2 and K1's conditions true.
- Restoring a skills `emptyToNonEmpty` would be a member under D6 and goes to security-auditor first. It is no override of this amendment.
- PR 3, PR 4, PR P and PR G of #2365 remain.

## Amendment 2026-12-15 — the occupation side has a rule boundary of its own, and G0's occupation half is Klas's open question (#2367, ADR 0201)

Additive. D3, D12, the comparison rule, *Run gates* and *A forward rule for occupations* are not rewritten, and nor is either earlier amendment: the 2026-12-14 gate table stays as written. This section says what they say about occupations from the merge commit of the PR that carries [ADR 0201](./0201-a-stemmed-occupation-match-needs-a-whole-head-of-the-occupation-name.md), the head bound of the occupation deriver (#2367, PR P of #2365). It was written by `adr-keeper` for the driving session from its brief and adds no decision of its own. The boundary and the reading rules are senior-cto-advisor's (ruling of 2026-12-15, point 8). The pin's shape is dotnet-architect's. G0's occupation half is Klas's, and his answer is open. The code facts were read in the working tree on 2026-12-15 before any commit of the PR existed, so no commit is named. The review files it cites are local and gitignored, so the rules are restated here.

### Why

ADR 0201 makes the occupation proposals stricter. Three facts frame what follows (senior-cto-advisor, 2026-12-15):

- The cutoff is code (D9), and every file in the cohort was imported before the head bound.
- The stored occupation column holds no source strings (D4 reads it as `jsonb_array_length`), so a stored proposal cannot be recomputed under the bound or filtered at read time.
- So every run on this cohort, not only the first, carries the bound's effect in `occupationTransitions.nonEmptyToEmpty`: a CV whose stored proposals the bound now withholds goes from some proposals to none, on purpose, and G0 reads that as a regression.

Skills met the same kind of problem on 2026-12-14 and were answered by a boundary (R1) and an allowance, because the never-proposed membership is a set over output ids, and the stored side could be filtered by it. The head bound is not that kind of rule: it is an admission predicate over the input, the title and the heads of a name. There is nothing to filter the stored side by, so this amendment adds a reading rule over a pin and no replay code.

### The occupation boundary

A boundary of its own, beside R1's.

- **When two lines lie across it.** When their stated commits carry different head-rule digests.
- **The digest.** The one pinned in `OccupationNameHeadRuleArtefactTests.TheRule_IsTheRecordedOne` (a SHA-256 over the rule's values, in the order ADR 0201 D3 gives), read from the repository at each line's commit and never from the box. The value recorded when this section was written is `E104BBA5B606EFAE953734719682A0ED40E5C40407437C4E51F15E98246D204A`.
- **A commit with no artefact counts as a different rule.** `bb1e8e325` and every earlier commit have none, so every line made on a release before the head bound lies across the boundary from a line made after it.
- **A snapshot refresh is a boundary too,** because the file carries `taxonomyVersion`.
- **"The previous line"** is always the previous `Completed` line, as under R1.

### G2, and the occupation members, across it

- **G2 is not compared across the boundary,** as G4 is not across R1. The "Above 23" cell of the 2026-12-14 table, read against the 2026-12-06 line, does not apply to a line that lies across the occupation boundary from it. G2 applies again from the second line on one side of the boundary.
- **No figure is formed across the boundary** from `occupationTransitions`, `occupationProposalsEmpty` or `occupationProposalsNonEmpty` of lines on both sides of it, and such a figure is written down nowhere. It is the occupation analogue of P3, and it is subject to security-auditor's review of this amendment, which is open on 2026-12-15.

### G0's occupation half: Klas's question, and it is open

G0 is Klas's rule: `nonEmptyToEmpty` above zero, for skills or for occupations, is a regression of the release under measure, fixed forward or reverted in the same session. For occupations it now has a premise it did not have when he wrote it (*Why*). senior-cto-advisor ruled that the occupation half is Klas's to decide, and wrote the question for the driving session to put to him in plain text. The question and both answers, word for word:

> PR P gör yrkesförslagen strängare. Alla CV i omkörningen lästes in före ändringen, och deras sparade yrkesförslag kan inte räknas om. Därför visar varje kommande omkörning några CV som går från yrkesförslag till inga, med avsikt, och din regel (G0) läser det som en regression. Ska yrkesdelen av G0 jämföras med förra körningen i stället för med noll, med första körningen efter PR P som ny utgångspunkt?
> - **Ja (Rek.):** Första körningen efter PR P mäter ändringens effekt och larmar inte på yrken. Från körningen därefter larmar yrkesdelen när fler CV tappar alla yrkesförslag än i körningen före. Kompetensdelen gäller som du skrev den.
> - **Nej:** G0 gäller som skriven och larmar på yrken i varje körning på de här CV:na. Då gäller rätta eller backa, och jag rekommenderar ingen omkörning förrän en ny brytpunkt efter PR P är beslutad (en egen ändring av ADR 0197).

(In English: whether the occupation half of G0 compares with the previous run instead of with zero, with the first run after the change as the new baseline.)

**Status on 2026-12-15: Klas has not answered.** G0 stands as he wrote it until he does. senior-cto-advisor recommends "Ja", which is the "(Rek.)" above. The session gave no recommendation of its own.

**Why "Ja" is certain when it fires** (senior-cto-advisor):

- On one side of the boundary the stored side and the rule are the same in both runs, and departures only lower the count. A rise above the previous line plus A is therefore a file the reading lost (R5's proof).
- Under "Ja" the first run after the change measures what Addendum 2 of the #2365 ruling asked to have measured before code. That measurement can only be taken after the merge, because the replay reads the box's release.

**Where his answer goes.** It is not recorded here. When he gives it, it is recorded word for word in a dated section of this ADR, in the next #2365 PR, and PR P is not reopened. The merge of the change does not wait for it.

### Run gates now

*Run gates* gains one gate, which holds only while Klas's answer is open. The runbook numbers it 7 under "Before a run", and this ADR's own list is numbered differently.

> **No run on a release that carries `occupation-head-rule.v1.json` until ADR 0197 carries Klas's answer to G0's occupation half.**

A run needs Klas's own GO in any case (*Run gates* 1), and his GO for the second run is spent: it covers no later run. When his answer is recorded, the gate is deleted from the runbook in one edit.

### D12 now

D12 says the parity test pins the module's six registrations by name, and the 2026-12-06 "D12 now" says seven. The module registers eight services: those seven and the loaded `OccupationNameHeadRule`. It is registered as an instance, loaded when the module is called (`services.TryAddSingleton(OccupationNameHeadRuleLoader.Load())`), so a malformed artefact stops a host and the replay at composition and not at the first derivation, and one rule serves the Api, the Worker and the replay. `CvImportChainRegistrationParityTests` now pins eight registrations by name, and `TheOccupationHeadRule_IsTheLoadedArtefact_RegisteredAsAnInstance` pins that the eighth is the loaded artefact registered as an instance.

### D3 now

D3's list of what the replay's container holds gains one entry. Through `AddCvImportChain` the container also holds `OccupationNameHeadRule` (`CvImportReplayCompositionTests.TheContainer_HoldsTheLoadedOccupationHeadRule`), so a replay measures the import with the head bound. Nothing else in D3's two lists changes.

### The forward rule of 2026-12-14

*A forward rule for occupations* says that if `occupation_proposals` ever gets a never-proposed filter (the priest groups, PR P or PR 4), `occupationTransitions` shrinks in the same way, in the same PR, and security-auditor reviews it. PR P is the change that rule named. It did not add a filter. The head bound is an input-dependent admission predicate and not a membership over output ids, so `occupationTransitions` keeps its five members, and no replay code, no record member, no cohort statement and no stored column changes. The rule stands for a later filter: a never-proposed filter for the religious-office groups, if security-auditor finds one is needed (ADR 0201, *What survives this ADR*), is its own PR under it.

### Outside this change

- security-auditor reviews this amendment after the code, above all the rule that no figure is formed across the occupation boundary. Her review is not part of this record.
- Her standing Blocker on the replay stands unchanged, and this amendment allows no run: every run needs Klas's own GO, and the run gates stand, the new one among them.
- G0 is not changed by this amendment. It stands as Klas wrote it until he answers.
- The thirteen office lexemes are security-auditor's (ADR 0201).
- The comparison rule's own text, the 2026-12-14 gate table and the 2026-12-06 line are not edited.

## Amendment 2026-12-15 (#2418, ADR 0202) — the occupation boundary has a second key, the source-policy digest, and gate 7 waits for a second answer

Additive. D3, D12, the comparison rule, *Run gates* and *A forward rule for occupations* are not rewritten, and nor is any earlier amendment: the 2026-12-14 gate table and the Amendment 2026-12-15 (#2367, ADR 0201) stay as written. This section says what they say about occupations from the merge commit of the PR that carries [ADR 0202](./0202-the-occupation-deriver-is-fed-an-education-entrys-degree-and-an-experience-entrys-title-never-a-place.md), which narrows the strings the occupation deriver is fed (#2418). It was written by `adr-keeper` for the driving session from its brief and adds no decision of its own. The form of the key, the tie on gate 7 and the declaration rule are senior-cto-advisor's (ruling of 2026-12-15 on #2418, points 2 and 3 and *In-block fixes*). The pin's shape is dotnet-architect's. Klas's two G0 questions are his, and both are open. The code facts were read in the working tree on 2026-12-15 before any commit of the PR existed, so no commit is named. The review files it cites are local and gitignored, so the rules are restated here.

### Why

ADR 0202 changes which strings reach the occupation deriver, so the import proposes different groups for an unchanged CV: a CV whose stored proposals came only from an employer's or a school's name now gets none. The stored occupation column holds no source strings, so a stored proposal cannot be recomputed under the new policy (as under the head bound, Amendment 2026-12-15 (#2367)). The change moves no head-rule digest, because the head rule is untouched. Under the boundary as that amendment wrote it, two lines made on either side of this change would therefore lie on one side of it, and G0 would read the CVs that now go from some proposals to none in `nonEmptyToEmpty` as a regression. The boundary needs a second key.

### The occupation boundary now has two keys

- **When two lines lie across it.** When their stated commits carry different head-rule digests, as before, **or** different source-policy digests.
- **The source-policy digest.** The one pinned in `OccupationDerivationSourcesTests.ThePolicy_IsTheRecordedOne`. The fixture is fixed and invented (ADR 0202 D3).
- **Read from the repository at each line's commit and never from the box,** as the head-rule digest is.
- **A commit with no source-policy pin counts as a different policy.** `d0c4e04de` and every earlier commit carry none, so every line made on a release before this change lies across the boundary from a line made after it, even where the two carry the same head-rule digest.
- **Unchanged from the Amendment of 2026-12-15 (#2367):** a snapshot refresh is a boundary too, and "the previous line" is the previous `Completed` line.
- **There is no `PolicyVersion` constant.** The digest is the key (ADR 0202 D3).

### G2 and the occupation members, across it

Unchanged, and applied to the wider boundary. **G2 is not compared across it,** and **no figure is formed across it** from `occupationTransitions`, `occupationProposalsEmpty` or `occupationProposalsNonEmpty` of lines on both sides, and such a figure is written down nowhere.

### Proposals, not years

The boundary covers the proposals and not the years. The years pass (`OccupationExperienceDeriver`) reads the same policy, but it is not in the replay's container, so a replay line says nothing about years and no statement about years is made across this boundary from one.

### D3 now, and no replay code

The policy is a static type that `CvImportAnalysis` calls, and `CvImportAnalysis` is already in the replay's container. So D3's two lists do not change, D12's count does not change (the module still registers eight services), and no replay code, record member, cohort statement or stored column changes. *A forward rule for occupations* stands as the Amendment of 2026-12-15 (#2367) left it: this change is not a never-proposed filter over output ids, it narrows an input.

### The declaration rule

Written here and not in PR Y of #2365, because the first change that needs the rule writes it (senior-cto-advisor).

- A PR that on purpose changes which groups the import proposes for an unchanged CV declares an occupation boundary in that PR, by moving a pinned digest that the boundary reads.
- **The head rule:** `ruleVersion` plus a re-recorded digest (`OccupationNameHeadRuleArtefactTests.TheRule_IsTheRecordedOne`).
- **The source policy:** a re-recorded digest (`OccupationDerivationSourcesTests.ThePolicy_IsTheRecordedOne`).
- **Any other artefact that decides which groups are proposed** (for example #2213's vocabulary): it brings its own pinned digest and adds it to this list of keys in the same PR.
- **A change to how a CV is read** (the parser or the segmenter) declares nothing. The segmenter swap of #2420 is such a change.

**The earlier form is retired.** "The PR names its own merge commit as the boundary" appeared in senior-cto-advisor's routing comments on #2418 and #2365 and was never in this ADR. It cannot be written in the PR that carries the change, because a squash SHA does not exist yet, and adding it afterwards would need a docs-only PR (CLAUDE.md §1.5, ADR 0065).

### Run gates now: gate 7 and its tie

*Run gates* gains no new gate. Gate 7, as the Amendment of 2026-12-15 (#2367) wrote it, lifts when ADR 0197 carries Klas's answer to G0's occupation half, and on that answer alone it would leave the follow-up question below unguarded. It now reads:

> **No run on a release that carries `occupation-head-rule.v1.json` until ADR 0197 carries Klas's answer to G0's occupation half and, if that answer is Ja, his answer to the follow-up question as well.**

- **If the follow-up answer is Nej,** its own Nej text governs, as he gave it (quoted below): his Ja covers PR P only, this change is a later one that makes the occupation proposals stricter, and no run is made after it until he has answered a question of its own about it. That question is not written here.
- **If the answer to G0's occupation half is Nej,** the follow-up question falls away (it applies only to a Ja) and G0 stands as written.

### Klas's follow-up question to G0's occupation half: open

senior-cto-advisor wrote it on 2026-12-15 for the driving session to put to Klas in plain text, beside G0's occupation half. The question and both answers, word for word:

> **Följdfråga till G0, yrkesdelen. Den gäller bara om du svarar Ja på den första frågan.** #2417 och #2418 kommer också med avsikt att göra yrkesförslagen strängare, och fler sådana ändringar kan komma. Efter var och en händer samma sak som efter PR P: nästa omkörning visar CV som går från yrkesförslag till inga, och yrkesdelen av G0 larmar. Ska ditt Ja gälla för alla sådana ändringar, inte bara för PR P?
> - **Ja (Rek.):** En regel för alla. Varje sådan ändring anger sin brytpunkt i sin egen PR, och första körningen efter den mäter ändringen och larmar inte på yrken. Du behöver inte svara igen för #2417 och #2418.
> - **Nej:** Ditt Ja gäller bara PR P. Varje senare ändring som gör yrkesförslagen strängare kommer till dig med en egen fråga, och ingen omkörning görs efter den förrän du har svarat.

(In English: whether his Ja to G0's occupation half covers every later change that makes the occupation proposals stricter, each stating its boundary in its own PR, or PR P only.)

**Status on 2026-12-15: Klas has answered neither G0's occupation half nor this question.** senior-cto-advisor recommends "Ja", which is the "(Rek.)" above. The session gave no recommendation of its own. Under "Ja", the second key above is the brytpunkt his Ja text names.

**Where his answers go.** Not here. When he gives them, they are recorded word for word in the dated section of this ADR that records his G0 answer, in the next #2365 PR. This PR is not reopened and its merge does not wait for either answer.

### Outside this change

- security-auditor reviews this section and the runbook's gate 7 after the code: the section widens the boundary across which her approved no-figure rule applies, and it carries the declaration rule. Her review is not part of this record.
- Her standing Blocker on the replay stands unchanged, and this section allows no run: every run needs Klas's own GO, and the run gates stand, gate 7 among them in the reading above.
- G0 is not changed by this section. It stands as Klas wrote it until he answers.
- His question 3 (the religious-office groups) belongs to PR Y of #2365 and is untouched here.
- The earlier sections, the 2026-12-14 gate table and the 2026-12-06 line are not edited.

## Amendment 2026-12-23 (#2365) — a religious office is never proposed from a CV, and the occupation comparison carries two members

Additive. No earlier section is rewritten. This section applies *A forward rule for occupations* and the declaration rule of the Amendment of 2026-12-15 (#2418) to the first filter over the proposed occupation ids.

### Klas's answer

His question 3 of #2365 was whether a CV shall stop proposing religious occupations. He answered on 2026-12-23, word for word: **"Sluta föreslå dem"**. (In English: "Stop proposing them.")

### The rule

- `ProposableOccupations` says which occupations may be proposed from a CV. It never lets through the four groups of `ReligiousOccupationGroups` (ADR 0067, Amendment 2026-10-26): Präster, Pastorer m.fl., Diakoner, and Chefer och ledare inom trossamfund. These are the only religion-specific groups of the taxonomy, and holding one tells a faith (GDPR Art. 9(1)). What a CV proposes is preselected in the match setup.
- Two paths derive, and both ask it: the import chain (`CvImportAnalysis`), and the latest role of a saved CV (`DeriveOccupationCodesQueryHandler`). Three reads answer with a stored proposal, and all three ask it: `GetParsedResumeOccupationsQueryHandler`, `GetCvProposalSourceQueryHandler` and `GetParsedResumeMapper`. `OccupationProposalBoundaryTests` names all five and fails on a sixth.
- **The user's own choice is untouched.** The deriver still reads an office, so the bransch picker answers it, and the occupation search (`IOccupationSearcher`) still finds it.
- **Stored rows are not rewritten.** An earlier import's proposal stays in its column and is left out by the reads, as for skills (K3 (A)).

### The stored side, and D6

The comparison for occupations now has the shape the skills comparison got on 2026-12-14, for the same reason. The cohort statement answers one yes or no per file, whether the stored list holds a group that may be proposed, with the four ids as a bound parameter. The raw emptiness of the list is not read beside it, because the two together would say of one file that it held religious offices only. `occupationTransitions` carries `nonEmptyToEmpty` and `noParseRow` and nothing else.

The stored side filters the four groups and not the role names below. A stored list that rests only on such a name, and that gets nothing now, is counted in `nonEmptyToEmpty`. That is a change that makes the proposals stricter, which is what G0's occupation half is about.

### The occupation boundary now has three keys

- **When two lines lie across it.** When their stated commits carry different head-rule digests, different source-policy digests, or different **proposal-rule digests**.
- **The proposal-rule digest** is the one pinned in `ProposableOccupationsTests.TheRule_IsTheRecordedOne`: SHA-256 over the four group ids and the role names without a trade (`RoleNamesWithoutATrade`, ADR 0201, Amendment 2026-12-23).
- **It also declares #2502.** That PR took "Teamledare" out of the proposals and brought no key, which the declaration rule asks for. No run was made between the two changes, so one key covers both.
- **A commit with no such pin counts as a different rule.** `3dbf6cfac` and every earlier commit carry none.
- **Unchanged:** the digests are read from the repository at each line's commit and never from the box, G2 is not compared across the boundary, no figure is formed across it, and the boundary covers proposals and not years.

A change of the four groups is security-auditor's to review, as a change of the never-proposed skill concepts is.

### Outside this change

- **No run is allowed by this section.** Every run needs Klas's own GO and the run gates stand, gate 7 among them.
- G0's occupation half and its follow-up question are Klas's and still open.

## Amendment 2026-12-24 (#2365) — the occupation half of G0 is read against the previous run

Additive. No earlier section is rewritten. Where one says that G0's occupation half or its follow-up question is open, or that gate 7 stands, this section holds instead.

### Klas's answer

The two questions of 2026-12-15 were put to him as one: "Ska yrkesförslagen jämföras med förra körningen, både nu och efter varje senare avsiktlig åtstramning?" He answered on 2026-12-24, word for word: **"Ja, förra körningen"**. (In English: "Yes, the previous run.") It is Ja to G0's occupation half and Ja to the follow-up question. He was told what it costs: a real fault in the occupation proposals can be hidden in the first run after a change.

### The rule

- **Skills are unchanged.** `skillTransitions.nonEmptyToEmpty` above zero is a regression of the release under measure. The runbook calls it G0a.
- **Occupations.** `occupationTransitions.nonEmptyToEmpty` above the previous line's value plus A is a regression, between two lines on the same side of the occupation boundary. The runbook calls it G0b.
- **The first line on one side of the boundary** is the new baseline and fires nothing on occupations. The third run is such a line: the head rule (#2419), the source policy (#2421) and the proposal rule (#2502, #2509) all came after the second.
- **It covers every later change that makes the occupation proposals stricter on purpose,** as long as its PR declares the boundary by the declaration rule of the Amendment of 2026-12-15 (#2418). A narrowing that moves no digest declares nothing, and G0b reads it as a regression.

### Run gates now

Gate 7 ends with this section and is deleted from the runbook. There is no Nej to carry over, because both answers are Ja.

### Outside this change

- **No run is allowed by this section.** The answer is not a GO. Every run needs Klas's own GO, and gates 1 to 6 of the runbook stand.
- security-auditor's standing Blocker on the replay is unchanged.
- No replay code, record member or stored column changes.

## Amendment 2026-12-24 (ADR 0210) — an import can propose skills that its Skills section did not give, and the section's classes still measure the section

Additive. No earlier section is rewritten. Where one takes `readResolved` and `skillProposalsNonEmpty` for the same files, or lists the chain's ports, this section holds instead.

### What changed

ADR 0210 gives the import a reserve: when the declared Skills section gives nothing that may be proposed, proposals come from the text about the user's own work. The replay runs the import's own chain, so it runs the reserve too. In every filtered line before this change, a file had skill proposals exactly when its class was `readResolved`, so `skillProposalsEmpty` was the sum `noUsableText + notFound + degraded + readUnresolved`. After it, that is no longer so.

### The members now

- **`skillsSection` is about the declared section and nothing else.** `readResolved` is a section with entries that itself gives at least one concept that may be proposed. A file whose proposals all come from the reserve stays `notFound`, `degraded` or `readUnresolved`. These members compare with earlier filtered lines as they stand.
- **`skillProposalsNonEmpty` counts what the import proposes,** from either source. It rises across this release because of the reserve.
- **`skillTransitions.nonEmptyToEmpty` keeps its meaning and G0a its rule:** the user got proposals at import and would get none now.
- **The record gets no new member.** The files that have proposals only from the reserve are `skillProposalsNonEmpty − readResolved` within one line. It is a difference of two totals the line already prints, about no single file (D6).

### G4 now

The reserve can hide a lost reading of the declared section from `skillProposalsEmpty` and from G0a, because the file still gets proposals. G4 is therefore read on the quantity it always measured, the sum `noUsableText + notFound + degraded + readUnresolved`, against the same sum in the previous line plus A. In a filtered line from before this change that sum equals `skillProposalsEmpty`, so no baseline is lost.

`skillProposalsEmpty` above the previous value plus A is still certain to be a loss. The runbook calls it G5.

### What it cannot show

- A declared list that resolves only never-proposed concepts gets the reserve, like a list the taxonomy does not know. Both are `readUnresolved`, with or without proposals, and the line does not tell them apart.
- A later change that narrows the reserve on purpose would make G0a fire. Its own PR has to settle how that line is read.

### D2 and D3 now

The chain takes one more port, `ICvParsingLexicon`, which decides the key of a free section. The replay's container already registers it, so no registration is added. The never-proposed membership does not change, so this release is no membership boundary. The boundary against the 2026-12-06 line stands as before.

### Outside this change

No run is allowed by this section. The gates before a run and security-auditor's standing Blocker are unchanged.

## Amendment 2026-12-24 (#2365, #2213) — the occupation boundary has five keys

Additive. ADR 0180's Amendment of the same date lets the taxonomy's job titles ground a proposal. An unchanged CV can get other occupation proposals than before, so the change declares an occupation boundary by the declaration rule of the Amendment of 2026-12-15 (#2418).

- **Two new keys.** The word digest, pinned in `OccupationWordsArtefactTests.TheWords_AreTheRecordedOnes`, and the title-form digest, pinned in `OccupationTitleFormTests.TheForm_IsTheRecordedOne`. The words decide which titles are known, and the form decides how a title is read into them.
- **An older commit has neither.** It counts as different words and a different form, so every line made before this change lies across the boundary from a line made after it.
- **The first line after it is the new baseline** for occupations, by Klas's answer of 2026-12-24. The change mostly adds proposals. It also removes some: a title that is a known word no longer gets the groups its word stems reached.
- **D3 and D12.** The chain's module registers the loaded words and the loaded form as instances, ten services in all. The replay therefore reads what the import reads. No replay code, record member or stored column changes.

No run is allowed by this section.

## Amendment 2026-12-24 (#2365) — an occupation that can reveal faith, politics or union membership is never proposed from a CV

Additive. No earlier section is rewritten. Where the Amendment of 2026-12-23 speaks of the four groups, this section adds to them.

### Klas's answer

The question was: "Ska vi sluta föreslå yrken från ett CV när de kan avslöja tro, politik eller fack?", with "Kyrkvaktmästare", "Riksdagsledamot" and "Ombudsman" as examples. He answered on 2026-12-24, word for word: **"Ja, sluta föreslå dem"**. (In English: "Shall we stop proposing occupations from a CV when they can reveal faith, politics or a union?" — "Yes, stop proposing them.") The session that built it had asked him the same about "kyrka, parti eller fack" (church, party or union), with the same answer. security-auditor had raised it in her review of #2528.

### The list

`never-proposed-occupations.v30.json` holds the list, with a reason for each entry. `OccupationsThatTellAnAffiliation` reads it. All 2 323 occupation-names of the snapshot were read for it.

- **Two groups, left out whole.** Politiker, because every name in it is a political office. Chefstjänstemän i intresseorganisationer, because the stored proposal carries the group's label, and that label covers the heads of unions and parties whatever the name says. They join the four religious groups in `ProposableOccupations.NeverProposedGroups`, which the cohort statement binds, so the stored side of the replay follows without a change.
- **Sixteen names in groups that are open to others.** Nine place the holder in a congregation, or have a church or its burial ground as the workplace: Assistent i församlingsarbete, Chef inom kyrkogårdsförvaltningen, Fritidsledare i församling, Församlingspedagog, Kantor/Kyrkomusiker, Kapellvaktmästare, Kyrkogårdsarbetare, Kyrkokamrer and Kyrkvaktmästare. One is a political appointment: Kabinettsekreterare, as Statssekreterare, which is filed under Politiker. Six can tell a union or a party: Förbundsjurist, Förbundssekreterare, "Handläggare, intresseorganisation", Ombudsman, "Organisationssekreterare, intresseorganisation" and Telefonkommunikatör på intresseorganisation.
- **Three job titles filed under those names:** Medlemshandläggare, Medlemsvärvare and "Utredare, intresseorganisation". They stand here and not among the refused words of ADR 0180, because a refused word is also ranked last in the search, and the search does not change.
- **An interest organisation in itself is no reason.** JobTech files unions, parties and other associations together, so the names that say "intresseorganisation" can tell a union or a party. "BRIS-ombud", "Skolombudsman", "Studentombud" and "Doktorandombud" cannot, and are still proposed.
- **The ombudsmen of public authorities are still proposed,** though JobTech files them under Ombudsman: Justitieombudsman, Diskrimineringsombudsman, Barnombudsman, Konsumentombudsman and Näringsfrihetsombudsman. The law gives the office and the state holds it, so it tells no union and no party.
- **Read and still proposed:** crematorium and funeral staff, a civil officiant, a researcher in theology, a press secretary, a county governor, a peace observer, and handlers at an unemployment fund. None of them says which side or faith the holder has.
- **"Förhandlingschef" and "Förhandlingssekreterare" are still proposed.** Employers, municipalities and unions all have them, on both sides of the same table, so the title does not tell a union.
- **"Medlemsadministratör" and "Medlemskoordinator" are still proposed.** JobTech files them under Administratör, and gyms, sports clubs and housing associations have them. Medlemshandläggare and Medlemsvärvare are listed because JobTech files those two under an interest organisation.

### The rule

- **A listed title is taken out before it is read,** as is every name of a group that is never proposed. Dropping the match alone was not enough: the parts of the title answered in its place, so "Verksamhetschef inom trossamfund" proposed a manager in health care. Now it proposes nothing, in every form the title reader takes: with a leading word such as "Vikarierande", with something after a comma, a bracket or a dash, and without its comma.
- **Another title beside it still answers.** "Fastighetsskötare/Kyrkvaktmästare" gives Fastighetsskötare.
- **The longest known name decides.** "Organisationschef" proposes nothing, and "Organisationschef, kommun" is an ordinary name and is proposed.
- **No listed name is cited** by any pass: not by a title that only shares its stem, such as "Regional ombudsman", and not by what is left when another listed title beside it is taken out.
- **A title over 200 characters is not read at all** (ADR 0202, Amendment 2026-12-24), so no part of it can answer for a listed name. That limit replaced the one this rule first had of its own.
- **The gate does not move.** The names still count in the group-spread (ADR 0201), so no other title gets other proposals. Compared over 12 432 titles, every name and word of the taxonomy among them: 44 changed, each of them a title of this list or of a never-proposed group, or one built on such a title.
- **The user's own choice is untouched,** as for the religious offices: the occupation search, the bransch picker, saved preferences and the recent-search rule (ADR 0067) are not changed.

### What is stored

A new import stores none of them. Rows from earlier imports are not rewritten. The reads leave out a stored proposal in a never-proposed group, or one that cites a listed title, and the group goes with it even if the CV supports it in another way. The retention job deletes the rows 30 days after the CV was saved or discarded, or 90 days after an abandoned import.

### The boundary

The proposal-rule digest (`ProposableOccupationsTests.TheRule_IsTheRecordedOne`) now covers the listed titles as well as the groups, and has moved. That declares the occupation boundary, for the list and for the new way a listed title is read, which arrive in the same commit. The keys are still five. The stored side filters the groups and not the titles, as it does for the role names without a trade.

A change of the list is security-auditor's to review. No run is allowed by this section.

## Amendment 2026-12-24 (#2365) — "Brukarspecialist" is never proposed from a CV

Additive. It adds one name to the list of the Amendment above and changes no rule.

**Klas's answer.** The question was: "Ska vi sluta föreslå Brukarspecialist från ett CV?". He answered on 2026-12-24, word for word: **"Ja, sluta föreslå det"**. (In English: "Shall we stop proposing Brukarspecialist from a CV?" — "Yes, stop proposing it.")

- **Why.** The occupation is usually described as building on the holder's own experience of mental ill-health, so a preselected proposal, stored with the name it matched, can reveal health (GDPR Art. 9(1)). The description is that of the press and of job adverts; no definition from Arbetsförmedlingen was found. The list has a reason of its own for it, `health`.
- **It is one occupation, not a rule for every occupation that touches health.** Working in health care says nothing about the holder's own health. In the same exchange Klas was told that Modersmålslärare, Modersmålspedagog and Eurytmist are still proposed.
- **Its group stays open.** JobTech files it under Skötare, and "Skötare (inom psykiatrisk vård)", Skötarstuderande, Mentalskötare, Psykvårdare and Överskötare still give that group. JobTech files no job title under Brukarspecialist, so the list gets no word.
- **Measured.** Over the 12 377 distinct names and words of the taxonomy, this one changed and no other. Titles built on it change with it, such as "Brukarspecialist i psykiatrin".
- **The name of the class.** `OccupationsThatTellAnAffiliation` is now `NeverProposedOccupations`, because health is no affiliation.
- **The boundary.** The proposal-rule digest has moved, which declares the occupation boundary. The keys are still five. No run is allowed by this section.

## Amendment 2026-12-27 (#2556): the reader process segments the text

Changes D2, D5 and what the Consequences say of the per-file limit. The process that opens the file (#2538) now also segments its text and returns the sections with it, so what a text costs to segment has the same limits of time and memory as what the file costs to read. `CvImportAnalysis` takes `ICvFileReader` where D2 names `ICvTextExtractor` and `IResumeSegmenter`, and no host registers a segmenter.

- **The order.** D2 has the personnummer scan before the segmenter. The segmenter now runs first in clock time, in a process that stores, shows and logs nothing. What holds is the order ADR 0074 Invariant 1 protects: in the host, the scan comes before anything of the reading is used, shown, derived from or stored.
- **The sections are scanned too.** They reach the host as data of their own, which nothing but the reader ties to the text. When the text scan finds nothing, every string of the content and of the confidence evidence is scanned, and a hit counts as a personnummer found, never as a refusal. When the text scan finds some, its count stands.
- **An answer is whole or it is none.** A cut, oversized or malformed answer, and one with an empty part, is refused as a file whose reader stopped.
- **A text over `CvSize` is refused before anything is derived from it**, with the error `ParsedResume.Create` gives.
- **The replay (D5).** The reader's own deadline ends a file's reading and segmenting, and the per-file limit ends the reader when it fires first. Only what follows is cooperative. A file whose reader reached its deadline is `TimedOut`, and one whose reader stopped, that has too many pages (`TooManyPages`), more text than the reader takes (`TooDemanding`) or a text over `CvSize` is `FailedAnalysis`. The import stores nothing of these five, so they are not processed files.

## References

- **Local reports (gitignored):** `docs/reviews/2026-12-01-2365-l8a-design.md` (the design and, as Part 2, the screening) · `docs/reviews/2026-12-01-2365-l8a-precode-security-auditor.md` · `docs/reviews/2026-12-01-2365-l8a-precode-dotnet-architect.md` · `docs/reviews/2026-11-30-2365-senior-cto-advisor.md` (Addendum 1, Decision 7) · `docs/reviews/2026-11-30-2365-l3-l8a-security-auditor.md` (section 6 and Tillägg 1) · `docs/research/2026-07-10-dpia-659-original-cv-photos.md`.
- **Local reports of Amendment 2026-12-14 (gitignored):** `docs/reviews/2026-12-14-2365-replay-comparison-senior-cto-advisor.md` (the ruling R1 to R8 and G0 to G4, with its Addendum 1) · `docs/reviews/2026-12-14-2365-replay-comparison-precode-security-auditor.md` · `docs/reviews/2026-12-14-2365-replay-comparison-precode-dotnet-architect.md` (two sittings) · `docs/reviews/2026-12-06-2365-pr2-review-senior-cto-advisor.md` (the question Klas answered).
- **Issues and PRs:** #2365 · #2371 · #2372 · #659.
- **ADRs:** ADR 0033 · ADR 0035 · ADR 0049 · ADR 0100 · ADR 0101 · ADR 0071 · ADR 0074 · ADR 0079 · ADR 0040 · ADR 0009 · ADR 0154.
- **Runbook:** `docs/runbooks/cv-import-replay.md`.
- **Law:** GDPR Art. 4(2), 5(1)(a)(b)(e), 5(2), 6(4), 12(1), 13(1)(c), 13(3), 14(5)(b), 17, 24(1), 30, 32(1), 35; C-77/21 Digi.
- **Code:** `src/Jobbliggaren.Application/Resumes/Replay/` · `src/Jobbliggaren.Application/Resumes/Import/` · `src/Jobbliggaren.Infrastructure/Resumes/Replay/` · `src/Jobbliggaren.Infrastructure/Security/ExistingDataKeyWarmer.cs` · `src/Jobbliggaren.Migrate/CvImportReplayMode.cs` · `deploy/docker-compose.yml` (the `cv-import-replay` service) · `deploy/systemd/jobbliggaren-reconcile.sh`.
