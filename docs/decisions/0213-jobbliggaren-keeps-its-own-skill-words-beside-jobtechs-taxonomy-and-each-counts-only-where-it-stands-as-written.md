# ADR 0213 — Jobbliggaren keeps its own skill words beside JobTech's taxonomy, and each counts only where it stands as written

**Date:** 2026-12-25
**Status:** Accepted
**Deciders:** Klas Olsson (2026-12-24, #2368: Jobbliggaren keeps its own list, with synonyms and with concepts of its own for
.NET, Kubernetes and Truckkort, released after review) · the session on #2368 (the rest: the as-written rule, React under
JobTech's id, the admission rules, the refusals)
**Supersedes:** the note in ADR 0079's amendment of 2026-06-27 that `.NET` giving nothing is correct
**Related:** ADR 0071 (no AI in the product) · ADR 0075 (extraction of skills from ads) · ADR 0076 Decision 6 (one skill
index) · ADR 0079 (skills from a CV) · ADR 0180, Amendment 2026-12-24 (the same kind of file for occupations) · ADR 0210
(skills from the rest of a CV)

ADRs 0071, 0074, 0075 and 0079 are not in this repository.

## Context

One index, `SkillTaxonomyIndex`, reads skills from CVs and from ads. It was built from JobTech's skill taxonomy, version 30,
alone. A word that JobTech has no label or synonym for gives nothing on either side.

Eight common terms, each as the only skill in a CV, gave nothing: .NET, React, Azure, Kubernetes, Excel, Agile, Entity
Framework and Truckkort. On 2026-12-25 seven of them stood in more than 100 live ads each, Truckkort in more than 1,500, and
Entity Framework in 16. The user could not add .NET, React, Kubernetes or Truckkort by hand either.

ADR 0075 D3 put off a synonym table of our own until a measurement showed skills missed because a synonym was absent. This
is that measurement.

**A newer JobTech version does not close the gap.** Read on 2026-12-25:

| Version | AF skill concepts | What it does for the eight terms |
|---|---|---|
| 31 | 12 added | Nothing |
| 32 | 35 added, 3 removed | Adds React (`rWph_YD6_Pgj`) and renames "Windows Azure, molnplattform" to "Microsoft Azure, molnplattform" |

.NET, Kubernetes and Truckkort are no concept in either version, and neither gives Excel or Agile as a synonym.

## Decision

### 1. A file of our own, with three kinds of entry

`skill-additions.v30.json` is written by hand and embedded beside JobTech's file, which is not changed. The three lists
differ in how an entry ends:

| List | What it holds | Today | How it ends |
|---|---|---|---|
| `synonyms` | A further word for a concept JobTech has | Excel (MS Excel), Azure (Windows Azure, molnplattform), Agile and four Swedish forms (Agila arbetsmetoder) | Removed when JobTech has the word itself |
| `adopted` | A concept from a newer JobTech version, under JobTech's id and label | React, from version 32 | Removed when our snapshot reaches that version. The id is the same, so nothing stored changes |
| `own` | A concept in no published JobTech version, with an id that begins with `jbl-` | .NET, Kubernetes, Truckkort | Never. The id is permanent |

`SkillTaxonomyIndex` reads JobTech's file first and then ours, so there is still one index (ADR 0076 Decision 6).
`SkillAdditionsLoader` refuses a file that breaks the format or lacks a measurement. The index refuses to build when an
addition collides with the taxonomy.

### 2. A word of ours counts only where it stands as written

In a text, the word must stand with the same characters, letter case aside, and with no letter or digit on either side. Two
conditions can be set on a word:

- `capitalOnly`: the first letter must be a capital. Set on Excel, React and Agile, which are also ordinary English words.
- `notBefore`: the word that follows must not be one of those listed. Azure does not count before DevOps, AD or Active, and
  React not before Native. Those are other products.

`tools/skill-additions/stands-as-written.cases.json` defines the rule, and the product and the measuring tool are both
tested against it. The rule holds for ads and for the text of a CV. JobTech's own labels are read as before.

### 3. A word is measured before it is let in

The rules are in [`tools/skill-additions/README.md`](../../tools/skill-additions/README.md). In short: at least 10 live ads
hold the word, and at least 95 % of the hits read mean the concept. Measured on 2026-12-25 over all 45,837 published ads:

| Word | Ads | Hits read | Right |
|---|---|---|---|
| Truckkort | 1,546 | 40 | 40 |
| Excel | 984 | 40 | 40 |
| Azure | 505 | 40 | 39 |
| Kubernetes | 369 | 40 | 40 |
| agilt | 223 | 223 | 214 |
| .NET | 204 | 40 | 40 |
| agila arbetssätt | 187 | 40 | 40 |
| React | 161 | 40 | 40 |
| Agile | 121 | 121 | 115 |
| agila metoder | 42 | 42 | 42 |
| agila utvecklingsmetoder | 25 | 25 | 25 |

### 4. What was refused

- **Matching our words by their stem, as JobTech's are.** Counted on 2026-12-24 over 46,443 ads, with a copy of the product's
  tokenizer and stemmer:
  - .NET has the stem `net`, found in 307 ads. 206 of them hold ".NET". Most of the others hold web addresses.
  - Azure was found in 626 ads. 111 of them name only Azure DevOps.
  - Excel was found in 1,081 ads. 90 of them never write it with a capital, and in more than half of those it is the English
    verb.
- **A synonym on a concept that claims more than the word.** Entity Framework (16 ads) is refused because the only concept is
  "Entity Framework Core, ramverk", another generation of the product. Truckkort is no synonym of "Truckvana", because a
  certificate is not experience.
- **Words that add too few ads.** K8s (2 ads, 1 of them new), dotnet (2), Dot Net (0) and Truckkortet (6). "agilt arbetssätt"
  and ".NET Core" add none, because "agilt" and ".NET" already stand there.
- **"agil utveckling"**, which is a JobTech label already.

`tools/skill-additions/refused-words.v30.json` holds each refused word and its reason. A test fails if one becomes a surface.

## Consequences

**For users**

- The seven terms can be proposed from a CV, found in the skill search and matched against ads. Entity Framework still gives
  nothing as written, but the search offers Entity Framework Core.
- An ad whose employer picked React in JobTech's form carries JobTech's id. It now matches a user who has React.
- Noise remains, within the 5 % the rule allows. "Agile" and "agilt" are closest to the limit.
- Some right hits are missed. An ad that only writes "excel" gives no Excel, and "Truckkortet", "ReactJS" and ".NET8" give
  nothing. "React.js" in the running text of a CV is read as a web address and gives nothing there; as a listed skill and
  in an ad it gives React.

**What the change does to the stored terms of an ad**

Measured on 2026-12-25 with the product's extractor over all 45,837 published ads, with and without the additions:

- 3,636 ads gain at least one of the seven concepts. No other ad's terms change.
- No concept that an ad already had changes its source, its weight or the word it cites.
- An ad stores at most 64 terms. That limit keeps 32 of our hits out, in 27 ads: from 0.2 % of a word's ads (Excel, Azure,
  Agila arbetsmetoder) to 3.9 % (.NET). Skills of equal weight are kept in the order of their ids, and an id that begins
  with `jbl-` sorts late, so the own concepts lose the most.
- In 54 ads one of our concepts takes the place of a JobTech skill of the lowest weight, 65 terms in all. The limit already
  took 1,830 skill terms from 259 ads before the change.
- In 659 ads the plain keyword of the word, such as the stem of Excel, is replaced by the concept that now reads it.
- Extraction takes about 5 % longer.

**CV and ad**

- What a CV text gives, an ad with the same text gives too, with one exception. An item of the Skills section that is
  nothing but the word counts in any case, so the item "excel" gives MS Excel, while an ad that writes "excel" does not. An
  item of a skills list that is only a name is no verb. The rest of a CV is running text, and there the rule holds in full:
  "react" between two commas of a sentence gives nothing.
- A CV whose Skills section now gives one skill no longer gets proposals from the rest of its text. ADR 0210 intends that.

**What is already stored**

- No job re-extracts anything. The nightly snapshot reads every listed ad again, so listed ads get the new concepts within a
  day of the release. Archived ads keep the terms they have.
- Stored matches are not scored again, and no notification is sent for them.
- Earlier CV imports keep the proposals they got (ADR 0210). The user can add a skill through the search.
- There is no migration and no change to the API.

**An own id is permanent**

- Users store it. If the entry disappeared, a saved skill would show its bare id and match nothing. A test lists every
  released id with its label and fails if one is gone.
- A fault is therefore fixed forward, by changing the entry's surfaces. After the release, reverting the file is no way back.

**Special categories of personal data**

- No addition may be, or share a word with, a concept that is never proposed from a CV (ADR 0079, Amendment 2026-12-06). Tests
  hold that.
- `security-auditor` reads every change to the words. A digest in `SkillAdditionsArtefactTests` fails until it is moved, and it
  moves only after that reading.

**At a new taxonomy version**

A test fails until the additions have been read against the new version.

- **Synonym:** the index refuses to build if the concept is gone, has a new label or has got the word itself. At version 32,
  Azure's entry needs the new label.
- **Adopted:** the index refuses to build when the concept is in the snapshot. Remove the entry.
- **Own:** the entry stays. If JobTech has added the word, the index refuses to build until the two are made twins: the same
  word gives both ids, and `GroupConceptIds` shows them as one chip, as it does for JobTech's two C# concepts. The code for
  that, a `twinOf` field, is not built. The change that first needs it builds it. A JobTech concept for the same thing under
  another label is not caught by any test, so it has to be looked for.

## Alternatives considered

- **Move to version 32 now.** It gives React and Azure's new name, and nothing for the other terms. It also needs a new reading
  and signature of the never-proposed list.
- **Wait for JobTech.** The next version is planned for 2027-02-22, and JobTech's public draft held none of the missing terms on
  2026-12-24.
- **Read the words only in CVs.** A skill that no ad can carry never matches.
- **JobTech's synonym dictionary for ads.** It holds all eight terms, but it has no concept ids, so each term would have to be
  tied to a concept by its text.
