# .claude/

Configuration for Claude Code. How we work is in [`CLAUDE.md`](../CLAUDE.md); why is in
[ADR 0205](../docs/decisions/0205-claude-code-works-by-one-short-rule-file-area-rules-and-one-final-check-chosen-by-risk.md).

| Path | What it is |
|---|---|
| `settings.json` | Shared settings: deny rules and hooks. `deny` also applies in auto mode. |
| `settings.local.json` | Personal, not tracked. Template: `settings.local.json.example`. Never put a password in a rule. |
| `rules/` | Rules per area, loaded when matching files are touched. |
| `agents/` | `architect` (an open design question), `security-auditor`, `design-reviewer`. When: CLAUDE.md §9.6. |
| `skills/start` | `/start <issue>`: the main session for an issue. Only Klas starts it. |
| `skills/ef-migration` | Creating and applying a database migration. |
| `skills/jobbpilot-design-*` | The design system: principles, tokens, components, copy, accessibility. |
| `hooks/session-start.sh` | Says where the session stands: main copy or worktree, commits behind, Docker, unbuilt merges. |
| `hooks/guard-bash.sh` | Stops destructive commands in Bash and PowerShell. Tests: `guard-bash.test.sh`, run in CI. |

Review guidance for `/code-review` is in [`REVIEW.md`](../REVIEW.md).
