# ADR 0042 — Sök-yta-informationsarkitektur: kollaps-filter, multi-värde-kriterier, typeahead och relevans-sort

**Datum:** 2026-05-16
**Status:** Accepted 2026-05-16 (Klas-GO STOPP 4) — *draft-flaggad: Accepted-flippen kräver Klas-GO på STOPP 4; ADR:n dokumenterar redan låsta beslut*
**Beslutsfattare:** Klas Olsson
**Relaterad:** ADR 0039 (SavedSearch-aggregat — **Beslut 3 partiellt superseras av denna ADR**; Beslut 1 delad `JobAdSearch` SPOT **hålls**), ADR 0040 (Smart CV-härlett filter — endast korsreferens, ingen design här), ADR 0032 (JobTech-integration — korpus/taxonomi-källan typeahead och filter speglar; senaste amendment 2026-05-16 hybrid), ADR 0008 (pipeline behavior order — validator-yta), ADR 0009 (ingen Repository — direkt `IAppDbContext`), BUILD.md §18 (Fas 2-milstolpe; **orörd — denna ADR är beslutskällan**), ADR 0049 (Accepted — TD-13 PII-fält-kryptering: Beslut 3:s `raw_payload`-exklusion bevarar generated columns/SPOT som denna ADR:s sök-yta konsumerar), CLAUDE.md §2.3 (CQRS), §5, §9.6 (in-block vs TD/fas-regeln), jobbpilot-design-principles regel 3/7 (civic-utility)

---

## Kontext

ADR 0039 låste `SavedSearch`-aggregatet och den delade `JobAdSearch`-modulen (Beslut 1: `ApplyCriteria`/`ApplySort` är ett SPOT-knowledge-piece som både `ListJobAdsQueryHandler` och `RunSavedSearchQueryHandler` återanvänder). Det som ADR 0039 inte täckte är **sök-ytans informationsarkitektur**: hur användaren faktiskt hittar och filtrerar annonser i UI:t, och vilken form filter-kriterierna måste ha för att stödja den ytan.

Fem icke-uppenbara, bestående designval uppstod i plan-design (senior-cto-advisor `a4318f13a645293cb` + dotnet-architect `a64f2ee9d89379046`, Klas §9.6 p.6-override 2026-05-16). De är **redan fattade** — denna ADR strukturerar låsta beslut, den introducerar inga nya multi-approach-val.

Krafter som spelar in:

- **Civic-utility-tonen** (jobbpilot-design-principles regel 3/7): JobbPilot speglar Platsbanken/1177, inte Linear/Vercel. En alltid-expanderad filterpanel signalerar "power-tool"; resultat-först med on-demand-filter signalerar "myndighetsverktyg".
- **`SearchCriteria` single-värde-form** (ADR 0039 Beslut 3): dagens `Ssyk`/`Region` är `string?`. En användare som vill bevaka "systemutvecklare ELLER frontendutvecklare i Stockholm ELLER Uppsala" kan inte uttrycka det. Multi-värde är ett genuint produktbehov i Fas 2, inte spekulativ generalisering (kontrast mot ADR 0040 där multi-occupation avvisades som forward-compat — där var slutformen okänd; här är behovet konkret och formen känd).
- **`SearchCriteria` är en `record` med värde-equality** som `SavedSearch` jsonb-dedupe vilar på. En naiv `string?` → `IReadOnlyList<string>` bryter record-collection-equality (referens-equality, inte strukturell) → identiska sparade sökningar deduperas inte längre i `saved_searches.criteria` jsonb.
- **JobTech-korpusen** (ADR 0032): `job_ads` är 5–15k rader i Fas 2. Typeahead och relevans-sort måste fungera på den volymen utan att introducera ett externt taxonomi-API-beroende på sök-vägen.
- **CV-matchning** ("bra match"/"bästa matchning") är ADR 0040 Fas 4+ — **hårt out**. Denna ADR korsrefererar bara; ingen design, ingen visuell placeholder.

## Beslut

### Beslut A — Kollaps-filteryta (Platsbanken-mönster)

Sök-ytan visar **annonser först**; filter exponeras on-demand via en disclosure-kontroll (expanderbar sektion), **inte** som alltid-expanderad filterpanel. Detta är civic-utility-styrt (jobbpilot-design-principles regel 3 — resultat är det primära; regel 7 — undvik power-tool-täthet). Frontend-leverans i **Batch 6**.

### Beslut B — `SearchCriteria` single → multi (SUPERSEDER ADR 0039 Beslut 3, delvis)

`SearchCriteria.Ssyk` och `.Region` ändras `string?` → `IReadOnlyList<string>`. `Q` och `SortBy` är **oförändrade**. ADR 0039 Beslut 3:s kärnresonemang — att `SortBy` ingår i VO:t som del av användarens avsikt — **hålls oförändrat**; endast Ssyk/Region single→multi-aspekten superseras.

Fyra DDD-invarianter som domänen MÅSTE upprätthålla (dotnet-architect-låst — implementeras i `SearchCriteria.Create` och speglas i `ListJobAdsQueryValidator`):

1. **Normalisering för record-equality.** Listorna normaliseras **sorterad + distinct** i `Create` innan de sätts. `record`-collection-equality är referens-baserad, inte strukturell — utan deterministisk normalisering (samma element i annan ordning, eller dubletter) bryts `SavedSearch` jsonb-dedupe (identiska sökningar deduperas inte). Sortering + distinct gör två logiskt lika kriterie-uppsättningar strukturellt lika.
2. **Maxantal-invariant (cap).** Nytt cap (riktvärde 10 per lista) — utan tak kan en `IN (...)`-blowup eller stuffad jsonb-rad ge query-DoS. Speglas i `ListJobAdsQueryValidator` (defense-in-depth, samma yta som dagens concept-id-regex).
3. **Tom-invariant.** Dagens regel "minst ett av Ssyk/Region/Q non-null" generaliseras till "minst en icke-tom lista **eller** `Q` non-null". Tomma listor behandlas som "inget filter" (analogt med dagens whitespace→null-normalisering).
4. **Gammal-rad jsonb-datakompat.** Befintliga single-värde-`saved_searches.criteria`-jsonb-rader måste fortfarande deserialiseras korrekt mot den nya list-formen (skalär → ett-element-lista, eller migrationssäker jsonb-läsning). Detta är en konkret bakåtkompat-yta, inte enbart en kodändring.

`ApplyCriteria`-signaturen i den delade `JobAdSearch`-modulen utvidgas från `(string? ssyk, string? region, string? q)` → list-form. ADR 0039 Beslut 1 (SPOT) hålls — `ListJobAdsQueryHandler` och `RunSavedSearchQueryHandler` fortsätter dela samma modul. Domän-implementation i **Batch 4** (Validator-yta samma batch).

### Beslut C — Typeahead = C1 (lokal `job_ads` ILIKE-prefix mot Title)

Sökfältets typeahead-förslag genereras från en **lokal query mot `job_ads.Title`** (ILIKE-prefix). C2 (anrop mot JobTech taxonomy-API per tangenttryck) är **avvisat** (CTO): externt API på den interaktiva sök-vägen ger latens- och resilience-yta som ADR 0032:s resilience-stack inte är dimensionerad för per-keystroke.

DoS-skydd (speglar dagens concept-id/`q`-yta-disciplin): rate-limit-policy på endpointen, minsta prefixlängd ≥ 2 tecken, `Take(n)`-cap, parametriserad EF-query (ingen string-concat). Ny `SuggestJobAdTermsQuery` levereras i **Batch 5**. Indexvalet (`text_pattern_ops` btree vs `pg_trgm` GIN) är ett **in-session CTO+architect-beslut i Batch 5** — avsiktligt **inte** låst här (det är en implementationsdetalj utan arkitekturell tvåvägs-låsning).

### Beslut D — Relevans-sort = D2 (ILIKE-heuristik)

`JobAdSortBy.Relevance` implementeras som en **ILIKE-baserad heuristik** (D2) på Fas 2-volymen. D1 (Postgres `tsvector`/full-text-search) är **avvisat som nuvarande lösning** — den är överdimensionerad för 5–15k rader och bär index-/migration-vikt utan motsvarande nytta nu. D1 dokumenteras som **framtida skala-trigger** (se Alternativ) — **inte** som TD: per CLAUDE.md §9.6/§9.7 är ett övervägt-men-ej-valt alternativ som adresseras vid skala-signal en "övervägt alternativ"-sektion, inte en dumpad tech-debt-post.

Ny invariant: `JobAdSortBy.Relevance` kräver `q` non-null (en relevans-ordning utan söktext är odefinierad — fail-fast i validator + `SearchCriteria.Create`). `ApplySort`-signaturen i `JobAdSearch` utvidgas: `(IQueryable<JobAd> source, JobAdSortBy sortBy, string? q)` — `q` behövs för relevans-rankningen. Leverans i **Batch 4**.

### Beslut E — "Ny"-badge via runtime-kontext

"Ny annons"-markeringen drivs av ett nytt `ListJobAdsQuery.Since` (`DateTimeOffset?`) + ett DTO-fält `IsNew` på `JobAdDto`. `Since` ingår **inte** i `SearchCriteria` — det är runtime-presentationskontext, analogt med `Page`/`PageSize` (samma resonemang som ADR 0039 Beslut 3 använder för att exkludera pagination ur VO:t: det är inte del av sökningens identitet). Leverans i **Batch 4**.

### Beslut F — CV-matchning hårt out (korsreferens)

"Bra match"/"bästa matchning" (CV-härledd relevans) är **inte** del av denna ADR. Det är ADR 0040 Fas 4+ (Smart CV-härlett filter). Denna ADR ger ingen design och **ingen visuell placeholder** för CV-matchning — endast denna korsreferens.

## Konsekvenser

**Positiva:**
- Sök-ytan följer civic-utility-tonen (resultat-först) → konsistent med Platsbanken/1177-referensen och jobbpilot-design-principles.
- Multi-värde-kriterier möter ett genuint Fas 2-produktbehov (OR-bevakning över yrken/regioner) utan att vänta på Fas 4.
- ADR 0039 Beslut 1 SPOT hålls intakt — `list` och `run` kan aldrig divergera trots utvidgad signatur.
- Typeahead och relevans-sort introducerar **inget** externt beroende på den interaktiva sök-vägen (ADR 0032:s resilience-stack belastas inte per-keystroke).
- D1 (tsvector) är dokumenterad som ren skala-trigger, inte skuld — ingen TD-bloat (CLAUDE.md §9.7).
- BUILD.md §18 förblir orörd; denna ADR är den auktoritativa beslutskällan för sök-ytan.

**Negativa + mitigering:**
- `SearchCriteria` single→multi bryter naiv record-equality. *Mitigering:* sorterad+distinct-normalisering i `Create` (Beslut B.1) — låst invariant, ej valfri.
- Multi-värde öppnar query-blowup-yta. *Mitigering:* maxantal-cap (Beslut B.2) speglad i validator.
- Befintliga single-värde-jsonb-rader i `saved_searches.criteria` riskerar deserialiseringsfel. *Mitigering:* explicit bakåtkompat-yta (Beslut B.4) — skalär→lista-läsning verifieras innan Batch 4-stängning.
- ILIKE-relevans (D2) är en heuristik, inte rankad full-text. *Mitigering:* medveten Fas 2-scope-gräns; D1-skala-trigger dokumenterad nedan.
- `ApplySort`/`ApplyCriteria`-signaturändring rör grön, integrationstestad kod. *Mitigering:* ADR 0039 Beslut 1:s behaviour-preserving-disciplin gäller; befintliga `ListJobAds`-tester är regressions-grind.
- `Since`/`IsNew` exponeras i API men är presentationskontext. *Mitigering:* dokumenterat här som medvetet analog till `Page`/`PageSize` (ej VO-fält).

## Alternativ som övervägdes

### Beslut A: alltid-expanderad filterpanel (avvisat)
**Emot:** signalerar power-tool-täthet (jobbpilot-design-principles regel 7); skjuter resultatet under fold. Civic-utility prioriterar resultat-först.

### Beslut B: behåll single-värde `string?` (avvisat)
**Emot:** kan inte uttrycka OR-bevakning över yrken/regioner — ett konkret Fas 2-produktbehov. Till skillnad från ADR 0040:s avvisade forward-compat-multi (slutform okänd, spekulativ) är behovet här konkret och formen känd; YAGNI gäller inte när behovet är aktuellt.

### Beslut C: C2 — JobTech taxonomy-API per keystroke (avvisat — CTO)
**Emot:** externt API på interaktiv sök-väg → latens + resilience-yta som ADR 0032:s stack inte är dimensionerad för per-keystroke; bryter civic-utility-responsivitetsförväntan. C1 (lokal `job_ads`-prefix) ger relevanta förslag från faktisk korpus utan extern hop.

### Beslut D: D1 — Postgres `tsvector` full-text-search (avvisat som nuvarande — framtida skala-trigger)
**Emot nu:** överdimensionerad för Fas 2-volym (5–15k rader); bär GIN-index- och migration-vikt utan motsvarande relevansvinst på den volymen. **Skala-trigger (ej TD):** när `job_ads`-volymen eller relevanskvalitets-signal motiverar det, omprövas D1 i en supersession-ADR. Per CLAUDE.md §9.6/§9.7 är detta en "övervägt alternativ"-post, inte en tech-debt-post — tech-debt-matrisen är inte en dumpningsplats för medvetet uppskjutna skala-beslut.

### Beslut B/forward-compat: spekulativ multi-form i fler fält (avvisat)
**Emot:** `Q`/`SortBy` har inget aktuellt multi-behov; att generalisera dem nu vore spekulativ generalisering (Beck/Fowler YAGNI) — samma resonemang som ADR 0040 använde mot forward-compat-multi-occupation. Multi tillämpas endast på Ssyk/Region där behovet är konkret.

### Beslut E: `Since` i `SearchCriteria` (avvisat)
**Emot:** "ny sedan"-fönstret är presentationskontext, inte del av sökningens identitet — två sparade sökningar med olika `Since` är inte två olika sökningar. Speglar ADR 0039 Beslut 3:s exklusion av `Page`/`PageSize`.

## Implementationsstatus

Ej påbörjad (LÅST session, Batch 2 — noll kod). Besluten är fattade (senior-cto-advisor `a4318f13a645293cb` + dotnet-architect `a64f2ee9d89379046` plan-design + Klas §9.6 p.6-override 2026-05-16). Leveranssekvens:

- **Batch 3:** Beslut B (domän `SearchCriteria` multi + fyra invarianter + `ListJobAdsQueryValidator`-yta; test-writer FÖRST/TDD; security-auditor BLOCKING för maxantal-cap; db-migration-writer om jsonb-shape ändras)
- **Batch 4:** Beslut E (`ListJobAdsQuery.Since` + DTO `IsNew`) sedan Beslut D (`ApplySort`-signatur + `Relevance`-invariant, D2 ILIKE)
- **Batch 5:** Beslut C (`SuggestJobAdTermsQuery` + DoS-skydd; index-val in-session CTO+architect; security-auditor BLOCKING)
- **Batch 6:** Beslut A (kollaps-filteryta frontend; design-reviewer VETO + Klas visuell verifiering)

Status-flip till Accepted bekräftas av Klas-GO på **STOPP 4** (ADR-accept = Klas-STOPP, samma konvention som ADR 0039 header-tabell).

## Krav på Klas-GO

| Punkt | Kräver Klas-GO? |
|---|---|
| Beslut A–F (dokumentation av låsta beslut) | Nej — redan fattade (CTO + architect + §9.6 p.6) |
| ADR 0042 Accepted-flip + ADR 0039 supersession-notat | **JA** — STOPP 4 (ADR-accept + partiell supersession) |
| Index-val Beslut C (btree vs GIN) | Nej här — in-session CTO+architect Batch 5 |

---

## Implementerings-notat 2026-05-17 — in-session-beslut Batch 4–5 (additivt, beslut-brödtext orörd)

**Datum:** 2026-05-17
**Källa:** in-session CTO/architect-beslut + Klas-bekräftelse 2026-05-17 (Fas 2-stängningssession). Notatet är additivt och dokumenterar de implementations-beslut som Beslut C/B/E explicit lämnade till in-session-avgörande — det **ändrar inte** Beslut A–F:s brödtext (ADR-immutabilitet; samma mönster som ADR 0032-amendments + ADR 0032-amendment 2026-05-16 hybrid).
**Beslutsfattare:** senior-cto-advisor + dotnet-architect (agentId-refererade nedan) + Klas Olsson (bekräftat 2026-05-17)
**Status:** Oförändrad **Accepted** — notatet dokumenterar implementation av redan låsta beslut, det fattar inga nya arkitekturval.

### Beslut C — index = senior-cto-advisor Variant A (btree functional partial-index)

Beslut C lämnade indexvalet (`text_pattern_ops` btree vs `pg_trgm` GIN) explicit till in-session CTO+architect-avgörande i Batch 5 (ADR-brödtext §47 + tabellrad "Index-val Beslut C"). Avgjort:

- **Valt (senior-cto-advisor agentId `afba3c7659c086817`, Variant A):** btree functional partial-index `lower(title) text_pattern_ops WHERE status = 'Active' AND deleted_at IS NULL`, levererat via migration `F2SuggestTitlePrefixIndex`. Left-anchored prefix-sök (Beslut C-scope) betjänas av `text_pattern_ops`-opclass; partial-predikatet håller indexet litet och linjerat mot den faktiska sök-ytan (aktiva, ej soft-deletade annonser).
- **Avvisat:** `pg_trgm` GIN. Kräver `CREATE EXTENSION pg_trgm` (DB-yta + migration-vikt), bär write-overhead som står i konflikt med den kontinuerliga stream-cron-skrivlasten (ADR 0032 sync-flöde), och dess infix-/similarity-styrka ligger **utanför** Beslut C:s left-anchored prefix-scope — spekulativ kapacitet (YAGNI, Beck/Fowler). **Ingen extension introduceras.**

### Beslut C — rate-limit: dedikerad `SuggestPolicy`

Beslut C:s DoS-skydd ("rate-limit-policy på endpointen", §47) konkretiseras: en **dedikerad `SuggestPolicy`** per-user FixedWindow 30 förfrågningar / 10 s, IOptions-bunden. Ingen återanvändning av en befintlig `ListRead`-policy — least-common-mechanism-disciplin (separat skyddsyta för en separat, mer keystroke-intensiv endpoint; egen tröskel kan justeras utan att röra list-ytan). security-auditor PASS bekräftade 30/10 s-tröskeln.

### Beslut C — typeahead frontend-datahämtning: self-contained debounce-hook (ej TanStack Query)

Frontend-datahämtningen för typeahead implementeras som en **self-contained debounce-hook** (debounce ≥ 300 ms, minsta prefix 2 tecken, `AbortController` för in-flight-avbryt) — **inte** via TanStack Query.

- **Beslutskälla:** senior-cto-advisor agentId `a377901ce353b58e7`. Rationale: YAGNI + CLAUDE.md §9.1/§9.2 — CLAUDE.md §4.3 reglerar TanStack Query för *mutations och pollar*, inte för en kortlivad keystroke-driven read-suggest. Att lägga query-cache-infrastruktur på en debouncad, abortbar förslags-yta är spekulativ generalisering utan aktuellt behov.

### Beslut B — jsonb-persistens = CTO Yta A3 (property-level HasConversion + tolerant converter)

Beslut B.4 (gammal-rad jsonb-datakompat, ADR-brödtext §39) konkretiseras: multi-värde-`SearchCriteria` persisteras via **property-level `HasConversion`** + en `SearchCriteriaJsonConverter` (System.Text.Json) i Infrastructure med **tolerant default-deny**-beteende.

- **Beslutskälla:** senior-cto-advisor agentId `a3f867af2b57df564`, Yta A3. `OwnsOne().ToJson()` + converter avvisades — web-verifierat instabilt på Npgsql (Npgsql issue #3129). Konvertern läser gamla skalär-formade rader **lazy on-read** (skalär → ett-element-lista) — ingen data-migration. Migration `F2SearchCriteriaMultiValue` är en tom no-op (ingen schema- eller datamigrering krävs; jsonb-kolumnen bär den nya formen utan DDL-ändring).

### Beslut E — since-fönster: fast rullande 7 dygn, serverstyrt

Beslut E ("Ny"-badge via `ListJobAdsQuery.Since`) konkretiseras: fönstret är **fast rullande 7 dygn, serverstyrt, ingen UI-kontroll**. Klas-bekräftat 2026-05-17 (civic-enkelhet — ingen användarinställning, ett förutsägbart serverstyrt fönster i linje med jobbpilot-design-principles regel 3/7).

> **Beslut E — Status: SUPERSEDED av amendment 2026-06-28 (issue #293).** Se amendment-blocket nedan. Det tidsbaserade 7-dygns-fönstret pensioneras; `IsNew` definieras om som ett per-user oläst-signal. `JobAdDto.IsNew` och `ListJobAdsQuery.Since` kvarstår temporärt (se implementation-sekvens i amendment).

### Amendment 2026-06-09 — Beslut B maxantal-cap (MaxConceptIds) 10 → 400 (per ADR 0067 Fas C1)

**Källa:** Platsbanken-sök-paritets-initiativet ([ADR 0067](./0067-platsbanken-search-parity.md)) Fas C1. Additivt amendment-notat — ADR-immutabilitet: Beslut A–F-brödtext ovan är orörd. Detta amendment justerar **endast invariant-värdet** i Beslut B.2 (maxantal-cap), inte mekaniken.

**Status:** ADR 0042 förblir **Accepted**. Beslut B.2:s maxantal-cap-mekanik (`SearchCriteria.MaxConceptIds` som single source, speglad i `ListJobAdsQueryValidator`) **består oförändrad**. Endast talet ändras.

**Ändring:** `SearchCriteria.MaxConceptIds` **10 → 400** (per dimension, enhetligt över alla dimensioner: OccupationGroup, Municipality, Region, Ssyk).

**Motiv (senior-cto-advisor decision-maker 2026-06-09 + Klas-GO):**
- **Verifierat behov:** 10 valdes 2026-05-16 *innan* Platsbanken-paritet var mål. Klas testade "Välj alla Data/IT-yrken" (70 st) 2026-06-08 → ValidationException → FE "tekniskt fel". Redan ~12 yrkesgrupper i Data/IT (efter yrke-nivåbytet, ADR 0067 Beslut 1) överskrider 10.
- **400 = ssyk-level-4-universumets storlek** (~400 yrkesgrupper) → "Välj alla yrkesgrupper" träffar aldrig taket. Invarianten speglar domänens verklighet (Evans 2003 kap. 5).
- **"Markera alla" = tom lista** (= inget filter = alla), inte ~400 materialiserade ids (FE-kontrakt, Fas E). YAGNI/KISS — "alla" och "inget filter" är samma resultatmängd.
- **DoS-disciplin bevarad:** IN(400) mot B-tree-indexerad STORED-kolumn trivialt; jsonb-dedupe ≤~15KB/sparad sökning (TOAST normalt, läses en-i-taget); inom ADR 0045 read-query 300ms p95. Ändligt tak består. Avvisat: 200 (godtyckligt, bryter UX för manuellt 250-val under universumstorleken, noll DoS-vinst); asymmetriskt per-dimension-tak (bryter enhetlighet utan bärande skäl).

Full dom: `docs/reviews/2026-06-09-sok-paritet-c1-cto.md`. Konsekvens: ADR 0043 reverse-lookup-cap-multiplikator följde med 2→4 (se ADR 0043 implementerings-notat 2026-06-09).

### Klargörande-not 2026-06-11 — Beslut B och region×kommun-semantiken (per ADR 0067 Fas E2b)

Beslut B:s multi-värde-mekanik (list-form + fyra invarianter) **beslutade aldrig kombinationssemantik mellan region- och kommun-dimensionerna** — kommun existerade inte i ADR 0042 (tillkom via ADR 0043-amendment 2026-06-08/ADR 0067). "AND-mellan-dimensioner / OR-inom-dimension"-invarianten (ADR 0067 Beslut 5) avser **ortogonala** dimensioner (yrke × ort); län ⊃ kommun är EN dimension (Ort) i två granulariteter. Fas E2b implementerar därför region∪kommun som inkluderande union i `JobAdSearchQuery.ApplyCriteria` (Platsbanken/JobTech-verifierad semantik) — det är **inte** ett undantag från Beslut B utan ligger utanför dess beslutsyta. Full dom: senior-cto-advisor 2026-06-11 (`docs/reviews/2026-06-11-sok-paritet-e2b-cto.md`) + ADR 0067 implementerings-notat 2026-06-11 (Fas E2b). Beslut A–F + invarianterna består oförändrade.

### Korsreferenser

- ADR 0032-amendment 2026-05-16 (snapshot-trunkerings-resiliens/hybrid) — stream-cron-skrivlasten som motiverar att `pg_trgm` GIN-write-overhead avvisas.
- ADR 0039 Beslut 3 — partiellt supersederad av ADR 0042 Beslut B (oförändrat av detta notat).
- **ADR 0043 (Taxonomi-ACL för sök-ytan, 2026-05-17, Proposed):** korsref-notat (additivt, Beslut A–F-brödtext orörd — ADR-immutabilitet). ADR 0043 utvidgar Beslut C:s *datakälla för inmatningsytan* (svenska namn-väljare matas av en lokal taxonomi-snapshot/ACL) och adresserar concept-id-jargong i UI:t. **Beslut B-domänkontraktet (`SearchCriteria.Ssyk/Region` = `IReadOnlyList<string>` concept-id) ändras EJ.** Beslut C:s typeahead-arkitektur (C1, `SuggestPolicy`, debounce-hook) är oförändrad. Rad 21-constraintet ("inget externt taxonomi-API på sök-vägen") är **uppfyllt, inte brutet** av ADR 0043 (lokal snapshot är per definition inte på sök-vägen). Se [`0043-taxonomy-acl-for-search-surface.md`](./0043-taxonomy-acl-for-search-surface.md).

### Amendment 2026-06-28 — Beslut E: "Ny"-badge omdefinerad som per-user oläst-signal (issue #293)

**Datum:** 2026-06-28
**Källa:** senior-cto-advisor decision-maker 2026-06-28 + Klas product-GO 2026-06-28. Additivt amendment — ADR-immutabilitet: Beslut A–D + F-brödtext samt alla tidigare implementation-notat är orörda. Enbart Beslut E omdefinieras.
**Beslutsfattare:** senior-cto-advisor (mechanism W1=A, W4 cold-start, W6 cross-refs) + Klas Olsson (produktval: CreatedAt/ingestion, oläst-signal, scope-sekvens)
**Livscykel-not:** Klas har explicit godkänt att CC/adr-keeper författar prosan direkt från det bundna beslutet (feedback_klas_can_override_adr_verbatim_source). Prosan är transcription av Klas + CTO-reasoning — inga egna synteser tillförs.

---

#### Kontext

Det ursprungliga Beslut E definierade "Ny annons"-markeringen som ett **tidsbaserat rullande 7-dygns-fönster, serverstyrt**: `JobAdDto.IsNew = (PublishedAt >= since)` driven av `ListJobAdsQuery.Since = now - 7 days`. Klas identifierade 2026-06-28 att definitionen ger upphov till en redundans mot det befintliga "X DAGAR sedan"-fräschhets-chipet (issue #293): båda signalerna kommunicerar recency, men "Ny" lägger inte till ny information för användaren — en annons kan vara 6 dygn gammal och ändå bära "Ny", vilket urholkar märkets trovärdighet.

Den parallella arkitekturella kraften: `ListJobAdsQuery.Since` förorenar list-queryn med presentationskontext som omöjliggör delad server-side-cache (strider mot ADR 0045-budgeten för hot-path-latens och shared-cacheability som annars är möjlig för den publika listan).

#### Beslut

"Ny annons"-signalen omdefineras från ett **tidsbaserat fönster** till ett **per-user oläst-signal**:

> **NY = `JobAd.CreatedAt > JobSeeker.LastSeenJobsAt`**

Ingest-tidsstämpeln (`CreatedAt`) används som metric — inte `PublishedAt` (Klas-direktiv 2026-06-28: ingestionstidpunkten är den relevanta gränsen för "sedd sedan sist"). Det tidsbaserade 7-dygns-fönstret pensioneras. "X DAGAR sedan"-fräschhets-chipet kvarstår som enda recency-signal (eliminerar redundansen Klas flaggade).

#### Mechanism (CTO W1=A, senior-cto-advisor 2026-06-28)

**W1=A — FE-beräknad NY från separat skalär watermark**

NY beräknas **FE-sidan** från en separat-läst skalär watermark — **inte** inbakad i `JobAdDto`. Den publika list-queryn tappar `Since`-parametern och blir fullt shared-cacheable igen (förbättrar ADR 0045-budgeten).

Per-user state hålls OFF `JobAdDto` — ADR 0063 Beslut b (inga per-user-fält på publika list-DTOs) hedras. Observera att ADR 0063:s batch-port-mechanism **inte** tillämpas här; en per-user scalar behöver inte en batch-port — ett enkelt per-user GET (scalar watermark) är det naturliga valet, analogt med hur `GetMyNewMatchCount` läser en skalär watermark (se ADR 0080 Beslut 6 nedan).

#### Nytt persisterat tillstånd

`JobSeeker.LastSeenJobsAt` — **nullable kolumn** (first-class), exakt sibling till `LastSeenMatchesAt` (ADR 0080 Beslut 6, som är watermark-precedentet och förblir oförändrat).

Monoton skrivning via `SetLastSeenJobs` — uppdaterar kolumnen till `max(befintligt, now)` för att garantera att watermarken aldrig går bakåt.

#### Nya endpoints och kommandon

| Komponent | Typ | Endpoint | Not |
|---|---|---|---|
| `MarkJobsSeenCommand` | Parameterless, owner-scoped, EJ auditerad | `POST /api/v1/me/jobs/seen` | Paritet med `MarkMatchesSeen` (ADR 0080 Beslut 6) |
| `GetJobsWatermarkQuery` | Auth-gated, anon→null | `GET /api/v1/me/jobs/watermark` | Läser `LastSeenJobsAt` |

**Fetch-then-mark-ordning:** detta besök visar "ny sedan förra besöket" (FE läser watermark *innan* sidan renderas), sedan avanceras watermarken (FE anropar mark *efter* rendering). Ordningen är medveten — den speglar ADR 0080:s watermark-semantik.

#### W4 — Cold-start: null watermark

Vid null `LastSeenJobsAt` (första besöket) visar FE **inga** NY-märkningar. Det första besöket etablerar baseline — alla annonser behandlas som sedda. Valet "inga NY vid null" är aktivt gjort: alternativet "alla annonser = NY vid null" skulle flagga hela korpusen, vilket är meningslöst och missvisande (jfr matchningar-ytan som explicit undviker detta, ADR 0080).

#### Scope och leveranssekvens (Klas + CTO)

Detta amendment är hemmet för beslutet. Leveransen sker i två sekventiella steg:

**Steg 1 — DETTA PR (#293): additivt BE-fundament**
- `JobSeeker.LastSeenJobsAt` nullable kolumn (EF-migration)
- `SetLastSeenJobs` monoton skrivning
- `MarkJobsSeenCommand` + `POST /api/v1/me/jobs/seen`
- `GetJobsWatermarkQuery` + `GET /api/v1/me/jobs/watermark`
- Tester för ovanstående

Det tidsbaserade `JobAdDto.IsNew` och `ListJobAdsQuery.Since` **kvarstår temporärt** i detta steg — borttagning sker i steg 2 för att undvika FE Zod-kontraktsbrott under separata BE/FE-deploy och för att undvika kollision med FE-CC:s aktiva #292-yta (§6.5).

**Steg 2 — nästa session / FE-CC, tracker-driven (ej TD):**
1. FE-rewire på /jobb: läs watermark, rendera NY = `CreatedAt > watermark`, fetch-then-mark, ta bort `localStorage jp-jobb-last-seen` + det 7-dygns-baserade `Since`
2. DELETE: `JobAdDto.IsNew` + `ListJobAdsQuery.Since` + `ToDto(since)`-grenen + `IsNewTagOrthogonalityTests` (deferred eftersom borttagning bryter FE Zod-kontraktet före rewire under separata BE/FE-deploy, och FE-filerna kolliderar med FE-CC:s aktiva #292)
3. /matchningar-unifiering: per-rad NY → samma watermark-semantik + eventuell Översikt "nya jobb"-räkning om en konsument tillkommer

#### Korsreferenser

- **ADR 0080 Beslut 6** — `LastSeenMatchesAt` watermark-precedent (sibling-mönster; oförändrat av detta amendment)
- **ADR 0063 Beslut b** — `JobAdDto` vidgas inte med per-user-fält (honours, men batch-port-mekaniken från Beslut a tillämpas ej; scalar-read är enklare och räcker)
- **ADR 0045** — shared-cacheability av den publika list-queryn återupprättas när `Since` tas bort i steg 2

---

## Amendment 2026-08-02 — Beslut C:s rationale pekade på en CLAUDE.md-regel som inte längre finns

**Beslut C är oförändrat. Detta amendment reparerar en pekare, inte ett beslut.**

Beslut C ("typeahead frontend-datahämtning: self-contained debounce-hook") motiverades med
att *"CLAUDE.md §4.3 reglerar TanStack Query för mutations och pollar, inte för en kortlivad
keystroke-driven read-suggest"*. Två mätningar vid head:

1. **Pekaren `§4.3` var KORREKT när Beslut C fattades, och en senare omstrukturering
   föräldralöste den.** CLAUDE.md bar `### 4.3 Data fetching` med brödtexten "TanStack Query
   för klient-side mutations och pollar" både när denna ADR skrevs (2026-05-16, `8e14d40a`)
   och när impl-notatet nedan daterades (2026-05-17), vilket är där rationalen faktiskt står.
   `028d53f1` — "docs(spec): CLAUDE.md-prune till engelska" (#57, 2026-06-12) — plattade §4 till
   punkter och tog bort **samtliga numrerade underrubriker** i filen, däribland `### 4.3`, `### 5.2` och `### 5.3`. Rationalen citerade alltså rätt
   sektion; sektionsnumret slutade existera under den. Samma commit föräldralöste **tre ytterligare**
   pekare i den här filen, utöver rationalens egen ovan: `§4.3` och `§5.3` i fil-fotens referensrad, och `§5.3`
   i header-radens `Relaterad:`. Alla tre renumrerade i denna PR (`§4.3`→`§4`, `§5.3`→`§5`).
2. **CLAUDE.md §4 reglerar inte längre TanStack Query.** Biblioteket finns inte i
   `package.json` och har aldrig installerats; §4:s data-punkt namnger nu Server Actions, och
   BUILD.md §3.1 bär en gravsten i stället för raden `| Data fetching | TanStack Query | 5.x |`.

**Konsekvens för Beslut C: ingen — beslutet står starkare än när det fattades.** Rationalen
argumenterade mot att adoptera ett bibliotek på *en* yta; mätningen visar att trädet aldrig
adopterade det på *någon* yta. Den ursprungliga formuleringen ("CLAUDE.md reglerar TanStack
Query för mutations och pollar") beskrev spec-läget 2026-05-16 korrekt och redigeras inte —
ett resonemang är ett protokoll. Det som repareras är läsvägen: `job-ad-typeahead.tsx` och
`use-facet-counts.ts` dereferar denna ADR som auktoritet, och en läsare därifrån landade
annars på en regel som inte finns.

**Detta är inte en supersession.** Att installera TanStack Query **på typeahead-/
read-suggest-ytan** vore en reversering av Beslut C och kräver Klas-GO via en
supersessions-ADR. På andra ytor är det inget Beslut C reglerar — där är det enbart ett
odiskuterat beroende-tillägg (§9.2). Läsare som kommer hit från `use-facet-counts.ts`
står på popover-ytan, inte read-suggest-ytan.

Truth-sync #1154.

---

*Referencias: Eric Evans, DDD (2003) kap. 5, 14; Vaughn Vernon, IDDD (2013) kap. 6; Robert C. Martin, Clean Architecture (2017) kap. 7; Beck/Fowler — YAGNI; Ford/Parsons/Kua, Building Evolutionary Architectures (2017); Nygard, Documenting Architecture Decisions (2011). ADR 0008, 0009, 0032, 0039, 0040; jobbpilot-design-principles regel 3/7; CLAUDE.md §2.3, §4, §5, §9.1, §9.2, §9.6, §9.7.*

---

## Amendment 2026-08-31 — the typeahead gains an employer branch, a trigram index and its own rate limit (#1546)

**Datum:** 2026-08-31
**Källa:** [#1546](https://github.com/klasolsson81/jobbliggaren/issues/1546) PR 2 of 2 — the hero field
promises *"Sök efter yrke, arbetsgivare eller ort"*, and PR 1 made an employer name **reachable**
through `?q=`. This amendment records the change that makes it **discoverable**.
**Beslutsfattare:** `senior-cto-advisor` bound the union's shape (a budget on the new block only,
position, the duplicated `>= 3` gate); `security-auditor` bound the query form and the rate-limit
split (Major 1); Klas bound the ad count as the row's differentiator.
**Status:** Accepted 2026-08-31.

> **Written on `dotnet-architect`'s finding in PR #1606,** which measured that this ADR's own Beslut C
> notes now misdescribe the delivered system in two places. This amendment is that correction, and it
> follows the house rule the 2026-06-13 amendment to ADR 0062 set: a change to the filter semantics of
> a delivered search surface is documented as an amendment, not left to a commit message.

### What changed

`/api/v1/job-ads/suggest` composes **three** blocks, in the order taxonomy → employer → title:

| block | match | source | cap |
|---|---|---|---|
| taxonomy | prefix | in-memory ACL snapshot (ADR 0043) | none (unchanged) |
| **employer (new)** | `lower(company_name) LIKE '%term%'` | `job_ads`, `Status = Active` only | `EmployerSuggestionBudget = 3` |
| title | left-anchored prefix | `job_ads.Title` | none (unchanged) |

### Beslut C's pg_trgm rejection was scoped to the TITLE branch, and is not reopened

Beslut C rejected `pg_trgm` GIN with *"Ingen extension introduceras"*. Read as written, that sentence
now contradicts the delivered system — so it is amended rather than left to rot:

- **The rejection's reasons were about the title branch, and they still hold there.** Title suggest is
  left-anchored, and `text_pattern_ops` serves a prefix; the infix strength that made trigram
  "spekulativ kapacitet (YAGNI)" for that branch is exactly what the employer branch **needs**, because
  a user types a fragment of a company name, not its first letters.
- **The extension is no longer new surface.** It was introduced by ADR 0061/0062 for the q-path, and
  #1546 PR 1 added `ix_job_ads_company_name_lower_trgm` (migration `20260830133506`, built
  CONCURRENTLY, predicate-free). This branch reuses that index; it introduces none.
- **The title branch is untouched.** It still uses the btree functional partial index Beslut C chose.

### Beslut C's rate limit: `SuggestPolicy` no longer serves this endpoint

Beslut C concretised the DoS protection as a dedicated `SuggestPolicy`, 30 requests / 10 s, and
records *"security-auditor PASS bekräftade 30/10 s-tröskeln"*. That confirmation was given for a
surface running one left-anchored prefix query. The employer branch runs a `%contains%` + `GROUP BY`
over `job_ads` — the same query FORM that `/api/v1/job-ads/employers` deliberately sits on the heavier
`ListReadPolicy` for — and it runs once per keystroke rather than per submit.

**`/api/v1/job-ads/suggest` therefore moves to a dedicated `JobAdSuggestPolicy`, 20 / 10 s**
(`security-auditor`, 2026-08-31). `SuggestPolicy` is **unchanged at 30 / 10 s** and now serves
`/api/v1/saved-searches/derive`, which is typeahead-shaped but carries none of that weight; tightening
it too would have been collateral rather than calibration. The number is deliberately conservative and
is revised **up** once further measurement exists, never down after shipping. Wiring and both key
strings are pinned by `JobAdSuggestRateLimitWiringTests`.

### The `>= 3` gate, and why it is duplicated rather than shared

A GIN trigram index is built from 3-grams and cannot serve a `LIKE '%xx%'` shorter than three
characters, so a shorter term forces a full-corpus evaluation once per keystroke. The gate is checked
before the port call.

The same number lives in `JobAdSearchComposition.includeSubstringLike` and in
`Migrate.Program.RunExplainSearchAsync`'s `substringArms`. It is **not** shared through a constant:
the shared knowledge is a fact about `pg_trgm` that this repo neither owns nor can change, and the
three gates have different failure semantics — composition's drops an OR-arm from a query that still
answers through FTS, while this one switches a whole block off, which is a product behaviour. The
siblings are cross-referenced by symbol.

⚠ It is **not** the validator's `MinimumLength(2)`, which carries a standing #831 instruction not to
touch it. The surface legitimately holds both numbers: at exactly two characters the user gets
taxonomy and title suggestions and no employers.

### Konsekvenser

**Latency, against ADR 0045's locked budget.** Class (b) typeahead/suggest is p95 **150 ms**,
Klas-locked at the 2026-05-17 Accepted-flip. Measured 2026-08-31 at 50 000 ads, 50 warmed iterations
(`SuggestUnionLatencyMeasurement`): worst case — a term present in *every* company name, so all rows
reach the `GROUP BY` — **p95 53.4 ms**; ordinary case 10.0 ms; at two characters 1.1 ms against a
1.0 ms baseline. The measurement does not cover dev scale (~106 000) directly; that it holds there is
an inference from the worst case already matching 100 % of rows, not a reading.

**Personnummer-shaped employers are excluded from the union** (ADR 0087 D8(c), CTO bind F3), in the
Application handler, through the Domain VO's single-sourced detector — never a second heuristic and
never in Infrastructure. They remain reachable through the `?q=` branch PR 1 delivered, which matches
on name and needs no org.nr, exactly as `messages/sv/pages.json` already instructs the user.

⚠ **F3 protects the personnummer-shaped subset, not every company name that identifies a natural
person.** A one-person AB named after its owner passes through, and that is correct under Art. 6(1)(f)
— the employer published the ad to recruit. No ADR, comment or UI copy may state that sole traders are
protected from search; the statement would be false the moment it was written.

**The wire contract.** `SuggestionKind.Employer` is appended LAST. The enum reaches the wire as a bare
integer and the frontend decodes it positionally, so `SuggestionKindWireContractTests` now pins the
ordinals, the serialized form, both converter routes and — reading the TypeScript as source text — the
cross-language join. `FACET_DIMENSIONS` is pinned against `FacetDimension` in the same class, after an
edit in this very PR desynchronised it unnoticed.

### Referenser

- [#1546](https://github.com/klasolsson81/jobbliggaren/issues/1546) · PR #1606 · PR #1602 (branch 1 of 2)
- ADR 0045 Beslut 1 class (b) — the locked p95 · ADR 0061/0062 — `pg_trgm` and the q-path
- ADR 0062 Amendment 2026-06-13 — the precedent that a filter-semantic change is an amendment
- ADR 0087 D6/D8(c) — org.nr as canonical key, and the surfacing guard
- ADR 0043 — the taxonomy snapshot the first block reads

---

## Amendment 2026-12-01 — the /jobb URL carries set-aside chip values, and the chip panel reads them (#2366)

**Datum:** 2026-12-01
**Källa:** [#2366](https://github.com/klasolsson81/jobbliggaren/issues/2366). A test user found the flat chip row on
/jobb cluttered and asked to see one value's jobs without losing the others. Klas chose variant B on 2026-11-30:
grouped rows, an "Alla N" chip, a value click narrows its group and sets the rest aside, an empty active set
returns to "Alla", and group chips have no ×. PR #2370 delivered the URL half; PR 2 the panel.
**Beslutsfattare:** Klas (variant B); `senior-cto-advisor` (rulings 1–3, 2026-12-01); `dotnet-architect`
(the labels field, recommendation 3 on PR #2370 and the shape on PR 2).
**Status:** Accepted 2026-12-01.

**The contract.** Beslut B's axis params keep meaning what they always meant: the **active** values, the ones the
list is filtered by. Values the user set aside go in five optional params, `parkedRegion`, `parkedMunicipality`,
`parkedOccupationGroup`, `parkedOccupationName` and `parkedEmploymentType`, in the axis params' own joined form,
written last (a sixth, `parkedDistans`, since the Amendment 2026-12-07). One rule, `normalizeParked`, normalises
them in every writer and in the page's parser:
- an active value is not parked;
- a group with no active value parks nothing (an active Distans makes Ort active, Amendment 2026-12-07);
- a value outside the concept-id grammar is dropped;
- an axis holds at most `MaxConceptIds` values active and parked together, so "Alla" always restores a valid query.

Parked values are no part of the search. They are not in the results' Suspense key, not compared by
`sameUrlState`, not in the capture body (ADR 0060), and no result consumer reads them. A producer that drops them
loses the chips, never the right results. The two parked occupation keys carry the same Art. 9 values as
`occupationGroup`/`occupationName` (#2294), so the edge deletes them from the logged query like those two.

**Rejected: the full set in the axis params plus a lens param.** It would have made every reader of the axis
params (the list query, the facet counts, the capture, the replay, the edge log and the backend) apply the lens
before reading, and a reader that did not would filter wrongly. The chosen form leaves every existing reader
correct unchanged.

**The groups.** A lens group is the unit the backend ORs inside one dimension: Ort spans region and municipality
(and Distans, Amendment 2026-12-07),
Yrke spans occupation group and occupation name, Anställning is employment type. Omfattning is radio-single and q
is free text, so neither is a lens group.

**Distans sits in the Ort row and is no lens axis** (`senior-cto-advisor`, ruling 1). *Superseded by the
Amendment 2026-12-07 except the junior sentence: Distans is a value of the Ort row.* The backend unions it into
the place predicate, so a narrowed Ort row that left it out would misstate the list. It renders as a static
element: no button, never parked, not counted in "Alla N", untouched by a lens click. A Distans-only place filter
renders the Ort row. The junior filter is AND-ed with the others, so leaving it out makes no shown chip false, and
it has no chip.

**A set-aside value its active wider value covers is dropped** (`senior-cto-advisor`, ruling 2). A parked
municipality whose region is active, or a parked occupation name whose group is active, is listed anyway, so a
chip calling it set aside would be false. The Yrke popover already shows such a name as included. The labels
endpoint names each value's wider value (ADR 0043 Amendment 2026-12-01). The page drops covered values when it
reads the URL, so no island starts from one, and every writer (the panel, the filter pills, the search field) drops
them on commit. The relation is JobTech's classification,
not a guarantee that every ad of the narrower value falls inside the wider one. The state arises when the Ort
popover picks the whole region of a parked municipality, and when a lens click narrows Yrke to a group from an
all-state that holds the group and one of its own names (the name picked first and the group second, since the
other order is blocked: `jobb-yrke-popover.tsx:116`, `jobb-yrke-popover.test.tsx:482` and `:494`). Accepted
trade-off: a pruned value is not restored by "Alla", as `toggleWholeRegion` already drops a region's
municipalities.

**Capture** is ADR 0060 Amendment 2026-12-01: a lens click stores nothing.

### Referenser

- [#2366](https://github.com/klasolsson81/jobbliggaren/issues/2366) · PR #2370 (PR 1, URL and edge scrub) · PR 2 (the panel)
- ADR 0043 Amendment 2026-12-01 — the labels response's wider value · ADR 0060 Amendment 2026-12-01 — capture
- `web/jobbliggaren-web/src/lib/job-ads/search-params.ts` (`normalizeParked`, `LENS_GROUPS`),
  `web/jobbliggaren-web/src/lib/job-ads/chip-models.ts` (`buildChipGroups`, `applyLensClick`, `pruneCoveredParked`)

---

## Amendment 2026-12-07 — Distans is a value of the Ort row (#2395)

**Datum:** 2026-12-07
**Källa:** [#2395](https://github.com/klasolsson81/jobbliggaren/issues/2395). Klas, 2026-12-07, on /jobb: Distans
rendered as a static chip, so a click on Kungälv listed Kungälv's ads and every remote ad with them. Distans is a
place value and is chosen like one: one place, Distans only, or a place and Distans.
**Beslutsfattare:** Klas. It supersedes the Amendment 2026-12-01's Distans paragraph (`senior-cto-advisor`'s
ruling 1) except its junior sentence.
**Status:** Accepted 2026-12-07.

**The value.** Distans is a lens value of the Ort group, ordered after its region and municipality values, so a
click never moves a chip. It counts in "Alla N", is pressed, set aside and restored like a place, and a row whose
only value is Distans renders it static, as any one-value row does. `LENS_VALUE_AXES` lists each group's value
axes, `remote` among Ort's. The chip's value is `DISTANS_CHIP_ID`, the place pickers' Distans key, outside the
concept-id grammar and never written to a URL.

**The URL.** A set-aside Distans is a sixth parked param, `parkedDistans=on`, written after the other five and read
only with the value `on`. It is a field of the parked state, so every writer that carries the parked values carries
it. `normalizeParked` reads an active Distans as an active Ort group and never keeps Distans active and parked at
once. The backend is unchanged: the place predicate is still municipality ∨ region ∨ remote.

**What ruling 1 guarded.** Ruling 1 kept Distans in the row so that a narrowed row would not misstate the list.
With Distans static, a pressed "Kungälv" stood beside a list that also held the remote ads. Now the pressed values
are the place predicate.

**The edge log.** `parkedDistans` carries the one bit `distans` carries, so it takes `distans`'s verdict, kept
(`edge-log-verdicts.ts`). The Caddyfile is unchanged.

**Capture.** ADR 0060's Amendment 2026-12-01 holds: a click that moves only Distans is a lens move and stores
nothing.

### Referenser

- [#2395](https://github.com/klasolsson81/jobbliggaren/issues/2395) · ADR 0060 Amendment 2026-12-01 (its 2026-12-07
  note) · ADR 0018 Amendment 2026-12-06 §2 (the junior handover does not carry `parkedDistans`)
- `web/jobbliggaren-web/src/lib/job-ads/search-params.ts` (`LENS_VALUE_AXES`, `PARKED_DISTANS_PARAM`,
  `normalizeParked`), `web/jobbliggaren-web/src/lib/job-ads/chip-models.ts`
  (`buildChipGroups`, `applyLensClick`, `isLensMove`)
