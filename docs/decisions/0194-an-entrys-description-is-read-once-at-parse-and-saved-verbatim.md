# ADR 0194 — An entry's description is read once at parse and saved verbatim

**Date:** 2026-11-27
**Status:** Accepted 2026-11-27 (the rulings of `senior-cto-advisor` named under *Deciders*, under Klas's directive of 2026-11-26). One question is routed to `security-auditor` in the PR's review and is open (*Open*).
**Deciders:** Klas Olsson (controller and product owner), by his directive of 2026-11-26 that a defect with the same root cause or in the same area is fixed in the same PR and not filed ·
`senior-cto-advisor` (ruling D11 of 2026-11-26, `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md`; points 3 and 6 of its pre-code ruling of 2026-11-27, `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md`; report-only, local and gitignored; the rulings' numbers are their own and are not this ADR's D1–D5) ·
`dotnet-architect` (pre-code pass of 2026-11-27, point 9, `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md`; report-only, local and gitignored)
**Amends:** nothing formally. It retires the premise of the 2026-07-17 CTO bind §1, fork (a), as `AutoPromoteContentMapper`'s docblock names it (D5).
**Related:** PR #2353 · ADR 0192 (the extractor and the provenance) · ADR 0193 (the vocabularies; the header line the description starts after) · ADR 0191 (D8: a saved CV carries its parse's language, with no backfill; the same rule here) · ADR 0071 (deterministic CV engines, no AI) · ADR 0074 · ADR 0093 (§D8, the unified review view)
**Measured against:** branch `fix/cv-user-feedback` in the worktree `C:/tmp/jbl-cv-user`, head `ef2d6584f`, read on 2026-11-27. The measurement under *Evidence* is the driving session's of the same day, taken on synthetic CVs.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The code facts were read at the head named above; the probe and the two 404 readings are the driving session's and were not re-run for this ADR. The ruling files are gitignored local files, so what they decided is restated here and they are cited as local provenance. The test user's CV is never quoted.
>
> **Numbering.** 0194 was verified free on 2026-11-27 by the driving session (`origin/main`, the main copy, every worktree, open PRs). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190, 0191).

---

## Context

The review is deterministic and uses no AI (ADR 0071). A real test user's English PDF CV was imported and auto-saved, and the saved CV's review then said the tool had not read the bullets: A1, A2 and A6 were not assessed (`InsufficientData`) on every probe file. The same area and the same symptom as the import defects of ADRs 0192 and 0193, so the directive of 2026-11-26 puts it in the same PR.

1. **The saved CV carried no description.** The auto-promote mapper projected a parsed entry to a canonical one with `Description = null`. The segmenter's `RawText` for an entry is the whole block, header, period and organisation lines included, so promoting it as the description would double those lines in the render and feed them to the review as description-only prose. And the 2026-07-17 CTO bind (§1, fork (a)) held that computing the residual "would be re-parsing the engine never does". A saved CV therefore had experience entries with a role and a company and no bullets, and the canonical review had nothing to assess.
2. **The review already computed the residual, on the staging arm.** `ReviewText.DescriptionBullets` filtered an entry's block into bullets with a function of its own; the segmenter did not. Two definitions of the header line existed too: the field reader's, which knows a template can render the period cell first, and the review filter's, which took the first line as the header. For a period-first entry the real header line was therefore scored as a bullet.
3. **The premise is gone.** The segmenter reads each entry once, with its header, period and organisation lines in hand. Computing the residual there is not re-parsing; it is the parse.

## Decision

**The segmenter stores `ParsedExperience.Description`: the entry's block without its header line, its period lines and its organisation line, each remaining line trimmed and otherwise verbatim with its list marker kept, joined with a newline, and null when there is none. It lives in the encrypted JSON shadow as a trailing optional member, so an older row reads as none, with no migration and no backfill. The review and the improve transforms read the description when it is present and filter the block with the same function when it is not. The auto-promote mapper promotes the description verbatim, and none when it is longer than `Experience.DescriptionMaxLength`, so a description never moves an entry from Promoted to Blocked.**

### D1 — What is stored

- `ParsedExperience(Title, Organization, Period, RawText, Description = null)` (`Domain/Resumes/Parsing/`). `Description` is the entry's description lines joined with `'\n'`, or null.
- The lines are the entry block's trimmed, non-empty lines, from the line after the **header line** onward, minus every period line and the organisation line when it stands alone. The header line is `EntryHeader.LineIndex`: the first line, or the second when the first carries nothing but a period (#1060 β-1, a template that renders the period cell first). Nothing is rewritten, summarised or synthesised (AGENTS.md §5, the CV-engine rules): a line is the author's line.
- It is a trailing, optional member of a record that is persisted only in the encrypted JSON shadow (CV-PII). An older row deserialises with none: no migration, no backfill (the same bound as ADR 0191 D8: a backfill would rewrite saved CVs without the owner acting).

### D2 — One function, one header line

- `EntryDescription.Lines(entryText, organization)` (`Infrastructure/Resumes/Parsing/`) is the review's former staging filter, moved into Parsing. The segmenter calls it once, at parse, and stores the result.
- `EntryHeader.LineIndex` is extracted so that the field reader (`SplitTitleOrganization`) and the description read the same header line. Moving the filter fixed a leak: a period-first entry's header line was scored as a bullet.

### D3 — The review and the improve transforms read one unit

`ReviewableExperience.FromParsed(ParsedExperience)` (`Application/Resumes/Review/Abstractions/`) gives the entry's description with `TextIsDescriptionOnly: true` when the segmenter read one, and otherwise the verbatim block with `false`, which `ReviewText.DescriptionBullets` filters through `EntryDescription.Lines`. A new entry and an older one therefore give the same bullets, and the improve engine's `WeakVerbTransform` scores the same unit as A2 (#487 review side, #534 improve side). Null reads alike for "no description lines" and "an entry parsed before the segmenter read them": by design the review cannot tell them apart and does not need to.

### D4 — Auto-promote promotes it verbatim, and never over the cap

- `AutoPromoteContentMapper.ToContentDto` maps `Description` to the canonical entry's description unchanged. It never maps `RawText`.
- **The cap.** `Experience.DescriptionMaxLength` is now a constant (2,000, the client form's own limit, #855; precedent `Skill.NameMaxLength`; its own constant, not coupled to the summary's), and `ResumeEntryBuildability` reads it. Over the cap the mapper promotes **no** description, so a description never moves an entry from Promoted to Blocked. The entry is saved without it, and the original file is kept with the CV.

### D5 — This retires the premise of fork (a)

The 2026-07-17 CTO bind §1, fork (a), promoted no description because the residual would have to be computed by re-parsing. The residual is now computed once, at parse. The bind's other bounds stand: the mapper stays a pure verbatim projection with no synthesis, the buildability gate stays the one validation authority, and entries are never filtered or dropped.

## Not built

Two conditional clauses of ruling D11 were withdrawn on 2026-11-27 because their premises measured false (senior-cto-advisor, points 3 and 6):

- **A gap-fill in the approve step** ("if user-promote drops descriptions, carry them in the detail DTO and show them read-only"). It assumed an approve step the user can reach; both routes answer `notFound()` (measured by the driving session, 2026-11-27). No DTO field was added for it.
- **Stripping a doubled list marker at promotion** ("if markers come out doubled"). They do not: the composer prints a description verbatim (`CvDocumentModel.cs:118`), the generated PDF has no live viewer, and the ATS-text tab shows the glyph once. The storage contract is therefore **the author's markers are kept verbatim**, and the marker set keeps its one owner in Infrastructure (`CvLineShapes`).

## Evidence

Dated 2026-11-27, the driving session's; not re-run for this ADR.

| What | Reading |
|---|---|
| The saved CV's review on the synthetic copies of the test user's shape | A1, A2 and A6 are assessed, where they were not assessed (probe 2026-11-27) |

## Residuals

- **A description over 2,000 characters is dropped at promotion.** The entry is saved without it, so the review does not assess that entry's bullets; the text stays in the original file.
- **Null is ambiguous by design** (D3).
- **The author's markers are kept verbatim,** including a doubled one if an exporter produced it (D4's measurement saw none).

## Open

- **The personnummer guard at auto-promote** (`ResumeContentPersonnummerGuard`, in `AutoPromoteGate`) now reads description lines that no longer have the header and period lines between them. If its gap profile can bridge a line end, a Promoted-to-Blocked move becomes possible that the 2,000-character cap does not cover; it fails toward the safe direction (dotnet-architect, point 9). This is routed to `security-auditor` in the PR's review as a question. This ADR records no verdict on it.
- **GDPR.** The description is a subset of text the same encrypted JSON already holds in `RawText`, and the original file is kept with the CV; the flow adds no new category of data. `security-auditor` grades the flow. If she grades the promotion of descriptions GDPR-implicated, that is Klas's decision before `agents-done` (senior-cto-advisor 2026-11-26, escalation 3, conditional).

## Alternatives considered

### Alt A — The chosen design (D1–D5)
**For:** the residual is computed once, where the header, period and organisation lines are known; the review, the improve transforms and the promotion read one unit; an older row needs nothing; the cap is respected.
**Against:** see *Residuals*.

### Promoting `RawText` as the description
Rejected: it would double the header, period and organisation lines in the render and feed them to the review as description-only prose (D4).

### Computing the residual at promotion by re-parsing
The original fork (a). Its premise is retired (D5).

### Promoting an over-cap description whole and letting the buildability gate refuse it
Rejected: it would move an entry from Promoted to Blocked, which this change must never do (senior-cto-advisor D11).

### A gap-fill in the approve step; stripping a doubled marker
Not built (*Not built*).

### Backfilling older rows
Not done (D1; ADR 0191 D8).

## Consequences

### Positive
- A saved CV's review reads its bullets: A1, A2 and A6 assess it instead of reporting that the tool could not read it.
- The review, the improve transforms and the promotion read one unit of text, from one function and one header line.
- A period-first entry's header line is no longer scored as a bullet.
- No migration, no new endpoint, no new DTO field.

### Negative and accepted
- **Older saved CVs and over-cap descriptions stay without a description** (*Residuals*).
- **The open question above** until `security-auditor` rules.

## Implementation

Part of PR #2353. Domain: `ParsedExperience.Description`, `Experience.DescriptionMaxLength`, `ResumeEntryBuildability`. Infrastructure: `EntryDescription`, `EntryHeader`, `HeadingDrivenResumeSegmenter.ParseExperiences`, `ReviewText.DescriptionBullets`. Application: `ReviewableExperience.FromParsed`, `AutoPromoteContentMapper`. The diff is the record of the rest.

## References

- **Local reports (gitignored):** `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md` (D11, escalation 3) · `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md` (points 3, 6) · `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md` (point 9).
- **ADRs:** ADR 0071 · ADR 0074 · ADR 0093 · ADR 0191 · ADR 0192 · ADR 0193.
- **Code:** `src/Jobbliggaren.Infrastructure/Resumes/Parsing/EntryDescription.cs` · `EntryHeader.cs` · `src/Jobbliggaren.Application/Resumes/Common/AutoPromoteContentMapper.cs` · `src/Jobbliggaren.Application/Resumes/Review/Abstractions/ReviewableCv.cs` · `src/Jobbliggaren.Domain/Resumes/Parsing/ParsedExperience.cs`.

## Amendment 2026-11-29 (#2347, #2348) — the description carries the lines the typed reading attached to the entry, and a free-section entry over the Domain's caps is split and never truncated

> **Provenance.** Written by `adr-keeper` for the driving session from its brief; it adds no decision of its own. Additive: nothing above this heading is rewritten, so the sentences it qualifies (D1, D4's cap, D5's "pure verbatim projection", *Residuals* and *Open*) stay as they were written and are read together with it. It records the rulings of `senior-cto-advisor` of 2026-11-29 (`docs/reviews/2026-11-29-2347-senior-cto-advisor.md`: Q1 with its addenda M2 and C1, and Q3) and `dotnet-architect`'s pre-code pass (`docs/reviews/2026-11-29-2347-dotnet-architect-precode.md`, §3 and §6); both are local and gitignored, and their labels are their own and are not this ADR's D1–D5. Code facts were read at the head `a9c15bc85` of `fix/2347-cv-entry-boundaries` in `C:/tmp/jbl-cv-entries` on 2026-11-29, and those of this amendment's D4 at `278d866b5` on 2026-11-30. The readings marked "base" are the driving session's, at `bf6d78596` the same day, taken on synthetic CVs, and were not re-run for this amendment. Every example is synthetic.

### D1 — `Description` is the entry's lines in document order, attached lines included (#2347)

D1 stored the entry's own block without its header, period and organisation lines. The typed reading of ADR 0193's amendment (D3) now also attaches to an entry lines that stand outside its own block:

- **rule-3 lines,** the lines above the first anchor of a later blank-line run, which stand above the entry's header in the document; and
- **rule-4 prose runs,** the paragraphs after the entry that hold no entry evidence. A colon label's run (ADR 0195 D6) is one.

`ParsedExperience.Description` is now these three in document order: the rule-3 lines, then D1's own description lines, then the rule-4 runs, joined with `'\n'`. Each attached line is trimmed and verbatim, passes none of the header, period or organisation filters, and never feeds the entry's title, organisation, period or the description's header-position filter. `RawText` is likewise in document order: the rule-3 lines, the entry's own lines with its header, then the rule-4 runs. D2's one function stays one function: `EntryDescription.Text(entryText, organization, above, below)` is an overload of it, so the own-lines reading has one home. An entry with attached lines has a non-null description, so the review's fallback that reads `RawText`'s first line as the header (`ReviewableCv`) is never reached for it (derived by dotnet-architect, not measured).

**An education has no description,** so an education's attached lines are routed under the occurrence's heading, as lead is (ADR 0193's amendment, D3). Whether an education gets a description is #2358, filed under the 2026-11-29 ruling: the 2026-11-26 ruling D11 gave one only to experience, and the field would render in documents sent to employers, so it is a content-model question and Klas's. The base reading shows the gap that makes it a question: an education's own detail line with no blank line above it is in the parsed entry's `RawText` and in no saved field. After this change the same text is saved, as a routed entry, when a blank line separates it, and not saved when none does (senior-cto-advisor, derived from the code).

**A residual.** D1 joins with `'\n'`, so an author's blank line between two paragraphs is not kept in `Description`; the lines are, in order.

### D4 — A description over the cap keeps the leading lines that fit (senior-cto-advisor, addendum 6 of 2026-11-30)

D4 promoted a description over `Experience.DescriptionMaxLength` (2,000) as none, so a job's own lines left the saved CV whenever the whole was over the cap. D1's attached lines made that reachable from text that fit: measured on 2026-11-30 on a synthetic CV, a job with its own 1,454-character description and a 675-character paragraph attached below it was saved with no description. Before this change the same CV was `Blocked`, because the paragraph was a company-less entry of its own.

For every description over the cap, the job's own lines included, the mapper now keeps the longest leading run of whole lines whose joined text, the string the Domain measures, fits the cap. It stops at the first line that does not fit and never skips one to fit a later one, which would remove text from the middle. A first line over the cap alone still gives none. A description therefore still never moves an entry from Promoted to `Blocked`, and in the measured case the job keeps its 1,454 characters (`AutoPromoteContentMapperTests`, `TypedSectionRunsTests`; the shortened output is pinned to pass the aggregate's validation).

**The lines past the cap are not saved; routing them word for word is #2357's.** It needs a carrier for the occurrence's heading and a router ahead of the mapper, which is β-4's bound design. When β-4 lands it also closes D4's older loss for a job's own over-cap text.

No layout-corpus row moves and the review's findings corpus is unchanged (measured at `278d866b5`, 2026-11-30). Klas approved the rule on 2026-11-30, as an eighth behaviour of the #2347 PR's corpus escalation: "Ja, godkänn (Rek.)".

### D5 — "Pure verbatim projection" is no longer one to one for a free-section entry

D5 kept the mapper a pure verbatim projection with no synthesis, and entries never filtered or dropped. What changes is that an over-cap free-section entry becomes consecutive entries, so the number of entries changes and the text does not.

### D6 (new) — The mapper's fourth projection policy: a free-section entry over the Domain's caps is split, never truncated (#2348)

**Cause.** `Resume.ValidateContent` caps a section entry at 2,000 characters across its lines and a title at 200. Any free-section entry over either cap held back the whole CV at the automatic save. #2344 and #2347 route verbatim text into free sections, so more text can reach those caps. Base readings, 2026-11-29: a 2,383-character lead was `Blocked` on `Resume.SectionEntryTooLong`, and a free-section title of 250 characters was `Blocked` on `Resume.SectionEntryTitleTooLong`.

**The constants and the measure are the Domain's.** `SectionEntry.TitleMaxLength` (200) and `SectionEntry.LinesMaxLength` (2,000) are public Domain constants, beside `Experience.DescriptionMaxLength`. The measure is `SectionEntry.LineLength` (a line's length, and nothing for a null line) and `SectionEntry.LinesLength` (the lines' lengths summed, with no line break counted). `Resume.ValidateContent` reads them, and its error messages keep their literal numbers. The mapper reads the Domain's measure and does not re-type it. The segmenter reads neither, so the parsed artifact stays independent of the aggregate's invariants (the 2026-08-02 β-3 bind).

**The policy.** It is the fourth bound policy of the mapper, bound in #1060's R2 (senior-cto-advisor, 2026-07-25) and placed in the mapper by senior-cto-advisor on 2026-11-29:

1. A title over its cap becomes the entry's first line, and the entry then has no title.
2. Lines whose total exceeds the cap are split greedily at line boundaries into consecutive entries, each within the cap, the first keeping the title; the order is unchanged.
3. A single line over the cap stays whole, and the Domain refuses it. That is the bound residual.

Nothing is truncated, split inside a line, merged or dropped. The split terminates (β-1 §4.3, senior-cto-advisor 2026-08-01). It rests on the aggregate setting no cap on how many entries a section holds, which a Domain test pins (`UpdateMasterContent_WithFiveHundredSectionEntries_ReturnsSuccess`). The mapper's tests use literal numbers, so a change to a cap turns them red together with the Domain's own. The re-partitioned output is pinned to pass the aggregate's validation, and a single line over the cap is pinned to be refused by it (`AutoPromoteContentMapperTests`). The zod schema stays the client's own mirror (R2).

As the commit's message (`6aa156074`) states it: the 2,383-character lead and a 250-character free-section title now promote, and no layout-corpus row moves.

**Rejected** (senior-cto-advisor, Q3): one line per lead entry, which fixes the lead and leaves the class; leaving an over-cap lead uncut, which puts the Domain's cap into the segmenter; and splitting at sentences, which cuts the author's line.

### Open — the question to `security-auditor` widens

*Open* routes to `security-auditor` the personnummer guard's reading of description lines that no longer have the header and period lines between them. The attached lines now stand next to the description lines in the same string (dotnet-architect, §6), so the question covers them too. This amendment records no verdict on it.

## Amendment 2026-12-01 (#2357) — the lines past the cap are kept; see ADR 0196

> **Provenance.** Written by `adr-keeper` for the driving session from its brief; it adds no decision of its own. Additive: nothing above this heading is rewritten, so the sentence it closes stays as written and is read together with it. It records what [ADR 0196](./0196-the-automatic-save-keeps-an-entry-it-cannot-build-word-for-word-under-the-users-own-heading.md) decided and built. The readings are the driving session's, in the commit messages that ADR cites, and were not re-run for this amendment. Every example is synthetic.

**The residual of the 2026-11-29 amendment's D4 is closed.** That D4 ends "The lines past the cap are not saved; routing them word for word is #2357's", and adds that β-4 closes D4's older loss for a job's own over-cap text. ADR 0196 D6 closes both, on Klas's answer of 2026-12-01, "Ja, i samma PR (Rek.)":

- `AutoPromoteContentMapper.CutDescription` is the one cut. The mapper keeps its `Kept` half exactly as D4 bound it: the longest leading run of whole lines within `Experience.DescriptionMaxLength`.
- Of the lines past the cut, the leading run that each fit a free-section entry (`SectionEntry.LineFits`) is moved by `AutoPromoteEntryRouter`, word for word, as one title-less entry into the job's own section at its place, under the heading the carrier brings (`ParsedExperience.SectionHeading` and `RoutedEntriesBefore`, ADR 0196 D2).
- The router never rewrites `Description`, so D4's guarantee that a description never moves an entry from Promoted to Blocked does not depend on it. A job that moves whole carries its description in its `RawText` and is never moved a second time.

**Two residuals remain, each a consequence of the rule and pinned** (ADR 0196 D6; `AutoPromoteDescriptionRemainderTests`):

1. A first description line over both caps is saved nowhere.
2. A line after the first one too long to move is not saved.

## Amendment 2026-12-25 (#2358) — an education has a description of its own

> Additive: nothing above this heading is rewritten. It closes the question the 2026-11-29 amendment's D1 left open ("Whether an education gets a description is #2358"). Klas decided it on 2026-12-25: an education gets a description of its own, as a job has. Every example is invented.

**Cause.** An education's own detail line ("Examensarbete om testautomation.") was in the parsed entry's `RawText` and in no saved field, so the automatic save dropped it. Set apart by a blank line, the same text was saved as a loose entry under the user's heading.

### D1 — The field

`ParsedEducation.Description` and `Education.Description` are trailing optional members of the encrypted JSON: an older row reads as none, with no migration and no backfill. The cap is `Education.DescriptionMaxLength` (2,000, its own constant), and the lines past it are moved as a job's are (ADR 0196 D6). The personnummer guard reads the field from the same commit, because the same text was scanned as a free section before.

It is saved and shown (the ATS text, the document model). **No review criterion and no skill or occupation proposal reads it.**

### D2 — What describes an education

The entry's own lines, read by `EntryDescription`, and the prose runs below it (rule 4). `EducationRuns` decides where the education ends:

- **A line that itself reads as an education ends it.** Such a line carries a date at its end, or two fields whose second starts with a capital. That line and what follows it are kept word for word, in place, under the user's own heading. "Gymnasieexamen, Exempelgymnasiet" never describes a Kandidatexamen.
- Two lines under a header are the entry's own although they read so: the degree under a school line (#2420), and a school line ("Exempeluniversitetet, Göteborg") under a header that names no school.
- In an entry with no date, only a list item can end it: nothing shows where its header stops.
- A line in a label's scope ("Kurser:") is a detail whatever it holds.
- **A run of list items only, set apart by a blank line, stays under the user's heading** ("• Truckkort A och B"). Nothing in it says that it belongs to the education above.

### D3 — A line above an education is not its description

This differs from a job (rule 3). In

`Civilingenjör / Exempeluniversitetet / 2012 – 2017`, blank line, `Examensarbete om testautomation. / Gymnasieexamen / Exempelgymnasiet / 2009 – 2012`

the sentence can belong to either education, and nothing in the text says which. It stays under the user's heading: a loose line is untidy, a description under the wrong degree is false.

The same example was read with the sentence as the degree and "Gymnasieexamen" as the school, because a header over two lines was read only from a run's first line. Under an education heading, sentences a run opens with are now set aside when a readable header stands directly below them. A job's run is read as before.

### D4 — A bulleted list of dated educations is split

`EntryBoundaries.Split` takes no list item as a header, because under a job an item is a detail. Under an education heading, two or more items with the same mark, each a complete header that ends in its own date range, are one education each, when the section is one run: no blank line anywhere in it. The list is not split when anything but a plain sentence stands above the first item: "Civilingenjör, Exempeluniversitetet" above "• Utbytesår, Exempelhögskolan Syd, 2014 – 2015" keeps the degree. More degrees are therefore read from such a CV, and the occupation proposals read degrees (ADR 0202).

### Known limits

- "Examensarbete hos Exempel AB" and "Examensarbete inom maskininlärning" above a year of its own read as educations, so they are kept under the heading and not in the description.
- **A bulleted list in a section that has a blank line in it is not split.** The first item is read as the education, and the later items are kept word for word under the heading. Rule 5 (#2249 D1(b)) stands: a run the author delimited is not cut.
- A list whose items carry a single year is not split: the first is read, the rest are kept under the heading.
- **A single line over 2,000 characters is not saved, and neither is what follows it in the same description.** This is a job's rule (ADR 0196 D6), and for an education it is new: a paragraph that long, set apart by a blank line, held the CV back before (`Resume.SectionEntryTooLong`), and a shorter paragraph after it was saved under the heading. The original file is kept with the CV.
- **The same long line among text kept under the heading holds the CV back** (`Resume.SectionEntryTooLong`). Before, that text was dropped and the CV was saved without it. The two places differ on purpose: under a job or an education the line is dropped silently (ADR 0196 D6), under the user's heading the CV is held back.
- **A list item that wraps, where the page gives no evidence that the line goes on** (#2349), is read as two lines. Its first half then becomes the description of the education above it, and its second half stays under the heading. **This is the one shape where text can stand under the wrong degree, which D3 exists to prevent.** Accepted, because the reading before was worse: of three educations in such a file `main` saved one and lost the other two, and now two are saved and the text of the third is kept. Pinned by `EducationDetailWrapCorpusTests.WrappedListItemWithoutEvidence_PutsItsFirstHalfUnderTheEducationAbove`.
- In text with no blank line, a section under a heading the lexicon does not know, directly after the last education, becomes part of that education's description, as it does for a job. It was in no saved field before.

### Evidence

Layout corpus, on `main` at `dd6145c6c` and with this change: the 44 existing rows are identical. Two rows are added. On `pdf-education-details` both detail lines were in no saved field and are now in their own education's description. On `pdf-education-bulleted-list` one of three educations was saved and now all three are.

### The question to `security-auditor`

*Open* and the 2026-11-29 amendment ask whether the personnummer guard can bridge a line end now that the header and period lines no longer stand between description lines. `security-auditor` ruled on 2026-12-25: it cannot. The guard's gap profile allows spaces and tabs only, no line break in any form was bridged when tried, and none of 30,000 generated CVs gave the guard a hit that the raw text did not have. The mechanism is the same for a job's description, so the question is closed for both.

**Rejected:** attaching the lines above as a job does (D3); a run of list items as the description (D2); a second reflection test for the guard, because the existing one covers the new field.

## Amendment 2026-12-27 (#2465) — a period that is a list item is the education's period

> Additive: it changes D2 and D4 of the 2026-12-25 amendment in the two places named here. Every example is invented.

**Cause.** In `Civilekonom, Exempelskolan` / `• 2012 - 2015` the period was kept under the user's heading and the education was saved without it. So was every education after the first in a list where each stands over its period.

**D2.** A list item directly under an undated line with a degree and its school, or under a degree over `Exempeluniversitetet, Göteborg`, which holds a whole range and nothing else, is that education's period. It is not repeated in the description. What stands below it in the same run is kept under the heading, word for word: the next item can be the next education. Under a degree or a school alone, or a school and its town (`Exempeluniversitetet, Göteborg`), the period can be another entry's, and is kept as before. So it is under a degree over a school of one field (`Kandidatexamen` / `Exempeluniversitetet`). A single year, a period with words after it ("2012 - 2015 (distans)") and a school year ("2012/13 - 2014/15") are kept as before: what else the line holds would be in no field.

On one line, "a degree and its school" is two fields, the second with a capital letter. Refused are:

- a first field that a vocabulary knows as a school or an organisation, and a second that is a known town;
- a second that a vocabulary knows as an organisation and not as a school (`LIA, Exempel AB`);
- a second that lists things, unless a vocabulary knows it as a school (`Högskolan för scen och musik`): with "och", "samt", "and", "&" or a slash (`Kurser i Excel, Word och PowerPoint`, `Word/PowerPoint`), or with a comma before another capital letter (`Kurser i Excel, Word, PowerPoint`), unless what follows the comma is a known town.

**D4.** An item over its period, on the next line with or without a mark, counts as a dated item, so `• Civilekonom, Exempelskolan` / `• 2012 - 2015` / `• Gymnasieexamen, Provgymnasiet` / `• 2009 - 2012` is two educations. The item is asked as the line in D2 is. An item with a year or a period anywhere in it ("(2015)", "HT12 - VT15", "15-18") does not count, and neither does such a header in D2: one of the two dates would be in no field, or the period is the next education's. As before, a list is read only in a section that is one run: no blank line anywhere in it, below the list either.

**The periods may stand above.** `Provgymnasiet, Kista` / `• 2012 - 2015` / `• Naturvetenskap` / `• 2009 - 2012` / `• Samhällskunskap` is a school over programmes with their periods above them, and has the lines of a list with the periods below whose last education has none. So D2 and D4 take no period from the line below when two lines of the run hold a year, or an undated item of two fields stands below the one that does. The exception is a run whose last line is a period alone or a degree and a school with their own period: there the periods stand below. Any other such run reads as before. Nor does D2 take a period where a run further down in the section, after a blank line, opens with a line that holds a year and is no degree with its school.

**What this leaves as it was.** An education over its period keeps its period under the heading, as before, when:

- a second line of the run holds a year and the run ends in something else: a detail (`• Betyg i alla ämnen`), also when the year is a detail's own (`• Utbytesår 2013 - 2014` / `• Uppsats om handel`), or an education without a period (`• Civilekonom, Exempelskolan` / `• 2012 - 2015` / `• Gymnasieexamen, Provgymnasiet` / `• 2009 - 2012` / `• Grundskola, Provskolan`; `Civilekonom, Exempelskolan` / `• 2012 - 2015` / `• Gymnasieexamen` / `• 2009 - 2012` / `• Grundskola`);
- its school is known only as a company (`Civilekonom, Exempel Utbildning AB`);
- no vocabulary knows its school, and the name holds "och", "and" or a slash (`Exempelskolan för handel och ekonomi`), or a town no vocabulary knows follows it (`Civilekonom, Exempelskolan, Exempelby`).

**Known limits.** Each has a test row in `EducationRunsTests`. The form does not tell these from a degree and its school. Two names with a capital letter are all that `Civilekonom, Exempelskolan` shows, and no vocabulary knows a school by the ending "-skolan". The first two are accepted on one ground: main already reads the same item so when its period stands on the same line (`• LIA, Exempelkliniken 2021 - 2022`). In both, the item and its period were kept under the heading before, and it can happen in a list that was read right.

- **A post or a placement** at a name no vocabulary knows, over its period: `• Ordförande, Studentkåren` and `• LIA, Exempelkliniken`. Now an education is saved with the post as its degree, the other name as its school, and the period. The same holds for a stay in a town no vocabulary knows (`• Utbytesår, Exempelby`).
- **Two subjects** over their period: `• Kurser i Excel, Word`. Now an education "Kurser i Excel" is saved at the school "Word", with the period.
- **One period under the header, over an item of one field.** `Provgymnasiet, Kista` / `• 2012 - 2015` / `• Naturvetenskap` gives the school the period, and so does `Civilekonom, Exempelskolan` over the same lines. The period can be the item's. Before, it was kept under the heading. The lines are those of an education with its period and a detail, which this amendment is for.

**Evidence.** `EducationDetailWrapCorpusTests.PeriodBelowItsListedEducation_IsThatEducations` reads it from a rendered PDF with "•", "-" and no mark on the period. The layout corpus is unchanged. The layouts below have the mark in the text and are invented, every one weighted equally, so these are not shares of real CVs. Schools and towns are both known and unknown to the vocabularies. Main and this change read each of them, field by field, and `WordListMeasurementTests.Segment_EducationsOverTheirPeriods_ReadAsCounted` holds the counts for this change. "Right" and "wrong" count degrees, schools and periods.

| What | Layouts | Better than main | Worse than main |
|---|---|---|---|
| One education over its period as an item, alone or over details | 432 | 224. Right 856 to 1 080 | 0 |
| A list where each education stands over its period, with and without details, the last with or without a period | 1 536 | 210. Right 3 840 to 4 540 | 0 |
| Educations with their period on their own line, and among them one over its period | 336 | 96. Right 1 648 to 2 036, wrong 44 to 22 | 0 |
| The same, and among them a placement, a course or a stay that the form refuses | 264 | 0, all read as on main | 0 |
| The same, and among them one of the first two limits | 96 | 16, where main read nothing but that item | 32 with an education that is not in the CV. Main has one in another 32 already |
| Periods above their educations, the first without one | 616 | 0 | 28 with a wrong period, all of them the third limit |
| The same drawn at random, with many forms of a period, details that hold two names or a year, and schools with and without a town, without blank lines and with one above most of the periods (program not in the repository) | 40 000 | 0 | 1 774, all with one period and the third limit. With two or three periods 0 are read otherwise |

No right field is lost in any of them, no word is in no field, and no CV is held back that main saves.
