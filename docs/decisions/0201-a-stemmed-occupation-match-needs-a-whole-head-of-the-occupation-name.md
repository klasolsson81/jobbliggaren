# ADR 0201 — A stemmed occupation match needs a whole head of the occupation name

**Status:** Accepted · **Date:** 2026-12-15 · **Deciders:** `senior-cto-advisor` (the bound and the routing, `docs/reviews/2026-12-15-2367-senior-cto-advisor.md`), `dotnet-architect` (where the rule lives and the grammar, `docs/reviews/2026-12-15-2367-precode-dotnet-architect.md`), Klas Olsson (G0's occupation half, ADR 0197 Amendment 2026-12-15: his answer is open)
**Amends:** nothing in substance. ADR 0141 (D7's Consequences) and ADR 0197 (the replay's comparison rule, D3 and D12) each get a dated amendment section for what this one changes in them.
**Amended:** 2026-12-24 (#2365, #2213) by [ADR 0180](./0180-the-occupation-pickers-search-every-occupation-name-by-word-start-and-compound-head-on-the-server-over-the-derivers-shared-index-and-answer-in-rows-that-select-a-group.md)'s Amendment of that date: the exact pass also reads the taxonomy's words, and a title that is one of them, whole, is not read by the stemmed pass. The bound itself is unchanged. That amendment also says which of the accepted losses are recovered.
**Related:** [#2367](https://github.com/klasolsson81/jobbliggaren/issues/2367) (PR P of #2365) · [#2365](https://github.com/klasolsson81/jobbliggaren/issues/2365) · #2213 (PR 4 of #2365, the vocabulary) · #2209 (the bransch picker moves to `IOccupationSearcher`) · ADR 0040 · ADR 0074 · ADR 0079 · ADR 0141 D7 and D8 · ADR 0180 · ADR 0197 · AGENTS.md §5 · CLAUDE.md §9.6
**Measured against:** base `bb1e8e325` (`origin/main`), taxonomy version 30, and the branch's working tree before its first commit, so no head commit is named. All readings are of 2026-12-14 and 2026-12-15, times in UTC.

> **Provenance.** Written by `adr-keeper` for the driving session from its brief (CLAUDE.md §9.2, §13); it adds no decision of its own. The bound and its routing are senior-cto-advisor's ruling of 2026-12-15 on #2367. Where the rule lives and the grammar are dotnet-architect's pre-code sitting of the same day. The `docs/reviews/` files named in this ADR are local and gitignored: they are absent from a fresh clone and from GitHub, so every rule and every operative number is restated here, and a review file is named as provenance only. The numbers are dated readings of finished events, not live numbers. The probe that produced them (`Probe2367.cs`) is not committed; the tests under *Pins* hold the rows that matter. Every occupation title, employer and school quoted below as a field is invented. The occupation-name labels and group labels are the JobTech taxonomy's own. No box was read and no real CV. security-auditor reviews this change after the code (*What survives this ADR*); her verdict is not part of this record.

---

## Context

The occupation deriver (`OccupationCodeDeriver`, ADR 0141 D7) turns a free-text title into SSYK level-4 groups (yrkesgrupper). It reads the 2 153 JobTech occupation names of taxonomy version 30 that map to a group, in two passes:

1. **The exact pass.** The normalised title equals an occupation name (ordinal, ignoring case, no diacritic folding).
2. **The stemmed pass.** The field and each name label are reduced to Snowball lexemes by the same `ITextAnalyzer.ToLexemes(…, Swedish)`, and a name is a candidate when they share a lexeme.

The stemmed pass has one gate, **the spread gate** (Klas 2026-06-21; senior-cto-advisor, Variant C). The shared lexeme must be distinctive: its occupation names stay within fewer than `MaxGroupSpread = 4` distinct groups. The anchor test `GroupSpreadGate_AnchorsBracketTheThreshold_AgainstLiveSnapshot` pins the band around 4 against the live snapshot. **This ADR changes neither the gate nor its test.** Until now no ADR owned the gate: ADR 0040 is superseded (by ADR 0076), ADR 0074 has no gate text, and ADR 0180 D2 only fences the shared index off from the deriver's quantities.

**What the gate could not see.** It counts the groups a lexeme fans out to. It cannot see whether the shared lexeme is the occupation itself or only a qualifier of the name or the tail of its compound. [#2367](https://github.com/klasolsson81/jobbliggaren/issues/2367) reports a welcome-guide run on a real CV and states "5 of 7 groups wrong on a real CV, measured 2026-11-30". The guide adds every proposal as a selected chip, so a wrong group is a selected chip and the years in the occupation land on it. The fault is in the deriver's stemmed pass: `CvImportAnalysis` only builds the list of sources and hands it to `DeriveManyAsync`. Three invented fields, measured on 2026-12-14 at base `bb1e8e325`, show three ways it happens:

| Invented field | Group reached | Through the name | What the field shares with the name |
|---|---|---|---|
| "Systemutveckling med inriktning mot webb" | Behandlingsassistenter och socialpedagoger m.fl. | "Projektledare, social inriktning" | the qualifier of the name |
| "Ledande utvecklare" | Installations- och serviceelektriker | "Ledande montör, el" | one word of a head of two words |
| "IT-konsult" | Informatörer, kommunikatörer och PR-specialister, and Personal- och HR-specialister | "PR-konsult", and "HR-konsult/PA-konsult" | the tail of a compound |

**Three facts frame the decision** (senior-cto-advisor, 2026-12-15):

1. **The bransch picker is already on the wrong engine, by ADR 0180's own record.** ADR 0180's Context says the deriver's gate is right when an engine proposes from a CV and wrong where the user chooses. D6 kept `/foretag` on the deriver for scope only and filed #2209 (the picker moves to `IOccupationSearcher`). D2 already rejected one engine with two modes as a flag argument. So the picker's recall is no reason to loosen the deriver, and a split per consumer inside the deriver is already rejected on record.
2. **The guide pre-adds every derived proposal as a selected chip** (`occupation-section.tsx`). A wrong proposal is therefore a selected chip with years attributed to it. A missing one falls back to the occupation search in the same Yrken step (ADR 0180). The harm is asymmetric where the deriver's output lands.
3. **The replay's stored occupation side predates this change for the cohort's whole life.** What follows from that is ADR 0197's Amendment 2026-12-15, and nowhere else (*The replay*).

## Decision

**In the stemmed pass a name is admitted only when the field's lexemes hold every lexeme of at least one head of the name. The heads are read by a rule that is a versioned data file, loaded once when the import chain is registered, so the Api, the Worker and the counts-only replay read one rule. Nothing else of the deriver changes.**

### D1 — The bound

- **The predicate.** A name is admitted in the stemmed pass only when the field's lexemes hold every lexeme of at least one head of the name (`OccupationCodeDeriver.HoldsAWholeHead`). A head of two lexemes needs both.
- **The order, per name:** (1) the spread gate, unchanged and first, as the cheapest reject; (2) the head predicate, conjunctive; (3) the overlap score over the whole label's lexemes, unchanged; (4) `Consider`, unchanged.
- **The exact pass is not gated.**
- **Unchanged:** `MaxGroupSpread` and its anchor test, `MaxCandidates`, the ordering, the `SourceOrder` and `MatchedOn` rules, the port's members, and `DeriveAsync` ≡ `DeriveManyAsync([title])` (it delegates, and the predicate depends on nothing but the title and the name). The **values** of `MatchedOn` and `SourceOrder` can move: a group can cite another admitted name, and in a multi-title call a group's earliest source can move to a later title.
- **Nothing vacuous.** A head with no lexeme admits nothing, and a name with no head admits no field: vacuous containment would admit every field.

### D2 — The grammar

How a name is read into heads (dotnet-architect's grammar, which every measured variant below is built on):

1. A "/" starts a new alternative unless a lowercase letter follows it. "Föreståndare camping/stugby/vandrarhem" is one alternative that lists places, not three occupations.
2. An alternative's head is its text before the first ", ", ": " or " (", trimmed. The colon of an ordinal ("1:e Fartygsingenjör") is not followed by a space and does not cut.
3. An alternative with no text before its qualifier gives no head.
4. Each head is stemmed with the same `ToLexemes(…, Swedish)` the field uses, so a stop word inside a head ("i", "inom", "och") drops on both sides and containment stays symmetric.
5. A head with no lexeme admits nothing (D1).

" och " is not a separator: suspended-hyphen coordination ("Civilingenjör, väg- och vattenbyggnad") would break.

**The census this rests on** (the 2 153 mapped names of taxonomy version 30, measured 2026-12-14):

| What | Names |
|---|---|
| a slash followed by a lowercase letter | 1 |
| a slash beside a space | 0 |
| a comma not followed by a space | 0 |
| a parenthesis not preceded by a space | 0 |
| a colon followed by a space | 8 |
| under the grammar: a head with no lexeme | 0 |
| under the grammar: a head that does not open with an uppercase letter or a digit | 0 |

Heads by lexeme count under the grammar: 1 949 of one, 307 of two, 71 of three, 10 of four. The grammar reads differently from a slash-first reading on 5 names (the four ordinal names and the camping name) and from a comma-first reading on 29.

### D3 — The rule is data

The rule is `src/Jobbliggaren.Infrastructure/Taxonomy/occupation-head-rule.v1.json`, an embedded resource:

```json
{
  "ruleVersion": "1",
  "taxonomyVersion": "30",
  "alternativeSeparator": "/",
  "alternativeContinuesWhenLowercaseFollowsSeparator": true,
  "qualifierOpeners": [", ", ": ", " ("]
}
```

The algorithm (split, cut, stem, containment, the empty-head guard) is code; the separator, the continuation flag and the openers are data. The file names no taxonomy concept (`TaxonomyConceptIdGrammarTests.TheAssetLeftOut_NamesNoConcept`).

- **The loader.** `OccupationNameHeadRuleLoader` (internal, static) has `Load()` for the embedded resource and `LoadFrom(Stream)` as the test seam. It refuses a null document, anything that is not strict JSON, a missing or blank `ruleVersion`, `taxonomyVersion` or `alternativeSeparator`, a missing or non-boolean flag, an empty list of openers, an empty opener and a repeated opener. A message names the rule and, for an opener, its position in the list, never its content.
- **One rule for every reader.** The loaded rule is registered by instance in `AddCvImportChain`, as the module already does for the never-proposed skill concepts, so a malformed file stops the host at composition and not at the first derive. The Api, the Worker and the counts-only replay read one rule (ADR 0197 D12).
- **The digest.** SHA-256 over the rule's values joined by a line feed, in this order: `ruleVersion`, `taxonomyVersion`, `alternativeSeparator`, the flag written as `true` or `false`, then each qualifier opener in the file's order. The value is `E104BBA5B606EFAE953734719682A0ED40E5C40407437C4E51F15E98246D204A`, pinned by `OccupationNameHeadRuleArtefactTests.TheRule_IsTheRecordedOne`. A change to a value, or to the order of the openers, fails that test until the new digest is recorded. Two lines of the replay lie across the occupation rule boundary when their commits carry different values here (ADR 0197, Amendment 2026-12-15).
- **The lapse.** The conventions the rule reads were measured on taxonomy version 30. `OccupationNameHeadRuleArtefactTests.TheRule_WasReadAgainstTaxonomyVersion30` fails on a snapshot refresh until the conventions have been read again on the new names.

### D4 — Where it lives

- **`Infrastructure/Taxonomy`.** `OccupationNameHeadRule` is an internal sealed type whose method `HeadsOf(string label)` is pure and takes no analyzer, so it is unit-testable without a database, like `OccupationSearchRule`.
- **The deriver** takes the rule as a constructor parameter. It stems each head inside its existing lazy `BuildAsync` and keeps the lexemes of each head on its `NameEntry` (`HeadLexemes`). Each reader builds its own view (ADR 0180 D2), and the lifetime is the deriver's own cache: lazy, retried on a fault, a process singleton. There is no second cache.
- **Unchanged:** `OccupationNameIndex` (ADR 0180 D2: it holds no lexemes and no tokens) and the port `IOccupationCodeDeriver`'s members.
- **Two meanings of "head".** This head is not the picker's. `OccupationSearchLayerTests.Nothing_on_the_search_path_depends_on` now names the head-rule type and its loader, so neither takes a logger or an `HttpClient`.
- **Beyond `Infrastructure/Taxonomy`** the change touches three things: the one registration line in `CvImportChainRegistration.cs`, the one `EmbeddedResource` item in the Infrastructure project file, and the deletion of three false comments (*What survives this ADR*).

### D5 — What was measured

Two readings, each dated. Every field is invented.

**Sizes, before and with the bound.** Before: the deriver at base `bb1e8e325`, read 2026-12-14 23:22Z (the probe's own two-pass reading equalled the real deriver at base on all 321 fields, 0 differences, in the same sitting). With the bound: the probe's column for this rule (A3 below) of the same sitting, which the built deriver then reproduced in the branch's working tree on 2026-12-15 at 00:02Z.

| Set | Before: fields with a candidate, groups in all | With the bound |
|---|---|---|
| The issue's 20 fields | 18 and 36 | 11 and 12 |
| A wider set of 245 fields | 137 and 194 | 110 and 118 |
| 56 fields added after the pre-code sitting | 46 and 88 | 29 and 33 |
| Each of the 2 153 names fed as the field: names that propose at least one other group through the stemmed pass, and those other groups in all | 371 and 651 | 128 and 156 |

**Equivalence of the built deriver with the measured variant** (2026-12-15, 00:02Z; the real `OccupationCodeDeriver` with the committed rule, over a Testcontainers Postgres seeded by `TaxonomySnapshotSeeder`, taxonomy version 30):

| What | Differences |
|---|---|
| Fields where the built deriver differs from the variant | 0 of 321 |
| Names where it differs, compared on candidates, match kind and cited name, in order | 0 of 2 153 |

## Consequences

### Positive
- No proposal rests on a shared qualifier, a compound tail or a spelling accident of a name.
- One rule governs every reader of the deriver, and it is data with a digest and a lapse: a snapshot refresh fails a test by name, and a convention that breaks fails a snapshot test by name.

### Negative
- Fewer proposals for bare and generalised titles: the wider set goes from 137 to 110 fields with a candidate, and the issue's set from 18 to 11 (D5).
- `/foretag` answers fewer ordinary words until #2209 lands.
- The stem collision and whole-head employer names survive (*What survives this ADR*).
- One more data file whose lapse someone must read again on a snapshot refresh.

### The four consumers

- **Import** (`CvImportAnalysis`, through `DeriveManyAsync`): gains precision. A bare or generalised title gives fewer proposals.
- **Experience years** (`OccupationExperienceDeriver`, `DeriveManyAsync` per entry): one rule governs both, with no code change. Years from an entry whose stemmed matches drop become unattributed, not misattributed.
- **The guide** (`DeriveOccupationCodesQueryHandler`, behind the Yrken step): it pre-adds every derived proposal as a selected chip, so a wrong proposal was a selected chip with years on it. A missing one falls back to the occupation search in the same step (ADR 0180), which is the recall path. The Start step's unconditional line that proposals were filled in ("Vi har fyllt i förslag…") is false more often, and it stays #2365's. security-auditor's re-grade of her 2026-12-06 premise that occupation proposals are never auto-selected, set against this pre-add, is hers and is not decided here.
- **The bransch picker** (`ResolveOccupationDivisionsQueryHandler`, ADR 0141 D7): it resolves the typed word through the same deriver, so it narrows too. The re-measured values are in ADR 0141's Amendment 2026-12-15. #2209 is its remedy, and the deriver is not loosened for it.

### The accepted losses

Each one rests on a generalisation or a qualifier, which is the defect's own mechanism, and each falls back to the occupation search in the same guide step. Measured on the branch's working tree on 2026-12-15 at 00:02Z, with invented fields. The group lost, and the name it was reached through:

- **Bare words**
  - "Utvecklare": Mjukvaru- och systemutvecklare m.fl., through "Backend-utvecklare".
  - "Lärare": Förskollärare, through "Lärare i förskoleklass"; Grundskollärare, through "Lärare i grundskolan, årskurs 1-6"; Övriga pedagoger med teoretisk specialistkompetens, through "Lärare i kulturskolan".
  - "Säljare": Företagssäljare, through "Internationell säljare/Exportsäljare".
  - "Jurist": Övriga jurister, through "Biträdande jurist".
  - "Supporttekniker": Supporttekniker, IT, through "Supporttekniker IT".
  - "Arkitekt": Systemanalytiker och IT-arkitekter m.fl., through "IT-arkitekt". The exact name keeps Arkitekter m.fl.
  - "sjuksköterska": Övriga specialistsjuksköterskor, through "Medicinskt ansvarig sjuksköterska". Grundutbildade sjuksköterskor stays.
- **Groups reached only through a qualifier**
  - "Systemutveckling med inriktning mot webb" and "Konsult inom systemutveckling": Mjukvaru- och systemutvecklare m.fl., through "Civilingenjör, systemutveckling".
  - "Kundtjänst" and "Teamledare kundtjänst": Gruppledare för kontorspersonal, through "Arbetsledare, kundtjänst/Gruppledare, kundtjänst".
- **"Lärare i <subject>"** ("Lärare i matematik", "Lärare i svenska", "Lärare i engelska"): the three teacher groups above.
- **The ordinal names:** "Fartygsingenjör" loses Maskinbefäl, through "1:e Fartygsingenjör"; "Styrman" loses Fartygsbefäl m.fl., through "2:e Styrman".
- **The lowercase-slash name:** "Föreståndare camping" loses Hotellreceptionister m.fl., through "Föreståndare camping/stugby/vandrarhem".

They are scheduled for #2213 (PR 4 of #2365, the vocabulary). That is scheduling: whether the vocabulary recovers them is not verified, and no new issue is filed because they are that PR's stated scope.

### What survives this ADR

Each has its route, and none is closed here.

- **"Teamledare" still reaches Försäljnings- och marknadschefer, through the name "Teamledare".** The taxonomy files that whole name under the sales and marketing managers, so a field that holds the whole name reaches its group (measured 2026-12-15 at 00:02Z: the invented field "Teamledare kundtjänst" → Försäljnings- och marknadschefer). It is no deriver rule. Route: Klas's question 11 of #2365. No year count is written about it anywhere in this record.
- **The stem collision.** Snowball stems a subject noun and its practitioner alike. Measured 2026-12-15: all 137 one-word heads ending in "iker" have a subject noun (the head without "er") that stems like the head, and "Lärare i <subject>" reaches the head's group for 136 of them ("Lärare i matematik" → Matematiker och aktuarier, through "Matematiker"). The same holds for "-are": for 498 of 567 one-word heads the word without "are" stems like the head, and that word alone reaches the head's group for 494 ("Mål och budget" → Målare; "Apotek" → Apotekare). No measured variant fixes it without the losses of A3T or C3T (*Alternatives considered*). It is no containment bound and no vocabulary, so it is not #2213. Route: a new issue, a defect in delivered code (senior-cto-advisor: P2, `mvp`), measured at the head of this change before it is filed.
- **Employer and school names are fed as sources.** The import feeds every education Degree and Institution and every experience Title and Organization to the deriver. Measured 2026-12-15 over 67 invented employer and school shapes: 21 still reach a group, each by holding a whole head ("Exempel Frisör & Skönhet AB" → Frisörer) or an abbreviation head ("Kock & Co Exempel" → Inköps-, logistik- och transportchefer, through "Chief Operations/CO, flygledning"; 24 heads are one lexeme of at most three characters). The source policy belongs to the Application chain, and its fix needs a measurement first: how often the parser puts the role in Organization, read on the QA corpus. Route: a new issue (senior-cto-advisor: P2, `mvp`), its design written as scheduling. In this change the three sentences that said companies and schools "self-filter to no match", in the port `IOccupationCodeDeriver`, in `CvImportAnalysis` and in `OccupationExperienceDeriver`, are deleted because they were false (a factually wrong comment is a defect, AGENTS.md §5), and a stale name in the last of them (`ImportResumeCommandHandler.BuildDerivationSources`) is corrected to the type that holds it. The feed itself is unchanged.
- **Thirteen office lexemes still propose one of the four religious-office groups**, each an office's own name (for example "präst", "imam", "rabbin", "diakon"). Twenty-five lexemes did before (measured on the probe 2026-12-14); "Verksamhetschef" no longer reaches Chefer och ledare inom trossamfund. That narrows exposure and is not a trigger. Whether the thirteen need a never-proposed filter is security-auditor's to say; if they do, it is its own PR under ADR 0197's forward rule for occupations.

security-auditor reviews this change after the code, on three items: that filter question, her 2026-12-06 premise (*The four consumers*), and ADR 0197's Amendment 2026-12-15 (above all the rule that no figure is formed across the occupation boundary). All three are open when this ADR is written.

## Alternatives considered

The variants were measured on 2026-12-14 at base `bb1e8e325`, on invented fields. The exact pass is unchanged in every one. **A** is the bound of senior-cto-advisor's Addendum 2 of 2026-11-30 on #2365 as worded then: the field holds every lexeme of one head, a head being the name before its first comma, with a slash separating alternative heads. **C** admits a name when the field's lexemes and one head's lexemes stand in containment either way. **A3** and **C3** are A and C with the heads read by D2's grammar. **A3T** and **C3T** are A3 and C3 where only the head check reads the field cut at its own first comma or at the first of a probe-only list of prepositions (`av, från, för, hos, i, inom, med, mot, på, till, vid, åt`), while the spread gate and the overlap read the whole field. Two further variants of the first sitting (the slash-first grammar, and the cut applied to all three checks) were replaced by these.

| Measured 2026-12-14, 23:22Z | Today | A | A3 | C | C3 | A3T | C3T |
|---|---|---|---|---|---|---|---|
| Issue set, 20 fields: fields with a candidate | 18 | 11 | 11 | 15 | 15 | 10 | 15 |
| Issue set: groups in all | 36 | 12 | 12 | 21 | 21 | 11 | 24 |
| Wider set, 245 fields: fields with a candidate | 137 | 108 | 110 | 113 | 113 | 107 | 114 |
| Wider set: groups in all | 194 | 115 | 118 | 131 | 133 | 114 | 137 |
| 56 later fields: fields with a candidate | 46 | 25 | 29 | 35 | 36 | 25 | 39 |
| 56 later fields: groups in all | 88 | 29 | 33 | 48 | 51 | 28 | 60 |
| Each of the 2 153 names as the field: names that propose another group by the stemmed pass | 371 | 122 | 128 | 133 | 139 | 121 | 147 |
| Those other groups in all | 651 | 149 | 156 | 161 | 168 | 147 | 189 |

### Alt A — A3: every lexeme of one head, heads read by D2's grammar (chosen)
**For:** it is the bound Addendum 2 set, on a corrected grammar. The head names the concept (Evans 2003). Once #2209 lands, the deriver serves one actor, the proposing engine (Martin 2017, ch. 7). A3 and C3 drop exactly the same wrong rows of the issue's table, and A3 keeps a group only where a head sits in the field.
**Against:** it drops bare generalisations and groups reached only through a qualifier (*The accepted losses*), and it leaves the stem collision and whole-head employers (*What survives this ADR*).

### Alt B — A: heads read comma-first
**For:** it is the bound as Addendum 2 worded it.
**Against:** a wrong parse for the data (dotnet-architect). It drops the second alternative in the 18 names where a slash follows the first comma ("Arbetsledare, kundtjänst/Gruppledare, kundtjänst" gives only the head "Arbetsledare"); it keeps the qualifier after ": " inside the head in the 8 names that use it ("Koordinator: kultur, media, …" gives the head "Koordinator: kultur"); and it never cuts " (". The slash-first reading, the other probe grammar, cuts the four ordinal names at the colon of the ordinal, so their head is the bare number, and any field that holds that lexeme admits them ("Avdelning 1" reached the ordinal names' groups before this change). Measured on the names as fields: A 122 names and 149 groups, A3 128 and 156.

### Alt C — C3: containment either way
**For:** it keeps bare words, the right ones among them: "Lärare" keeps its three teacher groups, "Utvecklare" keeps its group. It is measured and it is a one-predicate change.
**Against:** A3 and C3 drop exactly the same wrong rows of the issue's table. They differ only on bare generalisations, where the field is a proper subset of a head, and what the reverse direction keeps there is decided by spelling and not by meaning:
- "Elektriker" reaches only "Filmelektriker/TV-elektriker" (the hyphen splits it into two lexemes), and never "Installationselektriker", which is one lexeme.
- "Konsult" reaches the PR and HR groups through "PR-konsult", which are #2367's own groups.
- "VD" reaches the VD-assistant group (Chefssekreterare och VD-assistenter m.fl.) through a modifier ("VD-assistent").
- "Verksamhetschef" reaches Chefer och ledare inom trossamfund, through "Verksamhetschef inom trossamfund".

Pre-added as selected chips, each of these is a false lift (ADR 0079 STEG 3 (d)), and the last proposes a religious group from an ordinary title. Measured: C3 139 names and 168 groups against A3's 128 and 156.
**Klas override.** Klas has the last word, and C3 is measured and is a one-predicate change. Its cost is that spelling class, pre-selected. **What would change the choice:** Klas choosing question 11 (a) in PR G of #2365, which offers derived proposals unselected. A false proposal is then noise and not a lift, and C3 for the CV path is a measured, one-predicate change to reconsider there.

### Alt D — A3T: the field cut before the head check
**For:** it also drops the stem collision's wrong group ("Lärare i matematik" no longer reaches Matematiker och aktuarier).
**Against:** it discards the field's qualifier, so "Lärare i grundskolan" loses Grundskollärare. It trades the stem collision for a right match. It needs a curated list of prepositions, which is a second definition of a word boundary beside the tokenizer (dotnet-architect: every word on the probe's list except "hos" is already in `swedish.stop`, so the cut must run on raw text before stemming), which is a DRY failure (Hunt and Thomas 1999). Measured: 121 names and 147 groups.

### Alt E — C3T: containment either way, with the cut
**For:** it keeps the three teacher groups for "Lärare i matematik".
**Against:** it re-admits the reported class by phrasing. "Konsult inom systemutveckling" and "Konsult på Exempelbolaget" give the PR and HR groups while "IT-konsult" does not, and "Elektriker, installation" reaches Ljus-, ljud- och scentekniker. An answer that flips between a compound and a preposition is not explainable (AGENTS.md §5). Measured: 147 names and 189 groups.

### Alt F — Two modes in the deriver (a bound for CV proposals, none for the picker)
**For:** the picker keeps its recall.
**Against:** rejected on record by ADR 0180 D2, as a flag argument (Martin 2008, ch. 3; Fowler 2018, "Remove Flag Argument"). It also costs a new Application port (the signature is frozen) or keyed DI, a second admission rule over the same cache, an ADR of its own and architecture-test updates (dotnet-architect). #2209 is the picker's remedy.

### Alt G — A never-proposed filter for the religious-office groups in this change
**For:** it would settle the thirteen office lexemes at once.
**Against:** it is a different change-reason, a membership set over output ids. ADR 0197's forward rule ties such a filter to a shrink of `occupationTransitions` and to security-auditor's sitting. The head bound is an input-dependent admission predicate, and bundling the two would hold a live P1 fix behind an Art. 9 membership decision. What A3 does here is close the non-office path (25 lexemes become 13).

## Record corrections

senior-cto-advisor's Addendum 2 of 2026-11-30 on #2365 set the bound this ADR builds. Three of its sentences are corrected here:

- **"Recall is kept for qualified names"** holds only where a name's head sits in the field. Its example "Lärare i matematik" has no right group under A, A3, C or C3: the head "Matematiker" stems to `matematik`, which the field holds, so the field reaches Matematiker och aktuarier and loses the three teacher groups.
- **The rejection of reverse containment** now rests on the spelling class of Alt C, not on that example.
- **Its figure for the years one entry carries is withdrawn.** It was read off a real CV. Every value in this change's record is invented.

## The replay

How a replay line is read across this change is ADR 0197's Amendment 2026-12-15 and nowhere else.

## Pins

- **`Jobbliggaren.Application.UnitTests`, `Taxonomy/`:**
  - `OccupationNameHeadRuleArtefactTests`: the lapse (`TheRule_WasReadAgainstTaxonomyVersion30`), the digest (`TheRule_IsTheRecordedOne`), and that the committed file loads through the real loader.
  - `OccupationNameHeadRuleLoaderTests`: the loader's refusals, naming the rule.
  - `OccupationNameHeadRuleTests`: the parse, one test per name convention, over invented labels that mirror each convention, so they survive a snapshot refresh.
  - `OccupationCodeDeriverHeadPredicateTests`: the predicate over lexeme sets.
  - `TaxonomyConceptIdGrammarTests.TheAssetLeftOut_NamesNoConcept`: the rule file names no concept id.
- **`Jobbliggaren.Api.IntegrationTests`:**
  - `OccupationCodeDeriverHeadBoundTests` (the real deriver over the seeded snapshot): by concept id, in both directions. Fields that share a stem but hold no whole head do not reach the name's group, fields that hold a whole head reach it through the stemmed pass, an exact name is still an exact match, and `DeriveManyAsync` reads each field against the bound on its own.
  - `OccupationNameHeadRuleSnapshotTests`: the premises of D2 on every mapped name through `OccupationNameOracle`, with no counts so nothing decays: every name has a head, every head has a lexeme and opens with an uppercase letter or a digit, no head holds a qualifier, and a slash left in a head is followed by a lowercase letter.
- **`CvImportChainRegistrationParityTests`:** the module registers eight services, the head rule among them, and the head rule is the loaded artefact registered as an instance. It holds the hosts to the module (ADR 0197 D12).
- **`CvImportReplayCompositionTests.TheContainer_HoldsTheLoadedOccupationHeadRule`** (ADR 0197 D3).
- **`OccupationSearchLayerTests.Nothing_on_the_search_path_depends_on`:** the head-rule type and its loader depend on neither a logger nor an `HttpClient`.

## Amendment 2026-12-15 (#2418, ADR 0202) — the item "Employer and school names are fed as sources" is closed

Additive. D1 to D4, the head rule, *Pins* and the other items under *What survives this ADR* are not touched, and the item's own text above is not edited. It was written by `adr-keeper` for the driving session from its brief and adds no decision of its own.

**The item is closed.** It said the source policy belongs to the Application chain and that its fix needed a measurement first: how often the parser puts the role in Organization, read on the QA corpus. [ADR 0202](./0202-the-occupation-deriver-is-fed-an-education-entrys-degree-and-an-experience-entrys-title-never-a-place.md) holds both. The measurement (2026-12-15, base `d0c4e04de`) is its D4: the role lands in Organization in 2 of the 43 layout arms and in 6 of 194 parsed experience entries. The policy is one static Application type, `OccupationDerivationSources`, which the import's union and the years pass both call, and which feeds an education entry's Degree and an experience entry's Title and never an Organization or an Institution. The item was filed as #2418.

**Two sentences of the item are no longer true.** "The import feeds every education Degree and Institution and every experience Title and Organization to the deriver" and "The feed itself is unchanged" described the feed before this amendment. What stays true is the item's own record of 2026-12-15: the three false comments it names were deleted in the change that carried ADR 0201, and its reading of employer and school shapes is the state before the policy changed, which is not re-read here.

**What the closure costs** is ADR 0202's: a company-first line loses the role's proposal, and the segmenter swap is [#2420](https://github.com/klasolsson81/jobbliggaren/issues/2420).

**The replay.** How a replay line is read across the policy change is ADR 0197, Amendment 2026-12-15 (#2418, ADR 0202), and nowhere else. The head-rule digest of D3 above is not the key of the policy change; the policy has a digest of its own.

## Amendment 2026-12-23 (#2369): a role name without a trade proposes nothing

Closes the item about "Teamledare" under *What survives this ADR*. The item's text is not edited. Klas's answer in chat, 2026-12-23: a CV that only says "Teamledare" gives no occupation proposal.

- **The rule.** `RoleNamesWithoutATrade` (Application) lists the occupation names that say a role and no trade. It holds one name, "Teamledare". `OccupationCodeDeriver` leaves the listed names out of both passes. This is the one exception to "the exact pass is not gated" in D1. A trade in the same field is still read: "Fordonsmontör, tidigare teamledare" gives Fordonsmontörer.
- **Why a list.** Nothing in the taxonomy tells such a name from another. The spread gate sees one group, and the name is its own whole head. Projektledare and operatör need no entry, because the spread gate already drops them.
- **Proposals already stored** cite the name in `MatchedOn`. The three reads that show them leave those out, and no stored row is changed. A stored row keeps one name per group. If an exact "Teamledare" won over a weaker match on a trade in the same group, the read leaves out a group the CV does support. That is accepted: telling the two apart means reading the stored CV text again, a new upload proposes the group, and the stored proposals are deleted by the retention rules anyway.
- **What it costs.** A team leader in sales is not proposed the group either, and picks it. The bransch picker on `/foretag` uses the same deriver, so "teamledare" finds nothing there. The occupation search is not touched and still finds the name.
- **Not changed:** occupations a user has already saved.
- **The replay.** A run after this change can count fewer imports with an occupation proposal than one before it.

## Amendment 2026-12-23 (#2365): the item "Thirteen office lexemes" is closed

Klas answered on 2026-12-23 that a CV shall never propose a religious occupation. The filter is `ProposableOccupations`, over the output ids, and ADR 0197's amendment of the same day records it. This ADR's rule is unchanged: the deriver still reads the thirteen, for the bransch picker.

## Amendment 2026-12-24 (#2365): a title that can reveal faith, politics or a union is not read

`OccupationCodeDeriver` takes a title out before both passes when it is one a CV never proposes: what `never-proposed-occupations.v30.json` lists, and every name of a never-proposed group. Its stems then propose nothing in its place. The stemmed pass cites none of the listed names either. They still count in the group-spread, so `MaxGroupSpread` reads the same numbers. ADR 0197's amendment of the same date holds the decision and the list. Such a title also gives no years of experience, because the years pass uses the same deriver. The sentence above, that the deriver still reads the thirteen for the bransch picker, no longer holds: the picker reads the search (ADR 0141), and the names are taken out with the rest.

## References

- **Local reports (gitignored), provenance only:** `docs/reviews/2026-12-15-2367-senior-cto-advisor.md` (the ruling) · `docs/reviews/2026-12-15-2367-precode-dotnet-architect.md` · `docs/reviews/2026-12-14-2367-measured-readings.md` · `docs/reviews/2026-12-15-2367-pr-head-measurements.md` · `docs/reviews/2026-11-30-2365-senior-cto-advisor.md` (Addendum 2 and Decision 8).
- **Issues:** #2367 · #2365 · #2213 · #2209.
- **ADRs:** ADR 0040 · ADR 0074 · ADR 0079 STEG 3 (d) · ADR 0141 D7 and D8 (amended 2026-12-15) · ADR 0180 Context, D2 and D6 · ADR 0197 D3, D9 and D12 and its Amendments of 2026-12-14 (R1, R5, P3 and the forward rule) and 2026-12-15.
- **Process:** AGENTS.md §5; CLAUDE.md §6.5, §9.2 (c) and §9.6.
- **Literature (as senior-cto-advisor cites it):** Martin 2017, ch. 7 and ch. 13 · Martin 2008, ch. 3 · Fowler 2018, "Remove Flag Argument" · Evans 2003 · Hunt and Thomas 1999 (DRY) · Ford, Parsons and Kua 2017, ch. 2 · Winters, Manshreck and Wright 2020, ch. 7.
- **Code:** `src/Jobbliggaren.Infrastructure/Taxonomy/` (`OccupationCodeDeriver`, `OccupationNameHeadRule`, `OccupationNameHeadRuleLoader`, `occupation-head-rule.v1.json`) · `src/Jobbliggaren.Infrastructure/Resumes/Import/CvImportChainRegistration.cs`.
