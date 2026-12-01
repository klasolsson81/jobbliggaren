# ADR 0195 — A section heading is read by the entries below it: an inline Experience or Education heading needs two, a colon label inside a job stays in the job, and one linear reading serves the segmenter and the order analyzer

**Date:** 2026-11-29
**Status:** Accepted 2026-11-29 (the rulings of `senior-cto-advisor` named under *Deciders*, under Klas's directive of 2026-11-26).
**Deciders:** Klas Olsson (controller and product owner), by his directive of 2026-11-26: "fel i samma område eller med samma rotorsak fixas i samma PR; ett nytt issue filas bara för ett annat område som kräver Klas beslut, och det namnges i PR-texten; stäng fler issues än du filar." ·
`senior-cto-advisor` (the ruling's Q4 and its addenda 2, 3 and 4 of 2026-11-29: C2, C4, R1, R4, C-1, C-2, and its ruling that heading detection gets an ADR of its own, and, of 2026-11-30, its "Routing, round 1" and its two addenda to it (Decisions 1, 2, 4, 5 and 6, and form (A)), `docs/reviews/2026-11-29-2347-senior-cto-advisor.md`; report-only, local and gitignored; the rulings' labels are their own and are not this ADR's D1–D7) ·
`dotnet-architect` (pre-code pass of 2026-11-29, §2 and its points C-1 and C-2, `docs/reviews/2026-11-29-2347-dotnet-architect-precode.md`; report-only, local and gitignored)
**Amends:** nothing formally. It narrows the 2026-07-01 section-boundary gate for two cases (D2, D3), and gives that gate its first tracked home (D1).
**Related:** [#2345](https://github.com/klasolsson81/jobbliggaren/issues/2345) (an inline heading in PDF text) · [#2347](https://github.com/klasolsson81/jobbliggaren/issues/2347) (the PR it rides in) · #421 (the inline form) · #815 (the inline form is typed-only) · #2249 (entry boundaries) · ADR 0071 (deterministic CV engines, no AI) · ADR 0108 (the order analyzer's consumers) · ADR 0109 (§3: dropping is the bug) · ADR 0193 (the anchor reading this ADR counts) · ADR 0194 (the description the label's lines join)
**Measured against:** branch `fix/2347-cv-entry-boundaries` in the worktree `C:/tmp/jbl-cv-entries`, head `a9c15bc85`, read on 2026-11-29. The "before" readings under *Evidence* are the driving session's at the branch base `bf6d78596` (`origin/main`) of the same day. The round-1 changes were read at `80a9732b7` on 2026-11-30.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. Klas's directive is quoted as the brief gives it. The code facts were read at the head named above. The readings, the differential test and the doubling measurement are the driving session's and were not re-run for this ADR. The ruling files and the readings file are gitignored local files, so what they decided is restated here and they are cited as local provenance. Every example is synthetic: invented people, employers and roles.
>
> **Numbering.** 0195 was verified free on 2026-11-29 by the driving session (`origin/main`, open PRs, every worktree). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190–0194).

---

## Context

The review is deterministic and uses no AI (ADR 0071). Two defects in how the import decides where a section starts share a root: the gate that decides it reads a line's position and never what stands below it.

1. **The gate, and where it lived.** The segmenter reads a heading in two forms. A whole-line heading ("Kompetenser", "Kompetenser:") is a heading wherever it stands. For the typed kinds only, an inline form carries its first content line after a colon ("Kompetenser: C#, PostgreSQL", #421); #815 restricted it to typed headings, because the free vocabulary is open and label-shaped and "Kurs: Databaser 7,5 hp" inside an education must not end Utbildning. The inline form registers only on the document's first line or after a blank line (senior-cto-advisor, 2026-07-01), so a prose line that opens with a heading word ("Erfarenhet: över 10 år inom IT.") stays in the section it sits in. That gate was recorded in no tracked document. It lived in a gitignored bind and in code comments, and one comment generalised it to a universal that PDF text disproves: that every entry in Erfarenhet and Utbildning is separated by a blank line.
2. **#2345: an inline heading in PDF text.** PDF text carries no blank line, so "Erfarenhet: Testledare — Kund Ett AB 2020 – 2023" on a line below a line of text could never pass the gate. The heading was not read, and the section went with it. Measured at the base on 2026-11-29: a PDF-shaped CV with an inline Erfarenhet and an inline Utbildning, two jobs and a degree below them and no blank line, parsed to no experience and no education, and the lines were carried in the profile text. An older English layout that opens its experience with "Experience: See the attached portfolio for references." above three dated entries parsed to no experience either.
3. **A label inside a job.** A whole-line heading written with a colon registers wherever it stands, and a free heading is a heading all the same (#815). A label such as "Uppdrag:" inside a job therefore started a section of its own and took the jobs below it. Measured at the base on 2026-11-29: the job above the label was the only experience, and a free section "Uppdrag" held the label's bullets as one entry and the next job's header and period as another.
4. **A second consumer.** `CvHeadingDetector` answers "which lines are headings" for the segmenter and for `SectionOrderAnalyzer`, which reads the order of a saved CV's linear text for review criterion B1 and for `SectionReorderTransform` (ADR 0108). ADR 0193 never had that consumer. A change to what a heading is therefore reaches the review as well as the parse, and a recognition rule that two callers answer differently is the defect the detector was extracted to remove (8b.4b).
5. **Why this is its own ADR, in this PR.** "What a section heading is" and "where an entry ends" are separate change reasons (senior-cto-advisor, addendum 4, on its own #2249 split), and the gate had no tracked home: ADR 0193 carries a cross-reference to this ADR and nothing more. #2345 rides in the #2347 PR under Klas's directive of 2026-11-26, which the ruling records as overriding #2249 D4's separate PR for it.

## Decision

**A heading line is read by the dated entries that follow it, in the two places the 2026-07-01 gate decided by position alone. Outside Experience and Education, an inline Experience or Education heading with no blank line above it is a heading when at least two entries follow it (D2). Inside them, three kinds of line are read by the entry below them: a whole-line heading of a kind other than Experience and Education written with a colon, an inline heading of the other entry kind, and an inline heading of the section's own kind with no blank line above it. Each is a heading when its first line starts the first entry below it, and otherwise a label that stays in the entry it sits in. The other entry kind's whole-line heading always ends the section (D3). "Below" is one definition (D4), counted from the lines and the organisation forms alone (D5), so the segmenter and the order analyzer get one answer. The label's scope reaches the segmenter's typed reading (D6), and the whole reading costs a pass linear in the document (D7).**

### D1 — What stays: the boundary gate, written down

- A **whole-line heading** is a line that, normalised (a trailing colon is stripped), is a known typed or free heading. It registers wherever it stands.
- An **inline heading** is a typed heading before the first colon with real content after it (#421, typed-only by #815). The remainder is the section's first content line. It registers on the document's first line or after a blank line.
- An inline-shaped line that is not at a boundary does not register: a prose line that opens with a heading word stays in the section it sits in.

D2 and D3 are the only readings that look below a line. Nothing else about the gate changes.

### D2 — An inline heading with no blank line above it is read over two entries (#2249's D4(b), #2345)

Outside Experience and Education, an inline Experience or Education heading that has no blank line above it registers only when the block below it holds at least two anchors. `CvHeadingDetector.ConfirmingAnchors` is 2, declared in the detector, which owns the rule. An anchor is what the entry-boundary reader reads as the start of a dated entry (#2249, ADR 0193 D3), and the count is the number of anchors `EntryBoundaries.Split` reads in the block. With fewer, the line reads as before: no heading, its text stays in the section it sits in. A single entry under an inline heading is therefore not read. An inline heading at a boundary, a whole-line heading, and the inline Skills, Languages and Profile headings are unchanged.

### D3 — Inside Experience or Education, a colon label stays in its job unless an entry starts at it (R1, R4)

Inside an entry kind K, there are three *candidates*: a whole-line heading of a kind other than Experience and Education that ends in a colon ("Uppdrag:"), an inline heading of K's other entry kind, at a boundary or not ("Utbildning: intern kurs." inside Experience), and an inline heading of K itself with no blank line above it ("Erfarenhet: Testare — Kund Två AB 2017 – 2020" inside the job list). The third is senior-cto-advisor's Decision 5 of 2026-11-30. Outside Experience and Education, the same line is read by D2. The detector reads the first readable anchor in the candidate's block (D4):

- **Heading** when the candidate's first content line starts that anchor. "Utbildning: Civilingenjör - Exempeluniversitetet" followed by its period heads its own entry, so it is the Education heading with its one entry. A whole-line "Uppdrag:" directly above a job is a heading too.
- **Label** when an anchor starts further down. The candidate is no heading. Its line and the lines up to that anchor are its scope, `[line, anchor start)`, and they stay in the entry the label sits in, as description lines never read as an entry or a field (ADR 0194's amendment). Stacked labels share the entry below them, so their scopes are one. Under Education the scope is routed, because an education has no description (ADR 0193's amendment, D3).
- **As before** when no readable anchor is in the block: a whole-line candidate registers, an inline one only at a boundary. So a closing "Referenser:" with no job below it is still a heading.

**The other entry kind's own whole-line heading is no candidate** (senior-cto-advisor's Decision 1, 2026-11-30, on code-reviewer's round-1 M1 and test-writer's M1). "Utbildning" and "Utbildning:" inside Experience end the section wherever they stand, as before this ADR. The mirror holds under Education. A job's anchor and a degree's anchor have the same shape, so the anchor reading cannot refute the section boundary the heading names. Measured 2026-11-30 at `6a2c718c3` (code-reviewer's probes A–C): with an intro sentence under "Utbildning:" after the jobs, the degrees were saved as jobs; mirrored, the jobs were saved as degrees; in both body shapes.

A whole-line heading **without** a colon ends the section as before ("UPPDRAG"). R1 reads only inside Experience and Education: a colon heading inside a list section above a job reads as before. Outside a typed entry section D2's two-anchor rule stands, so a profile sentence that opens with an inline heading word stays profile text unless two entries follow it.

### D4 — The block: from its first content line to the nearest later line that would register a heading (C-1)

One definition serves D2 and D3. A candidate's block runs from its first content line (the remainder after an inline candidate's colon, or the first non-blank line below a whole-line one) to the nearest later line that would register a heading in the kind K the candidate is read under (its own kind for D2, the entry kind it sits in for D3):

- a whole-line heading without a colon, or with one and of kind K or of K's other entry kind;
- an inline heading at a boundary, of any kind except K's other entry kind;
- a later candidate that registers, whether because an entry starts at it or because no entry follows it and it reads as before.

A Decision 5 candidate (D3: an inline heading of K itself) that registers ends the block of any inline heading above it, D2's count included.

Readings are made right to left, one sweep per entry kind. A candidate's reading depends only on the lines after it, so each reading is final when it is made, nothing is circular, and the pass is linear. "The next whole-line heading", the wording the ruling started from, was replaced because it is circular for D3 and lets an inline Education entry count toward Experience. A dated line above the block's first anchor refuses that anchor, as `Split` does, so a label's scope never holds a dated line and no entry is cut inside one.

### D5 — The count reads the lines and the organisation forms, and nothing else (C2, C4)

The count runs inside `CvHeadingDetector.Detect(lines, lexicon)`, from the lines and `CvParsingLexiconData` only. Its vocabulary is `EntryVocabulary.WithoutPlaces(lexicon)`: the organisation forms, with `CvPlaceLexicon.Empty` as the place list. It passes no name, because the name exclusion exists to keep a name line out of the fields it would fabricate and a count fabricates none (senior-cto-advisor, C2), and every line carries `CvLineProvenance.Unmeasured`. The segmenter and the order analyzer therefore ask one function the same question of the same lines and get one answer. `Detect`'s parameters are unchanged, and so are the signatures of `Segment` and `Analyze`; neither the DI root, the Worker nor an engine changes. `Detect` now returns a `HeadingReading` (the headings and the labels), and the analyzer reads its `Headings`. The segmentation that follows a confirmed heading still passes the full name, so the name exclusion still holds for fields.

### D6 — A label's scope is not evidence of an entry in the segmenter (C-2)

The label scopes reach the segmenter as `CvLine.InLabelScope`, and the typed reading takes no line in one as evidence of an entry:

- a label run after an entry continues that entry (it is attached below it, verbatim);
- a label with no entry above it in its occurrence precedes every entry, so it is lead, routed verbatim under the occurrence's own heading;
- under Education the label's run is routed, as any attached line is;
- in a body without blank lines, `Split` keeps the scope with the entry above, as it keeps any lines between anchors.
- **Decision 6** (senior-cto-advisor, 2026-11-30, on dotnet-architect's round-1 Viktigt 1): the label lines a run opens with are never an entry's own lines, in either body shape. In the first run with entry evidence they are lead, and in a later one they are attached above the run's own entry. What it closes, measured 2026-11-30 at `6a2c718c3` in both body shapes: the segmenter passes the person's name and the detector does not (D5), so "Uppdrag:" / "Kund Ett" over "Konsult — Anna Andersson Konsult AB" and its period was saved with the title "Uppdrag:" and the employer "Kund Ett".
- **Decision 4** (senior-cto-advisor, 2026-11-30, on code-reviewer's round-1 Minor 4): when a label's entry is in another header layout than the run's first entry, `Split` does not cut there. This is #2249's one-layout limit, which a label now reaches. That entry joins the description of the entry above it. Its period line is not saved in that description, and stays in the entry's raw text. senior-cto-advisor's measure, 2026-11-30: the review reads a date-only line in a saved description as a bullet, so the description filter stays. Accepted and known.

### D7 — One linear reading: `EntryBoundaries.DocumentAnchors`

Asking each candidate to walk its own block would cost O(k·n) for k candidates, because the blocks overlap. `DocumentAnchors` answers `FirstEntryStart` and the number of anchors `Split` would read, over blocks of one document:

- a precompute linear in the document: the next line at or after each line that ends in a date range, and the count of dated lines above each line;
- a window of at most five lines for the first anchor, because `FirstAnchor` depends on the block's start only through the three lines above the first line that ends in a date range;
- the walk to later anchors reads the three lines after the previous anchor's date line directly and then a per-layout table of "next start" (built lazily, at most four), because `StartAt` reads a date line the same way for every previous date line four lines above it or more;
- it is built only when the document holds a candidate.
- (senior-cto-advisor's Decision 2, 2026-11-30, on dotnet-architect's round-1 Kritiskt and security-auditor's round-1 Major 1). The first anchor is kept per window when the substituted head lies outside it. A long line is therefore read a fixed number of times, whatever the number of candidates that share it. `DocumentAnchors` counts, per line, how often it hands that line to `FirstAnchor` and `StartAt`. `DocumentAnchorsTests` bounds that count on stacked colon and inline candidates over a long line, with letter and year filler. Committed in `d0da76e65`.

It reads the internals of `FirstAnchor` and `StartAt`, which stay private to `EntryBoundaries`; the differential test below is what keeps the two in step.

## Evidence

Dated 2026-11-29 and 2026-11-30, and the driving session's; none was re-run for this ADR. "Base" is `bf6d78596`, taken on synthetic CVs with the real segmenter.

| What | Reading |
|---|---|
| An inline Erfarenhet and an inline Utbildning below a line of text, two jobs and a degree, no blank line (base) | no experience, no education; the lines carried in the profile text |
| An inline "Experience: …" line above three dated entries, no blank line (base) | no experience; the lines carried as the preamble |
| `Split` over that inline block and over the PDF-shaped Erfarenhet block (base) | the first gave a lead of one line and three entries, the second two entries and no lead |
| A free "Uppdrag:" label between a job and the next job (base) | Experience held one job; a free section "Uppdrag" held two entries |
| The layout-corpus arm `pdf-inline-section-headings`, the experience and education headings written inline in a PDF | `PromotedLossy` at 0 of 5 jobs and 0 of 3 educations before this change (commit `93abcbb20`), `PromotedFaithful` at 5 of 5 and 3 of 3 after it (commit `eecb4064a`), as pre-registered; no other row moved |
| `DocumentAnchorsTests`: every start and end of every block, with and without a substituted first line, of 300 generated documents of at most 12 lines (seed 2345) | `DocumentAnchors` answers as the materialised `FirstEntryStart` and `Split` walk do, on more than 5 000 blocks |
| Doubling measurement, Debug build, five adversarial shapes from 5 000 to 40 000 lines (commit `eecb4064a`) | each doubling cost between 1.2 and 2.4 times the time, for `Detect` and for `Segment` alike |
| Stacked "Projekt:" candidates over one long line, k = 2 000, L = 40 000 (58 045 characters), Debug, at `6a2c718c3` | `Detect` 14.8 s |
| security-auditor's year-filler form, 108 043 characters, at `6a2c718c3` | `Detect` 390 s |
| The year-filler form, 108 045 characters, at `d0da76e65` | `Detect` 124 ms, `Segment` 148 ms |
| Year filler: N = 125, 250 and 500 candidates over a line of 10 000 characters, then lines of 2 500, 5 000 and 10 000 under 500 candidates, at `d0da76e65` | `Detect` 34, 30, 32 ms, then 9, 17, 32 ms |
| About 1 000 000 characters, year filler (N = 30 000, L = 400 000), at `d0da76e65` | `Detect` 1.6 s, `Segment` 1.5 s |
| Layout corpus and findings dump at `fd614d4d7`, after Decisions 1, 5 and 6 | no layout row moves; the findings dump is byte-identical to main's (9 450 rows) |
| Layout corpus (reading C) and findings dump at `80a9732b7`, after every round-1 change | the layout reading is verbatim inside the committed baseline Klas approved; the findings dump is byte-identical to main's (9 450 rows) |

The doubling figures are recorded in that commit's message; no script or test in the repository re-runs them. 2.4 is above the 2.0 that a strictly linear cost gives, and this ADR records no Release-build measurement and does not interpret the upper figure.

## Accepted and known

Each is pinned by a test except the colon heading after the jobs, whose mechanism is pinned and whose measured shape is not, and the last, which is unmeasured. None is a promise.

- **A single entry under an inline heading is not read.** "Erfarenhet: ⟨one job⟩" is no heading, and neither are an inline Erfarenhet over one job and an inline Utbildning over one degree written below it (`InlineHeadingTests`). An inline heading over one job, followed by an inline heading of the same kind, with or without a blank line between, leaves that job's line in the text above (`InlineHeadingTests`).
- **An entry anchored only by a place is not counted.** The detector reads no place (D5), so "Role" / "Employer AB, City" / period, under rules B or C of ADR 0193, does not confirm an inline heading.
- **A header line holding the person's name can count** toward the two entries, because the count passes no name (D5).
- **A colon heading whose first line is an intro above dated entries folds into the section** ("Projekt:" / "Ett urval av mina projekt." above a job is a label inside Experience and not a section, whatever the author meant). The same holds for a list-kind heading: "Kompetenser:" over an intro inside a job folds into that job (Decision 1).
- **A list-kind colon heading after the jobs, followed by a heading the lexicon does not list and a dated entry, is read as a label of the last job.** "Kompetenser:" with its skills, then such a heading and an entry with a date: the anchor below the heading is the entry under the unlisted heading, and the anchor reading cannot tell that entry from the job continuing, so the skills stay in the last job's description and the import stores no skill proposal. Measured 2026-11-30 on synthetic PDFs with the real skill resolver: 11 skill proposals at `8960f8d0b` and 0 at `bdad93531` with one skill per line, 8 and 0 with one comma list. The same heading followed by Utbildning still gives 11, because the block ends at that heading (D4). senior-cto-advisor's ruling of 2026-11-30 on #2365 (its section 2, `docs/reviews/2026-11-30-2365-senior-cto-advisor.md`; local and gitignored) keeps D3 as it stands: reading the heading as a section for list kinds would turn the jobs below a per-job label into skill items, which loses experience and creates false proposals, where this reading leaves the skills visible and editable in the job's description. No test of this shape is added in the PR that records it; `InlineHeadingTests.Segment_ColonSkillsHeadingOverAnIntroInsideAJob_FoldsIntoTheJob_AcceptedAndKnown` pins the mechanism (Decision 1).
- **A label written without a colon still starts a section** ("UPPDRAG" inside a job).
- **A label whose remainder itself ends in a date range is read as a heading** ("Utbildning: Intern kurs — Exempelakademin 2019 – 2020" starts an entry at its own line). The same rule holds for K's own kind (Decision 5): "Erfarenhet: Intern kurs — Exempelakademin 2019 – 2020" inside the job list.
- **An inline Skills, Languages or Profile heading at a boundary inside a job still ends Experience.**
- **"Utbildning:" on a line of its own, written as a label inside a job, starts the education section,** as before this ADR, so the job below it is read as a degree (Decision 1).
- **A label up to a job in another header layout fuses that job into the job above.** Its period line stays in the raw text (Decision 4).
- **The analyzer and the segmenter split lines differently.** `SectionOrderAnalyzer` splits the linear text on `'\n'` and the segmenter uses its own splitter, which also reads `'\r\n'` and a lone `'\r'`, so a lone `'\r'` could give the two different lines. The detector now relies more on neighbouring lines than it did, so the two could answer differently. Unmeasured and not pinned; one splitter belongs in a later change (dotnet-architect N2).

## Alternatives considered

### Alt A — The chosen design (D1–D7)
**For:** one definition of a block for both rules; one function for both callers; a pass linear in the document by construction.
**Against:** see *Accepted and known* and *Consequences*.

### Leaving the gate as it was
Rejected: it is the defect. PDF text loses a section, and a colon label inside a job takes the jobs below it with it.

### Confirming the heading in the segmenter only
Rejected (senior-cto-advisor, Q4): the review and the parse would read the same line two ways, which is the defect the shared detector was extracted to remove.

### Counting with the full vocabulary: the place lexicon and the person's name
Rejected (senior-cto-advisor, C2 and C4). `Detect` is the one place both callers already share, and it receives only the lines and the lexicon. A count that took the places and the name would change what the analyzer passes in (its signature and the composition root), and a provisional name would give one parse two readings of the name. The count passes neither (D5).

### Walking each candidate's own block
Rejected (dotnet-architect, Kritiskt, and the CTO's bound "no quadratic rescans"). The blocks overlap, so 10⁴ "Erfarenhet:" lines, or stacked "Uppdrag:" labels above one distant date, make every walk scan to the end through regex-backed predicates. It is reachable from import with no length cap, and from every review through the analyzer: the class security-auditor graded Major 2 in #2353. D7 replaces it.

### A block that ends at the next whole-line heading
Rejected (senior-cto-advisor, C-1, on dotnet-architect's point): whether the next colon heading is a heading is decided by D3 itself, so the definition is circular, and a following inline Education entry would count toward Experience. "Erfarenhet: ⟨one job⟩" above "Utbildning: ⟨one degree⟩" would then be read as a heading, against the ruling's own pin.

### Letting a candidate that no entry confirms end the section
Rejected (senior-cto-advisor, R4): its lines would have no section to go to (ADR 0109 §3), and it is a misfiling the document itself disproves, because the entry above continues past it.

## Consequences

### Positive
- A PDF CV whose experience and education headings are written inline keeps its sections: the corpus arm moves from 0 of 5 jobs and 0 of 3 educations to 5 and 3 (*Evidence*).
- A colon label inside a job stays in the job, and the jobs below it stay Experience.
- The analyzer no longer observes a colon label as a section, so B1 and `SectionReorderTransform` see the sections the segmenter reads on the same text (`SectionOrderAnalyzerTests`: an inline Experience heading over two entries is observed, a colon label inside a job is not).
- The gate has a tracked home, and the two readings that narrow it have a definition, a count and a cost.

### Negative and accepted
- An entry the parse reads through a place may not confirm a heading (*Accepted and known*).
- **Heading detection now depends on the anchor reading.** A change to what an anchor is (ADR 0193 D3) can change what a heading is, and `DocumentAnchors` reads internals that stay private to `EntryBoundaries`. The differential test is the guard, over documents of at most 12 lines.
- **The eleven limits above are accepted and known.**

## Implementation

Part of the #2347 PR, commit `eecb4064a`. Infrastructure (`Resumes/Parsing/`): `CvHeadingDetector` (`HeadingReading`, `DetectedLabel`, the right-to-left sweep, `ConfirmingAnchors`), `EntryBoundaries` (`DocumentAnchors`, `AnchorBlock`, `EntryVocabulary.WithoutPlaces`), `CvPlaceLexicon.Empty`, `CvLine.InLabelScope`, `HeadingDrivenResumeSegmenter` (the label scope into the typed reading); `Resumes/Sections/SectionOrderAnalyzer` reads `Headings`. Tests: `InlineHeadingTests`, `DocumentAnchorsTests`, `SectionOrderAnalyzerTests`, `EntryBoundariesSegmentationTests`, `CvParserReadsNoEntryCapGuardTests` (Architecture.Tests) and `TypedSectionRunsTests`. Round 1 of the review is in `d0da76e65` (Decision 2: the memo and the hand-off counter in `EntryBoundaries.DocumentAnchors`), `aec0dd18f` (Decision 6: the label lines a run opens with are never an entry's own lines), `0f7dc05fb` (Decisions 1 and 5 in `CvHeadingDetector`), `fd614d4d7` (the round-1 pins, test-writer's probes moved in, and the false comments deleted) and `80a9732b7` (Decision 3 in the addendum's form (b); the organisation-line rule and the deletion of L3b's third admission; the list-mark rule; form (A)'s pins). The diff is the record of the rest.

## References

- **Local reports (gitignored):** `docs/reviews/2026-11-29-2347-senior-cto-advisor.md` (Q4, addenda 2–4, and "Routing, round 1" with its two addenda) · `docs/reviews/2026-11-29-2347-dotnet-architect-precode.md` (§2, C-1, C-2, N2, N7) · `docs/reviews/2026-11-29-2347-measure-first-readings.md` (the base readings).
- **Issues:** #2345, #2347, #421, #815, #2249, #2353.
- **ADRs:** ADR 0071 · ADR 0108 · ADR 0109 · ADR 0193 · ADR 0194.
- **Code:** `src/Jobbliggaren.Infrastructure/Resumes/Parsing/CvHeadingDetector.cs` · `EntryBoundaries.cs` · `src/Jobbliggaren.Infrastructure/Resumes/Sections/SectionOrderAnalyzer.cs`.
