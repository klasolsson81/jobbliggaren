# ADR 0160 — A public anonymous read of one job ad: one publication predicate, a listed-only DTO, and the same 410 for an ended and an erased ad

**Date:** 2026-10-10
**Status:** Accepted
**Deciders:** Klas Olsson (product owner; the epic directive of 2026-10-10, and his acceptance of the veto in D3, "Ja,
samma 410 (Rek.)") · `senior-cto-advisor`, "the CTO" below (decision-maker under CLAUDE.md §9.2; ruling on forks F1–F12,
report-only; `docs/reviews/2026-10-10-2091-s1-forks-cto.md`, local) · `security-auditor` (pre-implementation read,
report-only, with one GDPR Blocker veto against the CTO's F4;
`docs/reviews/2026-10-10-2091-s1-plan-security-auditor.md`, local)
**Amends:** ADR 0064 and ADR 0106 (the read-path table of D9: one row), each by
a dated amendment at the end of that file. Nothing is rewritten.
**Related:** ADR 0064 (the only anonymous read before this one: the landing aggregate) · ADR 0106 (recruiter erasure,
the neutral 410) · ADR 0087 D8(c) (the company name is shown, the organization number never) · ADR 0043 (taxonomy
behind a port) · ADR 0042 Beslut C (a dedicated rate-limit policy per surface) · ADR 0053 (the job route; S2 will amend
it) · ADR 0154 (every merge goes live) ·
[#2090](https://github.com/klasolsson81/jobbliggaren/issues/2090) (the epic) ·
[#2091](https://github.com/klasolsson81/jobbliggaren/issues/2091) (S1, the issue this ADR ships under) · #2092 (S0, the
brand search result, in parallel) · [#2098](https://github.com/klasolsson81/jobbliggaren/issues/2098) · #841 · #734
**Measured against:** `origin/main` at `6a0cc4a31`, 2026-10-10. D1–D8 describe what the branch `feat/public-job-ad-read`
builds. **D9 is decided and not built.**

> **Provenance.** Written by `adr-keeper` for the driving session, from its brief (CLAUDE.md §9.2, §13). The decision is
> the CTO's ruling as changed by `security-auditor`'s veto, which Klas accepted; the mandatory agents review the
> implementation in the PR. The test and mutation facts in the Implementation section are dated and describe the branch
> before merge.

---

## Context

Epic #2090 (Klas directive, 2026-10-10; a parallel lane, not `mvp`) makes job ads indexable. S1 (#2091) is backend only:
the rule for what is public, a structurally anonymous DTO and one anonymous endpoint. It has no FE, route, robots,
sitemap, migration or list endpoint.

At `6a0cc4a31`, `/api/v1/job-ads` is `.RequireAuthorization()` and no `AllowAnonymous` exists in the Api. The one
anonymous read is ADR 0064's aggregate, `GET /api/v1/landing/stats`. A public read of **one record** is a new class: it
returns text that can name a person (a sole trader as employer, a recruiter in free text), and an erased ad must stay
erased on it.

The endpoint has no external surface until S2: Caddy proxies only `web:3000`, `api` publishes no ports and Next has no
catch-all proxy (`security-auditor` measured). But every merge goes live (ADR 0154), so the decisions below hold from
the first merge, and D9 lists what must hold before S2, whose merge is the go-live of the public page.

Two facts shape the predicate.

- **`JobAd.Source` is user-settable.** `POST /api/v1/job-ads` accepts `Source = "Platsbanken"` and stores an ownerless,
  unscrubbed row with `External == null`. Only `JobAd.Import` writes `External`.
- **The bulk archivers raise no per-ad events** (`ExpireJobAdsJob`, the snapshot-miss tracker), so a deadline has to be
  evaluated when the ad is read.

## Decision

**`GET /api/v1/public/job-ads/{id}` answers one ad from one publication predicate.** A Listed ad is a 200 with a narrow
`PublicJobAdDto`. An ended ad and an erased ad get the identical 410. An ad the public surface never held and an unknown
id get the identical 404.

### D1 — The class and the route

`PublicJobAdsEndpoints` (`Api/Endpoints/`) has its own `MapGroup`, outside the authenticated group. It is anonymous by
omitting `RequireAuthorization`; no fallback policy exists, so the omission is what makes it so. `GetPublicJobAdQuery`
is deliberately not `IAuthenticatedRequest`. The handler projects a narrow row and never materialises `JobAd`, because
`RawPayload` carries the organization number and the text from before the scrub. It is registered `AnyStatus`, with its
reason, in `JobAdLifecycleReadRegistry`.

### D2 — One publication predicate, and its anchor

`JobAdPublication.Classify(JobAdStatus status, DateTimeOffset? expiresAt, JobSource? importedFrom, DateTimeOffset now)`
(`Application/JobAds/Publication/`) returns a `JobAdPublicationState`. It takes primitives rather than a `JobAd`, so the
handler can pass what a narrow projection read. The checks run in this order:

| Condition | State | Public answer |
|---|---|---|
| The ad was not imported from the published source (`importedFrom != JobAdPublication.PublishedSource`), whatever its status | `NotPublic` | 404 |
| `Status` is Erased | `Gone` | 410 |
| `Status` is not Active, or `ExpiresAt < now` | `Ended` | 410 |
| otherwise (Active, `ExpiresAt` null or `>= now`) | `Listed` | 200 |

- **The anchor is the import provenance, never `JobAd.Source`.** An ad is publishable only if
  `External?.Source == JobSource.Platsbanken`: one equality, held as `JobAdPublication.PublishedSource`. Each source
  needs its own licence reading (D8), so widening it is an amendment to this ADR. A manual row has no owner, no Tier A
  scrub (ADR 0106) and no CC0 basis; publishing it would be hosting user content, which is a different kind of
  processing.
- **The boundary is the archiver's.** `ExpireJobAdsJob` archives `ExpiresAt < now`, so an ad is Ended iff
  `ExpiresAt < now` and still Listed at the instant `ExpiresAt == now`. The text of the issue and the epic said
  `> now`; it was wrong by one instant and was corrected by comment on #2091 and #2090.
- **Shape: the classifier only, for now.** The SQL form, `IsListed(now)`, is added **in the same type** by the first
  list consumer (the S4 sitemap, the S5 catalogue or S6's related ads), with a test that it agrees with `Classify` in
  every state and a Testcontainers test that it translates. Rejected: a `Specification<JobAd>`, whose base class is
  sealed and would recompile for every `now`, and a SQL expression now, which has no consumer.
- **Other readers keep their own selects.** Search, the landing stats and `ExpireJobAdsJob` change for the signed-in
  product's reasons. `ExpireJobAdsJob` is a write path with its own resurrection pin, and sharing a fragment would need
  a combinator (LinqKit is off BUILD.md §3.1). The agreement between the archiver and the classifier is pinned by a
  test instead (Implementation).
- **A recorded window.** An ad can be Active in signed-in search and Ended publicly until the next `ExpireJobAdsJob` run
  (03:45 daily). S2's overlay fork owns that gap, so no issue is filed.

### D3 — The answers, and why an ended ad and an erased ad are one 410

- **Listed:** 200, `PublicJobAdDto`.
- **Ended and Gone: the identical 410.** `JobAdErrors.Gone` (`JobAd.Gone`, "Annonsen är inte längre tillgänglig."), the
  same headers, and no identity of the ad.
- **NotPublic and an unknown id: the identical 404** (`JobAdErrors.NotFound`), Erased or not. The public surface never
  held such a row, a 410 would claim it once existed there, and one answer for both misses gives no existence oracle.
- **A backend failure is a 5xx**, never a 404 or a 410.
- **`Application/JobAds/JobAdErrors.cs`:** `GetJobAdQueryHandler`,
  `GetJobAdMatchDetailQueryHandler`, `CreateApplicationFromJobAdCommandHandler` and the new handler read from it. An integration test compares the public 410 with the signed-in detail's 410 for the
  same erased ad.

*Why the same 410 (the veto).* The CTO's first ruling (F4) was a 200 for an ended ad, with its title, company and dates.
`security-auditor` vetoed it as a GDPR Blocker (Art. 5(1)(a), (c) and (e); Art. 12(2); Art. 17), for two reasons.

1. **Erased is reached only through `EraseRecruiterAdsCommand`, which is an Art. 17 request.** A public 410 beside a
   public 200-Ended would tell any reader that someone asked for this ad to be erased. The listed DTO carries `Url`, and
   so Arbetsförmedlingen's ad id; a crawler that saw the ad while it was Listed keeps the join between our uuid and that
   id. Against Arbetsförmedlingen's open Historiska annonser dataset, at the scale search engines work at, that becomes a
   passive and permanent list of erased ads. It is the very signal ADR 0106 kept out of the 410 body: the erasure would
   broadcast the fact it exists to protect. The status code carries the same bit as a body would.
2. **A tombstone would keep a name public for as long as the row lives.** Archived rows are never hard-deleted
   (`RetainPlatsbankenJobAdsJob` and `ExpireJobAdsJob` only archive), so a tombstone with `Title` and `Company.Name`
   publishes a sole trader's personal name indefinitely.

On the signed-in surface the difference was accepted by ADR 0106, because only signed-in users can see it (and
registration is closed, #734). A public, crawlable surface changes who the audience is. **Klas accepted
the veto on 2026-10-10:** "Ja, samma 410 (Rek.)". The product consequence is his: a shared link to an ended ad shows
only the neutral 410 text in public, with no title and no company. Signed-in users still see the ended ad, and ADR
0106's acceptance for the signed-in surface is not reopened.

*A measured limitation, not a claim that the two are indistinguishable.* During an erased ad's remaining time to its
`ExpiresAt`, an observer who actively compares with Arbetsförmedlingens live API can see 410 here and the ad live there.
That follows from holding a copy and erasing it on request. This ADR records the limitation; it is not an acceptance
under CLAUDE.md §9.6 (3) and withdraws no finding.

### D4 — The PII boundary

`PublicJobAdDto(Id, Title, CompanyName, Description, Url, PublishedAt, ExpiresAt, MunicipalityConceptId, RegionConceptId,
OccupationGroupConceptId, EmploymentTypeConceptId, WorktimeExtentConceptId)`. `PublicJobAdDtoContractTests` pins the exact
member set, and an integration test pins the member set of the JSON on the wire.

- **Never carried:** user state, match data, the `Contacts` block, `OrganizationNumber`, `RawPayload`, `ExtractedTerms`.
- **Left out on purpose:** `Remote` (its fail-safe `false` is not a fact, and no TELECOMMUTE may be invented),
  `SsykConceptId` (no phase-1 consumer), `Source` (a constant under D2) and `CreatedAt` (it would read as a `lastmod`,
  and there is no trustworthy one).
- **The company name is shown, the organization number never** (ADR 0087 D8(c)). `IsPersonnummerShaped` is a declared
  non-primary heuristic, and ADR 0087 D8 refused to reshape or exclude a value on it; this ADR does not reopen that.
- **`Description` is the stored, Tier A-scrubbed plain text as it is.** A public-only redaction at read time would be a
  second normaliser on one read path, and ADR 0106 D4 puts the scrub in the aggregate.
- **`Url` is public:** http(s) only, the Arbetsförmedlingen ad page. It is what makes the scrub marker's "se annonsen hos
  Arbetsförmedlingen" honest.
- **No log line on the new path carries `Title`, `Company` or `Description`.**

Two residuals, stated and not closed here.

- **Recruiter names in free text.** ADR 0106 (Amendment 2026-07-13, A1) measured that about 22 % of ads carry the contact
  only in the free text. D5 of that ADR refused name NER and ADR 0071 forbids an LLM, so the remedy is whole-ad Tier B
  erasure.
- **A personnummer in the title or the description.** A sole trader's organization number is their personnummer (#841)
  and can be written in the text. The Tier A phone pattern anchors only on `0` or `+46`, and no personnummer pass runs at
  import. The signed-in detail shows the text as stored, so the gap is in delivered code; how many stored ads
  carry one is not measured. This is defect #2098, and an S2 precondition (D9).

### D5 — The rate limit

`PublicJobAdReadPolicy` (`"public-job-ad-read"`) is a TokenBucket partitioned **per client IP**, derived the same way as
`LandingPublicRead`'s partition: 60 per 60 s in 6 segments (`RateLimitingOptions.PublicJobAdRead`, `IOptions`),
`QueueLimit` 0, and a 429 with `Retry-After`. The partition is never copied from a per-user policy: those give an
anonymous caller `NoLimiter`, which would leave the endpoint unlimited. `ListReadPolicy` (anonymous means unlimited)
and `LandingPublicReadPolicy` (another surface's budget, ADR 0064 Beslut (b)) are not reused. `security-auditor`
approved the numbers; they are raised later from measured crawl rates, not guessed.

- **It protects availability, not confidentiality.** Ids are random GUIDs, but the corpus becomes enumerable through
  S4's sitemap, by design.
- **The client IP is real only when the caller relays Caddy's single trusted `X-Forwarded-For`** (Next's
  `forwardedHeaders()`; `KnownNetworks` is the internal web-api subnet). A call without it shares the web container's one
  bucket. Accepted for S1, which has no external surface.
- **If an AAAA record is ever added for the apex** (none was measured on 2026-10-10), IPv6 must be partitioned per /64.
- **The test factory raises the policy to 10 000**, like the other IP policies.

### D6 — Cache: `no-store`

Every answer under the prefix (200, 400, 404, 410, 429) carries `Cache-Control: no-store`. It is set in the existing
path-prefix `OnStarting` block of `Program.cs`, so refusals the framework writes carry it too. The erasure rule is
absolute: any `max-age` is a window in which a stale answer can still say Listed. The API is the authoritative answer to
"now". Whether the HTML page is cached is S2's decision, under the same rule. The prefix does not reach
`/api/v1/landing`, so ADR 0064's `public, max-age=30` stands.

### D7 — Labels are concept ids

The five dimensions leave as concept ids (ADR 0043), and S1 injects no `ITaxonomyReadModel`. S3 decides per dimension
whether a value is coded or named (#1537).

### D8 — The licence, read from primary sources on 2026-10-10

- **Sveriges dataportal**, the dataset "Platsannonser" (Arbetsförmedlingen),
  https://www.dataportal.se/datasets/180_11042. Its DCAT metadata,
  https://admin.dataportal.se/store/180/metadata/11042, carries
  `dcterms:license <http://creativecommons.org/publicdomain/zero/1.0/>` (CC0 1.0) and access rights PUBLIC, and the Job
  Search API (https://jobsearch.api.jobtechdev.se/#distributionJobsearch) is one of the dataset's distributions.
- **Arbetsförmedlingen's own catalogue page**, https://data.arbetsformedlingen.se/dataset/job-ads/, states "Licens:
  Creative Commons CC0" on each of its distributions, Job Search API included.
- **Its advertiser terms** (valid from 2025-12-01),
  https://arbetsformedlingen.se/for-arbetsgivare/rekrytera/annonsera-i-platsbanken/for-over-annonser-till-platsbanken/connect-your-recruitment-tool-to-platsbanken/advertising-conditions,
  tell advertisers that personal data in a published ad may appear with other actors that fetch and show ads through the
  agency's open interface ("hämta och visa upp annonser via Arbetsförmedlingens öppna standardiserade gränssnitt"), and
  require the publisher to have the contact persons' consent.

CC0 waives copyright and database rights. It does not discharge GDPR: the personal data in an ad stays personal data,
and D4 and D9 are what this ADR does about it. `jobtechdev.se` itself did not resolve from the session; the dataportal
metadata is the primary record.

### D9 — What must hold before S2 merges

S2 is the public job page, and its merge is its go-live (ADR 0154). Each of these is a precondition of that merge.

1. **#2098 is merged, its re-scrub backfill has been run on the box, and the result is measured:** a count of
   personnummer-shaped tokens in the title and the description of listed ads, counts only (CLAUDE.md §9.2 (a)). A merge
   is not a run. A sole trader's personnummer on a public, indexed page does not meet dataskyddslagen 3 kap. 10 § and is
   Blocker-class for S2.
2. **The disclosure is amended**, in the existing texts and with no new notice: the recruiter notice's stated purpose,
   the processing-register row ("visning … i Jobbliggaren-katalog"), the legitimate-interest assessment, which must weigh
   that recruiter names in free text become findable through a search engine, and the Art. 6(4) compatibility reasoning.
   Until then the notice says the purpose is the user's own follow-up, and S2's go-live would make it false (Art.
   5(1)(a), 12(1)).
3. **The recruiter-erasure runbook gains an Art. 17(2) step:** reasonable steps towards search engines for the erased ad's
   public URL, since the data has then been made public by us.
4. **S2 renders the public read per request with `forwardedHeaders()`,** never ISR or static rendering for this fetch,
   with one API call per render, and tests both.
5. **An API 429 becomes a page 503 with `Retry-After`, and an API failure a 5xx.** Never a 404 or a 410.
6. **The description is rendered as plain text, never as HTML.** Rendering it as HTML would be an XSS Blocker.
7. **An ended ad gets the same 410 page as an erased ad** (D3). The epic's wording for S2 (a truthful `noindex` page for
   an ended ad) predates the veto.

## Alternatives considered

- **A 200 tombstone with title and company for an ended ad (the CTO's F4).** Rejected by the veto (D3).
- **Reuse `GetJobAdQuery` and `JobAdDetailDto` anonymously.** Rejected: they carry the recruiter contact block and user
  state.
- **Anchor on `Source == Platsbanken`.** Rejected: `Source` is user-settable (D2).
- **Publish manual ads as well.** Rejected: no owner, no scrub, no CC0 basis (D2).
- **Reuse `ListReadPolicy` or `LandingPublicReadPolicy`.** Rejected: the first is unlimited for anonymous callers, the
  second is another surface's budget (D5).
- **A public `max-age`.** Rejected: the erasure window (D6).
- **Resolve taxonomy labels now.** Rejected: no consumer in S1 or S2 (D7).
- **Ship the SQL predicate now.** Rejected: no consumer (D2).
- **A `Specification<JobAd>`.** Rejected: the base class is sealed and would recompile per `now` (D2).

## Consequences

### Positive

- One definition of "public" for the endpoint and every later surface (the page, `JobPosting`, the sitemap, the
  catalogue), which is the epic's condition on F1.
- The public body cannot carry what it must not: the DTO is a pinned member set, and `Contacts`, the organization number
  and `RawPayload` never leave the handler's projection.
- An erasure is not broadcast by a status code or a body. An ended ad and an erased ad are one answer.
- No migration, dependency or new recipient of personal data in S1.

### Negative and risks

- **The recorded window** between signed-in search and the public read stays open until S2's overlay fork resolves it
  (D2).
- **A shared link to an ended ad loses its title in public** (D3, Klas's acceptance).
- **The 410-versus-live comparison** during an erased ad's remaining deadline window (D3).
- **Two residuals reach the public page in S2:** recruiter names in free text, with whole-ad erasure as the only remedy,
  and a personnummer in the text until #2098 is run (D4, D9).
- **The predicate has other copies that stay.** Search, the landing stats and `ExpireJobAdsJob` keep their own selects
  (D2). The drift is bounded by the deadline-agreement test and by the first SQL consumer's duty to add `IsListed(now)`
  here with its agreement test.
- **Without a relayed `X-Forwarded-For` every caller shares one bucket** (D5).
- **The licence reading is dated.** `jobtechdev.se` did not resolve from the session, so the dataportal metadata is the
  primary record (D8).

## Implementation

Ships under #2091 in one PR, with this ADR and the two amendments (CLAUDE.md §1.5). It adds no migration, dependency, FE,
route, robots or sitemap change.

- `Application/JobAds/Publication/{JobAdPublication,JobAdPublicationState}.cs` ·
  `Application/JobAds/JobAdErrors.cs` ·
  `Application/JobAds/Queries/GetPublicJobAd/{GetPublicJobAdQuery,GetPublicJobAdQueryHandler,GetPublicJobAdQueryValidator,PublicJobAdDto}.cs`
- `Api/Endpoints/PublicJobAdsEndpoints.cs` · `Api/Program.cs` (the map and the `no-store` prefix) ·
  `Api/RateLimiting/{RateLimitingExtensions,RateLimitingOptions}.cs`
- `JobAdLifecycleReadRegistry` (`AnyStatus`, with its reason). The three existing handlers read their 410 from
  `JobAdErrors`.

*Validation, 2026-10-10, before merge.* Unit tests for the classifier (a frozen clock; the deadline at `now`, one tick
before and one after; every status; a never-imported row in every status), the handler, the validator and the DTO member
pin. Testcontainers tests: a 200 with the exact wire members; an archived, a past-deadline and an erased ad answering one
identical 410; an API-created `Source = "Platsbanken"` row and an unknown id answering one identical 404; `no-store` on
200, 400, 404, 410 and 429; the signed-in group still 401 anonymously; the public and the signed-in 410 agreeing; the
deadline agreeing with `ExpireJobAdsJob` at the instant and one microsecond after (whole-microsecond values, because
`timestamptz` resolves to the microsecond); the rate-limit wiring and a burst to 429.
*Mutation-checked, 2026-10-10:* `<` to `<=` kills the at-instant test; dropping the provenance anchor kills six NotPublic
tests; removing the `/api/v1/public` prefix kills four `no-store` tests.

## References

- Code: `src/Jobbliggaren.Application/JobAds/` (`Publication/`, `JobAdErrors.cs`, `Queries/GetPublicJobAd/`) ·
  `src/Jobbliggaren.Api/Endpoints/PublicJobAdsEndpoints.cs` · `src/Jobbliggaren.Api/RateLimiting/` ·
  `tests/Jobbliggaren.Architecture.Tests/JobAdLifecycleReadRegistry.cs`
- `docs/reviews/2026-10-10-2091-s1-forks-cto.md` · `docs/reviews/2026-10-10-2091-s1-plan-security-auditor.md` (both
  local) · `docs/runbooks/recruiter-pii-erasure.md`
- ADR 0064 (Amendment 2026-10-10), 0106 (Amendment 2026-10-10), 0087, 0071, 0053, 0043, 0042, 0154
- Epic #2090 · #2091 · #2092 · #2098 · #841 · #734 · #1537
- The licence sources are listed in D8.

## Amendment 2026-10-11 (#2090 S2) — D9 is carried out by ADR 0165 and ADR 0166; the backfill clause of D9.1 is waived; D9.4 is read with the edge probe; D2's recorded window is closed

D1–D9 stand and nothing above is rewritten. This amendment records four things the S2 PR settles.

**1. D9 is carried out in these places.**

- D9.4 to D9.7 (a per-request render with `forwardedHeaders()`, an API 429 as a page 503 with `Retry-After`, a failure as a 5xx,
  the description as plain text, and an ended ad on the same 410 page as an erased one) are decided and built in
  **ADR 0165** (D2, D3, D4).
- D9.2 (the disclosure, the legitimate-interest assessment, the Art. 6(4) reasoning, the register row) is in **ADR 0166**, the
  revised `recruiterNotice` (sv, en) and the privacy-policy paragraph, all in the S2 PR. **D9.2 is met when ADR 0166 reads
  Accepted.** It is written as Proposed: its conclusion is for Klas to approve as controller and for `security-auditor` to sign.
- D9.3 (the Art. 17(2) step) is `docs/runbooks/recruiter-pii-erasure.md` §2.4a, in the S2 PR.

**2. D9.1: Klas waived the backfill clause on 2026-10-11** (comment on #2090). The measured scope was one ad of 41 539 (#2098),
and that number is already public on Platsbanken. The release carrying #2120 is live on the box (the api and worker image
digests equal `sha-8bc108d`, 2026-10-11), so a listed ad is masked at its next nightly sync, and the de-listed tail is not
backfilled. **The measurement stays, and it is not waived:** S2-P3 is two counts over listed ads, in the title, the description
and `company_name`, one a superset over the forms #2098 and #2123 name and one validated by date and check digit, taken after
the first nightly sync since #2120. The gate is the validated count: 0. This replaces D9.1's "count of personnummer-shaped
tokens in the title and the description" as the form of the measurement. Its definition and its status are in ADR 0166 D11.

**3. D9.4 is read together with the edge probe.** "One API call per render" holds for the render: `getPublicJobAd` is wrapped
in `cache()`, so `generateMetadata` and the page share one call. The proxy makes one more call, a probe, before the render,
because the status has to be known before the first byte and a Server Component can not set a 410 or a 503 with `Retry-After`.
A 200 view therefore costs two reads, and a 404, 410 or 503 one, against D5's 60 per 60 s per IP. The client address is relayed
on both calls, which is the relay D5 said was needed. This is accepted for phase 1, and S4 measures again (ADR 0165 D3).

**4. D2's recorded window is closed as accepted.** An ad can be Active in signed-in search and Ended publicly until
`ExpireJobAdsJob` runs. S2's overlay fork is decided: there is no personal overlay, and a signed-in person gets the unchanged
`(app)` page (ADR 0165 D7).

ADR 0160 remains **Accepted**.

## Amendment 2026-10-17 (#2090 S3, ADR 0171) — D4's member set grows from 12 to 14; D7 is resolved per dimension

D1–D9 stand and nothing above is rewritten. This amendment records two things the S3 PR settles; the reasoning is in ADR 0171 (D1).

**1. D4's member set grows from 12 to 14.** `PublicJobAdDto` gains `MunicipalityName` and `RegionName`, both nullable; the concept ids stay. The names are
register data (proper nouns), not personal data. `PublicJobAdDtoContractTests` and the wire pin in `PublicJobAdEndpointTests` are updated to the 14-member set. D4's
"never carried" and "left out on purpose" lists are unchanged.

**2. D7 is resolved, per dimension.** Kommun and län are named by `GetPublicJobAdQueryHandler` through `ITaxonomyReadModel`, in one `ResolveLabelsAsync` call made only
after the second `Classify` returns Listed (never for a 410 or a 404). Employment type and worktime extent stay coded and are named by the frontend catalogue
`coded-taxonomy.ts` (#1537). Occupation group is not resolved; it belongs to S6.

ADR 0160 remains **Accepted**.

## Amendment 2026-10-18 (#2090 S4, ADR 0174) — D2: `IsListed` ships; D5: the list endpoint has its own policy; D6: narrowed for the list answer only

D1–D9 and the earlier amendments stand and nothing above is rewritten. This amendment records three things the S4 PR settles; the reasoning is in ADR 0174.

**1. D2: the SQL form is delivered.** `JobAdPublication.IsListed(DateTimeOffset now)` is added in the same type as `Classify`, by its first list consumer, the job sitemap (ADR 0174 D1):
`External != null && External.Source == PublishedSource && Status == Active && (ExpiresAt == null || ExpiresAt >= now)`. D2's two tests exist. The agreement test is
`JobAdPublicationIsListedAgreementTests` (Application.UnitTests); it builds each reachable state through a production path and declares the cells that no path in `src/` produces as
unreachable, asserting only that both forms exclude them (AGENTS.md §5, Tests). The Testcontainers test is `ListedJobAdSnapshotSamplerTests` (Api.IntegrationTests); it runs the real
sampler against Postgres, at the deadline instant and one microsecond either side.

**2. D5: the list endpoint has its own policy, and the page's numbers are unchanged.** `GET /api/v1/public/job-ads/listed-ids` is on `public-job-ad-listed-ids` (6 per 60 s per client IP),
and not on `public-job-ad-read`. The page's budget stays 60 per 60 s per IP. D5's "raised later from measured crawl rates" is carried out by ADR 0174 D5: a dated baseline before the
merge, two readings after, and the rule for when a raise is warranted. D5's remark that the corpus "becomes enumerable through S4's sitemap, by design" is now true, and the ADR 0166
amendment of the same date weighs it.

**3. D6: narrowed for the list answer only.** D6 governs the answer about one ad, and that stays per request, with the API authoritative for "now". The list of listed ads is answered from
a snapshot that the API itself refuses to serve once it is older than 15 minutes, and every answer is still `no-store`. For that endpoint only, "now" is "now within 15 minutes". The
snapshot's age is the only window, and it is bounded (ADR 0174 D1). The `no-store` prefix block is unchanged, and the new route sits under it.

ADR 0160 remains **Accepted**.

## Amendment 2026-10-18 (#2090 S5, ADR 0176) — D2: `IsListed` gains a second consumer; D4: a second pinned public DTO; D5: a third policy; D6: order and count are list answers at most 15 minutes old, content is per request

D1–D9 and the earlier amendments stand and nothing above is rewritten. This amendment records four things the S5 PR settles; the reasoning is in ADR 0176.

**1. D2: `IsListed` gains a second consumer.** The first consumer is the listed-ad snapshot's sampler, which decides membership for the job sitemap (ADR 0174 D1). The second is the public
catalogue's content read, which composes `JobAdPublication.IsListed(now)` over a typed-id set at request time (ADR 0176 D4). Neither holds a copy of the predicate; a hand-written SQL copy of it
would fire ADR 0166 D10 trigger 11. The agreement test and the Testcontainers test of the amendment above stand, and the catalogue's own Testcontainers test (ADR 0176, measurement M4) runs the
composed form against Postgres.

**2. D4: a second pinned public DTO, with six members.** `PublicJobAdSummaryDto(Id, Title, CompanyName, MunicipalityName, RegionName, PublishedAt)` is the catalogue's row (ADR 0176 D5).
`PublicJobAdSummaryDtoContractTests` pins the exact member set, a wire test pins the JSON keys, and the web's strict row schema is held equal to it by `PublicJobAdCatalogueBoundaryTests`. D4's
"never carried" and "left out on purpose" lists hold for it, and it adds that a row carries no `Description` or excerpt, no `Url`, no `ExpiresAt` and no concept id. `PublicJobAdDto` and its 14
members are unchanged.

**3. D5: a third policy.** `GET /api/v1/public/job-ads/catalogue` is on `public-job-ad-catalogue` (`RateLimitingOptions.PublicJobAdCatalogue`): a TokenBucket per client IP, 60 per 60 s in 6
segments, `QueueLimit` 0, approved by `security-auditor` on 2026-10-18. It is its own policy and shares neither `public-job-ad-read` nor `public-job-ad-listed-ids`; the page's budget is
unchanged. D5's remark that the corpus becomes enumerable through the sitemap, by design, is now also true for title and employer, and the ADR 0166 amendment of the same date weighs it.

**4. D6: order and count are list answers at most 15 minutes old; content is per request.** The amendment above narrowed D6 for the list answer. The catalogue splits its answer. Membership,
order and count come from the same snapshot, which the API refuses to serve once it is older than 15 minutes (ADR 0174 D1). Each row's content is read per request through `IsListed(now)`, with
the API authoritative for "now", so an ad erased after the sample is absent from its page at once while the count may still include it until the next tick. Every answer is `no-store`, and the
new route sits under the existing prefix block.

ADR 0160 remains **Accepted**.

## Amendment 2026-10-23 (#2090 S6a, #2203) — D4's member set grows from 14 to 15; D7 is resolved for the occupation group

D1–D9 and the earlier amendments stand and nothing above is rewritten. This amendment records what the S6a PR settles. senior-cto-advisor's ruling of 2026-10-23 (F3) is the
reasoning, and ADR 0171's amendment of the same date records the page side.

**1. D4's member set grows from 14 to 15.** `PublicJobAdDto` gains `OccupationGroupName`, nullable, beside `OccupationGroupConceptId`, which stays. Like the kommun and län names it
is register data, not personal data. `PublicJobAdDtoContractTests` and the wire pin in `PublicJobAdEndpointTests` are updated to the 15-member set, and the wire test carries a real
snapshot name. D4's "never carried" and "left out on purpose" lists are unchanged.

**2. D7 is resolved for the occupation group.** The S3 amendment's "Occupation group is not resolved; it belongs to S6" is settled. `GetPublicJobAdQueryHandler` sends the group id in
the same single `ResolveLabelsAsync` call as kommun and län, still only after the second `Classify` returns Listed. A null id is never sent, and an id the snapshot does not know gives a
null name. The shared helper is renamed from `PublicPlaceNames` to `PublicTaxonomyNames` (behaviour unchanged). The name is shown on the page only. It never feeds the `JobPosting`
block, where `occupationalCategory` stays "never emitted" (ADR 0171 D4).

ADR 0160 remains **Accepted**.

## Amendment 2026-10-23 (#2090 S6b, ADR 0182) — D2: `IsListed` gains a third and fourth composed read; D5: a fourth policy

D1–D9 and the earlier amendments stand and nothing above is rewritten. This amendment records what the S6b PR settles; the reasoning is in ADR 0182.

**1. D2: the related section reads through the one predicate, twice.** D2 named "S6's related ads" as a list consumer. `GetRelatedPublicJobAdsQueryHandler` composes
`JobAdPublication.IsListed(now)` in its anchor read, so an anchor that is not listed reads no row and every such anchor answers the same 404, and again in its candidates read, so every
related row is read and classified per request. Neither read holds a copy of the predicate; a hand-written copy would fire ADR 0166 D10 trigger 16. The agreement test stands, and
`RelatedPublicJobAdsReadTests` runs both composed reads against Postgres. `JobAdPublication`'s docblock names the related section among its consumers.

**2. D5: a fourth policy.** `GET /api/v1/public/job-ads/{id}/related` is on `public-job-ad-related` (`RateLimitingOptions.PublicJobAdRelated`): a TokenBucket per client IP, 60 per 60 s
in 6 segments, `QueueLimit` 0, approved by `security-auditor` on 2026-10-23. It is its own policy and shares none of the other three; the page's budget is unchanged. A 200 view spends
two tokens of the page's bucket and one of this one, so the page's binds first.

`PublicJobAdDto` and its 15 members are unchanged, and the related rows are `PublicJobAdSummaryDto` (the S5 amendment's item 2).

ADR 0160 remains **Accepted**.

## Amendment 2026-10-25 (#2214 PR 1b, ADR 0183) — D4's member set grows from 15 to 16: the employer's application page, through one gate

D1–D9 and the earlier amendments stand and nothing above is rewritten. The legal outcome has one home, ADR 0166's amendment of the same date; this records what the PR settles in D4.

**1. D4's member set grows from 15 to 16.** `PublicJobAdDto` gains `ApplicationUrl`, nullable, after `Url`. `PublicJobAdDtoContractTests` and the wire pin in `PublicJobAdEndpointTests` are updated to the 16-member set, and the wire test reads an admitted link on the wire and a gated one as present and null. D4's "never carried" and "left out on purpose" lists are unchanged.

**2. Only through the gate.** `GetPublicJobAdQueryHandler` projects the link in the content read alone and sets the member from `PublicApplicationLink.Admit`, after the second `Classify` has returned Listed. `Admit` is internal to Application (ADR 0166 D10 trigger 19).

**3. Why the gate is not the public-only redaction D4 refuses.** D4 says a public-only redaction at read time would be a second normaliser on one read path. The gate is not one:
- it never rewrites the value: it gives the stored string whole, or null;
- it reuses the one recogniser, Tier A's (`RecruiterContactRedactor`), and the write rule (`ApplicationUrl.FromSource`, run again), so no second rule exists;
- the aggregate cannot be its home, because the signed-in detail shows the contact block (ADR 0106) and keeps every link `FromSource` stores, so a scrub in the aggregate would take the link from signed-in users too. `ApplicationUrl` declines the phone detector at import for the same reason.

No log line carries the link.

ADR 0160 remains **Accepted**.

## Amendment 2026-12-25 (#2484, ADR 0213) — D4's member set grows from 16 to 17: the ad's own requirements and merits, as quotes, through one gate

D1–D9 and the earlier amendments stand and nothing above is rewritten. The decision and its measurements are in ADR 0213; this records what the PR settles in D4.

**1. D4's member set grows from 16 to 17.** `PublicJobAdDto` gains `RequirementQuotes`, nullable, last: two lists of strings, `Required` and `Merits`, and null when there is nothing to show. `PublicJobAdDtoContractTests` and the wire pin in `PublicJobAdEndpointTests` are updated to the 17-member set, and both pin the nested member to exactly the two lists. D4's "never carried" and "left out on purpose" lists are unchanged.

**2. Why this is not the extracted terms D4 never carries.** `ExtractedTerms` are taxonomy labels the matching reader assigns to an ad: our words, derived, stored on the row. A quote is a piece of `Description`, which the DTO already carries, found by another reader (`JobAdRequirementReader`), computed per request and stored nowhere. The member adds no value the same answer does not already hold.

**3. Why the gate is not the public-only redaction D4 refuses.** D4 says a public-only redaction at read time would be a second normaliser on one read path. `PublicRequirementQuotes` is not one, for the reasons the 2026-10-25 amendment gives for `PublicApplicationLink`:
- it never rewrites a value: a quote is given whole, character for character as it stands in `Description`, or it is left out;
- it reuses the import's two recognisers (`RecruiterContactRedactor`, `PersonnummerScanner`) and adds no rule of its own beyond recognising what the import's scrub left behind, its marker and the asterisks of a masked identity number;
- `Description` itself is served exactly as before.

**4. Only through the gate, only on the 200.** `GetPublicJobAdQueryHandler` asks the gate after the second `Classify` has returned Listed, with the description and the occupation group of the row it serves. The gate answers null for the three groups in `OccupationGroupsWithoutPublicFilter` and for an ad with no group. A fault in reading the quotes gives null and a log line with the ad's id and the kind of fault; no log line carries a quote. `JobAdPublicSurfaceGuardTests` pins that the handler reaches the reader through the gate alone.

**5. The ADR 0166 D10 reading.** `security-auditor` read the plan on 2026-12-24: no trigger fires, because every value comes from the read the page already makes and the page states nothing that `Description` does not; ADR 0166 is not amended and no DPIA addendum is written. Her conditions V1–V7, the residual risk and Klas's answer are in ADR 0213 D8. Putting the quotes into the `JobPosting` block would fire trigger 7 and is not done (ADR 0171 D4 is unchanged).

ADR 0160 remains **Accepted**.
