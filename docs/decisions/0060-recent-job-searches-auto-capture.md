# ADR 0060 — RecentJobSearches: auto-capture-aggregat med post-handler-pipeline-behavior

**Datum:** 2026-05-20
**Status:** Accepted
**Kontext:** JobbPilot F6 Prompt 4a (HANDOVER-v3.md §0, §7.5, §9 — Platsbanken-paritet "Senaste sökningar"-affordance). Klas-direktiv 2026-05-20: stegvis leverans (P4a först, P4b SavedJobAds separat backend-prompt). RecentJobSearches är skild domän från SavedSearch (ADR 0039 manuell-spara, frontend ej längre konsumerar).
**Beslutsfattare:** Klas Olsson (produktägare; explicit Accepted-direktiv i F6 P4a-startprompten 2026-05-20)
**Relaterad:** [ADR 0009](./0009-no-repository-pattern.md) (no Repository), [ADR 0011](./0011-strongly-typed-ids.md) (strongly-typed IDs), [ADR 0020](./0020-frontend-dto-validation-with-zod.md) (Zod DTO-mirror), [ADR 0022](./0022-application-audit-with-pipeline-behavior.md) (Audit pipeline), [ADR 0031](./0031-cross-tenant-failed-access-detection.md) (failed-access-detection), [ADR 0032](./0032-job-ingestion-platsbanken.md) §5 (UNIQUE-violation upsert-pattern), [ADR 0039](./0039-savedsearch-aggregate-and-query-run-semantics.md) (manuell SavedSearch, **frontend ej längre konsumerar** — amend nedan), [ADR 0042](./0042-search-surface-information-architecture.md) Beslut B (SearchCriteria multi-shape), [ADR 0043](./0043-taxonomy-acl-for-search-surface.md) (taxonomi-ACL för label-resolve), [ADR 0045](./0045-performance-budgets-and-fitness-functions.md) (fitness functions för perf-regression), [ADR 0049](./0049-pii-field-encryption-envelope.md) Mekanik-not 3/4 (markör-interface-pattern), [ADR 0055](./0055-platsbanken-popover-replaces-disclosure-filter.md) (Platsbanken-popover — amend nedan: Senaste-hero-chip BE-stöd levererat).

> **Livscykel-/proveniens-not:** Skriven 2026-05-20 av Claude Code (adr-keeper-disciplin) på explicit Klas-direktiv i F6 P4a-startprompten — medveten override av CLAUDE.md §9.4 webb-Claude-verbatim-konventionen (memory `feedback_klas_can_override_adr_verbatim_source`). Besluts-substansen är grundad i senior-cto-advisor-dom 2026-05-20 (Fråga 1–3) + dotnet-architect-design 2026-05-20 (Q1–Q4 verifierings-rond). Inga nya beslut konstruerade. Status **Accepted** per Klas explicit-direktiv.

---

## Kontext

JobbPilot v3 UI-refactor kräver Platsbanken-paritet på "Senaste sökningar"-affordance (HANDOVER-v3.md §0 veto, §9). SavedSearch-domänen (ADR 0039) är **manuell-spara** med run-semantik — inte vad användaren ser i Platsbankens hero. Klas-direktiv 2026-05-20: SavedSearch behålls dolt på backend-sidan men frontend slutar konsumera den; en ny **auto-fångad** sökhistorik per JobSeeker krävs för:

1. **`/sokningar`-route** — listvy över de senaste filterna användaren faktiskt har kört (cap=20 per JobSeeker).
2. **Hero-chip "Senaste"-dropdown** — snabbåtkomst med affordance "(N nya sedan senast)" via delta-räknare.
3. **DELETE-action** — användaren kan rensa enskilda rader (ingen retention-policy utöver evict-äldsta vid cap).

CTO-beslut F6 P4a 2026-05-20 stängde tre multi-approach-val (FilterHash-strategi, capture-mekanik, count-projektion) — denna ADR dokumenterar dem som domänkontrakt.

## Beslut

### Beslut 1 — Separat aggregate `RecentJobSearch` (Domain)

`RecentJobSearch` är **aggregate root** i `JobbPilot.Domain.RecentJobSearches` med `RecentJobSearchId` som `readonly record struct` per ADR 0011. SavedSearch (ADR 0039) **bevaras orört** — auto-capture är annan semantik (frekvens, evict, delta-räknare). DRY-vinst via konsumtion av `SearchCriteria` VO (ADR 0042 Beslut B) som parameter till `Capture()`: invariant-källan stannar i SearchCriteria (Evans 2003 kap. 5 — VO är single source of truth för sin invariant). Cap-konstanten `MaxPerSeeker = 20` deklareras i Domain (CLAUDE.md §5.1 — ingen magic number) men enforce:as mekaniskt i Capturer-implementationen.

### Beslut 2 — FilterHash = SHA-256 av canonical-JSON, Domain-beräknad (CTO Variant A)

Uniqueness-identitet `UNIQUE(job_seeker_id, filter_hash)` bär INSERT vs. Bump-distinktionen. `FilterHashCalculator.Compute(criteria)` är Domain-static helper som canonical-serialiserar `{q, ssyk:sorted, region:sorted, sortBy}` (listorna redan sorted+distinct ordinal från SearchCriteria.NormalizeList) och hashar via SHA-256. Lagras som `varchar(64)`.

**Avvisade alternativ:**
- **Variant B (plaintext canonical-string):** Större index, sämre cache locality, ingen praktisk vinst utöver läsbarhet (debug-info finns redan i Q/Ssyk/Region/SortBy-källkolumnerna).
- **Variant C (PostgreSQL generated column):** Bryter Clean Arch dependency rule (Martin 2017 kap. 22) — Domain skulle inte kunna räkna hash deterministiskt utan databas; Domain-tester skulle kräva DB-fixture.

### Beslut 3 — Auto-capture via post-handler `IPipelineBehavior` med opt-in markör (CTO Variant A)

`RecentJobSearchCaptureBehavior<TMessage, TResponse>` placeras i pipeline efter `UnitOfWorkBehavior`, före `AuditBehavior` (kanonisk ordning kodifierad i `MediatorPipelineBehaviors.InOrder` + arch-test). Single generic constraint `where TMessage : IMessage` + runtime-markör-check `if (message is not ICapturesRecentSearch capt)` (paritet `FieldEncryptionKeyPrefetchBehavior`-stilen, ADR 0049 Mekanik-not 3/4). `ListJobAdsQuery` implementerar `ICapturesRecentSearch` (record-properties matchar interface-shape automatiskt). Response-side markör `IRecentSearchCaptureResponse { int TotalCount }` på `PagedResult<T>` ger typad TotalCount-extraktion utan att behavior känner till konkret DTO-typ (open/closed, Martin 2017 kap. 8).

Capture är **best-effort**: behavior wrappar Capturer-anropet i `try/catch + log warn` — capture-fel bryter aldrig queryn (hård invariant; fall här skulle ge 500 på söksidan, oacceptabelt). No-op vid (1) ingen markör, (2) ingen response-markör, (3) anonym användare, (4) SearchCriteria-validering failar (default-browse capture:as ej).

**Avvisade alternativ:**
- **Variant B (explicit `CaptureRecentSearchCommand` från FE):** Trust-flytt till klient, dubbla round-trips, race conditions mellan list-render och capture, FE måste persistera filter-shape.
- **Variant C (inline i ListJobAdsQueryHandler):** Bryter SRP — handler skulle göra två saker. Capture-fel måste hanteras i hot path. Handler-tester kompliceras.
- **Variant D (domain-event från ListJobAdsQuery):** Bryter CQRS-konventionen — queries raisar inte events i denna kodbas.

### Beslut 4 — `CurrentCount`-projektion: re-query per row + cap=20 (CTO Variant A)

`ListRecentSearchesQueryHandler` iterar items sekventiellt (`foreach await` — `DbContext` är inte thread-safe, Microsoft Learn) och gör en COUNT-query per row via `JobAdSearch.ApplyCriteria(db.JobAds.AsNoTracking(), ssyk, region, q).CountAsync(ct)`. **Avsiktlig N+1** capped vid `RecentJobSearch.MaxPerSeeker = 20`. NewCount = `Math.Max(0, CurrentCount - LastSeenCount)`.

YAGNI-domen (Beck) hänger på cap-invarianten: Hangfire-cache eller batch-SQL är defensive optimization för icke-bevisat problem; ADR 0045 fitness function observerar p95 på endpointen och triggar evolution om budget bryts. Arch-test fångar EF-translator-N+1 från lazy navigation — Variant A:s **explicit** loop är inte vad arch-testet detekterar.

**Avvisade alternativ:**
- **Variant B (Hangfire-cache):** Stale-data ger inkonsistens i `NewCount`-aritmetik (UX-bugg). Hangfire-dependency för icke-hot-path-query — premature defensive optimization.
- **Variant C (single batch-SQL):** Heterogena filter per rad → UNION ALL med N subqueries inline = i praktiken samma N count-operations, mindre läsbar, EF Core-translator kämpar med dynamisk N-UNION.

### Beslut 5 — Cap-enforcement via Capturer-implementationen (Infrastructure)

`IRecentJobSearchCapturer.CaptureAsync` (Application-port; Infrastructure-impl `RecentJobSearchCapturer`) gör (a) JobSeeker-lookup, (b) FilterHash-beräkning, (c) try-bump-existing, (d) vid INSERT: räkna sibling-rader; om ≥ `MaxPerSeeker` → evict äldsta `LastViewedAt` i samma scope, (e) Capture+Add → SaveChangesAsync, (f) vid `DbUpdateException` med UNIQUE-violation (`IDbExceptionInspector.IsUniqueConstraintViolation`, ADR 0032 §5 race-pattern): detach + reload + Bump. Egen UoW-scope (capture är side-effect; ej del av huvud-querys UoW).

Race-fönster där två parallella captures båda evictar gör cap temporärt cap-1 — acceptabelt (cap är affärsregel, inte säkerhets-invariant; nästa capture återställer).

### Beslut 6 — DELETE = hard-delete, ingen soft-delete

Auto-fångade rader saknar audit-trail-värdighet (vs. SavedSearch som är användar-skapad). `DeleteRecentSearchCommandHandler` är `IAuditableCommand` (ADR 0022 — `RecentJobSearch.Deleted` event-name) men aggregaten har **inget `DeletedAt`-fält**. Cross-tenant-skydd per ADR 0031 (skilj okänt id från forbidden i log, exponera samma NotFound-response).

### Beslut 7 — Persistence-yta

PostgreSQL-tabell `recent_job_searches`:

- `id uuid PK`, `job_seeker_id uuid NOT NULL`, `filter_hash varchar(64) NOT NULL`, `q varchar(100) NULL`
- `ssyk_list text[] NOT NULL`, `region_list text[] NOT NULL` (Npgsql 10 auto-mappning via shadow-backing-fields `_ssyk`/`_region`, paritet `ResumeConfiguration._topSkills`)
- `sort_by integer NOT NULL`, `last_viewed_at timestamptz NOT NULL`, `last_seen_count integer NOT NULL DEFAULT 0`, `created_at timestamptz NOT NULL`
- `UNIQUE(job_seeker_id, filter_hash)` — `ux_recent_job_searches_seeker_hash` (hard-invariant)
- `INDEX(job_seeker_id, last_viewed_at DESC)` — `ix_recent_job_searches_seeker_viewed_at` (list-query order)

Migration: `20260520190720_AddRecentJobSearches` (additive, ingen påverkan på andra modeller).

### Beslut 8 — API-yta

`/api/v1/me/recent-searches` (auth-gated):
- `GET /` → `IReadOnlyList<RecentJobSearchDto>` (label-berikad via `ITaxonomyReadModel`).
- `DELETE /{id:guid}` → 204 NoContent / 404 NotFound.

Ingen `/run`-yta (semantik = redirect till `/jobb` med filter — frontend-koncern).

### Beslut 9 — Frontend DTO-mirror (Zod)

`web/jobbpilot-web/src/lib/dto/recent-searches.ts` speglar backend `RecentJobSearchDto` (ADR 0020). `sortBy` serialiseras numeriskt (samma konvention som SavedSearchDto, paritet SAVED_SEARCH_SORT_ORDER). `ssykLabels/regionLabels` default till `[]` (ADR 0043 graceful degradation). `currentCount`/`newCount` validerade som nonneg int. API-helper `getRecentSearches()`/`deleteRecentSearch(id)` följer `ApiResult<T>`-pattern (ADR 0030).

## Konsekvenser

### Positiva

- **Domänkohesion bevarad** — SavedSearch (manuell) och RecentJobSearches (auto) är separata bounded aggregates med distinkta semantiker; ingen kopplad mutation.
- **DRY på filter-validering** — invariant-källan stannar i SearchCriteria-VO; RecentJobSearch tar redan-validerade kriterier.
- **Markör-pattern återanvänt** — `ICapturesRecentSearch` följer `IRequiresFieldEncryptionKey`-konventionen (ADR 0049); låg kognitiv börda för framtida nya capture-källor.
- **N+1 disciplinerad** — cap=20 + ADR 0045 fitness function ger evolution-path utan premature optimization.
- **Race-säker via etablerat pattern** — ON CONFLICT-mönster återanvänt från UpsertExternalJobAd (ADR 0032 §5).

### Negativa / accepterade trade-offs

- **64-tecken hash icke-läsbar i raw DB-dump** — acceptabelt; källkolumnerna ger debug-info.
- **Extra pipeline-behavior** (7→8 i kedjan) — no-op-overhead för commands + queries utan markör.
- **Cap-overflow-race fönster** — kortvarig cap-1-temporal; affärsregel ej säkerhets-invariant.
- **Inga skrivskydd för system-genererade events** — ListJobAds från Worker/bakgrundsjobb capture:as inte (anonym `ICurrentUser.UserId == null` triggar no-op); ingen hittills känd risk.

### Öppna frågor

- **Frontend-rendering** (F6 P4a frontend, återupptas i Klas's chat-session efter merge): `/sokningor`-listrefactor + hero-dropdown + DELETE-affordance + ADR 0055 amend-aktivering av Senaste-chip.
- **SavedJobAds (per-annons-bookmark, F6 P4b)** — separat backend-prompt; ingen domän-koppling till denna ADR.
- **Backend-cleanup av SavedSearch-domänen** — backlog (framtida fas om städ blir prioriterat); inga konsumenter på frontend efter F6 P4a, backend-yta orörd tills uppfattat värde.

## Mekanik-noter

### Mekanik-not 1 — Pipeline-ordning

`MediatorPipelineBehaviors.InOrder` (Application/Common/MediatorPipelineBehaviors.cs):
```
Logging → Validation → Authorization → AdminAuthorization → FieldEncryptionKeyPrefetch → UnitOfWork → RecentJobSearchCapture → Audit
```

Arch-test `WorkerLayerTests.MediatorPipeline_should_have_expected_behaviors_in_order` är auktoritativ — ändringar kräver ADR-uppdatering.

### Mekanik-not 2 — Capture skipping för default-browse

Behavior anropar `SearchCriteria.Create(query.Ssyk ?? [], query.Region ?? [], query.Q, query.SortBy)`. Vid `IsFailure` (ex: empty-invariant — alla fält tomma) → no-op return. Default-browse-queries (`GET /api/v1/job-ads` utan filter) capture:as alltså aldrig — bevisas av architectural test/integration test för auto-capture-flow.

### Mekanik-not 3 — JobAdSearch.ApplyCriteria är Application-static

`JobbPilot.Application.JobAds.Queries.JobAdSearch.ApplyCriteria` är Application-static (ADR 0039 Beslut 1) — `ListRecentSearchesQueryHandler` kan kalla direkt eftersom båda är Application. Domain har ingen IQueryable-yta.

### Mekanik-not 4 — Frontend ej längre konsumerar SavedSearch

ADR 0039 amend nedan dokumenterar detta. Backend `GET /api/v1/saved-searches` förblir live (ingen breaking change) tills explicit backend-cleanup-beslut tas.

### Mekanik-not 5 — GDPR Art. 17-cascade (HardDeleteAccountsJob)

RecentJobSearches saknar databas-FK till JobSeekers (ADR 0011 strongly-typed soft-reference-mönster, paritet med SavedSearches). `AccountHardDeleter.HardDeleteAccountAsync` (ADR 0024 D6) uppdaterades därför 2026-05-20 till att explicit `RemoveRange` båda `SavedSearches` och `RecentJobSearches` per JobSeeker innan `db.JobSeekers.Remove(jobSeeker)`. Detta var **också** en in-block-fix av en pre-existing SavedSearches-cascade-lucka (CLAUDE.md §9.6 — samma fas, samma blast-radius). [ADR 0024 amend 2026-05-20](./0024-audit-retention-and-art17-cascade.md#amendment-2026-05-20--cascade-ut%C3%B6kad-till-savedsearches--recentjobsearches-per-adr-0060) dokumenterar cascade-tabellen.

Integration-test `HardDeleteAccountsJobIntegrationTests.RunAsync_CascadesHardDelete_ToSavedSearchesAndRecentJobSearches` verifierar end-to-end (seed SavedSearch + RecentJobSearch för soft-deletad seeker → kör HardDelete-jobb → båda raderna verifieras borta).

Crypto-erasure (TD-13/ADR 0049) berör **inte** `recent_job_searches` — kolumnerna är klartext (söktermer som q är PII men ej känslig nog för envelope-encryption per ADR 0049 Beslut 3 scope-avgränsning — taxonomi-koder + fritext-söktermer; ej cover_letter/follow_up-content-nivå). Q-strängar lever i klartext i Postgres-backups tills retention-fönstret rullar av (PostgreSQL pg_dump-rotation per `ADR 0050`-skala) — accepterat backup-residue per security-auditor-bedömning 2026-05-20 (volym/risk-balans + GDPR Art. 32 "lämpliga tekniska åtgärder", söktermer är lägre känslighet än Resume-content/CV-PII).

### Mekanik-not 6 — GDPR Art. 13 information-skyldighet

JobbPilot börjar samla in en ny PII-kategori (sökhistorik per identifierad användare) vid F6 P4a-leverans. GDPR Art. 13(1)(c) + 13(2)(a) kräver att användaren informeras om ändamål, rättslig grund, lagringstid. Rättslig grund: **berättigat intresse (Art. 6(1)(f))** — UX-förbättring för återbesök, balanstest enligt EDPB-rekommendationer (proportional användaransvar, opt-out via individuell DELETE per rad + via konto-radering).

Disclosure-mekanik (deferral till F6 P4a frontend / Klas-uppgift):

1. **Privacy-policy-uppdatering** — sektion om sökhistorik (ändamål, retention, opt-out).
2. **Inline-disclosure i `/sokningar`** — kort textförklaring i `RecentSearchList`-tomtillstånd / hjälptext.
3. **Opt-out** — individuell DELETE per rad finns redan (denna ADR Beslut 8); full opt-out via konto-radering. Global "stäng av RecentJobSearches"-toggle i `/installningar` är **deferred** till framtida fas om Klas ser att det krävs (security-auditor: "TD-Fas-3 om Klas tar berättigat intresse + radera-per-rad som tillräckligt för MVP").

**Klas-uppgift:** Privacy-policy-uppdatering i samma frontend-batch som F6 P4a frontend levereras. Markeras som blockerande för F6 P4a frontend-merge, **inte** för denna BE-merge (data-insamling startar vid frontend-merge eftersom CC inte kan rendera nya rader utan FE-konsumtion av endpoint).

---

# Amendment 2026-05-20 — ADR 0039 (manuell SavedSearch behålls dolt)

Per ADR 0060 Beslut 1: frontend slutar konsumera SavedSearch-domänen i samma commit-batch som F6 P4a frontend levereras. Backend-domän + endpoints (`/api/v1/saved-searches`, CRUD + run) förblir live oförändrade — ingen breaking change mot framtida konsumenter. Cleanup framtida fas om backend-städ blir prioriterat. ADR 0039 övriga beslut (Domain-aggregat, jsonb-criteria, run-semantik, last_run_at Fas 5) **består**.

# Amendment 2026-05-20 — ADR 0055 (Senaste-chip BE-stöd levererat)

Per ADR 0060 Beslut 8 (RecentJobSearches API-yta) är backend-stödet för "Senaste sökningar"-hero-chip nu levererat. ADR 0055:s tidigare deferral av Senaste-chip (i amendment 2026-05-19 — "deferrad tills BE-stöd") flyttas från deferral-listan. Frontend-rendering av Senaste-chip kan aktiveras i F6 P4a frontend-batch.

**"Sparade"-chip kvar deferred** tills F6 P4b SavedJobAds-domänen är levererad (per-annons-bookmark, separat backend-prompt).

---

# Amendment 2026-06-12 — Beslut 3 preciseras: capture-trigger blir commit-intent-gatad (Platsbanken sök-paritet Fas E2j)

**Status:** Accepted (Klas-GO på amendment-substansen 2026-06-12 via AskUserQuestion — capture-trigger Variant B).
**Beslutsunderlag:** dotnet-architect-dom (`docs/reviews/2026-06-12-sok-paritet-e2j-architect.md`) + senior-cto-advisor-dom (`docs/reviews/2026-06-12-sok-paritet-e2j-cto.md`, decision-maker). Empiriskt fynd bekräftat i dev-DB 2026-06-12: `recent_job_searches` full vid cap=20 för en seeker, fylld av live-mellanstegsspam.

> **Livscykel-/proveniens-not:** Författad av Claude Code grundad i E2j architect- + CTO-domarna (samma proveniens-mönster som ADR 0060:s ursprungliga not + E2b/D2-notaten i ADR 0067). Klas gav GO på amendment-substansen; mekaniken är CTO-bestämd. Inga nya arkitekturbeslut konstruerade utöver dom-substansen.

## (a) Premissen "en query = en intention" revs av E2i:s live-sök

Beslut 3 (2026-05-20) skrevs i en värld där en sökning motsvarade ett `router.push` per användarintention. ADR 0067 Fas E2i (2026-06-11, spegel-sökfältet) införde **live-sök**: hero-fältets text committas till URL:en via `router.replace` per ord medan användaren skriver. Eftersom `/jobb`:s resultat-RSC (`JobbResults`) kör `ListJobAdsQuery` vid varje URL-ändring, triggade varje mellansteg en ny auto-capture. Beslut 3:s implicita premiss — "varje lyckad `ICapturesRecentSearch`-query ≈ en avsiktlig sökning" — höll inte längre. Cap=20 fylldes av mellanstegsvarianter ("system", "systemut", "systemutvecklare", "systemutvecklare göt"…) som evictade äkta committade sökningar, och funktionen levererade motsatsen till sitt syfte (snabbåtkomst till sökningar man faktiskt kört).

## (b) Trigger preciseras: `ICapturesRecentSearch.Commit` (commit-intent-gate)

Markör-interfacet får en `bool Commit { get; }`-property. `RecentJobSearchCaptureBehavior` no-op:ar när `Commit == false`. FE sätter `?commit=true` ENDAST vid avsiktlig commit (Enter/Sök/förslags-val/toolbar-handlingar); live-förhandsvisning per ord (`router.replace`) utelämnar flaggan. Backend kan inte skilja `router.replace` från `router.push` (båda är `GET /api/v1/job-ads` med identiska parametrar) — commit-intentet måste bäras explicit (att gissa serverside vore Programming by Coincidence, Hunt/Thomas 1999 kap. 6).

**Detta är INTE Beslut 3:s avvisade Variant B** ("explicit `CaptureRecentSearchCommand` från FE"). De fyra avvisnings-grunderna prövades verbatim mot commit-flaggan och träffar inte:

| Beslut 3-invändning mot avvisade Variant B | Gäller commit-flaggan? |
|---|---|
| "Trust-flytt till klient" | Nej materiellt. Enda trust som flyttas är NÄR användarens EGEN historik fångas. JobSeeker-lookup sker fortfarande server-side via `ICurrentUser.UserId` (Capturer-invarianten orörd). Klienten kan inte capture:a för annan seeker, injicera annan data eller kringgå auth. Worst case benignt: över-/under-capture av egen bekvämlighets-historik. |
| "Dubbla round-trips" | Eliminerad. Flaggan rider på list-queryn som ändå körs. Noll extra HTTP. |
| "Race mellan list-render och capture" | Eliminerad. Samma query, samma pipeline, samma post-UnitOfWork-ordning (Mekanik-not 1). |
| "FE måste persistera filter-shape" | Falskt. Filter-shapen ligger redan i URL:en (ADR 0042/E2g). FE sätter en boolean på en query den redan bygger. |

Commit-flaggan ligger arkitektoniskt **närmare Beslut 3:s accepterade Variant A** (post-handler-behavior, markör-driven) än dess avvisade B: behaviorn, markör-patternet, best-effort-semantiken och UoW-ordningen behålls — ett commit-predikat adderas till markör-kontraktet (open/closed, Martin 2017 kap. 8). `SearchCriteria`-VO:t och Capturer-invarianten är orörda; `Commit` ingår INTE i filter-identiteten (FilterHash, Beslut 2) — det är en transient signal-param, inte en del av sökningens identitet.

## (c) Mekanik-not 2 (default-browse-guard) får sällskap av en commit-guard

Behaviorns no-op-kedja blir: ingen markör → no-op · **`Commit == false` → no-op (NY)** · anonym användare → no-op · alla fyra dimensioner tomma (default-browse) → no-op · `SearchCriteria.Create` failar → no-op. Commit-guarden är **additiv, inte ersättande**: en commit på tom sökning ("Sök" utan filter) capture:as fortfarande aldrig (browse-guarden består — Mekanik-not 2 oförändrad i sak).

## (d) GDPR Art. 5(1)(c) — data-minimering stärkt

Commit-gaten är inte bara en UX-fix utan en materiell data-minimerings-förstärkning (Mekanik-not 5/6-grannskapet). Vi persisterar nu endast de söktermer (PII) användaren explicit committade — den minimala mängd ändamålet (snabbåtkomst till avsiktliga sökningar) kräver — i stället för varje mellanstegs-keystroke-variant. Det stärker också Art. 13-disclosurens sanningshalt: "vi sparar sökningar du kör" blir bokstavligt sant. Insamlings-minimering (inte retention-städning) är rätt GDPR-mekanism (Art. 5(1)(c) reglerar insamling). security-auditor verifierade PII-insamlingsväg-ändringen (`docs/reviews/2026-06-12-sok-paritet-e2j-security-audit.md`).

**FE-mekanik (utanför denna ADR:s domän, dokumenterad i ADR 0067 impl-notat E2j):** `commit` hålls strikt utanför `JobbUrlState`/`sameUrlState`/`buildJobbHref` (signal, inte tillstånd — Martin 2017 kap. 7); commit-punkterna adderar `?commit=true` som transient suffix på `router.push`/`replace`; live-`router.replace` utelämnar; no-JS-formet bär statiskt hidden `commit=true` (no-JS-submit ÄR per definition en commit); FE strippar `?commit=true` efter mount så en delad/bokmärkt länk inte re-capture:ar.

**Wire-värdet är `true`, inte `1`** (CI-fångad regression 2026-06-12): ASP.NET Core minimal-API:s `bool`-binding använder `bool.TryParse`, som tolkar `"true"`/`"false"` men INTE `"1"`/`"0"` — `?commit=1` hade fått list-queryn att returnera 400 (och därmed brutit söket i UI:t, inte bara tappat capturen). Integration-testerna (`RecentSearchesTests`) vaktar detta end-to-end.

---

# Amendment 2026-08-28 — Beslut 8 + 9 preciseras: label-berikningen levererar struktur, inte prosa (#1430)

**Status:** Accepted. **Beslutsunderlag:** `senior-cto-advisor` (decision-maker, 2026-08-28) på
Klas-satt skop; engelsk copy Klas-satt samma dag. Additivt notat — Beslut 8:s och Beslut 9:s
brödtext är orörd.

**Vad Beslut 8 sa och fortsatt säger.** `GET /` returnerar en `label-berikad` projektion via
`ITaxonomyReadModel`. Det ratificerar **att** servern härleder labeln, och det står kvar: vilken
dimension som namnger raden är en härledning över sökkriteriet och taxonomiträdet, inte
presentation. `GeoUnionLabelParityTests` mäter den invarianten och skulle inte kunna mäta den i
TypeScript.

**Vad som preciseras.** Berikningen levererar från och med nu de **delar** labeln består av i
stället för en färdig mening: grenval, fogningens semantik (`Disjunction` för geo-unionen,
`Conjunction` för de ortogonala förfiningsaxlarna) och per del ett resolvat taxonomi-namn plus
overflow-antal. `RecentJobSearchDto.Label` byter därmed typ från `string` till
`RecentSearchLabelDto`, och Beslut 9:s zod-spegel speglar den formen. Enums når wire:n som **namn**
(`JsonStringEnumConverter`), aldrig som ordinaler — pinnat ände-till-ände i `RecentSearchesTests`.

**Varför precisering och inte supersession.** Beslut 8 uttalar sig inte om vilket språk labeln
härleds på, och ADR 0067:s E2g-notat klassar utfallet som `Label förblir read-model-presentation`.
Det finns alltså inget beslut som säger att labeln ska komponeras server-side på svenska, och
därmed inget att reversera. Precedensen är uttrycklig: ett `dotnet-architect`-verdikt 2026-08-20
på #1413 friade en större label-semantikändring utan ADR-ändring — men vilade då på att **`Label`
fortfarande var `string` och wire-schemat orört**. Den här ändringen gör inte det, och det är
exakt vad detta amendment täcker. (Verdiktets rapport ligger under `docs/reviews/`, som är
gitignorerad, så det bärande fragmentet är återgivet här i stället för att pekas på.)

**Grunden.** Klas-beslut 2026-08-22: allt UI ska finnas på både svenska och engelska. Före
ändringen bar `DeriveLabel` sex svenskbärande literaler som nådde varje engelsk användare
ordagrant på tre ytor. Svensk rendering är bevarad byte-för-byte — pinnat per gren i
`recent-search-label.test.ts`.

⚠ **Öppen och orörd av detta amendment:** i18n-täckningsregeln (*"en är en produkt-locale; all
UI-copy finns i båda katalogerna"*) bärs i dag av **ingen ADR** och motsägs av `BUILD.md` §10.6,
som fortfarande säger *"UI på svenska"*. ADR 0078 äger i18n-**mekaniken** och har `Scope: Frontend`
— den binder ingen täckning. Detta är en dokumenterad lucka, inte en ändring som görs här.

---

# Amendment 2026-08-28 (2) — Beslut 8 + 9 smalnas: `Named` är REGISTERdata, klass 2 blir `Coded` (#1537)

**Status:** Accepted. **Beslutsunderlag:** `senior-cto-advisor` (decision-maker, 2026-08-28) på
Klas-satt produktbeslut samma dag. Additivt notat — Beslut 8:s och Beslut 9:s brödtext är orörd,
och amendmentet tidigare samma dag står kvar i allt utom den generalisering det här stycket
smalnar.

**Varför två amendments på ett dygn.** Det förra skrev en generalisering för brett. Det
klassade `Named` som *"a resolved taxonomy name … proper-noun data and stay Swedish in every
locale"* — sant för ort, län och yrkesgrupp, falskt för klass 2. Detta är konvergens på ett
beslut, inte churn: en generalisering smalnas till det den faktiskt bär.

**Vad som smalnas.** Carve-outen är **registerdata**, inte taxonomi-medlemskap.
Anställningsform och omfattning (klass 2, tio frusna värden) är **allmänsubstantiv** —
`Heltid`, `Vikariat`, `Behovsanställning` — och `klass2-taxonomy.json:5` klassar sin egen
ometikettering som *"an FE presentation concern (PR-2), not a data-layer concern (ACL stays
honest, Evans 2003 ch. 14)"*. De reste förresolvade på svenska och nådde varje `en`-användare
ordagrant. Ytorna räknas inte upp uttömmande här — de ändras i samma PR och skulle drifta —
men de spänner minst recent-sökningens fyra renderingar (`/sokningar`, `/jobb`-hero-chippet,
`/oversikt`-notisen, radens `aria-label`), `/jobb`s klass 2-panel och dess filterchips,
matchdetaljens `employmentFit`, samt matchningsinställningarna och onboarding-guiden.

**Formen.** `RecentSearchLabelPartKind` får en tredje medlem `Coded`, och
`RecentSearchLabelPartDto` en `ConceptId`. `Coded` bär koden och **`Text: null`** —
spegelvänt mot `Named`, och samma konstruktion `Remote` redan använder. Det är inte kosmetik:
med `Text: null` finns **ingen svenska att tyst falla tillbaka på**, så en saknad katalognyckel
blir synlig i stället för att bli svensk. Avvisat var ett `conceptId` bredvid `text` på
`Named` — det hade gjort `Named`s doc-kommentar falsk för en delmängd i stället för att göra
formen självbeskrivande (SRP, Martin 2017 kap. 7).

Grenvalet ändras **inte**: vilken dimension som namnger raden och hur delarna hänger ihop
härleds fortsatt i Application, och `GeoUnionLabelParityTests` mäter den invarianten oförändrad.
Bara `DeriveRefinementLabel` rörs; geo- och yrkesgrensgrenarna är orörda och
`RecentJobSearchDto`s medlemsmängd är oförändrad (`RecentJobSearchProjectionParityTests`).

**Beslut 9:s spegel** får en tredje zod-arm och speglar båda villkoren exakt: `text` satt precis
när delen är `Named`, `conceptId` satt precis när den är `Coded`.

**Samma beslut, andra platsen.** `GET /api/v1/me/job-ad-match-tags/{id}` bar samma fel:
`employmentFit.matched/missing` skickade resolverade svenska etiketter. Dimensionen byter typ
till `MatchCodedDimensionDetailDto` (`MatchedConceptIds`/`MissingConceptIds`).
`MatchDimensionDetailDto` är **orörd** — dess `Matched` är dokumenterad som visningsetiketter,
och sex av sju dimensioner bär verkligen sådana. Att låta en av dem betyda något annat hade
gjort den typen till en lögn; en synlig typförorening är bättre än en osynlig
betydelseförorening. `SsykOverlap` och `RegionFit` fortsätter resolvas: de namnger yrkesgrupper
och regioner, som är registerdata.

**Grinden.** `web/jobbliggaren-web/src/lib/i18n/coded-taxonomy.test.ts` läser
`src/Jobbliggaren.Infrastructure/Taxonomy/klass2-taxonomy.json` direkt — den enda FE-testen som
korsar gränsen — och fäller på att ett conceptId saknar nyckel i endera locale, på en
föräldralös katalognyckel, och på att ett `sv`-värde **inte är byte-identiskt med
källetiketten**. Den sista är den bärande: den gör `honest 8`-låset **mekaniskt** i stället för
konventionellt, och den är beviset för att den här ändringen inte flyttade någon svensk
rendering. Gränsöverskridandet är motiverat av att felläget annars är tyst — resolvern faller
tillbaka i stället för att kasta.

**Luckan det förra amendmentet deklarerade är stängd i samma PR som detta.** Regeln — att `sv`
och `en` båda är produkt-locales och att all UI-copy finns i båda katalogerna — bar ingen ADR
och motsades av `BUILD.md` §10.6 (*"UI på svenska"*). Klas-beslut 2026-08-28: regeln skrivs ned.
**Dess hem är `BUILD.md` §10.6**, som är spårad och därför läsbar för var och en; ADR 0137 bär
härledningen men hålls lokal per ADR 0072, så den citeras här som proveniens och aldrig som
den plats regeln ska läsas på.

---

# Amendment 2026-10-26 — ADR 0067 (what may be stored is one gate, which also refuses a religious office)

Per [ADR 0067 Amendment 2026-10-26](./0067-platsbanken-search-parity.md) (#2199 PR 2b): the behaviour's no-op conditions that decide
*what* may be stored — the default-browse guard, the personnummer skips and `SearchCriteria.Create` — now live in one pure predicate,
`RecentSearchCaptureGate`, which also refuses a search that singles out a religious office. The list page answers its verdict. The
mechanism this ADR decides is unchanged: the post-handler behaviour, its markers, best-effort capture and the commit gate. That
amendment is the operative text for the gate.

---

# Amendment 2026-11-20 — Beslut 5 and 6 (#2265, ADR 0188): a marked row is never evicted, and a delete still takes its quick link with it

**Status:** Accepted. **Beslutsunderlag:** `senior-cto-advisor` (plan read of #2265, B8, 2026-11-20) and `dotnet-architect` (follow-up on the slot and the eviction, 2026-11-20), on Klas's scoping of the same day ("Egen PR efter denna (Rek.)", "Ja, 3 totalt (Rek.)"). Additive: Beslut 5's and Beslut 6's text above is untouched, and for a marked row this note is the operative text. The decision, its reasons, its alternatives and the two routes that set and clear a mark are [ADR 0188](./0188-quick-links-in-the-jobb-hero-at-most-three-a-stamp-for-the-junior-link-a-store-bounded-slot-on-a-recent-search-row-for-a-search-no-eviction-of-a-marked-row-and-the-count-a-signed-in-read-on-its-own-bucket.md); this note records only what it changes here.

**What a marked row is.** A recent search that the user has made a quick link in the `/jobb` hero carries a slot in `recent_job_searches.quick_link_slot`. The store admits each slot once per user, so at most `QuickLinkCap.MaxTotal` rows are marked.

**Beslut 5, for a marked row.** `RecentJobSearchCapturer.EnforceCapAsync` evicts the oldest UNMARKED rows by `LastViewedAt`, the whole surplus (`count − 20 + 1`) and not one row, in a delete that re-checks the slot in its own statement, and inserts the new search only if every picked row was deleted. A marked row is never evicted. A row marked between the read and the delete survives, and that capture goes unstored. The bound of 20 holds whatever the slots are, and an overshoot from two concurrent captures shrinks back.

**Beslut 6, for a marked row.** A delete is still a hard delete, and a marked row is deleted the same way, with its link. The user's own delete, the account hard-delete (Mekanik-not 5) and the Art. 17 recruiter erasure take the link with the row; eviction never deletes a marked row. "No audit-trail dignity" stands for the rows themselves. Marking and unmarking a row are audit events, `RecentJobSearch.QuickLinkMarked` and `RecentJobSearch.QuickLinkUnmarked`, with no payload: the aggregate type and the row id, never a criterion, a label or a count.

**What a future change must state.** Marked rows are no longer cleaned up by eviction: they stay for as long as they are quick links. Any future reset of recent searches (as the C2 migration deleted the rows when the FilterHash format changed, ADR 0067) and any change to the FilterHash format must state what it does to quick links.

---

# Amendment 2026-11-22 — Beslut 3 and the Amendment 2026-06-12: a recent search is stored only by a POST, the capture command (#2285)

**Status:** Accepted. **Beslutsunderlag:**
- `senior-cto-advisor` bound the direction on 2026-11-21 (`docs/reviews/2026-11-21-2285-routing-senior-cto-advisor.md`, local): capture in a POST and never by a GET, the intent to save carried by a Server Action, and `/jobb` no longer reads `commit`.
- `security-auditor` and `dotnet-architect` read the plan before any code (G1, 2026-11-22, `docs/reviews/2026-11-22-2285-plan-*.md`, local).
- The carrier Klas approved on 2026-06-12 is replaced. The decision's content stands: only a search the user makes on purpose is stored, never the live preview. Under the routing this is information to Klas, not an escalation.

This amendment is additive. Beslut 3 and the Amendment 2026-06-12 above are not rewritten, and for how a search reaches the table this amendment is the operative text.

**Why.** The Amendment 2026-06-12 made the commit flag ride on the list query: `GET /api/v1/job-ads?…&commit=true`. Whoever could make the signed-in user's browser load `/jobb?q=…&commit=true` could therefore store a search the user never wrote. Two such routes were found:
- A link opened outside the browser arrives with `Sec-Fetch-Site: none`, and Chromium sends the `SameSite=Strict` cookie on it (measured 2026-11-21, #2284).
- An employer's application address is rendered as the job modal's "Ansök", a same-origin link.

`security-auditor` graded it Major (CSRF, area 7; Art. 5(1)(d) and 32). A GET that writes is open to every actor that can produce a GET (RFC 9110 §9.2.1), so the fix closes the class: no GET stores a search, in the web or in the API.

**The carrier.** `CaptureRecentSearchCommand` behind `POST /api/v1/me/recent-searches`, sent only by the Server Action `captureRecentSearchAction`. Nothing else stores a search.
- **Who calls it.** The `/jobb` hero calls it on a deliberate search (Enter, the search button, a picked suggestion, clearing) and on "Spara sökningen". The toolbar calls it on its actions (a chip ×, Rensa, a sort change). The live preview and a filter pick never call it.
  - The hero and toolbar navigate first and call the action after, so Next queues the action behind the navigation and the results are not held up by the store.
  - "Spara sökningen" calls the action without navigating.
- **The body.** The search's identity axes and nothing else: q, the six concept-id axes, employer, remote, the junior flag and the sort. It carries no identity: the user comes from the session.
  - What a client can send is what the URL could already carry.
  - What disappears is a third party choosing it.
- **The command.**
  - It is `IAuthenticatedRequest` in the authorised group.
  - It runs `RecentSearchCaptureGate.Admit` first and unchanged, still the one predicate on what may be stored. A refused search answers `stored: false` without a count.
  - It then counts the criteria the gate admitted, through `IJobAdSearchQuery.CountAsync` (#1471: what a replay counts). Then it stores through `IRecentJobSearchCapturer`, which now answers whether the search is in the list afterwards.
  - The answer is `200 { stored }`.
- **Best-effort, as capture always was.** An unexpected failure in the count or the store answers `stored: false` and is logged by type alone (LoggerMessage 6001). The handler clears the change tracker first, so the unit of work's save after it cannot store a row the answer says was not stored. `CaptureRecentSearchBestEffortTests` pins this through the real pipeline, and is red without the clear.
- **Rate limit.** Its own bucket, `RecentSearchCapturePolicy`: a TokenBucket of 30 per minute per user, five tokens back every ten seconds. Not ListRead and not MeWrite, because a run of chip clicks must not starve Spara, Följ and Ta bort.
- **No audit.** The command is not auditable: a recent search has no audit-trail value (Beslut 6), and a row per deliberate search would grow `audit_log` with no accountability gained.

**What is retired.**
- `ListJobAdsQuery.Commit`, the list endpoint's `commit` parameter (an unbound `?commit=` is ignored and answers 200), and `RecentJobSearchCaptureBehavior` with its place in `MediatorPipelineBehaviors.InOrder`.
- `IRecentSearchCaptureResponse`.
- In the web: `StripCommitParam`, `withCommitFlag` and the no-JS form's hidden `commit=true`.
- The marker `ICapturesRecentSearch` is renamed `IRecentSearchCandidate`. It names what the gate admits, and no query captures any more.
- `RecentSearchCaptureConsumerTests` pins that `IRecentJobSearchCapturer.CaptureAsync` has exactly one caller, the command handler, and that the gate is asked by the list and the command only.
- `recent-search-capture-callers.test.ts` pins the web half: the action is called by the hero and the toolbar only.

**Beslut 3's rejected Variant B, tested again.** The four grounds it was rejected on, verbatim:

| Ground against Variant B | Holds against this carrier? |
|---|---|
| "Trust-flytt till klient" | No. The body carries no identity, and the user is `ICurrentUser`'s. What a client can store is what it could put in the URL before, so nothing is widened. What changes is that a third party can no longer choose it. |
| "Dubbla round-trips" | One POST is added per stored search. It runs after the navigation, off the results' critical path, and the render its revalidation causes takes the place of `StripCommitParam`'s. |
| "Race conditions mellan list-render och capture" | Closed by the command's own count of the admitted criteria. It no longer reads the list's `TotalCount`. That also ends a latent drift: on the per-user path (saved, graded or matched-only) the list's count was filtered, while the replay counts anonymously. |
| "FE måste persistera filter-shape" | No. The shape is `JobbUrlState`, which the hero and toolbar already hold. `recent-search-capture-body.test.ts` pins that the capture body and the list's query agree on every axis the gate reads, the junior flag included. |

**A named degradation: a search made without JavaScript is no longer stored.** The search form stays a plain GET to `/jobb`, because the search must be a safe, bookmarkable GET. The same holds for a search submitted before the page's scripts load.
- "Spara sökningen" already needed JavaScript.
- The rejected alternative, a form with a Server Action and a redirect, would make the main no-JS search a POST for a convenience feature, with a second parse of the form that must track the page's.

**The Amendment 2026-06-12's (d), qualified.** "Vi sparar sökningar du kör" is no longer literally true for a search made without JavaScript. The privacy policy then describes more processing than takes place. That is not a breach of Art. 5(1)(a), 12 or 13 (`security-auditor`), so the policy text is unchanged.

**ADR 0045.** The command is class (c), command/write, p95 400 ms. Measured on 2026-11-22 on a developer machine; these are dated readings, regenerated by re-running the two classes:
- **The count** (`CaptureCountLatencyMeasurement`, 40 000 ads, 40 warmed iterations): p95 7.2 ms for "stockholm", 42.3 ms for "systemutvecklare", 7.3 ms for "lärare stockholm", 12.4 ms for "svenska" and 17.9 ms for "deltid -stockholm".
- **The store** (`RecentSearchCaptureLatencyMeasurement`, three warmed runs): p95 30–57 ms for an insert with room (18 calls), 10–86 ms for an insert that evicts, and 5–108 ms for a bump. The high ends are from one run whose bump p50 was 36 ms, against 4–5 ms in the other two.

The list handler's code is unchanged. A list request no longer runs a capture after its handler. A stored search revalidates `/jobb` and `/sokningar`, so the page renders once more, as `StripCommitParam`'s replace did before. That render follows the action, which follows the navigation, so it is off the results' critical path.

# Amendment 2026-12-01 — the chip panel takes over the toolbar's chip actions, and a lens click stores nothing (#2366)

**Status:** Accepted. **Beslutsunderlag:** `senior-cto-advisor` ruling 3, 2026-12-01 (`docs/reviews/2026-12-01-2366-pr2-rulings-senior-cto-advisor.md`, local). The carrier and the body of the Amendment 2026-11-22 are unchanged.

**Who calls it**, replacing that amendment's caller line. The `/jobb` hero calls it on a deliberate search (Enter, the search button, a picked suggestion, clearing) and on "Spara sökningen". The toolbar calls it on a sort change. The chip panel (`jobb-chip-panel.tsx`, ADR 0042 Amendment 2026-12-01) calls it on the × of a Sökord or Arbetsgivare chip and on "Rensa sökord och filter": the actions it took over from the toolbar unchanged. The live preview, a filter pick, a grade × and **a lens click** never call it.

**Why a lens click stores nothing.** It is a toggle that keeps every value of its group, so it is view-state over one search, the class the grade chips are in. A chip × discards a value; a lens click does not.
- Storing it would make the privacy policy's "att bara bocka i ett filter räcker inte" false (Art. 12/13).
- It would refill the recent-search list with lens intermediates, the spam E2j removed (Art. 5(1)(c)).
- The body holds active values only, so a stored lens view would replay as a search the user never saw.

**The hero's offer to save.** A change that comes from the URL has counted as already saved, since navigating to a recent search means it is. A lens click is no such change, so the hero leaves its saved-or-not state alone for one: `isLensMove` in `chip-models.ts` recognises it as the same values per group with only their active/parked split moved, and nothing else in the search changed.

`recent-search-capture-callers.test.ts` lists the panel beside the hero and the toolbar.

**Note 2026-12-07 (#2395, ADR 0042 Amendment 2026-12-07).** Distans is a value of the Ort group, so `isLensMove` counts it among Ort's values. A click that moves only Distans between active and set aside is a lens move: it stores nothing and leaves the hero's offer to save as it was.

# Amendment 2026-12-25 — the store runs after the page has arrived, and the offer to save follows the list (#2373)

**Status:** Accepted.

**When the action runs.** The Amendment 2026-11-22 says that Next queues an action called after a navigation behind it. Measured in a browser on Next 16.5.3, it does not: the router shows nothing until the action has answered, so with a store that took 4 seconds the list came after 4.1. The controls now hand the action to `JobbNavigation` (`jobb-navigation.tsx`), which runs it once the page has arrived, or when the user leaves /jobb before that. Who calls it and what is stored are unchanged.

**What it changes in the history.** Enter in the field used to add a history entry when its search was stored and none when it was not, a side effect of the same queue. It now adds none in either case, as ADR 0067's E2h VAL 2 decided.

**The hero's offer to save** replaces that paragraph of the Amendment 2026-12-01. A search counts as saved when it is in Senaste sökningar, or was just handed to the store and has not been refused. How it got on screen no longer matters. Before, every change from outside the field hid "Spara sökningen", a filter pick included, although a filter pick stores nothing.
- The comparison (`search-identity.ts`) reads the axes and the sort `FilterHashCalculator` hashes. It decides only whether the button shows; the backend still decides what is stored.
- A lens click still leaves the offer as it was: a search also counts as saved when it is with its set-aside values back.
- A chip ×, "Rensa" or sort change whose store was refused now offers the button, as Enter already did.
