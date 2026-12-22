# ADR 0205 — Claude Code works by one short rule file, area rules and one final check chosen by risk

**Date:** 2026-12-22
**Status:** Accepted
**Decider:** Klas Olsson, 2026-12-22 ("Ja genomför allt")
**Supersedes:** ADR 0135 (Codex interop; local) · ADR 0094 (worktree cleanup by hooks; local)
**Amends:** ADR 0065 (what `agents-done` means) · ADR 0154 §4 and its Amendment 2026-10-05 (what a session
may do on, and read from, the box)

## Context

The rules, the review agents and the status documents had grown until they cost more than they gave.
Measured on `ab49a68d5`:

- `CLAUDE.md` and `AGENTS.md` were 977 lines, loaded into every session. One rule required reading a file of
  1.16 MB at each start.
- Twelve review agents had written 4,092 reports in eight months, with a median of six per issue since October.
  In a small sample, most of the blocking findings from the general code reviewer were about wording. The security and
  design reviewers found clearly more real errors.
- Four of eight hooks read their input in the wrong place and did nothing, among them the one meant to stop
  destructive commands.

## Decision

1. **One rule file.** `CLAUDE.md` holds the core in under 200 lines, checked in CI. Area rules are in
   `.claude/rules/` and load with the files they concern. The section numbers stay, because code cites them.
2. **The Codex layer is removed.** `AGENTS.md` stays as a pointer to `CLAUDE.md`, so another tool still finds
   the rules.
3. **One final check per change, chosen by risk** (`CLAUDE.md` §9.6). `/code-review` replaces the general review
   agents. Three agents remain: `architect`, `security-auditor` and `design-reviewer`. Wording in comments and
   documents never blocks a merge.
4. **`agents-done` means "the review is done"**: the check in §9.6 is made on the finished change and nothing
   blocking is open. The label mechanics are unchanged.
5. **What a session may read opens in two steps** (§9.2). Now: Klas's own account live in Chrome after he has
   signed in himself, and counts, status, configuration and operational logs without personal data on the
   server. Other users' rows and pages: only when the privacy policy names Anthropic as a recipient. That
   statement has to be true when it is published, so the agreement, the row in the processing register and the
   basis for the transfer come first. Until then the ground in ADR 0154's Amendment 2026-10-05 stands.
6. **Status lives in the issue**, as one comment edited in place. Sensitive status is in an untracked local file.
7. **What needs Klas is the list in §12.** A step on the server that a runbook covers no longer needs a separate
   yes, `deploy/.env`, pins and manual compose commands included. A new key, DNS, a provider console, repository
   settings and the Redis ACL escrow still do.

## Consequences

- Rules cost far less in every session, and a review round no longer creates the text that the next one reviews.
- Some outdated comments will pass that the old panel would have caught.
- It is not known how many real errors `/code-review` misses compared with the panel. `/eval-builder` on past
  bugs can measure it.
- A user's own problem can only be investigated with counts and status until step two of point 5.
- The command guard stops mistakes. It is not a security boundary.
- If Codex comes back it starts from `AGENTS.md`. The old stubs are in the git history before this change.

## Alternatives considered

- **Shorten the old rules, keep the panel.** The volume came from the number of mandatory reviewers and from
  re-checks, so shorter texts would not have changed it.
- **Remove agent reviews entirely.** The security and design reviewers found errors nothing else catches, such as
  a personnummer that passed the masking.
- **Open reading of all users' data at once.** It would send personal data to a recipient the policy does not name.
