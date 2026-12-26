# ADR 0067 — Sök-paritet med Platsbanken: yrkesgrupp-nivå-skifte, nya filter-dimensioner, facet-counts och typeahead-chip-sök

**Datum:** 2026-06-08
**Status:** Accepted 2026-06-08 (Klas-GO STOPP — Klas valde explicit Accepted-skrivning efter granskning av architect- + CTO-rapporterna 2026-06-08)
**Beslutsfattare:** Klas Olsson (produktägare)
**Relaterad:** [ADR 0062](./0062-fts-hybrid-search-and-infrastructure-query-port.md) (FTS-hybrid + `IJobAdSearchQuery`-port-SPOT — bevaras + utökas), [ADR 0043](./0043-taxonomy-acl-for-search-surface.md) (taxonomi-ACL — **amendas 2026-06-08:** kommun-dimension + yrkesgrupp-nivå-skifte, se ADR 0043-amendment), [ADR 0042](./0042-search-surface-information-architecture.md) (sök-yta-IA — Beslut B multi-värde-invarianter tillämpas; Beslut C typeahead-källa utökas; Beslut E presentation-vs-VO; Beslut F CV-matchning-out), [ADR 0039](./0039-savedsearch-aggregate-and-query-run-semantics.md) (SearchCriteria-VO + jsonb-dedupe — VO-expansion), [ADR 0040](./0040-smart-cv-derived-saved-search.md) (Smart CV-härlett filter — Q1 occupation-name-substrat korsref, CV-parsing-nivå reserverad Fas 4), [ADR 0045](./0045-performance-budget-and-fitness-functions.md) (perf-budget — read-query 300 ms p95, facet-count NBomber-gate), [ADR 0032](./0032-jobtech-integration.md) (JobTech-integration — POCO/sanitizer-allowlist + re-ingest), [ADR 0060](./0060-recent-job-searches-auto-capture.md) (N+1-count-cap), [ADR 0064](./0064-landing-stats-precompute.md) (precompute-cache-precedens vid perf-brott). TD-86 (sök/filter-hardening — **ERSATT/absorberad** av detta initiativ), TD-100 (yrkesfilter-UI-paritet — Fas E acceptance criteria), TD-93 (CV-matchning — occupation-name-substrat-korsref). CLAUDE.md §1 (civic-utility), §2.1/§2.3/§2.5 (lager/CQRS/perf-dom), §9.6 (in-block vs TD).

> **Livscykel-/proveniens-not:** Skriven 2026-06-08 av Claude Code (adr-keeper-disciplin) på explicit Klas-direktiv i Platsbanken-sök-paritets-startprompten ("ADR skrivs") + Klas val "Skriv som Accepted" (AskUserQuestion 2026-06-08) — medveten override av CLAUDE.md §9.4 webb-Claude-verbatim-konventionen (memory `feedback_klas_can_override_adr_verbatim_source`). Besluts-substansen är grundad i agent-domar 2026-06-08: dotnet-architect (Clean Arch/DDD-design + Klass1/Klass2-payload-korrigering — `docs/reviews/2026-06-08-sok-paritet-architect.md`), senior-cto-advisor (decision-maker, 8 multi-approach-domar + Q1/Q6-omdom efter Klas-svar — `docs/reviews/2026-06-08-sok-paritet-cto.md` + `-cto-followup.md`), discovery (`docs/research/2026-06-08-platsbanken-sok-paritet-discovery.md`). Klas-flaggade produktbeslut (Q1 CV-roadmap, Q4 distans, Q6 sök-semantik) besvarade av Klas 2026-06-08. Samma proveniens-mönster som ADR 0062 rad 9 / ADR 0050. Status **Accepted** per Klas explicit-val; Klas granskar prosan post-hoc per automerge-policy (ADR 0065).

---

## Kontext

JobbPilots `/jobb`-sökyta (ADR 0042/0043/0062) når inte 100% paritet med Platsbanken (arbetsformedlingen.se/platsbanken). Klas-direktiv 2026-06-08: matcha Platsbankens sök/filter/sortering till 100% (Län→Kommun, Yrkesområde→Yrke, Omfattning, Anställningsform) + en smart fritext-sök som kombinerar kriterier utan att tappa relevanta annonser.

Discovery 2026-06-08 (Klas-screenshots av Platsbankens UI + JobTech Taxonomy/JobSearch live-läsning + kodbas-kartläggning, fullständigt i `docs/research/2026-06-08-platsbanken-sok-paritet-discovery.md`) avtäckte paritets-gapet och **en fundamental nivå-avvikelse**:

- **Platsbankens "Yrke"-picker filtrerar på `ssyk-level-4` (yrkesgrupp, ~400)**, inte `occupation-name` (yrke, ~2179). Bevis: andra kolumnen visar SSYK-4-gruppetiketter ("Revisorer m.fl.", "IT-säkerhetsspecialister", "Övriga ekonomer"). JobbPilot filtrerar idag på `ssyk_concept_id` = **occupation-name-nivå** (ADR 0043 Beslut E). Det är fel dimension mot paritets-målet.
- **Kommun saknas** — JobbPilot har endast länsnivå (`region_concept_id`). ADR 0043 Beslut E sköt upp kommun pending en payload-verifierings-trigger; trigger-villkoren (payload-bekräftelse + användarsignal) är nu båda uppfyllda (`municipalityconceptid` finns i payloaden; Klas-direktivet är användarsignalen).
- **Omfattning, anställningsform, distans** är BUILD.md §2.1-scope men ej queryable. Distans är inte ett tillförlitligt payload-fält (måste härledas).
- **Live facet-count** ("Visa N annonser" per filterval) saknas.
- **Smart fritext-sök** (TD-86 query-token-parser) ej byggd. Klas-modell: typeahead-driven token/chip-komponist — tabba-komplettera allt i filtreringen (Län/Kommun/Yrkesgrupp/Yrke/Anställningsform) + ren fritext-fallback som aldrig kraschar sökningen.
- **Recall-gap** (TD-86 #1): "systemutvecklare" ~198 lokalt vs 800+ på Platsbanken — diskvalificerande för publik launch, rotorsak overifierad.

Detta är ett stort, fler-fasigt initiativ. Denna ADR är design-grindens beslut (Fas A); implementation levereras i efterföljande faser med PR per fas. Besluten är fattade av Klas + senior-cto-advisor (decision-maker) + dotnet-architect (Clean Arch-inramning) 2026-06-08; denna ADR strukturerar dem.

Bärande on-disk-korrigering (architect 2026-06-08): JobTech-payload-fälten delar sig i **två klasser**. **Klass 1** (`municipality_concept_id`, `occupation_group`) deserialiseras redan av `JobTechHit`-POCO:n och finns i `raw_payload` → STORED-kolumn populeras utan re-ingest. **Klass 2** (`employment_type`, `working_hours_type`) deserialiseras INTE av POCO:n → saknas i `raw_payload` → STORED-kolumn ger NULL tills POCO-tillägg + full re-ingest. Denna skillnad styr fas-sekvensen.

## Beslut

### Beslut 1 — Yrke-filter byter nivå occupation-name → ssyk-level-4 (Option A); occupation-name-substratet bevaras

Det primära yrke-filtret i paritets-UI:t blir **`ssyk-level-4` (yrkesgrupp)** via en ny STORED generated column `occupation_group_concept_id ← raw_payload->'occupation_group'->>'concept_id'` (Klass 1 — payload finns). Pickern går occupation-field → ssyk-level-4 (exakt Platsbankens två-nivå-yta; ingen tredje occupation-name-nivå i UI:t).

`ssyk_concept_id` (occupation-name) **bevaras** — kolumn + partial-B-tree-index finns redan on-disk och raderas inte. Den **byter roll** till (a) synonym-/recall-input på FTS-fritext-vägen (befintlig `IOccupationSynonymExpander`) och (b) **queryable substrat för framtida CV-matchning utan AI** (TD-93/ADR 0040). Retain-beslutet är kostnadsfritt (ingen migration adderar dem).

`JobAdFilterCriteria`-formen förblir `IReadOnlyList<string>` concept-id (strängar, ej strongly-typed VO) → EF Core 10 + Npgsql `Contains`-translation-fällan (`feedback_ef_strongly_typed_vo_contains_translation`) undviks. Endast filter-targets shadow-kolumn ändras.

**Reserverat till TD-93/ADR 0040 (ingen design här):** om CV-parsing mappar CV-yrken till ssyk-level-4 eller occupation-name eller båda. Option A:s nivå-val gör yrkesgrupp-matchning till det naturliga default-spåret (CV-sökning matchar då samma ubiquitous language som paritets-UI:t — Evans 2003 kap. 2/14), men det är en observation som informerar TD-93, inte ett låst beslut. Ingen UI-placeholder för CV-matchning (ADR 0042 Beslut F-disciplin).

**Bakåtkompat (Klas-GO-bärande):** gamla sparade sökningar i `saved_searches.criteria` bär occupation-name-concept-ids i `Ssyk`-listan. Nivåbytet kräver en **reverse-lookup-migration** (occupation-name → parent ssyk-level-4 via taxonomins `broader`-relation, deterministisk single-parent, distinct-normaliseras av ADR 0042 Beslut B invariant 1). Vald framför graceful degradation: tysta noll-träffar på en sparad bevakning vars syfte är att köras är värre än en synlig "Okänd kod"-label (CLAUDE.md §1). Levereras i Fas C2 tillsammans med VO-expansionen (Beslut 6).

**Avvisat:** Option B (occupation-name som exponerad UI-filterdimension nu) — Speculative Generality (Fowler 2018 kap. 3), bryter Platsbanken-paritet (tredje nivå Platsbanken saknar), föregriper ADR 0040 Beslut 3; Klas CV-roadmap pekar mot ssyk-level-4-matchning, inte mot B. Option C (occupation-name + ssyk-level-4 som konkurrerande UI-filter) — semantiskt oklart, paritets-/ubiquitous-language-brott.

### Beslut 2 — Nya filter-dimensioner via STORED generated columns; Klass 1 före Klass 2

Alla filtrerbara taxonomi-dimensioner modelleras som **STORED generated columns** med partial B-tree-index `WHERE <col> IS NOT NULL` — exakt ssyk/region-precedensen (F2P9) + search_vector (ADR 0062). Inline `raw_payload->>...`-query för filtrerbara dimensioner avvisas: ad-hoc jsonb-extraktion mot ~40k rader bryter sannolikt ADR 0045 read-query-budget (300 ms p95) och facetterad räkning blir ohållbar (CLAUDE.md §2.5).

**Sekvens (hård regel, styrd av payload-tillgänglighet):**
- **Klass 1 — `municipality_concept_id`, `occupation_group_concept_id`:** POCO + sanitizer-allowlist + payload på plats → STORED ADD COLUMN populerar från befintlig `raw_payload` **utan re-ingest**. Levereras i Fas B1.
- **Klass 2 — `employment_type_concept_id`, `worktime_extent_concept_id`:** `JobTechHit`-POCO:n deserialiserar dem inte → `raw_payload` saknar keys → STORED-kolumnen blir NULL för alla ~40k rader tills (1) POCO-tillägg (`JobTechEmploymentType`/`JobTechWorktimeExtent` + `[JsonPropertyName]`), (2) sanitizer-allowlist-verifiering, (3) STORED-kolumn, (4) **full re-ingest via snapshot-cron**. Att klumpa Klass 2 med Klass 1 döljer NULL-tillståndet = "falsk klar". Levereras i Fas B2 med explicit DoD att kolumnen är NULL tills cron kört.

Varje STORED-kolumn-migration mot `job_ads` (~40k rader) verifieras mot **Testcontainers Postgres** (ej InMemory — STORED-omberäkning + VO-Contains-fällan). Skriv-overhead (STORED-omberäkning vid ingest) är ej hot-path (snapshot-cron) — samma trade-off som ADR 0061/0062 GIN.

### Beslut 3 — Distans (work-place-model) defereras med payload-verifierings-trigger

`work-place-model` (Distans/Hybrid/På plats) är inte ett toppfält i JobSearch AdFields och inte en POCO-prop — distans måste härledas. Alla härlednings-vägar är svaga: relation-lookup = extern hop (bryter ADR 0042 rad 21 + ADR 0043 ACL); annan payload-key = overifierad; text-heuristik (`description ILIKE '%distans%'`) = låg precision som förorenar FTS-relevansen (ADR 0062). Klas-bekräftat 2026-06-08: **defer**.

Distans revisitas via en **payload-verifierings-trigger** (ej TD — overifierad extern datakälle-dependency, exakt ADR 0043 Beslut E:s instrument per CLAUDE.md §9.6): riktad raw_payload-prov-discovery bekräftar en stabil distans-key → Klass 2-behandling (POCO + re-ingest). Sker först när kärn-dimensionerna (yrke/ort/anställningsform/omfattning) gett paritet. Att jaga en overifierad härledning nu vore att riskera FTS-förorening eller ADR-brott för en enda checkbox (civic-utility: pålitlighet > täckning, CLAUDE.md §1).

### Beslut 4 — Facet-counts: total nu, per-option via ny port-metod (NBomber-gate)

**Total-count** ("Visa N annonser" för aktuellt filter) lever redan: `IJobAdSearchQuery.SearchAsync` kör en separat `CountAsync`, och `CountAsync`-porten finns. Levereras utan ny arkitektur.

**Per-option-count** ("Mönsterås (12)", "Mörbylånga (34)") implementeras som en **ny metod på `IJobAdSearchQuery`** (`FacetCountsAsync(JobAdFilterCriteria, FacetDimension) → IReadOnlyDictionary<string,int>`), **inte** en ny port. Mekanik: GROUP BY-aggregat per dimension med den facetterade dimensionen exkluderad ur WHERE (facett-semantik — count för dimension X reflekterar alla andra aktiva filter men inte X självt). En ny port skulle duplicera `ApplyCriteria`-filtret → SPOT-brott (ADR 0062 Beslut 3); en ny metod återanvänder filter-SPOT:en och faller under ADR 0062 Beslut 4:s provider-assembly-axel (GROUP BY-LINQ ⊂ Npgsql ⊂ Infrastructure).

Per-option-count är en **ny omätt hot-path** mot ~40k rader. **NBomber-mätning mot ADR 0045 (300 ms p95) är BLOCKING före per-option går live** (CLAUDE.md §2.5). Vid budget-brott: fallback till en precompute-/cache-strategi (ADR 0064-analog) — då blir det en perf-/kostnadsfråga som eskalerar till Klas (ADR 0045 Klas-lås). Facett-exkluderings-semantiken specas explicit i Fas D1 (annars fel siffror vs Platsbanken). Levereras i Fas D1.

**Avvisat:** N separata counts (N+1-explosion, ADR 0060 cappade redan vid 20); full defer av per-option (kärn-UX-krav, Platsbanken visar count på varje val).

### Beslut 5 — Smart fritext-sök: typeahead-chip-komponist + residual-FTS, över tre lager

Klas-modell (2026-06-08): användaren skriver "systemu" → typeahead-förslag → tabbar klart → strukturerat sök-chip; "göte" → "Göteborg" → tabbar klart. Man tabb-kompletterar **allt som finns i filtreringen** (Län/Kommun/Yrkesgrupp/Yrke/Anställningsform) OCH skriver ren fritext som inte finns i filtreringen (t.ex. "AI engineer") utan att sökningen kraschar. Tre samverkande delar i tre lager:

**(a) Utökad typeahead-suggest-källa (Fas D1).** ADR 0042 Beslut C:s `SuggestJobAdTermsQuery` (job_ads.Title ILIKE-prefix) **utökas** till en **union: (i) taxonomi-snapshot-labels** (via `ITaxonomyReadModel`, in-memory, ADR 0043) **+ (ii) job_ads-titel-prefix** (ADR 0042 Beslut C, oförändrad). Suggest returnerar `{kind, conceptId, label}` per förslag. Taxonomi-delen är in-memory-snapshot-prefix → bryter EJ ADR 0043:s extern-hop-förbud på sök-vägen. Detta är en **additiv utökning av ADR 0042 Beslut C** (korsref, ej supersession — job_ads-titel-vägen består). Read-query, ingen ny port; rate-limit per ADR 0042 Beslut C `SuggestPolicy`-mönster.

**(b) "Tabba-klart → chip" = FE-state (Fas E).** Ett tabbat förslag blir ett strukturerat filter-chip (FE känner `{kind, conceptId}`) → ingen parsning. Chip-state bor i FE (React, ADR 0042 Beslut A kollaps-/chip-yta). Backend tar emot redan-strukturerade filter-listor i `JobAdSearchCriteria` (Ssyk/Region/Municipality/OccupationGroup/EmploymentType) — exakt Fas C-dimensionerna.

**(c) Residual ren fritext = `ISearchQueryParser` (Application) + FTS-Q (Fas D2).** Det som inte tabbades till ett chip → `ResidualQ` → FTS-hybrid (ADR 0062). Parsern bor i **Application bakom porten `ISearchQueryParser`** (ren CPU, ingen Npgsql — Martin 2017 kap. 22), byggd som generalisering av `IOccupationSynonymExpander`-ACL-mönstret (Evans 2003 kap. 14, DRY). Kontrakt: `Parse(string) → ParsedSearchQuery(SsykConceptIds, RegionConceptIds, EmploymentTypeConceptIds, ResidualQ)`. Parsern körs på residual-strängen, inte hela råsökningen — disambiguering sker vid input (användarstyrt) snarare än via gissande backend.

**Kraschsäkerhet (Klas-krav) by design:** residual-Q går alltid till FTS-hybrid som recall-bevarande OR-term, aldrig som hård AND-exkludering. En fritext som inte matchar någon dimension är bara en FTS-sökterm — den kan ge noll träffar men kan aldrig krascha eller tomfiltrera sökningen.

**Kombinationssemantik (mildrad Klas-STOPP, Fas D2):** chips = AND-mellan-dimensioner / OR-inom-dimension (ADR 0042-invariant, redan låst); residual-Q = recall-bevarande FTS-term inom FTS-hybrid (ADR 0062). Session 1:s additiv-vs-AND-fråga mildras eftersom chip-strukturering är medveten; endast chip/residual-kombinationen bekräftas av Klas i Fas D2.

### Beslut 6 — VO-expansion: nya dimensioner i SearchCriteria; facets/tokens runtime

Per ADR 0039 Beslut 3-testet ("del av sökningens identitet?" → VO; "runtime-presentation?" → query-fält):
- **VO (sparas i `SearchCriteria`):** occupation_group, municipality, employment_type, worktime_extent (work_place_model om/när levererad). Var och en bär ADR 0042 Beslut B:s fyra invarianter (sorterad+distinct-normalisering för record-equality/jsonb-dedupe, `MaxConceptIds`-cap, tom-invariant, jsonb-bakåtkompat via tolerant converter).
- **Runtime (ej VO):** facet-counts, parsade tokens (rå `Q` sparas; parsning sker per körning, fryses aldrig i jsonb).

VO-expansion är en egen testbar batch (test-writer FÖRST, security-auditor för cap) och designas **tillsammans med** Beslut 1:s reverse-lookup-migration (Fas C2) eftersom båda rör samma jsonb-bakåtkompat-yta. Saknat jsonb-fält i gamla rader → tom lista (befintligt tolerant-converter-mönster, ADR 0042 implementerings-notat 2026-05-17 Yta A3).

### Beslut 7 — Initiativet levereras i faser; Fas A (denna ADR) är Session 1:s enda leverans

| Fas | Innehåll | Klas-GO |
|---|---|---|
| **A** | Design + ADR 0067 + ADR 0043-amendment (denna leverans) | Accepted-flip = Klas (utförd) |
| **B1** | Klass 1 STORED (`municipality_concept_id` + `occupation_group_concept_id`) + EF-config + migration (Testcontainers) + taxonomi-snapshot-utökning (kommun-noder + ssyk-level-4-noder) + seeder. Ingen re-ingest. | JA (40k-migration + ADR 0043-amendment) |
| **B2** | Klass 2 STORED (`employment_type` + `worktime_extent`) — `JobTechHit`-POCO-tillägg + allowlist + migration + full re-ingest (NULL tills cron, explicit i DoD) | JA (POCO + re-ingest) |
| **C1** | Runtime-query: utöka filter-SPOT (`JobAdFilterCriteria`) + `ApplyCriteria` + `ListJobAdsQuery`/Validator + `ITaxonomyReadModel`-DTO (kommun + ssyk-level-4) + integration-tester | JA (Beslut 1 nivåbyte) |
| **C2** | `SearchCriteria`-VO-expansion + Beslut 1 reverse-lookup-migration + jsonb-bakåtkompat (test-writer FÖRST, security-auditor cap) | JA (sparad-sökning-migration) |
| **D1** | Total-count (trivialt) + per-option facet-counts (`FacetCountsAsync`, NBomber FÖRE) + utökad typeahead-suggest (taxonomi-union) | NBomber-utfall kan eskalera |
| **D2** | `ISearchQueryParser` för residual-fritext — chip-AND/residual-FTS-semantik = Klas-STOPP | JA (Klas-STOPP) |
| **E** | FE-UI: Ort/Yrke-kaskad + Filter-panel + live-count + Rensa-textlänkar + typeahead-chip-komponist + ny färg-identitet | design-reviewer VETO + Klas-GO |
| **Tvärgående** | Recall-gap-mätning (TD-86 #1) efter B2+C1 | — |

Session 1 levererar **endast Fas A** (CLAUDE.md §9.2 — fas-skifte till kod-mot-40k-data kräver explicit Klas-GO; design-grinden stänger med ADR:er, ej migrationer). Fas B1-start = nästa session efter Klas läst ADR:erna.

**FE-paritets-detaljer (Fas E, från Klas-referens):** två-kolumns kaskad-pickers (Ort: Län→Kommun med "Välj alla kommuner" + Obestämd ort/Utomlands; Yrke: Yrkesområde→Yrkesgrupp); Filter-panel (Omfattning radio, Anställningsform checkbox-multi, Publicerad radio — befintlig `Since`/`IsNew`); live-count "Visa N annonser" per val; **Rensa** som röd text-länk per sektion (ej knapp); **ny färg-identitet** (mörkgrön-riktning, ej blå-vit — Platsbanken-inspirerad men ej kopierad; DESIGN.md-token-arbete, design-reviewer + Klas-GO). Sortering: Relevans / Datum (publicering) / Ansökningsdatum (ExpiresAt-mappning verifieras). Svensk-specifika filter (Körkort/Utbildningskrav/Anställningsstöd/Anpassad arbetsplats) = senare fas, ej paritets-kärna.

### Implementerings-notat 2026-06-09 (Fas C2) — VO-expansionens leverans-sekvens + reverse-lookup-mekanik

**Källa:** senior-cto-advisor-dom (a)–(f) 2026-06-09 (`docs/reviews/2026-06-09-sok-paritet-c2-cto.md`) + dotnet-architect F1–F8 (`-c2-architect.md`). Additivt notat — Beslut 1–7-brödtexten är orörd (ADR-immutabilitet). Notatet dokumenterar implementation av redan Accepted-beslut; inga nya arkitekturval.

- **Beslut 6-sekvensering (CTO (a)):** C2 levererar `SearchCriteria.OccupationGroup` + `.Municipality`. **EmploymentType/WorktimeExtent-VO-fälten följer sin query-wiring-touch** (post re-ingest, D1-grannskapet) — samma data-tillgänglighets-sekvensering som C1-CTO-dom (c) ("falsk klar"-disciplin: VO-fält utan ApplyCriteria-gren/query-param/data vore tyst-noll-träff-bevakningar eller död Domain-kod). Klassificeringen i Beslut 6 (alla fyra ÄR VO-dimensioner) omprövas inte — endast leveransen sekvenseras.
- **Beslut 1 reverse-lookup-mekanik (CTO (b)/(c)):** mappningskälla = taxonomins `broader`-relation (live-verifierad 2026-06-09: 2179/2179 occupation-names har exakt 1 ssyk-level-4-parent — Beslut 1:s determinism-antagande håller, ingen amendment). Mekanism = eager EF-data-migration (`C2SearchParityReverseLookupAndRecentExpansion`) med **frusen migration-ägd embedded resource** (`occupation-name-to-ssyk-level-4.v30.json`, one-shot-genererad, regenereras aldrig — migrations-immutabilitet); set-baserad jsonb-transform med nyckel-existens-predikat, COLLATE "C"-sorterad lagrad form, fail-loud vid omappbara ids, dokumenterat lossy `Down()`. Lazy on-read + runner-jobb avvisade (CTO (c)).
- **Occupation-name-dimensionen avvecklad ur sök-identiteten (CTO (e)/(f)):** `Ssyk` utgick ur `SearchCriteria`-VO:t, `JobAdFilterCriteria`, `ListJobAdsQuery`/validator/endpoint-param, `ICapturesRecentSearch` och Create/Update-commands. occupation-name-SUBSTRATET (job_ads.ssyk_concept_id + synonym-q-vägen) är orört per Beslut 1. `SearchCriteriaJsonConverter` fail-loud:ar på legacy-`"Ssyk"`-nyckel (aldrig tyst Skip).
- **RecentJobSearch-expansion i C2 (CTO (d)):** `_ssyk` → `_occupationGroup` + `_municipality`; `FilterHashCalculator` ny canonical-JSON (`{"q","occupationGroup","municipality","region","sortBy"}`); befintliga recent-rader RADERADES i migrationen (cache-data utan audit-trail-värdighet; ingen hash-versionering — YAGNI).
- **Wire-kontrakt-shim (architect F5):** `RecentJobSearchDto.SsykList`/`SsykLabels` behålls deprecated alltid-tomma (FE-zod kräver `ssykList`; C2 rör inte FE); nya fält sist. Tas bort i Fas E med FE-picker-bytet (?ssyk= → ?occupationGroup=).

### Implementerings-notat 2026-06-10 (Fas D2) — ISearchQueryParser-kontrakt reconcilat mot post-C2-dimensionerna

**Källa:** senior-cto-advisor-dom VAL 1–6 2026-06-10 (`docs/reviews/2026-06-10-sok-paritet-d2-cto.md`) + dotnet-architect (`-d2-architect.md`) + code-reviewer (`-d2-code-review.md`) + security-auditor (`-d2-security-audit.md`). Additivt notat — Beslut 5c-brödtexten är orörd (ADR-immutabilitet). Notatet dokumenterar implementation av redan-Accepted Beslut 5c; inga nya arkitekturval. CC skriver grundat i agent-domarna (C2-precedens, samma proveniens-mönster som notatet 2026-06-09; CTO VAL 3 dömde mekanik-konkretisering → implementerings-notat, ej amendment, ingen Klas-STOPP).

- **Kontrakt-reconciliation (CTO VAL 1, architect-tabell):** Beslut 5c skrevs FÖRE C2 och namngav `ParsedSearchQuery(SsykConceptIds, RegionConceptIds, EmploymentTypeConceptIds, ResidualQ)`. Levererat kontrakt = **`ParsedSearchQuery(string? ResidualQ)`** — inga dimensions-fält. C2 avvecklade `Ssyk` ur sök-identiteten (notat 2026-06-09); post-C2-SPOT är `JobAdFilterCriteria(OccupationGroup, Municipality, Region, Q)`. Att tömma kontraktet till bara `ResidualQ` STÄRKER Beslut 5c:s intent ("disambiguering vid input snarare än via gissande backend") — det är mekanik-konkretisering, inte omtolkning.
- **Variant A+A (CTO VAL 1):** parsern extraherar INGA dimensioner ur residual-strängen. Dimension-disambiguering är FE-chip-ansvar (Beslut 5b/Fas E), inte backend-gissning. Dimensions-fält som alltid vore tomma från residual-vägen = Speculative Generality (Fowler 2018). Avvisat: Variant B (1:1 token-lyft, dubblerar FE-chip-ansvar + tyst dimensions-AND mot recall-andan) och C (fuzzy, "gissande backend", explicit avrått av 5c).
- **Lager-placering (CTO VAL 2):** port `ISearchQueryParser` + `ParsedSearchQuery` i `Application/JobAds/Abstractions`; impl `SearchQueryParser` (`internal sealed`) i `Application/JobAds/Internal`. Ren CPU (ingen IOptions/taxonomi/Npgsql) → bor HELT i Application (Martin 2017 kap. 22). `IOccupationSynonymExpander`-Infra-precedensen gäller inte — den splitten motiveras av IOptions-binding som saknas här. `InternalsVisibleTo` (Application.UnitTests + Api.IntegrationTests) för unit-/integ-testbarhet.
- **EmploymentType/WorktimeExtent uteslutna:** NULL-data tills re-ingest Klass 2 körts (samma falsk-klar-gate som D1/FacetDimension). Tillkommer additivt vid B2-data, ej i D2-kontraktet.
- **Residual-Q-inkoppling (architect + Beslut 5 kraschsäkerhet):** `ListJobAdsQueryHandler` kör live-`query.Q` genom parsern; `ResidualQ` matar `JobAdFilterCriteria.Q` → q-FTS-hybridens OR-additiva gren (`JobAdSearchQuery.ApplyCriteria`, ADR 0062). Residual blir ALDRIG eget AND-villkor — kompilator-garanterat eftersom kontraktet inte har dimensions-fält (CTO VAL 1/4). `RunSavedSearch` parsar EJ om sitt Q (persisterat, redan validerat vid spar-tid via `SearchCriteria.Create`) — scope-korrekt, ej SPOT-brott.
- **Normaliserings-kontrakt:** whitespace-kollaps (inkl. tab/newline, IsWhiteSpace FÖRE Cc/Cf-strip), strip Unicode Control/Format (null-byte/C0/zero-width/RTL-override), sub-`SearchCriteria.QMinLength`(2)→null (1-tecken-`%a%`-near-full-scan-skydd), >`QMaxLength`(100)→rune-säker trunkering (backar aldrig mitt i surrogatpar — code-reviewer Major, åtgärdad in-block). Kastar ALDRIG. `QMinLength`/`QMaxLength` exponerade `public const` på `SearchCriteria` (parallellt med `MaxConceptIds`) → validator + parser refererar EN sanningskälla (DRY/SPOT, Hunt/Thomas 1999), ingen duplicering av literalerna 2/100.
- **Kombinationssemantik (Beslut 5 mildrad Klas-STOPP, CTO VAL 4):** chip/residual-kombinationen presenteras för Klas-GO **innan Fas E-wiring** (D2 wirar EJ FE-chip-state). Semantik: dimensioner AND-mellan / OR-inom (ADR 0042 B); residual-Q AND-block bredvid dimensionerna men OR-bevarande inom q-grenen (ADR 0062). D2 levererar backend-parsern unit-/integ-testbar standalone; chip-komposition är Beslut 5b/Fas E.

### Implementerings-notat 2026-06-10 (Fas E-uppdelning + E1b-leverans) — FE-design-grind splittad; suggest-kontrakt migrerat

**Källa:** senior-cto-advisor-domar 2026-06-10 (`docs/reviews/2026-06-10-sok-paritet-e1-cto.md` — E1-split, radius-mekanik, E1b-entanglement-återtriage) + dotnet-architect (`-e1-architect.md` — varm-canvas-token-arkitektur) + code-reviewer + security-auditor på E1b (`-e1b-code-review.md`, `-e1b-security-audit.md`). Additivt notat — Beslut 7-fastabellen (rad 104 Fas E) är orörd (ADR-immutabilitet); notatet dokumenterar Fas E:s leverans-uppdelning och E1b-implementation, inga nya arkitekturval. Klas-prompt 2026-06-10 låste design-riktning A "Papperskontoret" + varm papperston (`#FAF9F6`).

- **Fas E splittas i E1 (FE-design-grind) + E2 (sökyta-funktioner), och E1 vidare i E1a/E1b (CTO E1-split-dom):** E1b = ren kontrakts-plumbing (code-reviewer-gated), E1a = design-grind (design-reviewer VETO + Klas-GO). Sekvens E1b → E1a. Skäl: SRP-på-PR-nivå (Martin 2017 kap. 7) — design-ändring och kontrakts-plumbing har olika change-reasons och olika gater; en sammanslagen diff vore ogranskbar (SWE@Google kap. 9). Klas-prompten förutsåg sub-splittar ("STOR fas, förväntas sub-splittas E1/E2…").
- **Radius 12px→6px på /jobb-hero = cleanup, ingen ADR 0052-amendment (CTO-dom):** ADR 0052 Beslut 4:s "12px (`--jp-r-xl`) ENDAST hero" är en permissiv tak-regel (tillät 12px för hero, MANDATERADE det aldrig). Att sänka /jobb-hero till `--jp-r-md` (6px) gör `--jp-r-xl` oanvänd på /jobb men bevarar tokenet i token-lagret (landing-hero) — ingen substans-ändring, ingen amendment. Klas-promptens "fixa 12px-radie regel-1-brott" ÄR GO (`feedback_v3_designspec_veto_scope`: Klas nyare regler overrider tidigare ADR). Levereras i E1a.
- **Varm-canvas-token-arkitektur (architect-dom, för E1a):** ny `--jp-hero-canvas` i `:root` (`#FAF9F6`), scopas via `.jp-hero`-blockets background-källa (rör EJ app-wide `--jp-canvas` — /jobb-scoped, blast-radius-begränsat per ADR 0052 §Negativa); `.jp-hero`-klassnamnet bevaras; dark-värdet ärver `--jp-canvas` (`#0B1525`, ingen ny varm-dark-hex — stram palett, regel 5).
- **E1b-leverans (denna PR):** `GET /api/v1/job-ads/suggest` FE-konsumtion migrerad `string[]` → `SuggestionDto[]` (`{kind, conceptId, label}`, Beslut 5a). `suggestionKindFromWire` mappar wire-heltal (native enum utan JsonStringEnumConverter → Title=0..OccupationGroup=4) → namn, defensivt int|string-union (speglar recent-searches `sortByFromWire`). `JobAdTypeahead` renderar `label`; `kind`/`conceptId` parsas som kontrakt men chip-komposition är E2. Komponenten ej wirad live → noll UI-regression. 45 vitest gröna, pnpm build grön. code-reviewer 0 Block/0 Major/1 Minor (in-block), security-auditor APPROVED.
- **Scope-återtriage PENDING Klas-GO (CTO Approach A):** verifierat on-disk att `?ssyk=`→`?occupationGroup=`-param-renamet, `RecentJobSearchDto`-shim-borttagningen och live-pickerns nivå-skifte är **oupplösligt entanglade** med E2:s yrkesgrupp-skifte: FE:s taxonomy-DTO är stale (modellerar occupation-name, ej yrkesgrupp/kommun som backend `TaxonomyTreeDto` redan exponerar), och `buildJobbHref` delas mellan en korrekt konsument (recent-search bär C2-migrerade yrkesgrupp-ids) och en felmatad (live-pickern matar occupation-name-ids mot en backend-param som ignoreras). Att döpa om paramen utan picker-skiftet regresserar Yrke-filtret till noll träffar. CTO-dom: flytta alla tre till E2 som ett atomiskt block (samma commit-batch, `feedback_di_with_handlers_same_commit`). **Klas-GO 2026-06-10 (AskUserQuestion): "Bekräfta CTO Approach A" — E1b = suggest-only (levererat PR #39), param-rename + recent-shim + picker-nivå-skifte flyttade till E2. E1-scopet i Klas-prompten omförhandlat och bekräftat.**

### Implementerings-notat 2026-06-10 (Fas E1a) — /jobb-hero "Papperskontoret" varm papperston-canvas

**Källa:** nextjs-ui-engineer (bygge) + design-reviewer (VETO-gate, `docs/reviews/2026-06-10-sok-paritet-e1a-design-review.md`) + dotnet-architect token-arkitektur (`-e1-architect.md`). Additivt notat — Beslut 7 rad 104 orörd. Klas-LÅST design-riktning A "Papperskontoret" + varm papperston (2026-06-10).

- **Hero-omskinn:** /jobb-heron flippad navy-banner → content-first varm papperston-canvas (GOV.UK/1177). Ny token `--jp-hero-canvas` (#FAF9F6 light; ärver `--jp-canvas` #0B1525 i dark — ingen varm-dark-hex; /jobb-scoped, rör ej app-wide `--jp-canvas`; architect-dom). `.jp-hero`-klassnamnet behållet; `.jp-pagehero` (inre sidor) orörd och navy. Alla barn flippade vit-på-navy → ink-på-papper via `--jp-*`-tokens.
- **Regel-1-fixar:** drop-shadow på sökraden → border (papper, inte glas); 40px hero-titel → 28px H1-token (-0.02em). "12px-radie" verifierat redan compliant (heron använde `--jp-r-md` 6px — ingen 12px att fixa; rapporterat ärligt). Sök-knapp → navy-800 primary + vit text i båda teman (ADR 0052 navy-knapp-kontrakt). Dark: sökfältet ljust (#F0F4FB) + mörk text (paritet med `.jp-input`-konventionen).
- **Ny `--jp-placeholder`-token (#626B78, design-reviewer-rotfix):** WCAG AA ≥4.5:1 mot båda fält-bakgrunderna (#FFFFFF 5.39:1, #F0F4FB 4.89:1). Ersätter `--jp-ink-3` (3.5:1, under golvet) som hero-placeholder-färg → löser design-reviewer-VETO (2 Blockers placeholder-kontrast). `.jp-input`-instanserna med samma latenta fel är pre-existing, utanför E1a-hero-scope (separat a11y-touch; token nu tillgänglig).
- **Microcopy (ingen Platsbanken-verbatim):** H1 "Lediga jobb", label "Sök efter yrke, arbetsgivare eller ort" (var ordagrant "Sök på ett eller flera ord"), placeholder "t.ex. systemutvecklare Göteborg".
- **design-reviewer:** VETO (2 Blockers) → åtgärdade in-block → re-review **APPROVED** (0 fynd, riktning A korrekt träffad, WCAG AA båda teman). **Klas-GO på renderad UI kvarstår** (Beslut 7 rad 104) — Vercel-preview = rendered-review-källa.
- **docs-drift PENDING (E1a item 4, Klas-gated):** stale `#0B5CAD` → navy-800 i `jobbpilot-design-tokens`-skill är en spec-edit (klassificeraren blockerar CC-self-approve) → Klas kör `approve-spec-edit.sh`. **Not 2026-06-10:** E1a-PR (#40) mergades av Klas (rendered-GO) INNAN docs-drift hann approvas → docs-driften frikopplad från E1a-PR; folds in i nästa design-touchande PR (E2-split) efter Klas-approve. Hela design-tokens-skillen är dessutom genomgående v2-slate-stale (brand-ramp + focus + dark-värden, 5 filer) — Klas avgör scope (bara brand-600 vs full ramp) vid approve.

### Implementerings-notat 2026-06-10 (Fas E2a) — yrke-filter nivå-skifte till yrkesgrupp (ssyk-level-4)

**Källa:** dotnet-architect (E2a FE-kontrakts-spec) + code-reviewer + security-auditor + design-reviewer (`docs/reviews/2026-06-10-sok-paritet-e2a-reviews.md`) + empirisk backend-data-verifiering. Additivt notat — Beslut 1/7 orörda. Klas-GO E2 (Approach A) 2026-06-10. Fas E delas: E2a (yrke-nivå-skifte, denna PR), E2b (Län→Kommun-kaskad), E2c (live facet-count + NBomber), E2d (chip-komponist — kräver chip/residual-Klas-bekräftelse), E2e (Rensa-länkar/sortering).

- **Atomisk korrekthets-batch (CTO-dom):** FE-taxonomy-DTO + picker-datakälla + `buildJobbHref`-param + recent-shim + cap byts i EN commit (annars regresserar en konsument — `?ssyk=` ignoreras backend-side i C2 → tyst no-op-regression om FE skickar ssyk utan picker-skiftet). 20 filer, en commit.
- **Yrke-pickern skiftar nivå (Beslut 1, TD-100-kärna):** `occupationFields[].occupations` (occupation-name) → `occupationGroups` (ssyk-level-4, ~400, PRIMÄRT yrke-filter). occupation-name droppad ur FE-DTO (ACL — recall-substrat backend-side, Evans kap. 14). Rubrik "Yrken"→"Yrkesgrupper", "Välj alla yrken"→"Välj alla yrkesgrupper"; pill-label "Yrke" behållen (dimensionen, ej taxonomi-nivå — Platsbanken-paritet, design-reviewer-dom).
- **`?ssyk=`→`?occupationGroup=` atomisk rename** över alla call-sites (Fowler Rename Field, TS-säkrad): buildJobbHref/JobbUrlState, buildQuery/ListJobAdsQuery, page.tsx, picker, results+toolbar, recent-search-row/hero-chip.
- **recent-shim:** `ssykList`/`ssykLabels` → `occupationGroupList`/`occupationGroupLabels` (C2-reverse-lookup-migrerade ids). **Cap** `MAX_CONCEPT_IDS` 10→400 (ADR 0042-amendment, matchar backend `SearchCriteria.MaxConceptIds=400` — "Välj alla yrkesgrupper" slår aldrig i taket).
- **Municipality → E2b:** `Regions[].Municipalities` (290) + `MunicipalityList` finns på wire men modelleras EJ i E2a (ingen konsument; zod strippar). E2b inför Län→Kommun-kaskaden + dess DTO-fält atomiskt.
- **Empirisk data-verifiering:** live-endpoint `GET /api/v1/job-ads/taxonomy` bekräftar 21 yrkesområden, 400 yrkesgrupper, 290 kommuner populerade → pickern renderar äkta yrkesgrupper (design-reviewers data-kontroll löst).
- **Reviews:** code-reviewer 0 Block/0 Major/1 Minor (in-block), security-auditor APPROVED, design-reviewer APPROVED. tsc rent, 93 vitest gröna, build grön. **Klas-GO på renderad UI kvarstår** (Beslut 7 rad 104 — Vercel-preview).

### Implementerings-notat 2026-06-11 (Fas E2b) — Län→Kommun-kaskad + geografi-union region∪kommun

**Källa:** dotnet-architect (`docs/reviews/2026-06-11-sok-paritet-e2b-architect.md` — variant-analys A/B/B′/C/D) + senior-cto-advisor decision-maker (`-e2b-cto.md` — VAL 1–4) + code-reviewer + security-auditor + design-reviewer (`-e2b-*.md`). Additivt notat — Beslut 1–7-brödtexten orörd (ADR-immutabilitet). Klas-förauktoriserad natt-körning 2026-06-11 (autonom automerge-auktoritet E2b/E2e/E2c); ram-utvidgningen dokumenteras här explicit för Klas post-merge-granskning per ADR 0065.

- **Geografi-union i `ApplyCriteria` (CTO VAL 1, Variant D + A-normalisering):** när BÅDE region- och municipality-listan är icke-tomma kombineras de som **inkluderande union** (kommun-träff ELLER region-träff) i stället för sekventiellt AND — web-verifierat (architect + CTO oberoende, JobTech `GettingStartedJobSearchEN.md`) att Platsbanken/JobSearch behandlar geografi-filter inkluderande ("most local promoted"). Sekventiellt AND gav noll träffar för region=län-X + kommun-i-län-Y (vardaglig kombination). **Dimensions-läsning:** län ⊃ kommun är EN dimension (Ort) i två granulariteter, inte ortogonala axlar — unionen KONFORMERAR mot Beslut 5:s "OR-inom-dimension"; AND mot ortogonala dimensioner (yrke/q) består. Mekanik-konkretisering inom Accepted TD-100-paritets-mandat (D2-VAL-3-prejudikat) — ingen ADR 0042-amendment (Beslut B beslutade aldrig region×kommun-semantik; kommun-dimensionen fanns inte då). E2b:s deklarerade FE-only-ram utvidgades medvetet med ~10 backend-rader + 5 Testcontainers-tester (inkl. syntetisk region-only-annons som recall-garanti). **Avgränsning:** JobTechs "most local promoted"-RANKNING replikeras inte — paritet doms på resultatmängd; sort-ordningarna är explicita (ADR 0062 ts_rank för Relevance).
- **Ort-picker FE (TD-100 kommun-paritet):** Ort-pillen byter enkelkolumns Län → två-kolumns Län→Kommuner (samma `JobbFilterPopover`; enkelkolumns-läget borttaget, noll konsumenter). **"Hela länet"-raden togglar ETT region-id** (`?region=`, aldrig materialiserade kommun-ids — 414-skydd vid Kestrels 8KB request-line + en chip); kommun-rader togglar `?municipality=`. **Dual-axis-popover-kontrakt (CTO VAL 3):** optionala `groupAxis`-props (axel-medveten select-all/clear) — Yrke är degenererat enaxel-fall; mode-flagga avvisad (Flag Argument, Fowler). **Per-län-normalisering** (`lib/job-ads/ort-selection.ts`, 12 unit-tester): kommun-val släcker länets helläns-val och vice versa — ren UX-kosmetik ovanpå unionen, ingen korrekthets-bärare (denormaliserat state från URL/recent förblir korrekt backend-side).
- **`?municipality=` atomiskt:** buildJobbHref + buildPageHref (paginering) + hidden inputs (GET-form) + Suspense-key + selectedConceptIds (kind-agnostisk reverse-lookup) + toolbar-chips (ordning region → kommun → yrkesgrupp, delad MapPin — Ort är dimensionen) + recent-shim (`municipalityList`/`municipalityLabels` konsumeras; fanns wire-side sedan C2). FE-zod: `municipalities` REQUIRED på region-schemat (kontraktsdrift ska faila högt); `occupations` strippas fortsatt (ACL).
- **C2-shimmet borttaget (CTO commit-direktiv 3):** `RecentJobSearchDto.SsykList`/`SsykLabels` (deprecated alltid-tomma sedan C2, "tas bort i Fas E" per architect F5) raderade — FE-zod frikopplades i E2a. Kontraktstest-vakthund mot återuppståndelse.
- **"Obestämd ort/Utomlands" DEFERRAD med payload-verifierings-trigger (CTO VAL 2):** snapshotten saknar noderna (DB-verifierat 21 län/290 kommuner, inga pseudo-noder); de 1 293 ortlösa annonserna saknar BÅDA dimensionerna (globalt ortlösa — per-län-rad vore död UI-yta, ADR 0042 Beslut F); `IS NULL`-filterklass + `country_concept_id` overifierade. Trigger: riktad raw_payload-discovery + observation av region-only-annonser i snapshot-cron. **Explicit rest mot Beslut 7 rad 109:s uppräkning** — TD-100-stängning vid Fas E-slut kräver att resten är löst eller Klas-accepterad. De 1 293 nås via sök utan ort-filter under tiden.
- **E2c-facett-låsning (CTO VAL 4):** Municipality-facetten i `FacetCountsAsync` ska exkludera **hela ort-dimensionen** (både region- och municipality-listan) ur WHERE — samma dimensions-läsning som unionen; att exkludera bara municipality vore semantisk inkonsekvens (Evans kap. 2). Låser E2c-spec.

### Implementerings-notat 2026-06-11 (Fas E2e) — Rensa-röda-textlänkar + sorterings-labels

**Källa:** code-reviewer + design-reviewer (`docs/reviews/2026-06-11-sok-paritet-e2e-*.md`), båda Approved 0 Block/0 Major. Additivt notat — Beslut 7 rad 109 orörd. Klas-förauktoriserad natt-körning 2026-06-11.

- **Rensa = röd text-länk (rad 109 levererad):** ny kanonisk `.jp-clearlink` (`--jp-danger`, 13px/600/underline, `<button>` stylad som text-länk — "ej knapp" avser visuell behandling) ersätter accent-gröna `.jp-popover__clear`. Popover-kolumnernas Rensa + ny "Rensa alla filter" i results-toolbaren (nollar tre filter-axlar, bevarar q + sortBy/pageSize; synlig endast vid aktiva chips). WCAG AA verifierad i båda teman (light ≥5.7:1, dark ≥6.1:1).
- **Sorterings-labels (rad 109 "Sortering" levererad):** "Relevans / Datum (nyast) / Ansökningsdatum (sista ansökan)" — Klas-promptens E2e-ordalydelse 2026-06-11 (överrider rad 109:s "Datum (publicering)"-skiss; code-reviewer Minor 2 dokumenterad här). Gamla "Mest relevant (CV-match)" var FAKTAFEL: Relevance är ts_rank-FTS (ADR 0062), inte CV-matchning (ADR 0040 Fas 4+; ADR 0042 Beslut F förbjuder CV-placeholder). **ExpiresAtAsc-mappningen on-disk-verifierad:** `ORDER BY ExpiresAt ASC NULLS LAST` + Id-tiebreak = kortast kvar till sista ansökningsdag först.
- **Design-reviewer-rest (spec-edit, Klas-gated):** kontrasttabellen i tokens-skillen saknar danger-på-surface/canvas-paren i dark — design-skill-edit kräver `approve-spec-edit.sh`; lyft i morgonrapporten, ej autonomt.

### Implementerings-notat 2026-06-11 (Fas E2c) — live facet-counts: endpoint + FE + NBomber-mätning

**Källa:** dotnet-architect (`docs/reviews/2026-06-11-sok-paritet-e2c-architect.md`) + senior-cto-advisor (`-e2c-cto.md`, VAL 1–2) + code-reviewer + security-auditor (BLOCKING-tal) + design-reviewer (`-e2c-*.md`). Additivt notat — Beslut 4/7 orörda. Klas-förauktoriserad natt-körning 2026-06-11.

- **Endpoint `GET /api/v1/job-ads/facet-counts`** (architect §1, entydig dom — egen route, ej list-param): `?dimension=<OccupationGroup|Municipality|Region>` + filter-listor + q. `GetFacetCountsQuery`/handler/validator i Application — handlern kör `ISearchQueryParser` på Q (**residual-konsistens**: samma användar-input ⇒ samma WHERE som list-vägen, annars "Solna (12)" men listan visar 14); `ICapturesRecentSearch` MEDVETET ej implementerat (facett-räkning ≠ sökhändelse). Validator speglar list-validatorn (cap 400 + regex + Q-gränser) + `IsInEnum()` (numerisk out-of-range-bindning → rent 400). **Ingen `Total` i svaret** — talet ägs av `PagedResult.TotalCount` (SPOT; en summa ur X-exkluderad WHERE vore semantiskt fel). `Cache-Control: private, no-store`.
- **VAL 4 implementerad:** `ExcludeDimension` exkluderar HELA ort-dimensionen (båda listorna) för Municipality-/Region-facetterna (E2b-domen); 4 nya Testcontainers-tester inkl. geo-union-ärvning via SPOT.
- **`FacetCountsPolicy` 30/10s/user (CTO VAL 1 = Variant B, riktvärde):** least common mechanism — facet-burst (Ort-popovern ×2 parallella, debouncad ≥300ms) får inte dela budget med ListRead-RSC-refetcharna (svältnings-scenariot: delad 60/min-budget hade strypt LISTAN av sin egen dekoration). IOptions-bunden; security-auditor BLOCKING-verifierad i E2c-review.
- **NBomber-gaten (Beslut 4 "BLOCKING före live") uppfylld procedurellt:** D1-parkerade scenarierna aktiverade (Program.cs-selektor; omkalibrerade till 15 req/10s < 30/10s — D1-utkastets 90-mot-60/min-kalibrerings-fel löst strukturellt av policy-domen; reellt Stockholms-läns-id ersatte placeholder). **Lokal mätning 2026-06-11 FÖRE FE-wiring** (dev-korpus ~43k aktiva annonser): `facet_counts_occupation_group` **p95 = 26,8 ms** (p99 29,0; 120 ok / 0 fail), `facet_counts_occupation_group_reflected` **p95 = 25,0 ms** (p99 26,7; 60 ok / 0 fail) — ADR 0045-budgeten 300 ms hålls med ×11-marginal. Observe-only består; flip till blocking = Klas-lås (ADR 0045 Beslut 6). Architects fallback-trappa (covering-index → IMemoryCache → ADR 0064-precompute) behövdes inte och byggdes inte (YAGNI).
- **FE (CTO VAL 2 = Variant A):** per-option-counts i popover-raderna ("Solna (12)" — ny `.jp-checkitem__count`, mono+ink-2; saknad nyckel = 0, degraderad = inga tal, popovern fullt användbar) via `use-facet-counts`-hook (self-contained debounce ≥300ms + AbortController, enabled-gated på öppen popover) → route-handler `/api/jobb/facet-counts` (dimension-allowlist, tyst degradering). "Hela länet"-raden bär region-facettens count; Yrkes "Välj alla"-rad har medvetet ingen count (summa = semantiskt fel). **"Visa N annonser"-stängknapp** i popover-footern: N = list-svarets totalCount via ny `total-count-store` (useSyncExternalStore — toolbar-ön publicerar, hero-ön prenumererar; öarna saknar gemensam client-förälder pga streaming-arkitekturen). Knappen stänger bara — live-commit har redan applicerat filtren; commit-förväxlings-risken design-reviewer-dömd.

### Implementerings-notat 2026-06-11 (Fas E2f) — Klas rendered-feedback på E2b/E2c-ytan

**Källa:** Klas rendered-fynd mot Platsbanken-screenshots 2026-06-11 (samma process som ADR 0068 G2/G3 — Klas-direktiv låser riktningen) + design-reviewer/code-reviewer (`docs/reviews/2026-06-11-sok-paritet-e2f-*.md`). Additivt notat.

- **Tom kaskad-kolumn (Platsbanken-paritet):** höger kolumn i Ort-/Yrke-popoverna är TOM tills användaren valt län/yrkesområde — ingen auto-vald första grupp (`activeLeft` startar null, `groups[0]`-fallback borttagen). `rightEmptyText`-instruktionen bär flödet.
- **Markerade kommun-rader vid helläns-val:** kommun-raderna RENDERAS ikryssade när "Hela länet" är valt (tydligt vad valet omfattar). Klick på markerad kommun = **"hela länet minus den kommunen"** — region-id:t tas bort och länets ÖVRIGA kommuner materialiseras (bounded ≤48 ids/län). **Precisering av E2b-CTO VAL 1:** "aldrig materialiserade kommun-ids" gäller PÅ-toggling av Hela länet (414-skyddet + en chip består); minus-en-avmarkering är en annan användar-intent och materialiserar per Klas-direktiv (Platsbanken-beteendet). Komplettering av länets alla kommuner kollapsar tillbaka till region-id:t (URL minimal, "Hela länet" återmarkerad). Ny `toggleMunicipalityInRegion` (ort-selection.ts) + axel-medvetet `groupAxis.onToggleItem`-kontrakt (föräldern äger semantiken — kräver båda axlarna).
- **De-gröna rubriker (grönt = interaktion, inte information):** aktiv nav-länk + drawer-item → ink-text (accent-baren/border-left bär plats-indikationen ensam — GOV.UK-mönstret); jobb-/app-titlar → ink i light (dark var redan ink — nu konsekvent); träffräknar-talet, landing-peek-titlarna, översiktens datum-siffra → ink. Grönt består där det bär betydelse: primärknappar, checked-states, aktiva pills, fokus, riktiga länkar (`a:not(.jp-btn)`), semantiska brand-badges. **Relation till ADR 0068 Beslut 1:** accent-700-radens roll-lista ("länkar, aktiv nav, titlar, fokus") preciseras — "titlar"-användningen utgår ur text-rollen för informations-rubriker; interaktions-rollerna består. Klas-rendered-feedback-override, samma klass som G2 H1-bytet.

### Implementerings-notat 2026-06-11 (Fas E2g) — hero-ö-state-synk + recent-search-labels

**Källa:** Klas bugg-rapport + label-direktiv 2026-06-11 (screenshot: chip-× rensade filtret men popovern visade länet markerat; "Drifttekniker, IT" som label för hela Data/IT) + senior-cto-advisor (`docs/reviews/2026-06-11-sok-paritet-e2g-cto.md`) + code-/design-reviewer (`-e2g-*.md`). Additivt notat.

- **State-synk-buggen (CTO Variant A — `useOptimistic`):** hero-öns filterval initierades från props EN gång (`useState`) och synkade aldrig vid EXTERNA URL-ändringar (toolbar-chippens ×, "Rensa alla filter", recent-navigering) — ön remountas medvetet aldrig (utanför Suspense, F6 P4 B1). Fix: props (URL-sanningen) är `useOptimistic`-bas; egna toggles är transient overlay inuti samma `startTransition` som `router.push` och faller garanterat tillbaka till färska props (DRY — kopian som självständig sanning eliminerad). Key-remount avvisad (stänger popovern per toggle = bryter live-commit), effect-synk avvisad (lint-förbjuden + dubbel sanning), ren derive avvisad (regresserar toggle-responsen).
- **Recent-search-labels (Klas-regel, CTO-bekräftad mekanik):** `DeriveLabel` per dimension: (i) selektion = exakt alla grupper i ETT yrkesområde (mängd-likhet mot taxonomiträdet) → områdets namn ("Data/IT"); (ii) ett val → namnet; (iii) annars → "{första} +{N−1} till" ("till" design-reviewer-dömt över "andra"/"fler"). Blandfall → (iii) på grupper; kommuner/regioner samma +N-mönster; taxonomi-drift → graceful (iii)-fallback. Trädet (in-memory-snapshot, ADR 0043) hämtas en gång per Handle, gated på >1-grupps-rader. Label förblir read-model-presentation (ADR 0039 Beslut 3).

### Implementerings-notat 2026-06-11 (Fas E2d) — typeahead-chip-komponist live

**Källa:** dotnet-architect (`docs/reviews/2026-06-11-sok-paritet-e2d-architect.md`) + senior-cto-advisor decision-maker (`-e2d-cto.md`, VAL 1–3 + F4/F5/F6) + code-reviewer + design-reviewer (`-e2d-*.md`, båda Approved 0 Block/0 Major). Additivt notat — Beslut 5a/5b/5c-brödtexten orörd (ADR-immutabilitet). Klas-grind ifylld 2026-06-11 ("Volvo Göteborg Heltid"-visionen, chip/residual-semantik bekräftad). security-auditor EJ triggad: ingen ny backend-input-yta (VAL 2b utan korpus-utökning; typeahead träffar befintlig `/api/jobb/suggest`; chip-komposition är ren FE-URL-bygge via redan-validerade `buildJobbHref`-params).

- **`JobAdTypeahead` wirad live (Beslut 5b):** kontraktet `onSelect(string)` → `onSelect(SuggestionDto)` — taxonomi-träff bär `{kind, conceptId}` vidare till chip-komposition (E1b-notatets "chip-komposition är E2" utförd). WAI-ARIA combobox komplett: pil-navigering + `aria-activedescendant` + `role="option"`-rader (`onMouseDown` preventDefault behåller input-fokus) — "tabba-klart"-kravet (jobbpilot-design-a11y).
- **`composeSuggestionChip` (ren FE-funktion, `lib/job-ads/chip-composition.ts`):** kind→dimension via exhaustiv switch. Region→region, Municipality→municipality (återanvänder `applyMunicipalityChange`, SPOT), OccupationGroup→occupationGroup, Title→q (residual-fritext, recall-bevarande ADR 0062/D2 — aldrig hårt dimensions-AND). OR-inom-dimension + dedupe.
- **VAL 1 = Variant A (CTO):** island-topologin är **separata öar** — ny `JobbHeroSearch`-ö bredvid `JobbHeroFilters`; båda skriver samma URL via `buildJobbHref` (tredje konsument; SPOT). URL = ENDA sanningen (E2g-principen — chip-state deriveras ur props, ingen useState-kopia). Sammanslagning avvisad (SRP, Martin kap. 7). Inputens utkast synkar mot committad q via prev-prop-sentinel UNDER render (Reacts "justera state vid prop-skifte", ej effect — konsekvent med E2g, ingen `set-state-in-effect`-lintträff). **No-JS GET-fallback = KRAV (§5.2):** ön server-renderar äkta `<form action="/jobb" method="get">` med hidden inputs (progressive enhancement).
- **VAL 2a = materialisera (CTO):** OccupationField (yrkesområde) är suggest-bart men ingen egen URL-dimension → materialiseras till sina barn-yrkesgrupper ("hela yrkesområdet", bounded ≤ MaxConceptIds=400, FE-ACL bär barnen). Degraderad ACL (taxonomy null) → graceful q-fallback.
- **VAL 2b = Occupation förbli ute (CTO):** occupation-name uteslöts explicit i Beslut 5a/VAL 4 (saknar filter-dimension; nås som recall via q-FTS-synonym). Inkludering vore ADR-amendment + backend-touch, EJ E2d-mekanik. Status quo.
- **VAL 2c = GATED, design-redo utan wiring (CTO, falsk-klar-disciplin):** EmploymentType/WorktimeExtent ("Heltid") har NULL-data tills re-ingest Klass 2 (B2, körs ALDRIG autonomt) och finns INTE i `SuggestionKind`. `assertNever`-vakten i switchen tvingar fram en case-gren INNAN kompilering när enumen växer vid B2 — re-ingest-redo utan död/odimensionerad kod. Tredje Filter-knappen wiras EJ.
- **VAL 3 = auto-chip-vid-submit → Klas-STOPP (architect + CTO bekräftat):** "volvo göteborg heltid" + Enter utan tabb är substantiellt D2 VAL 1:s avvisade token-lyft (lagerbytet backend→FE ändrar ej substansen) + ändrar submit-recall-semantiken (q-FTS-OR → tyst dimensions-AND) = den Klas-STOPP-gated kombinationssemantiken (Beslut 5/D2). EJ byggd. Baslinjen (Variant A: hela strängen → residual-q) ÄR den Accepted-konforma defaulten och levereras; B (exakt singel-token-match) / C (full flertoken, avrådes) är additivt opt-in vid Klas-GO. Visionen nås fullt via tabb-komplettering utan auto-chip.
- **Ärvda E2d-Minors (E2f design-review):** `selectAllLabel` blev funktions-prop → "Hela {länsnamn}" per aktivt län (var statiskt "Hela länet"); ny `dialogLabel`-prop (dialogens aria-label = "Ort"/"Yrke" ≈ trigger-pillen); CheckRow tri-state `aria-checked="mixed"` vid partiellt val (E2f Minor 4).
- **In-block-åtgärdat:** design-reviewer Minor 1 — rateLimited-degraderingsraden gjordes absolut-positionerad (escapar hero-searchrowens `overflow:hidden`, läsbar på surface-primary). **Kvarvarande Minors (ej blockerande):** CSS-overflow-escapen är latent fragil om `.jp-hero__searchrow/searchfield` får `position` (framtids-vaksamhet); onåbar defensiv `""`-gren i selectAllLabel-anropet (trivial). Rendered-granskning av hela ytan = pending live-deploy (auth-gated /jobb, FAS-DEFERRAL-MANIFEST).

### Implementerings-notat 2026-06-11 (Fas E2h) — chips-i-sökfältet

**Källa:** Klas produktspec 2026-06-11 (rendered-feedback på E2d/#51: val av förslag sökte direkt + tömde fältet — fel flöde; Klas-svar via AskUserQuestion låste: chip-tagg I fältet, ALLT blir taggar inkl. fritext-ord, mellanslag/komma avgränsar, live-resultat, Tab väljer markerat) + dotnet-architect (`docs/reviews/2026-06-11-sok-paritet-e2h-architect.md`) + senior-cto-advisor (`-e2h-cto.md`, VAL 1–4 + addendum) + code-reviewer + design-reviewer (`-e2h-*.md`). Additivt notat — Beslut 5-brödtexten orörd. Klas-specen övertrumfar E2d-VAL-3-baslinjen (Variant A) — auto-chip-produktbeslutet är därmed taget av Klas själv.

- **VAL 1 = Variant A (CTO):** chips deriveras **HELT ur URL:en** — dimension-params → chips via taxonomy-label-lookup; q → **en chip per ord** (wire-ärligt: `websearch_to_tsquery` AND:ar ociterade ord som lexem, ADR 0062 — fras-semantik existerar inte på wire). Enda lokala staten = utkast-ordet. E2d-buggklassen ("val söker direkt + tömmer", "tagg kvar men sökord borta") är **orepresenterbar**: en sanning, två renderingar. `useOptimistic`-overlay (E2g-mönstret). Utkast-sentinel borttagen (CTO-addendum-ACK: naiv sentinel kan inte skilja egen RSC-roundtrip från extern nav — destruktiv felmod förlorar; stale-q-max-notisen fixad separat via prev-base-sentinel).
- **Tokenizer (`lib/job-ads/tokenize.ts`, ren funktion + 17 tester):** mellanslag/komma avslutar ord → exakt **UNIK** ci-match mot FE-taxonomy-labels → dimension-chip via **oförändrad** `composeSuggestionChip` (SPOT — samma väg som förslags-valet); ambiguitet → fritext (gissa aldrig, D2-principen); ingen match → fritext-q-chip. Multi-ord-labels nås endast via förslags-val (recall-bevarande fallback). Ledande `+` strippas (Klas-spec) och **ledande `-` strippas** (E2h-KRAV: `websearch_to_tsquery` tolkar `-ord` som NOT redan idag — strippen håller Klas minus-beslut genuint öppet; minus-operatorn = egen fas, ADR 0062-notat-kandidat vid Klas-GO). FE-guard: joinad q ≤ `Q_MAX_LENGTH`(100, delad konstant ↔ `SearchCriteria.QMaxLength`) — backend-validatorn skulle annars 400:a list-queryn mitt i skrivflödet; vägrade ord stannar i fältet + `role="status"`-hjälptext.
- **VAL 2 = B (CTO, mekanik-klassad):** `router.replace` + `{scroll:false}` för ALLA fältets commits — att komponera EN sökning är EN logisk akt; history speglar sökningar, inte tangenttryck. **Asymmetri (dokumenterad):** toolbar-× pushar fortsatt (fältet = pågående komposition; toolbaren = redigering av etablerad sökning).
- **VAL 3 = A (CTO):** per-ord-commits skapar recent-search-mellansteg-rader (cap=20-evict verifierad) — **accepteras + observeras**; Bump/evict självläker. Backend refinement-collapse = eget medvetet beslut vid användarsignal (ej TD, Speculative Generality annars).
- **VAL 4 = B (CTO):** ny `ChipSearchField` komponerar `JobAdTypeahead` (additiva props `selectOnTab`/`onEmptyBackspace`/`inputRef` — OCP, befintliga konsumenter opåverkade); `JobbHeroSearch` äger URL-stat/navigering. **SPOT-extraktion in-block (architect-fynd):** delade `buildChipModels`/`removeChipFromState` (`lib/job-ads/chip-models.ts`) konsumeras av toolbar + fält — E2d-CTO:ns F4-mandat levererat; toolbarens E2g-divergenta useState-kopior ersatta med `useOptimistic`-prop-derivering. Backspace i tomt fält tar sista chipen. Topologi-krav bevarat: `JobbHeroSearch` aldrig key:ad på sök-state.
- **Tab-val (Klas-spec, medvetet WAI-ARIA-APG-avsteg):** Tab väljer markerat förslag ENDAST vid öppen lista + markering (pil/mouseover); Shift+Tab aldrig; Enter utan markering finaliserar utkastet. Mitigeringar: villkorad intercept (ingen fokus-fälla), `aria-activedescendant`, sr-only `aria-live`-annonser ("Lade till/Tog bort {label}" — kongruensfri form), hjälptext bär instruktionen (aldrig placeholder). `onMouseLeave` rensar markeringen (fantomval-skydd).
- **No-JS/pre-hydration (architect F5):** rått `<input name="q">` + hidden inputs (native GET fungerar); efter hydration (useSyncExternalStore-flagga) chips-läge med hidden-q-försäkring. Sök-knappen behålls (no-JS-submit + utkast-commit + mental modell).
- **Reviews:** design-reviewer **VETO (2 Blockers: ×-fokus-ring WCAG 2.4.7 + fokusförlust 2.4.3) + 4 Major — alla åtgärdade in-block → re-review Approved**. code-reviewer 0 Block / 2 Major (sentinel-avvikelsen → CTO-ACK + dokumenterad; testgap → 5 nya edge-case-tester) + 4 Minor (alla fixade). security-auditor ej triggad (ingen ny backend-yta). 818 vitest (+39 från E2d), tsc/eslint/build gröna. Rendered-verifiering = pending (Klas lokala test/deploy).

### Implementerings-notat 2026-06-12 (Fas E2i) — spegel-sökfält

> **Amended by [Amendment 2026-12-26](#amendment-2026-12-26--a-half-typed-word-is-searched-together-with-the-next-choice-2579).** A choice in another control is also a commit point for the text (VAL 3 below).

**Källa:** Klas rendered-feedback på E2h/#52 2026-06-11 (chips-i-fältet blev fult — wrap-layoutbugg — och fritext-taggar saknades i filter-raden) + Klas AskUserQuestion-val ("Normal ruta som speglar söket"; "Rensa allt inkl. sökorden") + dotnet-architect (`docs/reviews/2026-06-11-sok-paritet-e2i-architect.md`) + senior-cto-advisor (`-e2i-cto.md` + addendum 2026-06-12) + code-reviewer (Changes requested → re-review **Approved**) + design-reviewer (0 Blockers/2 Major — åtgärdade ordagrant) (`-e2i-*.md`). Additivt notat. E2h:s chips-i-fältet-UI REVS (ChipSearchField + chipfield-CSS + onEmptyBackspace/inputRef); parse/chip-libben byggdes vidare.

- **CTO VAL 1 = Variant C′:** fältets text är ANVÄNDARENS buffert; URL:en persistent sanning; invariant **I1: parse(text) ⊆ state** (DELMÄNGD — staten får bära mer: popover-val + icke-representabla labels lever enbart i filter-raden som är TOTAL spegel; fältet är best-effort). Egen skrivning = **delta-parse** vid commit-punkter (avgränsar-keystroke/Enter/Sök/förslags-val); texten består alltid — ord försvinner aldrig ur fältet. Ren A (full re-serialize — texten hoppar under caret), ren B (q-only — bryter Klas-preview) och ren C (likhets-invariant obevisbar) avvisade.
- **CTO VAL 2 = greedy longest-match:** längsta UNIKA n-gram mot taxonomi-labels ("Stockholms län"/"Upplands Väsby" matchar nu handskrivet); ambiguitet → kortare → fritext (gissa aldrig); n-gram spänner aldrig över komma/caret. Dependency av VAL 1 (rundtrippen). Rundtripps-teoremet `parse(serialize(s)) ⊆ s` är test-låst; serialize är representabilitets-gated (`isTextRepresentable`).
- **CTO VAL 3 = caret-segment-exkludering:** ordet under caret är pågående — radering mitt i ett ord släpper inte filtret per keystroke och fragment committas aldrig (ADR 0045-hygien). Ren radering committas vid nästa commit-punkt (dokumenterad konsekvens). Extern divergens (toolbar-×/Rensa/recent-nav): kirurgisk text-borttagning som bevarar ord-ordningen, annars kanonisk serialize.
- **Filter-raden = total spegel (Klas-spec):** toolbar `includeQ: true` — fritext-q-orden visas som taggar med Search-ikon + aria "Ta bort sökordet X"; `role="group"` + "Aktiva sökord och filter". **"Rensa sökord och filter"** (Klas-beslut: nollar ALLT inkl. q — **ersätter E2e-domen "q bevaras"**; premissen föll när q-orden blev taggar i samma rad).
- **CTO-addendum 2026-06-12 (code-reviewer-Majors, alla åtgärdade → re-review Approved):** (1) own-roundtrip-detektorn = **recentCommits-lista** (cap 10; base som matchar någon post = egen → prune, lastCommitted rörs ej men sort/pageSize adopteras; annars extern → text-resync + bokförings-nollning) — singel-värdes-detektor mis-klassade mellanliggande egna props-leveranser som externa (race-fitness-test låst); (2) **I1-enforcement-pass** (`enforceClaims`) sist i `applyClaimsDelta` + i förslags-valets compose-väg: varje text-claim re-asserteras RÅTT (per-län-normaliseringen är kosmetik och viker för explicit anspråk; OccupationField-removal släpper inte text-claimade barn); (3) deviation-ACK: `lastCommitted`-state ersätter useOptimistic som delta-bas (overlayen reverterar till stale base mellan transitions; chips-i-fältet-konsumenten dog med rivningen).
- **Title-förslag (CTO VAL 4b):** `composeSuggestionChip` Title-grenen ERSÄTT→**APPEND med ci-dedupe** + Q_MAX_LENGTH-guard (q-orden är taggar — ersätt vore destruktivt). Insert-gate: Title-label med taxonomi-ord skrivs INTE in i texten (skulle claima dimension staten inte fick — I1).
- **Design-domar (M1/M2 + Mi1–Mi3 åtgärdade ordagrant):** chip-×-hit-arean fyller chipens 32px-höjd (a11y-skillens golv — × är primär affordance även för sökord nu); hjälptexten anger VAR taggarna hamnar ("Ord blir taggar i filterraden vid träffarna..."); announcement nollas vid extern divergens (re-annonserings-hålet). **Rendered-flaggor till Klas-passet:** R1 feedback-närhet (taggen uppstår under viewporten?), R2 delmängds-spegelns begriplighet, R3 lång spegeltext båda teman; design-Mi4 (fokus vid toolbar-×, pre-existing) till rendered-iterationen.
- **Gates:** tsc/eslint rena, **830 vitest**, build grön. security-auditor ej triggad (q-wire-kontraktet oförändrat). Minus-strippen består (Klas-pending egen fas).

### Implementerings-notat 2026-06-12 (Fas E2j) — sök-commit-modellen (commit-intent-capture)

> **Superseded on the carrier by [ADR 0060 Amendment 2026-11-22](./0060-recent-job-searches-auto-capture.md) (#2285).** The commit points below stand, and so does the live preview's not storing. The flag, `StripCommitParam` and the no-JS form's hidden `commit=true` are retired: a search is stored only by the capture POST a Server Action sends.

**Källa:** Klas rendered-feedback på E2i live-spegel 2026-06-12 (recent-search "sparas inte som väntat"; native × rensar text men inte filter; behövs Sök-knapp/× vid live-resultat?) + dotnet-architect (`docs/reviews/2026-06-12-sok-paritet-e2j-architect.md`) + senior-cto-advisor decision-maker (`-e2j-cto.md`, VAL 1–7) + Klas-produktval (AskUserQuestion 2026-06-12) + security-auditor (`-e2j-security-audit.md`, APPROVED) + code-reviewer (`-e2j-code-review.md`, Approved) + design-reviewer (`-e2j-design-review.md`, Approved). Additivt notat — Beslut 5-brödtexten orörd. **Backend-mekaniken (commit-intent-gaten) dokumenteras i [ADR 0060 amendment 2026-06-12](./0060-recent-job-searches-auto-capture.md#amendment-2026-06-12--beslut-3-preciseras-capture-trigger-blir-commit-intent-gatad-platsbanken-sök-paritet-fas-e2j)** — detta notat täcker FE-sök-commit-modellen.

- **Empirisk defekt (modell-sessionens utlösare):** E2i:s live-`router.replace` per ord triggade en RSC-render → `ListJobAdsQuery`-capture per mellansteg; dev-DB:n bekräftade `recent_job_searches` full vid cap=20 av mellanstegsspam som evictade äkta committade sökningar. F3.3 "acceptera+observera" (E2h CTO-uppskjuten) eskalerade till en defekt + data-minimerings-regression.
- **Klas-produktval (AskUserQuestion 2026-06-12, alla = CTO-rek):** capture-trigger **B** (commit-flagga) + ADR 0060-amendment-GO; **behåll** Sök-knappen (finaliserar pågående ord + commit-signal + no-JS-submit + a11y); ×-semantik **(ii)** (rensa text + de filter texten claimat, popover-val kvar); toolbar-handlingar **bär commit=true**.
- **`commit` är en TRANSIENT signal, INTE ett tillstånd (CTO VAL 5 = väg 2):** ligger ALDRIG i `JobbUrlState`/`sameUrlState`/`buildJobbHref`/`serializeSearchText` (annars bryts spegel-fältets `recentCommits` own-roundtrip-detektor + förorenar delningsbara URL:er). `withCommitFlag`/`COMMIT_PARAM` (search-params.ts) adderar `?commit=true` som suffix endast på commit-punkternas navigering. Commit-punkter: `onSubmitText` (Enter/Sök — committar ALLTID, även oförändrad state, så "Sök" bumpar recency), `onSelectSuggestion` (förslags-val), ny `onClear` (×-semantik ii), och toolbar-`commit()`. Live-`onFieldChange`-delta (mellanslag/komma) bär ALDRIG commit-intent.
- **Render-sentinel skip-guard:** ny gren `else if (sameUrlState(base, lastCommitted))` mellan own-roundtrip- och extern-divergens-grenarna — när inkommande bas matchar senast committade filter-state (endast icke-state-param som commit/sort/pageSize skiftade) sker INGEN text-resync. Jämförs mot `lastCommitted` (hero:ns auktoritativa state), inte `prevBase` (som släpar). Skyddar strip-efter-mount från falsk extern-divergens-serialize av användarens text (E2d/E2h-felklassen).
- **×-knapp:** native `::-webkit-search-cancel-button` suppress:ad i CSS (`appearance:none`) — den rensade bara texten utan delta-commit → filtren överlevde (WebKit/Blink-only). Ersatt av kontrollerad `.jp-hero__clearbtn` (flex-syskon i searchrowen, visas vid text, `aria-label="Rensa sökfältet"`, WCAG 2.4.7 inåtvänd fokusring som input/Sök). `onClear` = `applyClaimsDelta(EMPTY_CLAIMS)` (tar bort exakt parse(text)-claimen, popover-dim överlever — I1), egen commit via `commit()`-vägen.
- **No-JS + strip:** `<form>` bär statiskt hidden `commit=true` (no-JS-submit ÄR en commit). Ny `StripCommitParam`-ö strippar `?commit=true` ur URL:en efter mount (`router.replace`) så delad/bokmärkt länk inte re-capturerar hos mottagaren — skip-guarden gör strippen osynlig för spegel-fältet.
- **Popover-filter-klick bär medvetet INTE commit=true:** inkrementell komposition (som live-typing), inte en avslutad sökning — CTO:s commit-punkt-lista exkluderade popover; data-minimerings-konservativt. Bekräftat av security- + code-review. Justeras på Klas-signal (rendered-pending).
- **Reviews:** security-auditor **APPROVED 0/0/0** (PII-insamlingsväg verifierad (a)–(e); Art. 5(1)(c)-minimering stärkt) · code-reviewer **Approved 0 Block/0 Major/3 Minor** (skip-guard-ordningen verifierad; soft-hyphen fixad in-block) · design-reviewer **Approved 0/0/2 Minor** (FAS-DEFERRAL-MANIFEST för rendered på auth-gated /jobb). tsc/eslint rena, **837 vitest** (+7), **pnpm build grön**, 750 Application-unit. Rendered = pending Klas.

## Konsekvenser

### Positiva
- **100% Platsbanken-paritet** på yrke-nivå (ssyk-level-4), ort (Län→Kommun), omfattning, anställningsform + live-count + smart typeahead-chip-sök.
- **ADR 0043-dedup-skuld krymper** — yrke-trädet går occupation-field→ssyk-level-4 (~400 noder, nästan 1:1 parent-relation) i stället för occupation-field→occupation-name (~2179 noder, 359 multi-field-par som krävde deterministisk kanonisering). Beslut 1 betalar ner befintlig design-skuld (Evans kap. 14).
- **Filter-SPOT bevaras och stärks** — alla nya dimensioner går via `JobAdFilterCriteria` (ADR 0062 Beslut 3); facet-counts via ny metod på samma port, ej ny port.
- **CV-matchning (TD-93/ADR 0040) får ett kostnadsfritt queryable substrat** — occupation-name-kolumnen bevaras.
- **Smart-sök är kraschsäker by design** — residual-fritext går alltid till FTS som recall-bevarande term.
- **TD-86 absorberas in-fas** i stället för att kvarstå som paraply-skuld.

### Negativa / accepterade trade-offs
- **Nya STORED-kolumner på `job_ads` (~40k)** + reverse-lookup-migration av sparade sökningar = blast-radius mot ADR 0032-migrationsyta + ADR 0043 "shadow-prop ORÖRD"-garanti (häves medvetet via ADR 0043-amendment) + ADR 0039/0042 jsonb-bakåtkompat. Mitigering: fas-split (B1/B2/C1/C2), Testcontainers-verifiering, test-writer FÖRST.
- **Per-option facet-counts = ny hot-path** mot 40k. Mitigering: NBomber-gate (ADR 0045), cache-fallback (ADR 0064).
- **Klass 2-dimensioner kräver full re-ingest** innan de är populerade. Mitigering: explicit i Fas B2 DoD.
- **Distans levereras inte** i paritets-kärnan. Mitigering: payload-verifierings-trigger; civic-utility prioriterar pålitlighet > täckning.
- **Yrke-nivåbytet skapar en bakåtkompat-händelse** för gamla sparade sökningar. Mitigering: reverse-lookup-migration (ej tyst degradering).

## Alternativ som övervägdes

Fullständig optionsanalys i `docs/reviews/2026-06-08-sok-paritet-architect.md` + `-cto.md` + `-cto-followup.md`. Sammanfattning:
- **Yrke-nivå:** Option B (båda nivåer) avvisad — Speculative Generality, paritets-brott, föregriper ADR 0040. Option C (additivt) avvisad — semantiskt oklart.
- **Datamodell:** raw_payload-query för filtrerbara dimensioner avvisad — ADR 0045-budgetbrott. Klass 1+2 i en migration avvisad — "falsk klar".
- **Kommun:** separat `Level`-int avvisad — redundant med `Kind` (DRY-brott).
- **Distans:** relation-lookup (extern hop) + text-heuristik (FTS-förorening) avvisade.
- **Facet-counts:** ny port avvisad (SPOT-brott); N separata counts avvisade (N+1); full defer avvisad (kärn-UX).
- **ADR-struktur:** split i flera ADR:er avvisad — REP/CCP-brott, cross-ref-spindelnät (ADR 0045-precedens).

### Implementerings-notat 2026-06-12 (Fas B2 query-wiring) — Klass 2 (anställningsform + omfattning) sökbar

Beslut 6:s två kvarvarande VO-dimensioner (`EmploymentType`/`WorktimeExtent`) wirade end-to-end mot re-ingestad data (~79 % av Active populerad — re-ingest empiriskt utförd via snapshot-cron + backfill, se `docs/research/2026-06-12-fas-b2-state-discovery.md`). Sekvenserings-gaten i C2-notatet (CTO (a) — "VO-fält utan ApplyCriteria-gren/data vore tyst-noll-bevakningar") är därmed uppfylld: data + filter-gren + query-param landar i samma PR.

- **Scope-beslut (Klas-override av CTO-rek):** senior-cto-advisor dömde **Variant B-i-PR + genuin TD** för RecentJobSearch-rippeln (CCP/SRP — sökbarhet vs. recent-identitet = olika change-reasons; `recent_job_searches`-migration utanför "ingen migration"-GO). **Klas valde Variant A** (AskUserQuestion) — hela ripplet i samma PR. CTO erbjöd själv override-noten (roadmap-kunskap om hur snart recent-Klass-2 måste vara live).
- **Klass 2 = ORTOGONALA dimensioner.** Enkel `IN(...)`-equality, AND mot allt annat — till skillnad mot Municipality/Region (län ⊃ kommun = geo-union). `ApplyCriteria` får två oberoende grenar; `ExcludeDimension` (facett) exkluderar endast egen lista (employment ⊥ worktime).
- **Full ripple:** `SearchCriteria`-VO (2 fält + cap/regex/normalisering/equality/hashcode), `FilterHashCalculator` (canonical-JSON: emp/wt **mellan** region och sortBy — additiv format-bump, benign cache-dubblett, ingen versionering), `RecentJobSearch` (+ 2 `text[]`-kolumner via migration `20260612120000_B2RecentJobSearchKlass2Columns`, NOT NULL DEFAULT `'{}'`), `ICapturesRecentSearch` + capture-behavior-guard, `JobAdFilterCriteria` + alla 5 konsumenter, `FacetDimension` (enum-append + ShadowColumn + ExcludeDimension), `SearchCriteriaConverters` (jsonb missing-key→tom lista, additivt = ingen `saved_searches`-migration), Create/Update SavedSearch + validatorer, `?employmentType=`/`?worktimeExtent=`-bindning på GET / + /facet-counts. SavedSearchDto/RecentJobSearchDto bär råa Klass 2-listor **utan** taxonomi-labels (Fas E presentations-concern).
- **FE:** `saved-searches.ts` zod-drift städad i samma svep (ssyk→occupationGroup/municipality + Klass 2, `MAX_CONCEPT_IDS` 10→400). Inga Filter-panel-ändringar (Fas E).
- **Gates:** Domain 471 / Application 789 / Api.Integration 473 (Testcontainers — EJ InMemory, VO-Contains-fällan) / Worker 70 / Architecture 78 / FE vitest 839 — alla gröna. Reviews: code-reviewer ✓ (0/0/1), dotnet-architect (0/0/2), security-auditor ✓ APPROVED (0/0/0) — Minor in-block-fixade.

## Implementation

Se Beslut 7-fastabellen. Fas A (denna ADR + ADR 0043-amendment + agent-rapporter + TD-86-split + TD-100/TD-93-korsref + docs-sync) levereras i en PR (ADR 0065-flöde). Efterföljande faser: egna PR:er, Klas-GO per fas-skifte.

**Agent-domar (verbatim i docs/reviews/):** dotnet-architect 2026-06-08 (`a...`), senior-cto-advisor 2026-06-08 (Session 1 + Q1/Q6-omdom).

## Referenser

- Eric Evans, *Domain-Driven Design* (2003) — kap. 2 (ubiquitous language), 5 (Value Objects), 14 (Anticorruption Layer) — Beslut 1/5/6
- Robert C. Martin, *Clean Architecture* (2017) — kap. 8 (OCP), 13 (REP/CCP), 22 (lager) — Beslut 2/4/5, ADR-struktur
- Martin Fowler, *Refactoring* 2nd ed (2018) kap. 3 (Speculative Generality) + Introduce Parameter Object — Beslut 1 (Option B-avvisning), filter-SPOT
- Kent Beck (XP) — YAGNI — Beslut 1/3
- Ford/Parsons/Kua, *Building Evolutionary Architectures* (2017) kap. 2/4 — fitness functions / blast-radius — Beslut 4/7
- Hunt/Thomas, *The Pragmatic Programmer* (1999) — DRY/SPOT — Beslut 2/4/5
- Microsoft Learn — PostgreSQL generated columns, CQRS — Beslut 2
- [JobTech Taxonomy API](https://taxonomy.api.jobtechdev.se/) + [JobSearch AdFields](https://gitlab.com/arbetsformedlingen/job-ads/jobsearch/jobsearch-api/-/blob/main/docs/AdFields.md) — taxonomi-typer + payload-fält (live-verifierat 2026-06-08)
- Discovery: `docs/research/2026-06-08-platsbanken-sok-paritet-discovery.md`
- Agent-domar: `docs/reviews/2026-06-08-sok-paritet-architect.md`, `-cto.md`, `-cto-followup.md`
- Relaterade ADR: 0032, 0039, 0040, 0042, 0043, 0045, 0060, 0062, 0064; TD-86, TD-93, TD-100; CLAUDE.md §1/§2.1/§2.3/§2.5/§9.2/§9.6

## Amendment 2026-07-18 — Beslut 3's distans payload-verification-trigger RESOLVES (#551)

**Date:** 2026-07-18
**Instrument:** amendment discharging the payload-verification-trigger Beslut 3
set for `work-place-model`/distans. Written in English per the 2026-06-12
language policy.
**Driver:** Klas Olsson (AskUserQuestion 2026-07-18); senior-cto-advisor D1
(`docs/reviews/2026-07-18-551-remote-distans-cto.md`).

### The trigger fired — negative for a structured field

Beslut 3 deferred distans behind a payload-verification-trigger: revisit only
once a targeted `raw_payload` sample confirms a stable per-ad remote key. #551
pulled that trigger. **Result: negative.** Verified 2026-07-18 against three
independent sources — the live JobSearch `/search` response, the JobTech
`AdFields.md` schema doc, and the original 2026-06-08 discovery — the ad
**response** schema carries **no** per-ad `remote` / `work_place_model` field.
`remote` exists only as a server-side **query parameter**. The
`description ILIKE '%distans%'` text-heuristic Beslut 3 rejected (low precision,
FTS pollution) remains rejected. (A definitive check of our own stored
`raw_payload` requires dev-DB access and is a stack-owner follow-up; if it
surprisingly reveals a stable key, this amendment is superseded by the Klass-2
payload-key path, which is strictly smaller.)

### The resolution — AF's own classification, harvested via the query filter

Because no per-ad field exists, the signal source (Klas-decided) is **AF's own
`remote=true` classification** — the same classification that powers
Platsbanken's remote filter. This is a derivation source Beslut 3 did not model
(it anticipated a payload key → Klass 2). The mechanism (CTO D1, "option (i)")
is an **ACL-internal set-join**: `PlatsbankenJobSource` paginates
`jobsearch.api.jobtechdev.se/search?remote=true` **once per snapshot run** into
a set of source-ids, and `MapFacets` sets `JobAdFacets.Remote` from membership.

- **Kept behind the ACL / `IJobSource` port** (ADR 0032 §2 / ADR 0043 ACL
  boundary): the source already owns both the stream and the search client;
  Application never sees a second feed.
- **Single-funnel write, no reconcile pass** (rejected option ii): remote is
  written only through `JobAd.SetSourcePayload`, atomically with the payload,
  exactly like the seven facets — a second durable writer is the #841 class.
- **Fail-safe**: a failed harvest returns null (preserve the current value),
  never an empty set (which would flip the corpus to `remote = false`). This
  includes a **successful-but-empty** response (a 200 with zero hits): AF's
  remote corpus is ~660, so a sudden 0 is an anomaly (an AF-side classification
  glitch), not a credible true signal — it is treated as a failed harvest →
  null (preserve), not an empty set (dotnet-architect Note 1, 2026-07-18).
  Column is `bool NOT NULL DEFAULT false`, ordinary (NOT a STORED generated
  column — the #841 trap; nothing is derived from `raw_payload`). Snapshot owns
  remote; the 10-min stream leaves it (≤24 h eventual consistency, the
  conservative direction).

The distans facet + `/jobb` filter + Orter-steget (Beslut 3's original UI
target) land in #551 PR-B/PR-C; the grade-override consumer lands in PR-A (ADR
0076 amendment 2026-07-18 (b)).

The **persisted search-identity threading** — Beslut 6's "work_place_model
om/när levererad" VO classification — lands in **#551 PR-D** (2026-07-18),
mirroring #311 Employer PR-2b C1: `remote` is threaded through the SearchCriteria
VO, `FilterHashCalculator` (an additive canonical-JSON format-bump between
`employer` and the `sortBy` tail — benign re-bucket, cap-20 eviction self-heals,
no backfill/versioning), a scalar `recent_job_searches.remote` column, the
SavedSearch jsonb converter (missing key → false), `ICapturesRecentSearch`, and
the two reproduce handlers (RunSavedSearch/ListRecentSearches). A committed
`?remote=true` search is now captured to RecentJobSearch and reproduced on
re-run. Write-commands stay `remote: false` until the PR-C save-search FE toggle
(parity with the employer deferral, ADR 0087 D6). This discharges the
dotnet-architect PR-B deferral (`docs/reviews/2026-07-18-551-prb-dotnet-architect.md`
Punkt 4).

---

# Amendment 2026-08-28 — E2g-notatets label-regel behålls, men produceras som struktur i stället för svensk prosa (#1430)

**Status:** Accepted. **Beslutsunderlag:** `senior-cto-advisor` (decision-maker, 2026-08-28) på
Klas-satt skop och Klas-satt engelsk copy. Additivt notat — E2g-notatets brödtext
(`Implementerings-notat 2026-06-11`) är **orörd** per ADR-immutabiliteten.

**Vad som INTE ändras.** Regeln står ordagrant: (i) mängd-likhet mot yrkesområdesträdet →
områdets namn, (ii) ett val → namnet, (iii) annars `{första} +{N−1}`. Blandfall, taxonomi-drift
och determinismen i `{första}` likaså. Trädet hämtas fortfarande **en gång per Handle**, gated på
`>1`-grupps-rader — `wholeField`-kollapsen stannar alltså i Application, och `/sokningar` behöver
ingen taxonomi-hämtning. `"till"` är fortsatt `design-reviewer`-dömt över "andra"/"fler"; ordet
flyttar oförändrat till `messages/sv/jobads.json`.

**Vad som ändras.** `DeriveLabel` returnerar inte längre en färdig mening utan de delar meningen
består av: vilken gren som namngav raden, hur delarna hänger ihop, och per del ett resolvat namn
plus hur många fler val det står för. Fogningen bärs som **semantik, inte som tecken** —
`Disjunction` för geo-unionen (kommun ∨ län ∨ distans) och `Conjunction` för de ortogonala
förfiningsaxlarna. Att ordet skiljer sig mellan grenarna är en sanning om sökpredikatet, inte ett
stilval, och stannar därför i lagret som äger `JobAdFilterCriteria`. Orden ligger i
`messages/{sv,en}/jobads.json` och fogas av `buildRecentSearchLabel`.

**Grunden.** Beslut 8:s `label-berikad via ITaxonomyReadModel` ratificerar *att* servern härleder,
aldrig *vilket språk* den härleder på. E2g-notatets egen slutmening klassar utfallet som
`Label förblir read-model-presentation` — kategorin som får flytta. Klas-beslut 2026-08-22: allt UI
ska finnas på både svenska och engelska. Före ändringen nådde fyra svenska UI-ord varje engelsk
användare på `/jobb`, `/sokningar` och `/oversikt`, värst inne i en **översatt** ram:
`"Remove the search: Göteborg eller distans"`.

⚠ **Rättelse av en felattribuering, skriven ner för att den upprepats tre gånger.** Tre
session-close-outs har påstått att en sådan här ändring kräver *"ADR 0060/0067 E2g-supersession"*.
**E2g-PRINCIPEN är inte labelregeln.** Principen är hero-öns state-synk-regel (`URL = ENDA
sanningen, ingen useState-kopia`, rad 216 i det här dokumentet). Labelregeln är E2g-NOTATETS egen
punkt på rad 208 — den som stycket *"Vad som INTE ändras"* ovan citerar. De två skeppades i samma
fas, i commit `49cb5787` (*"fix(web): Platsbanken sök-paritet Fas E2g — hero-ö-state-synk +
recent-search-labels (#50)"*), och har konflaterats sedan dess: det är principen close-outerna har
åberopat, medan det är notatets regel de rört. Ingen supersession krävdes, av vare sig ADR 0060
eller ADR 0067.

---

## Amendment 2026-10-11 — Beslut 5's "never a hard exclusion" gets an exception for a word marked with a minus; the port, not the handler, parses q; the E2h dash strip is closed (#2143, ADR 0167)

**Status:** Accepted 2026-10-11. **Source:** [ADR 0167](./0167-a-minus-before-a-word-excludes-it-the-search-port-parses-the-raw-text-and-a-minus-word-hides-what-the-word-finds-and-what-a-label-equal-to-it-names.md) D1–D3, D9, D10. Additive: Beslut 5 and 6 and the implementation notes are untouched in
their text.

- **Beslut 5 ("Kraschsäkerhet": "aldrig som hård AND-exkludering") and the D2 note ("Residual blir ALDRIG eget AND-villkor")** describe the
  positive residual and stay true of it: an unmarked word only adds recall. A word marked with a leading minus is a hard exclusion of its own, by
  design (ADR 0167 D1, D2). `ParsedSearchQuery` is still text only: it now carries `ExcludedTerms` beside `ResidualQ`, and the parser still
  extracts no dimension.
- **Rationale (a) of the D2 note** (dimension disambiguation is the frontend chip's job, not a guessing backend's) now meets an exact-label lookup
  in the search port. The port does not guess: it compares a minus-word the user marked to a label for exact equality, never a prefix, and uses
  the result only to exclude (ADR 0167 D2, D4).
- **The D2 note's sentences that `ListJobAdsQueryHandler` runs the live q through the parser and that `RunSavedSearch` does not re-parse its q
  are superseded.** The search port parses the raw text for every consumer, the replays included, and the handlers pass q raw (ADR 0167 D3).
- **The E2h note's leading-dash strip is closed.** It kept the minus operator open as "egen fas" for Klas's GO, and that phase is #2143. The
  tokenizer now keeps `-term` as an excluded q-word instead of stripping the dash (ADR 0167 D10). The leading-`+` strip stands.
- **Beslut 6 is unchanged:** the raw q is stored and parsed per run, which is what lets minus-words work in saved searches, recent searches and
  the new-results count with no migration.

---

## Amendment 2026-10-23 — occupation-names are search entry points that select their group: neither Option B nor a third browse level; the tree DTO still drops names; VAL 2b is not triggered (#2198, ADR 0180)

**Status:** Accepted 2026-10-23. **Source:** [ADR 0180](./0180-the-occupation-pickers-search-every-occupation-name-by-word-start-and-compound-head-on-the-server-over-the-derivers-shared-index-and-answer-in-rows-that-select-a-group.md) D1, D2, D4. Additive: Beslut 1, the E2a note and the VAL 2b note are untouched in their text.

- **Beslut 1** ("ingen tredje occupation-name-nivå i UI:t") and the rejected Option B stand. Occupation-names now appear in the Yrke and
  Matchning pickers as **search entry points that select their group**: a typed word returns rows whose selectable element is always an
  ssyk-level-4 group, with the matching names shown as evidence, or, for a head word whose names span several groups, a row that expands and
  is never selectable (ADR 0040 Beslut 4). That is neither Option B, a name as a filter dimension (`JobAdFilterCriteria` gains no
  occupation-name dimension, and saved searches, match preferences and the URL still carry group ids only), nor a third browse level
  (browsing stays occupation field, then group). The axis stays ssyk-level-4. **#2199 is the parked place where Option B can be
  reconsidered.**
- **The E2a note** ("occupation-name droppad ur FE-DTO") still holds for the tree: the DTO strips names and its zod schema keeps stripping
  them. Occupation-name labels reach the frontend only inside search answers, never with their concept ids, and no name id is on the wire,
  so a name cannot be stored.
- **VAL 2b is not triggered.** It requires an amendment if occupation-names enter `SuggestionKind` or `/job-ads/suggest`; neither changes,
  and the hero typeahead keeps its whole-label prefix rule (ADR 0180 names that divergence).

---

## Amendment 2026-10-24 — Beslut 1's Option B is reversed for the /jobb list and its facet counts: an occupation-name pick is a Yrke filter OR-ed with the group, resolved through a committed lineage artefact, a deprecated name with several replacements never spills past its own group, and VAL 2b is still not triggered (#2199 PR 1, ADR 0180)

**Status:** Accepted 2026-10-24. **Source:** `senior-cto-advisor`'s ruling for #2199, A (i) to (v), B and C1 (local, ADR 0072, so every operative point is
restated here); the PR 1 measurements of 2026-10-24 (local); Klas, 2026-10-24, AskUserQuestion: "Ja, enligt förslaget (Rek.)" for the variant tick and
"Bara inom samma grupp (Rek.)" for a deprecated name with several replacements. [ADR 0180's Amendment 2026-10-24](./0180-the-occupation-pickers-search-every-occupation-name-by-word-start-and-compound-head-on-the-server-over-the-derivers-shared-index-and-answer-in-rows-that-select-a-group.md)
carries the picker half. Additive: Beslut 1, the E2a note, the VAL 2b note and the Amendment 2026-10-23 are untouched in their text. On the points below this
amendment is the operative text, for the /jobb list and its facet counts only.

1. **Option B is reversed for the /jobb list and its facet counts.** On /jobb a variant tick filters on the occupation-name the employer gave, a deprecated
   predecessor that resolves to it included, and every variant shows an exact count. This supersedes the Amendment 2026-10-23's "`JobAdFilterCriteria` gains no
   occupation-name dimension" and, for a variant in a search answer, its "no name id is on the wire" (ADR 0180's amendment). #2199 is where Option B was
   reconsidered, as that amendment said it could be.
   - `JobAdFilterCriteria` gains `OccupationName`. Inside the Yrke dimension `JobAdSearchComposition.ApplyFilter` OR-s it with `OccupationGroup`, so a name pick
     widens a group selection and never narrows it, as Ort's municipality widens its region (E2b note). With no name pick the Yrke SQL is byte-identical to
     before, which `JobAdYrkePredicateSqlTests` pins. A group pick still matches the ad's own group, unchanged.
   - The API takes a repeatable `?occupationName=` on `GET /api/v1/job-ads` and `GET /api/v1/job-ads/facet-counts`. `FacetDimension.OccupationName` counts it, and
     the Yrke facets exclude both lists. Until #2199 PR 2 the axis is stored nowhere, and the page URL has no name key until PR 3.

2. **The four grounds Beslut 1 gave against Option B, each answered.**
   - **Speculative Generality (Fowler 2018, ch. 3).** The ground was a dimension nothing consumed. A real user's feedback of 2026-10-22 (rated 2/5) said project
     managers could not be found on /jobb, and on 2026-10-24 Klas found that ticking *Projektledare, IT* returned the whole group, 1,167 ads that are mostly
     developers (#2199). The name pick returns that name's own 136 ads. The ground still bounds the scope: no curated synonym clusters and no Word-row "(alla)"
     (ADR 0180's amendment), and no matching on occupation-name.
   - **Platsbanken parity.** The ground was a third level Platsbanken lacks. JobTech's own search API has an `occupation-name` filter, and parity with it was
     measured for all 2,153 picker names (point 5). The one named deviation is point 6's no spill for a predecessor with several replacements: allmänmedicin is
     55 here against JobTech's 565.
   - **Pre-empting ADR 0040.** Beslut 1 said B pre-empts ADR 0040 Beslut 3. Matchning and the onboarding rail still select a group, which the user confirms
     (ADR 0040 Beslut 4), and the shared picker component carries no meaning of its own: each host maps the pick (ADR 0180 D8). PR 1 passes the axis empty from
     the Matchning match-count preview, the match profile, saved searches and the recent-search replay.
   - **The CV roadmap.** Beslut 1 read Klas's CV roadmap as pointing at ssyk-level-4 matching. That is untouched. Matching on occupation-name stays out of scope
     as a separate and larger decision (#2199), and this reversal reaches only the /jobb list and its facet counts.

3. **The rule is the decision, and it is one function.** `OccupationNameLineage.Resolve` is the rule. `Expand` (the filter) and `CountByPick` (the counts) are both
   derived from it, so the two cannot disagree, and a rendered count is exact (ADR 0120).
   - Terminals, the current names an edge set leads to, are computed over the union of both taxonomy versions' replaced-by edges and not over raw edges, so a
     re-pointed edge is not a second replacement: 5 raw multi-edge sources that lead to one current name are not multis.
   - A name with one terminal resolves to it. A name with several resolves to the one terminal in the ad's own group, and to nothing when no terminal or more than
     one is in that group; the ad is then reachable only through its group. A name the lineage does not know resolves to itself.
   - A pick matches the ads coded with exactly that name and the ads that resolve to its single terminal. A pick with several terminals matches its own ads only.
   - The picked id is what is stored and sent, and its extension is computed at query time, so a stored pick improves when the artefact is refreshed (Evans 2003,
     ch. 2).
   - Why expansion is required: 10,377 of 43,692 active ads (23.8%) are coded with a deprecated name (production, 2026-10-24). Merging both versions' edges is
     required too: the CTO measured v31's alone reaching 99.0% of ads and the merged chains 99.48%, against JobTech's own union of 99.47%.

4. **The artefact is a decision.** `src/Jobbliggaren.Infrastructure/Taxonomy/occupation-name-lineage.json`, generated by
   `tools/taxonomy-snapshot/generate-occupation-name-lineage.mjs`, committed and embedded. It holds every occupation-name, deprecated ones included, from taxonomy
   v30 and v31 (fetched 2026-10-24, `lineageVersion` 1), with `replacedByConceptIds` as the union of both versions' edges (v31 dropped 6 of v30's edges and added
   103, so neither version alone holds them all), `groupConceptId` and `currentIn`. It is loaded fail-loud at host start behind the Application port
   `IOccupationNameLineageProvider`, and only `JobAdSearchTextResolver` injects it, so the filter and the counts have one reader. It is never the frozen v30
   crosswalk (migration-owned) and never the picker snapshot. The property `SsykConceptId` is renamed `OccupationNameConceptId` (CTO C1), because the comments that
   called it ssyk-level-4 were wrong; the column `ssyk_concept_id` and its index are unchanged, so Beslut 1's retention of the column holds and no migration is
   needed.

5. **Measured 2026-10-24** with the committed artefact and the Application's own rule. Production was read at 19:20Z, read-only and counts only (CLAUDE.md §9.2 (a)); JobTech's
   public jobsearch `occupation-name` filter was read for each of the 2,153 picker names from about 19:15Z.
   - **Coverage.** 43,692 active ads, all with an occupation-name (the last figure, from 2026-05, was about 88%). 10,377 (23.8%) are coded with a deprecated name,
     and none with an id the artefact does not know. 42,230 (96.65%) are reachable through at least one picker name under the rule.
   - **Recovery by the same-group rule.** Over the edge union 277 sources have several terminals. 1,447 active ads are coded with such a name; the rule recovers
     202 (14%), and 1,245 are reachable only through their group.
   - **Parity.** Our count equals JobTech's for 1,889 of the 2,153 names. 264 differ: JobTech is higher for 232 (sum 14,159 ads) and ours for 32 (sum 364). With
     each name's own multi-replacement spill removed, 2,067 differ by 0 and 2,113 by at most 6 (the two reads were minutes apart); the largest remaining
     difference is 201. *Projektledare, IT* is 136 against 136 and *Grundlärare, 4-6* 208 against 208.
   - **Latency** (ADR 0045 class (a), 300 ms p95; `OccupationNameLatencyMeasurement`, 40,000 ads of which 32,000 active, 24.0% coded with a deprecated name,
     Testcontainers, developer machine). The slowest list, 400 picks expanding to 681 names and 33 same-group arms, is 28.8 ms p95. The slowest name-facet reading
     is 45.7 ms p95, against the group facet's 16.3 ms. The name arm reads `ix_job_ads_ssyk_concept_id` through a bitmap index scan. The name facet returns 1,492
     keys on production's pairs and 2,184 on the synthetic corpus.

6. **Named deviations and limits.**
   - **No spill, a named deviation from Platsbanken.** JobTech spreads an ad coded with a deprecated name to every successor. Here it attaches to a successor only
     when exactly one shares the ad's group (Klas: "Bara inom samma grupp (Rek.)"), because the spill is what makes *Specialistläkare, allmänmedicin* return 565 of
     its group's 582 ads (97%), which the CTO identified as the defect Klas described. The cost is recall in that class. *Specialistläkare, allmänmedicin* is 55 here
     against JobTech's 565, since all 18 successors of the generic *Specialistläkare* share its group and none of its 510 ads is recovered. *Grundlärare,
     fritidshem* is 11 against 212 and *Fritidspedagog* 6 against 207. *Fritidsledare i församling* is 0 against 207, of which 201 are fritidshem ads outside its
     group.
   - **A pick with several terminals** counts its own ads only: *Informationsmäklare* is 0 against 142 and *Dokumentalist* 10 against 136, two of the 5 picker
     names that v31 split into several successors.
   - **Names v31 merged into one:** *Mediakonsulent*, *Reklamkonsulent*, *Mediaplanerare*, *Relationsmarknadsförare*, *Marknadskonsult* and
     *Onlinemarknadsförare* lead to one current name and count 60 each here; JobTech counts each 38 to 54.
   - **UNVERIFIED.** For *Maskinmekaniker* (48 against 187), *Park- och trädgårdsarbetare* (39 against 105) and *IT-arkitekt* (100 against 123) JobTech reaches more
     ads with no multi-replacement spill in our graph. The likely source is edges older than v30, which the artefact does not hold. This was not verified.
   - **What the tick means.** It filters on the name the employer coded, and the copy must say it that way (CTO A (ii)). On a sample of 40 names in 21 fields, one
     reader, the occupation-name is about 59% precise because employers mis-code ads (#2199); "the employer gave this occupation" stays true even then.
   - **Until PR 2 a search carrying `occupationName` is not captured to recent searches** (`RecentJobSearchCaptureBehavior`). The search still runs. Capturing it
     without the name would store a wider search than the one that ran.

7. **VAL 2b is not triggered.** It requires an amendment if occupation-names enter `SuggestionKind` or `/job-ads/suggest`. Neither changes: a variant's id travels in
   the picker's search answer and not in a suggestion, and the hero typeahead keeps its whole-label prefix rule (ADR 0180 names that divergence).

8. **What follows.** PR 2 (backend persistence, a new session) adds a `SearchCriteria` jsonb key, never `"Ssyk"`, the `recent_job_searches` `text[]` migration with
   existing hashes kept, and erasure going from five axes to six; Klas's migration GO is still to ask. PR 3 (frontend, after #2212 and PR 2) does the URL key and
   page parsing, the pick and checked state per host, variant counts through `FacetDimension.OccupationName`, chips, the saved and recent DTOs, i18n, the edge-log
   inventory, and every non-resting state rendered. Until then every host still selects a group.

## Amendment 2026-10-25 — the occupation-name axis is persisted: recent searches capture it, `SearchCriteria` carries it as its own jsonb key, FilterHash writes it only when non-empty so every existing row keeps its hash, and the personnummer guard and the recruiter erasure cover six axes (#2199 PR 2)

**Status:** Accepted 2026-10-25. **Source:** `senior-cto-advisor`'s ruling for #2199, B (local, ADR 0072, so every operative point is restated here);
Klas, 2026-10-25, AskUserQuestion: "Ja, med automerge (Rek.)" for exactly the migration `AddRecentJobSearchOccupationNameList`, and "I PR 3 (Rek.)" for
the privacy-policy list line. Additive: the Amendment 2026-10-24 is untouched in its text, and its point 6's last bullet and point 8's PR 2 sentence are
delivered here. On the points below this amendment is the operative text.

1. **What is persisted, and where.**
   - `SearchCriteria.OccupationName`, a concept-id list validated like `OccupationGroup` (cap `MaxConceptIds`, the concept-id pattern), part of the empty
     invariant, and placed right after `OccupationGroup` in `Create`, `Equals` and `GetHashCode`. Its jsonb key is `"OccupationName"`, written right after
     `"OccupationGroup"` in array form; a row saved before the key reads it as an empty list. It is never `"Ssyk"`: that key held occupation-names the C2
     migration converted to their groups, and it stays fail-loud.
   - `recent_job_searches.occupation_name_list`, `text[]` NOT NULL DEFAULT `'{}'`, by the additive migration `AddRecentJobSearchOccupationNameList`. No row is
     deleted or rewritten.
   - What is stored is the id the user picked. Its extension through the lineage artefact is computed at query time (Amendment 2026-10-24, point 3).

2. **Every existing hash is kept.** `FilterHashCalculator` writes `"occupationName"` right after `"occupationGroup"`, and **only when the list is
   non-empty**. It is the one conditional key: Klass 2, employer and remote each wrote their key for every row and accepted a hash bump, and this one must
   not, because no row captured before it carries a name. `FilterHashCalculatorTests.Compute_CanonicalJson_MatchesDocumentedContract` passes
   `occupationName: []` against its unchanged literal, which is the proof.

3. **Capture, replay, count and label.**
   - `RecentJobSearchCaptureBehavior` no longer skips a search that carries the axis. The default-browse guard counts it, so a name-only search is
     captured, and the personnummer chain reads it as the sixth taxonomy axis (#1419).
   - `ListRecentSearchesQueryHandler` replays the stored names, counts with them, and projects `OccupationNameList` and `OccupationNameLabels`. The labels
     come from the read model's kind-agnostic reverse lookup.
   - **The Yrke label names each granularity that is set**: the groups, then the names, one "+N" part each, joined as a disjunction when both are set.
     That is the shape the Ort label has for its union, because the search port OR-s the two, and a label naming only the groups would name a strict
     subset of what the click returns (#1413's defect, on the Yrke axis). With no name the label is what it was, the whole-field collapse included. No label kind is added, because the frontend's set of kinds is closed.
     `GeoUnionLabelParityTests.EveryYrkeUnionTerm_IsReadableByTheYrkeLabel` pins that both terms reach the label.
   - `SearchCriteriaMapping` carries the axis, so a saved search's run and its new-results count read it.

4. **Erasure covers six axes.** `occupation_name_list` is the sixth concept-id axis of the RecentJobSearches channel (`ErasureCascadeRegistry`, `Erased`)
   and is searched by both arms of `FindRecentJobSearchesAsync`. `saved_searches.criteria` is walked by value and needed no change.

5. **Not threaded, by decision.**
   - The SavedSearch write path (the create and update commands) carries no occupation-name, the same posture as employer and remote: no frontend calls
     it, and /jobb's "Spara sökningen" commits a recent search. A CV-derived saved search selects groups (ADR 0040 Beslut 4).
   - Matchning's count preview, the match count and the match profile still pass the axis empty (ADR 0040).

6. **What PR 3 owes.**
   - **The privacy-policy list line.** The policy's list of what each recent search stores names "yrkesgrupp, kommun, län, anställningsform, omfattning,
     arbetsgivare och om du filtrerade på distansarbete", not the occupation-name. It changes in PR 3 (Klas: "I PR 3 (Rek.)"), the pull request that makes
     the processing reachable: measured 2026-10-25, `buildQuery` in `web/jobbliggaren-web/src/lib/api/job-ads.ts` builds the API query from a fixed set of
     keys and sends no `occupationName`, and the API is reachable only through Next, so no user can store a name before PR 3. PR 3 asks Klas for the text.
   - The replay of `occupationNameList` in the recent-search link, the chips, and the fields in the recent-search zod schema.

## Amendment 2026-10-25 (PR 3) — the occupation-name axis reaches /jobb: the URL key `occupationName`, a tick that selects a name by its own id whichever row carries it, an exact "(n)" per name, chips, the recent-search replay, the privacy-policy line, and the NBomber reading (#2199 PR 3, ADR 0180)

**Status:** Accepted 2026-10-25. **Source:** `senior-cto-advisor`'s rulings for #2199 (B, PR 3) and of 2026-10-25 on the Group-row gap and the capture guard; `design-reviewer`'s plan read and delta; `security-auditor`'s plan read (all local, ADR 0072, so every operative point is restated here); Klas, 2026-10-25, AskUserQuestion: "yrkesbenämning (Rek.)" for the policy text, "Ja, låna + dela (Rek.)" for `hotspot:i18n`, and "(a) Capture-vakt" for security-auditor's Art. 9 finding. [ADR 0180's amendment of this date](./0180-the-occupation-pickers-search-every-occupation-name-by-word-start-and-compound-head-on-the-server-over-the-derivers-shared-index-and-answer-in-rows-that-select-a-group.md) carries the picker half. Additive: the Amendments 2026-10-24 and 2026-10-25 (PR 2) are untouched in their text; point 6 of the latter and point 8's PR 3 sentence of the former are delivered here.

1. **The URL key.** `occupationName`, one param with the ids joined by `.`, written right after `occupationGroup` and only when the list is non-empty, so every URL without a name is byte-identical. Both URL builders, the page parser, the Suspense key, the no-JS hidden inputs, `sameUrlState` and every `JobbUrlState` constructor carry it; the match profile, the company links and Översikt pass it empty (ADR 0040). The list query and every facet-count request send it repeated, so the other dimensions' counts reflect a name pick. Its edge-log verdict is `kept`, the class of `occupationGroup`: a public JobTech concept id that names an occupation, never a person.

2. **What a tick does on /jobb.** A variant, and since this PR each name a Group row carries as its evidence, is ticked by its own occupation-name id; the host commits it without the commit flag, like every filter pick. A name whose group is selected is included, not separately selected. A group pick never removes names. The pill counts groups plus names, which equals the Yrke chips. A name chip shows the server-resolved label, and an id the taxonomy no longer names keeps "Okänd kod (id)" rather than being hidden.

3. **Recent searches.** The frontend schema requires `occupationNameList` (raw dimensions are required, never defaulted) and defaults `occupationNameLabels` to empty; the replay link carries the axis, so the row's count and the list its link produces rest on the same criterion.

4. **The privacy-policy line.** The list of what each recent search stores reads "yrkesgrupp, yrkesbenämning, kommun, …" (en "occupational group, occupation name, …"), the text Klas approved; security-auditor judged it sufficient in both languages. The line is in this PR because this PR first makes the axis storable from the UI.

5. **The capture guard is #2199 PR 2b, before this PR merges.** security-auditor found that a stored recent search on an occupation-name under the four clergy groups reveals a specific faith (Art. 9) with no Art. 9(2) ground; Klas chose a capture guard ("(a) Capture-vakt"), and senior-cto-advisor placed it in its own PR that merges before this one, covering the groups on the group axis in the same predicate. This PR's merge waits for it.

6. **NBomber, measured 2026-10-25** (ADR 0045 class (a), 300 ms p95; local dev API over the dev corpus, a dev test account, `LOADTEST_SCENARIOS=facet-counts`). Over the dev corpus (106,071 ads, 75,979 coded with an occupation-name, the newest published 2026-07-28), with the four facet scenarios overlapping at 25 requests per 10 s under `FacetCountsPolicy`'s 30: `facet_counts_occupation_name` p95 173.6 ms (p99 210.9, 120 ok, 0 failed), `facet_counts_occupation_name_picks` p95 171.1 ms (p99 210.7, 120 ok, 0 failed), beside `facet_counts_occupation_group` p95 170.8 ms and its reflected form p95 69.7 ms, all within the budget, with no 429. `facet_counts_occupation_name_picks` sends five picked names, but `ExcludeDimension` clears both Yrke lists for this dimension, so it does the same database work as the unfiltered request and measures only the request shape. Beslut 4's blocking measurement for the name facet is thereby met before the per-option counts go live.

## Amendment 2026-10-26 — a search that singles out a religious office is never stored in recent searches: one capture gate decides what may be stored, the list page answers its verdict, and the lineage artefact gets a second reader for a different question (#2199 PR 2b)

**Status:** Accepted 2026-10-26. **Source:** security-auditor's Art. 9 Major on PR #2241 and her 2b plan read (local); Klas, 2026-10-25,
AskUserQuestion: "(a) Capture-vakt", "Du eller CTO väljer, det ska vara så enkelt och bra som möjligt för användaren, utan hinder." and
"Du / CTO väljer"; senior-cto-advisor's rulings 4–6 of 2026-10-25 and its reach rulings of 2026-10-26 (all local, ADR 0072, so every
operative point is restated here); dotnet-architect's and design-reviewer's 2b plan reads. Additive: the Amendments 2026-10-24 and
2026-10-25 are untouched in their text, except where point 5 names the one sentence it narrows. On the points below this amendment is the
operative text. It also changes ADR 0060's capture chain: the behaviour's no-op conditions now include the gate's refusal.

1. **What is refused.** A committed /jobb search runs as before, but is not stored in `recent_job_searches` when its Yrke selection
   singles out a religious office. That is when either holds, read on the ids `SearchCriteria.Create` would store:
   - an occupation-name the lineage artefact files under one of the four groups appears on either axis;
   - or one of the four groups appears and is not covered: it is covered only when the occupation-group axis holds every group of an
     occupation field that contains it. A group id sent as an occupation-name covers nothing.

   The four groups are `ReligiousOccupationGroups`: Präster `2L2s_EU8_PzR`, Pastorer m.fl. `x5rn_vga_gRK`, Diakoner `wzeq_No2_LF1` and
   Chefer och ledare inom trossamfund `x9mo_1VH_Rps`, the only religion-specific groups in JobTech's taxonomy. A name in them says which
   faith (Imam, Rabbin, "Präst, Svenska kyrkan"), which Art. 6(1)(f), the basis of this processing, cannot carry.

2. **Skip, not filter, and the whole-field exception.** The whole capture is skipped, as for the personnummer guards: a criteria with the
   ids removed would hash like a genuine narrower search and `Bump()` it. "Välj alla" on Yrken med social inriktning (three of the
   groups) or Chefer och verksamhetsledare (one) puts the whole field on the axis; a whole field means the field, as the recent-search
   label already reads it (E2g), so it is stored as picked. A field missing even one group is not a whole field, and a group of another
   field picked beside it is still singled out (senior-cto-advisor, 2026-10-26).

3. **Membership and derivation.** Only the four group ids are typed. The names are derived at load from each entry's own
   `groupConceptId` in `occupation-name-lineage.json`, deprecated names included (30 names, 19 current, measured 2026-10-26). Replaced-by
   edges are not followed: they are the search rule's, a union over versions that can be re-pointed, and which group files a name is
   JobTech's classification. The fields come from `taxonomy-snapshot.json`, the artefact the database is seeded from.
   `ReligiousOccupationsArtefactTests` re-derives both from the raw JSON in both directions, and pins the taxonomy versions (lineage
   `["30","31"]`, `lineageVersion` `1`, snapshot `30`) the four were confirmed against: a taxonomy refresh fails there until its author
   re-confirms the constant.

4. **One gate, and its verdict on the wire.** `RecentSearchCaptureGate.Admit` is the whole chain in one place: the default-browse guard,
   the employer, q and taxonomy-axis personnummer skips, `SearchCriteria.Create`, and the rule above. `RecentJobSearchCaptureBehavior`
   stores exactly what it admits and keeps only the commit flag, the response marker and the user. The gate is pure, depending on the
   parser and `IReligiousOccupations` alone (architecture-pinned), so `ListJobAdsQuery` answers `JobAdListPage`, the page plus
   `isStorableAsRecentSearch`, on every request, commit or not. The page is flat, so the wire only gains a field, and
   `PagedResultContractTests` declares it as a fourth form. On /jobb the hero offers "Spara sökningen" only when that verdict, tagged with
   the search it answers, says yes for the search on screen, inside a slot of fixed height. No copy explains a refusal. This also ends the
   false "Sökningen är sparad" on every personnummer skip. An admitted search whose capture then fails still shows it: #2242.

5. **A second reader of the lineage artefact.** Point 4 of the Amendment 2026-10-24 says "only `JobAdSearchTextResolver` injects it, so
   the filter and the counts have one reader". That still holds for `IOccupationNameLineageProvider` and for `Resolve`: one reader per
   question. The loaded `OccupationNameLineage` is now handed to two constructors, the provider and the Infrastructure `ReligiousOccupations`
   behind the narrow port `IReligiousOccupations`. That class copies what it needs into frozen sets at load and keeps no reference to
   the lineage, and `TaxonomyAclLayerTests` pins both takers.

6. **What the guard does not reach** (measured 2026-10-26, not exhaustive). Not guarded, not assessed: free-text `q`, where a typed term is
   stored as typed (a ticked Imam is refused, a typed "imam" is not); religion-adjacent names JobTech files under secular groups
   (Fritidsledare i församling, Församlingspedagog, Kantor/Kyrkomusiker and others), including `fMr9_x3z_q2H`, whose edges lead into the
   four; the employer axis; and the other stores that can hold the same ids, which are `job_seekers.match_preferences`,
   `saved_searches.criteria` (no frontend caller) and `parsed_resumes.occupation_proposals`, plus the smart-watch SNI `94910`. The
   processing register records the same next to each entry.

7. **Rows stored before the guard.** They remain stored until a purge follow-up. Whether there are any is read on the box once this
   release is live, as a count only. If any are, the purge is a scoped, logged DELETE migration behind Klas's migration GO. #2199 stays open until that purge is merged or the count reads none. No read-side mask: a
   hidden row would still be stored, counted against the cap of 20, and invisible to its own data subject.

## Amendment 2026-11-23 — the occupation keys are deleted at the edge (#2294)

**Status:** Accepted 2026-11-23. **Source:** security-auditor's M6 and her G1 on #2294. Amendment 2026-10-25 (PR 3) point 1
says the edge-log verdict of `occupationName` is `kept`, "the class of `occupationGroup`". For both keys that verdict is reversed:
four groups are religious offices and so is every name filed under them, so either key can reveal a faith (Art. 9(1)). Both are
now judged must-not-reach in `web/jobbliggaren-web/src/lib/job-ads/edge-log-verdicts.ts`, and the edge's global log filter deletes
them. The measurement and the box reading are in ADR 0050's `Amendment 2026-11-23`. The URL contract is unchanged: the keys, their
order and their value grammar stay as point 1 sets them.

## Amendment 2026-12-25 — one owner of the URL state, and a sort keeps the reading position (#2373, #2215)

**Status:** Accepted. E2h's VAL 2 stands: the field replaces, the other controls push.

1. **One state, one transition.** The field, the filter row, the chip panel and the sort each kept their own optimistic copy of the URL
   state, so a second control used while the page loaded built its URL without the first one's choice. `JobbNavigation`
   (`jobb-navigation.tsx`) now holds the one copy and makes every navigation. A control reads the state and changes its own part.
2. **A replace that takes over a push still loading becomes a push.** Otherwise a word typed right after a filter pick would overwrite the
   history entry the user is on.
3. **A sort keeps the reading position.** Every navigation from these controls passes `scroll: false`. The user changes the order of the list
   they are reading, as with a filter pick (#2212).
4. **A plain link is not merged.** An ad or a page number followed while a choice loads names its own address and replaces the choice.

## Amendment 2026-12-25 (b) — the per-option counts follow the view choices (#2565)

**Status:** Accepted. Amends Beslut 4: `FacetCountsAsync` is no longer the only path, and "all other active filters" includes the view.

1. **What a number counts.** The number beside a choice in Ort, Yrke and Filter is the ads the list would show if that choice were picked,
   under everything else the user has on: the search, the chosen match grades, related occupations, "Visa bara matchade", "Dölj ansökta" and
   the API's saved-only and applied-only. A sort hides no ad, so it changes no number.
2. **One decision.** `JobAdView` decides what the view choices come to for the user, for the list and for the counts. It holds the two cases
   that are easy to lose: grades are inert without a stated occupation, and a status choice without a job seeker shows nothing.
3. **Two ports, one grouping.** With no such choice on, `IJobAdSearchQuery.FacetCountsAsync` runs as before and stays anonymous. Otherwise
   `IPerUserJobAdSearchQuery.FacetCountsPerUserAsync` runs (ADR 0076 Decision 5). Both group through `JobAdFacetGrouping`.
4. **Computed per request, no cache and no index.** Measured on production 2026-12-25 over 45,881 open ads, by municipality: 94-124 ms before,
   90-117 ms with the grade filter, about 107 ms with the grade filter and "Dölj ansökta". Inside ADR 0045's 300 ms.

## Amendment 2026-12-26 — a half-typed word is searched together with the next choice (#2579)

**Status:** Accepted. Extends E2i's VAL 3: the next choice in any other control on /jobb is a commit point for the field too.

1. **One navigation.** What is typed, edited or erased in the field since the last search is searched together with the choice. Leaving the
   field and opening or closing a menu search nothing.
2. **The choice wins over the text.** What the click took away does not come back because the text still says it.
3. **The beginning of the name clicked counts as the click.** "göte" and then Göteborg is Göteborg, without the word göte. A click that
   chooses several values ("Välj alla yrkesgrupper", "Alla 2" in the chips) has all their names. An arrow key in Omfattning has the names of
   all its options, since it chooses each one on the way.
4. **The field shows what is searched afterwards.** A word that is too short or that a limit refused stays, with its notice.
5. **A search from elsewhere replaces the text**, the unfinished word included: a link, Back, "Rensa sökord och filter".
6. **The numbers in a menu count the unfinished word**, since the next choice searches it. When it begins a name in that menu no one number
   is right for every row, and the menu shows none until the choice is made.
7. **Accepted:** a word left in the field is searched with the next choice until it is erased, also when the user had given it up.
8. **Accepted**, where one click turns a län or a yrkesområde into its values or back: a kommun erased from the field is still
   searched when the tick completes its län, and when a län or a yrkesområde is erased and one of its values is unticked, the rest stay.

---

*ADR-index underhålls av docs-keeper. ADR 0067 fastställer Platsbanken-sök-paritets-initiativets design: yrke-filter-nivåskifte till ssyk-level-4 (occupation-name-substrat bevarat), nya STORED-dimensioner (kommun/yrkesgrupp/anställningsform/omfattning) i Klass 1/Klass 2-sekvens, distans-defer, facet-counts via port-metod, typeahead-chip-sök med residual-FTS, VO-expansion, och fas-uppdelning A–E. Kompletteras av ADR 0043-amendment 2026-06-08 (kommun-dimension + yrkesgrupp-nivå).*
