# occupation-words

Off-build, manually run generator for `src/Jobbliggaren.Infrastructure/Taxonomy/occupation-words.v30.json`:
the job titles and alternative labels JobTech files under its occupation-names (#2365, #2213,
[ADR 0180](../../docs/decisions/) Amendment 2026-12-24). The JSON file is the source of truth in the
repository. This script is how it was made. Nothing is fetched at build time or at run time.

## Run

```bash
node tools/occupation-words/generate.mjs
```

Node 18+ and no npm dependency. It takes about two seconds and gives the same file for the same taxonomy
version and the same refusals.

## What a word may do

| | CV proposal | Occupation search |
|---|---|---|
| Reaches one group | proposed, when the whole title is the word | found, before rows that match only partly |
| Reaches several groups | never proposed | found, one row for each group |
| Refused | never proposed | found, after everything else |

The comparison ignores case, spaces and hyphens. Å, Ä and Ö are kept apart from A and O. A word that is
spelled like an occupation-name in the index is left out, because the name answers for itself.

## Refusing a word

`refused-words.v30.json` is written by hand. Each word stands under a reason, and each reason says what it
means. Refuse a word when a CV that says it would get the wrong occupation:

- `other-trade`: JobTech files it under another trade than the one it names.
- `several-trades`: people in more than one trade use it, but JobTech files it under one.
- `role-without-trade`: it says a role or a level and no trade.
- `special-category`: it places the holder in a congregation, a party, a union or an interest organisation,
  or suggests their belief or ethnic origin.
- `not-a-title`: it is a department, a function or several people.

A refused title is still read by its word stems, as it was before the words. Check what they give first:
"BI-arkitekt" would then propose building architects, which is further off, so it is not refused.

The generator stops on:

- a refused word that JobTech does not hold, that is refused twice, or that reaches several groups;
- a word that heads occupations in three or more other groups and is neither refused nor in
  `acceptedHeadWords`;
- a word that is one of the alternatives of a name in another group and is not refused.

## After a run

1. Read the diff. A new taxonomy version means that every new word with one group has to be read.
2. Record the new digest in `OccupationWordsArtefactTests`. A new digest is an occupation boundary for the CV
   replay (`docs/runbooks/cv-import-replay.md`), so say so in the pull request.
3. Run `dotnet test --project tests/Jobbliggaren.Application.UnitTests -- --filter-class "*OccupationWords*"`.
