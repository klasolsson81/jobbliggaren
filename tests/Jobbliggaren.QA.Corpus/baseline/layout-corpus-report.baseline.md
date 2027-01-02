<!--
  COMMITTED BASELINE for the layout corpus (#1060 PR K; four spaced rows and appendix
  sections B and C added by PR E).

  Why this file is tracked while the live artifact is not: PR K exists to establish the BASE that
  PR E's delta is measured against (CTO R4 — "measure the base, then the delta"). A baseline that
  lives only in a gitignored artifact and a PR body is not a baseline, because nobody can diff it.
  This copy is tracked so `git diff` answers the question directly.

  ENCODING: UTF-8, no BOM, LF in the blob (checked out as CRLF on Windows via core.autocrlf,
  which is what the emitter writes there). An earlier revision committed CRLF, making this the
  only tracked markdown in the repo that did — on Linux the emitter writes LF and the file's own
  "diff against a fresh artifact" instruction then reported every line changed. The PR K revision of this file was MIXED - the emitted core
  was UTF-8 and the hand-written appendix was cp1252, leaving four bytes (0x97, 0xC5) that no
  UTF-8 reader can decode and that render as mojibake on GitHub. PR E rewrote the whole file
  as UTF-8 (CLAUDE.md 10 - UTF-8 everywhere). Append to it with a UTF-8 writer only.

  It was NOT placed under docs/reviews/: that directory is gitignored (its docs/reviews/ entry) under the
  ADR 0072 docs-privacy rule, so a file there could not be committed at all. The content here is
  synthetic throughout — invented person, employers and schools — and carries no personnummer.

  REGENERATE, then diff this file against the fresh artifact. STEP 0 IS MANUAL AND HAS
  ALREADY BEEN MISSED ONCE - PR B regenerated at a72c77e7 and left the constant reading
  7a5496fe, publishing post-B numbers under a pre-B provenance string:

    0. bump LayoutCorpusReportTests.BaseCommit to the branch's MERGE-BASE (what these
       numbers are measured AGAINST) - never to a branch SHA, which a squash-merge GCs.
       See that field's own docblock: it is NOT "the commit that can reproduce this
       file" - on any PR that changes the product, it cannot be.
    dotnet build tests/Jobbliggaren.QA.Corpus/Jobbliggaren.QA.Corpus.csproj
    cd tests/Jobbliggaren.QA.Corpus/bin/Debug/net10.0
    ./Jobbliggaren.QA.Corpus.exe -class "Jobbliggaren.QA.Corpus.LayoutCorpusReportTests"
    diff tests/Jobbliggaren.QA.Corpus/{baseline/layout-corpus-report.baseline.md,artifacts/layout-corpus-report.md}

  TWO HAND-WRITTEN BLOCKS LIVE IN THIS FILE AND THE EMITTER PRODUCES NEITHER: this comment
  and the "Appendix - measurements this suite deliberately does NOT reproduce" at the end.
  Regenerating and copying the artifact over this file DELETES BOTH. Splice instead: keep
  this header, take the artifact whole, re-append the appendix.

  AND NO GATE CHECKS THIS FILE AGAINST THE EMITTER. A hand-edit to the emitter-owned MIDDLE
  is caught by nothing automated and is then silently reverted by the next regeneration -
  measured 2026-07-28, when a glossary fix lived here and not in LayoutCorpusReport.cs,
  leaving a tracked file its own producer could not produce. It was found only by a reviewer
  reading the diff file by file; do not rely on that. Edit the EMITTER and regenerate; never
  edit the middle.

  NO AUTOMATED GUARD EXISTS DELIBERATELY, and both variants are ruled out rather than one.
  A byte-for-byte check would assert every count and gate verdict in the measurement rows
  - exactly what OBSERVE-ONLY forbids and what §2.5 reserves for an explicit ratchet. A
  prose-only check avoids that but passes while the MEASUREMENTS are stale, which is the
  likelier failure and the one this PR exists for: row 17's block reason sat wrong in this
  tracked file from PR C's merge (0aecfbca) until this PR - the baseline was last
  regenerated at a72c77e7, PR C then changed what the product returns, and nothing
  regenerated it. That value lives on an interpolated row a prose-only sweep skips by
  construction, so the guard would have stood green straight through row 17's divergence -
  the tracked signature of the very product change this PR was opened to handle. Note the
  precision: NEITHER variant would have caught the ladder gap itself, which is an EMITTER
  defect - after a regeneration both sides carry the same wrong cells. A drift guard bounds
  DRIFT, never emitter correctness, and reading it as "this PR would not have been needed"
  is the wrong ground to revisit the build-or-not decision on.

  And "likelier" needs no count to stand: measurements go stale whenever the product moves
  and nobody regenerates - every product PR that touches the chain - while a prose divergence
  needs someone to hand-edit the middle. Green on the common case is the fail-open shape the
  mutation harness refused twice in a single session (its third refusal, on an uncommitted
  tree, guards destroyed evidence rather than a false green).

  THE CLOSING MARKER BELOW WAS MISSING FROM PR K UNTIL 2026-07-28, and the consequence was
  total: under CommonMark an unterminated HTML block runs to end of document, so every line
  of this file was inside the comment. Measured through GitHub's own renderer (POST /markdown)
  rather than argued: as committed it produced 0 bytes, no headings and no tables; with the
  marker added, 124367 bytes and 12 tables. A baseline exists so a reader can diff it and read
  it on GitHub; this one rendered as a blank page for its whole life.
  AND THE SPLICE MUST NOT COUNT LINES TO FIND THIS TERMINATOR. 2026-08-01: a splice ran
  `head -72` while an edit in this same header had just grown it by two lines, so it cut
  the marker off and the comment ran into the H1 below - reintroducing, in the very block
  that documents it, the defect described above. It was found by a reviewer reading the
  diff, which is exactly what the note further up says not to rely on. Locate the boundary
  BY CONTENT:

    END=$(grep -n '^--[>]$' baseline/layout-corpus-report.baseline.md | head -1 | cut -d: -f1)
    APX=$(grep -n '^## Appendix' baseline/layout-corpus-report.baseline.md | head -1 | cut -d: -f1)
    head -n $((END+1)) baseline/... > new && cat artifacts/... >> new && tail -n +$APX baseline/... >> new

  and verify afterwards that this file still contains a standalone closing marker.

  AND NOTE WHY NO PROSE LINE ABOVE SPELLS THAT MARKER OUT. CommonMark ends an HTML block on
  the first line that CONTAINS the sequence, not the first line that IS it. Five lines in this
  header used to quote it literally, so the comment really ended at the first of them and every
  line after it leaked above the title as visible text - and the 2026-08-01 repair tripled that
  leak while claiming to fix it. Measured by test-writer, not rendered. The sequence is spelled
  around ("closing marker", and the grep uses a character class) so this block ends where it
  says it ends. CommittedBaselineIntegrityTests asserts exactly that shape.
-->

# Jobbliggaren — CV layout corpus, from bytes (#1060 PR K)

> Machine-generated by `LayoutCorpusReportTests`. The EMITTER is the deliverable; this
> artifact is regenerated on demand. Regenerate with:
>
> ```
> dotnet build tests/Jobbliggaren.QA.Corpus/Jobbliggaren.QA.Corpus.csproj
> cd tests/Jobbliggaren.QA.Corpus/bin/Debug/net10.0
> ./Jobbliggaren.QA.Corpus.exe -class "Jobbliggaren.QA.Corpus.LayoutCorpusReportTests"
> ```
>
> Base commit: `a199958b`.
> Deterministic; NO AI/LLM anywhere in the measured chain (ADR 0071).

## Claim discipline (ADR 0109 §4)

> Every row below is a PER-CASE BOOLEAN over ONE authored synthetic document. N = 1 per case. This corpus contains no sample of real CVs and licenses no frequency claim: not a percentage, not "most", not "commonly", not "typically". The only sentence form this data supports is: "the authored document <case> exhibits <property>". Every count in this file is a count of authored fixtures or of items inside a single fixture; none is a count of anything in the world.

> VENDOR DISCIPLINE: every case is named for its MECHANIC. No genuine Canva, Word, InDesign, LaTeX or Europass export was run through the extractor for this report. "docx" names a container format, not a producer.

> OBSERVE-ONLY: nothing in the tables below is asserted. A value that moves is a finding to read against the committed baseline, not a build failure. Ratcheting requires an explicit Klas ratchet (CLAUDE.md §2.5), and any ratchet must be stated as a positive verdict over named case ids, never as a negation.

## Divergence disclosure

What this run is NOT, stated up front rather than left for a reader to discover:

- EF InMemory: no database server, no container, no network, not the shared dev DB. It
  IS an EF provider with real change tracking and real global query filters — never
  read this as "no persistence layer".
- No DEK envelope round-trip, no SQL translation, no SmartEnum translation. Those stay
  proven by `AutoPromoteParsedResumeEncryptionTests` and the integration suites.
- No Mediator pipeline: no logging, validation, authorization or UnitOfWork behavior.
- The `IncompleteContent` sub-reason IS readable, and §5's `Domain code` column is where
  it is published. `AutoPromoteGate` carries `created.Error.Code` verbatim on that arm
  and the handler emits it as the `BlockDetail` property; this harness reads that
  property off the real log line, because `AutoPromoteGateVerdict` is `internal` to
  `Jobbliggaren.Application` and this assembly is not in its `InternalsVisibleTo` list.
  Nothing is re-typed: the code is the FIRST evaluation's output, not a second opinion.
- Substituted ports (none of them feeds an auto-promote gate):
  - IOccupationCodeDeriver (empty candidates)
  - IOccupationExperienceDeriver (empty years)
  - ISkillResolver (empty proposals)
  - IBinaryFieldSealer (identity passthrough)
  - ICurrentUser / ICorrelationIdProvider / IRequestContextProvider / IFailedAccessLogger
  - IResumeReviewReconciler (no-op)

## 0. Instrument integrity

- **byte proofs held:** `pdf-sidebar-emitted-first`, `pdf-interleaved-baseline-fusion`, `pdf-zero-xgap-concat`, `pdf-single-column-sv`, `pdf-single-column-spaced`, `pdf-single-column-intra-block-spaced`, `pdf-single-column-intra-block-spaced-tight-list`, `pdf-sidebar-spaced`, `pdf-mixed-header-layouts-indented-list`, `pdf-mixed-header-layouts-glyph-list`, `pdf-mixed-header-layouts-wrapped-list`, `pdf-roleless-employer-line`, `pdf-degreeless-education-line`, `pdf-single-column-en`, `pdf-nonsequential-decorative`, `pdf-headingless`, `pdf-unknown-heading-after-profile`, `pdf-known-heading-after-profile`, `pdf-decorated-heading-glue`, `pdf-two-page-seam`, `pdf-pnr-bearing`, `docx-table-label-first-no-blanks`, `docx-flat-label-first-no-blanks`, `docx-table-label-first-with-blanks`, `docx-role-first-with-blanks`, `docx-role-first-no-blanks`, `docx-company-first-header`, `docx-irreducible-unattributed-experience`, `docx-intro-above-entries-with-blanks`, `docx-description-paragraph-with-blanks`, `docx-undated-roleonly-entry-with-blanks`, `pdf-inline-section-headings`, `pdf-single-column-slots`, `pdf-headings-emitted-after-body`, `docx-lone-unattributed-experience`, `pdf-lone-degreeless-education-line`, `pdf-skills-heading-lexicon-v9`, `pdf-skills-heading-slash`, `pdf-skills-heading-marked`, `pdf-skills-heading-qualified`, `pdf-skills-heading-numbered`, `pdf-skills-heading-letter-spaced`, `pdf-inline-skills-after-education`, `pdf-mixed-header-layouts-drawn-marker-wrapped-list`, `pdf-education-details`, `pdf-education-bulleted-list`, `pdf-profile-links`, `docx-profile-links`, `docx-word-list-with-blanks`, `pdf-single-column-middle-dot`, `docx-role-first-middle-dot`, `docx-role-first-middle-dot-no-blanks`, `docx-company-first-middle-dot`, `docx-dotted-tools-paragraph`
- **byte proofs FAILED:** none
- **crashed:** none
- **fixture invalid:** none
- **gate ladder malformed:** none
- **block detail unreadable:** none

## 1. Fidelity ledger

Provenance is per SECTION, not per case. The 2026-07-26 spike measured extraction and
segmentation only — it produced no gate verdict, no promote boolean and no delta on a
promoted CV. So the "promote measured?" column reads `no` for every row until this
suite runs. There is deliberately no per-row promote-provenance column: it would be the
literal "no" on every row forever, which is a decoration rather than a measurement.

| # | Case id | CTO class | Container | One-variable step from | Extract+segment spike-measured? | Byte proof |
|---|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | (a) two-column/sidebar — answered | pdf | — | yes | a vertical gutter of at least 15 pt exists (a single-column render cannot produce it), AND within each column every inter-baseline gap is within 2 pt of every other (uniform leading — no authored block spacing) |
| 2 | `pdf-interleaved-baseline-fusion` | (a) two-column/sidebar — the only shape whose two-column-ness the extractor makes visible | pdf | — | yes | at least 8 baselines carry words from both columns |
| 3 | `pdf-zero-xgap-concat` | (a) two-column/sidebar — the negative-x-gap defect the CTO named as known-remaining | pdf | — | yes | a word fuses two cells (a digit immediately followed by a letter) |
| 4 | `pdf-single-column-sv` | (b) single-column chronological — answered | pdf | — | yes | no vertical gutter of 15 pt or more exists (not multi-column), AND every inter-baseline gap is within 2 pt of every other (uniform leading — no authored block spacing) |
| 5 | `pdf-single-column-spaced` | (b) single-column chronological — the SPACED arm, which the class was missing | pdf | pdf-single-column-sv | no | no vertical gutter of 15 pt or more exists (still one column), AND at least eight inter-baseline gaps exceed the tightest by 6 pt or more (the authored block spacing) |
| 6 | `pdf-single-column-intra-block-spaced` | (b) single-column chronological — the arm that exhibits an intra-ENTRY paragraph gap | pdf | pdf-single-column-spaced | no | no vertical gutter of 15 pt or more exists (still one column), at least eight inter-baseline gaps exceed the tightest by 6 pt or more, AND one of those gaps falls INSIDE an employment (between its period line and its description line) — the distinction no other case can make |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | (b) single-column chronological — the second knob, isolated from the first | pdf | pdf-single-column-intra-block-spaced | no | the same form as its predecessor, with a longer tightly-leaded list — so the two knobs the withdrawn boundary rule failed on are separated into two measured rows instead of asserted together in prose |
| 8 | `pdf-sidebar-spaced` | (a) two-column/sidebar — the SPACED arm; carries a LIMIT, not a fix | pdf | pdf-sidebar-emitted-first | no | a vertical gutter of at least 15 pt exists (still two columns), AND at least eight inter-baseline gaps exceed the tightest by 6 pt or more — so any failure to recover entries here is NOT the document withholding the boundary |
| 9 | `pdf-mixed-header-layouts-indented-list` | (b) single-column chronological — #2353: the test user's layout | pdf | — | no | one column; one employment headed by a role line over an "Employer, City" line; every list item indented at least 12 pt and none led by a glyph |
| 10 | `pdf-mixed-header-layouts-glyph-list` | (b) single-column chronological — #2353: the glyph-led twin | pdf | pdf-mixed-header-layouts-indented-list | no | one column; no line indented; every list item led by a bullet glyph |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | (b) single-column chronological — #2353: the test user's layout, wrapping | pdf | pdf-mixed-header-layouts-indented-list | no | one column; every list item indented, wrapping at the text edge, its continuation in lower case |
| 12 | `pdf-roleless-employer-line` | (b) single-column chronological — #2353: the role-less employer line | pdf | pdf-single-column-sv | no | one column; the first employment's header is its "Employer, City" line and its role line is absent |
| 13 | `pdf-degreeless-education-line` | (b) single-column chronological — #2353: the degree-less education line | pdf | pdf-single-column-sv | no | one column; the first education's header is its "Institution AB, City" line and its degree line is absent |
| 14 | `pdf-single-column-en` | (e) English headings — answered as a RECOGNITION class, not a layout class | pdf | — | yes | no vertical gutter of 15 pt or more exists |
| 15 | `pdf-nonsequential-decorative` | (d) Canva-style — answered PARTIALLY, as a mechanic; no vendor export was measured | pdf | — | yes | the identity block sits in the top quarter of the text area although it is emitted last |
| 16 | `pdf-headingless` | (f) headingless — answered | pdf | — | yes | no vertical gutter of 15 pt or more exists |
| 17 | `pdf-unknown-heading-after-profile` | pin P7 — position is load-bearing | pdf | — | yes | no vertical gutter of 15 pt or more exists |
| 18 | `pdf-known-heading-after-profile` | pin P7 control | pdf | pdf-unknown-heading-after-profile | yes | no vertical gutter of 15 pt or more exists |
| 19 | `pdf-decorated-heading-glue` | recognition axis — its falsifier is a SOURCE edit where P7's is a DATA edit | pdf | — | no | no vertical gutter of 15 pt or more exists |
| 20 | `pdf-two-page-seam` | extraction axis — covers PdfPigOpenXmlCvTextExtractor.cs:118, half the cited defect | pdf | — | no | the document has exactly 2 physical pages |
| 21 | `pdf-pnr-bearing` | gate axis — a personnummer in the CV BODY, which blocks at the parse-level rung | pdf | — | no | no vertical gutter of 15 pt or more exists |
| 22 | `docx-table-label-first-no-blanks` | (c) table-based Word template — answered as a CONTAINER fact; table-ness is invisible | docx | — | yes | the package contains a w:tbl and no self-closing w:p |
| 23 | `docx-flat-label-first-no-blanks` | (c) table-based Word template — the twin that proves table-ness is invisible | docx | docx-table-label-first-no-blanks | no | the package contains no w:tbl |
| 24 | `docx-table-label-first-with-blanks` | (c) table-based Word template — one-variable step | docx | docx-table-label-first-no-blanks | no | blank paragraphs are formatted ones, <w:p><w:pPr /></w:p>, never the self-closing <w:p /> that Word writes for a plain one |
| 25 | `docx-role-first-with-blanks` | (c) table-based Word template — the arm that exonerates the segmenter | docx | docx-table-label-first-with-blanks | yes | blank paragraphs are formatted ones, <w:p><w:pPr /></w:p> |
| 26 | `docx-role-first-no-blanks` | (c) table-based Word template — the control that de-confounds the two no-blanks variables | docx | docx-role-first-with-blanks | no | the package contains a w:tbl, no blank-paragraph <w:pPr /> and no self-closing <w:p /> |
| 27 | `docx-company-first-header` | (c) table-based Word template — the arm that publishes beta-1's cost | docx | docx-table-label-first-with-blanks | no | the employment and education lines are written company/institution-first, in a w:tbl, with the blank separators the one-variable step holds fixed |
| 28 | `docx-irreducible-unattributed-experience` | (c) table-based Word template — the first arm whose block no upstream fix can build | docx | docx-role-first-with-blanks | no | the employer-less block is present with no separator after its role, in a w:tbl, with role-first employment lines and the blank separators the one-variable step holds fixed |
| 29 | `docx-intro-above-entries-with-blanks` | (c) table-based Word template — #2347: an intro above blank-separated entries | docx | docx-role-first-with-blanks | no | the intro is present and carries no header separator, in a w:tbl, with role-first employment lines and the blank separators the one-variable step holds fixed |
| 30 | `docx-description-paragraph-with-blanks` | (c) table-based Word template — #2347: a description paragraph below its header block | docx | docx-role-first-with-blanks | no | a blank paragraph sits between each period and its bullet, in a w:tbl, with role-first employment lines |
| 31 | `docx-undated-roleonly-entry-with-blanks` | (c) table-based Word template — #2347: a role over a sentence, with no employer and no period | docx | docx-role-first-with-blanks | no | the undated block is present with no separator and no digit, in a w:tbl, with role-first employment lines and the blank separators the one-variable step holds fixed |
| 32 | `pdf-inline-section-headings` | (b) single-column chronological — #2345: inline section headings | pdf | pdf-single-column-sv | no | one column; the experience and education headings open their first entry line and have no line of their own |
| 33 | `pdf-single-column-slots` | (b) single-column chronological — #2365: the control of the stream-order arm | pdf | — | no | no vertical gutter of 15 pt or more exists, AND every inter-baseline gap is within 2 pt of every other (one slot per line) |
| 34 | `pdf-headings-emitted-after-body` | (b) single-column chronological — #2365: stream order differs from page order | pdf | pdf-single-column-slots | no | one column; the experience and skills headings stand above the lines they head and enter the content stream after them |
| 35 | `docx-lone-unattributed-experience` | (c) table-based Word template — a lone job the Domain cannot build | docx | docx-irreducible-unattributed-experience | no | the employer-less block is the only entry under the experience heading, with no separator after its role, in a w:tbl |
| 36 | `pdf-lone-degreeless-education-line` | (b) single-column chronological — a lone education the Domain cannot build | pdf | pdf-degreeless-education-line | no | one column; the only education's header is its "Institution AB, City" line and its degree line is absent |
| 37 | `pdf-skills-heading-lexicon-v9` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "IT-KUNSKAPER" and the model's own skills heading is absent |
| 38 | `pdf-skills-heading-slash` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "KOMPETENSER / SKILLS" and the model's own skills heading is absent |
| 39 | `pdf-skills-heading-marked` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "● KOMPETENSER" and the model's own skills heading is absent |
| 40 | `pdf-skills-heading-qualified` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "Kompetenser (urval)" and the model's own skills heading is absent |
| 41 | `pdf-skills-heading-numbered` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "3. Kompetenser" and the model's own skills heading is absent |
| 42 | `pdf-skills-heading-letter-spaced` | (b) single-column chronological — #2365: a skills heading written another way | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills heading reads "K O M P E T E N S E R" and the model's own skills heading is absent |
| 43 | `pdf-inline-skills-after-education` | (b) single-column chronological — #2365: an inline skills heading with no blank line above it | pdf | pdf-single-column-sv | no | one column with uniform leading; the skills stand on the line of their heading and the heading has no line of its own |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | (b) single-column chronological — #2349: a browser's list, wrapping before a capital | pdf | — | no | one column; every list item indented with a small filled shape beside it and no glyph, wrapping at the text edge, its continuation in upper case |
| 45 | `pdf-education-details` | (b) single-column chronological — #2358: an education with a detail line | pdf | pdf-single-column-sv | no | one column with uniform leading; each detail sentence stands on a line of its own |
| 46 | `pdf-education-bulleted-list` | (b) single-column chronological — #2358: educations written as a list | pdf | pdf-education-details | no | one column with uniform leading; every education is one bulleted line that ends in its period |
| 47 | `pdf-profile-links` | (b) single-column chronological — #2356: profile links in the contact part | pdf | pdf-single-column-sv | no | one column with uniform leading; the contact row and the second link each stand on a line of their own |
| 48 | `docx-profile-links` | (c) table-based Word template — #2356: profile links in the contact part | docx | docx-role-first-with-blanks | no | the contact row and the second link are one paragraph each |
| 49 | `docx-word-list-with-blanks` | (c) table-based Word template — #2465: a Word list below its header block | docx | — | no | a blank paragraph sits between each period and its text, which is a Word list item with no mark and no full stop |
| 50 | `pdf-single-column-middle-dot` | (b) single-column chronological — #2574: the header separator the product's own export writes | pdf | pdf-single-column-sv | no | one column with uniform leading; every header line holds a middle dot between its two names |
| 51 | `docx-role-first-middle-dot` | (c) table-based Word template — #2574: the header separator the product's own export writes | docx | docx-role-first-with-blanks | no | every header line holds a middle dot between its two names, with Word's blank paragraphs between the entries |
| 52 | `docx-role-first-middle-dot-no-blanks` | (c) table-based Word template — #2574: the header separator the product's own export writes | docx | docx-role-first-no-blanks | no | every header line holds a middle dot between its two names, and no blank paragraph stands anywhere |
| 53 | `docx-company-first-middle-dot` | (c) table-based Word template — #2574: the header separator the product's own export writes | docx | docx-company-first-header | no | every header line holds a middle dot between its two names, with Word's blank paragraphs between the entries |
| 54 | `docx-dotted-tools-paragraph` | (c) table-based Word template — #2574: a dotted line that is no header | docx | docx-description-paragraph-with-blanks | no | each employment's text is a paragraph of two tools with a middle dot between them, below a blank paragraph |

**Mechanics**

- `pdf-sidebar-emitted-first` — two geometric columns, emitted column-sequentially (sidebar block before main block)
- `pdf-interleaved-baseline-fusion` — row-interleaved two-column generator: sidebar and main cells share every baseline
- `pdf-zero-xgap-concat` — right-aligned period cell abutting a left-aligned company cell, zero padding
- `pdf-single-column-sv` — single-column chronological, blocks in document order
- `pdf-single-column-spaced` — single-column chronological, authored as blocks with paragraph spacing between them (the way a word processor lays a CV out)
- `pdf-single-column-intra-block-spaced` — single-column chronological, paragraph spacing between AND inside employments
- `pdf-single-column-intra-block-spaced-tight-list` — the same, with the skills list lengthened so bare leading is the page's MEDIAN gap
- `pdf-sidebar-spaced` — two geometric columns emitted column-sequentially, WITH paragraph spacing between blocks — the shape the real CV in #1060 was measured to have
- `pdf-mixed-header-layouts-indented-list` — one column, "Role - Employer" and "Role" / "Employer, City" headers in one section, list items indented with no glyph and no full stop
- `pdf-mixed-header-layouts-glyph-list` — the indented-list arm with each list item led by a bullet glyph at the margin instead
- `pdf-mixed-header-layouts-wrapped-list` — the indented-list arm with every list item long enough to wrap at the text edge, continuing in lower case
- `pdf-roleless-employer-line` — single-column chronological whose first employment is headed by "Employer, City" alone, with no role line
- `pdf-degreeless-education-line` — single-column chronological whose first education is headed by "Institution AB, City" alone, with no degree line
- `pdf-single-column-en` — single-column chronological, English heading vocabulary (same renderer, same order)
- `pdf-nonsequential-decorative` — decorative layered page: watermark text in the stream, identity block emitted LAST while positioned at the page top
- `pdf-headingless` — no headings at all — the HONEST-FAILURE control
- `pdf-unknown-heading-after-profile` — a heading the lexicon does not know, placed IMMEDIATELY AFTER the profile block
- `pdf-known-heading-after-profile` — the same slot with the KNOWN synonym — the paired control for P7
- `pdf-decorated-heading-glue` — a known heading defeated by decorative glue (a leading bullet)
- `pdf-two-page-seam` — a page break MID-EXPERIENCE — the only case touching the page-seam newline
- `pdf-pnr-bearing` — single column carrying a synthetic personnummer in the contact block
- `docx-table-label-first-no-blanks` — Word table, period cell before role cell, no blank paragraphs
- `docx-flat-label-first-no-blanks` — identical content and order with NO table — the table-invisibility probe
- `docx-table-label-first-with-blanks` — the same table body with formatted empty paragraphs added — isolates BLANK LINES
- `docx-role-first-with-blanks` — blank paragraphs AND role-first header lines — the PROMOTE-level control
- `docx-role-first-no-blanks` — role-first header lines with NO blank paragraphs — separates entry-boundary loss from header order
- `docx-company-first-header` — the field-bearing line written COMPANY-first — the slots come out swapped where no vocabulary knows the employer
- `docx-irreducible-unattributed-experience` — the clean promote control plus ONE experience block that names no employer
- `docx-intro-above-entries-with-blanks` — the clean promote control plus ONE intro paragraph under the experience heading
- `docx-description-paragraph-with-blanks` — the clean promote control with each bullet written as its own paragraph below its header block
- `docx-undated-roleonly-entry-with-blanks` — the clean promote control plus ONE undated block naming a role and a sentence and no employer
- `pdf-inline-section-headings` — single-column chronological with the experience and education headings written inline
- `pdf-single-column-slots` — single-column chronological, every line in a fixed-height slot, emitted in page order
- `pdf-headings-emitted-after-body` — the same slots, the section headings emitted after the page's body lines
- `docx-lone-unattributed-experience` — the irreducible arm's employer-less block as the CV's ONLY experience entry
- `pdf-lone-degreeless-education-line` — single-column chronological whose ONLY education is headed by "Institution AB, City" alone, with no degree line
- `pdf-skills-heading-lexicon-v9` — single-column chronological with the skills heading written with a heading lexicon v9 adds ("IT-KUNSKAPER")
- `pdf-skills-heading-slash` — single-column chronological with the skills heading written with two headings joined by a slash ("KOMPETENSER / SKILLS")
- `pdf-skills-heading-marked` — single-column chronological with the skills heading written with a list mark in front of it ("● KOMPETENSER")
- `pdf-skills-heading-qualified` — single-column chronological with the skills heading written with a qualifier in a parenthesis after it ("Kompetenser (urval)")
- `pdf-skills-heading-numbered` — single-column chronological with the skills heading written with a number in front of it ("3. Kompetenser")
- `pdf-skills-heading-letter-spaced` — single-column chronological with the skills heading written with letter spacing ("K O M P E T E N S E R")
- `pdf-inline-skills-after-education` — single-column chronological with the skills on the line of their heading, after a colon, directly below the last education
- `pdf-mixed-header-layouts-drawn-marker-wrapped-list` — the wrapped-list arm with a marker drawn beside every list item and every item continuing in upper case
- `pdf-education-details` — single-column chronological with one sentence below the first and the last education
- `pdf-education-bulleted-list` — single-column chronological with the educations as a bulleted list, one dated item each
- `pdf-profile-links` — single-column chronological with the contact details on one row, a profile link in it and one below it
- `docx-profile-links` — the promote-level Word control with the same contact part
- `docx-word-list-with-blanks` — the clean promote control with each job's text as a Word list item, without a full stop, below its header block
- `pdf-single-column-middle-dot` — single-column chronological with a middle dot between role and employer
- `docx-role-first-middle-dot` — role-first header lines, with a middle dot between the two names
- `docx-role-first-middle-dot-no-blanks` — role-first header lines and no blank paragraphs, with a middle dot between the two names
- `docx-company-first-middle-dot` — company-first header lines, with a middle dot between the two names
- `docx-dotted-tools-paragraph` — each employment's text is two tools glued by a middle dot, set off by a blank paragraph

## 2. Fidelity verdict

`With period` counts PROMOTED experiences carrying a non-blank `RawPeriod`, and nothing
else. It was once called `Well-formed` and also tested Role and Company — both REQUIRED by
`Resume.ValidateContent`, so on a promoted row they are true by invariant and the count was
period-presence wearing a validity name. It has equalled `Promoted exp` in every baseline
published so far: no fixture yet distinguishes them, which is a fact about the fixtures.

The verdict compares promoted counts with the EMPLOYER-ATTRIBUTED ground truth only. A block
that names no employer is outside that count, so where the promoted CV holds a block as free
text is published in §2b, not here.

| # | Case | Verdict | GT emp | Parsed exp | Promoted exp | With period | GT edu | Parsed edu | Promoted edu | First blocking gate |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 2 | `pdf-interleaved-baseline-fusion` | **PromotedLossy** | 5 | 0 | 0 | 0 | 3 | 3 | 3 | — |
| 3 | `pdf-zero-xgap-concat` | **PromotedLossy** | 5 | 1 | 1 | 1 | 3 | 3 | 3 | — |
| 4 | `pdf-single-column-sv` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 5 | `pdf-single-column-spaced` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 6 | `pdf-single-column-intra-block-spaced` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 8 | `pdf-sidebar-spaced` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 9 | `pdf-mixed-header-layouts-indented-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 10 | `pdf-mixed-header-layouts-glyph-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 12 | `pdf-roleless-employer-line` | **PromotedLossy** | 5 | 5 | 4 | 4 | 3 | 3 | 3 | — |
| 13 | `pdf-degreeless-education-line` | **PromotedLossy** | 5 | 5 | 5 | 5 | 3 | 3 | 2 | — |
| 14 | `pdf-single-column-en` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 15 | `pdf-nonsequential-decorative` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 16 | `pdf-headingless` | **PromotedLossy** | 5 | 0 | 0 | 0 | 3 | 0 | 0 | — |
| 17 | `pdf-unknown-heading-after-profile` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 18 | `pdf-known-heading-after-profile` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 19 | `pdf-decorated-heading-glue` | **PromotedLossy** | 5 | 0 | 0 | 0 | 3 | 3 | 3 | — |
| 20 | `pdf-two-page-seam` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 21 | `pdf-pnr-bearing` | **Blocked** | 5 | 5 | — | — | 3 | 3 | — | PersonnummerPresent |
| 22 | `docx-table-label-first-no-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 23 | `docx-flat-label-first-no-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 24 | `docx-table-label-first-with-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 25 | `docx-role-first-with-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 26 | `docx-role-first-no-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 27 | `docx-company-first-header` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 28 | `docx-irreducible-unattributed-experience` | **PromotedFaithful** | 5 | 6 | 5 | 5 | 3 | 3 | 3 | — |
| 29 | `docx-intro-above-entries-with-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 30 | `docx-description-paragraph-with-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 31 | `docx-undated-roleonly-entry-with-blanks` | **PromotedFaithful** | 5 | 6 | 5 | 5 | 3 | 3 | 3 | — |
| 32 | `pdf-inline-section-headings` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 33 | `pdf-single-column-slots` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 34 | `pdf-headings-emitted-after-body` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 35 | `docx-lone-unattributed-experience` | **PromotedFaithful** | 0 | 1 | 0 | 0 | 3 | 3 | 3 | — |
| 36 | `pdf-lone-degreeless-education-line` | **PromotedLossy** | 5 | 5 | 5 | 5 | 1 | 1 | 0 | — |
| 37 | `pdf-skills-heading-lexicon-v9` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 38 | `pdf-skills-heading-slash` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 39 | `pdf-skills-heading-marked` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 40 | `pdf-skills-heading-qualified` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 41 | `pdf-skills-heading-numbered` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 42 | `pdf-skills-heading-letter-spaced` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 43 | `pdf-inline-skills-after-education` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 45 | `pdf-education-details` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 46 | `pdf-education-bulleted-list` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 47 | `pdf-profile-links` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 48 | `docx-profile-links` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 49 | `docx-word-list-with-blanks` | **PromotedFaithful** | 5 | 5 | 5 | 5 | 3 | 3 | 3 | — |
| 50 | `pdf-single-column-middle-dot` | **PromotedLossy** | 5 | 1 | 0 | 0 | 3 | 1 | 1 | — |
| 51 | `docx-role-first-middle-dot` | **PromotedLossy** | 5 | 5 | 0 | 0 | 3 | 3 | 1 | — |
| 52 | `docx-role-first-middle-dot-no-blanks` | **PromotedLossy** | 5 | 1 | 0 | 0 | 3 | 1 | 1 | — |
| 53 | `docx-company-first-middle-dot` | **PromotedLossy** | 5 | 5 | 0 | 0 | 3 | 3 | 1 | — |
| 54 | `docx-dotted-tools-paragraph` | **PromotedFaithful** | 5 | 10 | 5 | 5 | 3 | 3 | 3 | — |

## 2b. Authored blocks and where the promoted CV holds them

Every entry block the MODEL authors — each employment, education and experience block that
names no employer — traced in the PROMOTED CV by the text it was authored with: an employer or
institution by its marker, a block with no employer by its role, an education's detail line and a
profile link by itself. Read off the model, the
extracted text and the promoted CV only, never off the parse or anything that routes it, so a
block set aside under a heading the document did not write, or split across entries, cannot
read as kept. A row that did not promote is `—` in every count, never `0`.

- `Own field` — the key IS the field it names on a promoted entry (exact equality).
- `In its section, not as its field` — inside its side's structured section, fused, in the
  other slot or carrying a suffix.
- `Demoted to a free section` — held as free text in one of the promoted CV's own sections;
  the detail table says under which heading, whether that is the document's own heading for
  the block's side, and whether every text the extracted text carries for the block stands in
  one entry.
- `Elsewhere` — in another structured section (summary, skills, languages, contact) or only in
  the preamble.
- `Not in the promoted CV` — nowhere in it.

| # | Case | Authored blocks | Own field | In its section, not as its field | Demoted to a free section | Elsewhere | Not in the promoted CV |
|---|---|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | 8 | 8 | 0 | 0 | 0 | 0 |
| 2 | `pdf-interleaved-baseline-fusion` | 8 | 3 | 0 | 0 | 5 | 0 |
| 3 | `pdf-zero-xgap-concat` | 8 | 3 | 5 | 0 | 0 | 0 |
| 4 | `pdf-single-column-sv` | 8 | 8 | 0 | 0 | 0 | 0 |
| 5 | `pdf-single-column-spaced` | 8 | 8 | 0 | 0 | 0 | 0 |
| 6 | `pdf-single-column-intra-block-spaced` | 8 | 8 | 0 | 0 | 0 | 0 |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | 8 | 8 | 0 | 0 | 0 | 0 |
| 8 | `pdf-sidebar-spaced` | 8 | 8 | 0 | 0 | 0 | 0 |
| 9 | `pdf-mixed-header-layouts-indented-list` | 8 | 7 | 1 | 0 | 0 | 0 |
| 10 | `pdf-mixed-header-layouts-glyph-list` | 8 | 7 | 1 | 0 | 0 | 0 |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | 8 | 7 | 1 | 0 | 0 | 0 |
| 12 | `pdf-roleless-employer-line` | 8 | 7 | 0 | 1 | 0 | 0 |
| 13 | `pdf-degreeless-education-line` | 8 | 7 | 0 | 1 | 0 | 0 |
| 14 | `pdf-single-column-en` | 8 | 8 | 0 | 0 | 0 | 0 |
| 15 | `pdf-nonsequential-decorative` | 8 | 8 | 0 | 0 | 0 | 0 |
| 16 | `pdf-headingless` | 8 | 0 | 0 | 0 | 8 | 0 |
| 17 | `pdf-unknown-heading-after-profile` | 8 | 8 | 0 | 0 | 0 | 0 |
| 18 | `pdf-known-heading-after-profile` | 8 | 8 | 0 | 0 | 0 | 0 |
| 19 | `pdf-decorated-heading-glue` | 8 | 3 | 0 | 0 | 5 | 0 |
| 20 | `pdf-two-page-seam` | 8 | 8 | 0 | 0 | 0 | 0 |
| 21 | `pdf-pnr-bearing` | 8 | — | — | — | — | — |
| 22 | `docx-table-label-first-no-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 23 | `docx-flat-label-first-no-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 24 | `docx-table-label-first-with-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 25 | `docx-role-first-with-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 26 | `docx-role-first-no-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 27 | `docx-company-first-header` | 8 | 5 | 3 | 0 | 0 | 0 |
| 28 | `docx-irreducible-unattributed-experience` | 9 | 8 | 0 | 1 | 0 | 0 |
| 29 | `docx-intro-above-entries-with-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 30 | `docx-description-paragraph-with-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 31 | `docx-undated-roleonly-entry-with-blanks` | 9 | 8 | 0 | 1 | 0 | 0 |
| 32 | `pdf-inline-section-headings` | 8 | 8 | 0 | 0 | 0 | 0 |
| 33 | `pdf-single-column-slots` | 8 | 8 | 0 | 0 | 0 | 0 |
| 34 | `pdf-headings-emitted-after-body` | 8 | 8 | 0 | 0 | 0 | 0 |
| 35 | `docx-lone-unattributed-experience` | 4 | 3 | 0 | 1 | 0 | 0 |
| 36 | `pdf-lone-degreeless-education-line` | 6 | 5 | 0 | 1 | 0 | 0 |
| 37 | `pdf-skills-heading-lexicon-v9` | 8 | 8 | 0 | 0 | 0 | 0 |
| 38 | `pdf-skills-heading-slash` | 8 | 8 | 0 | 0 | 0 | 0 |
| 39 | `pdf-skills-heading-marked` | 8 | 8 | 0 | 0 | 0 | 0 |
| 40 | `pdf-skills-heading-qualified` | 8 | 8 | 0 | 0 | 0 | 0 |
| 41 | `pdf-skills-heading-numbered` | 8 | 8 | 0 | 0 | 0 | 0 |
| 42 | `pdf-skills-heading-letter-spaced` | 8 | 8 | 0 | 0 | 0 | 0 |
| 43 | `pdf-inline-skills-after-education` | 8 | 8 | 0 | 0 | 0 | 0 |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | 8 | 7 | 1 | 0 | 0 | 0 |
| 45 | `pdf-education-details` | 10 | 10 | 0 | 0 | 0 | 0 |
| 46 | `pdf-education-bulleted-list` | 10 | 10 | 0 | 0 | 0 | 0 |
| 47 | `pdf-profile-links` | 10 | 10 | 0 | 0 | 0 | 0 |
| 48 | `docx-profile-links` | 10 | 10 | 0 | 0 | 0 | 0 |
| 49 | `docx-word-list-with-blanks` | 8 | 8 | 0 | 0 | 0 | 0 |
| 50 | `pdf-single-column-middle-dot` | 8 | 0 | 1 | 7 | 0 | 0 |
| 51 | `docx-role-first-middle-dot` | 8 | 0 | 1 | 7 | 0 | 0 |
| 52 | `docx-role-first-middle-dot-no-blanks` | 8 | 0 | 1 | 7 | 0 | 0 |
| 53 | `docx-company-first-middle-dot` | 8 | 0 | 1 | 7 | 0 | 0 |
| 54 | `docx-dotted-tools-paragraph` | 8 | 8 | 0 | 0 | 0 | 0 |

One row per block that is not its own field on a promoted row.

| Case | Block | Traced by | Fate | Found in | Under the document's own heading | Every carried text in one entry |
|---|---|---|---|---|---|---|
| `pdf-interleaved-baseline-fusion` | Employment | Klarna AB | **InPreamble** | Preamble | — | — |
| `pdf-interleaved-baseline-fusion` | Employment | Volvo Cars | **InPreamble** | Preamble | — | — |
| `pdf-interleaved-baseline-fusion` | Employment | Västra Götalandsregionen | **InPreamble** | Preamble | — | — |
| `pdf-interleaved-baseline-fusion` | Employment | Consid AB | **InPreamble** | Preamble | — | — |
| `pdf-interleaved-baseline-fusion` | Employment | Sigma IT | **InPreamble** | Preamble | — | — |
| `pdf-zero-xgap-concat` | Employment | Klarna AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-zero-xgap-concat` | Employment | Volvo Cars | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-zero-xgap-concat` | Employment | Västra Götalandsregionen | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-zero-xgap-concat` | Employment | Consid AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-zero-xgap-concat` | Employment | Sigma IT | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-mixed-header-layouts-indented-list` | Employment | Consid AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Consid AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Consid AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-roleless-employer-line` | Employment | Klarna AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-degreeless-education-line` | Education | Exempelskolan AB | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `pdf-headingless` | Employment | Klarna AB | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Employment | Volvo Cars | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Employment | Västra Götalandsregionen | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Employment | Consid AB | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Employment | Sigma IT | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Education | Chalmers tekniska högskola | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Education | Göteborgs universitet | **InPreamble** | Preamble | — | — |
| `pdf-headingless` | Education | Hvitfeldtska gymnasiet | **InPreamble** | Preamble | — | — |
| `pdf-decorated-heading-glue` | Employment | Klarna AB | **InAnotherSection** | Summary | — | — |
| `pdf-decorated-heading-glue` | Employment | Volvo Cars | **InAnotherSection** | Summary | — | — |
| `pdf-decorated-heading-glue` | Employment | Västra Götalandsregionen | **InAnotherSection** | Summary | — | — |
| `pdf-decorated-heading-glue` | Employment | Consid AB | **InAnotherSection** | Summary | — | — |
| `pdf-decorated-heading-glue` | Employment | Sigma IT | **InAnotherSection** | Summary | — | — |
| `docx-company-first-header` | Employment | Volvo Cars | **InItsSectionNotAsItsField** | Experience | — | — |
| `docx-company-first-header` | Employment | Sigma IT | **InItsSectionNotAsItsField** | Experience | — | — |
| `docx-company-first-header` | Education | Hvitfeldtska gymnasiet | **InItsSectionNotAsItsField** | Education | — | — |
| `docx-irreducible-unattributed-experience` | UnattributedExperience | Frilansande systemutvecklare | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-undated-roleonly-entry-with-blanks` | UndatedRoleOnlyExperience | Frilansande fotograf | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-lone-unattributed-experience` | UnattributedExperience | Frilansande systemutvecklare | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-lone-degreeless-education-line` | Education | Exempelskolan AB | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Consid AB | **InItsSectionNotAsItsField** | Experience | — | — |
| `pdf-single-column-middle-dot` | Employment | Klarna AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-single-column-middle-dot` | Employment | Volvo Cars | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-single-column-middle-dot` | Employment | Västra Götalandsregionen | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-single-column-middle-dot` | Employment | Consid AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-single-column-middle-dot` | Employment | Sigma IT | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `pdf-single-column-middle-dot` | Education | Chalmers tekniska högskola | **InItsSectionNotAsItsField** | Education | — | — |
| `pdf-single-column-middle-dot` | Education | Göteborgs universitet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `pdf-single-column-middle-dot` | Education | Hvitfeldtska gymnasiet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-role-first-middle-dot` | Employment | Klarna AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot` | Employment | Volvo Cars | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot` | Employment | Västra Götalandsregionen | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot` | Employment | Consid AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot` | Employment | Sigma IT | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot` | Education | Chalmers tekniska högskola | **InItsSectionNotAsItsField** | Education | — | — |
| `docx-role-first-middle-dot` | Education | Göteborgs universitet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-role-first-middle-dot` | Education | Hvitfeldtska gymnasiet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Employment | Klarna AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Employment | Volvo Cars | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Employment | Västra Götalandsregionen | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Employment | Consid AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Employment | Sigma IT | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Education | Chalmers tekniska högskola | **InItsSectionNotAsItsField** | Education | — | — |
| `docx-role-first-middle-dot-no-blanks` | Education | Göteborgs universitet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-role-first-middle-dot-no-blanks` | Education | Hvitfeldtska gymnasiet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-company-first-middle-dot` | Employment | Klarna AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-company-first-middle-dot` | Employment | Volvo Cars | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-company-first-middle-dot` | Employment | Västra Götalandsregionen | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-company-first-middle-dot` | Employment | Consid AB | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-company-first-middle-dot` | Employment | Sigma IT | **DemotedToFreeSection** | ARBETSLIVSERFARENHET | yes | yes |
| `docx-company-first-middle-dot` | Education | Chalmers tekniska högskola | **InItsSectionNotAsItsField** | Education | — | — |
| `docx-company-first-middle-dot` | Education | Göteborgs universitet | **DemotedToFreeSection** | UTBILDNING | yes | yes |
| `docx-company-first-middle-dot` | Education | Hvitfeldtska gymnasiet | **DemotedToFreeSection** | UTBILDNING | yes | yes |

## 3. Marker trace

One row per authored employment and education. A count says five became one; this says
WHICH four vanished and where each was last seen.

**Read the two promoted columns together — the verdict is computed from BOTH, and until
#1060 β-1 only one of them was printed.** `Structural field` asks whether the marker IS a
promoted company or institution value; `In section span` asks whether it appears anywhere
inside the promoted section. **`structural = no` is necessary but NOT sufficient for
`RetainedButOrphaned`** — count the `no` cells and you will find rows carrying two other
verdicts: the row did not promote (`RetainedNotPromoted`), or the marker turned up in
another section (`AbsorbedIntoOtherSection`, and the `Found in other section` cell names
which). Within the rows that DO carry it, it covers two different things:

- both `no` **on a row that promoted** — the marker is genuinely GONE. This is the
  silent loss the corpus exists to expose. On a row that did NOT promote, both are
  `no` by construction and mean nothing: the verdict there is `RetainedNotPromoted`, or
  `CarriedInPreamble` when the `In parsed artifact` cell is also `no`.
- `structural no` + `span yes` — the marker is THERE but not as the field it names. Two
  measured causes: fused into another value (`pdf-zero-xgap-concat`, true in this file
  before β-1) and sitting in the other slot (`docx-company-first-header`, β-1).

Rows carrying identical cells with opposite verdicts were how the missing column showed
itself; this preamble used to state the first case as though it were the only one.

**And the column did NOT end that pattern — say so rather than imply it.** `Decide` reads
more inputs than this table renders: `promoted` and `promoteFaulted` are verdict inputs
too. So the signature `yes | yes | no | no | —` carries two verdicts IN THIS FILE —
`RetainedButOrphaned` where the CV promoted, `RetainedNotPromoted` where it did not — and
a THIRD the moment an arm faults (`PromoteFaulted`, which short-circuits before both).
No arm faults today, which is why you see two; the sentence says which file it is true of
rather than pretending the instrument cannot produce the third.
That collision is not the same defect as the one this column closed, and the difference
is the whole point: the structural half had NO published home, while promote/blocked is
published one table up, per case, in §2's fidelity verdict. Resolve it there.

| Case | Kind | Marker | In bytes | In parsed artifact | Structural field | In section span | Found in other section | Verdict |
|---|---|---|---|---|---|---|---|---|
| `pdf-sidebar-emitted-first` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-emitted-first` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-interleaved-baseline-fusion` | Employment | Klarna AB | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-interleaved-baseline-fusion` | Employment | Volvo Cars | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-interleaved-baseline-fusion` | Employment | Västra Götalandsregionen | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-interleaved-baseline-fusion` | Employment | Consid AB | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-interleaved-baseline-fusion` | Employment | Sigma IT | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-interleaved-baseline-fusion` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-interleaved-baseline-fusion` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-interleaved-baseline-fusion` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-zero-xgap-concat` | Employment | Klarna AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-zero-xgap-concat` | Employment | Volvo Cars | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-zero-xgap-concat` | Employment | Västra Götalandsregionen | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-zero-xgap-concat` | Employment | Consid AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-zero-xgap-concat` | Employment | Sigma IT | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-zero-xgap-concat` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-zero-xgap-concat` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-zero-xgap-concat` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-sv` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-spaced` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-intra-block-spaced-tight-list` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-sidebar-spaced` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Employment | Region Vastra Gotaland | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Employment | Consid AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-mixed-header-layouts-indented-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Education | Chalmers University of Technology | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Education | University of Gothenburg | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-indented-list` | Education | Hvitfeldtska Upper Secondary | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Region Vastra Gotaland | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Consid AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-mixed-header-layouts-glyph-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Education | Chalmers University of Technology | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Education | University of Gothenburg | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-glyph-list` | Education | Hvitfeldtska Upper Secondary | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Region Vastra Gotaland | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Consid AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-mixed-header-layouts-wrapped-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Education | Chalmers University of Technology | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Education | University of Gothenburg | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-wrapped-list` | Education | Hvitfeldtska Upper Secondary | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Employment | Klarna AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-roleless-employer-line` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-roleless-employer-line` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Education | Exempelskolan AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-degreeless-education-line` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-degreeless-education-line` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Employment | Region Vastra Gotaland | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Education | Chalmers University of Technology | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Education | University of Gothenburg | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-en` | Education | Hvitfeldtska Upper Secondary | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-nonsequential-decorative` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-headingless` | Employment | Klarna AB | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Employment | Volvo Cars | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Employment | Västra Götalandsregionen | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Employment | Consid AB | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Employment | Sigma IT | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Education | Chalmers tekniska högskola | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Education | Göteborgs universitet | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-headingless` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | — | **RetainedButOrphaned** |
| `pdf-unknown-heading-after-profile` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-unknown-heading-after-profile` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-known-heading-after-profile` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-decorated-heading-glue` | Employment | Klarna AB | yes | yes | no | no | Summary | **AbsorbedIntoOtherSection** |
| `pdf-decorated-heading-glue` | Employment | Volvo Cars | yes | yes | no | no | Summary | **AbsorbedIntoOtherSection** |
| `pdf-decorated-heading-glue` | Employment | Västra Götalandsregionen | yes | yes | no | no | Summary | **AbsorbedIntoOtherSection** |
| `pdf-decorated-heading-glue` | Employment | Consid AB | yes | yes | no | no | Summary | **AbsorbedIntoOtherSection** |
| `pdf-decorated-heading-glue` | Employment | Sigma IT | yes | yes | no | no | Summary | **AbsorbedIntoOtherSection** |
| `pdf-decorated-heading-glue` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-decorated-heading-glue` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-decorated-heading-glue` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-two-page-seam` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-pnr-bearing` | Employment | Klarna AB | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Employment | Volvo Cars | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Employment | Västra Götalandsregionen | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Employment | Consid AB | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Employment | Sigma IT | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Education | Chalmers tekniska högskola | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Education | Göteborgs universitet | yes | yes | no | no | — | **RetainedNotPromoted** |
| `pdf-pnr-bearing` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | — | **RetainedNotPromoted** |
| `docx-table-label-first-no-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-no-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-flat-label-first-no-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-table-label-first-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-role-first-no-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Employment | Volvo Cars | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-company-first-header` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Employment | Sigma IT | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-company-first-header` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-company-first-header` | Education | Hvitfeldtska gymnasiet | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-irreducible-unattributed-experience` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-irreducible-unattributed-experience` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-intro-above-entries-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-description-paragraph-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-undated-roleonly-entry-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-section-headings` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-slots` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-headings-emitted-after-body` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-lone-unattributed-experience` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-lone-unattributed-experience` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-lone-unattributed-experience` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-lone-degreeless-education-line` | Education | Exempelskolan AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-skills-heading-lexicon-v9` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-lexicon-v9` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-slash` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-marked` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-qualified` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-numbered` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-skills-heading-letter-spaced` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-inline-skills-after-education` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Region Vastra Gotaland | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Consid AB | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Education | Chalmers University of Technology | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Education | University of Gothenburg | yes | yes | yes | yes | — | **Survived** |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Education | Hvitfeldtska Upper Secondary | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-details` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-education-bulleted-list` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `pdf-profile-links` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-profile-links` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-word-list-with-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |
| `pdf-single-column-middle-dot` | Employment | Klarna AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Employment | Volvo Cars | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Employment | Västra Götalandsregionen | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Employment | Consid AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Employment | Sigma IT | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Education | Chalmers tekniska högskola | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `pdf-single-column-middle-dot` | Education | Göteborgs universitet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `pdf-single-column-middle-dot` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Employment | Klarna AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Employment | Volvo Cars | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Employment | Västra Götalandsregionen | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Employment | Consid AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Employment | Sigma IT | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Education | Chalmers tekniska högskola | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-role-first-middle-dot` | Education | Göteborgs universitet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Employment | Klarna AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Employment | Volvo Cars | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Employment | Västra Götalandsregionen | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Employment | Consid AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Employment | Sigma IT | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Education | Chalmers tekniska högskola | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-role-first-middle-dot-no-blanks` | Education | Göteborgs universitet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-role-first-middle-dot-no-blanks` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Employment | Klarna AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Employment | Volvo Cars | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Employment | Västra Götalandsregionen | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Employment | Consid AB | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Employment | Sigma IT | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Education | Chalmers tekniska högskola | yes | yes | no | yes | — | **RetainedButOrphaned** |
| `docx-company-first-middle-dot` | Education | Göteborgs universitet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-company-first-middle-dot` | Education | Hvitfeldtska gymnasiet | yes | yes | no | no | Custom | **AbsorbedIntoOtherSection** |
| `docx-dotted-tools-paragraph` | Employment | Klarna AB | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Employment | Volvo Cars | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Employment | Västra Götalandsregionen | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Employment | Consid AB | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Employment | Sigma IT | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Education | Chalmers tekniska högskola | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Education | Göteborgs universitet | yes | yes | yes | yes | — | **Survived** |
| `docx-dotted-tools-paragraph` | Education | Hvitfeldtska gymnasiet | yes | yes | yes | yes | — | **Survived** |

## 4. Extraction and form

| # | Case | Kind resolved | Status | Chars | Lines | BLANK LINES | Segment ran | Language | Headings | Preamble |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 2 | `pdf-interleaved-baseline-fusion` | yes | Extracted | 1269 | 28 | **0** | yes | Sv | 1 | 1055 chars |
| 3 | `pdf-zero-xgap-concat` | yes | Extracted | 844 | 22 | **0** | yes | Sv | 2 | null |
| 4 | `pdf-single-column-sv` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 5 | `pdf-single-column-spaced` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 6 | `pdf-single-column-intra-block-spaced` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | yes | Extracted | 1680 | 62 | **0** | yes | Sv | 5 | null |
| 8 | `pdf-sidebar-spaced` | yes | Extracted | 1653 | 59 | **0** | yes | Sv | 5 | null |
| 9 | `pdf-mixed-header-layouts-indented-list` | yes | Extracted | 1560 | 49 | **0** | yes | En | 5 | null |
| 10 | `pdf-mixed-header-layouts-glyph-list` | yes | Extracted | 1570 | 49 | **0** | yes | En | 5 | null |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | yes | Extracted | 2150 | 49 | **0** | yes | En | 5 | null |
| 12 | `pdf-roleless-employer-line` | yes | Extracted | 1511 | 48 | **0** | yes | Sv | 5 | null |
| 13 | `pdf-degreeless-education-line` | yes | Extracted | 1501 | 48 | **0** | yes | Sv | 5 | null |
| 14 | `pdf-single-column-en` | yes | Extracted | 1557 | 48 | **0** | yes | En | 5 | null |
| 15 | `pdf-nonsequential-decorative` | yes | Extracted | 1537 | 49 | **0** | yes | Sv | 5 | 7 chars |
| 16 | `pdf-headingless` | yes | Extracted | 1112 | 26 | **0** | yes | Sv | 0 | 1047 chars |
| 17 | `pdf-unknown-heading-after-profile` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 18 | `pdf-known-heading-after-profile` | yes | Extracted | 1521 | 48 | **0** | yes | Sv | 6 | null |
| 19 | `pdf-decorated-heading-glue` | yes | Extracted | 1225 | 40 | **0** | yes | Sv | 3 | null |
| 20 | `pdf-two-page-seam` | yes | Extracted | 1223 | 40 | **0** | yes | Sv | 4 | null |
| 21 | `pdf-pnr-bearing` | yes | Extracted | 1235 | 41 | **0** | yes | Sv | 4 | 11 chars |
| 22 | `docx-table-label-first-no-blanks` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 23 | `docx-flat-label-first-no-blanks` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 24 | `docx-table-label-first-with-blanks` | yes | Extracted | 1543 | 62 | **14** | yes | Sv | 5 | null |
| 25 | `docx-role-first-with-blanks` | yes | Extracted | 1543 | 62 | **14** | yes | Sv | 5 | null |
| 26 | `docx-role-first-no-blanks` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 27 | `docx-company-first-header` | yes | Extracted | 1543 | 62 | **14** | yes | Sv | 5 | null |
| 28 | `docx-irreducible-unattributed-experience` | yes | Extracted | 1653 | 66 | **15** | yes | Sv | 5 | null |
| 29 | `docx-intro-above-entries-with-blanks` | yes | Extracted | 1596 | 64 | **15** | yes | Sv | 6 | null |
| 30 | `docx-description-paragraph-with-blanks` | yes | Extracted | 1548 | 67 | **19** | yes | Sv | 5 | null |
| 31 | `docx-undated-roleonly-entry-with-blanks` | yes | Extracted | 1620 | 65 | **15** | yes | Sv | 5 | null |
| 32 | `pdf-inline-section-headings` | yes | Extracted | 1531 | 46 | **0** | yes | Sv | 5 | null |
| 33 | `pdf-single-column-slots` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 34 | `pdf-headings-emitted-after-body` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 35 | `docx-lone-unattributed-experience` | yes | Extracted | 1098 | 46 | **10** | yes | Sv | 5 | null |
| 36 | `pdf-lone-degreeless-education-line` | yes | Extracted | 1365 | 44 | **0** | yes | Sv | 5 | null |
| 37 | `pdf-skills-heading-lexicon-v9` | yes | Extracted | 1521 | 48 | **0** | yes | Sv | 5 | null |
| 38 | `pdf-skills-heading-slash` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 5 | null |
| 39 | `pdf-skills-heading-marked` | yes | Extracted | 1522 | 48 | **0** | yes | Sv | 5 | null |
| 40 | `pdf-skills-heading-qualified` | yes | Extracted | 1528 | 48 | **0** | yes | Sv | 5 | null |
| 41 | `pdf-skills-heading-numbered` | yes | Extracted | 1523 | 48 | **0** | yes | Sv | 5 | null |
| 42 | `pdf-skills-heading-letter-spaced` | yes | Extracted | 1530 | 48 | **0** | yes | Sv | 5 | null |
| 43 | `pdf-inline-skills-after-education` | yes | Extracted | 1536 | 41 | **0** | yes | Sv | 5 | null |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | yes | Extracted | 2150 | 49 | **0** | yes | En | 5 | null |
| 45 | `pdf-education-details` | yes | Extracted | 1611 | 50 | **0** | yes | Sv | 5 | null |
| 46 | `pdf-education-bulleted-list` | yes | Extracted | 1620 | 47 | **0** | yes | Sv | 5 | null |
| 47 | `pdf-profile-links` | yes | Extracted | 1597 | 47 | **0** | yes | Sv | 5 | null |
| 48 | `docx-profile-links` | yes | Extracted | 1611 | 61 | **14** | yes | Sv | 5 | null |
| 49 | `docx-word-list-with-blanks` | yes | Extracted | 1543 | 67 | **19** | yes | Sv | 5 | null |
| 50 | `pdf-single-column-middle-dot` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 6 | null |
| 51 | `docx-role-first-middle-dot` | yes | Extracted | 1543 | 62 | **14** | yes | Sv | 5 | null |
| 52 | `docx-role-first-middle-dot-no-blanks` | yes | Extracted | 1529 | 48 | **0** | yes | Sv | 6 | null |
| 53 | `docx-company-first-middle-dot` | yes | Extracted | 1543 | 62 | **14** | yes | Sv | 5 | null |
| 54 | `docx-dotted-tools-paragraph` | yes | Extracted | 1306 | 67 | **19** | yes | Sv | 5 | null |

### 4b. Product-side observables

Each row above pairs a byte proof (what the AUTHORED document is) with what the product
actually emitted. A byte proof alone restates the generator; an observable alone does not
say which shape produced it. The digest is a per-case value — two rows sharing one is a
reader's inference, never an emitted ratio.

| # | Case | Text digest | Fused period+role line | A line carries both columns | First extracted line |
|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | `F8D2FF82DFDE` | no | no | `Anna Andersson` |
| 2 | `pdf-interleaved-baseline-fusion` | `5921426B6D89` | no | yes | `Anna Andersson PROFIL` |
| 3 | `pdf-zero-xgap-concat` | `4729D90AC94E` | yes | no | `Anna Andersson` |
| 4 | `pdf-single-column-sv` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 5 | `pdf-single-column-spaced` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 6 | `pdf-single-column-intra-block-spaced` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | `F2BBB87DDE72` | no | no | `Anna Andersson` |
| 8 | `pdf-sidebar-spaced` | `F4AE38C36604` | no | no | `Anna Andersson` |
| 9 | `pdf-mixed-header-layouts-indented-list` | `CEDE35C240DB` | no | no | `Anna Andersson` |
| 10 | `pdf-mixed-header-layouts-glyph-list` | `A674DAA2D038` | no | no | `Anna Andersson` |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | `0386C5C58428` | no | no | `Anna Andersson` |
| 12 | `pdf-roleless-employer-line` | `AA5C7AC0D57B` | no | no | `Anna Andersson` |
| 13 | `pdf-degreeless-education-line` | `C5BC69DBBEF4` | no | no | `Anna Andersson` |
| 14 | `pdf-single-column-en` | `1EF60B042871` | no | no | `Anna Andersson` |
| 15 | `pdf-nonsequential-decorative` | `AC2A1CFAB32E` | no | no | `Anna Andersson` |
| 16 | `pdf-headingless` | `6AA911571D21` | no | no | `Anna Andersson` |
| 17 | `pdf-unknown-heading-after-profile` | `4BA9EB7A1A94` | no | no | `Anna Andersson` |
| 18 | `pdf-known-heading-after-profile` | `151E7C68EC39` | no | no | `Anna Andersson` |
| 19 | `pdf-decorated-heading-glue` | `E8752B1B7FE7` | no | no | `Anna Andersson` |
| 20 | `pdf-two-page-seam` | `58436A6451A4` | no | no | `Anna Andersson` |
| 21 | `pdf-pnr-bearing` | `EBB3668C7BA1` | no | no | `Anna Andersson` |
| 22 | `docx-table-label-first-no-blanks` | `1F86611223AB` | no | no | `Anna Andersson` |
| 23 | `docx-flat-label-first-no-blanks` | `1F86611223AB` | no | no | `Anna Andersson` |
| 24 | `docx-table-label-first-with-blanks` | `DCF6058705F8` | no | no | `Anna Andersson` |
| 25 | `docx-role-first-with-blanks` | `9858965A707E` | no | no | `Anna Andersson` |
| 26 | `docx-role-first-no-blanks` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 27 | `docx-company-first-header` | `6EDE5C6A4A3A` | no | no | `Anna Andersson` |
| 28 | `docx-irreducible-unattributed-experience` | `C6EF355B8C7E` | no | no | `Anna Andersson` |
| 29 | `docx-intro-above-entries-with-blanks` | `E0F68661CB1B` | no | no | `Anna Andersson` |
| 30 | `docx-description-paragraph-with-blanks` | `E32E8CD566A5` | no | no | `Anna Andersson` |
| 31 | `docx-undated-roleonly-entry-with-blanks` | `B7F4122B532D` | no | no | `Anna Andersson` |
| 32 | `pdf-inline-section-headings` | `6B3D2D243C88` | no | no | `Anna Andersson` |
| 33 | `pdf-single-column-slots` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 34 | `pdf-headings-emitted-after-body` | `05CD8018BF8A` | no | no | `Anna Andersson` |
| 35 | `docx-lone-unattributed-experience` | `FF44F0F1B724` | no | no | `Anna Andersson` |
| 36 | `pdf-lone-degreeless-education-line` | `F5E2123556B9` | no | no | `Anna Andersson` |
| 37 | `pdf-skills-heading-lexicon-v9` | `D783A6016B12` | no | no | `Anna Andersson` |
| 38 | `pdf-skills-heading-slash` | `DF500A47E552` | no | no | `Anna Andersson` |
| 39 | `pdf-skills-heading-marked` | `BF97A4BDCA49` | no | no | `Anna Andersson` |
| 40 | `pdf-skills-heading-qualified` | `65FEA830B279` | no | no | `Anna Andersson` |
| 41 | `pdf-skills-heading-numbered` | `259B861B8085` | no | no | `Anna Andersson` |
| 42 | `pdf-skills-heading-letter-spaced` | `913C53A56DAE` | no | no | `Anna Andersson` |
| 43 | `pdf-inline-skills-after-education` | `96FB188CF2AC` | no | no | `Anna Andersson` |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | `6CE9E6EA102C` | no | no | `Anna Andersson` |
| 45 | `pdf-education-details` | `038A90833F29` | no | no | `Anna Andersson` |
| 46 | `pdf-education-bulleted-list` | `0671B07012D9` | no | no | `Anna Andersson` |
| 47 | `pdf-profile-links` | `B73A141B0112` | no | no | `Anna Andersson` |
| 48 | `docx-profile-links` | `E87F8AFD1A1F` | no | no | `Anna Andersson` |
| 49 | `docx-word-list-with-blanks` | `1E703110E5A6` | no | no | `Anna Andersson` |
| 50 | `pdf-single-column-middle-dot` | `DB615C14E283` | no | no | `Anna Andersson` |
| 51 | `docx-role-first-middle-dot` | `C3A69D347177` | no | no | `Anna Andersson` |
| 52 | `docx-role-first-middle-dot-no-blanks` | `DB615C14E283` | no | no | `Anna Andersson` |
| 53 | `docx-company-first-middle-dot` | `7BD29F69CA6C` | no | no | `Anna Andersson` |
| 54 | `docx-dotted-tools-paragraph` | `A8AB668FFE90` | no | no | `Anna Andersson` |

**Twin comparisons** — the only honest sentence this corpus can emit about tables. The
DOCX extractor has no `w:tbl`/`w:tr`/`w:tc` handling, so a
table and a flat paragraph sequence in the same order should produce identical text. An
ordering assertion would restate our own writer; equal digests are a fact about the
extractor.

- `pdf-single-column-spaced` vs `pdf-single-column-sv` — digests **EQUAL** (`05CD8018BF8A` / `05CD8018BF8A`)
- `pdf-single-column-intra-block-spaced` vs `pdf-single-column-spaced` — digests **EQUAL** (`05CD8018BF8A` / `05CD8018BF8A`)
- `pdf-single-column-intra-block-spaced-tight-list` vs `pdf-single-column-intra-block-spaced` — digests differ (`F2BBB87DDE72` / `05CD8018BF8A`)
- `pdf-sidebar-spaced` vs `pdf-sidebar-emitted-first` — digests differ (`F4AE38C36604` / `F8D2FF82DFDE`)
- `pdf-mixed-header-layouts-glyph-list` vs `pdf-mixed-header-layouts-indented-list` — digests differ (`A674DAA2D038` / `CEDE35C240DB`)
- `pdf-mixed-header-layouts-wrapped-list` vs `pdf-mixed-header-layouts-indented-list` — digests differ (`0386C5C58428` / `CEDE35C240DB`)
- `pdf-roleless-employer-line` vs `pdf-single-column-sv` — digests differ (`AA5C7AC0D57B` / `05CD8018BF8A`)
- `pdf-degreeless-education-line` vs `pdf-single-column-sv` — digests differ (`C5BC69DBBEF4` / `05CD8018BF8A`)
- `pdf-known-heading-after-profile` vs `pdf-unknown-heading-after-profile` — digests differ (`151E7C68EC39` / `4BA9EB7A1A94`)
- `docx-flat-label-first-no-blanks` vs `docx-table-label-first-no-blanks` — digests **EQUAL** (`1F86611223AB` / `1F86611223AB`)
- `docx-table-label-first-with-blanks` vs `docx-table-label-first-no-blanks` — digests differ (`DCF6058705F8` / `1F86611223AB`)
- `docx-role-first-with-blanks` vs `docx-table-label-first-with-blanks` — digests differ (`9858965A707E` / `DCF6058705F8`)
- `docx-role-first-no-blanks` vs `docx-role-first-with-blanks` — digests differ (`05CD8018BF8A` / `9858965A707E`)
- `docx-company-first-header` vs `docx-table-label-first-with-blanks` — digests differ (`6EDE5C6A4A3A` / `DCF6058705F8`)
- `docx-irreducible-unattributed-experience` vs `docx-role-first-with-blanks` — digests differ (`C6EF355B8C7E` / `9858965A707E`)
- `docx-intro-above-entries-with-blanks` vs `docx-role-first-with-blanks` — digests differ (`E0F68661CB1B` / `9858965A707E`)
- `docx-description-paragraph-with-blanks` vs `docx-role-first-with-blanks` — digests differ (`E32E8CD566A5` / `9858965A707E`)
- `docx-undated-roleonly-entry-with-blanks` vs `docx-role-first-with-blanks` — digests differ (`B7F4122B532D` / `9858965A707E`)
- `pdf-inline-section-headings` vs `pdf-single-column-sv` — digests differ (`6B3D2D243C88` / `05CD8018BF8A`)
- `pdf-headings-emitted-after-body` vs `pdf-single-column-slots` — digests **EQUAL** (`05CD8018BF8A` / `05CD8018BF8A`)
- `docx-lone-unattributed-experience` vs `docx-irreducible-unattributed-experience` — digests differ (`FF44F0F1B724` / `C6EF355B8C7E`)
- `pdf-lone-degreeless-education-line` vs `pdf-degreeless-education-line` — digests differ (`F5E2123556B9` / `C5BC69DBBEF4`)
- `pdf-skills-heading-lexicon-v9` vs `pdf-single-column-sv` — digests differ (`D783A6016B12` / `05CD8018BF8A`)
- `pdf-skills-heading-slash` vs `pdf-single-column-sv` — digests differ (`DF500A47E552` / `05CD8018BF8A`)
- `pdf-skills-heading-marked` vs `pdf-single-column-sv` — digests differ (`BF97A4BDCA49` / `05CD8018BF8A`)
- `pdf-skills-heading-qualified` vs `pdf-single-column-sv` — digests differ (`65FEA830B279` / `05CD8018BF8A`)
- `pdf-skills-heading-numbered` vs `pdf-single-column-sv` — digests differ (`259B861B8085` / `05CD8018BF8A`)
- `pdf-skills-heading-letter-spaced` vs `pdf-single-column-sv` — digests differ (`913C53A56DAE` / `05CD8018BF8A`)
- `pdf-inline-skills-after-education` vs `pdf-single-column-sv` — digests differ (`96FB188CF2AC` / `05CD8018BF8A`)
- `pdf-education-details` vs `pdf-single-column-sv` — digests differ (`038A90833F29` / `05CD8018BF8A`)
- `pdf-education-bulleted-list` vs `pdf-education-details` — digests differ (`0671B07012D9` / `038A90833F29`)
- `pdf-profile-links` vs `pdf-single-column-sv` — digests differ (`B73A141B0112` / `05CD8018BF8A`)
- `docx-profile-links` vs `docx-role-first-with-blanks` — digests differ (`E87F8AFD1A1F` / `9858965A707E`)
- `pdf-single-column-middle-dot` vs `pdf-single-column-sv` — digests differ (`DB615C14E283` / `05CD8018BF8A`)
- `docx-role-first-middle-dot` vs `docx-role-first-with-blanks` — digests differ (`C3A69D347177` / `9858965A707E`)
- `docx-role-first-middle-dot-no-blanks` vs `docx-role-first-no-blanks` — digests differ (`DB615C14E283` / `05CD8018BF8A`)
- `docx-company-first-middle-dot` vs `docx-company-first-header` — digests differ (`7BD29F69CA6C` / `6EDE5C6A4A3A`)
- `docx-dotted-tools-paragraph` vs `docx-description-paragraph-with-blanks` — digests differ (`A8AB668FFE90` / `E32E8CD566A5`)

## 5. Gate ladder

No predicate expression is re-typed anywhere in this corpus; the states are derived from
what the real handler returned. **THREE** predicates collapse onto one
`PersonnummerPresent` token. Two are settled by their own POSITIVE discriminator — the
aggregate's own flag for the parse rung, the two PUBLIC calls the handler makes for the
label rung. The DQ6 guard has no public discriminator, so a DQ6 block is reported as
`unresolved` rather than attributed to that rung by remainder.

Earlier revisions said these were resolved "by ELIMINATION — whatever remains IS the DQ6
guard, there is no fourth site". That reasoning was sound only while the site list was
known complete, and PR C is the measured proof that such knowledge expires. Nothing is
inferred from a remainder now; what falls past both guards is reported as `unresolved`.

A gate cell renders one of six words. `passed` and `**BLOCKED**` say what they say; the
FOUR below are the confusable ones, and conflating two of them is what this section was
corrected for (2026-07-28):

- `not evaluated` — an earlier GATE stopped control, so this rung was never asked.
- `no verdict` — the handler returned a genuine FAULT, so no gate decided anything.
- `unresolved` — THE INSTRUMENT has no arm for the block the handler returned. It is an
  integrity failure, listed in §0 and red in the suite, never a statement about the
  product.
- `—` — no ladder exists at all: the case CRASHED before any gate was reached, so there is
  nothing for the rungs to report. §0 names it. Distinct from `no verdict`, which is a
  statement about the handler; here the handler was never asked.

`Domain code` is the constraint `Resume.CreateFromParsed` refused on, carried verbatim
out of the buildability rung and read off the handler's own `BlockDetail` log property
(#1060 D3(β) PR 2). It is what makes `**BLOCKED**` on that rung legible: the token
`IncompleteContent` covers every code `Resume.CreateFromParsed` can return, and they do
not share a fix. Since #1060 D3(β-2) the file that DECLARES the code answers which fix:
the per-entry constraints on a work-experience or education entry are declared by
`ResumeEntryBuildability`, so a caller can ask about ONE entry and act on the answer, and
since #2357 the automatic save does: it keeps such an entry word for word in a free section
under its own heading, and §2b shows where. Such a code therefore reaches this column only for
an entry that could not move: a line or a heading longer than a free section holds, or one of 100
entries of a kind with none that can be built. No arm authors one. The rest are
declared by `Resume.ValidateContent` and by `CreateFromParsed`'s own preconditions, and a
whole-document refusal (`Resume.SummaryTooLong`) has no entry to set aside — a design
that assumed the first would spend a Domain refactor against a failure it cannot touch.

Read `—` in that column as **"no Domain refusal produced a code on this row"**, never
as "no constraint failed": a personnummer block and a promote both print it, and
neither asked the Domain the question. A row whose code could not be READ prints
`INSTRUMENT: unreadable` instead and is named in §0 — the two are never one em-dash.

| # | Case | G1 pnr(parse) (pnr on parse) | G2 confidence (confidence) | G2b pnr(label) (pnr in label) | G3a pnr(DQ6) (pnr DQ6) | G3b buildability (buildability) | FIRST BLOCK | Domain code | Promote fault | Promoted |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `pdf-sidebar-emitted-first` | passed | passed | passed | passed | passed | — | — | — | yes |
| 2 | `pdf-interleaved-baseline-fusion` | passed | passed | passed | passed | passed | — | — | — | yes |
| 3 | `pdf-zero-xgap-concat` | passed | passed | passed | passed | passed | — | — | — | yes |
| 4 | `pdf-single-column-sv` | passed | passed | passed | passed | passed | — | — | — | yes |
| 5 | `pdf-single-column-spaced` | passed | passed | passed | passed | passed | — | — | — | yes |
| 6 | `pdf-single-column-intra-block-spaced` | passed | passed | passed | passed | passed | — | — | — | yes |
| 7 | `pdf-single-column-intra-block-spaced-tight-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 8 | `pdf-sidebar-spaced` | passed | passed | passed | passed | passed | — | — | — | yes |
| 9 | `pdf-mixed-header-layouts-indented-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 10 | `pdf-mixed-header-layouts-glyph-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 11 | `pdf-mixed-header-layouts-wrapped-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 12 | `pdf-roleless-employer-line` | passed | passed | passed | passed | passed | — | — | — | yes |
| 13 | `pdf-degreeless-education-line` | passed | passed | passed | passed | passed | — | — | — | yes |
| 14 | `pdf-single-column-en` | passed | passed | passed | passed | passed | — | — | — | yes |
| 15 | `pdf-nonsequential-decorative` | passed | passed | passed | passed | passed | — | — | — | yes |
| 16 | `pdf-headingless` | passed | passed | passed | passed | passed | — | — | — | yes |
| 17 | `pdf-unknown-heading-after-profile` | passed | passed | passed | passed | passed | — | — | — | yes |
| 18 | `pdf-known-heading-after-profile` | passed | passed | passed | passed | passed | — | — | — | yes |
| 19 | `pdf-decorated-heading-glue` | passed | passed | passed | passed | passed | — | — | — | yes |
| 20 | `pdf-two-page-seam` | passed | passed | passed | passed | passed | — | — | — | yes |
| 21 | `pdf-pnr-bearing` | **BLOCKED** | not evaluated | not evaluated | not evaluated | not evaluated | PersonnummerPresent | — | — | no |
| 22 | `docx-table-label-first-no-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 23 | `docx-flat-label-first-no-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 24 | `docx-table-label-first-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 25 | `docx-role-first-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 26 | `docx-role-first-no-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 27 | `docx-company-first-header` | passed | passed | passed | passed | passed | — | — | — | yes |
| 28 | `docx-irreducible-unattributed-experience` | passed | passed | passed | passed | passed | — | — | — | yes |
| 29 | `docx-intro-above-entries-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 30 | `docx-description-paragraph-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 31 | `docx-undated-roleonly-entry-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 32 | `pdf-inline-section-headings` | passed | passed | passed | passed | passed | — | — | — | yes |
| 33 | `pdf-single-column-slots` | passed | passed | passed | passed | passed | — | — | — | yes |
| 34 | `pdf-headings-emitted-after-body` | passed | passed | passed | passed | passed | — | — | — | yes |
| 35 | `docx-lone-unattributed-experience` | passed | passed | passed | passed | passed | — | — | — | yes |
| 36 | `pdf-lone-degreeless-education-line` | passed | passed | passed | passed | passed | — | — | — | yes |
| 37 | `pdf-skills-heading-lexicon-v9` | passed | passed | passed | passed | passed | — | — | — | yes |
| 38 | `pdf-skills-heading-slash` | passed | passed | passed | passed | passed | — | — | — | yes |
| 39 | `pdf-skills-heading-marked` | passed | passed | passed | passed | passed | — | — | — | yes |
| 40 | `pdf-skills-heading-qualified` | passed | passed | passed | passed | passed | — | — | — | yes |
| 41 | `pdf-skills-heading-numbered` | passed | passed | passed | passed | passed | — | — | — | yes |
| 42 | `pdf-skills-heading-letter-spaced` | passed | passed | passed | passed | passed | — | — | — | yes |
| 43 | `pdf-inline-skills-after-education` | passed | passed | passed | passed | passed | — | — | — | yes |
| 44 | `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 45 | `pdf-education-details` | passed | passed | passed | passed | passed | — | — | — | yes |
| 46 | `pdf-education-bulleted-list` | passed | passed | passed | passed | passed | — | — | — | yes |
| 47 | `pdf-profile-links` | passed | passed | passed | passed | passed | — | — | — | yes |
| 48 | `docx-profile-links` | passed | passed | passed | passed | passed | — | — | — | yes |
| 49 | `docx-word-list-with-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 50 | `pdf-single-column-middle-dot` | passed | passed | passed | passed | passed | — | — | — | yes |
| 51 | `docx-role-first-middle-dot` | passed | passed | passed | passed | passed | — | — | — | yes |
| 52 | `docx-role-first-middle-dot-no-blanks` | passed | passed | passed | passed | passed | — | — | — | yes |
| 53 | `docx-company-first-middle-dot` | passed | passed | passed | passed | passed | — | — | — | yes |
| 54 | `docx-dotted-tools-paragraph` | passed | passed | passed | passed | passed | — | — | — | yes |

**Observed Domain state** (this is aggregate state, NOT a gate verdict). The personnummer
column prints the AUTHORED declaration and the OBSERVED aggregate flag side by side: if
extraction ever loses an authored personnummer, that divergence is itself the finding, and
a column printing only the declaration would hide it behind the very content loss this
corpus measures. The value itself is never printed.

| Case | Confidence overall | Preamble on parse | Preamble ON THE PROMOTED CV | pnr authored | pnr OBSERVED on parse |
|---|---|---|---|---|---|
| `pdf-sidebar-emitted-first` | Confident | no | no | none | no |
| `pdf-interleaved-baseline-fusion` | Confident | yes | yes | none | no |
| `pdf-zero-xgap-concat` | Confident | no | no | none | no |
| `pdf-single-column-sv` | Confident | no | no | none | no |
| `pdf-single-column-spaced` | Confident | no | no | none | no |
| `pdf-single-column-intra-block-spaced` | Confident | no | no | none | no |
| `pdf-single-column-intra-block-spaced-tight-list` | Confident | no | no | none | no |
| `pdf-sidebar-spaced` | Confident | no | no | none | no |
| `pdf-mixed-header-layouts-indented-list` | Confident | no | no | none | no |
| `pdf-mixed-header-layouts-glyph-list` | Confident | no | no | none | no |
| `pdf-mixed-header-layouts-wrapped-list` | Confident | no | no | none | no |
| `pdf-roleless-employer-line` | Confident | no | no | none | no |
| `pdf-degreeless-education-line` | Confident | no | no | none | no |
| `pdf-single-column-en` | Confident | no | no | none | no |
| `pdf-nonsequential-decorative` | Confident | yes | yes | none | no |
| `pdf-headingless` | Degraded | yes | yes | none | no |
| `pdf-unknown-heading-after-profile` | Confident | no | no | none | no |
| `pdf-known-heading-after-profile` | Confident | no | no | none | no |
| `pdf-decorated-heading-glue` | Confident | no | no | none | no |
| `pdf-two-page-seam` | Confident | no | no | none | no |
| `pdf-pnr-bearing` | Confident | yes | — | body (synthetic, not printed) | yes |
| `docx-table-label-first-no-blanks` | Confident | no | no | none | no |
| `docx-flat-label-first-no-blanks` | Confident | no | no | none | no |
| `docx-table-label-first-with-blanks` | Confident | no | no | none | no |
| `docx-role-first-with-blanks` | Confident | no | no | none | no |
| `docx-role-first-no-blanks` | Confident | no | no | none | no |
| `docx-company-first-header` | Confident | no | no | none | no |
| `docx-irreducible-unattributed-experience` | Confident | no | no | none | no |
| `docx-intro-above-entries-with-blanks` | Confident | no | no | none | no |
| `docx-description-paragraph-with-blanks` | Confident | no | no | none | no |
| `docx-undated-roleonly-entry-with-blanks` | Confident | no | no | none | no |
| `pdf-inline-section-headings` | Confident | no | no | none | no |
| `pdf-single-column-slots` | Confident | no | no | none | no |
| `pdf-headings-emitted-after-body` | Confident | no | no | none | no |
| `docx-lone-unattributed-experience` | Confident | no | no | none | no |
| `pdf-lone-degreeless-education-line` | Confident | no | no | none | no |
| `pdf-skills-heading-lexicon-v9` | Confident | no | no | none | no |
| `pdf-skills-heading-slash` | Confident | no | no | none | no |
| `pdf-skills-heading-marked` | Confident | no | no | none | no |
| `pdf-skills-heading-qualified` | Confident | no | no | none | no |
| `pdf-skills-heading-numbered` | Confident | no | no | none | no |
| `pdf-skills-heading-letter-spaced` | Confident | no | no | none | no |
| `pdf-inline-skills-after-education` | Confident | no | no | none | no |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Confident | no | no | none | no |
| `pdf-education-details` | Confident | no | no | none | no |
| `pdf-education-bulleted-list` | Confident | no | no | none | no |
| `pdf-profile-links` | Confident | no | no | none | no |
| `docx-profile-links` | Confident | no | no | none | no |
| `docx-word-list-with-blanks` | Confident | no | no | none | no |
| `pdf-single-column-middle-dot` | Confident | no | no | none | no |
| `docx-role-first-middle-dot` | Confident | no | no | none | no |
| `docx-role-first-middle-dot-no-blanks` | Confident | no | no | none | no |
| `docx-company-first-middle-dot` | Confident | no | no | none | no |
| `docx-dotted-tools-paragraph` | Confident | no | no | none | no |

## 6. Section confidence, verbatim

The segmenter's own evidence strings, quoted exactly and never paraphrased, with the
authored ground truth beside them. `Confident — heading matched, 1 entries` next to
`ground truth: 5 employments` IS the finding.

**`pdf-sidebar-emitted-first`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 2 entries`

**`pdf-interleaved-baseline-fusion`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: NotFound — no heading detected; 21 unclassified line(s) carried from above the first heading`
- `Experience: NotFound — no heading detected`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: NotFound — no heading detected`
- `Languages: NotFound — no heading detected`

**`pdf-zero-xgap-concat`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: NotFound — no heading detected; text dropped from 1 line(s) as contact-block material`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 1 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: NotFound — no heading detected`
- `Languages: NotFound — no heading detected`

**`pdf-single-column-sv`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-spaced`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-intra-block-spaced`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-intra-block-spaced-tight-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 21 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-sidebar-spaced`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 14 entries`
- `Languages: Confident — heading 'språk' matched; 10 entries`

**`pdf-mixed-header-layouts-indented-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'summary' matched; summary text present`
- `Experience: Confident — heading 'experience' matched; 5 entries`
- `Education: Confident — heading 'education' matched; 3 entries`
- `Skills: Confident — heading 'skills' matched; 7 entries`
- `Languages: Confident — heading 'languages' matched; 8 entries`

**`pdf-mixed-header-layouts-glyph-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'summary' matched; summary text present`
- `Experience: Confident — heading 'experience' matched; 5 entries`
- `Education: Confident — heading 'education' matched; 3 entries`
- `Skills: Confident — heading 'skills' matched; 7 entries`
- `Languages: Confident — heading 'languages' matched; 8 entries`

**`pdf-mixed-header-layouts-wrapped-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'summary' matched; summary text present`
- `Experience: Confident — heading 'experience' matched; 5 entries`
- `Education: Confident — heading 'education' matched; 3 entries`
- `Skills: Confident — heading 'skills' matched; 7 entries`
- `Languages: Confident — heading 'languages' matched; 8 entries`

**`pdf-roleless-employer-line`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-degreeless-education-line`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-en`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'summary' matched; summary text present`
- `Experience: Confident — heading 'experience' matched; 5 entries`
- `Education: Confident — heading 'education' matched; 3 entries`
- `Skills: Confident — heading 'skills' matched; 7 entries`
- `Languages: Confident — heading 'languages' matched; 8 entries`

**`pdf-nonsequential-decorative`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-headingless`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: NotFound — no heading detected; 22 unclassified line(s) carried from above the first heading; text dropped from 1 line(s) as contact-block material`
- `Experience: NotFound — no heading detected`
- `Education: NotFound — no heading detected`
- `Skills: NotFound — no heading detected`
- `Languages: NotFound — no heading detected`

**`pdf-unknown-heading-after-profile`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 2 entries`

**`pdf-known-heading-after-profile`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 2 entries`

**`pdf-decorated-heading-glue`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: NotFound — no heading detected`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: NotFound — no heading detected`

**`pdf-two-page-seam`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: NotFound — no heading detected`

**`pdf-pnr-bearing`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: NotFound — no heading detected`

**`docx-table-label-first-no-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-flat-label-first-no-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-table-label-first-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-role-first-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-role-first-no-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-company-first-header`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-irreducible-unattributed-experience`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 6 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-intro-above-entries-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-description-paragraph-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-undated-roleonly-entry-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 6 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-inline-section-headings`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-slots`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-headings-emitted-after-body`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-lone-unattributed-experience`** — ground truth: 0 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 1 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-lone-degreeless-education-line`** — ground truth: 5 employments, 1 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 1 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-lexicon-v9`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'it-kunskaper' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-slash`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-marked`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-qualified`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-numbered`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-skills-heading-letter-spaced`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-inline-skills-after-education`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-mixed-header-layouts-drawn-marker-wrapped-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'summary' matched; summary text present`
- `Experience: Confident — heading 'experience' matched; 5 entries`
- `Education: Confident — heading 'education' matched; 3 entries`
- `Skills: Confident — heading 'skills' matched; 7 entries`
- `Languages: Confident — heading 'languages' matched; 8 entries`

**`pdf-education-details`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-education-bulleted-list`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-profile-links`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-profile-links`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-word-list-with-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`pdf-single-column-middle-dot`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 1 entries`
- `Education: Confident — heading 'utbildning' matched; 1 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-role-first-middle-dot`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-role-first-middle-dot-no-blanks`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 1 entries`
- `Education: Confident — heading 'utbildning' matched; 1 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-company-first-middle-dot`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 5 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

**`docx-dotted-tools-paragraph`** — ground truth: 5 employments, 3 educations

- `Contact: Confident — name extracted; email extracted; phone extracted`
- `Profile: Confident — heading 'profil' matched; summary text present`
- `Experience: Confident — heading 'arbetslivserfarenhet' matched; 10 entries`
- `Education: Confident — heading 'utbildning' matched; 3 entries`
- `Skills: Confident — heading 'tekniska kompetenser' matched; 7 entries`
- `Languages: Confident — heading 'språk' matched; 8 entries`

## 7. Cross-section contamination

An authored string turning up in a section that is not its declared home. Measured as
membership of the corpus's own declarations, never by re-typing what counts as a language,
and only against the project heading the case ACTUALLY rendered. This SURVIVES the
blank-line fix — it is present in the correct-count control arm — so a reader must not
read a zero content-loss delta as "clean".

Precision limit, stated: an entry that is a proper fragment of an authored project line is
reported AS a fragment (the list parser atomises prose on commas). An entry that is neither
an authored line nor a fragment of one is invisible here — this sweep can under-report, and
it never over-reports.

| Case | Receiving section ← foreign string |
|---|---|
| `pdf-sidebar-emitted-first` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-sv` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-sv` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-sv` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-sv` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-sv` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-sv` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-sv` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-spaced` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-spaced` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-spaced` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-spaced` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-spaced` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-spaced` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-spaced` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced-tight-list` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-intra-block-spaced-tight-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-sidebar-spaced` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-sidebar-spaced` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-sidebar-spaced` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-sidebar-spaced` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-sidebar-spaced` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-sidebar-spaced` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-sidebar-spaced` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-sidebar-spaced` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'SELECTED PROJECTS (SHORTLIST)' (declared home: projects) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'Jobbliggaren - a deterministic CV reviewer i…' (declared home: projects) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'Kartkollen - open data on municipal decision…' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'built on PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'Turlistan - a public transport journey plann…' (declared home: projects) |
| `pdf-mixed-header-layouts-indented-list` | Languages ← 'Bokhyllan - a catalogue service for public l…' (declared home: projects) |
| `pdf-mixed-header-layouts-indented-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - a deterministic CV reviewer i…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'SELECTED PROJECTS (SHORTLIST)' (declared home: projects) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'Jobbliggaren - a deterministic CV reviewer i…' (declared home: projects) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'Kartkollen - open data on municipal decision…' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'built on PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'Turlistan - a public transport journey plann…' (declared home: projects) |
| `pdf-mixed-header-layouts-glyph-list` | Languages ← 'Bokhyllan - a catalogue service for public l…' (declared home: projects) |
| `pdf-mixed-header-layouts-glyph-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - a deterministic CV reviewer i…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'SELECTED PROJECTS (SHORTLIST)' (declared home: projects) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'Jobbliggaren - a deterministic CV reviewer i…' (declared home: projects) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'Kartkollen - open data on municipal decision…' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'built on PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'Turlistan - a public transport journey plann…' (declared home: projects) |
| `pdf-mixed-header-layouts-wrapped-list` | Languages ← 'Bokhyllan - a catalogue service for public l…' (declared home: projects) |
| `pdf-mixed-header-layouts-wrapped-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - a deterministic CV reviewer i…' (the list parser atomised it) |
| `pdf-roleless-employer-line` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-roleless-employer-line` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-roleless-employer-line` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-roleless-employer-line` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-roleless-employer-line` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-roleless-employer-line` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-roleless-employer-line` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-degreeless-education-line` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-degreeless-education-line` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-degreeless-education-line` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-degreeless-education-line` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-degreeless-education-line` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-degreeless-education-line` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-degreeless-education-line` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-en` | Languages ← 'SELECTED PROJECTS (SHORTLIST)' (declared home: projects) |
| `pdf-single-column-en` | Languages ← 'Jobbliggaren - a deterministic CV reviewer i…' (declared home: projects) |
| `pdf-single-column-en` | Languages ← 'Kartkollen - open data on municipal decision…' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-single-column-en` | Languages ← 'built on PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-single-column-en` | Languages ← 'Turlistan - a public transport journey plann…' (declared home: projects) |
| `pdf-single-column-en` | Languages ← 'Bokhyllan - a catalogue service for public l…' (declared home: projects) |
| `pdf-single-column-en` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - a deterministic CV reviewer i…' (the list parser atomised it) |
| `pdf-nonsequential-decorative` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-nonsequential-decorative` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-nonsequential-decorative` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-nonsequential-decorative` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-nonsequential-decorative` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-nonsequential-decorative` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-nonsequential-decorative` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-unknown-heading-after-profile` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-known-heading-after-profile` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-decorated-heading-glue` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-two-page-seam` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-pnr-bearing` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-table-label-first-no-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-table-label-first-no-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-table-label-first-no-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-table-label-first-no-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-table-label-first-no-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-table-label-first-no-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-table-label-first-no-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-flat-label-first-no-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-flat-label-first-no-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-flat-label-first-no-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-flat-label-first-no-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-flat-label-first-no-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-flat-label-first-no-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-flat-label-first-no-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-table-label-first-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-table-label-first-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-table-label-first-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-table-label-first-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-table-label-first-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-table-label-first-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-table-label-first-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-role-first-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-role-first-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-role-first-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-role-first-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-role-first-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-role-first-no-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-role-first-no-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-role-first-no-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-no-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-no-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-role-first-no-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-role-first-no-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-company-first-header` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-company-first-header` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-company-first-header` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-company-first-header` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-company-first-header` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-company-first-header` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-company-first-header` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-irreducible-unattributed-experience` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-irreducible-unattributed-experience` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-irreducible-unattributed-experience` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-irreducible-unattributed-experience` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-irreducible-unattributed-experience` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-irreducible-unattributed-experience` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-irreducible-unattributed-experience` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-intro-above-entries-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-intro-above-entries-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-description-paragraph-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-description-paragraph-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-description-paragraph-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-description-paragraph-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-description-paragraph-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-description-paragraph-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-description-paragraph-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-undated-roleonly-entry-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-undated-roleonly-entry-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-inline-section-headings` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-inline-section-headings` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-inline-section-headings` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-inline-section-headings` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-inline-section-headings` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-inline-section-headings` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-inline-section-headings` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-slots` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-slots` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-slots` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-slots` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-slots` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-slots` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-slots` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-headings-emitted-after-body` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-headings-emitted-after-body` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-headings-emitted-after-body` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-headings-emitted-after-body` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-headings-emitted-after-body` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-headings-emitted-after-body` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-headings-emitted-after-body` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-lone-unattributed-experience` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-lone-unattributed-experience` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-lone-unattributed-experience` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-lone-unattributed-experience` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-lone-unattributed-experience` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-lone-unattributed-experience` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-lone-unattributed-experience` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-lone-degreeless-education-line` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-lone-degreeless-education-line` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-lone-degreeless-education-line` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-lone-degreeless-education-line` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-lone-degreeless-education-line` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-lone-degreeless-education-line` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-lone-degreeless-education-line` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-lexicon-v9` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-lexicon-v9` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-slash` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-slash` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-slash` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-slash` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-slash` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-slash` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-slash` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-marked` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-marked` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-marked` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-marked` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-marked` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-marked` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-marked` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-qualified` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-qualified` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-qualified` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-qualified` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-qualified` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-qualified` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-qualified` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-numbered` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-numbered` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-numbered` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-numbered` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-numbered` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-numbered` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-numbered` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-skills-heading-letter-spaced` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-skills-heading-letter-spaced` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-inline-skills-after-education` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-inline-skills-after-education` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-inline-skills-after-education` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-inline-skills-after-education` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-inline-skills-after-education` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-inline-skills-after-education` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-inline-skills-after-education` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'SELECTED PROJECTS (SHORTLIST)' (declared home: projects) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'Jobbliggaren - a deterministic CV reviewer i…' (declared home: projects) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'Kartkollen - open data on municipal decision…' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'built on PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - open data on municipal decision…' (the list parser atomised it) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'Turlistan - a public transport journey plann…' (declared home: projects) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Languages ← 'Bokhyllan - a catalogue service for public l…' (declared home: projects) |
| `pdf-mixed-header-layouts-drawn-marker-wrapped-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - a deterministic CV reviewer i…' (the list parser atomised it) |
| `pdf-education-details` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-education-details` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-education-details` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-education-details` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-education-details` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-education-details` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-education-details` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-education-bulleted-list` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-education-bulleted-list` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-education-bulleted-list` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-education-bulleted-list` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-education-bulleted-list` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-education-bulleted-list` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-education-bulleted-list` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-profile-links` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-profile-links` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-profile-links` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-profile-links` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-profile-links` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-profile-links` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-profile-links` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-profile-links` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-profile-links` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-profile-links` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-profile-links` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-profile-links` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-profile-links` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-profile-links` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-word-list-with-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-word-list-with-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-word-list-with-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-word-list-with-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-word-list-with-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-word-list-with-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-word-list-with-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `pdf-single-column-middle-dot` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `pdf-single-column-middle-dot` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `pdf-single-column-middle-dot` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-middle-dot` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `pdf-single-column-middle-dot` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `pdf-single-column-middle-dot` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `pdf-single-column-middle-dot` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-role-first-middle-dot` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-role-first-middle-dot` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-role-first-middle-dot` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-middle-dot` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-middle-dot` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-role-first-middle-dot` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-role-first-middle-dot` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-role-first-middle-dot-no-blanks` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-role-first-middle-dot-no-blanks` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-company-first-middle-dot` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-company-first-middle-dot` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-company-first-middle-dot` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-company-first-middle-dot` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-company-first-middle-dot` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-company-first-middle-dot` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-company-first-middle-dot` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |
| `docx-dotted-tools-paragraph` | Languages ← 'PROJEKT (URVAL)' (declared home: projects) |
| `docx-dotted-tools-paragraph` | Languages ← 'Jobbliggaren - deterministisk CV-granskare i…' (declared home: projects) |
| `docx-dotted-tools-paragraph` | Languages ← 'Kartkollen - öppen data om kommunala beslut' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-dotted-tools-paragraph` | Languages ← 'byggd på PostGIS.' — a FRAGMENT of the authored project line 'Kartkollen - öppen data om kommunala beslut,…' (the list parser atomised it) |
| `docx-dotted-tools-paragraph` | Languages ← 'Turlistan - reseplanerare för kollektivtrafi…' (declared home: projects) |
| `docx-dotted-tools-paragraph` | Languages ← 'Bokhyllan - katalogtjänst för folkbiblioteke…' (declared home: projects) |
| `docx-dotted-tools-paragraph` | Skills ← '.NET' — a FRAGMENT of the authored project line 'Jobbliggaren - deterministisk CV-granskare i…' (the list parser atomised it) |

## 8. Pin P7 (unknown heading) and pin P5 (English non-difference)

P7 is a three-part predicate: the promoted Summary contains the unknown heading verbatim,
AND no parsed section is headed by it, AND the Summary stays under the 2000-char domain
cap (above it `Resume.ValidateContent` refuses on `SummaryTooLong` and the row would
silently measure `IncompleteContent` under P7's name). Position is load-bearing: measured
2026-07-26, the same heading after UTBILDNING is swallowed by Education and after SPRÅK
by the Languages list.

Each row is measured against the heading THAT case renders, not against a fixed constant:
the control renders the known synonym, so measuring it against the unknown one made both
its cells read "no" unconditionally — a control that cannot fall is not a control.

| Case | Heading rendered | In promoted Summary | Is its own parsed section | Parsed free sections | Summary chars |
|---|---|---|---|---|---|
| `pdf-unknown-heading-after-profile` | `PROJEKT (URVAL)` | yes | no | none | 548 |
| `pdf-known-heading-after-profile` | `PROJEKT` | no | yes | `PROJEKT` | 288 |

P5 compares the STRUCTURAL tuple of the Swedish and English single-column cases. Text-
bearing fields are excluded by name: they differ by construction between a document and
its translation and would drown a real regression in permanent noise. The one field
permitted to differ is the detected language.

| Field | Swedish | English |
|---|---|---|
| detected language (permitted to differ) | Sv | En |
| parsed experience | 5 | 5 |
| parsed education | 3 | 3 |
| headings detected | 5 | 5 |
| first blocking gate | — | — |
| promoted | yes | yes |
| fidelity verdict | PromotedFaithful | PromotedFaithful |

## 9. Known precision gaps and deliberate omissions

- **No genuine vendor export.** The CTO's class (d) is answered PARTIALLY: the mechanic
  is reproduced, the vendor claim is not made.
- **Table-ness is invisible to the DOCX extractor** (it has no
  `w:tbl`/`w:tr`/`w:tc` handling), so class (c) is answered as a container fact with its
  invisibility shipped as a measurement, not as a distinct extraction mechanic.
- **Scanned / `NoTextLayer` documents are absent**, so the `ParseConfidence.Failed`
  branch of the import handler's segment conditional is unexercised.
- **Without a blank line, entry boundaries come from each entry's own dated header, never
  from spacing (#2249), and only where the layout admits one reading.** A block that
  `EntryBoundaries` cannot read that way still yields ONE entry.
- **`RetainedButOrphaned` conflates three realities — gone, fused, and wrong-slot —
  and that is deliberate.** A finer verdict would have to name WHICH field holds the
  marker, and §3 publishes no promoted field values, so the label could not be cited
  from anything this report prints (CLAUDE.md §5: no verdict without cited evidence).
  The two rendered halves are the discriminator; revisit if an arm ever publishes
  promoted field values.
- **Five arms author a `"Company, City"` field line (#2353).** The three
  `pdf-mixed-header-layouts-*` arms write it under a role line,
  `pdf-roleless-employer-line` writes it alone above a job's period, and
  `pdf-degreeless-education-line` writes it alone above an education's period. When the
  organisation carries an organisation form and the city is a known place, the line is read as
  the organisation: the role line above it is the title, and with no role line the entry has no
  title, or for an education no degree. A
  comma line without an organisation form, or with a place outside SCB's Swedish data,
  still splits into (Company, City) when it is the line the split reads, and no arm
  authors that population.
- **Kerning-driven word splits, ligature artefacts, rotated text and foreign-producer
  ToUnicode tables are absent.** Every PDF here round-trips through a QuestPDF-embedded
  subset font and its own CMap — a real mechanism, but QuestPDF's.
- **The `addDoubleNewline: true` counterfactual is NOT reproduced by this suite.** Doing
  it faithfully would mean hand-copying the extractor's whole page-assembly loop (the
  page cap, the char budget with its truncate-and-break arm, the seam, `Normalize`) —
  exactly the re-typed-production defect this corpus exists to avoid. The measurement
  lives in the committed baseline's appendix.
- **No case is asserted.** Every falsifier named in the PR body produces a silently
  different artifact and a green build. This file helps only a reader who diffs it
  against the committed baseline. That is what observe-only means.

## Appendix — measurements this suite deliberately does NOT reproduce

Measured by throwaway session spikes over the same real extractor and segmenter, and recorded here
because the numbers bear on the entry-boundary work while reproducing them inside this suite would
mean hand-copying the extractor's whole page-assembly loop — exactly the re-typed-production defect
this corpus exists to avoid.

### A. `addDoubleNewline: true` is not the fix (measured 2026-07-26, PR K)

> **STALE AS OF 2026-08-01 (#1060 β-1) — READ THE THIRD CORRECTION BELOW BEFORE ANY PARAGRAPH IN
> THIS SUBSECTION.** Every paragraph ABOVE the corrections is written in the present tense and
> was true at the commit it names; the dated corrections themselves, and this banner, are not
> in that class. β-1 then fixed the parser defect that produced the blocks they
> reason about, and **no row in this artifact blocks on `IncompleteContent` any more.** The prose
> is kept verbatim as the record of what was measured when; the banner sits here so no reader
> reaches a stale present-tense claim without meeting the correction. One banner, not a marker per
> sentence — and it is dated, because the paragraphs it governs are dated entries and an undated
> absolute would be the same defect one level up.

| Form | blank lines | parsed experience (ground truth 5) | parsed education | confidence |
|---|---|---|---|---|
| two-column sidebar, flag `false` (production today) | 0 | 1 | 1 | Confident |
| two-column sidebar, flag `true` | 42 | **15** | 7 | Confident |
| single-column, flag `false` (production today) | 0 | 1 | 1 | Confident |
| single-column, flag `true` | 35 | **15** | 4 | Confident |

The flag inserts a blank line after EVERY visual line, so one employment explodes into three
entries (header / bare period / bullet); one produced entry was literally
`title=<null> org=<null> period="2021 - 2026"`. It replaces under-splitting (5 to 1) with
over-splitting (5 to 15), and the confidence surface reports Confident in BOTH directions.

**CORRECTION (2026-07-27, PR E).** PR K's session read these numbers as refuting the asymmetry
argument the flag's bind rested on — that over-splitting yields a malformed entry which fails
`ExperienceCompanyRequired` and therefore an honest `IncompleteContent` block — and wrote here that
"it did not" happen. **That reading was wrong, and this corpus contains its own counter-example.**
`AutoPromoteContentMapper` never filters entries (its docblock says so), so a `title=<null>
org=<null>` fragment projects as `Company: ""`; `Resume.ValidateContent` iterates experiences and
returns on the FIRST blank Company. One malformed fragment out of fifteen fails the aggregate.
The row `docx-table-label-first-with-blanks` is the measured proof: correct counts (5 and 3) and
still `Blocked` on `IncompleteContent`. The block does occur.

**SECOND CORRECTION (2026-08-01, #1060 D3(β) PR 2) — the citation above is true of its evidence
and wrong about its subject, and the new `Domain code` column is what measured it.** Row
`docx-table-label-first-with-blanks` blocks on **`Resume.ExperienceRoleRequired`**, not on
`ExperienceCompanyRequired`. So it does prove the sentence it was cited for — an
`IncompleteContent` block occurs with correct entry counts — and it does **not** prove the blank-
COMPANY mechanism the paragraph is arguing, because on that row the Company is present and the
Role is what is missing. The `addDoubleNewline` spike's own fifteen-fragment case may still fail
on Company; that is the spike, and it was never re-run through this instrument, so it stays
unmeasured rather than being read off a row that turned out to fail somewhere else.

All three rows fall on the same code, which supports TWO invariances — and the first version of
this paragraph cited the wrong pair for one of them. Rows 18 and 19
(`docx-table-label-first-no-blanks`, `docx-flat-label-first-no-blanks`) differ on **table versus
flat**, so their agreement says the arm does not depend on the container shape. The **blank-line**
variable is the one-variable step between rows **18 and 20**
(`docx-table-label-first-with-blanks`), and their agreement is what says the arm does not depend
on the entry counts being right — row 20 parses 5/5 and 3/3, row 18 parses 1.

**THIRD CORRECTION (2026-08-01, #1060 β-1) — the evidence cited above no longer exists in this
artifact, because this PR removed its cause.** Rows 18, 19 and 20 do not block any more.
`SplitTitleOrganization` ran its separator split against a line that was nothing but a period, so
the role-and-company line went whole into `Organization` and `Role` came back null; the split now
reads the next line when the first carries only a period, and row 20 promotes **faithfully**
(5/5, 3/3, eight markers `Survived`) while rows 18 and 19 promote lossily on their unrelated
blank-line defect.

Every sentence above stays as written, because each was true of the artifact at the commit it
names and this file is the record of what was measured when. What changes is what a reader may
still take from them:

- **The two invariances stand as history and are no longer reproducible here.** They were
  measured in PR K's and the second correction's own commits, and were still REPRODUCIBLE at
  `d435a9c4`; regenerate at that commit to see them.
- **The `Domain code` column now speaks about nothing.** It was built one PR ago to name the
  constraint behind an `IncompleteContent` block, and after this PR **no row in the corpus blocks
  on `IncompleteContent` at all** — the column renders an em-dash on every row. Count them in §5
  rather than trusting a numeral here. That is a real loss of coverage caused by fixing the defect,
  and it is named here rather than left for a reader to notice. The instrument is not wrong; its
  subject was a parser bug and the bug is gone. The two personnummer rows still block, so the
  reader half of the contract is still exercised — it is the code-bearing half that went quiet.
- **The `addDoubleNewline` spike's fifteen-fragment case stays unmeasured**, exactly as the second
  correction left it, and it can no longer be read off any row in this file.

Restoring that coverage needs a fixture whose entry is *irreducibly* non-buildable — a source that
genuinely carries no employer at all, which no arm here authors. **The gap is real whether or not
any particular follow-up ships**; it belongs to whatever work first authors such an entry, and
per-entry routing (β-3) is the consumer that would. Written that way deliberately: a PR that is
permitted not to exist cannot be the carrier of an obligation this file creates.

**What β-1 did publish is its own cost.** `docx-company-first-header` is the only arm whose
field-bearing line is written company-first, and it is the shape β-1 moved from an honest block to
a promote with the two slots swapped. It prints **`PromotedFaithful`** — because
`LayoutChainRunner.Decide` reads entry COUNTS — while the markers whose employer or school no
vocabulary knows print **`RetainedButOrphaned`**, because `MarkerTrace` reads structure. Until #2420
(2026-12-25) that was all eight; since then a line whose vocabulary decides both sides is read with the
role as the title, and its marker prints `Survived`. It is the first row in this file
where the two verdicts disagree in the direction *"the numbers are right and the content is
wrong"*, and it is the reason to distrust the word `PromotedFaithful` on its own anywhere else.

**What actually disqualified the flag** is that it makes the block UNIVERSAL. Every PDF employment
whose period sits on its own line yields such a fragment, so every row that promotes today would
stop promoting — an honest block is the better outcome for ONE document, not a policy for a whole
container format. The flag is also a LINE signal where `SplitEntries` needs a PARAGRAPH one.

### B. The corpus authored no paragraph spacing at all (measured 2026-07-27, PR E)

Every PDF case that existed before PR E emits **exactly one inter-baseline gap value — 12.0 pt —
on every page**, measured over the rendered bytes of all thirteen:

```
pdf-sidebar-emitted-first p1: gaps: 12    pdf-single-column-sv  p1: gaps: 12
pdf-interleaved-baseline-fusion p1: 12    pdf-single-column-en  p1: gaps: 12
pdf-zero-xgap-concat      p1: gaps: 12    pdf-headingless       p1: gaps: 12
pdf-unknown-heading-after-profile: 12     pdf-known-heading-after-profile: 12
pdf-decorated-heading-glue p1: gaps: 12   pdf-two-page-seam  p1/p2: gaps: 12
pdf-pnr-bearing           p1: gaps: 12    pdf-clean-body-pnr-in-account-name: 12
pdf-nonsequential-decorative p1: gaps: 12, 25, 53   (layered/offset, not paragraph spacing)
```

The cause was in the generator, not the extractor: `QuestPdfCvRenderer`'s `Identity`, `Section`,
`Experience`/`EmploymentLines` and `Education` emitted every line as a bare `col.Item().Text(...)`
with no padding and no column spacing anywhere.

**Why this mattered.** "Zero blank lines in the extracted text" had two independent candidate
causes — the extractor call suppressing a boundary, and the document never carrying one — and a
fixture set with no spacing variation could only ever observe the pair. PR K controlled the first
(the counterfactual in section A) and never the second. This is the same defect class PR K's own
design named F6 and fixed on the DOCX arm with the blank/no-blank twins; the PDF arm never received
its twin. `pdf-single-column-spaced` and `pdf-sidebar-spaced` are that twin.

### C. A geometry-derived boundary rule was built, measured, and WITHDRAWN (2026-07-27, PR E)

Recorded in full because the next attempt must not re-derive it. The rule inserted a blank line
where a page's inter-baseline gap exceeded **its own median gap plus half its median line height**;
both reference values read from the page, one authored number (0.5).

**It worked on the documents that existed.** `pdf-single-column-spaced` went `PromotedLossy` →
`PromotedFaithful`, experience 1 → 5, education 1 → 3, blank lines 0 → 18; all pre-existing rows
byte-identical; a 1.5x ratio form was measured wrong first (at 1.35 line spacing with 6 pt gaps the
body pitch is 14.9 pt and the paragraph gaps 20.8 pt, while 1.5x is 22.35 pt — it catches nothing).

**It was withdrawn because the fixture set could not exhibit the shape that breaks it.** Every
spaced case rendered an employment as ONE block, with spacing only BETWEEN blocks, so no fixture
carried a paragraph gap INSIDE an entry. Swept against a document that does — five employments as
`[role - company / period / bullet]`, 14 pt between employments, `intra` pt above the period and
bullet lines, and an N-line tightly-leaded skills list:

| intra pt | tight list lines | blank lines | parsed experience (GT 5) | fragments with null org | outcome |
|---|---|---|---|---|---|
| 0 / 4 / 6 / 8 | 10 | 7-9 | 5 | 0 | correct |
| 10 | 10 | 3 | 1 | 0 | silent no-op |
| 8 | 25 | 15 | 12 | 7 | **BLOCKS** |
| 8 | 40 | 10 | 7 | 2 | **BLOCKS** |
| 6 | 40 | 10 | 7 | 2 | **BLOCKS** |
| 10 | 40 | 7 | 4 | 2 | **BLOCKS** |
| 8 | 60 / 100 | 7-8 | 5 | 0 | correct |

The blocking rows produce fragments shaped `title=<null> org=<null> period="2021 - 2026"` — the
same shape that disqualified `addDoubleNewline` in section A — which project as an empty Company and
fail `Resume.ValidateContent` on the first one. On the pre-PR extractor that document promotes
(lossily, 1 of 5); under the rule it blocked. A `Promoted* -> Blocked` transition.

**Three properties worth carrying forward:**

1. **The margin is smaller than the spacing it must discriminate against.** The cut's whole
   discriminating power is `0.5 x median line height` ~ 4 pt, while a word processor's default
   paragraph spacing is 8 pt. PdfPig's `BoundingBox.Height` is **ascender height above the
   baseline**, not a full line box, so 0.5 x it is roughly 28 % of line pitch and not "half a line"
   — a correction to how that constant was justified.
2. **It is a window, not a threshold.** 25 and 40 tight lines block; 10, 60 and 100 do not. The
   median wanders with document composition, so no scalar cut can be reasoned about by "how much
   spacing is safe".
3. **A scalar cut cannot separate three populations.** A word processor produces bare leading,
   paragraph spacing *within* an entry, and block spacing *between* entries, in proportions that
   vary with composition. That is the structural reason the two review findings — false boundaries
   when the median sits low, and a silent no-op when it sits high — are one defect seen from both
   sides.

`pdf-single-column-intra-block-spaced` and `pdf-single-column-intra-block-spaced-tight-list` are the
corpus arms added so this is measurable rather than re-argued. They are a single-variable CHAIN:
the first adds spacing inside entries only, the second lengthens the tight-leaded list. That split
is deliberate — it turns "neither knob alone reproduces it" from a sentence into two rows, and the
first arm's digest is EQUAL to `pdf-single-column-spaced`'s, which is itself the measurement that
intra-entry spacing is invisible to the extractor today. And the extractor suite's `Extract_PdfSpacingIsInvisibleInTheExtractedText_TodaysBase`
pins today's behaviour on all three spacings.

**What a future boundary rule must do to those rows, per row.** `BetweenEntries` and
`BetweenAndInsideEntries` must go red — those documents state a boundary and a fix must find it.
**`UniformLeading` must stay green, PERMANENTLY:** that document authors no boundary at all, so a
rule that emits a blank line there has INVENTED one. The withdrawn rule did preserve that property,
and it is the one property that must never be traded for recall. And red on
`BetweenAndInsideEntries` is necessary, NOT sufficient — the withdrawn rule turned it red by
splitting entries apart, which is the regression itself. Judge that row by the parsed-entry counts
of `pdf-single-column-intra-block-spaced` and `pdf-single-column-intra-block-spaced-tight-list`,
which say whether the boundaries landed between entries or inside them.

### D. Position dependence of the unknown-heading pin (measured 2026-07-26, PR K)

`PROJEKT (URVAL)` lands in `Summary` only when it directly follows the profile block. After
`UTBILDNING` it is swallowed into the last education entry's raw text; after `SPRÅK` it lands in
the Languages list. The fixture encodes the position.
