# Recruiter PII erasure (GDPR Art. 17) — operational procedure

> What a human does on the day a recruiter asks us to erase her contact details
> from an ad we imported from Platsbanken.
> Contract: **ADR 0106** (two-tier). Issue: **#842**.

**Last updated:** 2026-07-26 (#845 — status truth-sync; both tiers shipped)
**Applies to:** the state of the system **today** — both tiers shipped, `269a4603` (Tier B,
2026-07-15) and `daa4b51d` (Tier A, 2026-07-17).

---

## 0. STATUS — read this before anything else

**There is a working erasure path. It removes the whole ad record and blocks
its re-import.** It is the first time in this product's life that a confirmation
sent under Art. 12(3) is a true statement.

**Both tiers have now shipped:**

| | State |
|---|---|
| **Tier B — erasure on request (Art. 17)** | ✅ **SHIPPED 2026-07-15** (`269a4603`). `POST /api/v1/admin/job-ads/redact-recruiter-pii`. §2 is the procedure. |
| **Tier A — not storing the contact at all (Art. 25)** | ✅ **SHIPPED 2026-07-17** (`daa4b51d`), with the corpus backfill. Email and phone spans are stripped from the ad body at ingest, as a `JobAd` aggregate invariant, on every write. |
| **Launch gate** | **Owned solely by ADR 0106** — its status is not restated here. See ADR 0032 Amendment 2026-07-26 §C6. |

**What Tier A still does not reach**, because an operator will be asked: recruiter
**names** (there is no NER — ADR 0106 D5), textually obfuscated forms such as
`anna(at)acme.se`, and contacts embedded in images. Tier B is the remedy for
those, and it is request-driven — which is why §2 below still matters.

### Why BOTH tiers were required (historical, 2026-07-13)

*(Status corrected 2026-07-26, #845. The section below was written when Tier A was
unshipped and the gate was closed on that ground. It is kept because it is the
reasoning, not the status — both tiers have since shipped.)*

An Art. 17 endpoint answers the people who **ask**. Art. 25(2) is about the
~37 000 recruiters who will **never know we exist and will never ask**, and
whose addresses sat in `job_ads.description` in plaintext, inside a GIN-backed
`search_vector` that **any logged-in user can reverse-query**. Tier B does not
touch that population, and **an Art. 17 endpoint does not discharge an Art. 25
duty.** Shipping to production with the ingest scrub un-shipped would have been
the same category of claim this issue exists to stop making.

*(This corrected the CTO re-bind, which carried STOPP-6 over verbatim while
reordering the PRs, and so read as though Tier B alone lifted the gate. It did
not. Amended by the security-auditor's B2, 2026-07-13.)*

### The history, kept because it is the reason for every rule below

The mechanism this replaces **erased nothing, on every request, always**, and
reported success. It probed `raw_payload` for
`{"employer":{"contact_email": …}}` — a key the wire POCO cannot emit and the
ingest sanitizer's default-deny allowlist drops. **Measured: 0 of 93 469
ingested ads carried it.** `rowsAffected = 0` was its only possible outcome, and
the old version of this runbook told the operator that 0 "är OK" and then told
him to *"bekräfta att radering är genomförd."* **That confirmation was never
true. Not once.**

The audit log shows the endpoint was called **0 times**, so no data subject ever
received that false confirmation. That is luck, not design.

---

## 1. If a request arrives

1. **Verify identity first.** The requester must demonstrate control of the
   address or number in question (a request from the same address, or a written
   request). A name-only request needs a different, controller-level judgement —
   escalate. **An organisationsnummer/personnummer request is served** (CTO
   ruling 2026-07-14, `docs/reviews/2026-07-14-842-pr2-employer-list-cto.md`):
   an enskild firma's org.nr IS the owner's personnummer, Art. 4(1) counts
   identification numbers as personal data, and Art. 12(2) forbids refusing the
   one exact key she has. Identity for an org.nr request means demonstrating she
   is the registered holder (Bolagsverket extract or equivalent) — escalate to
   Klas if unclear.
2. **Record the request and the date it was received.** Art. 12(3) starts a
   **one-month clock** for informing the data subject of the action taken — or of
   the reasons for taking none, plus her right to lodge a complaint with IMY and
   to seek a judicial remedy.
3. **Do not put the requester's email, phone number or name into the repo, into a
   commit message, into a log line, or into an issue.** This repo is public
   (ADR 0072). The identifier lives in the controller's case record. The
   application itself never stores it: the audit row carries an
   **HMAC-SHA256** of it, never the value.
4. **Klas signs off before the destructive call.**

---

## 2. The procedure

Admin session required. The route is `POST /api/v1/admin/job-ads/redact-recruiter-pii`.

### 2.1 Dry run — always first, and the API enforces it

```jsonc
// POST /api/v1/admin/job-ads/redact-recruiter-pii
{
  "identifier": "<email, phone number, OR name>",
  "dryRun": true,
  "confirmedJobAdIds": null
}
```

**One free-text identifier. There is no type discriminator, and that is
deliberate** — TD-75's premise ("email är primär rekryterar-identifier") was not
stale, it was **falsified**: the email is never a structured key in storage, so
a textual identifier is matched over free text either way. **TD-75 is closed as
void.** Run the dry run once per identifier you hold: her address, her number,
her name — **and, for an enskild firma, her organisationsnummer**.

**An org.nr-shaped identifier is compared against every WRITTEN form of itself**
(`OrganizationNumber.WrittenForms`, the inverse of `TryFromWrittenForm`): `5560125790`,
`556012-5790` and the century-prefixed personnummer forms are all searched for. A structured
key still gets structured matching — exact equality, never a regex over prose — but against
the whole form set rather than the normalised form alone.

**Which columns need that is decided by a RULE, not by a list.** A column whose WRITE PATH puts
the value through a ten-digit gate stores exactly one form and is matched on it; a column
validated on SHAPE ONLY stores what was typed and is matched against every form.
`job_ads.organization_number` looks like it belongs to the first group and does not — its
ingest runs `JobAdFacets.Normalize`, which trims. The enumeration lives in the code, where it
cannot go stale: an arm built from `WrittenFormPatterns`/`WrittenForms` has the property, an
arm that is not, does not.

Anything not org.nr-shaped falls back to the free-text channels; nothing is guessed.

The ads are matched on these channels, and each exists because the others
miss something:

1. **Full-text search** (`search_vector @@ websearch_to_tsquery`) — the exposure a
   logged-in user can actually exploit against `/jobb`. It lexemes, so it finds
   `Fagerberg, Magnus` when you search `Magnus Fagerberg`. The substring scan
   cannot.
2. **Substring over `title` / `description` / `raw_payload`** — it finds the
   identifier *as you typed it*, including forms Postgres's parser will not lexeme
   the same way.
3. **Substring over `company_name`** — and this one is not redundant. An *enskild
   firma*'s company name IS a natural person's name, `search_vector` is built from
   title + description only (so channel 1 cannot see it), and `raw_payload` is
   NULLed per ADR 0032 Amendment 2026-07-26 §C2 (so channel 2 loses it for any ad whose payload has been purged).
   Without channel 3, any ad whose payload had been purged would report no match while her
   name sat in plaintext in a column we scan.
4. **Exact match on `organization_number`** — when the identifier is an org.nr.
   **Forced by the same payload-retention logic as channel 3** (ADR 0032 Amendment 2026-07-26 §C2):
   the materialised `organization_number` column (#841) is the ONLY place a sole
   trader's org.nr — which is her personnummer — survives in the row.
5. **Substring over `application_url`** (#2191) — the employer's own application
   address. The employer chooses it and a URL path carries names routinely, and it
   is in no other column: the sanitizer keeps `application_details` out of
   `raw_payload`. A hit shows `matchedChannel: "ApplicationUrl"` with the address as
   the excerpt.

The **cascade surfaces** are matched separately and reported per surface:
`recent_job_searches.q` (word boundary — see below) + `employer_list` (exact
org.nr) + the six concept-id axes `occupation_group_list` / `occupation_name_list` /
`municipality_list` / `region_list` / `employment_type_list` / `worktime_extent_list`
(word boundary OR exact org.nr, per array element — shape-validated, never
taxonomy-resolved, #1425; `occupation_name_list` since #2199 PR 2),
`saved_searches.criteria` + `saved_searches.name`,
`applications.snapshot_company` / `snapshot_title` / `snapshot_description` /
`snapshot_url` (retained, Art. 17(3)(e)), `applications.manual_company` /
`manual_title` / `manual_url`, `company_watch_criteria.label`,
`company_watches.organization_number` + `company_watches.filter`,
`job_seekers.match_preferences` + `preferences` (whose
`Language` the model reports as a second key over the same bytes), the CV's
plaintext metadata (`parsed_resumes.source_file_name`, `resume_files.file_name`,
`resumes.name` / `latest_role` / `top_skills` — reported as `resumeMetadata`),
`feedback_submissions.comment` and the administrators' replies `feedback_replies.body` (both reported as
`feedbackComments`, #1979, #2069),
and — structurally, by foreign key — `applications.job_ad_id`. The full
column-by-column map is `ErasureCascadeRegistry.Channels`; this list is written
FROM it, and the build breaks if a searched column has no channel.

The union **over-matches on purpose**: a false positive costs you a second look,
a false negative costs a false confirmation to a named person.

> ⚠ **`recent_job_searches` is the exception, and deliberately so.** It matches on
> a WORD BOUNDARY, not a naked substring, because those rows are hard-deleted with
> no per-id confirmation ceremony. **The looseness of a match must be inversely
> proportional to the strength of its review gate.** Erasing `anna` must not delete
> another user's search for `marianna`. You still see every matched string in the
> dry run before anything goes.
>
> **The same word boundary now runs over the six concept-id axes (#1425, #2199 PR 2)**, plus an
> exact-org.nr arm over every written form — those six columns validate on shape and store
> what was typed, so `550928-1234` and `19550928-1234` sit there literally. The word
> boundary is this surface's own; the other channels match by substring and share none of
> it. **A known miss, and you should know it:**
> Postgres treats `_` as a word character, so a stored `Karlsson_x` does **not** match a
> request for `Karlsson` — while `Anna-Karlsson` does. `_` is part of the concept-id
> grammar, so this is the likeliest shape of a miss on this surface (#1436). If a subject
> tells you her name is in a search filter and the dry run reports zero, run it again with
> the underscored form as a second identifier.

> **URL columns hold a name as a slug.** `job_ads.application_url`, `applications.snapshot_url`
> and `applications.manual_url` match the identifier as written, so `gunnel-sjoberg` in a URL
> path is not reached by a request for `Gunnel Sjöberg`. Run the dry run again with the slug
> forms as further identifiers: lower case, å and ä as `a`, ö as `o`, é as `e`, and å, ä and
> ö percent-encoded (`%c3%a5`, `%c3%a4`, `%c3%b6`); the space as `-`, `.`, `_`, `+` and `%20`,
> and the name written together.

> ⛔ **THE ENCRYPTED COLUMNS AND SCREENSHOT PIXELS ARE NOT SEARCHED; DISCLOSE BOTH.**
> `applications.cover_letter`, `application_notes.content`, `follow_ups.note`,
> `parsed_resumes.raw_text`, `parsed_resumes.parsed_content_enc`,
> `resume_versions.content_enc` and `resume_files.content` — the notes, the cover
> letters, **and the CV in all three of its stored shapes, the uploaded file
> included** — are encrypted at rest under a **separate key per user**. We cannot
> scan them without decrypting every user's private texts and documents, and **we
> will not do that** — it would build a read-everyone's-content capability
> permanently, with no lawful basis toward those other users. The response carries
> this in `couldNotSearch`, on **every** outcome. **We refuse the mechanism, not
> the person:** the reply offers her the escalation route, and
> `applicationsReferencingMatchedAds` already tells her how many applications were
> written to the ads we erased.

> ⚠ **What matching does NOT do: it does not de-obfuscate.** Searching
> `anna@acme.se` will not find an ad that reads `anna(at)acme.se` — the substring
> channel compares the string you gave it, and FTS lexemes the obfuscated form
> differently. **What serves that population is her NAME**, which sits in the body
> in plain words. This is the single most important reason to run the dry run once
> per identifier: her address, her number, **and her name**. (An earlier version of
> this runbook credited the substring channel with catching obfuscation. It does
> not. Crediting the wrong mechanism for a control's coverage is the same defect
> class this whole issue is about, so it is corrected here rather than quietly.)

The response — the shape below is written FROM `EraseRecruiterAdsResponse` and
its `ErasureOutcome`; if they disagree, the TYPE is right and this document is
stale:

```jsonc
{
  "requestId": "…",              // correlates with the audit_log row
  // The five outcome words, DERIVED from the counts (the type forbids passing one):
  //   NoMatchInSearchableSurfaces | DryRun | AdsErased | CascadeErasedOnly | NothingErased
  // ("NoMatchingDataHeld" does not exist — it was abolished because "we hold no
  //  data" is the claim we can never verify. Template C is keyed on
  //  NoMatchInSearchableSurfaces.)
  "outcome": "DryRun",
  "dryRun": true,
  "matched": {                   // TWELVE surfaces — one per ErasureChannel
    "jobAds": 3, "recentJobSearches": 1, "savedSearches": 2,
    "applicationSnapshots": 4, "applicationSnapshotContacts": 1,
    "manualAdEntries": 1, "companyWatchCriteria": 0, "companyWatchFollows": 1,
    "jobSeekerProfiles": 0,
    "resumeMetadata": 1, "feedbackComments": 0, "applicationsReferencingMatchedAds": 2
  },
  "erased": { "jobAds": 0, "recentJobSearches": 0, "savedSearches": 0,
              "applicationSnapshots": 0, "applicationSnapshotContacts": 0,
              "manualAdEntries": 0, "companyWatchCriteria": 0, "companyWatchFollows": 0,
              "jobSeekerProfiles": 0,
              "resumeMetadata": 0, "feedbackComments": 0,
              "applicationsReferencingMatchedAds": 0 },
  "couldNotSearch": {            // ALWAYS present, on every outcome
    "reason": "Encrypted at rest under a per-user key envelope (… Form A in-place text: the application notes, follow-up notes, cover letters and the raw CV text; Form B encrypted shadows: the structured CV content; Form C sealed binary: the uploaded CV FILE itself) …",
    "columns": [
      "application_notes.content", "applications.cover_letter", "follow_ups.note",
      "parsed_resumes.parsed_content_enc", "parsed_resumes.raw_text",
      "resume_files.content", "resume_versions.content_enc"
    ]
  },
  "matches": [                   // ← THE ADS. This is what you review.
    { "jobAdId": "…", "externalId": "…", "title": "Backend-utvecklare",
      "matchedChannel": "Description",
      "matchedExcerpt": "…kontakta ansvarig rekryterare Magnus Fagerberg på…" }
    // An org.nr request shows matchedChannel: "OrganizationNumber" and the STORED
    // form that matched as the excerpt. On a personnummer-shaped request EVERY
    // channel's excerpt is suffixed "(personnummer-format)", not just this one.
  ],
  // The hard-deleted rows' evidence, one line per DISTINCT reason — a row that matched on
  // several arms contributes several. Three forms: the q term, "arbetsgivarfilter: <org.nr>",
  // and "sökfilter: <value>" for a conceptId-axis hit. The latter two are flagged when
  // personnummer-shaped.
  "matchedRecentSearchTerms": ["magnus fagerberg"],
  "erasedExternalIds": []
}
```

**Read `matched` against `erased`. The gap is not a bug — it is the disclosure.**
See §3.

**Also read the count at `matched.applicationSnapshots`.** These are applicants
whose saved record of the ad will show "[raderad]" (a tombstone) until we ship
the fallback-to-snapshot fix (issue #D3, separate lane). The operator and
requester should both know: erasing this ad degrades the preserved-ad display for
that many applications, temporarily. **This is disclosed rather than hidden.**

### 2.2 Human confirmation — mandatory, before anything destructive

A substring match is not a match. Common names produce false positives, and a
company inbox is not necessarily the requester's personal address. **A human
reads each candidate ad and confirms it is the requester's data.** Record which
`externalId`s were confirmed.

### 2.3 The erasure

```jsonc
{
  "identifier": "<the same identifier>",
  "dryRun": false,
  "confirmedJobAdIds": ["…", "…"]   // the ids of the ads YOU READ, in 2.2
}
```

**You send back the ads you reviewed. Not a number.** A count cannot be reviewed:
a recruiter named *Anna* substring-matches *Johanna*, *Susanna* and *Marianna*
across thousands of ads, and an operator who reads `4127` and retypes `4127` has
reviewed nothing while irreversibly destroying 4 127 ads.

- Omit `confirmedJobAdIds` and the request is rejected (**400**). You cannot erase
  without having looked.
- Confirm an ad that no longer matches and the request is refused (**409**) and
  **nothing is destroyed** — ingest runs every ten minutes, so the match set
  genuinely moves between looking and confirming. Re-run the dry run, re-read,
  re-confirm.
- **Anything you do not confirm is not erased**, and the response reports the gap.

**Erasure is irreversible and it removes the ad for every user.**

### 2.4 What it does, and why it is provable

It deletes the **carrier**, not the **string**. `JobAd.Erase` clears `title`,
`description`, `company_name`, `url`, `application_url`, `raw_payload`,
`contacts`, `organization_number` and `extracted_terms` in one transition, and
sets `status = 'Erased'`. The STORED `search_vector` recomputes to empty by
itself and `extracted_lexemes` follows. `organization_number` is cleared
explicitly because for an enskild firma it **may be a personnummer**.

So there is **no recall question, no obfuscation question and no image-embedded
question**, and it reaches the recruiter's **name**, which no regex ever will.

**And it stays erased.** `UpdateFromSource` refuses on `Erased`, so the nightly
snapshot sync (02:00) and the 10-minute stream cannot write her back — the
re-import tombstone, keyed on the existing `(source, external_id)` tuple. It
stores **no personal data**: a source, an id and a status. *(This is why there is
no suppression ledger and never will be: a ledger would store her email in order
to keep erasing it — the one design that leaves us holding more of her data after
her request than before it.)*

`applications.job_ad_id` FKs still point at the row, so applicants keep their own
records. The ad detail endpoint returns **410 Gone**, not 404: it existed, and it
is deliberately gone. The public job page answers the same 410 (ADR 0160 D3, with an
ended ad: one answer, no title, no company).

### 2.4a Search engines — Art. 17(2), after the erasure (ADR 0160 D9.3)

Since the public job page went live, a listed ad has a public address,
`https://jobbliggaren.se/jobb/<our uuid>`, that search engines index and that link
previews copy. The ad was made public by us, so Art. 17(2) asks for reasonable steps
towards those who hold the address. After 2.3, for **every** confirmed ad:

1. **Build the address from `confirmedJobAdIds`** (our uuid). Never from
   `erasedExternalIds`: that is Arbetsförmedlingen's id, and it is not our URL.
2. **Check, anonymously, that the page answers 410:**
   `curl -s -o /dev/null -w "%{http_code}\n" https://jobbliggaren.se/jobb/<uuid>`.
   Anything but 410 is a stop: the erasure did not take, go back to 2.3.

   **Then check that the address has left the job sitemap** (ADR 0174), in every part
   `/sitemap-jobb-<n>.xml` the index `/sitemap.xml` lists, printing the status, the `Retry-After` and two counts:
   `curl -s -o part.xml -w "%{http_code} %header{retry-after}\n" https://jobbliggaren.se/sitemap-jobb-<n>.xml; grep -c '<urlset' part.xml; grep -c '<uuid>' part.xml`.
   A reading counts only at 200 with an XML `urlset`. A 503 body also counts 0, so on a
   503, wait the `Retry-After` and read again. At 200 with 0 in every part, go on. If the
   uuid is still listed at 200 sixteen minutes after the erasure, that is a defect: tell
   Klas, and go on to step 3 anyway, because the 410 is what removes the URL.

   The public catalogue (`/lediga-jobb`, ADR 0176) needs no check: it reads and
   classifies each row's content per request, so an erased ad is absent from its page at
   once (`PublicJobAdCatalogueReadTests`, `PublicJobAdCatalogueEndpointTests`). Nor does
   the related section on other ads' job pages (ADR 0182): it reads and classifies each
   row per request, so an erased ad leaves every section at once
   (`RelatedPublicJobAdsReadTests`). Nor does the open junior IT list (`/junior`, ADRs 0186,
   0187 and 0190): it reads each row's liveness, the total, every axis's options and their counts and the floor
   for indexing per request through `JobAdPublication.IsListed`, so an erased ad is absent
   from every view at once (`JuniorItJobAdQueryReadTests`). Its stored junior assessment goes with the ad: the erase
   command deletes it, and the classification sweep removes any assessment left on an erased
   ad (`JuniorAssessmentErasureTests`, `JuniorAssessmentErasureRaceTests`). The rule file's
   reading ids are never edited because of an erasure; an admin decision is never the
   remedy for one.
3. **Search Console** (the Domain property): *Removals → New request → Temporary
   removal → Remove this URL only*, for each address. Per Google it takes effect within
   about a day and lasts about six months; the permanent removal is the 410, which Google
   treats like a 404 and drops from the index when it next crawls the URL. The tool needs a
   property you own, and blocking the address in `robots.txt` is the wrong tool, so we do
   not.
4. **Bing Webmaster Tools**: the same, with *Block URLs*. Both properties are verified before the public page goes live
   (the date of each is recorded on #2090), because the notice tells recruiters that we ask the search engines.

   **Then the link previews on Facebook and LinkedIn** (ADR 0183): since the job page has a share
   row, these two can hold previews of shared addresses. Klas, with his own accounts, enters each
   address in Facebook's Sharing Debugger (*Scrape Again*) and in LinkedIn's Post Inspector,
   so each re-reads the 410. Never an agent: no agent session puts a job address into a
   third-party tool. Whether either tool drops its copy on a 410 is not measured.
5. **Record in the case file, not in the repo:** the date, how many addresses, and who did
   it. Do not write the addresses or the names into an issue, a commit or a PR.
6. **Say what cannot be reached**, in the reply: a link-preview cache (step 4 asks only
   two of them to re-read), another search
   engine, an archive and a copy someone else made are outside our reach, and so is a
   search engine's index copy of a catalogue page (`/lediga-jobb`), refreshed at its next
   crawl; the catalogue's rows are not quoted in snippets. So is an index copy of another
   ad's job page whose related section held the erased ad, refreshed at that page's next
   crawl; its rows are not quoted in snippets either. So is a search engine's index copy of
   the junior list's default view (`/junior`, indexed only while its floor holds, ADR 0166's
   Amendment 2026-11-22), refreshed at its next crawl; its rows are not quoted in snippets
   either, and every other `/junior` view is `noindex`. So is a web-archive copy of any
   `/junior` view.
   Arbetsförmedlingen keeps the
   original until the ad's own deadline. Since the page carries
   `JobPosting` markup (ADR 0171), Google's own jobs experience holds a listing too; it drops
   it on the 410 or on `validThrough`, with a lag Google itself states, and whether the
   Removals tool reaches that surface is not measured. The reply templates
   in section 4 are Klas-approved; a sentence about this step is added only with his
   approval, and only once the step is done.

*Sources (read 2026-10-11): Google Search Console help, "Removals tool"
(https://support.google.com/webmasters/answer/9689846): temporary, about six months, a
property you own, 404/410 for permanent; Google Search Central, "Remove information from
Google" (https://developers.google.com/search/docs/crawling-indexing/remove-information,
updated 2025-12-10): "within a day", pair a request with a permanent fix, do not use
`robots.txt`; Google Search Central, "HTTP status codes"
(https://developers.google.com/search/docs/crawling-indexing/http-network-errors, updated
2026-02-04): a 404 and a 410 are treated alike, and an indexed URL that answers one is
dropped; Google Search Central, "Job posting structured data"
(https://developers.google.com/search/docs/appearance/structured-data/job-posting, updated
2026-09-08, read 2026-10-17): an expired posting is removed by `validThrough` in the past, a
404/410 or removing the markup, and "Users can still access the page through the jobs
experience on Google even though the job has expired".*

### 2.5 The audit trail

Written automatically, by the pipeline, on **success and on rejection** — a
refused rights request that leaves no trace is its own Art. 12(3) exposure.

```sql
SELECT occurred_at, event_type, payload
FROM audit_log
WHERE aggregate_type = 'RecruiterErasureRequest'
ORDER BY occurred_at DESC;
```

`payload` carries `{ identifierHmac, dryRun, succeeded, outcome, matched, erased,
erasedExternalIds }`. The `externalId`s are Arbetsförmedlingen's public ad
identifiers — **not personal data**, and the accountability spine (Art. 5(2)/30):
they are what lets an auditor, or the recruiter, verify the erasure actually
happened.

**The identifier is HMAC-SHA256'd under the server pepper. Never md5** — an
unkeyed digest of an email is dictionary-reversible in milliseconds; it is not a
pseudonym, it is a fig leaf. *(This column was never written by any command until
PR2. The old runbook's "verification query" selected a column that was always
NULL and nobody noticed. It looked like a verification. It verified nothing.)*

---

## 3. What is NOT erased — say this, do not discover it later

The response reports `matched` and `erased` **per surface**. Where they differ,
we hold something we did not erase, and **the reply must say so.** We do not
claim to have erased what we have not erased. That is #842, applied to ourselves.

| Surface | Erased? | Why |
|---|---|---|
| `job_ads` (the ad, all of it) | ✅ **Yes** | Whole-record removal. Provable. |
| `recent_job_searches` (saved search history) | ✅ **Yes**, hard-deleted | If a user searched the recruiter's name — or filtered on her org.nr in the employer filter (`employer_list`; an employer-only search has `q = NULL` and is matched exactly on the normalised org.nr) — that identifier is sitting in her search history. **Since #1425 this also reaches her name or org.nr sitting in one of the six concept-id filter axes** (`occupation_group_list` / `occupation_name_list` / `municipality_list` / `region_list` / `employment_type_list` / `worktime_extent_list`; the occupation-name axis since #2199 PR 2): those columns are validated on SHAPE ONLY and never against the taxonomy, so a hand-edited URL puts arbitrary text in them. They were classified "closed domain" for one release. Same row, same delete. Auto-capture rows have no audit-trail dignity. |
| `saved_searches.criteria` (user's saved filters) | ⚠️ **Not automatically — a HUMAN erases it, inside the Art. 12(3) month** | **HER RIGHT APPLIES. Do not tell her otherwise.** One row carries two data subjects under two bases: the user's own criteria rest on Art. 6(1)(b) (our contract with *her*), but **the recruiter's name sitting inside those criteria does not** — 6(1)(b) requires the data subject to be a **party** to the contract, and the recruiter is party to nothing. That processing rests on **Art. 6(1)(f)**, which **Art. 21(1) reaches**. So her objection fires and Art. 17(1)(c) is available. We do not attempt the "compelling legitimate grounds" override: keeping her name in another user's filter is a convenience, and a saved search is recreatable in seconds. **We owe her erasure and we honour it in full** — we simply do not AUTOMATE it, because `SoftDelete()` would leave `criteria` in the row (it hides, it does not erase) and stripping the term is not always constructible. **A human does it, with the affected user in the loop. That is a mechanism choice, never a refusal.** |
| `applications.manual_company`, `manual_title`, `manual_url` (manually tracked applications) | ⚠️ **Not automatically — a HUMAN erases it** | A user may have pasted or typed a recruiter's name/contact into these fields when tracking an application she found outside Platsbanken. That is the recruiter's personal data, and her right reaches it (6(1)(f) → Art. 21(1)) — but a system does not silently rewrite a person's private record of her own job hunt. Reported; a human handles it with that user. *(URL can carry a name: `linkedin.com/in/magnus-fagerberg`, company contact page, etc.)* |
| `company_watch_criteria.label` (nickname for a watch predicate) | ⚠️ **Not automatically — a HUMAN erases it, inside the Art. 12(3) month** | A user might name a watch *"IT jobb med Magnus"*. Unlike `saved_searches`, the label is **optional and nullable** — the criterion is its codes (industry + municipality), and the label is just a UI nickname. **`UpdateLabel(null)` is always constructible and lossless.** We report the count; a human nulls the label with zero complexity. Same mechanism as `saved_searches`: report, human decides. *(This column was found by enforcing the cascade registry at the EF model level; it is why the guard breaks the build.)*  |
| `company_watches.organization_number`, `company_watches.filter` (who a user follows, and how she narrows it) | ⚠️ **Not automatically — a HUMAN erases it, inside the Art. 12(3) month, with the affected user in the loop** | **NEITHER remedy here is free, and they differ.** `organization_number` IS the follow key: it is the key of the partial unique index on `(user_id, organization_number)` and a `TargetType = Employer` watch requires it, so it cannot be nulled — the only remedy is deleting the whole watch, which destroys a deliberate configuration of ANOTHER user. That is stronger than `saved_searches`, so she is asked, not overridden. For an *enskild firma* this column IS her personnummer, held as a keyed HMAC token (ADR 0090 D5); the dry run matches the identifier against BOTH its tokenised and its plaintext form, because the plaintext→token backfill is a one-off manual job and nothing guarantees it ran. `filter` is a per-watch `WatchFilterSpec` validated on SHAPE only — no path resolves a concept-id against the taxonomy, so `Karlsson` and a ten-digit org.nr both persist. Its remedy IS constructible (`ClearFilter()`) but is **not lossless**: she stops narrowing and starts receiving every ad from that employer. *(Both columns were excluded WHOLESALE until #1435, on a ground naming a validator that gates count and shape and never existence.)* |
| `job_seekers.match_preferences`, `preferences` (a user's own profile row) | ⚠️ **Not automatically — a HUMAN erases it, with the account holder in the loop** | `match_preferences` holds six lists of shape-validated tokens with no taxonomy lookup on any path. `preferences` is a jsonb container whose `Language` field has **no server-side validation at all**; the search names no key, so a member added to the container is searched the day it lands. |
| `applications.cover_letter`, `application_notes.content`, `follow_ups.note`, `parsed_resumes.raw_text` / `parsed_content_enc`, `resume_versions.content_enc`, `resume_files.content` (**the CV, all three stored shapes**) | ⚠️ **NOT SEARCHED** — disclosed in response | A user may well have written *"Ringde Magnus Fagerberg"* in her own note — or named the recruiter she wrote to in her CV. That is the recruiter's personal data, and her right reaches it (6(1)(f) → Art. 21(1)). **But we cannot search it.** These seven columns are encrypted at rest under per-user keys (Forms A, B and C — the uploaded CV file included). A `LIKE` search would require decryption of every row under every user's key — feasible for a handful of Art. 17 requests per year but not feasible via a background job. **We hold it, we cannot scan it, and we say so explicitly in the reply.** Erase via a human, if the subject and affected user both consent. |
| `applications.snapshot_contacts` (the frozen recruiter contact block, #842 Tier A) | ✅ **Yes**, surgically | ITS OWN surface (`ApplicationSnapshotContacts`), never folded into the body columns below — one surface, one disposition, one honest Matched−Erased meaning (T2 CTO 2026-07-16). The contact block is HER data whose follow-up purpose is spent at the erasure request; 17(3)(e) retains the applicant's aktivitetsrapport spine, not the recruiter's phone number. `Application.EraseAdSnapshotContacts()` removes ONLY the contacts and leaves the applicant's record intact — durable by construction, the funnel never rewrites a snapshot. |
| `applications.snapshot_company` / `snapshot_title` / `snapshot_description` / `snapshot_url` | ❌ **No** | The applicant's frozen record of an ad she applied to (ADR 0086 exists precisely so it outlives the ad). **And the ground is STRONGER for the company name than for the body:** a Swedish jobseeker must file an *aktivitetsrapport* to Arbetsförmedlingen **naming the employer**. The company name is the **spine** of her own legal record; the ad body is its colour. Ground: Art. 17(3)(e). **Klas's to affirm — STOPP-3, still open.** We **search and report** all four — `snapshot_url` included, a URL path carries names — precisely because we do not erase them: *a legal ground asserted over a population we never counted is a ground asserted over a silence.* |
| CV metadata: `parsed_resumes.source_file_name`, `resume_files.file_name`, `resumes.name` / `latest_role` / `top_skills` (`resumeMetadata`) | ⚠️ **Not automatically — a HUMAN erases it, with the CV's owner in the loop** | The PLAINTEXT text around a user's CV: the uploaded file's name (twice — two tables, same file), the CV's own name (typed via rename), and the denormalised role/skill projections. "Ansokan_Magnus_Fagerberg.pdf" is not exotic — the repo already masks personnummer out of file names (#465) precisely because users type arbitrary text there. Searched and reported; a job does not silently rename a user's own files. The CV BODY is `couldNotSearch`, not this row. |
| `feedback_submissions.comment` (feedback a user sent about a page, #1979) | ⚠️ **Not automatically — a HUMAN erases it, inside the Art. 12(3) month** | Free text a user wrote to the operator, plaintext by Klas's decision (2026-10-07). A user describing an ad can name its recruiter. Searched and reported as `feedbackComments`; a human deletes the submission (and its image and notice), which is the operator's own correspondence and nothing else depends on. The 90-day retention removes it regardless. |
| `feedback_replies.body` (a reply an administrator mailed to the reporter, #2069) | ⚠️ **Not automatically — a HUMAN erases it, inside the Art. 12(3) month** | Free text the operator wrote, plaintext by Klas's decision (2026-10-10), so a reply about an ad can name its recruiter. Searched in the same channel as the comment and reported in `feedbackComments`; a human deletes the submission with its replies. The 90-day retention removes it with its submission. The copy already in the reporter's inbox is outside our reach. |
| Backups / WAL / PITR | ⚠️ **Unstated** | An `UPDATE` does not remove the old row version from disk until `VACUUM`, and copies remain in WAL and backups. **Do not make any statement to the data subject about backups.** The retention window is not yet decided (**STOPP-4**). Do not invent one. |

**If `matched.savedSearches > 0`, `matched.companyWatchCriteria > 0`,
`matched.companyWatchFollows > 0`, `matched.manualAdEntries > 0`,
`matched.resumeMetadata > 0`, `matched.feedbackComments > 0` OR `matched.jobSeekerProfiles > 0`,
the reply must disclose it — template B2.
If `matched.applicationSnapshots > 0`, the reply must
disclose the Art. 17(3)(e) retention — template B3.** A matched surface the reply
never mentions is a search whose result never reached her; the gate lists every
human-handled surface, and `resumeMetadata` was dropped on the floor here for one
round (round-5 B5-3.4).

---

## 4. Reply templates (Klas-approved 2026-07-14 — he sends; B5 retired into B2 by Klas 2026-09-24)

Swedish, "du", no exclamation marks, no emoji, no em-dash (CLAUDE.md §10).
**Never claim more than was actually done.** Do not add sentences about backups
(STOPP-4). **The templates are keyed on the five REAL `ErasureOutcome` members**
— `NoMatchInSearchableSurfaces | DryRun | AdsErased | CascadeErasedOnly |
NothingErased` — and the surface list they describe is
`ErasureCascadeRegistry.Channels`. `DryRun` has no template: nothing was done,
so there is nothing to tell her yet. An earlier version of this section keyed
template C on `NoMatchingDataHeld`, an outcome word the code had abolished, and
claimed we searched the notes — columns we structurally cannot read. **A reply
that asserts a search that never ran is the finding that opened #842; these
templates are derived from the types so that cannot recur.**

**MANDATORY CLOSING — appended to EVERY reply** (`couldNotSearch` ships on every
outcome, so every reply names what we could not look at):

> Det finns uppgifter vi inte kan söka igenom: användarnas personliga brev, egna
> anteckningar och uppladdade CV-filer är krypterade med en separat nyckel för
> varje användare, och vi kan inte läsa dem. Om du vet att dina uppgifter
> förekommer i en specifik ansökan eller ett specifikt CV, hör av dig, så
> hanterar vi det tillsammans med den berörda användaren. Du har rätt att lämna
> klagomål till Integritetsskyddsmyndigheten och att vända dig till domstol.

**A. Acknowledgement, on receipt.**

> Tack, vi har tagit emot din begäran om radering. Vi återkommer med besked om
> vilken åtgärd vi har vidtagit inom en månad från det att begäran kom in. Du når
> oss under tiden på <kontaktadress>.

**B1. Completion — `AdsErased`.**

> Vi har tagit bort hela annonsen ur våra system, och vi hindrar att den hämtas in
> igen. Annonstexten, sökindexet och de uppgifter vi har härlett ur annonsen är
> borttagna hos oss. Vi kan inte ta bort annonsen hos Arbetsförmedlingen, som är
> den som har publicerat den. Vill du att uppgifterna tas bort även där behöver du
> vända dig till Arbetsförmedlingen eller till arbetsgivaren som publicerade
> annonsen.

**B2. Addition — any human-handled surface matched
(`matched.savedSearches > 0` OR `matched.manualAdEntries > 0` OR
`matched.companyWatchCriteria > 0` OR `matched.companyWatchFollows > 0` OR
`matched.resumeMetadata > 0` OR `matched.feedbackComments > 0` OR
`matched.jobSeekerProfiles > 0`).** Append:

> Dina uppgifter förekommer också i innehåll som användare själva har skrivit
> eller valt, till exempel en sparad sökning, en bevakning av ett företag, en
> egen anteckning om en ansökan, ett CV:s namn eller filnamn eller synpunkter som en
> användare har skickat till oss. Din rätt till radering gäller även där. De uppgifterna
> tas bort manuellt, tillsammans med den användare det gäller, inom en månad från
> det att din begäran kom in. Vi hör av oss när det är klart.

**Do NOT write that her objection does not cover it.** It does. Art. 6(1)(b)
requires the data subject to be a *party* to the contract, and she is not a party
to ours — so the processing of her name inside a user's saved search or watch label
rests on Art. 6(1)(f), which Art. 21(1) reaches. Telling her otherwise would be a
false statement to a data subject about her own rights (Art. 12(4)), which is the
exact class of thing this whole issue exists to stop us doing. **"Our code cannot
do it" is not a legal ground. It never was.**

**B3. Addition — `matched.applicationSnapshots > 0` (Art. 17(3)(e) retention).**
Append:

> Ett antal användare har en sparad kopia av en annons de har sökt. Kopian är en
> del av deras eget underlag inför till exempel aktivitetsrapportering till
> Arbetsförmedlingen, och den behåller vi med stöd av artikel 17.3 e i
> dataskyddsförordningen. Du har rätt att invända mot den bedömningen hos oss,
> hos Integritetsskyddsmyndigheten eller i domstol.

**B4. Addition — `erased.applicationSnapshotContacts > 0` (#842 Tier A; substance
bound by T2 CTO 2026-07-16, wording rides Klas).** Append:

> Ett antal användare hade annonsens kontaktuppgifter sparade i sin egen kopia av
> annonsen. De kontaktuppgifterna är borttagna ur kopiorna. Själva annonstexten i
> användarnas kopior behåller vi med stöd av artikel 17.3 e i
> dataskyddsförordningen, som en del av deras eget underlag.

**C. `NoMatchInSearchableSurfaces`.** Says what we searched — and never claims
we searched what we cannot read (the mandatory closing carries that half):

> Vi har sökt igenom annonserna, användarnas senaste och sparade sökningar,
> bevakningar av företag, bevakningskriterier, användarnas egna profiluppgifter,
> egna annonsuppgifter och CV-uppgifter som inte är krypterade. Vi hittade inga uppgifter som matchar
> det du har uppgett.

**D. `CascadeErasedOnly`** — no ad matched, but cascade rows were erased. *"Vi
har tagit bort hela annonsen" would be a false statement here; this outcome word
exists so it cannot be sent.* **Each sentence is GATED on its own counter (T2
CTO 2026-07-16): a contacts-only clear must not claim search-history deletion,
and vice versa.**

Base:

> Ingen annons matchade det du har uppgett.

If `erased.recentJobSearches > 0`, append:

> Dina uppgifter förekom i användares sökhistorik. De posterna har vi tagit bort.

If `erased.applicationSnapshotContacts > 0`, append B4.



**E. `NothingErased`** — we matched data and destroyed none of it (the operator
confirmed none of the reviewed ads, or everything matched lives on
human-handled surfaces). Pick the sentence that is true for the case at hand:

> Vi har hittat uppgifter som matchar det du har uppgett. Inget av det har
> tagits bort automatiskt. [Granskningen visade att träffarna inte avser dig. /
> Allt som matchade ligger i innehåll som hanteras manuellt tillsammans med
> berörda användare.] Vi återkommer med besked inom en månad från det att din
> begäran kom in.

---

## 5. Cross-references

- **ADR 0106** — the erasure contract: ingest minimisation (Tier A) + provable
  record removal (Tier B). The binding document.
- **ADR 0024** — audit retention and the Art. 17 cascade registry. Its scope
  listed only `raw_payload` and never `job_ads.description`. **The registry is now
  code** — `ErasureCascadeRegistry`, enforced by `ErasureCascadeRegistryTests`: a
  new persisted surface that is not classified **breaks the build**.
- **ADR 0160 D9.3, ADR 0166 and ADR 0165** — the public job page: why step 2.4a exists
  (Art. 17(2)), the legal basis for publishing the text, and how the page answers an
  erased ad (the same 410 as an ended one).
- **ADR 0086** — the applicant's ad snapshot (why erasure does not cascade into it).
- **ADR 0090 D5** — HMAC-SHA256 over the server pepper. Bound there, **built in
  #842** (it had never existed).
- **Issue #842** — this defect. **#843** (the test-fiction rule), **#845**,
  **#821**/**#841**.
- `docs/reviews/2026-07-14-842-pr2-employer-list-cto.md` — the CTO ruling that
  made org.nr/personnummer a first-class Art. 17 identifier (local, gitignored
  per ADR 0072).
- `docs/research/2026-07-13-842-erasure-evidence-pack.md` — the proven facts and
  the measurements quoted above (local, gitignored per ADR 0072).
- `docs/runbooks/gdpr-processing-register.md` — Art. 30 register.

### Operational prerequisite

`AuditPseudonymization:PepperBase64` must be set (gitignored
`appsettings.Local.json` locally, managed secret in ops). **The application will
not start without it** — deliberately: an HMAC under an absent key looks protected
while being trivially reversible, and a control that only appears to work is the
entire subject of this issue. Generate one with `openssl rand -base64 32`.

## Feedback image review and erasure — 2026-10-08 (#1979 PR2)

`feedback_screenshots.content` is `HeldButNotSearchable`: it contains plaintext PNG pixels, potentially recruiter data or a separate CV copy. No OCR or automatic image search runs. `couldNotSearch` includes this column on **every** outcome, including zero comment matches. Offer manual review in every response and handle identified images inside the Art. 12(3) deadline; zero searched matches do not establish absence in images.

Use the authenticated admin detail to inspect an identified submission's image, in context and with the affected user involved. Do not export images, paste their contents into logs/reports, or decrypt unrelated CVs to search the corpus. If the requester cannot identify the feedback, ask for a page/time/context that narrows the manual review; keep the deadline and disclose the remaining scope honestly. An identified image can be erased without deleting the rating/comment. If the whole submission is to be erased, remove its image and notice first, then the submission in one transaction. Per-page prompt suppression remains: it is not the text/image and the 90-day job retains it too.

For a reviewed submission UUID, use parameterized commands on the operator database connection. Separate-image erasure is:

```sql
DELETE FROM public.feedback_screenshots WHERE submission_id = @submission_id;
```

Whole-submission erasure is:

```sql
BEGIN;
DELETE FROM public.feedback_replies WHERE submission_id = @submission_id;
DELETE FROM public.feedback_screenshots WHERE submission_id = @submission_id;
DELETE FROM public.feedback_notifications WHERE submission_id = @submission_id;
DELETE FROM public.feedback_submissions WHERE id = @submission_id;
COMMIT;
```

The `@submission_id` parameter is bound by the client; it is not SQL text interpolation or a psql literal. Check affected row counts, re-read the admin detail (missing image or missing submission), and record the case/confirmation/outcome without image bytes or personal text. A no-image result after restore is expected: logical dumps retain schema/feedback but exclude this table's data. Source-CV deletion does not erase this independent copy.

A reporter who asks for their own feedback to be deleted (the privacy policy offers it, #1979 PR3) is handled with
the same whole-submission statements for each of their submissions, inside the Art. 12(3) month. The admin list
carries no address, so find the submissions from the requester's verified account and read only ids:

```sql
SELECT s.id FROM public.feedback_submissions s
JOIN public.job_seekers j ON j.id = s.job_seeker_id
JOIN identity."AspNetUsers" u ON u.id = j.user_id
WHERE u.normalized_email = upper(@email);
```

A reporter who withdraws consent to the device context keeps their submissions; for the same ids, clear the
context columns only:

```sql
UPDATE public.feedback_submissions
SET viewport_width = NULL, viewport_height = NULL, screen_width = NULL, screen_height = NULL, pixel_ratio = NULL,
    reported_theme = NULL, reported_device_class = NULL, reported_os_family = NULL, reported_browser_family = NULL
WHERE id = @submission_id;
```

Add to the mandatory closing in every requester reply:

> Skärmbilder som användare har bifogat sina synpunkter är separata kopior som vi inte söker igenom automatiskt. Om du vet att dina uppgifter finns i en sådan bild, hör av dig med sammanhanget, så granskar och hanterar vi den manuellt.
