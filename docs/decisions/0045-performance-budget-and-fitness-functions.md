# ADR 0045 — Performance-budgetar och fitness functions (latens/CWV/Worker-mem + mät-metod + observe-only-ratchet)

**Datum:** 2026-05-17
**Status:** Accepted
**Kontext:** Performance under-spec-mönster identifierat via roster-gap-CTO-genomgång. JobbPilot mäter latens men har ingen skriven budget eller dom. Denna ADR ger mätningen ett kontrakt och etablerar fitness functions (Ford/Parsons/Kua) som observe-only-mekanismer med inskriven ratchet-väg.
**Beslutsfattare:** senior-cto-advisor (B1–B7 — budget-tal, mät-metod-val, gate-policy, ratchet-väg, agentId 2026-05-17); Klas Olsson (Accepted-flip 2026-05-17 + lås av (a) 300 ms / (b) 150 ms p95; Klas-direktiv 2026-05-17: BenchmarkDotNet/micro-benchmark deferras — endast NBomber-load-test + Lighthouse-CI denna fas); Claude Code (implementation)
**Relaterad:** ADR 0032 (JobTech streaming/OOM/rate-limiter — perf-incident-evidens), ADR 0042 (sök ILIKE + functional partial-index, typeahead SuggestPolicy 30/10s — perf-incident-evidens), ADR 0043 (taxonomi-singleton-cache → CI-regression — perf-incident-evidens), ADR 0044 (coverage non-regression-ratchet, observe-only Worker Fas 1 — **bindande gate-mönster denna ADR efterliknar**), ADR 0019 (direct-push), `docs/reviews/2026-05-17-agent-roster-gap-cto.md` (roster-gap-CTO-beslut: hård sekvens ADR→CLAUDE.md→CI→perf-test-writer-agent — denna ADR är steg 1), CLAUDE.md §3.6/§8/§9.6

---

## Kontext

Före detta beslut har JobbPilot **ingen skriven performance-budget och ingen dynamisk perf-dom**.

- **BUILD.md rad 1649** — enda perf-spec idag är launch-item "Performance-pass (Lighthouse, profiling)", dvs ett engångsmoment utan budget eller löpande gate.
- **CLAUDE.md §8 (Definition of Done)** — "Lighthouse > 90" är manuell verifiering, ingen automatiserad gate.
- **CLAUDE.md §3.6** — statisk query-hygien (`AsNoTracking`, paginering, projektioner till DTO) är den befintliga *statiska* perf-regeln. Denna ADR är **dynamisk-mätnings-komplementet** — den ersätter inte §3.6 utan ger det körtidsmätta motstycket.
- **`LoggingBehavior.cs:18-29`** mäter redan `Stopwatch.ElapsedMilliseconds` per Mediator-meddelande och loggar latensen — men ingen budget jämförs och ingen dom fälls. Denna ADR ger den befintliga mätningen ett kontrakt.

Tre observerade perf-incidenter visar under-spec-mönstret konkret:

- **ADR 0032** — JobTech streaming/OOM/rate-limiter: minnesregression krävde streaming-fix utan att något minnestak fanns inskrivet.
- **ADR 0042** — sök ILIKE + functional partial-index, typeahead SuggestPolicy 30/10s: latens-känsliga ytor designade ad-hoc utan latens-budget.
- **ADR 0043** — taxonomi-singleton-cache → CI-regression: en cache-design som regresserade prestanda utan att en fitness function fångade det.

Dessa tre motiverar att perf-budgetar formaliseras som *fitness functions* (Ford/Parsons/Kua, *Building Evolutionary Architectures* 2017, kap. 2) snarare än som engångsmätning.

**ADR 0044 (coverage non-regression-ratchet, observe-only Worker Fas 1) är det bindande mönstret** denna ADR efterliknar för gate-konstruktionen: observe-only Fas 1, eget CI-job utanför `ci.needs`, manuell ratchet vid Klas-GO, non-regression snarare än måltavla (Goodhart/Fowler).

Roster-gap-CTO-beslutet (`docs/reviews/2026-05-17-agent-roster-gap-cto.md`) fastslog en hård sekvens: **ADR → CLAUDE.md → CI → perf-test-writer-agent**. Denna ADR är steg 1.

## Beslut

> Samtliga numeriska tal nedan är **VERBATIM CTO-låsta** (senior-cto-advisor 2026-05-17, B1–B7). De konstrueras eller justeras inte av CC.

### Beslut 1 — API-latens-budgetar per hot-path-klass

Mätpunkt = **server-side handler-latens** (det `LoggingBehavior` redan instrumenterar), **ej** edge-to-edge. p95 = primär dom; p99 = observe-only Fas 1 (ej gate).

| Klass | Endpoints | p95-budget | p99 (observe) | Lås-status |
|---|---|---|---|---|
| (a) read-query/list | `/jobb`-sök, list-endpoints (ILIKE + functional partial-index, ADR 0042) | 300 ms | 600 ms | Klas-låsbar (produkt/UX/kostnad) |
| (b) typeahead/suggest | ADR 0042 SuggestPolicy 30/10s | 150 ms | 300 ms | Klas-låsbar (produkt/UX/kostnad) |
| (c) command/write | CQRS-handlers (`Result<T>`, UnitOfWork-behavior) | 400 ms | 800 ms | CTO-tekniskt satt |
| (d) ingestion-throughput | JobTech-sync (`SyncPlatsbankenStream`/`Snapshot`) | ≥ 200 jobb/min sustained (throughput-golv) | — | CTO-tekniskt satt |

**Explicit lås-notis:** Klass (a) 300 ms och (b) 150 ms p95 är **Klas-låsta vid Accepted-flip 2026-05-17** — de bär produkt-, UX- och kostnadskonsekvens (CLAUDE.md §9.6 punkt 5: större produkt-/kostnadsfråga kräver Klas-godkännande). Klass (c) och (d) är CTO-tekniskt satta.

### Beslut 2 — Frontend Core Web Vitals

Trösklar = Google/web.dev officiella "good"-trösklar 2026, 75:e percentilen. Lighthouse composite perf-score gejtas **EJ** (dokumenterat flaky vid single-run). LHCI-assertions körs med `numberOfRuns: 3` + median.

| Metrik | Tal | CI-status Fas 1 |
|---|---|---|
| LCP | < 2,5 s | Gate (assert: error) |
| CLS | < 0,1 | Gate (assert: error) |
| INP | < 200 ms | Observe-only (assert: warn) — lab approximerar field-metrik dåligt |
| Total page weight (resourceSizes) | budget, se Amendment 2026-07-20 (tidigare `budget.json`, nu inline `resource-summary:*`-assertions i `lighthouserc.json`) | Gate (assert: error) |
| Lighthouse composite perf-score | — | Observe-only (loggas, ej assert) |

### Beslut 3 — Worker-minnestak

Soft cap **512 MiB working-set** per Worker-jobbinstans (`SyncPlatsbankenStream`/`Snapshot`) som backstop-invariant mot regression av ADR 0032:s streaming-fix. Observe-only Fas 1 (trend-logg + alarm-tröskel-förberedelse), **EJ** hård CI-gate. Ratchet till alarm/gate vid prod-stack (Fas 7-trigger).

### Beslut 4 — Mät-metod och verktyg (CTO-val, multi-approach avgjort)

- **Load-test API-latens:** **NBomber** (.NET-native, xUnit/MTP-stack-koherent, ren C#). k6 explicit avvisat (ny JS-toolchain bryter CLAUDE.md §1/§3.1 + Clean Architecture / *Clean Coder* Martin 2017 kap. 13 om toolchain-disciplin).
- **Micro-benchmark:** **DEFERRAD per Klas-direktiv 2026-05-17.** CTO:s B4.2-rekommendation var BenchmarkDotNet observe-only/lokal för hot paths (match-score, taxonomi-cache). Klas beslöt vid Accepted-flip att **inte** addera BenchmarkDotNet denna fas — micro-benchmark-spåret skjuts. **Trigger för omvärdering:** dedikerad/konsekvent benchmark-HW finns (Fas 7-prod-stack, samma fas-disciplin som p99/Worker-mem-defer). Tills dess bärs micro-perf-risk av statisk hygien (§3.6) + load-test-fitness-function (NBomber) + `LoggingBehavior`-trend. Skälet CTO angav (delade GitHub-runners = brusig baslinje → absoluta trösklar flaky) kvarstår giltigt och stärker deferral-beslutet.
- **Frontend:** `treosh/lighthouse-ci-action` + `lighthouserc.json` + `budget.json` (ingen ny frontend-app-dependency — GitHub-Action-isolerad).
- **Top-level-paket som tillkommer** (BUILD.md §3.1, Klas-godkänt 2026-05-17): `NBomber`, `NBomber.Http` (NuGet, load-test-projekt); `treosh/lighthouse-ci-action` (GitHub Action, ej paket). BenchmarkDotNet **ej** adderat (Klas-deferral ovan).

### Beslut 5 — Gate-blockerande-policy (KRITISK)

CTO-princip: **"flaky perf-gate sämre än ingen perf-gate"**. ADR 0044-precedens är bindande. ALLA perf-/audit-mekanismer Fas 1 = **observe-only, eget job, UTANFÖR `ci.needs`**, additiva. Coverage-gaten lämnas **orörd** — den här ADR:n lägger inget till `ci.needs`.

> **Amendment 2026-07-27 (#836):** raden ovan räknade tidigare upp `ci.needs`, och den uppräkningen blev falsk om trädet. `ci.needs` fick jobbet `scripts`, som kör fixturerna för `.github/scripts/is-pure-base-merge.sh` (merge-grindens predikat). *(Ögonblicksbild per 2026-07-27, i ett daterat amendment som får bära en: `[backend, frontend, coverage, scripts]`. Den gällande uppräkningen har ETT hem — `build.yml`.)* **Beslut 5 och Beslut 6 är OFÖRÄNDRADE** — `scripts` är varken en perf- eller audit-mekanism, var aldrig observe-only, och har ingen distributionsstabilitet att invänta; det är en deterministisk fixtursvit och blockerande från början. Ingen observe-only-mekanism har flippats, så Beslut 6:s ratchet är orörd, och coverage-gaten är oförsvagad. Uppräkningen är ersatt av regeln för att en lista över trädet går stale medan en regel inte gör det.

| Mekanism | Fas 1-status |
|---|---|
| Lighthouse-CI (LCP/CLS/page-weight) | Eget job, observe-only, `if: always()`, ej i `ci.needs` |
| Load-test (NBomber) | Eget job, observe-only, budget-överskridande → `::warning::`, exit 0 |
| BenchmarkDotNet micro | **Deferrad** (Klas-direktiv 2026-05-17) — ej i denna fas; trigger = dedikerad benchmark-HW (Fas 7) |
| Dependabot | Config-only (öppnar PRs, gejtar ej per definition) |
| Audit-gate (`dotnet list package --vulnerable --include-transitive` / `pnpm audit --audit-level=high`) | Eget job, observe-only Fas 1, fail-signal vid High/Critical, exit 0 |

### Beslut 6 — Ratchet-väg (ADR 0044 Beslut 4-mönster)

Flip observe-only → blockerande (`ci.needs`-inläggning) sker när perf-mätningen visat **stabil distribution över N gröna runs på dedikerad/konsekvent HW**, vid **Klas-GO** — non-regression-ratchet, **EJ** target (Goodhart; Fowler *Refactoring* 2nd 2018; Ford/Parsons/Kua 2017). p99/INP/Worker-mem-gate + audit-blockering deferras till prod-trafik/dedikerad HW (**Fas 7-trigger** — samma fas-disciplin som roster-doc:ens SRE-defer).

## Konsekvenser

**Positiva:**

- Performance får en *skriven dom* — den befintliga `LoggingBehavior`-mätningen kopplas till ett kontrakt istället för att bara logga.
- Fitness functions per Ford/Parsons/Kua (2017) — perf blir en evolutionär arkitektur-egenskap, inte ett engångs-launch-item.
- MasterClass-höjning från "mäter men agerar ej" till "mäter, dömer observe-only, har inskriven ratchet till blockerande".
- Tre historiska incident-mönster (ADR 0032/0042/0043) får en strukturell motåtgärd.

**Negativa + mitigering:**

- Observe-only Fas 1 blockerar **inte** regression automatiskt än → mitigering: inskriven ratchet-väg (Beslut 6) + JSON-trend-artefakt (synlig drift) + Dependabot parallellt (supply-chain-yta täcks oberoende av perf-gaten).
- Ny tooling-yta (NBomber/lighthouse-ci-action) → minimerad: load-test-projekt-isolerad, Action-isolerad, ingen ny frontend-app-dependency, ingen ny JS-toolchain (k6 avvisat), BenchmarkDotNet ej adderat (Klas-deferral — ytterligare minskad tooling-yta denna fas).
- Lab-metriker (INP) approximerar field-metrik dåligt → INP medvetet observe-only Fas 1 tills field-data finns (prod-stack, Fas 7).

## Alternativ övervägda

1. **k6 över NBomber — avvisat:** ny JS-toolchain bryter CLAUDE.md §1 (.NET-stack-koherens) / §3.1 + Clean Coder (Martin 2017 kap. 13) toolchain-disciplin. NBomber är .NET-native och stack-koherent.
2. **Blockerande perf-gate i `ci.needs` Fas 1 — avvisat:** flaky gate sämre än ingen (CTO-princip); ADR 0044-precedens bindande; Goodhart — en gate som ger falsklarm ignoreras och förlorar värde.
3. **Lighthouse composite-score som gate — avvisat:** dokumenterat flaky vid single-run; LCP/CLS/page-weight som diskreta assertions med `numberOfRuns: 3` + median valt istället.
4. **Split-ADR 0045a/b/c (latens / CWV / Worker-mem separat) — avvisat:** REP/CCP-brott (release/common-closure — beslut med samma fas och samma ratchet-mekanik hör ihop); cross-ref-spindelnät mellan tre ADRs som alltid ändras tillsammans.
5. **Hård BenchmarkDotNet-gate på shared GitHub-runner — avvisat:** web-verifierad brusig baslinje på delade runners → absoluta micro-benchmark-trösklar inherent flaky. Observe-only relativ-baseline + trend-artefakt valt; absoluta trösklar deferras till dedikerad HW.

## Implementationsstatus

**ADR Accepted 2026-05-17** (Klas-flip; (a) 300 ms / (b) 150 ms p95 låsta).

**Klas-godkänt vid flip:**

- CLAUDE.md §2.5 (perf granskningsbar kärnprincip) + §9.2 dotnet-architect-obligatorisk-rad för Terraform-scope.
- BUILD.md §3.1: NBomber + NBomber.Http. **BenchmarkDotNet deferrad** (Klas-direktiv — micro-benchmark-spåret skjuts till Fas 7 / dedikerad benchmark-HW). **Fysiskt applicerat 2026-05-17** (människa-i-loopen: Klas körde `approve-spec-edit.sh` manuellt, `guard-spec-files` single-use-token konsumerad; auto-mode-klassificerarens block av agent-själv-godkännande bekräftat korrekt säkerhetsbeteende, ej bugg — sista roster-doc-loose-end stängd).

**Pending denna session (roster-doc-sekvens, efter denna flip):**

- CI-gates (observe-only, additiva, utanför `ci.needs`): Lighthouse-CI + NBomber-load-test + `dependabot.yml` + audit-gate.
- perf-test-writer-agent — **SIST** per roster-gap-CTO-sekvensen (ADR → CLAUDE.md → CI → agent). Mandat: NBomber-load-tester + Lighthouse-CI-config; **ej** BenchmarkDotNet (deferrad).

**Relaterade beslut:** ADR 0032/0042/0043 (perf-incident-evidens), ADR 0044 (bindande gate-mönster), ADR 0019 (direct-push), roster-gap-CTO-doc 2026-05-17.

## Referenser

- Robert C. Martin, *Clean Architecture* (2017) kap. 13 & 22 — komponent-/toolchain-disciplin
- Ford, Parsons, Kua, *Building Evolutionary Architectures* (2017) kap. 2 — fitness functions
- Nygard, *Release It!* 2nd (2018) kap. 5 & 17 — stabilitets-/kapacitetsmönster
- Fowler, *Refactoring* 2nd (2018) + Goodharts lag — non-regression-ratchet, ej måltavla
- Poppendieck, *Lean Software Development* (2003) — Last Responsible Moment (defer av prod-gates)
- Hunt/Thomas, *The Pragmatic Programmer* (1999) — YAGNI (ingen hård micro-gate i förtid)
- Google / web.dev Core Web Vitals 2026 — "good"-trösklar, 75:e percentilen
- CLAUDE.md §3.6 (statisk query-hygien), §8 (DoD/Lighthouse), §9.6 (in-scope vs TD / Klas-STOPP)
- ADR 0042 (sök/typeahead), ADR 0044 (coverage gate-mönster)
- senior-cto-advisor-beslut 2026-05-17 (B1–B7)

## Amendment 2026-07-13 — Beslut 3 clarification: measured unit is process working-set, not per-job

**Date:** 2026-07-13
**Source:** #754 (ADR 0045 Beslut 3 instrumentation — Worker memory trend sampler)
**Decision-maker:** senior-cto-advisor (`docs/reviews/2026-07-13-754-752-perf-telemetry-cto.md`, Q2)

### Context

Beslut 3 words the cap as "512 MiB working-set **per Worker-jobbinstans**". That is not
implementable as written. `Environment.WorkingSet` is a **process** measure. The Worker
runs `WorkerCount = 4` (Hangfire) — up to four jobs can share the same process at once,
and the working set observed is their sum plus the host baseline. There is no honest
in-process attribution of a byte count to a single job instance.
(`GC.GetAllocatedBytesForCurrentThread()` was considered and rejected — it is
thread-scoped and does not survive an `await` hop across the thread pool in async code.)

### Clarification (clarifies Beslut 3, does not change the cap)

The measured unit is **process working-set**, not per-job-instance. The instrument
(`WorkerMemoryTrendService` + `WorkerMemoryTrendSampler` —
`src/Jobbliggaren.Worker/Hosting/` + `src/Jobbliggaren.Application/Common/Telemetry/`)
measures and logs the Worker process's working-set bytes, GC heap bytes, and gen2
collection count, with NO JobId/JobName field — such a field would be fabricated
attribution. Correlation to a specific job run happens at read time in Seq, by time
window, against the sync jobs' own start/complete events (5301/5302 stream, 5401/5402
snapshot) — see `docs/runbooks/performance-measurement.md` §B.

**512 MiB as a process cap is strictly MORE conservative** than a per-job cap would be (a
per-job cap would tolerate 4 × 512 MiB = 2 GiB in-process before alarming). It is also the
reading that actually defends against the failure mode this instrument backstops — an OOM
kills a **process**, not a "job instance". The 512 MiB number itself is UNCHANGED by this
amendment.

### Implementation trail

- `src/Jobbliggaren.Application/Common/Telemetry/IProcessMemoryProbe.cs` (port)
- `src/Jobbliggaren.Application/Common/Telemetry/WorkerMemoryTrendOptions.cs` (tunables)
- `src/Jobbliggaren.Application/Common/Telemetry/WorkerMemoryTrendSampler.cs` (edge-state + gate)
- `src/Jobbliggaren.Infrastructure/Diagnostics/ProcessMemoryProbe.cs` (adapter)
- `src/Jobbliggaren.Worker/Hosting/WorkerMemoryTrendService.cs` (`BackgroundService` + `PeriodicTimer`)
- `docs/runbooks/performance-measurement.md` §B

### References

- `docs/reviews/2026-07-13-754-752-perf-telemetry-cto.md` Q2 (full bind + rejected alternatives)
- ADR 0032 (the streaming/OOM regression class this instrument backstops)

## Amendment 2026-07-20 — Beslut 2/4 mechanism drift: Lighthouse runner and page-weight-budget source

**Date:** 2026-07-20
**Source:** #1007 (merged — Lighthouse-CI green-but-empty fix), follow-up PR (ee4c38b5 — budgets/assertions conflict fix)
**Decision-maker:** N/A — mechanism drift, not a decision change (CLAUDE.md §9.6/§9.7 in-scope-fix). Beslut 2's budget numbers and Beslut 5/6's observe-only gate policy are UNCHANGED.

### Context

Beslut 2 (row "Total page weight") and Beslut 4 (tooling paragraph, "Frontend:") named
`treosh/lighthouse-ci-action` + `budget.json` as the implementing mechanism. Two PRs
today fixed the actual CI job and, in doing so, drifted both references from what the
prose still says:

1. **PR #1007 (merged):** the observe-only `lighthouse` job never collected any data —
   `treosh/lighthouse-ci-action` ran `lhci` from the repo root (`GITHUB_WORKSPACE`),
   which does not inherit the job's working-directory, so it could never find
   `pnpm start` (the `start` script lives in `web/jobbliggaren-web/package.json`, not
   the repo root) → `ERR_PNPM_NO_SCRIPT_OR_SERVER` on every run, masked green by
   `continue-on-error`. Fixed by running `pnpm exec lhci autorun --config=lighthouserc.json`
   as a plain `run:` step (inherits the job's working-directory), with `@lhci/cli`
   pinned as a devDependency.
2. **This follow-up PR:** with collect now working, the assert phase then errored
   `Cannot use both budgets AND assertions` — `@lhci/cli` 0.15.1's `assert.js` rejects
   `assert.budgetsFile` + `assert.assertions` set together, and Lighthouse 12.6.1 core
   has no native `settings.budgets`/`budgetsPath` left to fall back to. Fix:
   `budget.json` retired; its `resourceSizes`/`resourceCounts` moved inline into
   `lighthouserc.json`'s `assert.assertions` as `resource-summary:<type>:size|count`
   entries, using the same KB×1024 conversion `@lhci/utils`'s own
   `budgets-converter.js` applies. The budget values are UNCHANGED: document 30 kB,
   script 350 kB, stylesheet 75 kB, image 200 kB, font 120 kB, total 800 kB;
   third-party ≤10 requests.

### Clarification (clarifies Beslut 2/4 references, does not change the budgets or gate policy)

- The Lighthouse runner is **`@lhci/cli`** (pinned devDependency,
  `web/jobbliggaren-web/package.json`), invoked via `pnpm exec lhci autorun` in a
  `run:` step — **not** `treosh/lighthouse-ci-action` as Beslut 4's tooling paragraph
  still names it.
- **`budget.json` is retired.** `web/jobbliggaren-web/lighthouserc.json` is now the
  single source of truth for both Core Web Vitals assertions and page-weight budgets
  (inline `resource-summary:*` assertions) — Beslut 4's `+ budget.json` mention
  predates this consolidation; Beslut 2's page-weight cell is corrected above to point
  here.
- Beslut 5/6's observe-only Fas 1 posture (own CI job, `continue-on-error`, outside
  `ci.needs`) is UNCHANGED by either fix — this amendment is mechanism drift (which
  tool/file implements the gate), not a decision change (whether/how it gates).

### Implementation trail

- `web/jobbliggaren-web/lighthouserc.json` (inline `resource-summary:*` assertions, single source)
- `.github/workflows/build.yml` (`lighthouse` job — `pnpm exec lhci autorun` run-step, replaces `treosh/lighthouse-ci-action`)
- `web/jobbliggaren-web/package.json` (`@lhci/cli` pinned devDependency)

### References

- #1007 (merged — collect-phase fix)
- Follow-up PR ee4c38b5 (this PR — assert-phase fix, `budget.json` retirement)
- ADR 0045 Beslut 2 (page-weight budget table), Beslut 4 (tooling choice), Beslut 5/6 (gate policy, unchanged)

---

*ADR-index underhålls av docs-keeper (index-uppdatering sker centralt vid session-end — 3-CC-koordinationsregel, ej denna leverans).*

---

## Amendment 2026-07-25 — what the LCP instrument can adjudicate (Beslut 2/5/6)

**Status: amendment. Beslut 2's LCP budget is unchanged at 2500 ms.** This records what the
instrument measuring it can and cannot decide, so a future session does not read a red LCP as a
verdict it was never able to give.

### What was measured

Epic #737's LCP attribution (runbook §F, branch (iii), discharged 2026-07-25 on the CI artifact
#1048 restored) produced, median of 3 per URL:

- **`Load Delay` and `Load Time` are 0 on all eight URLs.** The LCP element is text everywhere;
  no resource sits on the LCP path. Image, font and preload levers are therefore structurally
  inert against LCP — which independently confirms the manual font-preload counterfactual's
  LCP ±0 recorded in §F.
- **TTFB is a uniform 457–460 ms and Render Delay 80–86 % on every URL.** The residual is a
  property of the application, not of individual pages.
- Two URLs the earlier classification separated — `/hjalpcenter` (red) and `/for-utvecklare`
  (green) — landed **1 ms apart** with identical phase profiles and byte-identical client JS.
  The distinction was the instrument's noise, not a finding.
- The only per-page difference exceeding the instrument's own floor was the three `/gast/*`
  mirrors, whose LCP element was a client-only modal (#1052) rather than page content.

### What follows for Beslut 5 and Beslut 6

The instrument's run-to-run swing at the threshold was measured at **≥350 ms** (§F, two runs of
the same commit swapped which URL failed). That is larger than most of the margins involved.

**Alternativ 5 already anticipated this**: shared runners make absolute timing thresholds
inherently flaky, which is why BenchmarkDotNet was rejected for this project. Beslut 5 states
that a flaky perf gate is worse than none, and Beslut 6 requires dedicated hardware plus an
explicit Klas GO before any perf job becomes blocking.

**Consequence, stated so it is not re-litigated:** a red LCP on this runner is a *signal to
attribute*, not a verdict to act on, and it is **not** a condition for closing perf work. Epic
#737 closed on attribution rather than on green, deliberately — holding it open until a number
the instrument cannot adjudicate turns green is the Goodhart failure this ADR names in its own
Kontext.

The byte metrics are unaffected and remain the admissible evidence class: `resource-summary:*`
was byte-identical across repeat runs, and `document:size` is closed 8/8.

### What still stands

- Beslut 2's budgets are unchanged, LCP included.
- The Lighthouse job stays **observe-only** (`continue-on-error`, outside `ci.needs`).
- Flipping it to blocking remains Beslut 6's ratchet: dedicated hardware, a stable distribution,
  and Klas's GO. This amendment does not anticipate that decision — it narrows what may be
  claimed from the instrument in the meantime.

## Amendment 2026-12-25 — measured: the last application day in `/jobb`'s gate (#2279, ADR 0032)

`LastApplicationDayLatencyMeasurement`, observe-only, on a loaded developer machine: 256 194 ads, 47 086 Active, 4 000
of those past their last day. The two sides were timed in turn in one run, 60 calls each.

| `/jobb` | before, p50 / p95 | after, p50 / p95 |
|---|---|---|
| count, no filter | 29 / 43 ms | 38 / 56 ms |
| page and count, no filter | 21 / 29 ms | 30 / 40 ms |
| page and count, closing first | 55 / 65 ms | 63 / 75 ms |
| page and count, one yrkesgrupp | 9 / 12 ms | 9 / 13 ms |
| page and count, `lärare` | 14 / 19 ms | 15 / 17 ms |
| page and count, a word in every ad | 49 / 62 ms | 47 / 55 ms |
| facet counts, yrkesgrupp | 31 / 37 ms | 31 / 37 ms |
| page and count, `-lärare` | 648 / 722 ms | 648 / 705 ms |

The condition costs a list with no filter about 9 ms. In this run the plan is the same before and after, a bitmap heap
scan, with the condition as a filter on rows it already read. That is not always so: `expires_at` is not in the index, so
where Postgres answers an Active-only count with an Index Only Scan, as it did for another read on the same index in
`docs/reviews/2026-10-18-1663-pr2-latency.md`, the count now has to read the heap. The numbers are far inside the budget,
so no index is added. A search of only a minus-word is over class (a)'s 300 ms on this
corpus with and without the condition. In two earlier runs a word in every ad was near 300 ms at p95, also before.
