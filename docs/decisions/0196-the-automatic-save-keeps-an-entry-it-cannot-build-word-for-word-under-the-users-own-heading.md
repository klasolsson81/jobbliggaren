# ADR 0196 — The automatic save keeps an entry the Domain cannot build word for word under the user's own heading: each parsed entry carries its heading and place, one router ahead of the mapper moves it, a kind is never emptied, and the review abstains where the moved text may refute it

**Date:** 2026-12-01
**Status:** Accepted 2026-12-01 (the binding ruling of `senior-cto-advisor` and Klas's answers named under *Deciders*). Klas approved the layout-corpus diff and the notice on 2026-12-01, verbatim under *Klas's answers*.
**Deciders:** Klas Olsson (controller and product owner), by his answers of 2026-11-29 and 2026-12-01, verbatim under *Klas's answers* ·
`senior-cto-advisor` (binding ruling R1–R10 of 2026-12-01, `docs/reviews/2026-12-01-2357-senior-cto-advisor.md`, which builds on his binds of 2026-08-02, `docs/reviews/2026-08-02-1060-d3-beta3-cto.md` (§2, §3, §4.4, §6) and `docs/reviews/2026-08-02-1060-d3-next-cto.md` (§5.1, §6), the latter two held in the main checkout only; report-only, local and gitignored; the rulings' labels are their own and are not this ADR's D1–D9) ·
`dotnet-architect` (pre-code pass of 2026-12-01, `docs/reviews/2026-12-01-2357-dotnet-architect-precode.md`, and the scoped consult on the A4 seam, `docs/reviews/2026-12-01-2357-dotnet-architect-a4-seam.md`; report-only, local and gitignored)
**Amends:** nothing formally; 0193 and 0194 each get a dated pointer to this ADR and no text above it changes. It builds what ADR 0193's amendment (D4, "What this leaves") and ADR 0194's amendment (D4) name as #2357's. It carries bind 1 and bind 4 of the 2026-08-02 binds in the form `senior-cto-advisor` restated them (D2, D7).
**Related:** [#2357](https://github.com/klasolsson81/jobbliggaren/issues/2357) (β-4 of #1060; the PR closes it) · #1060 · #2358 (an education's own detail lines) · ADR 0071 (deterministic CV engines, no AI) · ADR 0093 (§D8) · ADR 0095 (D-D, expand/contract) · ADR 0109 (§1, §3) · ADR 0193 (D3, D4 and their amendment) · ADR 0194 (D4 and its amendment) · ADR 0195 (the precedent for a change-reason of its own)
**Measured against:** branch `feat/2357-beta4-router` in the worktree `C:/DOTNET-UTB/JobbPilot/.claude/worktrees/resume-router-incomplete-content-948a77`, head `9751f5f68`, read on 2026-12-01. The readings under *Evidence* are the driving session's and are cited by the short hash of the commit message that records them.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. Klas's answers are quoted as the brief gives them. The code facts were read at the head named above. The readings, the red-first counts and the A4 probe are the driving session's, taken on synthetic CVs, and were not re-run for this ADR. The ruling files are gitignored local files, so what they decided is restated here and they are cited as local provenance. No `security-auditor` ruling is recorded here, because the brief names none. Every example is synthetic: invented people, employers and roles.
>
> **Numbering.** 0196 was checked free on 2026-12-01 by `adr-keeper` (`origin/main`, every worktree's `docs/decisions/`, the files of open PRs; no claim found). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190–0195).

---

## Context

The review is deterministic and uses no AI (ADR 0071). The segmenter reads each entry once, and the aggregate refuses an entry it cannot build through one authority, `ResumeEntryBuildability`. Until this ADR a single refused entry held back the whole CV at the automatic save.

1. **A CV held back for one entry.** ADR 0193's amendment (D4) records that a job with a title and no employer ("Målare" / "Bröderna Exempels Måleri." / "2020 – 2023") is held back on `Resume.ExperienceCompanyRequired`, and that its owner can fix it only by editing the file and uploading it again, because both routes of the retired review step answer "not found" (measured 2026-11-29). An education with no school or no degree is held back the same way. The design that saves such a CV, with the entry kept word for word under the user's own heading, was named #2357, β-4 of #1060's decomposition. Klas answered option (a) on 2026-11-29.
2. **The text is the user's own, and a free section holds it.** A free section keeps lines verbatim under a heading with no title. Routing material into one under the heading the user wrote, one section per heading occurrence, is ADR 0193 D3's form. What was missing was a carrier that takes the heading from the segmenter to the save, a per-entry question to ask the Domain, and a home for the decision.
3. **A job description over its cap.** ADR 0194's amendment (D4, addendum 6) keeps a job's description up to `Experience.DescriptionMaxLength` and says the lines past the cap are not saved, "routing them word for word is #2357's". Klas decided on 2026-12-01 that it rides in this PR.
4. **What the router does to the review.** A moved job's period is free text, which A4 does not read (ADR 0109 §1: free sections are outside `AllProse`). A4 could therefore assert a gap, or a single dated role, that the moved text refutes. This is a §5 CV-engine defect the PR itself would create (D8).
5. **Why its own ADR.** Klas wrote "ADR-tillägg". `senior-cto-advisor` ruled (R7) a new ADR with dated pointers in 0193 and 0194, because which entries the automatic save keeps structured is a different change-reason from how an entry header is read (0193) and how a description is read and capped (0194). It has its own consumers (`AutoPromoteGate`, both its callers, and the review) and its own Klas decisions. As an amendment it would sit under an entry-header title, where no reader looks for save policy. The notice to Klas says so, so that an override is conscious.

## Decision

**The automatic save keeps an entry the Domain cannot build, word for word, in a free section under the heading the user wrote, at the place the entry stood. One router in Application (D1) does it ahead of the mapper, on two facts each parsed entry carries from the segmenter: the verbatim heading of the occurrence it was read under and its place in that occurrence's section (D2). An entry moves when the Domain cannot build it and the aggregate could hold it as free text (D3), as one title-less entry, placed by that evidence (D4), and never when moving would empty its kind (D5; *lifted 2026-12-28, see the amendment at the end*). The lines of a job description past its cap move the same way (D6). An artifact stored before the carrier moves nothing (D7). The review abstains where the moved text may refute a verdict (D8), and the corpus publishes where every authored block lands (D9).**

### D1 — Home and call point: one router in Application, before the mapper and the guard

- `AutoPromoteEntryRouter.Route(ParsedResumeContent)` lives in `Application/Resumes/Common`. It is internal and pure, and returns the same instance when nothing moves. It is named for the auto-promote path, not for "unbuildable" entries, because D6 also moves the remainder of a buildable job (dotnet-architect; senior-cto-advisor R9).
- It runs in `AutoPromoteGate.Evaluate`, Tier 2, **before** `AutoPromoteContentMapper.ToContentDto` and **before** the DQ6 personnummer guard, so the guard scans the moved text. Both callers, `AutoPromoteParsedResumeCommandHandler` and `GetParsedResumeQueryHandler`, reach it through the gate, so the write path and its read side answer one question. The order is pinned on a state declared unreachable today (`Gate_APersonnummerOnlyInAMovedEntrysOwnLine_BlocksOnPersonnummerPresent`; AGENTS.md §5 `Tests:`): an artifact with headings, stored with a clean import-time scan and read after a scanner widening that flags its text. Only a widening landing after such an artifact was stored can produce it; #665 (`eec4c31f2`) is the precedent for that class, and `PersonnummerTextNormalizerTests.Scan_DoubleSeparatorNoSpace_FalseNegativeDirectly_FlaggedAfterNormalize` pins that today's scanner flags the form the test uses. The test asserts only that the gate then holds the CV back.
- **A content decision, not a projection** (the 2026-08-02 β-3 bind). The mapper's policies project every entry they are offered; the router decides what it is offered. Two change-reasons, two homes.
- **The router asks the Domain and re-types nothing.** It calls `ResumeEntryBuildability.Validate` on the entry the aggregate would see, through the mapper's own per-entry projections, `AutoPromoteContentMapper.ToExperienceDto`/`ToEducationDto` and `ResumeContentMapper.ToExperience`/`ToEducation`. They are the lambdas `ToContentDto` and `ToDomain` already applied, now named, with no assertion changed (`0f9a2b49b`). `ResumeEntryBuildability` guards null on both readers, which its own docblock required once an outer-layer caller exists.

### D2 — The carrier: each parsed entry says which heading it was read under and where it stood

- `ParsedExperience` and `ParsedEducation` gain two trailing optional members: `string? SectionHeading` and `int RoutedEntriesBefore`. The segmenter, the one writer, sets them in `TypedEntries` (an education's position is read after its `Above` lines are routed and before its `Below` lines) and sets 0 in `ReadPerRun`.
- `SectionHeading` is the heading of the occurrence the entry was read under, verbatim as `CvHeadingDetector.HeadingTextOf` reads the line, casing kept. `RoutedEntriesBefore` is position evidence relative to that occurrence's own free section: how many entries it already held when the entry was reached (ADR 0193 D3). It is read only with a non-null heading, and it is evidence, never a routing decision.
- **Why per entry (bind 1 as senior-cto-advisor R1 restated it, 2026-12-01).** Bind 1 had two per-kind heading parameters on `ParsedResumeContent`. Its reason was the shape, no dictionary keyed by an enum in the DEK-encrypted JSON, which has no `JsonStringEnumConverter`; a string on a record satisfies that reason. The grain was obsolete since #2347, which reads entries per occurrence. Two per-kind parameters would carry the first occurrence's heading and file an entry written under "Uppdrag" under "Anställningar", which is the engine asserting a heading the user did not write (ADR 0071). A per-occurrence list on `ParsedResumeContent` would couple two collections by index. The β-3 §3 objection to carrying Domain facts in the artifact does not fire: the field records a document fact, never a Domain verdict.
- **Why position evidence (R3, option A).** "Verbatim, in document order" is the contract for routed text (ADR 0071; ADR 0109 §3). Under Utbildning the segmenter has already routed `[lead][e1.Above][e1.Below…][e2.Above]…`; appending an education's own lines would put its degree line after its own detail and after the next education's detail, in a document sent to employers. One rule then serves both kinds, and it survives #2358 changing what is routed, because the producer computes it from its own list in the same pass.
- **Form.** The same expand half as `sections`, `preamble` and `Description` (ADR 0095 D-D): an additive trailing member of the encrypted JSON shadow. No migration and no DTO change, because nothing outside the router reads it. A stored entry without the keys deserialises with no heading and position 0 (`ParsedResumeContentBackCompatTests`, on the production serializer).
- **Pinned: the one writer never emits null.** The segmenter tests (`TypedEntryCarrierTests`) and a corpus test over every layout arm's real parse (`SectionHeadingCarrierCorpusTests`) assert a heading on every entry (R2; AGENTS.md §5 `Tests:`' form for a retired writer).

### D3 — Which entries move

An entry moves when **both** hold:

1. **The Domain cannot build it:** any per-entry failure of `ResumeEntryBuildability`, asked about the entry the aggregate sees (D1). No code string is filtered in Application and no predicate is re-typed. A job whose description is over the cap does not move whole, because the mapper cuts the description first (D6). A fitness function pins the premise: per-entry codes are declared only in `ResumeEntryBuildability` (`PerEntryBuildabilityCodeTests`, `7b0833c32`), because a per-entry check written inline in `ValidateContent` would refuse an entry the router was told is buildable and silently narrow routing. The trigger set in β-2 for it, a second caller, is met.
2. **The aggregate can hold it as free text:** its heading is present, not blank and at most `ResumeSection.HeadingMaxLength` (200); every line of its `RawText` is non-blank and passes `SectionEntry.LineFits`. `HeadingMaxLength` is named in this PR; the literal in `Resume.ValidateContent` now reads it. A typed heading is matched on its whitespace-collapsed form, so "Work" + 200 spaces + "experience" is read as Experience and exceeds 200 (measured 2026-12-01). `SectionEntry.LineFits` is one Domain predicate beside the cap and its measure, read by the router and by the description's cut (D6).

Otherwise the entry stays where it is and the CV is held back on that entry's own code, which the user can act on (R5). Routability covers every refusal a moved entry can meet, so a moved entry never turns a CV the user could fix into one held back on a free section's code.

### D4 — What a moved entry is, and where it goes

- **The entry.** Its `RawText` lines, verbatim and in document order, as one entry with no title: the engine never promotes a line to a title (ADR 0071). The mapper's split may save it as consecutive entries (*Accepted and known*). It goes under the entry's own `SectionHeading`, never under a heading the engine writes.
- **Placement (R4).** The `SectionHeading` is matched to `ParsedSection.Heading`, ordinal. Exactly one match: insert at `RoutedEntriesBefore` plus the entries already moved into that section. Two or more: join the first and append (`Gate_ARepeatedHeadingWhereBothOccurrencesHaveAnIntro_JoinsTheFirstSectionAtItsEnd_AcceptedAndKnown`). None: a new section after all existing ones, jobs before educations (`Gate_AJobAndAnEducationMovedIntoNewSections_PutTheJobsSectionFirst_AcceptedAndKnown`), each kind in entry order (`Gate_TwoJobsMovedUnderAHeadingWithNoSection_ShareOneSectionInDocumentOrder`). Entries moved into one section keep their document order (`Gate_TwoJobsMovedIntoTheirOccurrencesSection_KeepTheirDocumentOrderAfterTheLead`).
- **Why matching on text is safe.** `CvHeadingDetector` resolves a typed kind before it considers a free heading, so no free section can carry a typed heading's text, and each heading text maps to one kind.
- An offset past the matched section's count is declared unreachable, because one producer writes both in one pass; the router appends rather than loses the entry.

### D5 — The floors: moving never empties a kind

*Lifted 2026-12-28 (#2556); see the amendment at the end.*

When no entry of a kind would remain, none of that kind moves, and the aggregate refuses the CV with the code it refused it with before. It is read causally: a kind with no entries to begin with has no floor (`Gate_AnEducationInACvWithNoExperienceSection_IsMoved_TheFloorIsCausal`).

- **Experience.** Bind 6 of 2026-08-02: a promote whose structured Experience list would be empty after routing leaves `LatestRole` null and the match profile's title dimension empty. Klas, 2026-11-29, option (a): "a CV whose only job would be moved this way is still held back". *Note 2026-12-24 (#1871):* the title dimension is retired (ADR 0076, amendment 2026-12-24). The floor stands for `LatestRole`, which the CV list shows.
- **Education.** Klas, 2026-12-01: "Håll tillbaka CV:t (Rek.)". The ground: B1 (`StructureRules`) and A10 (`ContentRules`) would otherwise Fail a saved CV for a missing education the text holds.
- **A CV with jobs moved and its only education held back now reports the education code.** A CV that failed in both kinds reported the first experience code before; the logged `blockDetail` changes value for that shape, and the pin makes it deliberate (`Gate_JobsMovedButTheOnlyEducationHeldBack_ReportsTheEducationsCode`).

### D6 — The lines past a job description's cap (closes ADR 0194 D4's residual)

- `AutoPromoteContentMapper.CutDescription` is the one cut, returning `Kept` and `Movable`. The mapper keeps `Kept` exactly as before: the longest leading run of whole lines whose joined text fits `Experience.DescriptionMaxLength`. `Movable` is the leading run of the lines past the cut that each pass `SectionEntry.LineFits`, stopping at the first that does not and never skipping one (addendum 6's own rule applied to the second cap; R5: a leading run, not all-or-nothing).
- The router moves `Movable` as one title-less entry into the structured job's own section at its place (D4). It never rewrites `Description`, so the mapper's guarantee that a description never moves a job from Promoted to Blocked does not depend on the router having run. A job that moves whole carries its description in its `RawText` and is never moved a second time.
- **The residual is the rule's consequence, not a coincidence of two equal caps.** A first description line over both caps is saved nowhere; a line after the first one too long to move is not saved. The earlier plan sentence "the WHOLE description goes to the section" is withdrawn: a first line over 2,000 characters would make the aggregate refuse it and turn a saved CV into `Blocked`.

### D7 — The null heading and the artifact stored before the carrier (bind 4 as restated, R2)

- A fresh parse never yields a null heading (D2's pin). An artifact written before the carrier does: both callers load a stored artifact by id. Its entries never move, are not given a heading, and the CV is held back on the per-entry code, as before. Pinned with literal legacy JSON through `EncryptedFieldRegistry.ContentJsonOptions` (`Gate_AnEntryStoredBeforeHeadingsWereCarried_IsNotMoved`).
- **Lapse.** A CV held back before this release stays held back until it is uploaded again. An abandoned pending artifact is kept 90 days: `ParsedResumeRetentionJob.AbandonedPendingReviewRetentionDays = 90`, read in code on 2026-12-01.
- Existing tests that hand-built entries without a heading and asserted a held-back outcome gained a `SectionHeading`, so each rests on the floor, a shape production produces, and not on the unnamed legacy arm.

### D8 — The review: A4 abstains where the moved text may refute it (R6)

- **The measurement.** Before the change (2026-12-01, through the real path, ATS profile): three dated jobs with the middle one moved gave A4 Warn, "Tidslucka(or) > 6 mån", where the control with that job's employer gave Pass, and every other criterion was identical. With two jobs and one moved, A4 said "En daterad roll; inga tidsluckor att bedöma." (`634e3985d`, `b2f847cdb`).
- **The disposition.** `senior-cto-advisor` pre-ruled it: in-block, a `fix(review)`. Not a floor: the save policy would then evaluate a review threshold, the wrong home and the wrong dependency direction. Not accepted: a §5 CV-engine class is never the session's to accept, and the same day Klas chose holding back over a false verdict for B1.
- **The rule.** A4 abstains with `NotAssessed(InsufficientData)` and the reason "En del av din erfarenhet är sparad som fritext, så tidsluckor kan inte bedömas säkert." when it finds a gap (after #493's arm, which keeps its own reason, because it names something the user can fix) and in its one-dated-role arm, if Experience is held as free text. Forbidden: a second heading list, parsing periods out of free text, and knowing which producer wrote the section. *The kind is `HeldAsFreeText` since 2026-12-28 (#2556).*
- **The seam** (dotnet-architect; no STOPP, because the heading vocabulary stays in Infrastructure and no free-section text enters the review context). `CvReviewContext.FreeSectionSpans` is geometry only: the linearizer's Custom spans on the canonical arm, null on the staging arm. `CvHeadingDetector.KindOfHeadingLine` is `Detect`'s own per-line classification. `CvReviewEngine` reads each free section's heading line once per review and passes the typed kinds as `CriterionEvaluationContext.FreeSectionKinds`. A rule asks that set and never reads a section's body.
- **The asymmetry.** The staging review reads the parse before anything moves, so the same CV with a #2347 intro and a gap warns on staging and abstains on canonical. No flow compares A4 between the two arms: `SetFindingStatus`, the reconciler and Apply read canonical.

### D9 — The corpus: the axis, the floor arms and the readings

- **The §2b axis** (bind 8, d3-next §5.1) was authored in the first commit (`7e4ba6a7c`), before any router existed in the tree. It is keyed off the model's authored blocks, never off "the router fired", and `BlockFateTracer` measures where each block lands in the promoted CV from the model, the extracted text and the promoted `Resume` only, never from the parse or anything a router writes. A block's fate is the first that holds of `NotInExtractedText`, `NotAssessed`, `OwnField`, `InItsSectionNotAsItsField`, `DemotedToFreeSection` (with the heading, whether it is the document's own, and whether every carried text stands in one entry), `InAnotherSection`, `InPreamble`, `NotInPromotedCv`. The definitions were frozen in that commit; the tracer has a unit test per outcome; `CvGroundTruth.Validate` covers the new blocks.
- `BaseCommit` was bumped once, to `d6dff3ee`, in that commit.
- **Two floor arms,** rows 35 `docx-lone-unattributed-experience` and 36 `pdf-lone-degreeless-education-line`, witness D5 at document level and keep the Domain-code column measured after routing. Pre-registered Blocked on `Resume.ExperienceCompanyRequired` and `Resume.EducationDegreeRequired`, before and after. *Since 2026-12-28 both are saved and the column is empty (#2556).*
- **Three readings** (A at the base, B after the router and uncommitted, C the committed baseline; *Evidence*), with the floor arms' and every axis outcome pre-registered in this vocabulary before the run (R8). Rows 28 and 31 cite `PromotedFaithful` only together with their §2b row (β-3 §4.4).

## Klas's answers, verbatim

- **2026-11-29**, option (a), "Build it as the next PR. The CV is saved, the entry is kept word for word under the user's own heading, and a CV whose only job would be moved this way is still held back": "Ja, som nästa PR (Rek.)".
- **2026-12-01**, the education floor (D5): "Håll tillbaka CV:t (Rek.)".
- **2026-12-01**, the over-cap remainder (D6): "Ja, i samma PR (Rek.)".
- On where the policy is recorded, Klas wrote "ADR-tillägg". `senior-cto-advisor` ruled a new ADR with dated pointers in 0193 and 0194 (R7; *Context* point 5).
- **The corpus gate** (the layout-corpus row diff, every unchanged row included, and the notice below), 2026-12-01, after the session showed him reading C against reading A row by row in chat: "Ja, godkänn (Rek.)".

The notice shown with the row diff (R10), verbatim as it stood on 2026-12-01 (its sentence about a CV's only job or only education is lifted, see the amendment of 2026-12-28); the line about gaps applies because D8's fix landed, and the bracketed labels of the ruling are left out:

> This PR regenerates the layout corpus and its verdicts move. Approving the diff also approves these behaviours:
> - A job or an education the engine cannot complete — no employer, no job title, no degree, no school, or a field over its length limit — no longer holds back the whole CV. The CV is saved, and that entry is kept word for word in a section under the heading you wrote, at the place it stood. A CV whose only job, or only education, would be moved this way is still held back with the existing message. Rows 12, 13, 28 and 31 move from held back to saved; two new rows show the two floors still holding back.
> - A job description longer than 2 000 characters already keeps its lines up to the limit. The lines past the limit are now also saved word for word in the same section, at that job's place. A single line longer than 2 000 characters is still not saved.
> - A job moved this way is saved as one block of text: the blank lines between its paragraphs are not kept.
> - When the newest job is the one moved, the CV list shows the title of the newest job that was not moved, and matching uses that title.
> - Text in such a section is not graded by the review's language and bullet criteria, just as text in your other free sections is not.
> - If two parts of the CV carry exactly the same heading, a moved entry can land next to the text of the other part.
> - A CV held back before this release stays held back until it is uploaded again.
> - When part of your experience is saved as free text, the review no longer reports gaps in your timeline; it says that it cannot assess them, since the free text may cover the period.
> - You asked for an ADR amendment. The policy is recorded in its own ADR, with dated pointers added to ADRs 0193 and 0194, because it is a different decision from how an entry is read.

## Evidence

Dated 2026-12-01 and the driving session's; none was re-run for this ADR. Short hashes name the commit whose message records the reading.

| What | Reading |
|---|---|
| Reading A: the §2b axis at the base `d6dff3ee`, before any router (`7e4ba6a7c`) | every existing cell unchanged; `DemotedToFreeSection` is 0 on every promoted row; rows 12, 13, 21, 28, 31, 35 and 36 do not promote, so §2b reads —; rows 35 and 36 are Blocked on `Resume.ExperienceCompanyRequired` and `Resume.EducationDegreeRequired`; QA.Corpus 125, failed 0, skipped 1 |
| The carrier, no reader yet (`12dd1534b`) | nine carrier tests fail against the previous segmenter; the layout corpus artifact is byte-identical to reading A |
| Reading B: after the router, uncommitted (`2050d8a20`) | row 12 Blocked to `PromotedLossy` (4 of 5 jobs) and row 13 to `PromotedLossy` (2 of 3 educations), each block `DemotedToFreeSection` under the document's own heading, in one entry; rows 28 and 31 Blocked to `PromotedFaithful` (5 of 5) with their block `DemotedToFreeSection` under the document's own heading, in one entry; rows 35 and 36 unchanged, Blocked on their codes; no other row moved |
| Reading C: the committed baseline (`02d1aa4aa`) | against reading A, exactly the pre-registered cells; against reading B, only §5's prose differs; QA.Corpus total 126, failed 0 |
| The router, red-first (`2050d8a20`) | with the router bypassed in `Evaluate`, 11 of the new and re-pinned tests fail, the DQ6 order pin among them |
| The heading cap (`2050d8a20`) | "Work" + 200 spaces + "experience" is read as Experience and is longer than 200 |
| The fitness function (`7b0833c32`) | green at HEAD; a per-entry code literal planted in `Resume.cs` turns it red |
| A4 before the change (`634e3985d`, `b2f847cdb`) | three jobs, middle moved: A4 Warn against control Pass, the other 34 criteria identical; two jobs, one moved: Pass "En daterad roll" against control Pass "mellan daterade roller" |
| A4, red-first (`634e3985d`) | with the kinds emptied in the engine, the four abstention pins fail; the findings corpus reviews through `FromParsed`, whose `FreeSectionSpans` is null, so its A4 cells cannot move (derived, stated in the commit) |
| The findings corpus at `9751f5f68` (recorded here first) | `findings-report.md` regenerated at the base `d6dff3ee1` and at `9751f5f68` is byte-identical (3,194 bytes each) |
| The layout corpus at `9751f5f68` (recorded here first) | the regenerated artifact equals the committed baseline's body, so no cell Klas approved moved; only the baseline's hand-written header and appendix differ |
| The remainder, red-first (`b2f847cdb`) | with the router's remainder disabled, the #2357 measurement (a job's own 1,454 characters and a 675-character paragraph) fails; with the commit, the layout artifact is byte-identical to reading B |
| Suites at `2050d8a20` | Domain 4233 and Application 25778 and Architecture 1095 and QA.Corpus 126 and Api.IntegrationTests `Resumes.*` 166, failed 0; at `b2f847cdb` Application 25808 and QA.Corpus 126, failed 0; at `9751f5f68` (recorded here first) Domain 4234 and Application 25817 and Architecture 1095 and QA.Corpus 126 and Api.IntegrationTests `Resumes.*` 166, failed 0 |

## Accepted and known

Each item names what carries it: a test, a derivation from the code, or a decision. None is a promise.

- **The blank lines between a moved job's paragraphs are not kept.** The lines are joined with a newline, so the job is one block (ADR 0194's amendment D1, the same residual). Carried over; not re-pinned here.
- **`LatestRole` moves to the newest job that was not moved.** `Resume.ComputeDenormalizedProjection` orders jobs by `StartDate`, which is null on every auto-promoted job, so the first structured job in document order wins. Taking the role from the moved text would read free text as structure (ADR 0071). Derived from the code (senior-cto-advisor R9); not pinned.
- **Text in such a section is not graded by the review's language and bullet criteria,** as in every other free section (ADR 0109 §1). A ratio or quality criterion that does not read the routed text is accepted on that ground (R6). A verdict that asserts an absence the text refutes gets D8's disposition. *Since 2026-12-28 (#2556) a Pass of a prose criterion that read the profile alone says so.* The A4 probe saw the other 34 criteria identical, which `Review_AMovedMiddleJob_DiffersFromTheStructuredControlOnlyInA4` pins.
- **Two occurrences with byte-identical heading text share one section, and an entry of one can be inserted at the other's offset** (R4, additions 1 and 2). Derived example: occurrence one has an intro, occurrence two repeats the heading with an unbuildable job and no lead, and the job lands above the intro. The text stays verbatim and under the user's own heading. `ParsedSection` carries no occurrence identity and adding one for this shape is not proportionate. When both occurrences have a lead, two sections carry the heading and the entry joins the first, at its end, though it stands in the second (`Gate_ARepeatedHeadingWhereBothOccurrencesHaveAnIntro_JoinsTheFirstSectionAtItsEnd_AcceptedAndKnown`). Order between sections is not a contract either: a section the router creates can land after one the segmenter made for a later occurrence, as the segmenter already places routed typed sections after all free sections. Pinned: `Gate_ARepeatedHeadingWhoseFirstOccurrenceHasAnIntro_TakesTheEntryAtItsOwnOffset_AcceptedAndKnown` and `Gate_ASectionTheSaveCreates_ComesAfterEveryExistingSection_AcceptedAndKnown`. An offset past the matched section's end is declared unreachable, because one producer writes both in one pass; were it to arise the entry is appended, not lost (`Route_AnOffsetPastTheSectionsEnd_IsDeclaredUnreachable_AndTheEntryIsAppendedNotLost`).
- **A #2347 intro under the Experience heading also makes A4 abstain, on a gap and in its one-dated-role arm,** the honest direction, in a CV the router never touched as well, and the staging review still warns there. Pinned: `A4_AGapBesideAnIntroKeptUnderTheExperienceHeading_Abstains_AcceptedAndKnown`, `A4_OneDatedRoleBesideAnIntroUnderTheExperienceHeading_Abstains_AcceptedAndKnown` and `A4_OnTheStagingArm_TheIntroCaseStillWarns_AcceptedAndKnown`.
- **A moved entry whose lines together pass `SectionEntry.LinesMaxLength` (2,000) is saved as consecutive entries,** verbatim and in order, by the mapper's split (ADR 0194's amendment of 2026-11-29); the router itself writes one. `Save_AJobThatMovesWhole_DoesNotMoveItsRemainderASecondTime` reads its section across entries for that reason.
- **The improve engine reaches a moved line only when no structured field holds the cited text.** Read 2026-12-01 (senior-cto-advisor R9): the review's prose rules quote only the profile and the structured descriptions (`ReviewText.AllProse` and the spans in `ContentRules`), never a free section, and `FrameApplyComposer` searches the summary, then the descriptions, then the section lines, the first whole-line match winning. Derived from the code; not pinned.
- **A CV on two or more jobs and no gap, where a job at the end of the timeline was moved, still passes citing "mellan daterade roller".** It stands on the ground #493 already accepted; no action (dotnet-architect).
- **A pending CV held back before this release stays held back** until it is uploaded again, within the 90-day retention (D7).
- **A remainder line after the first one too long to move is not saved, and a first description line over both caps is saved nowhere** (D6). Pinned: `CutDescription_StopsAtTheFirstLineTooLongToMove_NeverSkippingIt`, `CutDescription_AFirstLineOverBothCaps_IsKeptNowhereAndMovedNowhere`, `Save_AFirstDescriptionLineOverBothCaps_SavesTheJobWithoutItAndMovesNothing`.
- **The user is not told that an entry was moved.** This is the product question of the 2026-08-02 β-3 bind (§6), answered by Klas's (a) of 2026-11-29.
- **An unbuildable education's own detail lines are now saved, and a buildable one's are not** (the #2358 asymmetry, ADR 0194's amendment D1). #2358 gets a dated, measured comment at close-out; no issue is filed.

## Residuals

- **Not built:** a user-facing notice that an entry was moved; a gap-fill (the approve-step routes stay retired, ADR 0194 *Not built*); free-section geometry on the staging arm, so the staging and canonical A4 differ in the case D8 names.

## Alternatives considered

### Alt A — The chosen design (D1–D9)
**For:** one home for the content decision, asking the Domain's own predicate; the heading is carried and never minted; a moved entry keeps its place; the review does not assert what the moved text refutes.
**Against:** see *Accepted and known* and *Consequences*.

### Routing in the segmenter
Rejected (β-3 §3): it makes the parse artifact's shape depend on the aggregate's invariants, which no architecture test catches, and it demotes an entry on every path, which removes the gap-fill remedy on every path to serve the one path with no approve step.

### A flag on `Resume.CreateFromParsed`
Rejected (β-3 §2): it is a relaxation of the aggregate's own rule with a parameter in front of it.

### Minting a heading
Rejected: a heading the engine wrote would render into a document the user sends to employers, and it is the engine asserting a heading the user did not write (ADR 0071). With no heading, nothing moves (D7).

### Reading the heading back off the staging artifact later
Rejected (β-3 §2): the staging artifact drops on a retention timer.

### Two per-kind heading parameters, or a per-occurrence list on `ParsedResumeContent`
Rejected (R1): the first files an entry under a heading the user did not write over it, and the second couples two collections by index (D2).

### Appending a moved education and accepting the reorder (option B)
Rejected (R3): it accepts a known reordering of user text to save one additive int.

### All-or-nothing for the description remainder
Rejected (R5): it loses more text and serves no principle, and a first line over the cap would make the aggregate refuse the CV (D6).

### A floor in the router for A4, or accepting the A4 Warn with a notice
Rejected (R6): a floor makes the save policy evaluate a review threshold; and a §5 CV-engine class is never the session's to accept.

### Filtering on code strings in Application
Rejected (dotnet-architect Q4): it rewrites the predicate that `ResumeEntryBuildability`'s docblock says must stay in one place.

### An amendment-only ADR
Rejected (R7): it puts save policy under an entry-header title (*Context* point 5).

## Consequences

### Positive
- A CV with a job or an education the engine cannot complete is saved, with the entry kept word for word under the user's own heading at its place, where it was held back and could be fixed only by uploading again (rows 12, 13, 28 and 31).
- The Domain stays the one buildability authority: the router asks it and re-types no rule, and a fitness function stops a per-entry check from slipping out of its one home.
- A job description past its cap is no longer lost, which closes ADR 0194 D4's residual.
- The corpus says where every authored block lands, on both sides of the router, so a demotion can no longer read as `PromotedFaithful` with nothing disagreeing.
- The review does not assert a gap, or a single dated role, that the moved text refutes.

### Negative and accepted
- **Each parsed entry carries two more fields** in the encrypted JSON.
- **Moved text is free text:** it is not structured, does not feed the match profile and is not graded by the review's language and bullet criteria (*Accepted and known*).
- **A4 abstains more often than strictly needed,** in the honest direction, and differs between the staging and canonical arms (D8).
- **An entry under a repeated identical heading can be misplaced** (*Accepted and known*).
- **A CV held back before this release stays held back** within the retention window (D7).
- **A CV that fails in both kinds reports the education code** where it reported the first experience code (D5; lifted 2026-12-28).
- **The PR is large,** the review engine among its changes, under Klas's directive of 2026-11-26 that a defect in the same area is fixed in the same PR (quoted in ADR 0195), which the ruling's accepted trade-offs name as Klas's override of 2026-11-26 in favour of fewer PRs.

## Implementation

Part of the PR that closes #2357, in this order: `7e4ba6a7c` (§2b axis, rows 35 and 36, `BaseCommit`, reading A), `0f9a2b49b` (per-entry projections, no assertion changed), `7b0833c32` (the fitness function), `12dd1534b` (the carrier), `2050d8a20` (the router, the floors, the null guards, reading B), `634e3985d` (A4 abstains), `b2f847cdb` (the remainder), `02d1aa4aa` (reading C, and the docblocks the router made false), `40cdc2a75` (the placement pins and the declared-unreachable offset), `5b46562a6` (this ADR and the dated pointers in 0193 and 0194), `cdf9b8329` (`main` merged in), `9751f5f68` (the review round's fixes). This ADR's corrections follow.

Domain: `ParsedExperience`, `ParsedEducation`, `ResumeEntryBuildability`, `ResumeSection.HeadingMaxLength`, `SectionEntry.LineFits`. Application: `AutoPromoteEntryRouter`, `AutoPromoteGate`, `AutoPromoteContentMapper` (`CutDescription`, the per-entry projections), `ResumeContentMapper`, `CvReviewContext.FreeSectionSpans`. Infrastructure: `HeadingDrivenResumeSegmenter`, `CvHeadingDetector.KindOfHeadingLine`, `CvReviewEngine`, `CriterionEvaluationContext.FreeSectionKinds`, `ContentRules` (A4). Tests: `AutoPromoteEntryRouterTests`, `AutoPromoteDescriptionRemainderTests`, `TypedEntryCarrierTests`, `ParsedResumeContentBackCompatTests`, `A4ExperienceHeldAsFreeTextTests`, `SectionEntryLineFitsTests`, `PerEntryBuildabilityCodeTests` (Architecture.Tests), `BlockFateTracerTests` and `SectionHeadingCarrierCorpusTests` (QA.Corpus). The diff is the record of the rest.

## References

- **Local reports (gitignored):** `docs/reviews/2026-12-01-2357-senior-cto-advisor.md` (R1–R10) · `docs/reviews/2026-12-01-2357-dotnet-architect-precode.md` · `docs/reviews/2026-12-01-2357-dotnet-architect-a4-seam.md` · `docs/reviews/2026-08-02-1060-d3-beta3-cto.md` (§2, §3, §4.4, §6) and `docs/reviews/2026-08-02-1060-d3-next-cto.md` (§5.1, §6), in the main checkout only.
- **Issues:** #2357, #1060, #2358, #493, #2347.
- **ADRs:** ADR 0071 · ADR 0093 · ADR 0095 · ADR 0109 · ADR 0193 · ADR 0194 · ADR 0195.
- **Code:** `src/Jobbliggaren.Application/Resumes/Common/AutoPromoteEntryRouter.cs` · `AutoPromoteGate.cs` · `AutoPromoteContentMapper.cs` · `src/Jobbliggaren.Domain/Resumes/Parsing/ParsedExperience.cs` · `ResumeEntryBuildability.cs` · `src/Jobbliggaren.Infrastructure/Resumes/Review/Rules/ContentRules.cs` · `tests/Jobbliggaren.QA.Corpus/Harness/BlockFateTracer.cs`.

## Amendment 2026-12-25 (#2358) — the education asymmetry is closed

"An unbuildable education's own detail lines are now saved, and a buildable one's are not" no longer holds. A buildable education keeps them in `Education.Description`, and the lines past its cap are moved as a job's are (D6). An education that moves whole carries the paragraphs below it in its `RawText`. See ADR 0194's amendment of 2026-12-25.

## Amendment 2026-12-28 (#2556) — D5 is lifted: a CV is saved also when its only job or only education has one of its two names

Klas was asked: "Ska ett CV sparas även när dess enda jobb eller enda utbildning bara har ett av sina två namn?" He answered on 2026-12-28: **"Ja, spara ändå"**. This reverses his answers of 2026-11-29 (the only job) and 2026-12-01 (the only education), which D5 recorded.

**What changes.** The router moves every entry that D3 says moves, also when none of its kind remains. One case keeps D5: a kind of 100 entries where none can be built. The segmenter reads no more than 100 of a kind and drops the rest, so entries past them may have been dropped, and the CV is held back (`AutoPromoteEntryRouter.MostEntriesRead`). D1–D4 and D6–D8 stand, and D9 apart from its two floor arms. D3 asks whether the Domain can build the entry, so "one of its two names" is the common case and not the only one: an entry with neither name (`2019 – 2021` alone), and one with both names and a field over its cap, move too. `ResumeEntryBuildability` and `Resume.ValidateContent` are unchanged, so an entry with one name is still no job and no education. No migration, and no CV already saved is changed.

**What the user gets.** The CV, where the file was held back and could only be corrected and uploaded again. The entry stands word for word under the user's own heading.

**What it costs.**
- A CV whose only job is moved has no job: its bullets get no verdict, and the CV list shows no role (`LatestRole` is null).
- A file that was read badly is saved as text where it was stopped before.
- The CV is kept as any saved CV is. When the user deletes it, the original file is erased at once, but the CV's rows are only marked as deleted and stay until the account is erased: the content encrypted, the CV's name, its latest job title and up to five skills in plain text (#2448, open, older than this change). Held back, it was deleted with its import after 90 days.

**The review abstains instead of saying that something is missing.** D5's ground for the education was that B1 and A10 would fail a CV for an education its text holds. They now ask `FreeSectionKinds`, as A4 does (D8). When a kind is held only as free text:
- A1, A2, A4, A6, B6, B7 and the criteria that read prose are `NotAssessed(HeldAsFreeText)` with the reason that the experience is saved as free text. The kind is new, set by the engine alone, and the review tags it "Sparat som fritext". It is not stored. A criterion that has other text to read, such as the profile, still reads that text (*Accepted and known*). Where the profile is all that A7, A9, C2, C3, C4, C6 or C7 read, a Pass says so: the finding is followed by "Bara profiltexten är bedömd, eftersom din erfarenhet är sparad som fritext.", or "… en del av din erfarenhet …" beside a job that has no text. A7 without a hit says "funna i profiltexten" instead. A Warn or a Fail cites the text it found and stands as it is.
- A10 is `NotAssessed` when the education is free text, and still fails a CV with no education.
- B1 fails only on a core section that is really missing, and names only that one. With none missing it is `NotAssessed`, because the order of the sections cannot be judged either.
- The criterion D6 is `NotAssessed` when no standard section is read as structure and one is held as free text.

The same reasons replace "saknar beskrivande punkter" and "saknar profil- och erfarenhetstext" when the jobs that were read have no text and something else stands as text under the heading. Where that is a job, the old reason was untrue since #2357. Where it is an introduction, the old reason was true and the new one is too, but it no longer says that the jobs have no descriptions. The heading is recognised by `CvHeadingDetector.KindOfHeadingLine`, which reads the stored heading alone, and that is enough: over every Experience and Education heading in the lexicon it answers the kind (`KindHeldOnlyAsFreeTextTests`). A heading that is one only by the two entries below it (ADR 0195 D4) has two entries with both their names, so its kind is never held only as text; a third entry under it can be, and the review knows it.

**What still holds a CV back as `IncompleteContent`.** A text over its cap: one line over 2,000 characters in an entry that cannot be built or in a free section, or a profile over 2,000. A section with 100 entries of which none can be built. And an import stored before D2's carrier, whose entries have no heading (D7), until its 90 days are over. The notice (`pages.cv.review.blockReason.IncompleteContent`) said that jobs and educations must be completed. That is still the cause in the last two cases and in no other. It now says that a text may be too long, and to shorten it if so. In the last case uploading the file again is enough; for the 100 entries neither helps.

**On CVs already saved.** No content changes, but a verdict can: B1 and A10 from Fail, and the criterion D6 from Warn, to `NotAssessed`, where the kind stands only under the user's own heading. The review page is worked out at each reading and shows it at once. The number on the CV card counts stored statuses, which are rewritten only when the CV is next written (`ResumeReviewReconciler`), so it can count a finding the page no longer shows. The rubric version is not stepped: no criterion, threshold or exempt term changed, and a step would drop every user's own marks on every finding without writing one new count.

**Known limits.** Every CV here is invented.
- **Text the import already cuts can be missing from a CV saved now, without a word to the user.** Text above the first heading past 2,000 characters, entries past the hundredth when one of the kind can be built, and introductions past the hundredth. Example: 3,000 characters under `Mina uppdrag genom åren`, a heading the lexicon does not know, above `Utbildning / Exempelgymnasiet / 2009 – 2012`. A CV that was saved before loses the same.
- **Two moved jobs can change places** when the same heading stands twice and only the first has an introduction: `Erfarenhet / Jag har arbetat med foto i tio år. / Frilansande fotograf / 2019 – 2021 / Erfarenhet / Kock / 2016 – 2018` is saved with the cook first.
- **The whole work history can stand last in the CV** (D4): with `Erfarenhet / Frilansande fotograf`, a complete education and `Referenser`, it stands after `Referenser`.
- **With one complete job that has a text beside one kept as text, only the complete one is judged,** and the verdicts do not say so, the prose criteria included: `Testledare — Kund Ett AB / Ledde testarbetet i ett team.` beside `Frilansande fotograf / Fotograferade 40 bröllop.` gets "inga siffror i erfarenheten". As before.
- **The heading alone decides.** An introduction under `Arbetslivserfarenhet` above complete jobs gives "En del av din erfarenhet är sparad som fritext", and `Qualifications / Forklift licence` is called an education, because the lexicon reads that heading as one.
- **A list of 100 or more jobs, none complete, gets no advice that helps:** `Uppdrag nummer 1 / Fotograferade bröllop.` a hundred times.
- **The user is not told at upload that a job became text,** and the CV card shows no job title. The review says it.
- **The release saves no file that is already held back.** An import stored from 2026-12-01 with `Frilansande fotograf` as its only obstacle then shows "Inget i filen hindrar den" and asks for a new upload. It is deleted after its 90 days as before.
- **An entry of the other kind can be saved with its names in the wrong fields.** `Montör · Nordprov, Göteborg` beside `Kandidatexamen · Exempeluniversitetet` was held back on the education. It is saved with the town as the job's employer. ADR 0193's guard for a dot left in a name keeps the first reading, and no longer keeps the CV from being saved.

**Superseded elsewhere on this point only:** the sentence in ADR 0076 (amendment 2026-12-24) that the floor for an emptied Experience list stands, and the statements in ADR 0192 (D19, limit 2 and its table), 0193 and 0194 that a CV is held back because no entry has all its fields. What those limits say about how the entry is read stands; the CV is now saved with the section as text. ADR 0193's 153 CVs, held back without its rule and saved with it, are saved either way: as text without the rule, with jobs with it (`SentencesAboveAJobMeasurementTests`). An entry kept as text has no period field, so that test's "CVs with a period lost: 0" says nothing of those 153.

**Measured** (invented CVs, every layout weighted equally, so these are not shares of real CVs) by a throwaway outside the repository, on `fbd5e9410`: each CV was saved under the old rule and under the new one. Of the 103,944 CVs of `DottedHeaderChangesNothingElseTests`, 30,859 were held back. All are saved now except 12 with more than 100 jobs. Of the 889,864 layouts of `WordListLayouts`, 31,693 were held back and all are saved now. Every other CV, 73,085 and 858,171, is saved byte for byte as before, so no saved CV is held back and no saved entry became text. The review was read on 837 of the newly saved CVs, 401 from each of the two large sets and 35 from the smaller ones: no verdict calls a job or an education missing that is held as text. What CI holds, read on `a199958b4`: the 30,847 and the 12 (`DottedHeaderChangesNothingElseTests`, which also holds that the 30,847 have the same entries and the same text with the dot read and without), 9 of the 153 (`SentencesAboveAJobMeasurementTests` reads every 17th of its CVs), and the corpus rows. The 153 itself is the full run, made by hand with `Every = 1`. `WordListMeasurementTests` never saves a CV: its "held back" counts the sections with no entry that has both a role and an employer, which are now saved as text.
