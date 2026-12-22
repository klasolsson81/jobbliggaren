---
paths:
  - "tests/**"
  - "web/**/*.test.ts"
  - "web/**/*.test.tsx"
---

# Tests

## 5. A test must rest on a state production can reach

A hand-seeded row, a hand-built argument or a stubbed return value is fine when `src/` can
produce that state. When it cannot, the test proves nothing about production. Then do one of:

- Name the actor that produces it (a job, the clock, rows written before a migration) and,
  if it can be called, let the test go through it.
- If the actor is gone, pin in a test that today's writer does not produce that shape.
- Declare the state unreachable, and assert only that the read side degrades safely.

"There is no domain method for it" is a reason to change the test, not a note to add.
Say it for the state the assertion rests on, not for incidental details beside it.

## 7. What to write, and how to run it

- Domain rule: invariant test. Handler: happy path and validation failure. Endpoint:
  integration test. Bug fix: a test that fails without the fix.
- xUnit v3, Shouldly, NSubstitute, Testcontainers. The EF InMemory provider is allowed in
  unit tests, but nothing that depends on SQL, constraints or concurrency may rest on it.
- Domain coverage does not go down without a reason in the PR. Snapshot tests only for
  stable components.
- Docker must run for the integration suites.

```bash
dotnet test                                                    # everything
dotnet test --project tests/Jobbliggaren.Architecture.Tests    # one project
dotnet test --project tests/<Project> -- --filter-class "*Name*"
```

- The suites run on Microsoft.Testing.Platform. `--filter`, `--logger`, `--collect` and
  `--nologo` exit 5 and run nothing. A positional path exits 1 and runs nothing.
- After `--`: `--filter-class`, `--filter-method`, `--filter-trait`, with `*`. No match
  exits 8.
- A `Category` trait excludes nothing from a default run.
- **Proof that a suite ran is `total:` above zero with `failed: 0`.** After a pipe, the exit
  code belongs to the pipe.
