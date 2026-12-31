# ADR 0193 — An entry header is read against two vocabularies: SCB's places and a curated list of organisation forms

**Date:** 2026-11-27
**Status:** Accepted 2026-11-27 (the rulings of `senior-cto-advisor` named under *Deciders*, under Klas's directive of 2026-11-26). The corpus diff, which moves one arm's outcome (D7), is Klas's to approve at the corpus sitting before `agents-done`; this ADR records the behaviours that approval covers (*Consequences*).
**Deciders:** Klas Olsson (controller and product owner), by his directive of 2026-11-26 that a defect with the same root cause or in the same area is fixed in the same PR and not filed ·
`senior-cto-advisor` (rulings D7, D8 and D10 of 2026-11-26, `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md`; points 2–5 of its pre-code ruling of 2026-11-27, `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md`; report-only, local and gitignored; the rulings' numbers are their own and are not this ADR's D1–D7) ·
`dotnet-architect` (pre-code pass of 2026-11-27, points 6–8, `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md`; report-only, local and gitignored)
**Amends:** nothing formally. It changes, for one case, how far the 2026-06-23 rule that slot order is never guessed reaches (D5), and it replaces `MunicipalityLexicon` (D1).
**Related:** [#2343](https://github.com/klasolsson81/jobbliggaren/issues/2343) (a tätort in the contact block) · [#2346](https://github.com/klasolsson81/jobbliggaren/issues/2346) (a "Role" / "Employer, City" header fused with the entry above; re-scoped, not closed, D7) · [#2249](https://github.com/klasolsson81/jobbliggaren/issues/2249) (entry boundaries) · PR #2353 · ADR 0192 (the geometry that rule D reads) · ADR 0071 (deterministic CV engines, no AI) · ADR 0074 · ADR 0107 · ADR 0108 · ADR 0109 · ADR 0136 · ADR 0043 (embedded, versioned data; generators run by hand)
**Measured against:** branch `fix/cv-user-feedback` in the worktree `C:/tmp/jbl-cv-user`, head `ef2d6584f`, read on 2026-11-27. The measurements under *Evidence* are the driving session's of the same day.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The code facts were read at the head named above; the asset facts (the tätort count, the form lists) were counted from the committed files. The measurements (the 290 = 290 equality, the mutants, the corpus) are the driving session's and were not re-run for this ADR. The ruling files and the research record are gitignored local files, so what they decided is restated here and they are cited as local provenance. The test user's CV is never quoted: every example is synthetic (invented employers and roles).
>
> **Numbering.** 0193 was verified free on 2026-11-27 by the driving session (`origin/main`, the main copy, every worktree, open PRs). The ADR lies in the ignored 0071–0199 range and needs `git add -f` and a README row (precedent 0190, 0191).

---

## Context

The review is deterministic and uses no AI (ADR 0071). Two defects in how the import reads a CV's lines share a root: the segmenter had too little vocabulary to tell which side of a line is which.

1. **A place the CV parser did not know (#2343).** The parser's only place vocabulary was the kommun list read from the JobTech taxonomy snapshot (`MunicipalityLexicon`, ADR 0043; #815). A contact block that names a locality which is a tätort but not a kommun was therefore not read as the CV's place.
2. **A header the boundary reader could not read (#2346, finding 1).** The entry-boundary reader (#2249) cuts a run of lines into entries only where the document admits exactly one reading. A header written as a role line, an employer line "Employer, City" and a period, in a run that also holds one-line headers, was fused with the entry above. Fusion is not only lost structure: on a synthetic Chrome fixture of that shape the fused middle role made A4 assert a 25-month gap that does not exist. The cause is that "X, Y" has two readings. "Role, City" is a real one-line header ("Undersköterska, Göteborg"), and reading every "X, place" as an employer line would turn the previous entry's last bullet into a job title. Place data alone does not decide role versus employer; **organisation identity** does (senior-cto-advisor 2026-11-26, D8 and correction 2).
3. **The 2026-06-23 bind.** `senior-cto-advisor` ruled on 2026-06-23 that which side of a header line is the role is deliberately not guessed (`SplitTitleOrganization`'s comments carry it). The rules below add evidence that makes one reading unique, so they are the case that bind has no answer for (D5).

## Decision

**The import asks two vocabularies, each through one predicate. A place is a name in SCB's kommuner or in SCB's 2025 tätorter. An organisation is a field that ends in, or opens with, a form on a curated list of legal-form and public-body words. An organisation form beside a known place proves which side of "X, Y" is the organisation, and nothing else infers slot order.**

### D1 — The place lexicon: SCB's kommuner and tätorter (#2343)

- **`CvPlaceLexicon`** (`Infrastructure/Resumes/Parsing/`) is the union of SCB's 290 kommuner (`CriterionReferenceLoader.LoadKommuner`, `scb-kommuner-2026.v1.json`) and SCB's tätorter with a population in 2025. The tätort asset is `scb-tatorter-2025.v1.json` (`tatortVersion` "2025.v1", 2,009 tätorter): SCB's PxWeb table `MI0810A/LandarealTatortN`, `Tid` 2025, content Folkmängd, open data under CC0 1.0, fetched 2026-11-27. It is generated by hand, off the build, by `tools/scb-tatorter/generate.mjs` (ADR 0043 Beslut B), refuses a row of another year, a malformed code, a missing kommun, an empty name, a repeated code and fewer than 1,900 rows, and refuses to rewrite a changed list under an unchanged version. Names are stored verbatim.
- **The kommun source changes from the JobTech taxonomy to SCB** so that both halves come from one authority and a tätort's kommun code can be checked. The change is neutral: the taxonomy's 290 kommun labels and SCB's 290 kommun names are equal as sets (measured 2026-11-27T10:50Z).
- **Matching normalises a name and never changes the stored string:** trim, a trailing parenthesis removed ("(preliminär beteckning)" and SCB's year notes), split on `", "` and `" och "`, empties dropped, repeats dropped. A fragment matches when it equals a whole name fragment, case-insensitively. A substring never matches, so "Göteborgsvägen" is not Göteborg.
- **One predicate, three call sites.** `ContactPatterns.IsBarePlace` and `TryBarePlaceLine` carry the normalisation every place question needs. The contact block's location (`ContactLocationExtractor`), the preamble residue (`PreambleResidue`) and the entry-boundary reader (`EntryVocabulary`) all ask through them. `CvVocabularySingleOwnerGuardTests` fails the build when the lexicon's `Contains` is called from anywhere else.
- **Built at host start and registered as an instance,** so a broken asset stops the host and not a user's import. The loader refuses a missing resource, a missing version, no tätorter, a malformed code, a kommun code missing from the SCB catalogue, a repeated code and a nameless row. `MunicipalityLexicon` is deleted.

### D2 — The organisation forms: a curated list in the lexicon, version 8

- `cv-parsing-lexicon.v1.json` version 8 adds `organisationForms`: **41 suffixes** (the Swedish forms and their spelling variants, the public-body words "kommun" and "stad", and the common foreign forms), **4 prefixes** (`AB`, `Aktiebolaget`, `Handelsbolaget`, `Kommanditbolaget`) and **the 21 regions by name** (`Region Stockholm` … `Region Norrbotten`, with `Västra Götalandsregionen`). Curated by hand, not imported.
- **Sources, read 2026-11-27.** Bolagsverket's naming pages for aktiebolag, handelsbolag, kommanditbolag and ekonomisk förening: an aktiebolag's name contains "aktiebolag" or "AB", and a public one carries "(publ)"; a handelsbolag's or kommanditbolag's name contains the full word and may not contain "HB" or "KB", which stay listed because the ruling lists them and a CV is not a register; an ekonomisk förening's name contains "ekonomisk förening" or "ek. för.". The foreign forms were checked against GLEIF's ISO 20275 entity-legal-forms code list v1.6 (February 2026, the file dated 2026-02-19), read in part. **The list is not imported:** its licence is unverified (searched 2026-11-26; only GLEIF's software is stated as CC0). The regions' names are SKR's list "Regioner, lista" (https://skr.se/kommunerochregioner/regionerlista.8289.html, updated 2026-01-08, read 2026-11-29); the government's page on the regional level gives the same count, 21 (https://www.regeringen.se/sa-styrs-sverige/arbetet-pa-regional-niva/, updated 2020-01-01, read 2026-11-29).
- **`CvParsingLexiconData.IsOrganisation(field)`** reads a field's items. An item is an organisation when it ends in a listed suffix, as whole words and never as a string suffix, when it opens with a listed prefix and goes on, or when its words are a listed region's name or begin with one. Matching is case-sensitive, because "as", "se" and "sa" are common words. A form never matches alone: "Karlstad" does not end in the word "stad" and a lone "SE" names no company.
- **The loader and the predicate share one normaliser** (`CvParsingLexiconLoader.OrganisationWords`), so storing and asking cannot disagree (#898). The loader refuses a form that could never match (one that normalises to nothing, one holding a glyph a field is split on, a prefix of more than one word) and a form listed twice. `CvVocabularySingleOwnerGuardTests` keeps the raw lists asked only through the predicate.

### D3 — The four rules (`EntryBoundaries`, `EntryVocabulary`)

`EntryVocabulary(Lexicon, Places)` carries the two vocabularies and the line predicates: `IsEmployerLine` (the first field names an organisation and the second is a known place), `IsRoleOrgLine` (the second field names an organisation and the first does not), `IsCommaPlaceLine` (a `", "` separator and a known place after it) and `IsOrganisationLine` (an organisation, or "X, known place"). Where the extractor measured a line (ADR 0192), rule D reads its provenance.

- **A — a role and its employer.** In "X ⟨sep⟩ Y", when Y is an organisation and X is not, the line is a one-line header read as role and employer, so the line above it is not part of the header.
- **B — an employer line.** "X, Y" with X an organisation and Y a known place is an employer line. With a line directly above it that can head the range, the two are a two-line header at any anchor, and the one-line reading is excluded; except in a period-first run, where the line above a date ends the previous entry. With no such line above it, the employer line heads the entry alone: no title, and the line verbatim as the organisation (D4). This relaxes #2249's amendment 1 and only here, because the data makes the reading unique: a role is neither an organisation nor a place (senior-cto-advisor 2026-11-26, D8).
- **C — a two-line run.** In a run whose first entry fixed the two-line layout ("Role" / "Employer" / period), "X, known place" is an organisation line, though it splits into fields.
- **D — what can head the range.** A line cannot head the range below it when the extractor joined it from a wrap, when it opens with a list glyph, or when it starts further right than the line below it by more than that line's space width, which is a list item's indent. D reads geometry; it applies only where there is some.

Everything else reads as before. Two readings the vocabularies now decide have pins of their own: an unpunctuated intro above a "Role — Org AB" header is routed and the entries are cut (rule A), and a later "Role" / "Beta AB, Stockholm" entry is cut whatever the first entry's layout (rule B). The #2249 pins whose fixtures no vocabulary decides still hold: a later entry whose employer has no organisation form and an unknown city, or whose employer line carries its dates, stays fused.

### D4 — The field reader (point 4 of the 2026-11-27 ruling)

`SplitTitleOrganization` reads a line:

- "role / organisation line / period", where the first line is not itself an organisation and the second is an organisation line, is two whole fields. The role is read whole, so a role with a comma ("Test Analyst, QA") is one role.
- An employer line beside its period, in either order, is read as no title (for an education, no degree) and the line verbatim as the organisation. The company is never read as the title, since its form and its place say which side is which.
- "Employer, City" / "Role" / period, where the first line names an organisation itself, keeps the reading it had.

Rejected for an employer line with no acceptable role line above it: cutting nothing, which fuses the job into the one above or routes it when it is first, loses its employer and period, and lets A4 assert a gap that does not exist; and keeping today's reading, which saves a company name as a job title against the data.

### D5 — Which part of the 2026-06-23 bind this ratifies

An organisation form and a known place prove which side of "X, Y" is the organisation. That is evidence, not slot guessing, and it is the only change. **"Exempel AB - Backend-utvecklare"**, an organisation on the first side only, **reads as before**. A rule that read "X, Y" as an employer line whenever X is an organisation and Y is not was considered and rejected (2026-11-27, point 3 (b)): not being an organisation is no evidence of being a place, and it would admit "Exempel Cars AB, Projektledare", a complete company-first one-line header, as a role-less employer line, which either steals the line above as its role or drops a cut that works today. B stays organisation and place.

### D6 — No profile-link recogniser (D10)

> **Superseded 2026-12-25 by ADR 0215** (#2356): a CV has a field for profile links, and a reader for them.

`PersonalInfo` has no field for a link, so a recogniser would claim text nobody harvests: the silent loss `PreambleResidue` and `ContactLocationExtractor` exist to refuse. After D1 a link that sits before the contact rail's recognised place falls under the existing counted contact-block drop, and a link after the last recognised fragment stays in the carrier; both are pinned as accepted and known. A home for profile links (a contact-model, paused-builder and export question, so another area) is filed as its own issue, a directive exception named in the PR body; its number is there and not repeated here.

### D7 — The corpus

Five layout arms are new: `pdf-mixed-header-layouts-indented-list` (role-first and "Role" / "Employer, City" headers in one section, list items indented with no glyph and no full stop), `pdf-mixed-header-layouts-glyph-list` (its glyph-led twin), `pdf-mixed-header-layouts-wrapped-list` (its wrapping twin), `pdf-roleless-employer-line` and `pdf-degreeless-education-line`. The last two have an employment, or an education, headed by "Employer, City" alone, and they move **from a save to `Blocked` with `IncompleteContent`**: a job without a title or an education without a degree stops the automatic save. The corpus gate is Klas's decision (senior-cto-advisor 2026-11-26, escalation 1): the diff is presented to him before `agents-done`. #2346 stays open with a dated re-scope to its second entry instead of closing (*Residuals*).

## Evidence

All dated 2026-11-27 and the driving session's unless a file says otherwise; none was re-run for this ADR.

| What | Reading |
|---|---|
| The kommun source switch | the taxonomy's 290 kommun labels and SCB's 290 kommun names are equal as sets (2026-11-27T10:50Z) |
| The tätort asset | 2,009 rows, counted from the committed file |
| The predicates of rules A–D (D3) and of the field reader (D4) | 35 of 35 mutants killed |
| The five new corpus arms | the last two move from a save to `Blocked`, `IncompleteContent` (D7) |

## Residuals

Stated as facts about the vocabularies and the seam, never as promises.

- **An employer with no organisation form and an unknown city** is not read by B or C, and reads as today.
- **An employer with an organisation form and a place outside SCB's Swedish data** ("Beta Ltd, Reading") is not an employer line under B and reads as today. So does an employer with no form and a foreign place ("Gamma, Dublin"). B stays organisation ∧ place (point 3 (a)).
- **A place below the tätort level is unknown.** Småorter, city districts and localities without a row of their own in 2025 are absent; the generator's README names Torslanda and Kållered as two measured examples. A job whose employer line names such a place keeps its fusion with the entry above, and #2346 is re-scoped to that, not closed (the ruling's correction 4).
- **A department-first employer line** ("Avdelning — Exempel AB") is read as role and employer. Accepted and known.
- **A dated employer line** ("Exempel AB, Göteborg 2016 – 2020") keeps today's reading.
- **An org-first one-line header keeps β-1's slot order,** and **a public body outside the form list** is not recognised.
- **Short place names that are also words** ("Ed", "Vi", "Bro") match only as a whole fragment.
- **With no geometry, as in a DOCX, an unmarked and unpunctuated last list item directly above a role-less "Org AB, Place" line is read as that job's title.** Rule D has no geometry to read there, so the item can head the range. Today the same run is not cut at all and the two jobs fuse, losing the second job's employer and period; under B the employer and period survive and one bullet becomes the title, visible and the user's own text. A PDF is protected by rule D (ADR 0192). The provenance seam can take a DOCX source later without touching a rule; that is a fact about the seam, not a promise (senior-cto-advisor 2026-11-27, point 2).
- **The tätort data is SCB's 2025 edition,** published every fifth year; a later edition is a new version of the asset.

## Alternatives considered

### Alt A — The chosen design (D1–D7)
**For:** two vocabularies, each from a source with a name, a date and a licence, each asked through one predicate; a cut is made only where the evidence makes one reading unique.
**Against:** see *Residuals* and *Consequences*.

### Reading every "X, known place" as an employer line
Rejected (senior-cto-advisor 2026-11-26, correction 2): "Role, City" is a real one-line header, and it would turn the previous entry's last bullet into a title.

### Rule B as "X an organisation and Y not an organisation"
Rejected (2026-11-27, point 3 (b)); see D5.

### Cutting nothing for an employer line with no role above it
Rejected (point 4 (i)); see D4.

### Importing GLEIF's ISO 20275 list
Not done: its licence is unverified. The list is curated by hand against it.

### A hand-written place list in C#
Rejected (AGENTS.md §5): SCB is the authority on its own place names, and the old kommun source was already the taxonomy snapshot for the same reason.

### Marker or numbering provenance from the DOCX reader
Not built (point 2); see ADR 0192's alternatives.

## Consequences

### Positive
- A mixed-layout CV and a "Role" / "Employer, City" header are cut into the entries the author wrote, with their employers and periods, and A4 stops asserting a gap that the fusion created.
- A contact block that names a tätort has a place.
- The organisation and place vocabularies are data with a source, a date and a version; a broken asset stops the host and not an import.

### Negative and accepted
- **A CV in the role-less shape, for a job or an education, moves from Promoted to Blocked.** A title written below the dates is not read; that is β-3's own accepted mirror. In a Word file whose bullets come from Word's list button, a last bullet without a full stop directly above a "Company AB, City" line is read as that job's title (today the two jobs are read as one), while in a PDF the bullet is recognised and the job gets no title.
- **The 2026-06-23 bind is narrowed for one case** (D5), by evidence and not by guessing.
- **The residuals above are accepted and known.**
- **Two vocabularies to keep:** a new legal form or a new edition of SCB's data is a new version of an asset.

## Implementation

Part of PR #2353. Infrastructure (`Resumes/Parsing/`): `CvPlaceLexicon` and its loader, `scb-tatorter-2025.v1.json`, `cv-parsing-lexicon.v1.json` (version 8), `CvParsingLexiconData.IsOrganisation`, `EntryBoundaries` with `EntryVocabulary`, `HeadingDrivenResumeSegmenter.SplitTitleOrganization`, `ContactPatterns`, `ContactLocationExtractor`, `PreambleResidue`; `tools/scb-tatorter/`. Architecture: `CvVocabularySingleOwnerGuardTests`. The diff is the record of the rest.

## References

- **Local reports (gitignored):** `docs/reviews/2026-11-26-cv-user-senior-cto-advisor.md` (D7, D8, D10) · `docs/reviews/2026-11-27-2353-r3-senior-cto-advisor-precode.md` (points 2–5) · `docs/reviews/2026-11-27-2353-r3-dotnet-architect-precode.md` (points 6–8).
- **Issues:** #2343, #2346, #2249.
- **ADRs:** ADR 0043 · ADR 0071 · ADR 0074 · ADR 0107 · ADR 0108 · ADR 0109 · ADR 0136 · ADR 0192.
- **Sources, all read 2026-11-27 (links rot):** SCB, statistical database, table `MI0810A/LandarealTatortN`, and SCB's open-data terms (CC0 1.0): https://www.scb.se/om-scb/om-scb.se-och-anvandningsvillkor/oppna-data-api/ · Bolagsverket's pages on the names of an aktiebolag (https://bolagsverket.se/foretag/aktiebolag/startaaktiebolag/foretagsnamnochverksamhetforaktiebolag.493.html), a handelsbolag (https://bolagsverket.se/foretag/handelsbolag/startahandelsbolag/foretagsnamnochverksamhetforhandelsbolag.863.html), a kommanditbolag (https://bolagsverket.se/foretag/kommanditbolag/startakommanditbolag/foretagsnamnochverksamhetforkommanditbolag.915.html) and an ekonomisk förening (https://bolagsverket.se/forening/ekonomiskforening/startaekonomiskforening/namnochverksamhetforekonomiskforening.1337.html) · GLEIF, ISO 20275 entity legal forms code list v1.6, February 2026: https://www.gleif.org/en/about-lei/iso-20275-entity-legal-forms-code-list (read in part, not imported).

## Amendment 2026-11-29 (#2347, #2346, #2345) — a place is read only as SCB writes it, a typed section's runs are read for prose, the second line of a header must read as an organisation, and #2346 is closed as a known limit

> **Provenance.** Written by `adr-keeper` for the driving session from its brief; it adds no decision of its own. Additive: nothing above this heading is rewritten, so the sentences it corrects (D1's "case-insensitively", and "re-scoped, not closed" or "stays open" in the *Related* line, D7 and the *Residuals*) stay as they were written and are read together with it. It records the rulings of `senior-cto-advisor` of 2026-11-29 (`docs/reviews/2026-11-29-2347-senior-cto-advisor.md`: the pre-code ruling and five addenda; its labels Q1–Q5, R1–R4, C-1 to C-5 and Q-A to Q-C are its own and are not this ADR's D1–D7), `dotnet-architect`'s pre-code pass (`docs/reviews/2026-11-29-2347-dotnet-architect-precode.md`, §6) and Klas's answer of 2026-11-29; both reports are local and gitignored. It also records that ruling's "Routing, round 1" of 2026-11-30 and its two addenda, in the same file. Code facts were read at the head `a9c15bc85` of `fix/2347-cv-entry-boundaries` in `C:/tmp/jbl-cv-entries` on 2026-11-29, and those of round 1 at `80a9732b7` on 2026-11-30. The readings marked "base" are the driving session's, at `bf6d78596` the same day, taken on synthetic CVs, and were not re-run for this amendment; the rest are the commit messages' statements. Every example is synthetic. Heading detection has an ADR of its own, ADR 0195; this amendment cross-references it and records nothing of it beyond D3's last point.

### D1 — A place is read only as SCB writes it, or in capitals on a line of capitals (replaces "case-insensitively")

D1 says a fragment matches when it equals a whole name fragment, case-insensitively. That clause is replaced by the following.

- **The case rule (R2, C-3).** A fragment is a place only as SCB writes the name, or in capitals on a line whose letters are all capitals. Capitals used as styling cover a whole line, while capitals inside mixed text mark an abbreviation ("Göteborg, SE"), and a word in lower case is the word ("vi", "se"). `CvPlaceLexicon` keeps the names as written and in capitals, both compared ordinally, and the caller passes the casing of the line the fragment comes from (`CvLineShapes.CaseOf`), read once per line. The rule reaches the contact block's location, the preamble residue and the entry-boundary reader (rules B and C) by construction, because all three ask through `ContactPatterns` (`IsBarePlace`, `TryBarePlaceLine`), so the single-owner guard needs no change. A town written in lower case now gives no Ort, which review criterion B3 (complete contact details) reports. The rule corrects senior-cto-advisor's own ruling of 2026-11-26 (its D7), which bound case-insensitive matching and which D1 records.
- **A hyphen-joined name counts as capitalised (Q-B).** `CaseOf` reads a word as capitalised when each hyphen-joined part is a capital followed only by lower-case letters ("Åsa", "Anna-Karin", "Lindqvist-Berg"). The widening cannot change the capitals class. `CaseOf` is read by the case rule's callers and by the stacked-name rule and by nothing else (grep over `src/` at the head named above).
- **The stacked-name rule (R2, C-3, Q-B, Q-C).** Below any line the lexicon reads as a name banner ("CURRICULUM VITAE", "Meritförteckning"), when the preamble's first two non-blank lines are each a single word written capitalised or in capitals, in any combination, they are a stacked name and never a place, even when one of them is also a town's name ("ÅSA" / "LINDQVIST", "Åsa" / "LINDQVIST", "Anna-Karin" / "Lund"). `ContactPatterns.FindStackedName` decides it over the raw preamble. `ContactLocationExtractor` and `PreambleResidue` both call it on that list, so the line the residue does not consume as a place is the line the extractor does not harvest (#844 Round 3); for that, `Extract` takes the preamble apart from the Contact block, and takes the lexicon for its banners, and the segmenter's `ContactScopeLines` became `ContactBlockLines`. The name itself is never read from it and never fed back. It reaches the two contact consumers and not `EntryVocabulary`.
- **`CvPlaceLexicon.Empty`,** a lexicon that knows no place, is the heading detector's vocabulary (ADR 0195 D5).

| What (synthetic) | Base `bf6d78596`, 2026-11-29 | At `a9c15bc85` (the commit's message) |
|---|---|---|
| "ÅSA" / "LINDQVIST" in the preamble, a real town below, with or without a Kontakt section that holds the full name (P06, P07) | Ort "ÅSA" (Åsa is a tätort) | Ort "Göteborg"; so too below a "CURRICULUM VITAE" banner, and for "Åsa" / "LINDQVIST" and "Anna-Karin" / "Lund" |
| A lone lower-case "vi" line in the contact block, a town below it (P08a) | Ort "vi" | the town below it is the Ort, and the "vi" line is dropped and counted; with no town below it the CV has no Ort and "vi" is carried |
| "se" as a rail fragment (P08b) | Ort "se" | no Ort; "se" is carried |
| "Utvecklare, vi" and "Exempel AB, se" (P08c) | read as a place line and an employer line in an entry header | neither is a place line (`CvPlaceLexiconTests`) |

The *Residuals*' "short place names that are also words" narrows with the rule: the lower-case word no longer matches, and the capitalised form matches only where SCB writes the name so.

**Accepted and known, each pinned** (`PreambleResidueTests`, `CvPlaceLexiconTests`, `EntryBoundariesKnownLimitsTests`):

- a name word on a line of its own anywhere else is still read as a place when it is one;
- a single word above a one-word town in the same casing ("Testa" / "Göteborg") gives no Ort, because it cannot be told from a stacked name without a list of names, and the rule errs toward no Ort, which B3 reports, rather than a false Ort that is saved and rendered;
- a lone line in capitals that equals a short key ("SE") is the Ort;
- a name part with an inner capital and no hyphen ("McKenzie") or in lower case ("anna" / "LUND") is no name word, so the second line there is still read as a place;
- an employer line whose place is in lower case is no employer line, so the run is not cut there;
- the capitals rule is pinned on a capitals rail and inside a mixed comma line.

### D3 — The typed reading of a section's runs: prose is not an entry (#2347)

Before this change every blank-delimited run under a typed heading became an entry, and an intro or description paragraph became a job or an education with fields the author never wrote. Measured at the base, 2026-11-29:

| What (synthetic) | Base reading |
|---|---|
| The issue's shape: an intro sentence, then two jobs and a degree, blank lines between | the sentence was a third "job" with no employer; the gate was `Blocked`, `Resume.ExperienceCompanyRequired` |
| A description paragraph below its job's header block | its own entry with the sentence as its title; `Blocked` on `Resume.ExperienceCompanyRequired` |
| A bullet-list paragraph below the header block | an entry whose title and organisation were the two bullets; `Promotable` |
| An intro sentence carrying " på " or ", " | split at the separator into a title and an organisation; `Promotable` |
| A blank-line-free intro above one dated entry | the intro was the entry's title and its header the organisation; `Promotable` |
| The education twin of the issue's shape | the sentence was the degree, with no institution; `Blocked` on `Resume.EducationInstitutionRequired` |
| An education's own detail line with no blank line above it | in the parsed entry's `RawText` and in no saved field |

**The definitions** live in `EntryBoundaries` beside `IsHeaderShaped`, built from the constants it already reads (the terminal marks, the 120-character header cap, `CvLineShapes`' markers):

- **A prose line** is a list item (a marker-led line), a line longer than 120 characters, or a line whose last character is `.`, `!`, `?`, `:`, `;` or `,`. A single word ending in `.`, `!` or `?` is not prose (R3, C-4): it is a title with a stray mark. A single word ending in `:`, `;` or `,` stays prose, because it introduces or continues something and never ends a title; "Ansvar:" above bullets is a prose run.
- **Entry evidence** is a line that is no prose line, or a line `IsDated` holds for (a date-only line or one that ends in a date range).
- **A prose run** is a run with no entry evidence. A line in a label's scope (ADR 0195 D6) is never evidence.

Rejected as the test: `!IsHeaderShaped`, whose inner-colon and full-name clauses lean toward fewer anchors, and here fewer anchors means more demotion, so it would demote "Kurs: Databaser 7,5 hp"; the year fallback of `ExtractPeriod`, because a bare year inside a sentence is not evidence (#2344 D2(b)); and "the field reader yields no organisation", a buildability proxy that would route "Frilansare" and tie the artifact's shape to a required Domain field. Position decides where material without entry evidence goes, never whether a run is an entry.

**The rules**, for Experience and Education only (`TypedEntries`), read per heading occurrence. In a body with blank lines (two or more runs), in order:

1. A prose run before the first run with entry evidence is lead.
2. In the first run with evidence, the lines above its first readable anchor are lead and the rest is an entry. A run with no readable anchor, or with a dated line above its anchor, is one entry whole.
3. In a later run with evidence, the lines above its first readable anchor stay with that run's own entry, above it.
4. A prose run after an entry continues that entry, below it. An ambiguous boundary fuses, as in #2344.
5. Nothing else is cut inside a run (#2249 D1(b) stands).

In a body without blank lines (one run) a prose run is lead whole. Any other run is read by `Split` as #2249 reads it, with one change: **`Split` returns the lead whenever a first anchor exists**, one anchor included, and a cut between two entries still needs two anchors. In PDF text an intro above a single dated entry is therefore no longer that entry's title. This reaches free sections too, as a verbatim cut.

**Attached lines** (rules 3 and 4, and a label's run) are verbatim and in document order, and never feed the title, the organisation, the period or D11's description filter (ADR 0194's amendment). An education has no description, so under Utbildning they are routed with the lead.

**Routing** is the #2344 D3 form: one free section per heading occurrence under the user's own heading, never one the engine writes (#856), with one title-less entry per lead run; a lead from one run stays one entry. Under Utbildning a later run's lines above its anchor are one title-less entry, and each prose run after an entry is its own title-less entry, after the lead and in document order; the routed section is created even when the occurrence has no lead. Routing is bounded by `MaxEntries` and not gated by `MaxSections`.

**Two refinements (R3).** A single word ending in `.`, `!` or `?` is not prose, so "Frilansare." stays an entry and is `Blocked`, as "Frilansare" is, because routing a CV's only entry is what the 2026-08-02 bind forbids. And if routing would leave Experience or Education with no entry, nothing of that kind is routed and the kind is read as it was before #2347, except that D4's field reader no longer splits a sentence (Decision 3): zero entries can only mean a kind that is prose throughout.

**Free sections** keep one entry per blank-line run and take none of the run rules, because a free section has no field a misread line could fabricate. They take the one-anchor lead: a free section's lead is an entry of its own, verbatim.

**Accepted and known, each pinned** (`TypedSectionRunsTests`):

- an intro with no punctuation stays an entry;
- an intro sentence that ends in a date range stays an entry;
- an intro directly above an undated entry, with no blank line between, stays one entry with it;
- an intro above a two-line header past its second line, with no organisation form, stays fused;
- a multi-word title that ends in a full stop, above other entries, is routed.

Unchanged and pinned: a role and an organisation undated (L1), a role over an employer line over a sentence (L2), and a lone "Frilansare" (L3, `Blocked`; `GetParsedResumeEndpointTests`).

**D3's last point.** The prose reading and heading detection meet in one place: a label's scope, which the detector reads (ADR 0195 D3), reaches this reading as `CvLine.InLabelScope` and is never evidence of an entry (ADR 0195 D6).

### D4 — The second line of a header names an organisation only when it reads as one (L3b)

D4's fallback took the second line as the organisation whenever it was not date-only. A job written "Frilansande fotograf" / "Fotograferade bröllop och evenemang." was therefore saved with that sentence as its employer (base reading, `Promotable`), and "Kurs: Databaser 7,5 hp" / "Fördjupning i relationsdatabaser." gave an education its detail sentence as its institution (base, `Promotable`). A line must never become a field it is not (ADR 0071; D4's own ground). The second line now becomes the organisation only when one of two holds:

- it is no prose line (D3's definition);
- the vocabularies read it as an organisation line (`IsOrganisationLine`: an organisation, or "X, known place"). The vocabularies alone admit an organisation line only when its closing mark is its sole prose clause, if it has one at all:
  - never a list item, never a line over the header cap;
  - "Acme Inc." is still one;
  - one predicate is shared by the three-line reading (#2353 D8) and the fallback.

Otherwise the entry has no organisation, and the CV is held back with the existing gate message, as a job written with no employer line is. The fallback still relocates nothing and the 2026-06-23 slot-order bind is untouched. A role over a header-shaped line with no form and no date below it ("Lagerarbetare" / "Fiktiva Lagret" / "Plockade order.") keeps that line as its employer, pinned by itself.

**The third admission is deleted** (senior-cto-advisor, addendum 2 to Routing, round 1, 2026-11-30). Its ground:

- shape cannot tell "Bröderna Exempels Måleri." from "Byggde webbplatser åt småföretag."; both end in a full stop, name no organisation form and stand above a date-only line;
- keeping the clause saves a sentence as the employer, unflagged; deleting it holds the CV back with the existing message;
- ADR 0071 puts an honest absence ahead of a confident error, and #1060's β-3 accepted the same trade: it holds back "Role / Period / Employer" with the employer in the document (`SplitTitleOrganization`).

Measured with the deletion alone at `fd614d4d7` on 2026-11-30:

- one existing pin turned red, the one rewritten and recorded under *Accepted and known* below;
- no layout row moved;
- the findings dump was byte-identical to main's.

As the commit's message (`e7b0859c5`) states it: the "Kurs: Databaser 7,5 hp" education, the segmenter test's own fixture, moves its gate from `Promotable` to `Blocked` on `Resume.EducationInstitutionRequired`, a move the CTO named in advance (C-5); and in the layout corpus, run uncommitted on that commit, `docx-undated-roleonly-entry-with-blanks` moves from `PromotedInflated` to `Blocked` on `Resume.ExperienceCompanyRequired`, with no other row moving. Unchanged: a "Konsult" / "Acme Inc." entry keeps its organisation, undated and dated (read at the base and pinned).

**Decision 3: the field reader does not split a sentence** (senior-cto-advisor, Routing, round 1, 2026-11-30, in its addendum's form (b)).

- The field reader does not split text that ends in `. ! ? : ; ,` at a separator that also joins prose (", ", " at ", " på ", " hos "). The text it reads is the line with its trailing date removed.
- Other separators still split: "Testledare — Kund Ett AB." reads.
- A list item and a line over the header cap split as before, because the rule reads only the closing mark.
- The rule lives in the field reader's own call (`CvLineShapes.TryReadEntryFields`). Rules A to C, `IsCompleteHeader` and `SplitsIntoFields` read `TryReadHeaderFields` unchanged.
- The marks that end a sentence or a clause have one owner, `CvLineShapes`.
- Ground: L3b's own ground, that a line must never become a field it is not. Also the anchor reading's, which asks the same question of the same text: a dated line whose text before the date ends a sentence is never a dated header (`EntryBoundariesSegmentationTests`, fixture "Vikarierade hos Volvo. 2019 – 2020").

Measured 2026-11-30 at `6a2c718c3` (test-writer, round 1, M3):

- "Arbetslivserfarenhet" / "Jag har arbetat som konsult på Exempelbolaget i tio år." saved Title "Jag har arbetat som konsult" and Organization "Exempelbolaget i tio år.", Promotable;
- "Utbildning" / "Jag har läst mycket på egen hand." saved Institution "egen hand.";
- both are now held back, on `Resume.ExperienceCompanyRequired` and `Resume.EducationInstitutionRequired`.

The first form ruled (every prose line, list items included) held back bulleted education lists. Measured in a throwaway worktree, 2026-11-30: "• Kandidatexamen i datavetenskap, Exempeluniversitetet, 2015 – 2018" moved from Promotable to Blocked. It also gave one bulleted job the next job's bullet line as its employer. Form (b) reads those as before.

**The list mark is not saved** (senior-cto-advisor, the same addendum). A title, employer, degree or school is saved without the list mark its line was written with ("• Testledare — Kund Ett AB" saves the title "Testledare"), using `CvLineShapes`' marker set. Measured first: the mark reached the saved CV.

**Accepted and known** (D4):

- a heading that ends in a full stop and joins its parts with "på", "hos", "at" or a comma ("Utvecklare på Exempel AB.") is held back, also when its dates follow on the same line;
- a line with no closing mark still splits on such a separator, whatever its list mark or length ("• Jag har arbetat som konsult på Exempelbolaget i tio år");
- "Målare" / "Bröderna Exempels Måleri." / "2020 – 2023": the line between the title and the dates is no longer the employer. It stays in the description, and the CV is held back on `Resume.ExperienceCompanyRequired`. Pinned as `TypedSectionRunsTests.Segment_RoleOverAProseLineOverADateOnlyLine_ReadsNoOrganisation_AcceptedAndKnown`.

**What this leaves.** A CV whose job has a title and no employer is held back, and its owner can fix it only by editing the file and uploading it again, because both routes of the retired review step answer "not found" (measured 2026-11-29). The design that would save such a CV, with the entry moved word for word into a section under the user's own heading, is #2357. Klas answered on 2026-11-29, "Ja, som nästa PR (Rek.)", to option (a): "Build it as the next PR. The CV is saved, the entry is kept word for word under the user's own heading, and a CV whose only job would be moved this way is still held back." It is not built here.

### D7 — The corpus: four arms and the readings they were measured in

Four layout arms were appended after the existing rows (29–32, so rows 1–28 keep their numbers), each one variable away from an existing arm: `docx-intro-above-entries-with-blanks` (an intro paragraph under the experience heading), `docx-description-paragraph-with-blanks` (each bullet as its own paragraph below its header block), `docx-undated-roleonly-entry-with-blanks` (a role over one sentence, with no period and no employer) and `pdf-inline-section-headings` (the experience and education headings written inline, #2345 and ADR 0195). Three English mixed-header arms declared the Swedish project heading and now declare their model's own (commit `d6177a4a8`).

As the commit messages state them, all dated 2026-11-29:

| Commit | What the corpus did |
|---|---|
| `d6177a4a8` (reading A) | the baseline regenerated against the merge-base; only the base-commit line and one section 7 row per English arm moved |
| `93abcbb20` (reading B) | the intro and description arms `Blocked` on `Resume.ExperienceCompanyRequired`; the undated arm `PromotedInflated` (6 against 5); the inline arm `PromotedLossy` at 0 of 5 jobs and 0 of 3 educations; rows 1–28 unchanged apart from the irreducible arm's provenance text |
| `2db44ba14` (D3, run uncommitted) | the intro and description arms move from `Blocked` to `PromotedFaithful`; no other row moves |
| `e7b0859c5` (D4, run uncommitted) | the undated arm moves from `PromotedInflated` to `Blocked` on `Resume.ExperienceCompanyRequired`; no other row moves |
| `6aa156074`, `a9c15bc85` | no row moves |
| `eecb4064a` (ADR 0195) | the inline arm moves from `PromotedLossy` to `PromotedFaithful` (5 and 3), as pre-registered; no other row moves |

**The corpus gate (Klas, 2026-11-29).** The driving session showed Klas the verdicts of every arm against main at `e6179a9f5`. Only the four new arms move, the 28 existing arms keep every verdict, count, gate, marker and digest, and the review's findings corpus is byte-identical to main's at 9 450 rows. Klas approved that diff and the behaviours it carries: "Ja, godkänn (Rek.)". The baseline was regenerated from that artifact in commit `d6e5b5a06`. Round 1 moved no layout row: reading C at `80a9732b7` (2026-11-30) is verbatim inside the committed baseline Klas approved, and the findings dump is byte-identical to main's (9 450 rows).

### Residuals — what changes, and #2346 closed as a known limit

**#2346 is closed as a known limit.** The sentences above that say it is "re-scoped, not closed" (the Residuals' tätort-level bullet) and "stays open" (D7) describe 2026-11-27. On 2026-11-29 the question was put to Klas with two options, and he answered "Stäng som känd gräns (Rek.)", to (a), "Close #2346 as a known limit, recorded with its measured shapes in ADR 0193." This amendment is that record.

**Its three shapes**, each read at the base `bf6d78596` on 2026-11-29 (readings P03, P04a and P04b, P05a in `docs/reviews/2026-11-29-2347-measure-first-readings.md`, local and gitignored) and pinned (`EntryBoundariesKnownLimitsTests`; the first shape by `EntryBoundariesSegmentationTests.Segment_TwoLineHeaderWhoseEmployerLineCarriesACity_StaysFused`):

1. **No organisation form and a district, at a later anchor.** A "Backend-utvecklare" / "Exempel Cars, Torslanda" / period entry below a first job fuses with it: one experience, the second entry's lines inside the first's description. The line has no organisation form and a place SCB does not list, so neither rule B nor rule C reads it, and the run is not cut there.
2. **No organisation form at the first anchor, whatever the place.** "Systemutvecklare" / "Exempel Cars, Göteborg" (a known place) and the same with "Exempel Cars, Torslanda" (a district) both fuse the whole run into one experience. The first anchor has two readings whatever the place names, so no list of places closes this shape.
3. **An organisation form beside a place SCB does not list, at the first anchor.** "Systemutvecklare" / "Acme AB, Torslanda" / period fuses the whole run: an employer line (rule B) needs a known place.

**P5** (readings P05b and P05c), a line with no end mark above a "Role — Employer" header, is cut when the header's second field names an organisation (rule A): "Ansvar för regressionstester" above "Utvecklare — Beta AB" stays in the first entry's description and the second entry starts at its header, two entries. Its twin without an organisation form ("Utvecklare — Beta") stays one entry, which is D3's recorded residual above. Neither keeps #2346 open.

**The source evaluation, read 2026-11-29. No place data was added.**

- **SCB.** The tätort table cannot hold a district inside a tätort. SCB's småort table is `MI0810E`, and småorter are settlements outside the tätorter; neither asset holds Torslanda or Kållered. RegSO names statistical areas, often with a direction word added ("Herrgården norr"), not the place names a CV writes.
- **Lantmäteriet's "Ortnamn Nedladdning, vektor",** the only national candidate. It is free and is ordered through an account (Geotorget), where access has to be granted, an action only Klas can take. Its licence is stated CC BY 4.0 in the product documentation and CC0 on Lantmäteriet's general open-data page, so the two statements differ; the page that states the access terms is rendered by script and could not be read. It holds about 980,000 names in a 2022 count (the CTO's reading, through search summaries), among them farm and nature names, many of which are also Swedish surnames and would be read as places in contact details and job lines. The senior-cto-advisor's own reading of the same day found CC0 on the general page, CC BY 4.0 on OpenStreetMap's import page and a 404 on the product page; the two readings are not reconciled here.
- **The cost of a false match** lands in three consumers: a saved and rendered Ort that also silences B3, a consumed preamble line, and a cut plus a field in rules B and C. The synthetic corpora carry no real distribution of names, so no gate could license a list, and the only Swedish word list measured so far is Hunspell's, which is LGPL.
- **Narrowing a wider set to rule C** was rejected: narrowed at `StartAt`, the cut and the three-line rule's `IsOrganisationLine` would disagree, and narrowed for the whole `EntryVocabulary` the same name would be a place in a job line and not in a contact block. Either breaks D1's single predicate and its guard.

The ruling's acceptance criteria for a register path (the licence stated on the product page on the day it is read, only a district or settlement-area category, Torslanda, Kållered and Kista all present, a collision gate per consumer) are in the local report, Q2(ii), and are not restated here.

### Cross-reference

Heading detection (an inline heading over two entries, a colon label inside a job, the block, the count and its linear reading) is ADR 0195. ADR 0194's amendment of the same day records what the attached lines become.

## Amendment 2026-12-01 (#2357) — an entry held back for a missing field is now kept word for word; see ADR 0196

> **Provenance.** Written by `adr-keeper` for the driving session from its brief; it adds no decision of its own. Additive: nothing above this heading is rewritten, so D4's "What this leaves" and its accepted-and-known list stay as they were written and are read together with it. It records what [ADR 0196](./0196-the-automatic-save-keeps-an-entry-it-cannot-build-word-for-word-under-the-users-own-heading.md) decided and built. The readings are the driving session's, in the commit messages that ADR cites, and were not re-run for this amendment. Every example is synthetic.

**What this leaves, built.** D4's "What this leaves" says that a CV whose job has a title and no employer is held back, that its owner can fix it only by uploading the file again, and that the design that would save it is #2357. #2357 built it, and ADR 0196 (D1–D5) records it: an entry the Domain cannot build is kept word for word, as one title-less entry, in a free section under the heading the user wrote, at the place it stood, and the CV is saved. A CV whose only job would be moved this way is still held back, with the code it was held back on (Klas, 2026-11-29, "Ja, som nästa PR (Rek.)"). By his answer of 2026-12-01, "Håll tillbaka CV:t (Rek.)", so is a CV whose only education would be moved.

**The accepted-and-known pin, read again.** "Målare" / "Bröderna Exempels Måleri." / "2020 – 2023" (`TypedSectionRunsTests.Segment_RoleOverAProseLineOverADateOnlyLine_ReadsNoOrganisation_AcceptedAndKnown`) still reads no organisation: the segmenter's half of the pin stands, and the line is still no employer. What changed is the gate. With another job remaining, the CV is now saved with this job word for word under its heading ("Arbetslivserfarenhet"); alone, it is still held back on `Resume.ExperienceCompanyRequired`. The education D4 measured, "Kurs: Databaser 7,5 hp" over a detail sentence, moves the same way: it was held back on `Resume.EducationInstitutionRequired`, and its gate test is now `AutoPromoteGate_CourseLineOverADetailSentence_KeepsItWordForWordUnderItsHeading`, with its fixture unchanged. The course is saved word for word under "Utbildning" because another education remains.

**Cross-reference to D3.** D3's routing form, one free section per heading occurrence under the user's own heading, is the section the moved entry joins. ADR 0196 D4 gives its place: the entry's position in that occurrence's section, after the lead and the lines attached around it; where no section carries the heading, one is made after the existing ones. D4's "the CV is held back with the existing gate message" therefore reads as: held back when no entry of its kind would remain, when the entry carries no heading, or when the aggregate could not hold it as free text (ADR 0196 D3, D5, D7).

## Amendment 2026-12-25 (#2420) — a header that writes the employer first is read with the role as the title, where the vocabularies decide both sides

Additive: nothing above this heading is rewritten. Every example is invented.

**What changes.** The field reader reads a header as employer first when three things hold (`EmployerFirstHeader`):

1. **The first field is an organisation and nothing else.** `IsOrganisation` is not enough, because it is also true for "Montör vid Exempel AB" and "Konsult, Exempel AB", which already hold the role. The field must be one item, or an organisation and a known place. It holds no header separator and no preposition that joins a role to its workplace, and it does not end in a form that is also a region's code ("Area Manager SE").
2. **The second field is no organisation, no part of one ("Socialförvaltningen") and no place.**
3. **The separator does not say the opposite.** After "hos", "på", "at" and "@" the workplace comes second.

"Exempel AB - Montör" then gives the title "Montör" and the organisation "Exempel AB". Both fields stay as the user wrote them. The same reading covers a stacked header, "Exempel AB" above "Montör", with the period on its own line or at the end of either. The date is in neither field; a bare year that ends the role line is the period, because that line is a header line. The role line is no description line (`EntryDescription` is given the title). Where the employer line carries its place or department ("Exempel AB, Göteborg"), the line below it is read as the role only where the period shows that it belongs to the header: the period stands under it, ends it, or ends the employer line while every line under the role line is prose.

It holds for education in the same way, and a university or a högskola is read by its name there and in a job (`schoolForms`).

**How this squares with D4, D5 and the residuals.**

- **D4, bullet 3** ("Employer, City" / role / period keeps the reading it had) **is replaced.** The first line uses up the organisation and its place, so the line between it and the period is the only one left to be the role.
- **D5** rejected reading "X, Y" as a *role-less employer line* whenever X is an organisation and Y is not. That still stands: this rule never makes a line role-less. The line stays a role line and only the order of its fields is read. D5's sentence that "Exempel AB - Backend-utvecklare" reads as before **is replaced**. The ground is ADR 0202, published cost (a): the 2026-06-23 bind protects an order that nothing in the line decides, and here the vocabularies decide it.
- **The residual "A dated employer line"** ("Exempel AB, Göteborg 2016 – 2020") stands for the line alone. With a role line under it, it is now read whole.
- **The residual "An org-first one-line header keeps β-1's slot order"** now holds only where the employer is in no vocabulary, or where the second field is undecided.
- **The rules A to D are untouched.** Entries are cut before their fields are read. No gate and no heading rule changes.

**The words are data.** Lexicon v10 adds `headerOrder` (the prepositions, the region codes, the endings of a part of an organisation). Lexicon v11 adds `schoolForms`. Neither is part of `organisationForms`, whose words move entry boundaries. "Gymnasium" and "gymnasiet" are left out: they name a level of study as often as a school ("Tekniskt gymnasium, El- och energiprogrammet"), and no guard tells the two apart.

**What still reads wrong, and is known.**

- **An employer or a school no vocabulary knows** ("Exempel Cars - Montör", "KTH — Civilingenjör", "Exempelska gymnasiet - Naturvetenskapsprogrammet") reads as before, swapped.
- **A role glued to its employer with no separator and no preposition** ("Säljare Exempel AB - Butik Syd", "Doktorand Exempels universitet, Fysik") reads as one organisation name. The text after it becomes the title, where the title held the role before. This shape and the next are the ones that read worse than before. It does not happen where the second field is a known place or a part of an organisation ("Handläggare Exempels kommun, Socialförvaltningen").
- **A role that opens with the word "AB"** ("AB montör, Exempel Cars") reads as an employer, and the text after it becomes the title.
- **A place SCB does not list** ("Exempel AB, Torslanda", "Beta Ltd, Reading") becomes the title. Both fields were wrong before; the organisation is now right.
- **Undecided, so as before:** an employer, its place and a role on one line in three comma fields ("Exempel AB, Göteborg, Receptionist"); two organisations ("Exempel Konsult AB - Testledare hos Kund AB"); a name with a preposition inside it ("Exempel Vård i Fokus AB - Undersköterska"); an employer whose name ends in SE, SA or NV; a department on its own line between the employer and the role.
- **A dated employer line with its place, above lines with no end mark,** reads as before when there are several. A single such line is read as the role, also when it is a description ("Exempel AB, Göteborg 2016 – 2020" / "Byggde tjänster").
- **A lone dated employer above description lines with no end mark** ("Exempel AB 2020 – 2023" / "Byggde tjänster" / "Testade system") gives the first of them as the title. It was read as the organisation before.
- **A period above an employer line above a role line** has no title, as before: a third line would have to be searched for.
- **" · " is no header separator** (replaced by the amendment of 2026-12-26), so the product's own export ("Montör · Exempel AB") is imported with both names in the title. A test renders a saved CV, imports it and pins that the role never leaves the title.

**The corpus.** `docx-company-first-header` is the only arm that moves: three of its eight markers (Klarna AB, Västra Götalandsregionen, Consid AB) move to their own field with v10, and two more (Chalmers tekniska högskola, Göteborgs universitet) with v11. Volvo Cars, Sigma IT and Hvitfeldtska gymnasiet stay swapped. No other arm, gate verdict or entry count moves.

## Amendment 2026-12-25 (#2358) — an education's attached lines

D3 says "An education has no description, so under Utbildning they are routed with the lead." An education now has one. A prose run below it (rule 4) is its description, and the lines above its anchor (rule 3) are still routed. The rules, and the two readings that apply only under an education heading, are in ADR 0194's amendment of 2026-12-25.

## Amendment 2026-12-25 (#2465) — a Word list item is evidence in D3; see ADR 0192

A DOCX line now says whether Word holds it as a list item. How D3's rule 4 and the reading of a two-line header use it is decided in ADR 0192, amendment of 2026-12-25 (#2465), D19.

## Amendment 2026-12-26 (#2574) — a middle dot between two known names is read as the dash, where the entry cannot be built without it

Additive. It replaces one limit of the amendment of 2026-12-25 (#2420): **" · " is no header separator.** Every example is invented.

**Why it is not one more row in the separator table.** The product's own export writes "Montör · Exempel AB", and so do many CVs. The same glyph also glues a list ("Excel · SAP") and a name to its terms or its town ("Montör · Heltid", "Exempel AB · Göteborg"). Read as a plain separator, or on the ground that nothing speaks against it, it invents jobs out of lists and replaces employers that are read right without it.

**What counts as right.** The measure of a saved CV is the CV itself, not what " - " gives for the same lines: the dash is misread in several layouts, and a CV that is saved cannot be edited. So the dot is read only where the whole block of lines around it is understood.

**Which lines** (`DottedHeader`). A line of at most 500 characters with exactly one middle dot and no colon, whose two sides are each a name and nothing more once the date at its end is off:

1. One side is, whole, an organisation or a school by the forms of this ADR. "Region Skåne sommaren", "Exempeluniversitetet juni" and "Exempeluniversitetet (Heltid)" are not. After a school only a place may follow ("Högskolan i Borås"). A word in front of the employer that is known as something else makes it no name: a preposition or another word that joins a role to its workplace ("via Exempel Bemanning AB", "Hos Exempel AB"), a word in lower case, an occupation ("Butikschef Exempel AB") or one of the leading words in `occupation-title-form`, which are forms of employment, seniority and licence ("Vikarie Exempels kommun", "Senior Exempel AB").
2. The other is, whole, the name of an occupation (`OccupationTitles`): a head of an occupation-name in the taxonomy snapshot, or an occupation word. In an education it is a degree or a programme: its last word names studies, or that word is followed by a subject of one word ("Kandidatexamen i historia"). An occupation name is a degree only beside a school ("Civilingenjör"), never beside a company, where it may be a placement. That holds also where the name ends as a degree does ("Webmaster").
3. The text can be normalized. Half a surrogate pair or U+FFFE makes the key of a name throw, here and in the occupation deriver after the import.

**When** (`ReadWithDots` in the segmenter). The section is read without the dot. A block, the lines between two blank lines, where any entry can be built stays as it is. A block where none can is read once more with the dots written as " - ", when every line in it is understood:

- each line that holds a dot or a date of any kind is such a header, or that header's date,
- the first of them opens the block, and the date stands at the same place for every header: at its end, on the line below or on the line above,
- no other line in the block is an employer's name, or a known role and an employer with another separator ("Säljare, Exempels kommun"). In a job section no field of such a line is written as an employer's name either, whatever stands beside it ("Exempel AB, Kista", "Olika befattningar, Exempel AB", "Säljare, Hos Exempels kommun"): the lines below it may be roles at that employer,
- no employer's own block stands anywhere above it in the section. The roles below may be held at that employer ("Exempel AB, Göteborg" above "Distriktschef · Region Dalarna"). A block is an employer's own when a line of it names an employer and nothing else but a place, a department, a label or a date. In a job section it is so too when the block holds an employer's name and neither of its first two lines that say something names a known role. That covers a place no vocabulary knows ("Exempel AB, Kista"), a line about the company under its name, and a period in brackets, in front of the name or inside the line ("Exempel AB (2015–2023)"), whether or not an entry was built from them. A department, or a word that ends as one, may be written together with the name there ("Exempel AB Säljavdelningen", "Arkitektkontoret Exempel AB"). In a line with a dot only what stands first counts, and so it is in a paragraph with no date. A block that no entry could be built from is an employer's own also when a line of it names no known role and has a field written as an employer's name ("Exempel Konsult i Kista AB", "Arbetsgivare: Exempel AB · Kista", "Konsultuppdrag via Exempel AB"), whatever the other lines say. A dated block that names one thing and no known role is an employer's own as well ("Exempel Cars" / "2015 – 2023"), unless that one thing has the form of a place or a department,
- in a job section, below an undated block that could not be read, or a dated one with no known role, the employer is not a region, which is also a sales district,
- in a job section, the employer is a school only where nothing but jobs with a known role stands above. A block that no entry could be built from counts as one when it holds a date and its first line opens with the role. Anything else may be a heading the lexicon does not know ("Utbildning och kurser" above "Civilingenjör · Exempels tekniska högskola", "Utbildning till undersköterska"), with or without a date, a list mark or a full stop. A company or a municipality is still read there, because a paragraph above a job is common and says nothing about it,
- in an education section, below an undated block that could not be read, an occupation beside a school is not read as a degree. A degree is ("Kandidatexamen · Exempeluniversitetet").

A field is written as an employer's name when it is one, alone or before a preposition, a colon, a dash or a date ("Exempel AB i Kista"), when it begins with the name of a region or with "AB", or when it holds one and no word but the last, of more than three letters, is in lower case. A form of organisation written as one word in lower case ("kommun", "stad", "aktiebolag", "handelsbolag", "kommanditbolag") is not counted between a name and a word that does not begin in lower case ("Exempels kommun Hemtjänst"). Before a word in lower case it is, because the line is then as easily a sentence ("Hjälpte Exempels kommun med IT"). That tells "Exempel Konsult i Kista AB" from "Skötte driften åt Nordprov AB".

The new reading is kept for a block only when it gives one entry for each header, beginning where the header does, with its two names and exactly the date written ("2020 –" is not "2020"), and when every word of the block is in a field of those entries, on a line short enough to be saved (2,000 characters). A paragraph below the block that is attached to its last entry is asked the same as the other lines of the block, and may hold no dot and no date: it may be a job that could not be read ("Receptionist, Nordprov ht-15"). Nothing outside the block may move. Otherwise the first reading stands.

The blocks are checked in one pass over the section. Where the dots would give a section more entries than it holds (100), the whole CV keeps its first reading: the entries past the limit are stored nowhere.

If an entry that can be built still has a middle dot in its title or employer, the whole CV keeps its first reading. "Montör · Nordprov, Göteborg" is split at its comma, and a dot read elsewhere must not be what saves it with the town as the employer.

What is stored as text is the line as the user wrote it. No boundary rule knows the dot, and nothing here runs in a section with no " · ".

**What is saved.** A CV that was saved keeps every entry, in its order and with its description, and every word it had, and may gain entries that could not be built before. A CV that was held back, because none of its jobs or none of its educations could be built, is saved when a dotted one can. The entries that still cannot be built are then kept word for word in a free section, as ADR 0196 says for every CV. A CV can therefore be saved with one job read and the others as text. `DottedHeaderChangesNothingElseTests` holds this over a generated set of CVs, with exact counts.

**Known limits.**

- An assignment in a block of its own under a consultant's job ("Testledare · Nordprov AB" / "2021 – 2023") is read as a job, with the client as the employer, when the consultant's own title is a known role. Nothing in the text tells the two apart. In the job's own block it stays that job's text.
- Not read: an employer, a school or a title no vocabulary knows; an employer with its town or unit behind a comma; a line with two dots; a subject of more than one word; a school with more than a place behind its name.
- A word in front of the employer that no vocabulary knows as something else is read as a part of its name ("Kund Nordprov AB", "Heltid Exempel AB", "LIA Exempel AB", "Sommarvikarie Exempels kommun"). So is a town ("Göteborg Nordprov AB"), which can be a part of a real name. The legal form shows where a name ends and nothing shows where it begins, and a list of such words would be fitted to the examples.
- Not read: an employer written in lower case ("region skåne"), and a job below an entry whose title is no known role and whose employer is a place or a department ("Ansvarig under ombyggnaden, Göteborg 2020 – 2021"). Such an entry looks like an employer's own block.
- Not read: every dotted job below a dated line that names no employer and no role the vocabulary knows ("Föräldraledig" / "2019 – 2020", "Lärare 2015 – 2018"), or below a job whose role it lacks, written without a dot or with the employer first ("Lärare, Exempels kommun", "Exempels kommun · Lärare"). Nothing in the text tells such a line from an employer's own block.
- An employer's own block is not seen when it writes something else with a dot in front of the name ("Olika befattningar · Exempel AB"), which is the shape of a job whose role the vocabulary lacks ("Lärare · Exempels kommun"). Nor is it seen when no vocabulary knows the employer and more than a known place stands beside it ("Exempel Cars, Kista", "Exempel Cars" above "Detaljhandelskedja"), or when its name begins or ends as a department does ("Arkitektkontoret Exempel"), with a date or without. The dotted jobs below at a company or a municipality are then read, also where that is a client; those at a region or a school are not.
- An employer's own block with no date is not seen when its name has both a preposition in it and a word of more than three letters in lower case ("Exempel frisör i Kista AB"), or stands behind such a word ("Konsultuppdrag och tjänster via Exempel AB"). Nor is it seen when a word in lower case follows "kommun", "stad" or another of the forms above, and a label or a word and a preposition stands before the name ("Arbetsgivare: Exempels kommun hemtjänsten", "Konsultuppdrag via Exempels kommun hemtjänsten"). That is the form of a sentence that names a customer. The dotted jobs below at a company or a municipality are then read. The other way round, a short line about a customer ("Byggde åt Nordprov AB") has the form of a name and stops the dotted jobs of its block and those below it. So does a line that names a municipality and goes on with a name, when no other word of more than three letters before its last one is in lower case ("Samarbete med Exempels kommun Hemtjänst"), and a sentence that writes the form with a capital ("Hjälpte Exempels Stad med IT"). A sentence about a municipality in a paragraph of its own can stop the jobs below it too, also in lower case ("Hjälpte Exempels kommun med IT").
- An employer's own block, with a date or without, may not be seen when a word in lower case follows one of the forms above, no job could be built from the block and a known role stands on one of its first two lines that say something ("Exempels kommun socialförvaltningen" / "2015 – 2023" / "Undersköterska", or "Exempels kommun hemtjänsten" above a list of roles). The dotted jobs below at a company or a municipality are then read, also where that is a client.
- An employer on a line inside a job's block, as in a section without blank lines, is not seen when a word of more than three letters in lower case stands in its name, behind it or in front of it and is not the last one ("Exempel frisör i Kista AB", "Exempel AB med kontor i Kista", "Exempel AB norra distriktet"). "kommun", "stad" and the other forms above are such words before a word in lower case ("Exempels kommun hemtjänsten", "Exempels kommun avdelning nord", "Exempel handelsbolag verkstaden"). A form of two words is such a word too ("Exempel ekonomisk förening Butiken"). Such a line may be a sentence in the job's text ("Exempel AB är en detaljhandelskedja"). The dotted jobs below are then read, also at a region.
- A course or an assignment at a company or a municipality below a heading the lexicon does not know ("Utbildning och kurser", "Utvalda uppdrag") is read as a job there. So is a degree at a school when such a heading stands anywhere in a job's own block: the heading is then a part of that job.
- An employer no vocabulary knows is not seen below a dotted job. "Exempel Cars" on the line under "Säljare · Region Stockholm" / "2020 – 2023" is that job's text. Nor is it seen in a block of its own with no date.
- Not read: a block with a year or a dot in a description line, or in a job section with a field written as an employer's name there ("Kunder: Nordprov AB, Beta AB"), with an open end ("2020 –"), with a note behind the period ("(vikariat)"), or with a bare year on the line below the header. The date or the word would be in no field, or another job may begin there. A bare year at the end of the header or on the line above it is read.
- Not read: a header with no date, or dated with a single month on the line below it ("juni 2020").
- Not read: a degree with a subject beside a bare year where the school is written first ("Exempels universitet · Kandidatexamen i historia 2018"). What a year leaves behind can look like a subject.
- Not read: a dotted header below a sentence in the same block where it is the first header there, or in the same block as an entry that can be built.
- A job with no date and no dot, in the same block below a dotted one, is that job's text, as it is without the dot.

## Amendment 2026-12-27 (#2556) — a sentence above a job's header is not its title, where the vocabularies know the role and the employer

Additive. It replaces one sentence of ADR 0194's amendment of 2026-12-25 (#2358): "A job's run is read as before." Every example is invented.

"Ledde testarbetet." above "Testledare" / "Prov AB" / "2017 – 2020" was saved as the job's title, with "Testledare" as the employer, or held the CV back. The title feeds the occupation proposal and the matching. Under an education heading such sentences were already set aside (#2358).

**The education's rule is not enough for a job.** It takes the sentences off when any readable header stands below them. A job's title can end in a full stop too, and it can stand above an employer, a town or a department and a period. Read by that rule, "Ansvarig för test och kvalitet." above "Prov AB" / "Stockholm" / "2017 – 2020" lost its title, and "Testledare - Exempelskolan." was dropped, with its period given to the next job. Nothing in the first line tells a title from a sentence, so the lines below must say it.

**The rule** (`JobRuns`). The sentences a run opens with, as ADR 0194 defines them, are set aside when no entry can be read with them in place, one can be read directly below them, and:

- the role and the employer of that entry are both known: one is the name of an occupation (`OccupationTitles`, without a leading form of employment or seniority), the other names one organisation or school and nothing else, or an organisation and its town,
- the field reader gives the entry exactly those two names. "Prov AB - Göteborg" above "Testledare" is an employer and its town, and the field reader splits that line in two. Today's reading has the employer right, so it stays,
- none of the sentences is a name or a header itself: it does not open with the name of an occupation, whatever follows it ("Personlig assistent.", "Butiksbiträde m.m.", "Testledare med personalansvar.", "Testledare vid Exempelskolan."), it is no school whose first word says so ("Högskolan i Exempelstad.", read as the employer with its mark on), and no header split by a dash or a bar ("Testledare - Exempelskolan.") or with a middle dot,
- where a period stands directly below them ("2017 – 2020" / "Testledare - Prov AB"), the last of them cannot be split into two fields by any separator, no dated line stands directly below the header, and no job below holds another date the rule sees: a year, a number range, a short date or a period. The period may otherwise be the sentence's, and the date the header's,
- in the other form no job below holds a second line that is only a period. That is the period of a job which was not cut from it, and it would be in no field and in no text,
- the line that dates each job below is a period that is stored whole. "2017/08 – 2020/06" is stored as no period (ADR 0136), and "2017 – 2020 (vikariat)" without the words in brackets, and the line is left out of the job's text. Where no job can be read, every line is kept as it is written,
- the job section is not read for its middle dots, as one that holds a dot is unless every dot of the CV is left. Such a section is read twice, and the dots of the whole CV are read or left together. With the rule on, a CV that is saved today was held back because a job under Erfarenhet kept a dot in its employer and the degree under Utbildning needed its own.

Sentences above the section's first job are the section's text. Above a later one, after a blank line, they are that job's description, as D3's rules 2 and 3 say.

**Measured** (`SentencesAboveAJobMeasurementTests`, every CV, each field on its own). 136,080 CVs, with none, one or two sentences or one without a full stop, seven titles of which one is known and five end in a full stop, nine employers of which five are known, and 30 orders of the lines, some with a second role in the header and some with later jobs in another form. The rule can help only where both names are known, so the numbers show what moves in these layouts, not how common the case is:

| | before | now |
|---|---|---|
| titles and employers that are right in a saved CV | 344,117 | 346,035 |
| CVs with more of them right and none lost | | 924 |
| CVs where one that was right no longer is | | 45 |
| CVs with a wrong one more | | 293 |
| CVs held back that are now saved | | 153 |
| CVs saved that are now held back | | 0 |

- The 45 are the first limit below. All of them write a second, known role in the header. In 18 the employer of the same job is right instead, in 9 the employers of the other jobs are, and in 18 nothing is won.
- The 293 are 213 with that second role and 80 where a later job is written in another form (the second limit).
- Of the 153, 43 are read right in full. In 30 the other jobs name no employer and are kept as the section's text. In 60 all three jobs have the second role as their title, and in 20 the later jobs are false (the first two limits). Without the sentences they are read so too.
- 260 of the 924 also have a wrong field more. In 180 of them an employer is won and the second role becomes the title.
- The earlier code was run on the same CVs on 2026-12-28 and gave the same readings as the test's own "before".

The counts say nothing about a layout that is not generated, among others a middle dot elsewhere than in a job's header, an education in another form, a Word list, a year or a number in the text, a unit as the second role, and a later job dated on its own header line below a first job in two lines.

**Known limits.** Each is a row in `JobRunsTests`.

- A title that ends in a full stop is read as before, except one that opens with no known role and stands above a known role and a known employer, in either order: the known role is then the title ("Ansvarig för test och kvalitet." / "Prov AB" / "Testledare" / "2017 – 2020"). A unit the occupation list holds is a known role ("IT-support", "Boendestöd"). The same goes for such a title above a period and a job in one line with no date of its own: that job is then saved with the period of the line above it. "Nuvarande" and "Sommaren 14" are no dates the rule sees. Where every job has a second role in its header, every job gets that role as its title. An employer above a role and a client ("Exempels kommun." / "Testledare" / "Prov AB") is set aside in the same way, and so is a university whose first word does not say that it is one ("Exempels universitet."). The line is kept as text.
- A later job that is written in another form than the first is read as it is without the sentence, which can be wrong: "Testade system" / "Butiksbiträde" / "2014 – 2017" is a job called "Testade system". A later job dated on its own header line or in brackets ("Butiksbiträde, Butik Exempel AB 2014 – 2017") below a first job in two lines is the text of that first job, with its date.
- Sentences above a later job may belong to the job above them. Nothing in the text says which, and they become the text of the one below.
- Only two forms are read: the role and the employer on a line each directly above a range, and a range directly above both on one line. Not read, among others: a period at the end of the role's or the employer's line, or above or between the two, a role or an employer that itself ends in a full stop, a town between the employer and the range, a single year, a job with no period, a sentence that opens with a list mark or holds a dash or a bar, and above a range also a sentence with a comma, " på " or " hos " and a job whose text holds a year or a number range such as "10-15".
- Not read: a sentence that opens with an occupation ("Testledare med tio års erfarenhet."), nor any sentence beside it.
- Not read: sentences above jobs where one has a period that is not stored whole.
- Not read: a sentence that does not end in a full stop, a question mark or an exclamation mark ("Ledde testarbetet i två projekt"), nor any sentence above such a line.
- Not read: sentences above an employer no vocabulary knows, in either order ("Testledare" / "Exempel Cars", "Exempel Cars" / "Testledare"), or a role none knows ("Dataövningsansvarig" / "Prov AB"). Where the unknown employer stands first, today's reading has the employer right and the sentence as the title. Setting the sentence aside would swap the two names.
- Not read: sentences above a period, a header and the next period with no text between them.
- Not read: sentences above jobs where a later one stays in the text of the one above it, below a period or without an employer.
- Not read: sentences in a job section with a middle dot in it, also where the dot stands in a job's text, unless the dots of the whole CV are left.
- A Word list with a loose line, under a job whose employer opens in lower case ("eProv AB"), is read as an entry of its own (#2465). So it is with a sentence above the job. Before the rule it was the job's text there, because the role was taken for the employer.
- "Heltid" is still read as the employer in "Montör, Heltid" above a period. A list of forms of employment was tried and left out: with it, CVs that are saved today were held back.

## Amendment 2026-12-28 (#2465) — a header is read without its period

Additive. Every example is invented.

**Cause.** `Testledare, Exempel AB (2020 - 2023)` was saved with the title "Testledare, Exempel AB (2020" and the employer "2023)": the dash inside the period was read as the dash between a role and an employer. `2020 - 2023 Testledare, Exempel AB` had its period in the title. Only a period that ended the line, or stood on a line of its own without brackets, was taken off before the header was split.

**The two readings.** The period is read first, as before. The entry is then read twice: as it is written, and with that period moved (`EntryHeader.WithPeriodLast`):

1. Every line of the entry that is only the period in brackets becomes a line with the period without them.
2. On the first line, the period in brackets is moved last, with a comma before it. The brackets, the list mark of that line and a colon, a comma, a dash, a bar or a full stop beside the period go with it. It stays when a letter or a figure follows ("Konsult, Studio (2005 - 2010) Design").
3. A period that opens the first line is moved last when a word with a capital letter follows. A bare year is not, because it can be part of a name ("2000 Provare AB"); one in brackets is.

**Which one is used** (`ReadFields`). The second reading is used when the entry can be saved with the names it gives, a role and an employer or a degree and a school, and when it can be saved with neither reading. Otherwise the entry is read as it is written, word for word as before this amendment: its names, its description and what the list rule of ADR 0192 is told. An entry that could be saved can therefore still be saved, also where its employer is only a piece of the period ("2023)"), and where a name with the period moved would be longer than a name may be. There is no step where a user completes an entry that lacks a name, so a CV without one that can be saved is not imported.

The second reading is also refused where it takes a name that was right, or where a line became a name only by where it stands:

- all that follows the period is the employer or the school as written, and the second reading would cut that text in two or make a role of it: `2010-2013, Provgymnasiet, Kista`, `2015-2018, Exempels kommun, Socialförvaltningen`, `(2015-2018)` over `Restaurang Provet på Söder`, `2020-2023, Provhuset` over `Nordprov AB`. It is used when a vocabulary knows one of the two parts as a role or a degree (`2020-2023, Testledare, Exempel AB`);
- the employer or the school as written is one a vocabulary knows, and would become the role or the degree (`Exempeluniversitetet, Juridiska institutionen (2010-2013)`), or the role or the degree as written would become the employer or the school (`Exempeluniversitetet (2012-2015): Göteborg - Civilekonom`);
- one of the two names would hold a middle dot (`Montör · Exempel AB`; `Exempel AB · Kista` under a period in brackets). A dot left in a name also keeps the dotted entries below from being read;
- under a period alone, the line ends as a sentence (`Ansvarade för drift - Azure och nätverk.`) and not in an employer a vocabulary knows ("Exempel ek. för.");
- the employer or the school is a known town ("2010-2013, Provgymnasiet, Göteborg"), or opens with a small letter ("Testledare, heltid");
- under an employer alone, the line below is the role or the degree only when a vocabulary knows it. `Ansvarade för kundkontakter` under `Exempel AB (2020 - 2023)` is text;
- under a role alone, the line below is the employer or the school only when a vocabulary knows all of it as one, with or without a known town: not `Fotograferade bröllop för Exempel AB`, `Samarbetade med Exempel AB` (a word with a small letter, other than "och", before a word with a capital), `Kund: Exempel AB`, `Heltid, Göteborg` or `Provhuset, Göteborg`, and not when the header is itself an employer or holds a colon. Where the period has no spaces at its dash, as in `Testledare (2020-2023)`, the line below was the employer before and still is;
- a header with two names, with or without a list mark, is not the role over the line below it (`Konsult, Testledare` / `Heltid, Göteborg` / `(2020 - 2023)`).

A date on the role's own line under an employer with its period, `Exempel AB (2015 - 2023)` over `Testledare 2019 - 2023`, is no field of the entry. It stays as a line of the description, without the comma or the dash before it, unless it is the entry's own period.

Which entries with a middle dot are read (the amendment 2026-12-26) is asked of the names as they are written, for every entry above them. So the roles below an unknown employer's own block ("Exempel Cars (2015–2023)" over a line about the company) are still not split at their middle dot, and `Montör · Exempel AB` below `Exempels kommun, Socialförvaltningen (2020 - 2023)` still is. No new form of a period is read, and the verbatim block (`RawText`), the period and the user's own sections are unchanged.

**What it changes** (2026-12-28, invented CVs, every layout weighted equally, so these are not shares of real CVs). Measured against the code before this amendment with a program that is not in the repository: 42 header forms with the period in up to 14 places, over 27 kinds of text and lists, with and without a next entry. In the second column no vocabulary knows the role or the degree.

| | Known role or degree | Unknown |
|---|---|---|
| Layouts | 629 811 | 450 898 |
| Read as before | 237 750 | 183 984 |
| Better, and nothing worse | 215 529 | 153 964 |
| Differ, with no right role, employer, degree, school or period gained or lost | 155 475 | 101 284 |
| An undated entry written as a list below the header becomes text, or in an education a line under the user's heading: limit 1 of ADR 0192 | 13 720 | 9 143 |
| A line of the description is now one of the names | 7 423 | 2 572 |
| Held back now and saved before | 0 | 0 |
| An entry that could be saved, or a right role, employer, degree, school or period, lost outside that limit | 0 | 0 |

A layout can stand in two of the rows. No layout got a false entry more, one more saved entry with a wrong name, or a word that stands in no field, apart from "hos", "på" and "at" between two names. Two entries in one section, 21 504 pairs of forms: none is held back and none has an entry fewer that could be saved. Nor in 8 100 with a middle dot in one of the entries.

**Known limits.** In none of them is a name lost that was right. The counts are of the two sets together.

- **Two names in the order they are written.** Where the employer or the school stands first and no vocabulary knows the role or the degree after it, the first name is read as the role: `2020-2023, Provhuset, Testledare`, `Provhuset, Testledare (2020 - 2023)`. So it is when a known employer or school is followed by its town and then the role (`Exempel AB, Göteborg, Testledare (2020 - 2023)`), and with the school first. 35 527 layouts. The same line with its period last and no brackets is read so too.
- **What stands after the only name on its line is taken for the second name**, unless it is a known town or opens with a small letter: `Testledare, Heltid (2020 - 2023)`, "50 %", "120 hp", "Kista", a town abroad. After a role the role is right then, and before neither name was. After an employer or a school alone (`Provhuset, Kista (2020 - 2023)`) that name is read as the role. 103 411 layouts.
- **A line of text that ends in a study word** ("Läste fristående kurser") is read as the degree under a school alone. 394 layouts.
- **An employer no vocabulary knows, alone with its period over one that a vocabulary knows** (`Provhuset (2020 - 2023)` / `Nordprov AB`), is read as the role there. So it is with its period last. 450 layouts, with those that read so before.
- **A client under a role** is taken for the employer when nothing but its form says so: `Kund Nordprov AB`, `Startade Exempel AB`. `Kund: Nordprov AB` and `Samarbetade med Nordprov AB` are not, unless they were before. 1 279 layouts, with those.
- **A Word list is taken as text also below a header whose names are wrong**, when they are read with the period moved (`Ledde testarbetet.` / `Testledare` / `Prov AB` / `(2017 – 2020)`). An undated entry written as that list is then text: limit 1.
- **Below a sentence** the entry after a job is still not split off, whichever way its header is read. A sentence above a job is set aside only where the period stands on a line of its own without brackets (the amendment 2026-12-27). Above `Testledare, Prov AB (2017 – 2020)`, `2017 – 2020 Testledare, Prov AB` or `Testledare` / `Prov AB` / `(2017 – 2020)` it is still the title, so the table above does not hold there.
- **Read as before:** `Testledare, Exempel AB (2020/01 - 2023/06)`, "sedan 2020", `(2020 - 2023, heltid)`, `Testledare (2020 - 2023) på Exempel AB`, `2023 Testledare, Exempel AB`, a role above `Exempel AB (2020 - 2023)`, `Testledare, Göteborg` over `Exempel AB` over the period, `Säljare, egen firma (2020 - 2023)`, a role no vocabulary knows under `Exempel AB (2020 - 2023)`, `Exempel AB, Kista` under a role with its period, a role no vocabulary knows after a period without spaces at its dash (`2020-2023, Testare, Exempel AB`), a role alone with its period, and a header with a middle dot. A role alone whose period has no spaces at its dash loses the period from its title. It has no employer, so it is not saved either way.
