# ADR 0207 — A change runs only the checks it can affect, and main runs everything every night

**Date:** 2026-12-23
**Status:** Accepted
**Decider:** Klas Olsson, 2026-12-23 ("Ja, bygg det")
**Amends:** ADR 0044 (how the `coverage` job runs the suite) · ADR 0065 (what a green `ci` says)

## Context

Every pull request ran every check. Measured over 80 runs of `build.yml` between 2026-12-14 and 2026-12-22, 45 of
them green: 20.6 minutes in the median, with the same time for a document as for a migration. The `coverage` job
finished last in all 45. Most of it was `Api.IntegrationTests`, 15–21 minutes in one serial test collection.

A plain path filter would have been wrong. The architecture, unit and Migrate tests read files in `web/`, `deploy/`,
`docs/` and `.github/`, `Api.IntegrationTests` reads two runbooks and `BUILD.md`, and Vitest reads C# and JSON files
in `src/`.

## Decision

1. **`scope` decides, by one set of rules.** `.github/scripts/ci-scope.sh` maps each changed path to the areas it can
   affect: the integration tests, the web jobs and each image. Its header holds the rules, and nothing repeats them.
2. **Unknown means everything.** A path no rule recognises selects every area. So does a diff that cannot be read, a
   base other than `main`, and every event but a pull request.
3. **A skip is proved by the runs that do not skip.** A job that can be skipped first deletes every tracked file that
   would not have selected it. A test that starts to read such a file fails in the PR that adds the read.
4. **Some checks have no area, because they run for every change:** the architecture and unit tests, the script
   fixtures, the vulnerability audit and CodeQL.
5. **`ci` is still the only required check.** It accepts a skipped job only when `scope` succeeded and decided that
   the job's area is not affected. A job it does not know may not be skipped.
6. **The backend suite runs in parts** (`scripts/ci-tests.sh`). Each part is defined so that a new project or
   namespace lands in one of them without an edit. `coverage` joins the measurements and holds ADR 0044's floors,
   which are unchanged.
7. **`main` runs everything every night**, where it ran once a week.

## Consequences

- A mistake in the rules can reach production and is found the following night. Decision 3 is what makes that unlikely.
- An image that a PR skips is not scanned in that PR. It is still scanned before it is published and once a day.
- The image layer cache is written on `main` only. PR entries were readable by their own PR alone, and together they
  held the repository above the cache limit.
- A coverage loss is not measured for a change outside `src/` and `tests/`, which cannot cause one.

## Alternatives rejected

- **`paths:` on the workflow.** A workflow that does not start reports nothing, so a required `ci` would wait forever.
- **A third-party filter action.** It would decide which protection runs, from code outside the repository.
- **Fewer tests.** All the real backend failures in the period came from `Api.IntegrationTests`.
