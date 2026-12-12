# senior-cto-advisor — #2397 PR #2398, where the two false docblocks go

Date: 2026-12-12 · Branch: `fix/oauth-start-crawler-budget` · Head: `2eb877ee9` · Mode: report-only (no file edited; transcribed by the driving session)
Inputs: code-reviewer Major 2, dotnet-architect Nice-to-have, test-writer m6, security-auditor's note that the comment is outside her scale, and condition 9 of my ruling of 2026-12-12.

## Decision
**(a). Both deletions go in-block in #2398. Condition 9 is clarified, not relaxed.** Condition 9 freezes what the compiler and the budget read, which is also what Amendment (17) signed: the api, and `ExternalLoginPolicy`'s members, values, scope name and subject.
It never froze a sentence that this PR makes false. Read that way, my condition would be the reason a defect under AGENTS.md §5 `Comments:` ships, which inverts its purpose. The condition existed to keep the fix in the delivery adapter (Martin 2017, kap. 22). The deleted
clause is itself a delivery-adapter fact sitting in Application (dotnet-architect), so deleting it serves the same rule. (b) fails the §9.6 test because it is not a genuinely separate change-reason. The comment and
the route change for one reason: the start became a POST that checks Origin. Things that change for the same reason belong in one change (Martin 2017, kap. 13, CCP).
This PR already rewrote the TypeScript twin of the test docblock (`login-next-edge-log-verdicts.ts`). Leaving the C# twin unchanged is an incomplete edit of one knowledge piece (Hunt/Thomas 1999, DRY).
Only two things argue for (b): the wording of my own condition, and the pre-commit gate's dependence on #2400. Neither is a change-reason. The gate dependence also costs nothing, because #2398 cannot merge before #2400 anyway.
(b) would put two false statements on main, and main is the box (ADR 0154). It would also spend a whole panel on two deletions. Under (a) both condition 9 and §5 `Comments:` are met, so the conditional escalation in code-reviewer's report never fires.

## Binding conditions
1. **Exact edits: deletion only, no new claim (§9.6).**
   - `src/Jobbliggaren.Application/Auth/ExternalLogins/ExternalLoginPolicy.cs:24-25`: "A start is a GET any page can reach, and each one writes" becomes "Each start writes". This is dotnet-architect's form. Removing the clause forces the subject repair, and the repair asserts nothing new. Only lines 24-25 change.
   - `tests/Jobbliggaren.Architecture.Tests/CaddyfileTokenScrubbingPinTests.cs:149`: delete " and <c>/api/auth/oauth/{provider}/start</c>". Nothing else changes.
2. **Condition 9 is measured again.** `git diff <merge-base>...HEAD -- src/` must show exactly one file, `ExternalLoginPolicy.cs`, with every changed line inside `StartBudget`'s `<summary>`. Record the output in the PR body.
3. **One content push.** The whole fix batch, these two deletions included, is pushed once. That happens only after #2400 (or whatever repairs main's restore) is on main and #2398 has been brought up to base with `gh pr update-branch`. No part of the batch is pushed earlier,
   so each issuing agent's single re-check (§9.6) is spent against the head that merges. The pre-commit hooks run; never use `--no-verify`.
4. **code-reviewer Major 2 is closed by code-reviewer's scoped re-check**, which is owed anyway. The edit adds a `+` line, so the mechanical close does not apply. The verdict-table row reads: "M2: resolved in-block (CTO routing 2026-12-12), closed by code-reviewer re-check".
5. **security-auditor's scoped re-check names the `.cs` deletion explicitly.** The deleted clause is the stated premise of the budget she signed, and code-reviewer made its routing depend on her reading it. Ask her two things, report-only: is the remaining docblock still true and consistent with
   Amendment (17), and does condition 2 hold?
6. test-writer m6 and dotnet-architect's Nice-to-have close with the same deletions. They stay in-block, get no issue, and need no re-check of their own.
7. **PR body.** Delete "Named here for `code-reviewer`", which was never a disposal. Quote code-reviewer's conditional escalation verbatim (diffed against its report), followed by one line saying its condition did not occur under this ruling. Name this file.

## Klas
No question for Klas. The question was mine, because condition 9 is mine.

## References
- Martin, *Clean Architecture* (2017), kap. 13 (CCP), kap. 22 (dependency rule) · Hunt/Thomas, *The Pragmatic Programmer* (1999), "DRY"
- CLAUDE.md §9.6; AGENTS.md §5 `Comments:`, §12; ADR 0142 Amendment (17); ADR 0154
