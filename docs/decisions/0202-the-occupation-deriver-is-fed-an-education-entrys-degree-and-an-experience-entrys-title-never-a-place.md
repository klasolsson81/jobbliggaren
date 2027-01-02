# ADR 0202 — The occupation deriver is fed an education entry's degree and an experience entry's title, never a place

**Status:** Accepted · **Date:** 2026-12-15 · **Deciders:** `senior-cto-advisor` (the variant, the form of the boundary key, the routing; `docs/reviews/2026-12-15-2418-cto.md`), `dotnet-architect` (where the policy lives, the pins; `docs/reviews/2026-12-15-2418-precode-dotnet-architect.md`). Klas Olsson: nothing was put to him for this change (senior-cto-advisor, point 3), and his two open G0 questions stay ADR 0197's.
**Amends:** nothing in substance. ADR 0079 (Fork C), ADR 0197 (the occupation boundary, G0 and *Run gates*) and ADR 0201 (*What survives this ADR*) each get a dated amendment section for what this one changes in them.
**Amended:** 2026-12-24 (#2365): a title or a degree over 200 characters is not read. 2026-12-25 (#2420): published cost (a) is closed where the vocabulary knows the employer. 2026-12-27 (#2556): published cost (b) is narrowed to a role no vocabulary knows. All three by the dated sections at the end.
**Related:** [#2418](https://github.com/klasolsson81/jobbliggaren/issues/2418) · [#2420](https://github.com/klasolsson81/jobbliggaren/issues/2420) (the segmenter swap, residual (a) below) · #2367 (ADR 0201) · #2365 · #2417 · #2213 · #1060 β-1 · #2353 D8 · ADR 0040 · ADR 0074 · ADR 0079 · ADR 0180 · ADR 0193 D5 · ADR 0197 · ADR 0201 · AGENTS.md §5 · CLAUDE.md §9.6
**Measured against:** base `d0c4e04de` (`origin/main`, the head bound of ADR 0201 is in), taxonomy version 30, a Testcontainers Postgres 18 seeded by `TaxonomySnapshotSeeder`, and the branch's working tree before its first commit, so no head commit is named. All readings are of 2026-12-15, and every CV, employer, school, role and degree in them is invented.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The variant, the form of the boundary key and the routing are senior-cto-advisor's ruling of 2026-12-15 on #2418. Where the policy lives and the pins are dotnet-architect's pre-code sitting of the same day. The `docs/reviews/` files named in this ADR are local and gitignored: they are absent from a fresh clone and from GitHub, so every rule and every operative number is restated here, and a review file is named as provenance only. The numbers are dated readings of finished events, not live numbers. The probe that produced them was a scratch probe in `tests/Jobbliggaren.QA.Corpus` that is not committed; the tests under *Pins* hold the rows that matter. Every employer, school, role and degree quoted below is invented. The occupation-name and group labels are the JobTech taxonomy's own. No box was read and no real CV. security-auditor reviews ADR 0197's amendment section and the runbook's gate 7 after the code; her verdict is not part of this record.

---

## Context

The occupation deriver (`OccupationCodeDeriver`, ADR 0141 D7) turns a free-text title into SSYK level-4 groups (yrkesgrupper). ADR 0201 bounded its stemmed pass; this ADR is about what the import hands it.

**What the import feeds the deriver at base `d0c4e04de`.** Two consumers, each with a source builder of its own:

1. **The import's union** (`CvImportAnalysis.BuildDerivationSources`, through `DeriveManyAsync`): every education entry's Degree then Institution, then every experience entry's Title then Organization, trimmed, distinct ignoring case, capped at 40.
2. **The years pass** (`OccupationExperienceDeriver.EntrySources`, ADR 0079 Fork C, `DeriveManyAsync` per entry): each experience entry's Title and Organization.

Only a comment held the two in step ("must change in lockstep"), and that comment had already drifted once (ADR 0201 corrected a wrong type name in it). The guide's `latestRole` path (`suggestOccupationsFromCvAction` → `DeriveOccupationCodesQuery`) feeds the stored latest role only and is not a consumer of either builder.

**Where the union came from** (the session log of 2026-06-21, read for this ADR). A career changer whose work history names one occupation and whose studies name the one they want got no occupation proposal. The deriver read only the first experience entry's Title, and the parser had put the employer in that slot and the role in Organization. Two things were decided that day, and they are different things:

- **Klas's directive**, "nuvarande studier = önskat yrke": the CV's occupation-bearing strings are proposed as a union, **education first**. That overrode senior-cto-advisor's no-weighting.
- **senior-cto-advisor's Variant B**, "union over all fields": every entry contributes **both** of its slots, Organization and Institution as well as Title and Degree. It was chosen because it left the segmenter alone, and it hedged against a parser that might put the role in either slot. It was a design choice of the CTO and not Klas's words.

**The defect** ([#2418](https://github.com/klasolsson81/jobbliggaren/issues/2418)). An employer's or a school's name that holds an occupation word proposes that occupation. The guide pre-adds every derived proposal as a selected chip, so a wrong proposal is a selected chip and the years pass can put years on it (ADR 0201, fact 2). ADR 0201 left the item open under *What survives this ADR* ("Employer and school names are fed as sources") and said its fix needed a measurement first: how often the parser puts the role in Organization, read on the QA corpus. That measurement is *What was measured* below.

**Three facts frame the decision** (senior-cto-advisor, 2026-12-15):

1. **Which slot holds the role is the parser's knowledge, and it has one owner.** In the model `Title` and `Degree` mean the occupation-bearing slot and `Organization` and `Institution` mean the place. Feeding a place to an occupation deriver contradicts the model's own words, and the hedge treated the model as untrustworthy instead of fixing the parse (Evans 2003).
2. **The harm is asymmetric where the deriver's output lands.** A wrong proposal is a pre-selected chip with years on it. A missing one falls back to the occupation search in the same Yrken step (ADR 0180).
3. **The measurement settles the variant.** In every arm the chosen policy has no more wrong proposals than today's, and fewer in every arm but the company-first one, where they are equal (D4). The corpus is a designed set of layouts and not a frequency sample, but because the policy is never worse on wrong proposals, the decision does not depend on how common each layout is.

## Decision

**The occupation deriver is fed an education entry's `Degree` and an experience entry's `Title`, and never an `Organization` or an `Institution`. The policy is one static Application type, `OccupationDerivationSources`, that the import's union and the years pass both call, and its output is pinned by a digest that ADR 0197 reads as a second key of the occupation boundary.**

### D1 — What is fed

`OccupationDerivationSources` (`src/Jobbliggaren.Application/Resumes/Import/`, a static class that holds no state):

- **`Of(ParsedExperience)`** is the entry's `Title`, trimmed, or nothing when it is blank.
- **`Of(ParsedEducation)`** is the entry's `Degree`, trimmed, or nothing when it is blank.
- **`Of(ParsedResumeContent)`** is every education entry's sources first, then every experience entry's, in document order; distinct ignoring case, the first spelling kept; capped at `MaxDerivationSources = 40`. The cap stays a `const`: it is a DoS bound on the in-memory taxonomy scan a long CV can fan out, not vocabulary (CTO Decision 2, as the code comment records it).
- **`Organization` and `Institution` are never fed.**

Education first is Klas's directive, and the union over **entries** stays with it: every entry still contributes, education before experience. What goes is the union over **slots**, which was the CTO's hedge. The union over entries stays; the union over slots does not.

### D2 — Where it lives

- **One type in `Jobbliggaren.Application.Resumes.Import`.** Which fields of an entry carry an occupation is one piece of knowledge (Hunt and Thomas 1999, DRY), and flattening, deduplicating and capping is a separate responsibility that sits beside it. Infrastructure may reference Application (AGENTS.md §2.1), so the years pass calls the type directly. It does not belong in Domain: `ParsedExperience` is the parser's value, and what the deriver reads is the chain's policy.
- **No DI, no port, no registration, no hotspot.** `CvImportAnalysis.BuildDerivationSources` and its comment, `OccupationExperienceDeriver.EntrySources` and the "Deliberately NOT shared" comment block are deleted. The two consumers stay in step by construction and no comment has to say so.
- **No list in C#.** The policy names record members, which is structure, and no employer-word or school-word list (AGENTS.md §5). If recognition is ever widened, it is a change to the lexicon with its own version and corpus gate.
- **The years pass reads `Of(entry)` per entry.** It does not read the union's deduplication or cap.

### D3 — The pin, and the key it gives the boundary

`OccupationDerivationSourcesTests.ThePolicy_IsTheRecordedOne` pins a SHA-256 over the output of `Of(entry)` and `Of(content)`.

- **The digest.** SHA-256, uppercase hex; the test is authoritative.
- **The fixture** has every one of the four fields populated, a blank (null), a duplicate in another case within and across the sections, a role-first entry and a company-first entry, and more sources than the cap. A change to which fields are fed, to their order, to the deduplication or to the cap therefore moves the digest.
- **There is no `PolicyVersion` constant.** It would be a second key for one fact and nothing reads it at runtime (*Alternatives considered*). The re-recorded digest is the declaration.
- **The key.** ADR 0197 reads the digest as a second key of the occupation boundary, beside the head rule's (ADR 0197, Amendment 2026-12-15 (#2418, ADR 0202)). The boundary form, the declaration rule and the tie on gate 7 are written there and nowhere else.

### D4 — What was measured

Four dated readings, all of 2026-12-15, at base `d0c4e04de`, taxonomy version 30. The method: the real `OccupationCodeDeriver` over a Testcontainers Postgres, the real extractor and segmenter through the layout chain, and the real `CvImportAnalysis` for the section-D readings.

**A. Where the parser puts each authored field.** Of the layout corpus's 43 arms, the role lands in Organization in 2:

- `docx-company-first-header`: all five experience entries swapped, the cost #1060 β-1 published on purpose.
- `pdf-zero-xgap-concat`: one fused cell holding role and employer.

That is 6 of 194 parsed experience entries. The degree lands in Institution in 1 arm (the same company-first arm), 3 of 124 parsed education entries. In the other 41 arms every Title holds the role (or is empty) and every Organization holds the employer (or is empty). The arms are a designed set of layout mechanics and not a frequency sample of real CVs.

**C. Invented names fed alone** (the same sitting). Of 40 invented employer names, 21 reach a group (for example "Exempel Frisör & Skönhet AB" reaches Frisörer, and "Kock & Co Exempel" reaches Inköps-, logistik- och transportchefer through "Chief Operations/CO, flygledning" and Kockar och kallskänkor). Of 16 invented school names, 0 reach a group. (ADR 0201 read a different set of 67 shapes; this set is 56.)

**D. One invented CV through the real `CvImportAnalysis`, in three layouts** (five roles, five employers, three degrees, three schools), before and after:

| Layout | Proposed before | Proposed after (working tree) |
|---|---|---|
| `pdf-single-column-sv` and `docx-role-first-with-blanks` (role-first) | 10: the 4 role groups (Kontorsreceptionister; Ekonomiassistenter m.fl.; Tandsköterskor; Lager- och terminalpersonal) and 6 from employer names (Frisörer; Advokater; Inköps-, logistik- och transportchefer; Kockar och kallskänkor; Målare; Tandläkare) | the 4 role groups only |
| `docx-company-first-header` | the same 10 | the 6 employer groups, now from Title, and none of the 4 roles |

No degree and no school name reached a group in any layout, before or after.

**E. Four source policies scored against truth.** Truth is the real deriver over the authored degrees and roles only. V0 is today's feed. V1 is Degree and Title only. V2 is all four slots minus any field the parser's own organisation vocabulary (`CvParsingLexiconData.IsOrganisation`, the lexicon's `organisationForms`) recognises. V3 is one slot per entry: the first, or the other when the first is an organisation and the other is not.

| Reading | Variant | Right | Wrong | Missed |
|---|---|---|---|---|
| **P1**, the layout corpus, each arm's own model (43 arms, truth 40 groups) | V0 | 37 | 0 | 3 |
| | V1 | 35 | 0 | 5 |
| | V2 | 36 | 0 | 4 |
| | V3 | 36 | 0 | 4 |
| **P2**, every arm rendered with employer names with and without a legal form (39 arms, truth 156) | V0 | 139 | 211 | 17 |
| | V1 | 135 | 6 | 21 |
| | V2 | 139 | 105 | 17 |
| | V3 | 137 | 3 | 19 |
| **P3**, every arm rendered with employer names without a legal form (39 arms, truth 117) | V0 | 106 | 173 | 11 |
| | V1 | 103 | 6 | 14 |
| | V2 | 106 | 173 | 11 |
| | V3 | 103 | 6 | 14 |

- **V1 has no more wrong proposals than V0 in any arm.** In P2 and P3, in every arm where V0 has a wrong proposal, V1 has fewer except `docx-company-first-header`, where they are equal (P2: 6 and 6; P3: 5 and 5). V1 has more misses than V0 only in the two swapped arms.
- **In `docx-company-first-header`,** right/wrong/missed in P2 is V0 4/6/0, V1 0/6/4, V2 4/3/0, V3 2/3/2; in P3 it is V0 3/5/0, V1 0/5/3, V2 3/5/0, V3 0/5/3; in P1 it is V0 1/0/0, V1 0/0/1, V2 1/0/0, V3 1/0/0.
- **In `pdf-zero-xgap-concat`,** P1 is V0 1/0/0 and V1, V2 and V3 each 0/0/1: the fused cell loses its group under every variant.

## Consequences

### Positive

- No proposal rests on a place's name that the parser has put in Organization or Institution. Summed over the arms, P2's 211 wrong proposals become 6 and P3's 173 become 6; the 6 that remain are the company-first arm's and, in P3, one more in `pdf-roleless-employer-line`.
- One type holds the policy.
- The policy has a pinned digest, so a change to it is declared by re-recording it.

### Negative

- **Company-first CVs lose the role's proposal** (*The three published costs*).
- **One more pinned digest** has to be re-recorded on every policy change. That is intended: the re-record is the declaration.
- **The policy has one premise: the parser's slots are right.** Where they are not, the effect is the cost below.

### The consumers

- **The import's union** (`CvImportAnalysis`, through `DeriveManyAsync`) proposes from degrees and titles only.
- **The years pass** (`OccupationExperienceDeriver`) derives per entry from its Title only, so an employer's name in Organization attributes no years and an entry with no Title attributes none.
- **The guide's `latestRole` path** and **the bransch picker** are not consumers of this policy and are unchanged.
- **The layout corpus's baselined rows do not move**, because the deriver is stubbed there.

### The three published costs

Each one is the declared price of trusting the parser's slots. Each falls back to the occupation search in the guide's same Yrken step (ADR 0180).

**(a) A swapped, company-first line whose employer has a legal form: the segmenter swap, filed as [#2420](https://github.com/klasolsson81/jobbliggaren/issues/2420) (a new issue, filed by this PR).**

- On `docx-company-first-header` the role's proposal is lost (right proposals on that arm, V0 to V1: P1 1 to 0, P2 4 to 0, P3 3 to 0), and the employers' groups are proposed from Title, as V0 proposed them (P2: 6 wrong in both).
- The remedy is the mirror of `EntryVocabulary.IsRoleOrgLine` in the segmenter: where the first field of an entry line names an organisation and the second does not, the first is read as Organization, and the employer stops being the title. That is a decision by the vocabulary and not a guess, so the 2026-06-23 bind (which side of a header is the role is never guessed; ADR 0193 D5, and #2353 D8 reads it as protecting only an order "that nothing in a line decides") admits it.
- It is a change to how a CV is read, with a different change-reason, so it is its own PR in the parser lane. Whether it recovers the company-first arm is not verified here and is that PR's measurement. Moving the `docx-company-first-header` baseline row is Klas's decision in that PR, on the row as measured. It declares no occupation boundary (ADR 0197, Amendment 2026-12-15 (#2418, ADR 0202)).
- The backlog stays level: #2418 closes and #2420 opens.

**(b) A swapped line whose employer has no legal form: an accepted cost, and no issue.**

- Nothing in such a line decides which side is the role, and the 2026-06-23 bind forbids guessing. The only remedy is that guess, so there is nothing for another lane to pick up, and no issue is filed.
- P3, whose employers carry no legal form, measures it: in the company-first arm V3, which keys on the form, equals V1 (0 right, 5 wrong, 3 missed). The remedy in (a) keys on the form too, so it does not reach this line either.

**(c) The fused cell of `pdf-zero-xgap-concat`: lost by every variant.**

- Its home is the extractor's negative-x-gap defect, which `LayoutCaseCatalog.cs` already records as known-remaining for that arm. It is a named skip with its reason in the tracked corpus catalog, which every parser lane reads.

### The motivating case, in general terms

The 2026-06-21 case was a career changer whose work history names one occupation and whose studies name the one they want. The parser had read the entry's slots the wrong way round, so the role sat in Organization. The proposal that served the case, and was verified live that day, came from the degree. **The degree path is unchanged, so the case is not affected.** What is lost is the role the parser put in Organization: it is no longer fed (cost (a) and (b) above).

### What this does not change

- **The user still confirms.** An SSYK proposal is propose-and-approve (ADR 0040 Beslut 4), and nothing here auto-confirms.
- **No list was added in C#.** The policy names record members and nothing else (AGENTS.md §5).
- **ADR 0201's head rule, the spread gate and D1 to D4** are not touched, and neither are ADR 0201's other survivors (the stem collision, "Teamledare", the thirteen office lexemes).
- **The port `IOccupationCodeDeriver` and the replay's container** (ADR 0197 D3) are unchanged.

### Klas

Nothing goes to him before merge. The narrowing removes the CTO's hedge and leaves his directive alone: the degree stays first, and so does the union over entries. His open follow-up question to G0's occupation half already names #2418 and its "Ja" text already says each such change states its boundary in its own PR; the second key is that boundary (ADR 0197, Amendment 2026-12-15 (#2418, ADR 0202), which also writes the one tie owed to it). His question 3, on the religious-office groups, belongs to PR Y of #2365 and is untouched here.

## Alternatives considered

Read against D4. V0 is the defect and is not an option.

### Alt A — V1: Degree and Title, the policy in one Application type (chosen)

**For:** it trusts the one owner of the slot order (SRP, Martin 2017, ch. 7). It needs no port, no data and no registration; the replay's container is unchanged. It has no more wrong proposals than V0 in any arm (D4). The remedy for what it costs sits in the parser (#2420), where the question has one owner.
**Against:** it loses the role where the parser has swapped the slots, which is *The three published costs*.

### Alt B — V0: keep today's feed, Degree and Institution, Title and Organization

**For:** it keeps the one proposal the swapped arm gives (P2: 4 right).
**Against:** it is the defect. P2: 211 wrong, P3: 173 wrong. A wrong group is a selected chip with years on it, and a missing one falls back to the occupation search.

### Alt C — V2: all four slots minus the fields with an organisation form

**For:** it recovers the company-first arm in P2 (4 right, 3 wrong, 0 missed).
**Against:** it does nothing about the defect's own class, employers without a legal form: in P3 it has 173 wrong, the same as V0. It needs the lexicon in Application, which means a new Application port (`IOrganisationForms`), and it makes `organisationForms` answer a second question, so a lexicon edit made for the segmenter would move occupation proposals. Things that change for different reasons would be bound together (CCP and CRP, Martin 2017, ch. 13).

### Alt D — V3: one slot per entry, switched by the vocabulary

**For:** in P2 it recovers part of the company-first arm (right 2, wrong 3, against V1's right 0, wrong 6).
**Against:**

- It decides the slot order a second time, in the consumer, as `IsRoleOrgLine` reversed, which breaks SRP. The stored CV would show the employer as the role while the proposals read the entry the other way round: two readings of one parse.
- It needs the port of Alt C. `ImportResumeCommandHandler` grows from 13 to 14 parameters and ADR 0197 D3's list of what the replay's container holds grows by one.
- What it gains over V1 is confined to the company-first arm. In P3 it equals V1 (103 right, 6 wrong, 14 missed).
- Once #2420 lands, the switch is dead code that has to be deleted, so V3 now and the segmenter swap later is worse than V1 now and the swap later.

### Alt E — V1′: education keeps its Institution

**For:** none measured. 0 of 16 invented school names reach a group, and in D no education field of either slot reached one.
**Against:** it would keep the hedge on one side for no measured reason, and the asymmetry between education and experience costs explainability.

### Alt F — V5: Organization only through the exact pass

**For:** an organisation that is exactly an occupation name would still propose it.
**Against:** it is outside the frame. ADR 0201 D1 leaves the port's members unchanged, and ADR 0180 D2 rejects one engine with two modes as a flag argument.

### Alt G — The boundary key is the commit that adds this ADR's file

**For:** nothing to pin in code.
**Against:**

- It ties a boundary in behaviour to the life of a document, which are two change-reasons (CCP).
- It catches nothing. A later policy change that forgets its ADR moves no key, and the next run reads it as a G0 regression.
- It holds only while the ADR file is tracked, and `.gitignore` announces that the 0200+ range needs its own pattern.
- It needs ancestry arithmetic per pair of lines, a second way of reading for one boundary.

### Alt H — A `PolicyVersion` constant beside the digest

**For:** it mirrors the head rule's `ruleVersion`.
**Against:** the digest of the policy's output is the key, and a constant would be a second key for one fact that nothing reads at runtime. There is no constant.

### Alt I — Raise the head rule's `ruleVersion` to declare this change

**For:** the boundary already reads that digest.
**Against:** the head-rule digest would move for a change outside the head rule, and the key would stop meaning what ADR 0197 says it means.

## Record corrections

senior-cto-advisor retires his own earlier form of this boundary, "the PR names its own merge commit as the boundary" (his routing comments on #2418 and #2365; it was never in an ADR). A squash SHA does not exist when the PR is written, and adding it afterwards would need a docs-only PR (CLAUDE.md §1.5, ADR 0065). The form is replaced by the digest of D3, in ADR 0197.

## The replay

How a replay line is read across this change is ADR 0197's Amendment 2026-12-15 (#2418, ADR 0202) and nowhere else. The policy is a static type that `CvImportAnalysis` calls, so the replay's container and its code are unchanged; the boundary covers proposals and not years, because the years pass is not in the replay's container.

## Pins

- **`Jobbliggaren.Application.UnitTests`, `Resumes/Import/OccupationDerivationSourcesTests`:**
  - per entry, an experience entry gives its Title and never its Organization, and an education entry gives its Degree and never its Institution;
  - the declared cost at unit level: a company-first entry feeds the employer from Title and never the role from Organization;
  - blanks are skipped; education comes first; duplicates are removed ignoring case with the first spelling kept; the cap of 40 holds;
  - `Of(content)` equals the deduplicated, capped concatenation of `Of(entry)`, education then experience;
  - `ThePolicy_IsTheRecordedOne`, the digest of D3.
- **`OccupationExperienceDeriverTests.AnEntrysOrganization_NeverReachesTheDeriver`:** an employer's name in Organization is never handed to the deriver and attributes no years. The stub's premise is the real deriver's measured answer for that invented name.
- **`ImportResumeCommandHandlerTests`:** four places rewritten where they asserted or described the old feed: education before work on an unswapped fixture, a repeated Title fed once, the cap at 40 over 45 entries, and the sources comment of the call-count test.
- **`Jobbliggaren.Api.IntegrationTests`, `OccupationDerivation/OccupationDerivationSourcesIntegrationTests`** (a real DOCX through the real extractor, segmenter and deriver over the seeded snapshot, asserted by concept id, invented fields): an employer name in Organization that alone reaches Frisörer proposes nothing, and the role's group is proposed and gets 5 years. There is no end-to-end pin of a swapped outcome: it would assert the defect #2420 removes.
- **`Jobbliggaren.Architecture.Tests`, `OccupationDerivationSourcesBoundaryTests`** (Mono.Cecil): the production callers of `IOccupationCodeDeriver.DeriveManyAsync` are exactly `CvImportAnalysis` and `OccupationExperienceDeriver` (measured against the tree before the pin was written; the deriver's own `DeriveAsync` delegates to it on itself and not through the port, so it is not a caller), and each of them reads `OccupationDerivationSources.Of`. A third consumer with sources of its own fails by name.
- **The comment at `IOccupationExperienceDeriver` and the docblock of `OccupationExperienceDeriverIntegrationTests`,** which said "Title + Organization", are corrected; a factually wrong comment is a defect (AGENTS.md §5, `Comments:`).

## Amendment 2026-12-24 (#2365) — a title over 200 characters is not read

**What changes.** `OccupationDerivationSources` gives nothing for a title or a degree that is longer than 200 characters after trimming (`MaxSourceLength`). The rule stands beside the cap of 40, in the one place that the import's union and the years pass both read, so it holds for both. A line that is left out takes no place among the 40.

**Why.** The deriver compares every word of a title with every occupation name. D1 bounds how many titles it reads, but a line of a CV has no limit of its own, so the time followed the length of the line. Now both are bounded: at most 40 titles in the union, and at most 100 entries in the years pass (`MaxEntries` in the segmenter), each of at most 200 characters.

**Why 200.** It is the longest role and the longest degree that a saved CV may have (`ResumeEntryBuildability`), and a test holds the two together. The longest occupation name or job title of the taxonomy has 70 characters, and the longest title that the layout corpus gives has 35.

**Why it is not cut.** A cut could take away the word that decides. "Fritidsledare i församling" is never proposed (ADR 0197, Amendment 2026-12-24), and what a cut leaves of such a title could be an occupation that is.

**What a user sees.** An entry whose title is that long gives no occupation proposal and no years. The entry itself is kept as before, and the user can still choose the occupation.

**What was compared.** 12 432 titles, every name and job title of the taxonomy among them: none is over the limit, and none gets another proposal. In the layout corpus (43 cases, 315 titles) none is over it. Of the 270 generated CVs, 30 have one, and they are the 30 that are built to be hostile.

**The boundary.** The fixture of D3 has a title and a degree on each side of the limit, and the source-policy digest has moved. That declares the occupation boundary (ADR 0197). ADR 0197's own bound, that a listed name is looked for in the first 200 characters of a title, is taken out of the code, because no title is longer any more. The one caller outside the policy, the derivation from the latest role of a saved CV (`DeriveOccupationCodesQuery`), takes at most 100 characters.

## Amendment 2026-12-25 (#2420) — published cost (a) is closed where the vocabulary knows the employer

The segmenter now reads "Exempel AB, Receptionist" with the role as the title (ADR 0193, Amendment 2026-12-25). The first field must be an organisation and nothing else, which is narrower than the mirror of `IsRoleOrgLine` that cost (a) described: the bare mirror also takes "Montör vid Exempel AB - Butik Syd", whose title already holds the role.

- **Measured.** A DOCX with "Exempel Frisör & Skönhet AB, Receptionist, 2019-2024" proposes the receptionist's group with five years and never the hairdresser's, and so does the same job on three lines (`OccupationDerivationSourcesIntegrationTests`). In `docx-company-first-header`, five of the eight markers now stand in their own field: three of the five employers and two of the three schools. The proposals of that arm (P1 to P3 above) were not measured again.
- **What is left of (a)** is in that amendment's list. What reads worse than before is a role glued to its employer with no separator ("Säljare Exempel AB - Butik Syd") and a role that opens with the word "AB" ("AB montör, Exempel Cars").
- **Cost (b) stands:** a line whose employer no vocabulary knows is not guessed.
- **The policy is unchanged.** It is still fed Title and Degree only, its digest has not moved, and no occupation boundary is declared (ADR 0197).

## Amendment 2026-12-27 (#2556) — published cost (b) is narrowed to a role no vocabulary knows

"Exempel Cars - Testledare" is now read with "Testledare" as the title (ADR 0193, the last amendment of 2026-12-27). Cost (b) said that nothing in such a line decides which side is the role. The name of the employer does not, but the role does: it is the name of an occupation, the first name does not read as one, and no other job in the section is written with the role first.

- **It stands** where no vocabulary knows the role either, and in the limits that amendment lists.
- **What reads worse than before** is a job with no employer written, but two titles of which only the second is known ("Ansvarig för test - Säljare"): the second is then the title, and its group is proposed. A form of employment in front ("Praktikant - Säljare") is read as before.
- **The policy is unchanged.** It is still fed Title and Degree only.

## References

- **Local reports (gitignored), provenance only:** `docs/reviews/2026-12-15-2418-cto.md` (the ruling) · `docs/reviews/2026-12-15-2418-precode-dotnet-architect.md` · `docs/reviews/2026-12-15-2418-measurement.md` (sections A, C, D and E) · `docs/reviews/2026-12-15-2367-cto-triage.md` (Klas's follow-up question to G0) · `docs/sessions/2026-06-21-cv-ux-matching-derivation.md` (where the union came from).
- **Issues:** #2418 · #2420 · #2367 · #2365 · #2417 · #2213 · #1060 β-1 · #2353 D8.
- **ADRs:** ADR 0040 Beslut 4 · ADR 0074 (F4-3, the derivation step) · ADR 0079 Fork C (amended 2026-12-15) · ADR 0141 D7 · ADR 0180 D2 · ADR 0193 D5 (the 2026-06-23 bind) · ADR 0197 D3 and Amendment 2026-12-15 (#2418, ADR 0202) · ADR 0201 D1 and *What survives this ADR* (amended 2026-12-15).
- **Process:** AGENTS.md §2.1, §5 (`Tests:`, `Comments:`, the CV engines); CLAUDE.md §1.5, §6.5, §9.2, §9.6; ADR 0065.
- **Literature (as senior-cto-advisor cites it):** Martin 2017, ch. 7 (SRP) and ch. 13 (REP, CCP, CRP) · Evans 2003 (ubiquitous language) · Hunt and Thomas 1999 (DRY) · Ford, Parsons and Kua 2017, ch. 2 (fitness functions).
- **Code:** `src/Jobbliggaren.Application/Resumes/Import/OccupationDerivationSources.cs` · `src/Jobbliggaren.Application/Resumes/Import/CvImportAnalysis.cs` · `src/Jobbliggaren.Infrastructure/Resumes/Parsing/OccupationExperienceDeriver.cs` · `tests/Jobbliggaren.QA.Corpus/Layout/LayoutCaseCatalog.cs`.
