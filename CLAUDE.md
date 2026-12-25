# CLAUDE.md: Jobbliggaren

The core rules, loaded in every session. Area rules in `.claude/rules/` load when you
touch matching files. Keep the section numbers: code cites them, also as AGENTS.md §N.

## 1. What this is

Jobbliggaren is a Swedish job-application manager, live at `jobbliggaren.se` with
real users. It is a civic utility in tone (1177, Digg) and also clean, modern and
smooth to use, without noise. Product owner and only developer: Klas Olsson.
- Reply to Klas in Swedish, in plain words. Code, commits, docs and comments are in
  English. UI copy is Swedish and lives in `messages/sv/`.
- The repository is public. So are issues, PRs and comments.

### 1.6 Where things live

- `BUILD.md`: product and technical spec. `DESIGN.md`: design system.
- `docs/decisions/`: ADRs, for architecture decisions only.
- `docs/runbooks/`: operations. Open the one you need; do not read them all.
- GitHub Issues: the backlog. `mvp` marks what real users need now.
- Order: a private project (`scripts/board.mjs`). Klas owns it. A session moves only its own
  card, `add`s each issue it files, and may suggest an order, never re-sort.
- An issue's status is one comment in that issue, edited in place. Sensitive status goes
  in `docs/handoff/<number>.md`, which is not tracked.

## 2. Architecture

Clean Architecture, enforced by `tests/Jobbliggaren.Architecture.Tests`:
- **Domain** depends on nothing: no EF Core, no Mediator.
- **Application** depends on Domain and owns the interfaces. It may use core EF Core
  through `IAppDbContext`, never Npgsql or a relational package. A query that needs
  a provider feature goes behind a port implemented in Infrastructure.
- **Infrastructure** implements. **Api** and **Worker** only compose.
- Aggregates protect their own invariants and refer to each other by typed ID.
- Commands return `Result<T>`, queries return DTOs. There is no repository layer.

## 3. Backend, 4. Frontend, 11. Tooling

In `.claude/rules/`, with the subsection numbers kept: `backend.md`, `web.md`, `tests.md`,
`engines.md` (CV and matching) and `deploy.md` (`deploy/**`, `.github/**`).

## 5. Never

- Secrets in the repository, in an issue or in a log.
- Personal data in plaintext logs. CV text and identity numbers least of all.
- An AI or LLM call in the product. Matching and CV review are deterministic, and
  the privacy policy promises it (ADR 0071).
- A CV change the user has not approved, or a CV verdict without the cited text.
- Raw SQL built by concatenation, CORS `*`, or authorization by user name.
- `DateTime.Now` or `UtcNow` (inject `IDateTimeProvider`), `.Result`, `.Wait()`, and
  `any` in TypeScript.
- A test that proves something about production from a state production cannot reach.
- A new top-level dependency without a reason and a licence check in the PR.

## 6. Branches, PRs and release

- Every change goes through a branch and a PR, with Conventional Commits in English.
- **A merge to `main` is a release to production.** Settle anything in §12 first.
- `automerge` means "merge this when ready". `agents-done` means "the review in §9.6
  is done and nothing blocking is open". Auto-merge needs both. A push with new
  content removes `agents-done`.
- Never force-push. Never merge a fork PR: adopt it (`parallel-sessions.md` §8.2).

### 6.5 Parallel work
- Work in your own worktree from a fresh `origin/main`. Never switch branch or
  commit in the main copy.
- **One owner at a time for EF migrations.** The next starts when the last has merged.
- One session at a time runs the local stack (port 5435). Others use Testcontainers.
- Two sessions never write to the same files. Shared files (`DependencyInjection.cs`,
  `AppDbContext`, `messages/*.json`, `Directory.Packages.props`) have one owner.

## 7. Tests

New domain rule: invariant test. Handler: happy path and validation failure.
Endpoint: integration test.
```bash
dotnet test --project tests/<Project> -- --filter-class "*Name*"
cd web/jobbliggaren-web && pnpm test
```

They run on Microsoft.Testing.Platform: `--filter` and `--logger` run zero tests.
A suite has passed when its `total:` line is above zero and `failed:` is 0.

## 8. Done

**A change** is done when the acceptance criteria are met, tests are green and it has
been seen working. UI works by keyboard and screen reader. New personal data has an
answer for why, how long and who receives it.

**An issue** is completely done when it is merged, live in production, checked live,
its child sessions are archived, its worktrees are gone, it is closed, and Klas has a
short final report.

## 9. How we work

### 9.1 One main session per issue, on its own to the end

Klas starts it with `/start 123` or a prompt. It plans, delegates, checks, releases and
cleans up without asking, until the issue is **completely done** (§8). §12 lists what needs
him. Its job is the whole picture, so larger pieces go to child sessions.

- A child session pays off when the work has its own files, takes a clear brief and
  ends in something of its own. Sequential steps in the same files belong together.
- A subagent pays off for wide searching, or when a child session cannot be started.
- A small edit, a question or a handful of tool calls is cheaper to do directly.
- A brief gives the goal, reason, limits and what done looks like, not the steps.
- What you find on the same topic (the same page, feature or engine) is a new part of this
  issue, never an issue of its own. "It was there before", "it must be measured" and "it needs
  a choice" are no reasons to file: measure it, or ask Klas. The issue closes when each part is
  fixed or he has said no. File an issue only for another topic, and do not start on it.

### 9.2 Access, and what may be read

Everything a session reads is sent to Anthropic. When the task needs it:
- **Allowed:** Klas's own account live in Chrome, and Search Console and Bing by
  `seo-measurement.md`, once he has signed in himself (never for him). Test accounts.
  On the production server: counts, status, configuration without secret values, logs
  without personal data, and the release steps in `docs/runbooks/vps-deploy-stack.md`.
- **Not until the privacy policy names Anthropic as a recipient:** other users' rows
  and pages, in any database, log, backup or admin view. Print a count instead.
- **Never write down** an e-mail address, a secret or anything else about a user in
  the repository, an issue, a PR, a memory or a report. Counts are fine.
- If you read something you should not have, stop and tell Klas.

### 9.3 Model and effort

Choose per task, never by habit. Use aliases. Read the usage first: the plan varies.

| Task | Class | Effort |
|---|---|---|
| Search, listing, summarising logs | `haiku` | low |
| Rename, copy change, mechanical edit | `sonnet` | low |
| Implementation with a clear spec | `sonnet` | medium |
| Main session, ordinary multi-step work | `opus` | medium |
| Hard bug, architecture, auth, personal data, migration | `opus` | high |
| Larger than one sitting, and only if the plan includes it | `fable` | medium |

A child cannot get a higher model or effort than its parent. If the issue has work
from the `high` row, the main session starts on `high`. When the quota is low, take
fewer children and a smaller class before you skip a check.

### 9.4 Cleaning up

Done without asking: archive the child sessions, remove the worktrees and branches
they made, close the issue. Leave anything with uncommitted or unmerged work, and
worktrees that are not yours. Klas archives the main session himself.

### 9.5 Seeing it work

- **New or larger UI: Klas sees screenshots before the merge** and says yes. Desktop
  and mobile, with the empty, loading and error states the change touches. Do not set
  `automerge` before his yes. A small fix in an existing pattern does not need it.
- After the release, check it live. If that takes a signed-in page and Klas is not
  signed in, say in the final report that it was not checked.
- Look up versions, prices and external services. Do not answer from memory.

### 9.6 One final check

Review once, on the finished change, not after each step:

| Change | Final check |
|---|---|
| Docs, copy or a trivial fix | Read your own diff |
| Ordinary code | `/code-review medium` |
| Auth, personal data, secrets, external services, deleting data, silencing a vulnerability | `/code-review high` and `security-auditor` |
| New or larger UI | also `design-reviewer`, on the screenshots |

- Fix real errors in behaviour, security, data or user-facing text, and test the fix.
  Review again only if the fix is itself risky.
- Wording in comments and docs never blocks. A wrong command in a runbook does.
- `architect` is for a design question that is open before the code is written.

## 10. Swedish UI

"du", short and concrete, no exclamation marks, no emoji. Dates as `2026-04-14` or
"14 apr 2026", time as 14:32, and `1 234 kr` with a non-breaking space.

## 12. What needs Klas

Only this. Everything else is done without asking.

1. New or larger UI, before the merge (§9.5).
2. Deleting or irreversibly changing production data, a migration that does so included.
3. A cost, a new service, a key or DNS.
4. Policy or terms text.
5. A product choice the issue does not settle.
6. Starting on another issue.
7. Accepting a known security or privacy risk (ADR 0206), widening what §9.2 lets
   a session read, or loosening access or repository protection.
8. A change on the server that no runbook covers.

Ask one plain question with a recommendation and its cost, and go on with the rest
meanwhile. A broken rule in §2 or §5 is not a question: fix it. If the app blocks a
step, do not go around it. Finish the rest and say what is blocked.

## 13. Keeping this short

Under 200 lines, checked in CI. A rule earns its place by preventing an error that has
happened. No history or dates here. A monthly review removes what is not used.
