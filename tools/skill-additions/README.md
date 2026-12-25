# skill-additions

How a word gets into `src/Jobbliggaren.Infrastructure/Taxonomy/skill-additions.v30.json`: Jobbliggaren's own
skill words, read beside JobTech's skill taxonomy (#2368, [ADR 0213](../../docs/decisions/0213-jobbliggaren-keeps-its-own-skill-words-beside-jobtechs-taxonomy-and-each-counts-only-where-it-stands-as-written.md)). The JSON file is
written by hand. `measure.mjs` gives the numbers in it. Nothing is fetched at build time or at run time.

A word from the file counts only where it stands as written in a text. `stands-as-written.cases.json` defines
what that means, for the product (`WrittenSurface.cs`) and for `measure.mjs`.

## Three kinds of entry

| List | The concept | At a new taxonomy version |
|---|---|---|
| `synonyms` | JobTech has it, but not under this word | Compare the label. Remove a surface that JobTech now has itself |
| `adopted` | A newer JobTech version has it; id and label are JobTech's | Remove the entry when the snapshot reaches `fromVersion`. The id stays the same, so nothing stored changes |
| `own` | No published JobTech version has it; the id begins with `jbl-` | Keep the entry. If JobTech has added the concept, ADR 0213 says how the two live side by side |

**An own id is permanent.** Users store it. Never rename or remove the entry. Put a fault right by changing its
surfaces or by adding to it.

## Admission rules

1. Start from a word that resolves to nothing today and that at least 10 live ads hold as written.
2. **Synonym**: the word names the same thing as an existing JobTech concept, and the concept's label claims
   nothing the word does not. A supplier or a former product name in the label is fine. Another kind of claim is
   not: a licence is not experience, and one product generation is not the product line.
3. If several concepts fit, take the one that claims no more than the word, and the AF `skill` layer before
   ESCO. If none stands out, refuse the word.
4. **Adopted**: a newer published JobTech version has the concept. Use JobTech's id and label. This always comes
   before an own concept.
5. **Own**: no published JobTech version has it, it names one technique, product, method or certificate a person
   can have, and no existing concept passes rule 2.
6. **Measure first**: read 40 randomly chosen hits, or all of them when there are fewer. At least 95 % must mean
   the concept. When one following word causes the misses, name it in `notBefore` and measure again. When the
   word is also an ordinary word in Swedish or English, set `capitalOnly` and measure again.
7. Refuse a sector, a workplace, a hiring condition, a level or a personal trait; a word with two ordinary
   meanings; and a word that can reveal religion, union membership, politics, health, sexual orientation or
   ethnic origin.
8. A further surface on a concept in the file must also find at least 10 ads that no surface in the file finds.
9. Every admitted surface carries its reason and its measurement. Every refused word goes into
   `refused-words.v30.json` with its reason, so that it is not measured twice.

## Measuring

```bash
node tools/skill-additions/measure.mjs --self-test
node tools/skill-additions/measure.mjs
node tools/skill-additions/measure.mjs --windows 40 --try "Azure" --not-before DevOps --not-before AD
```

Node 18+ and no npm dependency. A run reads every published ad from JobTech's open data and takes some minutes.

- Without arguments it counts the ads for each surface in the file.
- `--try "<text>"` counts a candidate too. `--capital-only`, `--not-before <word>` and `--for <conceptId>` belong
  to the `--try` before them. "New ads" are the ads that no surface in the file finds. With `--for` it also
  counts the ads that no surface of that concept finds.
- `--windows <n>` also prints `n` randomly chosen hits for each surface, with four words on each side.
- `--additions <file>` reads another additions file, for trying a change before it is made.

**Ads hold the names and contact details of recruiters.** The windows are for reading in the console. Do not
save them to a file or paste them into an issue or a pull request. The tool hides addresses and words with two
digits or more, but not names. A console that an AI session reads is sent to its provider, so print windows
there only for a word that has to be judged.

Fill in `measured` for a surface: `ads` is the count, `read` is how many windows you read and `right` is how many
meant the concept. Count a hit you are unsure of as wrong. When every surface has been measured in the same
run, set `measuredAt` and `measuredAds` for the file.

## Refusing a word

| Reason | Meaning |
|---|---|
| `says-more` | The concept's label claims more than the word does |
| `other-thing` | The word names something else than the concept it was tried for |
| `other-meaning` | In ads the word mostly means something else |
| `ambiguous` | It has two ordinary meanings, or several concepts fit equally well |
| `too-rare` | Fewer than 10 ads hold it, or as a further surface it adds fewer than 10 new ads |
| `not-a-skill` | It is a sector, a workplace, a hiring condition, a level or a personal trait |
| `special-category` | It can reveal something rule 7 protects |

## After a change

1. Run the tests that read the file:

   ```bash
   dotnet test --project tests/Jobbliggaren.Application.UnitTests -- --filter-class "*Taxonomy*"
   dotnet test --project tests/Jobbliggaren.Api.IntegrationTests -- --filter-class "*JobAdKeywordExtractorIntegrationTests*"
   dotnet test --project tests/Jobbliggaren.Api.IntegrationTests -- --filter-class "*SkillResolverIntegrationTests*"
   ```

2. When an entry or a surface has changed, and not only its numbers or its reason, the digest in
   `SkillAdditionsArtefactTests` fails. `security-auditor` reads the change before the digest moves.
3. `TheJobTechLabels_ThatGainAConcept_AreTheReadOnes` lists the JobTech labels that hold one of our surfaces.
   When it fails, read each new pair before it goes into the list.
4. At a new taxonomy version, read every entry against it as the table above says, and every refused word too:
   the concept it lacked may have arrived. Then set `taxonomyVersion` in both files.
