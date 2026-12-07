# ADR 0197 — The CV import is replayed over every stored original by one counts-only operations command: one scope and one existing key per owner, the import's own chain, one run line, two audit rows, and a floor under every total

**Date:** 2026-12-01
**Status:** Accepted 2026-12-01 for the build, on Klas's answers K1, G1 and the terms-sentence answer (*Klas's decisions*). It is not a GO to run the replay, and nothing in it says a run is allowed: every run needs Klas's own GO (*Run gates*, none of which this PR meets). It does not close security-auditor's standing Blocker on the information to earlier uploaders, which has a section of its own and is not resolved by being recorded. The PR that carries it carries `blocked`, `agents-done` is never set on it, and Klas merges it himself.
**Deciders:** Klas Olsson (controller and product owner), by K1, K2, G1 and the terms-sentence answer, quoted word for word under *Klas's decisions* ·
`senior-cto-advisor` (Addendum 1 to the #2365 ruling, Decision 7 of 2026-11-30: L8a is built as its own PR and L8b is not, `docs/reviews/2026-11-30-2365-senior-cto-advisor.md`; local and gitignored) ·
conditions set by `security-auditor` (her pre-code sitting on L3 and L8a of 2026-11-30 with its Tillägg 1: G1, G2 and L8a-1 to L8a-15, `docs/reviews/2026-11-30-2365-l3-l8a-security-auditor.md`; her pre-code sitting on this design of 2026-12-01: M1 to M7 and m1 to m9, and her answers to five follow-up questions, `docs/reviews/2026-12-01-2365-l8a-precode-security-auditor.md`; both local and gitignored). **She has not approved this PR, and she does not sign the information leg** (*security-auditor's standing Blocker*) ·
`dotnet-architect` (pre-code sitting of 2026-12-01: V1 to V12 and N1 to N5, `docs/reviews/2026-12-01-2365-l8a-precode-dotnet-architect.md`; local and gitignored)
**Amends:** nothing in substance. Four ADRs get a dated amendment section for what this one adds to them: ADR 0033 (a mode that runs application logic and holds a key), ADR 0035 (the audit port consumed outside Hangfire, as a pair of rows, with a fail-closed start row), ADR 0049 (a second operations service that mounts the master key, and an unwrap-only path) and, as a local file, ADR 0100 (the opener's second class of caller).
**Amended:** 2026-12-06 (#2365 PR K, K3 (A)): what D2, D3 and D12 say about the chain's ports, the handler's constructor and the module's registrations, by the dated section at the end.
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

## References

- **Local reports (gitignored):** `docs/reviews/2026-12-01-2365-l8a-design.md` (the design and, as Part 2, the screening) · `docs/reviews/2026-12-01-2365-l8a-precode-security-auditor.md` · `docs/reviews/2026-12-01-2365-l8a-precode-dotnet-architect.md` · `docs/reviews/2026-11-30-2365-senior-cto-advisor.md` (Addendum 1, Decision 7) · `docs/reviews/2026-11-30-2365-l3-l8a-security-auditor.md` (section 6 and Tillägg 1) · `docs/research/2026-07-10-dpia-659-original-cv-photos.md`.
- **Issues and PRs:** #2365 · #2371 · #2372 · #659.
- **ADRs:** ADR 0033 · ADR 0035 · ADR 0049 · ADR 0100 · ADR 0101 · ADR 0071 · ADR 0074 · ADR 0079 · ADR 0040 · ADR 0009 · ADR 0154.
- **Runbook:** `docs/runbooks/cv-import-replay.md`.
- **Law:** GDPR Art. 4(2), 5(1)(a)(b)(e), 5(2), 6(4), 12(1), 13(1)(c), 13(3), 14(5)(b), 17, 24(1), 30, 32(1), 35; C-77/21 Digi.
- **Code:** `src/Jobbliggaren.Application/Resumes/Replay/` · `src/Jobbliggaren.Application/Resumes/Import/` · `src/Jobbliggaren.Infrastructure/Resumes/Replay/` · `src/Jobbliggaren.Infrastructure/Security/ExistingDataKeyWarmer.cs` · `src/Jobbliggaren.Migrate/CvImportReplayMode.cs` · `deploy/docker-compose.yml` (the `cv-import-replay` service) · `deploy/systemd/jobbliggaren-reconcile.sh`.
