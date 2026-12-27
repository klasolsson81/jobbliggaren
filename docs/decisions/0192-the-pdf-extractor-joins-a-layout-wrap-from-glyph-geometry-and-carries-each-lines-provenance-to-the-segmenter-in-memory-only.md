# ADR 0192 — The PDF extractor joins a layout wrap from glyph geometry, and carries each line's provenance to the segmenter in memory only

**Date:** 2026-11-27
**Status:** Accepted 2026-11-27 (the rulings of `senior-cto-advisor` named under *Deciders*, under Klas's directive of 2026-11-26).
**Deciders:** Klas Olsson (controller and product owner), by his directive of 2026-11-26 that a defect with the same root cause or in the same area is fixed in the same PR and not filed ·
`senior-cto-advisor` (rulings D4 and D5 of 2026-11-26, `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md`; points 1 and 2 of its pre-code ruling of 2026-11-27, `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md`; both report-only, local and gitignored; the rulings' numbers are their own and are not this ADR's D1–D6) ·
`dotnet-architect` (pre-code pass of 2026-11-27, points 1–5 and 14, `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md`; report-only, local and gitignored)
**Amends:** nothing formally. What `CvExtractionResult.RawText` holds for a PDF changes (D1): the author's lines, not the page's.
**Related:** [#2342](https://github.com/klasolsson81/jobbliggaren/issues/2342) (a wrapped PDF bullet is scored as two) · [#2349](https://github.com/klasolsson81/jobbliggaren/issues/2349) (a wrap before a capital, a digit or punctuation still splits a bullet) · [#2350](https://github.com/klasolsson81/jobbliggaren/issues/2350) (a wrapped sentence is two sentences to A9 and C3) · [#2351](https://github.com/klasolsson81/jobbliggaren/issues/2351) (the tail of a wrapped entry header becomes a bullet) · PR #2353 · ADR 0071 (deterministic CV engines, no AI) · ADR 0074 (Invariant 3) · ADR 0093 · ADR 0191 (the review side, PR #2354) · ADR 0045 (budgets)
**Measured against:** branch `fix/cv-user-feedback` in the worktree `C:/tmp/jbl-cv-user` (it pushes to `fix/2342-pdf-wrapped-bullets`), head `ef2d6584f`, read on 2026-11-27. The measurements under *Evidence* are the driving session's of the same day, taken on synthetic CVs.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The code facts were read at the head named above. The measurements (the probe, the corpus run, the exporter geometry) are the driving session's and the rulings' of 2026-11-27 and were not re-run for this ADR. The ruling files are gitignored local files, so what they decided is restated here and they are cited as local provenance. The test user's CV is never quoted: every example is synthetic.
>
> **Numbering.** 0192 was verified free on 2026-11-27 by the driving session (`origin/main`, the main copy, every worktree, open PRs). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190, 0191).

---

## Context

The review is deterministic and uses no AI (ADR 0071). A real test user's English single-column PDF CV was scored badly because the import misread it. ADR 0191 (PR #2354, merged) fixed the review side. This ADR is the import side, the first of three (the vocabularies are ADR 0193, the description is ADR 0194).

1. **The extractor ends a line at every layout wrap.** `PdfPigOpenXmlCvTextExtractor` takes a PDF's text from PdfPig's `ContentOrderTextExtractor.GetText` (0.1.16), which starts a new line whenever the baseline moves. A bullet that wraps on the page is two lines of `RawText`, so the review scored the wrap tail as a bullet of its own. On the synthetic copies of the test user's shape: 15–17 scoring units for 7 bullets, A9 Fail, A6 Warn (probe 2026-11-27).
2. **A review-side join did not fit the user's form and was removed.** The first fix joined wraps in the review (`LineWrapMeasure`), measuring in characters against the document's longest line. On the test user's shape it fired zero times (senior-cto-advisor 2026-11-26, correction 1). The definition of a wrap was right, the next word did not fit, but a character count is a proxy for the one thing the PDF knows exactly, where each glyph sits. That join lived on this PR's earlier commits and never reached `main`; it is deleted (D6).
3. **A wrap is the adapter's business.** A layout wrap says nothing about what the author wrote. It belongs behind the anti-corruption layer (Evans 2003, ch. 14), so that `RawText` becomes the author's lines and every consumer reads the same text. Persisting geometry and keeping the join in the review was rejected: every consumer would have to find its own blocks inside `RawText` to apply it.
4. **Two constraints.** The text must stay `GetText`'s, so that a DOCX and every corpus arm are unaffected and the personnummer scan reads what it read. And a measurement that cannot be made must leave today's text, not a guess.

## Decision

**The PDF extractor reads the glyph geometry of the same letters `GetText` reads, groups them into the physical lines `GetText` emits, and replaces a line end by one space only where the next line's first word demonstrably did not fit before the document's right edge, with four further conditions. The text is `GetText`'s with only those seams' newlines changed. Each `RawText` line carries a `CvLineProvenance` (the length of its first physical segment when it was joined, where it starts, its own space width) in a `CvTextProvenance` that travels from the extractor through the import to the segmenter in memory only. The entry-boundary reader reads a header's shape on its first physical segment and its fields on the whole line.**

### D1 — The text stays `GetText`'s; the geometry is read beside it (`PdfPageLines`)

- `PdfPageLines` (`Infrastructure/Resumes/Parsing/`) takes the page's `Letters` and mirrors `GetText`'s own newline rule: a non-space letter starts a new line when its baseline differs from the previous non-whitespace letter's by more than 0.9 times the smaller of the two rounded point sizes. It then aligns each output line's non-whitespace characters, in order, to those letters. A line gets its words' left and right x, from which come `Left`, `Right`, `FirstWordWidth` and `SpaceWidth` (the line's smallest gap between two words; none for a one-word line).
- **Fail-safe, all or nothing per document.** A page whose lines or characters do not align, a document truncated at `MaxOutputChars`, or an exception in the geometry pass (caught as `Exception` other than `OperationCanceledException`, which still propagates) leaves the whole document unjoined, with `CvTextProvenance.None`. That is today's text, byte for byte. The geometry never changes what `GetText` returned.
- **Pin against a package bump.** The mirror is a copy of a private rule. `PdfPageLinesTests` reads the PdfPig package's informational version and fails on anything but 0.1.16, so a changed `GetText` is re-read instead of every join silently stopping.

### D2 — A line end is a wrap when the next first word did not fit; the edge is the document's (`PdfLineJoiner`)

A line end is a layout wrap when `previous.Right + previous.SpaceWidth + next.FirstWordWidth > edge`. The line's own space width is the unit; nothing is tuned and no constant is introduced.

**The edge is the furthest line end in the whole document, not on the page** (senior-cto-advisor 2026-11-27, point 1, which corrects its own D4 wording). On a page shorter than the column the page's widest line is always a "wrap", because nothing on that page reaches further. Measured on the synthetic Word export (2026-11-27): page 2's widest line ends at x 330.2 against a document edge of 517.7, and under the page edge two authored line ends counted as wraps (slack −14.4 and −69.4); only the lower-case condition kept them from joining. The document edge is at least every page edge, so the joins under it are a subset of the joins under the page edge: it only narrows, the fail-safe direction. It changes nothing on any single-page file measured, on the Word export's page 1, or on the corpus's 16 PDF arms.

### D3 — What becomes a space

A seam between two lines becomes one space instead of a newline when all of these hold:

- both lines are on the same page, the previous line has a space width (a previous line of one word has none, so it never joins), and the line end is a wrap (D2);
- the two lines overlap in x;
- the next line does not open with a list-item glyph and a space (`CvLineShapes.TryLeadMarker`, the shared marker set);
- **and** either (a) the line continues a list item at its hanging indent (#2349), **or** (b) the next line opens with a lower-case letter and the previous line ends with none of `. ! ? : ; …`.

**(a), #2349.** An item is a line that opens with a marker glyph and a space and has at least two words; its text indent is its second word's left. A wrap whose next line starts at that indent, within the item's own space width, continues the item whatever it opens with. A joined continuation keeps the item; a seam that is not joined starts over from the next line, which is an item only if it opens with a marker. The tolerance is the item's own space width, not a constant. A line at the marker's indent never qualifies, because the text indent minus the marker's left is the marker's width plus its gap, which is more than the gap, which is at least the space width. Measured 2026-11-27: in the synthetic Google Docs and Word exports the glyph sits at x 90.0 and the text and its continuation at 108.0 (difference 0.0); in the Chrome glyph list there is no hanging indent, the difference is 6.3–6.9 against a space width of 2.45–3.05, and (b) governs, as the ruling requires. A list with no glyphs, or glyphs drawn by the renderer, keeps (b).

Only a joined seam's `\n` becomes `' '`; every character is kept.

### D4 — Provenance: per line, in memory, never persisted

- `CvLineProvenance(int? FirstSegmentLength, double? Left, double? SpaceWidth)` (`Application/Resumes/Abstractions/`). `FirstSegmentLength` is the trimmed length of the line's first physical segment when the extractor joined a wrap into it, else null; `Joined` is derived from it, so there is one truth. `Left` and `SpaceWidth` are in PDF points. A line the extractor did not measure, every DOCX line included, is `Unmeasured`.
- `CvTextProvenance` holds one entry per line of `RawText`, indexed as the text split on `'\n'`; `For` refuses a different count, and `None` has no line measured.
- **Transport.** `CvExtractionResult.Provenance` is a **non-positional `init` member** defaulting to `None`; only the PDF success branch sets it. A positional parameter would have broken the twelve constructions and a text match in `ScanOnlyExtractionChannelTests`. `IResumeSegmenter` has **one** method, `Segment(rawText, provenance)`. `Segment(string)` exists only on the concrete `HeadingDrivenResumeSegmenter` and delegates with `None`, so a production caller cannot drop provenance by choosing an overload on the port. `ImportResumeCommandHandler` passes `extraction.Provenance`. Inside the segmenter a line is `CvLine(Text, Provenance)`.
- **Why not a second port method or a sibling return type.** Text and provenance come from one pass; a second method needs a second PdfPig parse (ADR 0045) or hidden state, and a sibling return type breaks every construction and stub (dotnet-architect point 1).
- **Never persisted, never logged.** The types are CV-derived (ADR 0074 Invariant 3). `ExtractionProvenanceStaysAtImportTests` fails the build when any source file outside three folders (`Application/Resumes/Abstractions`, `Application/Resumes/Commands/ImportResume`, `Infrastructure/Resumes/Parsing`) names `CvTextProvenance` or `CvLineProvenance`, so "never persisted" is structural. The segmenter reads provenance in `EntryBoundaries` (D5 here; rule D of ADR 0193).
- **A DOCX carries none.** (Replaced by the amendment of 2026-12-25: it carries its list items.) The seam takes a DOCX source later without touching a segmentation rule (OCP, Martin 2017, ch. 8); that is a fact about the seam, not a promise (senior-cto-advisor 2026-11-27, point 2).

### D5 — #2351: shape on the first segment, fields on the whole line

`EntryBoundaries` judges whether a joined line is header-shaped on its first physical segment (`FirstSegmentLength`), which is exactly what those predicates read before the join, and reads the header's fields on the whole line. Joined, a measured wrapped header is 131 characters, over `MaxHeaderLength` (120), and judging the joined line would drop an anchor that works today. So the organisation is the whole second field, the wrap tail is no bullet of its own, and the anchor stays in a two-entry run. Rejected: hiding the tail on the review side (it leaves a truncated employer in the saved CV) and a segmenter-side wrap rule (a second definition of a wrap).

### D6 — What is deleted

The review-side join and its plumbing: `LineWrapMeasure`, the measure on `CvReviewEngine`, both review contexts, B5, `WeakVerbTransform` and `ClicheTransform`; the second consumer of `CvFileSignature.IsMediaType` (`main`'s `CvFileSignature` is restored); A6's separator set goes back to `[' ', ',', ';', '/']`. The `DescriptionBullets` rename stays. A search for `LineWrapMeasure` finds no code in `src` or `tests` (2026-11-27).

## Evidence

All dated 2026-11-27 and the driving session's; none was re-run for this ADR.

| What | Reading |
|---|---|
| Probe on the synthetic copies of the test user's shape | scoring units 15–17 → 7; A9 Fail → Pass; A6 → Pass |
| The layout corpus's 16 PDF arms | each measured whole (every page aligned); their extracted text is unchanged; zero joins |
| Exporter geometry, eleven synthetic PDFs from headless Chrome, Google Docs and Word (the driving session's probe) | every document aligned (`notAligned=0`); the Word export's page 2 as in D2 |

## Residuals

Stated as facts about the seam, never as promises.

- **A continuation that opens with a capital or a digit, outside a list item at a hanging indent, stays split.**
- **An authored line end within one word of the edge, followed by a lower-case line and no terminator, joins** (the one accepted false join the ruling pinned). In a list with a hanging indent, an authored line end within one word of the edge followed by an unmarked line at the text indent joins whatever that line opens with.
- **A hyphenated wrap joins with a space.**
- **A wrap across a page break stays split.**
- **A sidebar or second column never joins the main column.**
- **A page narrower than the document's widest line never joins** (the new residual of D2, today's behaviour).
- **A PDF whose pages do not align, or that is truncated, is not joined at all** (D1).
- **A DOCX gets no provenance** (D4); ADR 0193 names what that costs.
- **Exporters other than the measured ones are not verified:** headless Chrome print, and Google Docs and Word exports of a synthetic CV. A different producer's PDF may align differently or not at all, and then reads as today.
- **`RawText` changes meaning for a PDF.** Anything that located a layout wrap in it no longer can. The personnummer scan reads the same text apart from a joined seam's newline.
- **No timing of the geometry pass is recorded here.**

## Alternatives considered

### Alt A — The chosen design (D1–D6)
**For:** one definition of a wrap, made where the geometry is known; `RawText` is the author's lines for every consumer; the text is `GetText`'s, so a DOCX and the corpus are unchanged; a measurement that cannot be made leaves today's text.
**Against:** see *Residuals*.

### The review-side character join (the first fix)
Rejected: a character count against the document's longest line is a proxy, and it was inert on the user's form. Deleted (D6).

### A character width per indentation class
Rejected (senior-cto-advisor D4): still a character proxy, and it needs geometry anyway.

### Reading a glyph-led list alone
Rejected: it cannot tell the last bullet from the next header.

### Keeping the character join beside the geometric rule
Rejected: two definitions of a wrap, one of them inert on the user's form.

### Persisting geometry and joining in the review
Rejected: every consumer would have to locate its blocks inside `RawText`.

### Leaving the wrap as a named residual
Rejected: it is the test user's form.

### The page's furthest line end as the edge
Corrected (senior-cto-advisor 2026-11-27, point 1): it reads the edge too small on a short page (D2).

### `w:numPr` provenance in the DOCX reader
(Built since: the amendment of 2026-12-25.) Not built (senior-cto-advisor 2026-11-27, point 2): a second provenance source inside the hardened reader of attacker-controlled input, and inline `w:numPr` misses numbering inherited from a style.

## Consequences

### Positive
- A wrapped bullet is one scoring unit, a wrapped header keeps its whole organisation, and a wrapped sentence is one sentence for A9 and C3, all from one rule at the adapter.
- The join is deterministic, has no tuned constant and cannot widen what a measurement does not show: a page that does not align, or a document narrower than a page, joins nothing.
- Provenance reaches the segmenter without a second parse, without touching the port's other callers and without a persisted trace.

### Negative and accepted
- **`RawText` changes meaning for a PDF** (*Residuals*).
- **A mirror of a private PdfPig rule** is part of the code, held by one test; a package bump needs a human read.
- **The join is blind to a DOCX,** which the extractor does not measure.
- **The residuals above are accepted and known.**

## Implementation

Part of PR #2353 (`fix/2342-pdf-wrapped-bullets`). Infrastructure: `PdfPageLines`, `PdfLineJoiner`, `CvLine`, `CvLineShapes` (the shared marker set), the PDF branch of `PdfPigOpenXmlCvTextExtractor`, `EntryBoundaries`. Application: `CvLineProvenance`, `CvTextProvenance`, `CvExtractionResult.Provenance`, `IResumeSegmenter`, `ImportResumeCommandHandler`. Architecture: `ExtractionProvenanceStaysAtImportTests`. The diff is the record of the rest.

## References

- **Local reports (gitignored):** `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md` (D4, D5) · `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md` (points 1, 2) · `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md` (points 1–5).
- **Issues:** #2342, #2349, #2350, #2351.
- **ADRs:** ADR 0045 · ADR 0071 · ADR 0074 · ADR 0093 · ADR 0191.
- Martin, *Clean Architecture* (2017), ch. 8 (OCP) · Evans, *Domain-Driven Design* (2003), ch. 14 (Anti-Corruption Layer) · PdfPig 0.1.16, `ContentOrderTextExtractor` (the rule D1 mirrors; links rot).

## Amendment 2026-11-30 — a page that admits one reading is read top to bottom (#2365)

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. Additive: nothing above this heading is rewritten, so the sentences it replaces or narrows (the Context's fourth point, the *Decision* paragraph's "The text is `GetText`'s with only those seams' newlines changed", D1's title and its sentence "The geometry never changes what `GetText` returned", and the *Residuals*' "The personnummer scan reads the same text apart from a joined seam's newline") stay as they were written and are read together with it. It records the ruling of `senior-cto-advisor` of 2026-11-30 on #2365 (`docs/reviews/2026-11-30-2365-senior-cto-advisor.md`: "PR 1 — L2b, the shape", "PR 1 — what must not change" and Addendum 1), `dotnet-architect`'s pre-code review of the same day (`docs/reviews/2026-11-30-2365-pr1-dotnet-architect.md`), which added conditions (b) and (d) to the predicate and moved the scan copy to `RevisionText`, Klas's directive of 2026-11-26 that a defect with the same root cause or in the same area is fixed in the same PR and not filed, and his approval of the plan on 2026-11-30. Both reports are local and gitignored, so what they decided is restated here and they are cited as local provenance; their labels are their own and are not this ADR's D1–D6 or this amendment's D7–D11. Code facts were read in the working tree of `fix/cv-import-proposals`, cut from `origin/main` at `bdad93531` and not yet committed, on 2026-11-30. The measurements under *Evidence* are the driving session's of the same day, taken on synthetic files and, for the reporting user's file, by geometry and counts only; they were not re-run for this amendment. Every example is synthetic and nothing from a real CV is quoted.

### Why

`GetText` (0.1.16) follows the content stream, and a producer may write a page's lines in another order than the page shows them: one browser print-to-PDF file writes each page's body lines before its headings. The segmenter reads `RawText` line by line, so a heading that comes after its body is read with an empty block, and the section it heads goes with it. D1 kept `GetText`'s lines in `GetText`'s order. This amendment keeps the lines and changes their order on the pages whose geometry admits exactly one reading, the doctrine that #2249 and #2344 already use: read only where the layout admits one reading. Every other page stays as it was.

### D1 — The text is `GetText`'s lines, whole and unchanged; their order is the page's where the page admits exactly one reading (replaces "The text stays `GetText`'s")

The text is `GetText`'s lines, whole and unchanged. On a page that admits exactly one reading (D7) their order is the page's, and on every other page it is `GetText`'s. No line is split, joined, changed or moved to another page, and the pages keep their order. D2 and D3 then read the text in that order. D1's other rules stand: the geometry is read beside the text by `PdfPageLines`, the join is all or nothing per document, and the pin to PdfPig 0.1.16 holds, now also for the band's expression (D7). A DOCX is unaffected.

### D7 (new) — A page admits exactly one reading when four conditions hold

Every quantity is read from the letters `GetText` reads, and no constant is introduced.

- **(a) The page is measured.** `PdfPageLines.Read` returned its lines (D1), there are at least two, every line has a band, and every quantity below is finite: each band's top and bottom and each line's left and right.
- **(b) The page is upright.** `Page.Rotation` is 0 and every non-whitespace letter has `TextOrientation.Horizontal` (PdfPig 0.1.16). A page that cannot be asked is not upright. On a rotated page "up" is not the greater y, and a vertical label set letter by letter is one `GetText` line per letter, which a top-to-bottom order would read backwards.
- **(c) No two lines share a baseline band, by `GetText`'s own line-break test.** A line's band is the highest and lowest baseline (`StartBaseLine.Y`) of its non-whitespace letters and the largest of their rounded point sizes (`PdfPageLines.BaselineBand`, set on `PhysicalLine.Band` by `Align`; a space letter has no baseline of the line's own and is left out). Two lines share a band when their bands overlap or touch, or when the gap from the upper line's lowest baseline to the lower line's highest is not past 0.9 times the smaller of their two rounded sizes. That test is `PdfPageLines.AreApart`, with `RoundedSize`, the same expression `IsNewline` uses and now calls; the refactoring is byte-equivalent and the 0.1.16 pin covers it. Two lines on one band are two columns or an overprint.
- **(d) Read top to bottom, every line overlaps the next horizontally.** That is `PhysicalLine.OverlapsInX`: the two lines' extents intersect, `Left < other.Right && other.Left < Right`. It is the overlap `PdfLineJoiner` already asks of a wrap, now defined once. Two lines that stand apart belong to two columns.

(b) and (d) are `dotnet-architect`'s additions to the ruling's "no two lines share a baseline band". The band takes the range of a line's baselines and its largest size so that the relation between two lines covers the relation between each pair of their letters: the gap between two ranges is at most the gap between any two of their letters, and the largest size is at least every letter's size. An error therefore always falls toward keeping the stream's order, and nothing moves inside a line.

**A page already in order is not touched.** When the sort of D10 gives the stream's own order, the page is appended as `GetText` gave it, byte for byte, with the lines measured for it: its text, its provenance and its wrap join are as before. That keeps the stream-order corpus arms where they were.

### D8 (new) — One permutation moves the text and the measured lines, and every page is measured

- **One permutation.** `PdfReadingOrder.Read` splits a reordered page's text into its lines as `Align` splits it (a carriage return normalised), joins them with `'\n'` in the new order, and moves the page's `PhysicalLine`s by the same permutation. A page whose text splits into another number of lines than were measured is returned as it was, which `Align` already rules out.
- **The join is unchanged.** `PdfLineJoiner` takes its overlap from `PhysicalLine.OverlapsInX` and nothing else in it changes. It now reads real page neighbours, and `IsWrap` is page-local. The document's edge, the furthest line end of the whole document (D2), does not depend on the order of its lines. The provenance is built from the same lines in the same order, so `CvTextProvenance.For` still indexes exactly the lines returned (D4).
- **Every page is measured.** Before, a page was measured only while every earlier page had aligned. Now every page is measured. `measuredWhole` keeps its meaning, that every appended page was measured and the document was not cut at the character cap, and gates the join only (D1). A page that aligns is read in its page's order when another page does not, and the document is then unjoined as D1 says. A document in which every page aligned was measured whole before and is measured as before.
- **The budget and the cap.** `MaxOutputChars` is charged on each page's `GetText` text, as before, so the pages read do not depend on the order. The page the cap cuts is appended in the stream's order and is never reordered, and the document is then not measured whole. `MaxPages`, the cancellation between pages, the DOCX path and `PdfPigCvLayoutAnalyzer` are unchanged.
- **One answer for every consumer.** `RawText` is produced by the extractor alone, so the segmenter and `SectionOrderAnalyzer` read the page's order by construction: ADR 0195's reading is of `RawText`'s lines, and only their order changes. ADR 0193's rule D reads each line's own provenance, which moves with the line.

### D9 (new) — `RevisionText` carries the stream-order lines `RawText` does not hold

When some page was reordered, `CvExtractionResult.RevisionText` holds the lines that reading every page in the stream's order gives, joined as the stream's order would join them (D2 and D3, when the document is measured whole), and that `RawText` does not hold as whole lines, each as often as it is missing, in their order. Lines are compared without the whitespace around them, because the document's first and last line are trimmed and which line that is depends on the order. `RevisionText` is empty when no page was reordered and when the two readings hold the same lines: a document that is not measured whole joins neither reading, and a permutation of whole lines holds the same lines. `ScanText` is then byte-identical to `RawText`, as it was. `AuxiliaryText` stays empty for a PDF. The port's signature is unchanged. The XML doc of `CvExtractionResult`, which said `RevisionText` was empty for a PDF, states this rule, and so does the comment on the scan copy in `ImportResumeCommandHandler`.

- **Exactly additive against the base.** Every line the scan read before this change is a whole line of what it reads now, in `RawText` or in `RevisionText`. The personnummer normaliser and the scanner are line-local (dotnet-architect read both), so a permutation of whole lines changes no match, and only a join that differs between the two readings can; those lines are in `RevisionText`. The scan therefore reads at least what it read before (senior-cto-advisor, "what must not change").
- **Count follows the rule of ADR 0074's DX4 amendment.** A number is counted once when it stands in a line both readings hold, and twice only when it stands in a line the two readings join differently, which is the overcount DX4 already accepts for a DOCX. ADR 0074 carries an amendment of the same date.
- **Segmentation and persistence read `RawText` only,** as for a DOCX. The wider surface is the personnummer guard's alone (Invariant 1).

### D10 (new) — The algorithm and its bound

The lines are sorted by the band's top, highest first, with ties in the stream's order (a stable sort, O(n log n)). When that gives the stream's order the page is left as it is. Otherwise two linear checks follow.

1. **Bands.** A pass over neighbours requires each band to lie wholly below the one before it. Once it does, the gap from a line grows with every line further away, and a pair's tolerance is set by its smaller size. A line therefore shares a band with a line above it of at least its own size exactly when it shares one with the nearest such line, and with a line below it of greater size exactly when it shares one with the nearest such line. Two monotone-stack passes, one from each end, test those two candidates, and every pair is covered by the pass for its smaller line. This is exact for every pair without a window and without a line-spacing constant: a test of neighbours alone passes two large lines on one band across a small line that shares none with either, and a test of every pair is O(n²).
2. **Neighbours.** Each line overlaps the next horizontally (D7 (d)).

Per page the cost is O(L) for the alignment, the bands and the upright check (L is the page's letters), O(n log n) for the sort, O(n) for the two checks and O(c) to rebuild the text. D9's difference is O(C) over the document. The extractor's 50 pages and 1,000,000 characters bound the total, and no shape a PDF can give a page costs more than n log n. No timing of the pass is recorded here.

### Evidence

All dated 2026-11-30 and the driving session's; none was re-run for this amendment.

| What | Reading |
|---|---|
| The reporting user's file: a single-column PDF with Type3 fonts whose content stream writes each page's body lines before its headings; measured by geometry and counts only, never by text | Before the change its import stored no skill proposal, at `8960f8d0b` and at `bdad93531`. With the change every page of it that holds more than one line is read top to bottom, and its import stores skill proposals. |
| The synthetic reproduction, `CvPdfFixtures.HeadingsEmittedAfterBody`: a one-column page of five headings, each above the lines it heads and emitted after them | Before the change all five headings are read with empty blocks and the import stores 0 skill and 0 occupation proposals. With the change it stores the same 7 skills and 2 occupation groups as the same page emitted in place (`ImportProposalsFromPdfTests`). |
| The layout corpus, regenerated against base commit `bdad9353` | Two arms are added: `pdf-single-column-slots`, and `pdf-headings-emitted-after-body`, whose extracted text has the same digest as its control. One existing arm moves, `pdf-nonsequential-decorative`: its identity block, emitted last at the page top, is now read first, so the overall reading goes from Degraded to Confident, Contact reads the name, and Languages goes from 12 entries to 8. No other row moves. Which arms would move was read off the predicate before the extractor was changed. |
| An ordinary PDF of the same person | `PdfPageLines.Read` aligns none of its pages, and the file is read in the stream's order, as before. |

### Residuals

Stated as facts about the seam, never as promises.

- **A page whose stream is out of order and that holds one of these shapes stays in the stream's order,** because the predicate fails closed, and so the defect remains on that page. A page already in order is untouched whatever it holds. The shapes:
  - a right-aligned date or place on a line of its own, a centred heading beside a short line, a right-aligned contact block beside a left-aligned name, or a right-aligned page number under a short last line (D7 (d): the line stands apart from its neighbour);
  - a rotated page or any rotated run (D7 (b));
  - two columns (D7 (c) and (d));
  - an overprint or a watermark that shares a band with a line (D7 (c));
  - a page `PdfPageLines.Read` cannot align (D7 (a)).

  The share of uploads in each shape is not measured.
- **`RawText` changes meaning once more for a reordered page.** It holds the author's lines in the page's order, where D1 gave the author's lines in the stream's order. Rows imported before this change keep their stream-ordered `RawText` and are not recomputed, and an import that stored no proposals keeps none until the file is uploaded again; recomputing stored proposals is not built (senior-cto-advisor, Addendum 1). A quotation is made against a row's own text, so each row stays consistent with itself.
- **The verified producers are one browser print-to-PDF file and the synthetic QuestPDF forms.** A different producer's PDF may admit no single reading or may not align, and then reads as before. Nothing is claimed about the population of failing uploads (senior-cto-advisor, Addendum 1).
- **No timing of the reading pass is recorded here** (D10).

### D11 (new) — The corpus invariant, and the tests

`PdfWrapJoinCorpusTests` kept D1's exact claim for every PDF arm: measured whole, with the text equal to the unjoined text except at joined seams. It keeps that claim for every arm except those declared `LayoutCase.ReadsInPageOrder` (`pdf-nonsequential-decorative` and `pdf-headings-emitted-after-body`), declared per case before the run from the predicate alone. Those arms hold the unjoined text's lines, each whole, as the same multiset of lines in another order, and in the page's order: the person's name above the first heading, and each heading above the first line it heads. The new arm's declaration rests on `ByteProof.RequireEmittedAfterWhileAbove`, which reads the letters' positions and stream order from the PDF's own bytes and does not use the product's predicate. The baseline movement (*Evidence*) is Klas's to approve at the corpus gate before `agents-done` (senior-cto-advisor's ruling, its question 1). Klas approved it in chat on 2026-11-30: "Ja, godkänn (Rek.)".

The tests: `PdfReadingOrderTests` (the predicate and `Read`, with every line built by `PdfPageLines.Align` from letters, as production builds it), `PdfReadingOrderFromPdfBytesTests` (real PDF bytes through the extractor: a page read top to bottom, columns, staggered columns, an overprint, a rotated run, a page read beside one that is left alone, a wrap across a reordered page, the character cap and the personnummer scan), `PdfPageLinesTests` (the band, the space left out of it, `OverlapsInX`) and `ImportProposalsFromPdfTests` (the import through the real composition: the extractor, the segmenter, the skill resolver and the occupation deriver over the seeded taxonomy).

### Alternatives considered

**The ruling's first predicate, no two lines sharing a baseline band, alone.** Rejected by `dotnet-architect`'s pre-code review: it lets two columns through that are emitted one after the other with staggered baselines, and a sort by baseline then interleaves them, which is two readings. Geometrically that needs a line spacing past 1.8 times the point size in both columns, since at single spacing every y lies within some line's band; it happens at double spacing, or with a sparse side column whose few lines fall in the main column's section gaps. Condition (d) closes it (`PdfReadingOrderTests`).

**The stream-order text of a reordered page in `AuxiliaryText`.** Rejected by `dotnet-architect`'s pre-code review, for three faults. Every personnummer on a reordered page would be counted twice, and `Count` is not de-duplicated, is persisted and is shown to the user. A join that only the stream's order makes would be in neither the unjoined stream text nor the new reading, so the scanned surface would shrink. And `AuxiliaryText` is, by ADR 0074's DX3 amendment, content `RawText` lacks, where `RevisionText` is, by its DX4 amendment, further readings of the same text, written only where they differ and exactly additive against the base (D9).

**A geometric reading order for every page, by column detection.** No ruling took it. The rulings read a page only where its geometry admits exactly one reading and leave every other page as `GetText` gave it.

### Implementation

Part of PR 1 of #2365 (`fix/cv-import-proposals`). Infrastructure (`Resumes/Parsing/`): `PdfReadingOrder` (new), `PdfPageLines` (`BaselineBand`, `PhysicalLine.Band` and `OverlapsInX`, `RoundedSize`, `AreApart`, `SplitLines`), `PdfLineJoiner` (the overlap) and `PdfPigOpenXmlCvTextExtractor.ExtractPdf` (`LinesMissingFrom`). Application: the doc comment on `CvExtractionResult` and the comment on the scan copy in `ImportResumeCommandHandler`; no member changes. Tests and corpus: the files named in D11, `CvPdfFixtures`, `QuestPdfCvRenderer`, `LayoutCaseCatalog` and the regenerated baseline. The diff is the record of the rest.

### References to this amendment

- **Local reports (gitignored):** `docs/reviews/2026-11-30-2365-senior-cto-advisor.md` ("PR 1 — L2b, the shape", "PR 1 — what must not change", Addendum 1) · `docs/reviews/2026-11-30-2365-pr1-dotnet-architect.md` (the findings on the predicate, the scan copy, the corpus invariant and `measuredWhole`, and its section 11).
- **Issues:** #2365, #2249, #2344.
- **ADRs:** ADR 0074 (its amendment of 2026-11-30, and DX3 and DX4) · ADR 0193 (rule D) · ADR 0195 · ADR 0071.
- PdfPig 0.1.16, `ContentOrderTextExtractor.IsNewline`, `Letter.TextOrientation` and `Page.Rotation` (links rot).

## Amendment 2026-12-25 — a wrap before a capital, a digit or punctuation is joined where the page says the line goes on (#2349)

> **Provenance.** Written by the session that built it. Additive: D3's list of conditions and the first two *Residuals* are narrowed by D12–D15 and stay as they were written. Every measurement was made on 2026-12-25 with PdfPig 0.1.16 on invented CVs. No exported PDF is in the repository, because its metadata can name an author; the tests rebuild the measured geometry.

### Why

D3 (b) joins only before a lower-case letter, so "… från ungefär" / "40 till 12 per månad." was two scoring units, and A1 counted the digits on a fragment. D2's condition, that the next word did not fit, cannot carry the join alone. In twenty invented markerless lines printed at thirty widths, 114 of 473 authored line ends (24 %) did not fit the next line's first word either. So the wrap still has to have positive evidence, and there are now three more kinds of it.

### What the exporters write

| Exporter | List markers | Marked content |
|---|---|---|
| Chrome 159, `--print-to-pdf` (tagged by default) | `disc`, `circle` and `square` are painted paths, one per item, filled or stroked, in the letters' own coordinates; a number or a string marker is letters | One element per text node: the wrapped lines of one `li` or `p` share it; `<br>`, `<div>`, a flex cell and a bold run each start another; a line end under `white-space: pre-line` or `pre-wrap` does not |
| Chromium 159 through Playwright's `page.pdf()` (untagged by default) | The same paths | None |
| Word 16 (Microsoft 365), PDF export, tagged by default | Letters: level 1 `•`, level 2 the letter `o` in Courier New, level 3 `▪` | One element per paragraph run: wrapped lines share it, and so do lines parted by Shift+Enter |
| Word 16, exported without tags | The same letters | None |

Chrome's marker at 8, 9, 10, 10.5, 11 and 12 pt is 0.27–0.33 of the type size each way, its middle 0.23–0.30 above the baseline, and its gap to the text 7.5–8.25 pt at every size, so 0.69–0.94 of the type size. With `list-style-position: inside` the gap is 1.07. A CSS timeline dot of 8 px was 0.55 wide. Word's letter `o` stood 11.4 pt from its text, against a word space of about 2.5 pt.

### D12 (new) — A row of fields never runs on

A line that ends in a date (`DatePatterns.StripTrailingDate`), or that holds a gap wider than its own point size after its marker, is fields set beside each other. Three or more gaps of which the widest is at most twice the narrowest are justified text, not fields. A right-aligned date or town ends at the document's edge, so D2 holds for it whatever follows. D3 (a) and the evidence of D13–D15 therefore refuse such a line. D3 (a) had this defect before: a `•`-led timeline header with a right-aligned date was fused with the line under it. D3 (b) is unchanged.

### D13 (new) — A marker drawn beside a line opens an item, as a written one does

`PdfPageLines.WithDrawnMarkers` marks a line when a painted, non-clipping path stands beside it: at most the line's point size each way, neither side more than twice the other, its middle between the baseline and half a point size above it (a dot centred beside a wrapped item is no marker of the second line), and its right edge less than two point sizes left of the text. The two limits are relative to the line and hold the measured markers with a margin; they are not fitted to them. The page must be upright (D7 (b)).

- The next line opens an item when it has such a marker, so it is never joined, a lower-case one included.
- A drawn item's text indent is the line's own left. A wrap at that indent continues the item whatever it opens with, unless the two lines differ in point size, the next line opens or ends with a date range, or the PDF tags the two ends as different elements.
- A list number (`1.`) with a hanging indent is a marker of its own line under the same conditions as a drawn one, because it also leads a numbered header.
- Word's letter `o` is a marker when the gap after it is wider than two of the line's word spaces. It is known only to the join: `o` is also a Swedish word, and `CvLineShapes`' marker set is read without geometry.

### D14 (new) — Two lines in one marked-content element are one line, where the document never breaks a line inside an element

`PdfPageLines.WithElements` gives each line the innermost element with a marked-content identifier that holds its first letter, and the one that holds its last. When the seam's two ends share one, the wrap is joined, after a terminator too.

An authored line end inside an element is the second reading, and the document itself is asked whether it has any (`PdfLineJoiner.BreaksLinesInsideAnElement`). If the next line's first word would have fitted before the element's own widest line end, that line end is authored for certain, because the element's widest line cannot pass its column's edge. One such line end anywhere, and no element is evidence in that document.

**Two lines alone over their period are not joined by D13's drawn marker or by D14.** An employer above its role above the period (#2420) has that shape, and a long employer line leaves no room for the role. Joined, the role was read as part of the employer. The refusal asks that the period stands alone on the third line, at the left edge the first two share. A bullet's last line above the next entry's period does not have it, because the bullet's text is indented.

### D15 (new) — A line whose own text is unfinished goes on

The line ends in a comma, holds an open parenthesis, or ends in a word of `pdf-unfinished-line-endings.v1.json` (version 1, Swedish and English, matched whole and in lower case); the next line starts at the same left or at the item's text indent, in the same point size, and is not dated.

Of the 264 wraps before a capital or a digit in the sweep above, a comma covered 31 and the listed words 64 ("och", "samt", "hos", "and", "the"), and no authored line end was joined. "ungefär" is on the list from the wrap #2349 was filed for. A preposition ended another 97, but those are also verb particles that properly end a line ("hjälpte till", "satte på"), so they are left out. A word joins the list when a measurement shows it at such a line end, not because it belongs to the same class.

### D16 (new) — Neither reading can cost the measurement

The shapes and the elements are read after the lines are aligned, each behind its own catch: a failure leaves the measured lines as they were, and D3 joins as before. Both run in the reader process under its limits (`PdfReaderLimits`). A page whose candidate shapes times its lines pass 1,000,000 is read without drawn markers. The walk over nested elements keeps its own stack. Nothing new crosses to the host: `CvLineProvenance` and `PdfReaderAnswer` are unchanged.

### Personnummer

The scan reads the joined text and never reads across a line end (ADR 0134). D12 and D13 refuse some seams D3 (a) joined, and a number the layout split there would no longer be found. So such a seam, at the text indent of an item with a written marker, is joined before any refusal when the two lines together hold a personnummer that neither holds alone, by the scanner's own date and checksum test. A number the layout split in prose is not found, as before: joining it would be the line-break bridge ADR 0134 refuses.

Replacing a line end with a space cannot hide a candidate the scan found on either line, and can reveal a number the layout had split. `PdfLineJoinerTests.ReplacingALineEndWithASpace_NeverHidesAPersonnummerCandidate` holds it over every written form the scanner reads.

### Residuals

- **A markerless, untagged line that breaks between two finished words before a capital or a digit stays split.** Nothing on the page tells it from two authored lines. This is the limit of #2349, in prose and in lists.
- **In a document whose only authored line ends inside elements all lie within one word of the edge, D14 joins them.**
- **A document that shows one authored line end inside an element gets nothing from D14,** its true wraps included. Two columns set with CSS `columns` read as such a document.
- **A column narrower than the document's widest line still never joins** (D2), tagged or not.
- **A wrapped line that returns to its marker's left** (`list-style-position: inside`) is not at the text indent, so an untagged one stays split before a capital.
- **In a tagged PDF, a wrap in a drawn item that falls exactly where a bold run starts or ends** joins two elements, so before a capital it stays split.
- **A wrapped one-line text directly over a period at its own left edge stays split,** before a capital or a digit, unless its own words are unfinished (D15).
- **A bullet line that ends in a year is not continued at its text indent before a capital or a digit** (D12). Before a lower-case letter it still is.
- **A tail that opens with a dash, a hyphen, an asterisk or a middle dot before a space stays split,** whatever evidence the line has. So does any other glyph of `CvLineShapes`' marker set. It has the shape of a new item, so a Swedish sentence dash that lands first on the new line is not joined.
- **A tail that is a year alone, or that opens or ends with a date range, stays split** beside a drawn marker or a list number, in a shared element and after unfinished text (`IsDated`). An entry's date line has that shape. Under a written marker (`•`) such a tail is joined at the text indent, unless D12 refuses the line above it.
- **Two items in a list with neither markers nor tags are joined when the first ends in a comma and the second's first word would not have fitted after it** (D15). An open parenthesis or a listed word at the end does the same. None of the sweep's 114 authored line ends that did not fit was of this kind, so its 0 joined line ends do not rule it out.
- **An untagged header with a drawn dot, no date and no tab, that ends within one word of the edge, joins an undated line under it at the same left.**
- **Word's `o` is still text to every reader after the join:** the segmenter does not see a list item, and the review reads `o` as the bullet's first word. A drawn marker is not told to the segmenter either.
- **Not measured:** Google Docs beyond the first list level (2026-11-27), LibreOffice, Canva, Safari and Firefox. An exporter that neither tags nor draws a marker as above reads as before.
- **CVs already imported keep their text.** Only a new upload is read this way.

### Alternatives considered

- **"Did not fit" alone.** Rejected on the measurement above.
- **The document's own line spacing as evidence.** Not built. It needs a vertical threshold, and it is inert where a list sets its items as tightly as its lines.
- **`o` in the shared marker set.** Rejected: that set is read without geometry, and every line that starts with the word "o" would be a bullet.
- **Trusting a shared element always.** Rejected: Word's Shift+Enter and `pre-line` break lines inside one.

---

## Amendment 2026-12-25 (#2465) — a Word list item is known to be one: the flag travels beside the line, and the segmenter reads it

**Status:** Accepted 2026-12-25 (main session of epic #2556, on `architect`'s direction of the same day).
**Replaces:** "A DOCX carries none" under D4, and the alternative "`w:numPr` provenance in the DOCX reader: not built".

### Why

Word draws a list item's bullet or number itself, so the text the reader gives holds neither. A list below a blank line then has nothing that tells it from a job: "Testade betalflöden" over "Byggde testmiljö" was saved as a job with that title at that employer. The same CV exported to PDF reads right, because the export writes the mark as text. This happens today in a Word file whose empty paragraphs carry formatting, since those give blank lines.

### D17 — What a list item is (`DocxListItems`)

- **A paragraph that names a list.** `w:numPr` with a list number above 0, on the paragraph (Word's bullet and number buttons) or in its paragraph style, through `w:basedOn` (Word's list styles). What the paragraph says goes before its style, and a style before the one it builds on. Number 0 takes the paragraph out of its list. A `w:numPr` without a number inherits it.
- **Not** a paragraph with an outline level of 0 to 8, of its own or from its style: that is a numbered heading. Not what stands under `w:pPrChange`: those are the properties the paragraph had before a tracked change. Not the style name `ListParagraph` alone.
- **A numbered list counts like a bulleted one.** Which of them it is, and what the mark looks like, stands in `numbering.xml`, which is not read. So a paragraph also counts when its list draws no mark (the number format "none", or a list the file does not define). Reading the format would open one more part of an attacker's file, for a layout that the writer still chose as a list. No mark and no number is written to the text, so the user's text stays the user's.
- **A line is a list line when its first character belongs to such a paragraph.** A line after a break inside an item is one; a text box's paragraphs answer for themselves.
- **`styles.xml` is read last from the shared byte budget**, so it takes nothing from what the personnummer scan reads, and only when a paragraph with text names a style. A part that is missing, damaged or past the budget says nothing: then only what the paragraph itself says counts. A chain of more than 32 styles, or a circle, puts nothing in a list. A style name longer than 253 characters, the most Word allows, is read as no style, so the time to read the file does not grow with the length of a name.

### D18 — It travels as provenance (extends D4)

`CvLineProvenance` has a fourth member, `IsListItem`, false for every PDF line. A DOCX with a list item carries one entry per line of `RawText`; one without carries `None`, as before. The reader process writes it as one byte per line. It is still held in memory only, never persisted and never logged. `RawText`, `AuxiliaryText` and `RevisionText` are unchanged, so the personnummer scan reads the same text.

### D19 — How the segmenter reads it (extends ADR 0193 D3 as amended 2026-11-29)

1. **Between blank lines.** In a typed section, a run of undated list items continues the entry above it (rule 5). The run may open with the label or the sentences the items stand under. A line there that can head an entry is no sentence, whatever mark ends it: one that holds a period or ends in a year ("Kock - egen firma 2015-2018:"), two fields before a colon, two fields before a full stop where a vocabulary knows the employer or where a dash, a bar or " @ " stands between them and the second is written as a name, an abbreviation ("Vik. adj."), any line directly above an organisation or a school, and in an education any line at all, unless it is the entry's own label ("Kurser:"): `Gymnasium:` over `• Provgymnasiet` is a degree and its school, and no vocabulary need know the school. The rule asks which section it is in here and for a list over a line, below. The entry above has to hold a period, because under an undated entry a list can be the next undated entry. A line of it is dated, or it holds a period that dates no line, below.

   **Two rules of 2026-12-27 ask for more of the entry above:** a list over a line that is no item, and a period that dates no line. It names both a role and an employer, or a degree and a school: "Frilansfotograf" over "2018 - 2023" names one, and what stands after the comma in "Frilansfotograf, Göteborg" or "Frilansfotograf, heltid" is no employer: a known town, or a name in small letters, which costs "Säljare, egen firma" its list. A town no vocabulary knows and "Heltid" with a capital letter count as one. A period that dates no line is left out when that is asked: "Frilansfotograf (HT15 - VT18)" names one. The names are read from the lines the entry will have, and a line above it is none of them: `Konsultuppdrag:` / `Exempel AB, Göteborg` / `2020 - 2023` is a job without a role. Without both names a job cannot be saved, and the list may be all that is. So it is with a name longer than a saved job can hold, and that is asked of the check the save itself uses. The rules are not asked either in a section that holds a middle dot on any line, a header (`Montör · Exempel AB`) or a detail (`Verktyg: Excel · SAP`): ADR 0193 can read such a section both with the dot and with a dash for it, and keeps the second reading only when nothing else moves between the two. A CV where that leaves a dot in a name is read once more as it stands, and there they are asked. Where a condition is missing, the list reads as it did before the two rules.

   *A list over a line that is no item.* In a job with a dated line, any other line may stand below the first item ("Arbetade nära kunden", "Verktyg: Azure, Jira") when that item and the line directly below it both open as a task does. Such a line opens with a word before another in small letters, and the word has one of these endings: -ade, -lde, -rde, -dde, -jde, -vde, -gde, -kte, -pte or -ötte ("Testade betalflöden", "Körde truck"). Before -ade stand at least three letters, so "Ökade försäljningen" is not read. Words in -grade, -cade, -fogde, -herde and -garde are left out because nouns end so, and with them "Vägrade kunder". Many verbs have none of the endings ("Skrev", "Tog", "Löste", "Satte"), and few nouns have one, so most lists over a line are left as they were. The run opens with that item: a line above it can be an undated job's header, whatever mark ends it (`Kock - egen firma.`, `Extrajobb i butik:`). The cost is that a list under `Arbetsuppgifter:` stays a false job when a loose line in it is neither a sentence nor a label. "Arbetade som vårdbiträde" is a role, "Skövde bostäder" opens with a town, and a first item that names an organisation is no task. Neither is a first item that the field reader splits in two: `• Blandade uppdrag - egen firma` is a job on one line. That costs the lists that open with a task holding a comma, "på", "hos" or a dash ("Testade kort, swish och kontanter", "Arbetade på lager"): 30 of 30 such layouts keep their false job. A run of sentences alone is no such list. It is the text of the entry above as before, and what stands below it is asked as if it were not there. Two lines are asked because a role or an employer that ends so ("Blandade uppdrag", "Fjärde maskinist") has the other one below it. The run is left when a line that is no item can head an entry or names an organisation, and when two such lines follow each other and neither is a sentence: `Säljare` / `Provhuset` under a list is the next undated job. A list below the run is asked as under an undated entry, so the next undated job stays a job.

   *A period that dates no line.* The first line holds a range ("Testledare, Exempel AB (2020 - 2023)", "2020 - 2023 Testledare, Exempel AB") or another period of rule 3, or two fields and a year. Or the second line does under a role alone ("Exempel AB (2020 - 2023)"). Or one of the next three opens with such a period, alone or before a comma ("Sommaren 2019", "Sept-Dec 2019", "2020 - 2023, Göteborg"). `Kurs HT15 - VT16`, `Ledde 2019 - 2020 ett team` and a telephone number under an undated job are details. A list over a line that is no item is left as it was here: an undated job over such a line would be lost under these headers too.
2. **Above a later header in the same run.** Two or more undated list items directly above a line that is no list item, and that starts a dated entry, are text. In a section whose first entry has its period above its header, one item above the next period is enough, unless it stands directly under a sentence or a label. When a run opens with them they belong to the entry before, under the same condition on that entry. ADR 0193 D3's rule 3 gives such lines to the entry below them; a list item is evidence that they are the text of the one above. Items further down in a run are text only where a line above them holds a date: without one the entry they stand in is not known, and a line below them ("Testledning, Provkunden 2021 - 2022") could be an assignment inside it.
3. **An item that can be the role or the employer of the entry it stands in or above is left as it is**, which is #2249's rule: where a boundary has two readings, it is not cut. The same holds where nothing shows that a drawn item is text, or that another entry starts below it. The run is then read as before.
   - A list opens an entry when its first item holds two header fields, the second with a capital letter ("Testare, Prov AB") or an organisation; when its first two items are a role over an employer or a degree over a school, or the other way round, as the vocabularies read them; when its second item holds two such fields under an item of one field (`• Säljare` / `• Provhuset, Provstad`), whatever the vocabularies know; when its first item is an abbreviated degree ("Fil. kand."); when any item holds a period; or when one of its first four items holds a year, because an entry has four fields. Two fields before a colon ("Teknik: Java, Azure") are a label and its text.
   - A period in an item is a range of dates or years, two years, a term or a season in its definite form with its year ("HT09 - VT12", "Sommaren 2019", "Hösten 09"), a month with its year ("aug 15 - jun 18"), years and months in one number ("201506-201806"), or four digits or more and no letter ("09/10 - 11/12", "15-18"). A form outside these ("från 09 till 12", "06/15 - nu", "Sommar 15") is not known to be a period, and the item reads as any other.
   - A line below the items heads an entry when it is dated or stands over its period, holds two fields of which the second is written as a name or an organisation, has no colon and is no sentence. A known place as the second field ("Kista, Stockholm", "Heltid - Göteborg") shows a header only beside an organisation. The line below a period is asked the same, where the period stands first. Over two lines neither holds a colon, and where the second holds two fields its second is written as a name or an organisation. A place there is not asked about: `Avdelning Nord` / `Heltid, Göteborg` has the form of `Säljare` / `Provhuset, Malmö`.
   - The item directly above "Prov AB, Göteborg" or "Prov AB - Göteborg" can be its role, unless the item has a mark in its text. The items further up cannot. Above "Prov AB, Säljare" no item can.
   - Two fields before a colon, a comma or a semicolon, the second a name ("Säljare - Provhuset:"), are a header over a list and no label. A sentence can hold two such fields, so before a full stop they are one only where a vocabulary knows the employer, or where a dash, a bar or " @ " stands between them. A sentence of that form ("Ansvar för drift - Azure.") is left as a header too.
   - A line that is a known place, or opens with one ("Göteborg, Sverige"), tells where the entry above it was and is no header, so the items above it are left.
   - A role over its employer, on two lines, is found as a header only where the items above it open their run. Further down it stays in the entry above, with the items.
   - One item alone above a header can be the role over a team or an employer (`• Utvecklare` / `Team Väst` / `Prov AB`), whatever the vocabularies know of the lines below it.
   - The item directly under a period can be the header of the entry the period opens, and the item directly under a role written alone can be its employer. The item directly under an employer or a school with its town or unit and the period ("Exempel AB, Göteborg 2020 - 2023") can be the role or the degree.
   - A header whose period line holds more than the saved period ("2009 - 2012 (180 hp)", "2010 - 2012 (deltid)"), or a period that is not read ("2009/10 - 2011/12"), is not cut out because of the list above it. The entry would keep the period and drop the rest of the line. Where the list has no part in the cut, that loss is as before. The same holds for a header that ends in a year of its own ("Säljare, Provhuset 2018"), above or under its period, also with words in brackets after it ("2018 - 2019 (vikariat)"), where the entry would keep the period and drop the year. It holds for the second of two lines too: a role under its school there ("Exempeluniversitetet" / "Lärare 2016") would lose its year. An employer ("Testare" / "Prov AB 2016") would keep it, and is left as before by the same condition. A role with a year or a period of its own under its employer and the period ("Exempeluniversitetet, Juridiska institutionen 2012 - 2015" / "Lärare 2016"), and an item with a year that could be the role of the header below it ("Bytte system 2019" as the fifth item), are left too.
   - A single line with a period at its end or below it does not show whether it is a role or an employer, so the items above it are left. A period starts an entry only in a section whose first entry is written with its period above its header.
4. **As a header's line.** An item read as text by 1 or 2 is not taken as a header's role, employer or upper line.
5. **In an education.** Inside one education, only a mark in the text shows which lines are its header, its period and its details, as before. A mark that Word draws has a say in two places. Items above the next education's header are text by 2, so that education starts at its own header. And a list after a blank line is kept under the user's own heading, not as the text of the education above it, when it holds an item that is no sentence, because the first item can be a degree. Under the education's own label ("Kurser:") the list is its text, as before. A list under any other line, and one that opens with an item and also holds a line that is no item, is left as it is by 1.

   Letting the drawn mark answer the questions inside an education as well was built and measured, and refused: it cut the education's own period, its school or a detail ("Examen 2015", "Praktik på Exempel AB") into an entry of its own.

The promise that a mark in the text reads as before holds per section: one Word list item turns these rules on for its whole section, also for the lines in it that have the mark in their text.

A dated list item is a header, as before. Headings are read before entries, so a heading written as a list item is not touched.

### Known limits

Each reads in another way than before Word lists were known, and has a test row in `DocxListSegmentationTests` that holds both readings and says which is better. Most read worse. The numbers are those `WordListMeasurementTests` counts by. `•` is a list item, `/` a line end, and "below" means below a dated entry and a blank line.

**An undated entry as list items has the form of duties.** Nothing on the page tells them apart, and the text is kept. All of these read worse than before, except the third.

- **Limit 1.** `• Testare` / `• Provhuset` below a job, with an employer no vocabulary knows, becomes text in that job, also where that job has its period in a form that dates no line (in brackets, first on its line, a year, a season). So does every such entry after a blank line, up to the next one that is dated or no list. Only the first two items are asked for a known employer, so `• Säljare` / `• Heltid` / `• Prov AB` does too. So does the employer first (`• Provhuset` / `• Säljare`), a role alone (`• Volontär i Röda Korset`, `• Testare` / blank / its employer), a second field with a small letter or a digit (`• Kock - egen firma`, `• Butiksbiträde, 24-Provbutiken`), the same below a leave (`Föräldraledig 2019 - 2020`), an entry whose only year stands on its fifth line or further down (`• Examen 2012`), one with a period in a form the rule does not know (`• från 09 till 12`), a plain header with a comma or a word between its fields that ends in a full stop over its list, where no vocabulary knows the employer (`Säljare, Provhuset.`), one that ends in any mark where the employer has a small letter or opens with a digit (`Kock - egen firma:`, `Kock - egen firma.`, `Butiksbiträde - 24-Provbutiken.`), and a role that ends in a colon, a comma or a full stop over an employer no vocabulary knows (`Butiksbiträde:`, `Säljare,` or `Vikarierande säljare.` / `• Provhuset`), which read as a sentence or a label. In an education, `• Gymnasieexamen` / `• Provgymnasiet` is kept under the user's own heading.
- **Limit 2. A CV can be held back by this.** Where that undated entry was the only one with all the fields an automatic save asks for, nothing is left to save, and the user reviews the import instead.
- `Frilansfotograf` / `2018 - 2023` with a list of tasks below it is held back too, and reads better: the job saved before was two of the tasks, and there never was a whole one.
- **Limit 1, a list over a line.** An undated job as list items whose first two lines both open as a task does (`• Fairtrade ambassadör` / `Arbetade i butik`) becomes text in the job above when no employer is written, when the employer is the third item or a later one (`• Blandade uppdrag` / `• Sålde kläder` / `• Prov AB`, known or not), when it is a plain line that no vocabulary knows directly below two or more items (`• Blandade uppdrag` / `• Sålde kläder` / `• Lagade mat` / `Provhuset`) or below a plain task line that ends in a full stop (`• Blandade uppdrag` / `Sålde kläder.` / `Provhuset`), or when its name opens as a task too (`• Blandade uppdrag` / `• Tilde design`). Any other employer among the first two items, a plain line that names a known organisation and a plain employer below a plain task line without a full stop keep the job. This is a loss of the rule of 2026-12-27: before it, a run that opens with an item and holds a line that is no item was left as it was.
- **Limit 1, a heading.** A numbered heading that no vocabulary knows (`• Tidigare anställningar`, `• Volontärarbete`), set apart, is a role alone by its form and becomes text in the job above. Before, the line was the title of a job without an employer, which the user saw as a line of its own in the review. An automatic save leaves out a job without an employer, so there the line was kept under the user's heading and is now text in the wrong job.

**Items above another entry's header.**

- **Limit 3.** `• Testare` / `• Heltid` over a team and its employer and then the period: the items become text in the job above. Over `Team Väst, Prov AB` they were text in the job below, and so was the role in `• Testare` / `• Team Väst` over `Prov AB, Göteborg`. Over `Team Väst` / `Prov AB`, on two lines, the role was that job's title, and it is lost. A role as one item below a list, over its employer with a team (`• Säljare` / `Prov AB, Team Öst`), was text in the job above and still is, but the line below it is now a job of its own with the team as its title or its employer. Before, that whole job was text in the one above.
- **Limit 3, with a duty.** `• Testade betalflöden` / `• Testare` over a team and its employer: the role goes to the job above with the duty. Over `Team Väst` / `Prov AB` this reads better than before, when the duty was the title and the role the employer. Over `Team Väst, Prov AB`, and over `Team Väst` / `Prov AB, Göteborg`, the duty is now right and the role wrong, where it was the other way round.
- **Limit 4.** `• Testare` / `• Provhuset` below an entry, over a plain line of two fields where the second has a capital letter and neither is a known place (`Oslo, Norge`; `Heltid, Distans`; `Samhällsprogrammet, Ekonomi`), or over two plain lines (`Avdelning Nord` / `Heltid`), and then the period, or over the period and then the plain line in a section written with its period first: the plain line is read as the header. The two items become text in the job above, or are kept under the heading in an education. On one line a Swedish town as the whole second field, a second field with a small letter, and a colon do not do this. On two lines a line that opens with a Swedish town, two fields of which the second has a small letter, and a colon in either line do not. A town that ends the second line (`Avdelning Nord` / `Heltid, Göteborg`; `Samhällsprogrammet` / `Distans, Göteborg`) or stands as the third field of one (`Heltid, Avdelning Nord, Göteborg`), and a second line of one field with a small letter (`heltid`, `halva veckan`), do. In a section written with its period first, `• Gymnasieexamen` over its period and `Provgymnasiet, Kista`, a town no vocabulary knows, does it with one item: the school is saved as a degree at the town. So does `• Säljare` over its period and `Provhuset, Kista`: the employer is saved as a title at the town. The measurement does not hold that form.
- **Limit 5.** An entry with a period of its own on a plain line inside another entry whose text is a list: an assignment (`Uppdrag hos Provmyndigheten 2021 - 2022`) is read as a job, and a placement (`LIA, Provhuset`), studies abroad (`Utbytesstudier, London 2014 - 2015`) or a school and a town no vocabulary knows (`Provgymnasiet, Kista`) as an education. With the marks in the text they are so already.
- **Limit 6.** `• Byggde testmiljö, labb` over a header is read as a job with and without this rule. A list below it is now text in that false job, where it was a second one, which is better.

**What the rule leaves as it was.** Where rule 3 leaves a list, a false job can remain: a list under an undated job, one item directly above the next header, a list over a line that is no item when its first two lines do not both open as a task does (`• Ansvar för kassan` or `• Skrev testfall` over `Arbetade nära kunden`), such a list with a first item that holds two fields (`• Arbetade på lager`), or under a line of its own (`Arbetsuppgifter:`), a list over a line that is no item below an entry whose period dates no line, a list by either rule of 2026-12-27 in a section with a middle dot on any line or below an entry that cannot be saved, a list whose first item reads as a job ("Testade betalflöden, Swish"), a list under a sentence or a label where a later item does so ("Java, Azure" under `Arbetsuppgifter:`), a list under a line of two fields that ends in a colon or names a known employer (`Uppdrag hos Provmyndigheten:`), or has a dash and then a capital letter (`Ansvar för drift - Azure och nätverk.`), a list above a header with a year at its end, a list above a period with "Prov AB, Göteborg" under it, and in an education a list under a plain line that is not its own label (`Innehåll:` / `• Kurs i handel`, `Läste med inriktning mot handel.` / `• Kurs i handel`), which has the form of a degree over its school. These are forms where a false job can stay. In some layouts they do read better: one item, or the first of two, above the next period where the period stands first, and a list under a sentence after a blank line. Text without a list below a header that is a list item, and the free sections, where a blank line is the only boundary, are not changed.

### Evidence

Measured 2026-12-26 on invented CVs, every layout weighted equally, so these are not shares of real CVs. "A right field is lost" means that a role, employer, school, period or line of text that was saved in the right entry before no longer is. `WordListMeasurementTests` holds the measurement with exact counts, on every 23rd pair of headers. With `Every = 1` it gives the number of layouts, those that read better with nothing worse, those that lose a right field, a word in no field, and the CVs held back. The other numbers in the first two rows, the mixed CVs, the CVs with the marks in the text and the flag come from programs that are not in the repository. The row for CVs with the marks in the text was run on the rule as it stood at 394112638. What came after is asked only of a section with a Word list. The rule of 2026-12-27 for a list over a line, which the table calls "the rule of 2026-12-27", was measured against the rule before it on every layout in the first two rows: 416 jobs read otherwise, all of them better, and no CV more is held back. No header in those rows holds a period that dates no line.

| What | Reading |
|---|---|
| Jobs, 650 500 layouts (33 forms of a header, every choice of which header lines are list items, lists of duties with and without two-word items, sentences or a label, known and unknown employers, blank lines or none) | 175 270 better with nothing that reads worse, 416 of them by the rule of 2026-12-27. A right field is lost in 2 930, all of them an undated job as list items below a dated one. Lines standing in the wrong entry 1 690 463 to 1 507 333, entries that are not in the CV 432 930 to 183 958, whole CVs right 88 881 to 126 984 |
| Educations, 195 108 layouts of the same kind (21 forms) | 28 274 better. A right field is lost in 704, all of them the same limit. Entries that are not in the CV 108 744 to 73 872. Whole CVs right 29 509 to 29 675 |
| Layouts that the reads of earlier versions found, 7 660 jobs and 7 196 educations (detail lines before the period, two header forms in one section, headers that end in a mark over their list, the period first with a detail under it, short years, a role over its scope or team, an entry of its own inside another) | 657 and 700 better. A right field is lost in 330 and 114, each of them a known limit above. A false entry more in 108 and 104, all under limits 3, 4 and 5 |
| A list with a line that is no item, or an undated entry as list items over such a line, some with names that end as a verb does, 8 784 jobs and 912 educations | 48 and 0 better, of which 6 read so before the rule of 2026-12-27 too. A right field is lost in 240 jobs, all by that rule and all the limit "a list over a line": here both the role and the employer end so (`• Blandade uppdrag` / `• Tilde design`). No CV more is held back, and none can be: the entry above always names both |
| A list with a line that is no item below an entry without an employer or a school, 648 jobs and 648 educations | 27 and 0 better, and 9 jobs more held back, all of them a list under its label. The rule of 2026-12-27 reads 0 of them differently |
| The same list below an entry with a line above its header that ends in a mark (`Konsultuppdrag:` / `Exempel AB, Göteborg`), 672 jobs and 672 educations | 84 and 0 better, 28 of them without the rule of 2026-12-27 too. 4 jobs more held back, all of them a list under a label or a sentence, and none by that rule. With the names read from the whole run it was 28 |
| An undated entry with its header as a plain line, with and without a mark at its end, over a list with a loose line, 6 048 jobs and 3 960 educations | 0 better. A right field is lost in 321 jobs, limit 1, none of them by the rule of 2026-12-27. When that rule could take a list below such a line it was 564, and the rule read 56 more layouts better in the rows above |
| A list under a job where the items, the loose line or both end in full stops, a second list below it and then a dated job or none, 2 400 jobs | 1 728 better. By the rule of 2026-12-27, 1 128 read otherwise, each with a false job fewer or more of the list in its own job. No field, line of text or saved CV is lost |
| A list below an entry whose period dates no line (in brackets, first on the line, a year or a season), 1 560 jobs and 1 200 educations | 700 and 300 better. A right field is lost in 160 and 100, all of them limit 1: the next entry is undated and written as list items. The entry above is right in every one of them, by ADR 0193's amendment of 2026-12-27. No CV more is held back |
| A list with a line that is no item, or an undated entry as list items over such a line, below an entry whose period dates no line, 17 568 jobs and 1 824 educations | 12 and 0 better. No right field is lost. The rule for a list over a line is not asked here: with it, 120 more jobs in the row above would read better and 480 undated jobs in this one would be lost |
| A list below an entry without an employer or a school, its period in a form that dates no line, 1 026 jobs and 936 educations | 0 read differently |
| Lists below headers with a middle dot, 2 400 jobs and 2 256 educations | 1 120 and 906 better, none of them by the rule of 2026-12-27, which reads 0 of them differently. No right field is lost. 2 educations more are held back by ADR 0193's amendment of 2026-12-27: their only full entry was two courses in a list |
| A word that stands in fewer places than before, and fewer than it was written, all layouts above | 0 |
| Mixed CVs, 40 000 drawn at random (two to four entries, forms of a period with terms, short years, school years and a qualifier after it, town, unit and scope lines, labels, sentences, assignments, a list above the first entry) | Run before the rule of 2026-12-27, and not again with it. Jobs: 860 better, a right field lost in 61. Educations: 263 better, lost in 35. Of the 96, 82 are an undated entry as list items, 13 an entry of its own inside another and 1 a town abroad |
| A CV held back where one was saved before | 2 272 of the job layouts and 248 of the educations. In 252 and 42 of them an entry with the right role and employer was saved before. In the rest it was a false entry, or one with its fields missing or in the wrong place |
| CVs with the marks in the text, 3 382 432 | 0 read differently |
| CVs without a list, 40 000 | 0 read differently |
| The flag against an oracle, 100 000 generated documents | 106 150 lines judged, 0 wrong, 15 745 not judged |
| The text and the scan against the reader without the flag, the same documents | identical |

### Alternatives considered

- **Leave a drawn list alone when its first item holds two fields with a small second letter** ("Kassa, lager"). Refused: such an item is most often a duty. Nothing in the form tells it from "Kock - egen firma".
- **Write "• " into the text.** Refused: `RawText` is the user's text, a numbered list would get a mark it does not have, and a heading written as a list item is no longer found. Written before every item it made 220 of 336 layouts with headings in a list worse.
- **Leave out the blank line above a list, in the reader.** Refused: 274 of 3 360 layouts worse. An education has no description, so the list text under one reached no saved field. It also puts the question of which entry a line belongs to in the extractor.

## Amendment 2026-12-27 (#2556) — the provenance stays in the reader process

Changes D4 on transport. The process that extracts the text now also segments it (ADR 0197, Amendment 2026-12-27), so the provenance is read where it is made and is no part of what that process returns. In the host `CvExtractionResult.Provenance` is `None`. `ExtractionProvenanceStaysAtImportTests` allows two folders, `Application/Resumes/Abstractions` and `Infrastructure/Resumes/Parsing`, and refuses the type that writes the answer.
