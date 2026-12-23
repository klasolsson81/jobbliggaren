# ADR 0166 — Legal basis for publishing imported job-ad text on an indexable page: the legitimate-interest assessment, the Art. 6(4) compatibility test and the Art. 35(11) screening

**Date:** 2026-10-11
**Status:** Accepted 2026-10-12 for D1–D11. The Amendment 2026-10-11 (Art. 9) is the controller's
override of a `security-auditor` Blocker and is not signed by her.
**Deciders:** Klas Olsson (controller; approved 2026-10-12) · `security-auditor` (signed 2026-10-12: D1–D11
and the notice text pinned as signature 3, not the Amendment 2026-10-11; her plan read of 2026-10-11 set the
four weights in D4) · `senior-cto-advisor` (ruled on 2026-10-11 that this assessment lives in an ADR of its
own and that the session may propose a conclusion and not declare one;
`docs/reviews/2026-10-11-2090-s2-plan-cto.md`, local)
**Related:** ADR 0160 (D4, D8, D9.1, D9.2, D9.3) · ADR 0165 (the page) · ADR 0106 (K3, D1, D5, Tier A and Tier B, A1) ·
ADR 0087 D8(c) · ADR 0090 and ADR 0101 (the precedents for a DPIA ruling written as an ADR) · DPIA #456 §8-B · ADR 0071 ·
ADR 0154 · [#2090](https://github.com/klasolsson81/jobbliggaren/issues/2090) ·
[#2091](https://github.com/klasolsson81/jobbliggaren/issues/2091) ·
[#2098](https://github.com/klasolsson81/jobbliggaren/issues/2098) ·
[#2123](https://github.com/klasolsson81/jobbliggaren/issues/2123) · #841
**Numbering:** written 2026-10-11 as ADR 0164 and renumbered 2026-10-12 to ADR 0166, because `origin/main` took 0164 for the notification-mail pauses (#2135) and 0167 for the minus-word search (#2145). ADR 0165 (the page) keeps its number.
**Measured against:** the branch `feat/seo-s2-public-job-page`, cut from `8bc108dcf`; `origin/main` at `11750988b`,
2026-10-11. Nothing in this ADR is a reading of live data except where a date and a source are given.

> **Provenance.** Written by `adr-keeper` for the driving session, from its brief (CLAUDE.md §9.2, §13). The weights in D4 are
> `security-auditor`'s, set at her plan read; the reasoning is the CTO's ruling and the facts in ADR 0106, ADR 0160 and the
> register. **The conclusion is proposed by the drafting session and is not the controller's until he approves it.** This ADR
> is the assessment that ADR 0106 listed as "LIA K3" (CC drafts, Klas signs). It was not found in the repository: the path the
> session log of 2026-07-17 names for it, `docs/research/2026-07-16-842-tier-a-lia.md`, does not exist.

---

## Context

ADR 0160 D9.2 makes a go-live precondition of S2 that "the legitimate-interest assessment, which must weigh that recruiter
names in free text become findable through a search engine, and the Art. 6(4) compatibility reasoning" are written, and that
the notice, the register row and the policy say what the page does. The page (ADR 0165) shows a Listed Platsbanken ad at
`https://jobbliggaren.se/jobb/<uuid>`, to anyone, indexable. It shows the title, the company name, the dates, the full
description and a link to the ad. It never shows the contact block, the organization number or the raw payload.

What the record said before this ADR:

- **The register** (`Behandling: JobTech-import (Platsbanken)`, local file) gives the basis as Art. 6(1)(f) because "annonsen är
  redan publicerad av Arbetsförmedlingen för allmän indexering". ADR 0106 K3 calls that "the one argument Google Spain forecloses
  outright" and asked for a balanced assessment instead. K3 was never written, and the amendment of 2026-07-26 records it
  "untouched".
- **The recruiter notice** (`recruiterNotice`, last updated 2026-07-16) says the interest is the user's: following up their own
  application. Once the page is live that is no longer the whole purpose, and the notice would be false (Art. 5(1)(a), 12(1)).
- **The facts that carry the balance.** About 22 % of the ads in a sample of 100 (the live JobTech API, 2026-07-13, ADR 0106
  A1) carry the contact only in the free text. Tier A scrubs e-mail addresses and phone numbers and never names: name
  recognition was refused (ADR 0106 D5) and an LLM is forbidden (ADR 0071). The remedy for a name is erasure of the whole ad
  (Tier B). A sole trader's organization number is their personnummer (#841), and a sole trader's company name can be their
  personal name (ADR 0087 D8(c); the register).

## Decision

**Proposed conclusion: publishing the Listed ads on `/jobb/<uuid>` may proceed on Art. 6(1)(f), with the safeguards in D5 and
with the residuals in D4 stated and carried, on three conditions. (1) The S2-P3 measurement reads 0 (D11). (2) The recruiter
notice, the privacy policy and the register row say what D7 lists. (3) Klas approves this ADR and `security-auditor` signs
it.** If `security-auditor`'s weighing comes out against publication, that is a stop for Klas and not something the session
settles.

The structure below is the three-part test (purpose, necessity, balancing), the safeguards, the Art. 6(4) factors, the
transparency duty and the Art. 35(11) screening.

### D1 — The purpose and whose interest it is

The interest pursued is that of the people who search for a job, and Jobbliggaren's own: that an open ad can be found by
someone who searches for the work or the employer, without knowing Platsbanken and without an account, and that Jobbliggaren
is a place such a search lands (epic #2090). It is not the recruiter's interest and not the advertiser's. The notice's
sentence "Intresset är användarens" is struck for that reason (D7).

### D2 — Necessity

- **The page needs the text.** A searcher looks for the words in the description, and S3's `JobPosting` markup needs the full
  description on the page (Google, job posting structured data, updated 2026-09-08, read 2026-10-11). A page of structured
  fields alone would not serve the purpose (Alternative B).
- **What was left out to meet necessity.** The contact block, the organization number, `RawPayload`, user state and match data
  (ADR 0160 D4). Ended and erased ads show nothing (one neutral 410, ADR 0160 D3). Only ads imported from the published source
  are public, never a manual row (ADR 0160 D2). No sitemap before S4. The metadata never uses free text (D4, W4).
- **What necessity does not reach.** The free text is published as stored. A second, public-only redaction at read time was
  rejected (ADR 0160 D4; ADR 0106 D4), and a name can not be found without name recognition (D4, W1).

### D3 — What this ADR does not rely on

- **"Already published by Arbetsförmedlingen"** is not a ground and is not used to refuse a request: we are an independent
  controller of our own copy (Google Spain, C-131/12, as ADR 0106 uses it). Tier B honours an Art. 17 request against our copy
  whatever Arbetsförmedlingen does.
- **CC0** waives copyright and database rights. It does not discharge GDPR (ADR 0160 D8).
- **The advertiser's consent.** Arbetsförmedlingen's advertiser terms (valid from 2025-12-01) require the advertiser to hold
  the contact persons' consent to publish them. That consent is the advertiser's. Jobbliggaren has none and does not treat the
  terms as giving it one.

### D4 — The balancing: four weights that `security-auditor` requires, and what each leaves

**W1 — A name in running text becomes findable by name through a search engine.**
Tier A can not reach it (D5 of ADR 0106; ADR 0071). The people are not our users, have no relationship with us and did not
choose that we publish. *What is done:* Tier B erases the whole ad on request and the page then answers the neutral 410; the
objection under Art. 21 is met in full; the runbook asks search engines to drop the address (step 2.4a). *What is left:* the
person has to learn of the page and ask, the notice is a public notice and not a message to each person (ADR 0106 K4 says not
to e-mail recruiters), and the time from publication to a request is a window in which the name is indexed.

**W2 — A sole trader's company name is a personal name, and it is indexed.**
`company_name` is in the page title, the company line and the link preview. The organization number is never published
(ADR 0087 D8(c)). The register treats the name as public metadata because Arbetsförmedlingen published it. *What is done:*
Tier B applies to a sole trader as to anyone; the S2-P3 count covers `company_name` and `url` (D11). *What is left:* the name is
findable by search, and a preview of title and company can sit in a cache we can not reach (W4).

**W3 — A personnummer in the text: the #2123 residue, in new imports too.**
#2098 masks a personnummer in the title and the description at import (a valid date and a passing check digit, length-preserving
mask; ADR 0106, Amendment 2026-10-11). #2123 (open) records the forms the scanner does not mask: spaces around the hyphen,
and `.`, `/` or `_` as the separator. A listed ad is re-imported by the nightly snapshot sync, which runs the redaction on each
record, so a listed ad is masked at its next sync for the forms #2098 covers. The de-listed tail is not backfilled (Klas,
2026-10-11, ADR 0160 amendment). **This is not a weight to balance.** A personnummer on a public, indexed page does not meet
dataskyddslagen 3 kap. 10 § and is Blocker-class (ADR 0160 D9.1). It is a gate (D11). *What is left, and it is stated here
without being measured:* S2-P3 is a reading at one date. After go-live each import can carry a form #2123 does not mask, and
nothing in this ADR measures that continuously. Closing it is #2123's fix.

**W4 — Copies out of reach.**
Search-engine caches, link previews and web archives hold copies that an erasure on our side does not remove. *What is done:*
the 410 and the Search Console and Bing steps in the runbook (Art. 17(2): reasonable steps toward those who hold the address),
`no-store` on our side so an erased ad is never served stale, and metadata built from title, company and dates only, so a
preview carries no free text. *What is left:* what is in those copies, and for how long.

**Beside the four.** The ad is published by the employer, in a source whose terms tell advertisers that its data may be shown
at other actors, and the person named is, in the usual case, named in a role to be contacted about a job. Those facts speak
for a reasonable expectation of display. They do not speak for an expectation of being found by name in a general search
engine, and the proposal does not rest on them (D6, factor b).

**Proposed weighing.** With the safeguards in D5, the objection and erasure paths working as described, and W3 gated by D11,
the interests of the job-seekers and of Jobbliggaren are not overridden by W1, W2 and W4, which are carried as residuals.
This is the proposal that Klas approves or does not.

### D5 — Safeguards

- **At import:** Tier A scrub of e-mail and phone from the text, with a promotion into the typed contact carrier that is never
  published (ADR 0106 D1, A1); the personnummer mask on title and description (#2098). Ads are public only if imported from the
  published source (ADR 0160 D2).
- **On request:** Tier B whole-ad erasure, with the neutral 410 that an ended ad also gets, so an erasure is not broadcast
  (ADR 0160 D3). Art. 21 objections are met in full and no balancing is made against the person (the notice says so).
- **At the page:** no contact block, no organization number, no `RawPayload`; the public DTO's member set is pinned by a
  contract test and a wire test (ADR 0160 D4); the description is plain text, never HTML; metadata from structured fields only;
  `Cache-Control: no-store`; the per-IP rate limit (60 per 60 s, ADR 0160 D5); no log line with title, company or description.
- **Transparency:** the recruiter notice, linked from every public page (D7).
- **After an erasure:** runbook `recruiter-pii-erasure.md` step 2.4a, the Art. 17(2) step: the address is built from the
  confirmed ad ids (our uuid), the 410 is verified anonymously first, then Search Console Removals and Bing, the date is kept in
  the case file and not in the repository, and the reply says what can not be reached.

### D6 — The Art. 6(4) compatibility test, five factors

ADR 0160 D9.2 requires this reasoning. It is written between the purpose for which Arbetsförmedlingen publishes an ad and the
purpose of showing it on an indexable page. Whether Art. 6(4) applies in terms to data taken from another controller's open
dataset, or the five factors only inform the balance under Art. 6(1)(f), is not decided here. The factors are reasoned either
way, which is why they sit beside D4 and do not replace it.

- **(a) The link between the purposes.** Arbetsförmedlingen publishes an ad so that people who might apply can find it. The
  page shows the same ad so that people can find it through a search. The aim is the same; the channel and the audience differ
  (a general search engine, the public, not users of the open interface).
- **(b) The context, and the relationship.** The people named are named by their employer in an ad on a public source. They
  have no relationship with Jobbliggaren. Arbetsförmedlingen's advertiser terms (valid from 2025-12-01) tell advertisers that
  personal data in a published ad may be shown at other actors who fetch ads through the open interface, and require the
  advertiser to hold the contact persons' consent. Those terms support an expectation of display at other actors. They do not
  decide the expectation of being indexed by a general search engine (D4, beside the four). Whether the same ads are already
  indexed at Arbetsförmedlingen was not measured by the drafting session.
- **(c) The nature of the data.** Names, roles and whatever the advertiser wrote; e-mail and phone are scrubbed at import and
  a personnummer is masked. No special-category or criminal-offence field is in the DTO. The free text is not classified, and its
  content in that respect is not measured.
- **(d) The possible consequences.** Findability by name for as long as the ad is listed and in caches after it, the risk of
  unwanted contact, and for a sole trader their name. Reversible on our side by Tier B and the 410, and partly on the search
  engines' side by the removal steps. Not reversible in a copy someone else made.
- **(e) The safeguards.** D5. Encryption or pseudonymisation is not available: the purpose is public display.

**Proposed finding:** the display is justified under the assessment in D4, provided the safeguards in D5 work as described and
the gate in D11 reads 0.

### D7 — Transparency: Art. 14(2)(b), Art. 12 and Art. 14(5)(b)

The data is not obtained from the person, so Art. 14 applies, and the legitimate interests pursued are to be stated
(Art. 14(2)(b)). Individual notice rests on the disproportionate-effort exemption in Art. 14(5)(b), which requires that the
information is made publicly available (ADR 0106 K4: the notice is the price of the exemption, and recruiters are not e-mailed).
The notice text lives in the messages `recruiterNotice` (sv and en), not here, and `security-auditor` signs it. The S2 PR revises
it to say, at least:

1. the purpose: display on a public page that search engines may index for as long as the ad is open;
2. that a contact block is never shown, and that a name in running text can be;
3. that the interest is the job-seekers' and Jobbliggaren's own (the sentence "Intresset är användarens" is struck);
4. the recipients: the public, and search engines;
5. the retention: the public page answers "not available" once the ad closes, and the sentence that contact details are erased
   when the ad leaves search does not extend to a name in the text;
6. that on erasure we ask search engines to remove the address (only because step 2.4a is mandatory).

The privacy policy's paragraph "Kontaktuppgifter i jobbannonser" gets one sentence to the same effect, and the line in
`content-legal.json` that says the service's own interfaces are for signed-in users is corrected. The register row, local file,
is amended to the purpose and basis above and points here. Art. 12(1): the text is concise and in plain language.

### D8 — Art. 35(11): the screening of DPIA #456 §8-B against publication

DPIA #456 (ADR 0090) holds the recruiter-PII risk register at §8-B (R-842-1 to R-842-7) and the Art. 19 recipients at B8. Art.
35(11) asks for a review of whether processing is performed in accordance with the assessment at least when the risk it
represents changes. Reading §8-B against the page, the screening finds:

1. **No new data category and no new field.** The public DTO is a subset of what the signed-in detail already shows. What
   changes is the audience. (Art. 9 in the free text was raised at review and is decided in the Amendment of 2026-10-11.)
2. **A premise of the assessment stops being true.** B8 says there are "no external recipients at all: no external search
   index". From go-live search engines, link-preview fetchers and archives are recipients, each an independent controller for
   its own processing.
3. **Ratings that depend on the audience were rated for signed-in searchers,** and the DPIA's text records no new rating for a
   public one:
   R-842-1 (contact details exposed to full-text search; residual Low × High after Tier A), R-842-3 (a name is searchable and no
   pattern reaches it; Low × High, Tier B only) and R-842-4 (obfuscated or image-embedded contact details; a permanent residual).
4. **R-842-6 (the backup tail) is unchanged,** and STOPP-4 is still open (ADR 0106, Amendment 2026-07-26).
5. **DPIA #456 is not signed for the recruiter-PII processing** (STOPP-3 and STOPP-4 are open). There is no signed
   assessment against which the review could confirm that the processing conforms.

So the change of risk that Art. 35(11) names is there (2, 3). Whether the answer is an addendum to §8-B that takes R-842-1,
R-842-3 and R-842-4 again for a public audience and amends B8, or a new full DPIA under Art. 35(1), is **Klas's decision as
controller, on `security-auditor`'s recommendation.** This ADR does not make it. His approval below records his answer.

### D9 — The licence

The dataset "Platsannonser" is CC0 1.0 (Sveriges dataportal; Arbetsförmedlingen's catalogue), read 2026-10-10 (ADR 0160 D8).
It permits reuse of the text and is not a legal basis for personal data in it (D3).

### D10 — Lapse triggers

This ADR is the single home of the list, and Klas is the named human reader. Nothing detects a trigger automatically: each is
checked by reading this list when the event is proposed or reported. A fired trigger withdraws the conclusion for the widened or
affected scope only, until Klas has taken it again. It withdraws no finding and none of D4's residuals.

1. **Any widening of the public surface:** the S4 sitemap, the S5 catalogue, a second source, an employer profile, or any new
   public page that carries ad text.
2. **A measured personnummer in a listed ad** (a validated count above 0 at any later reading).
3. **A recruiter complaint** about the page.
4. **An Art. 36 contact** (a prior-consultation contact with the supervisory authority, whether we start it or it does).

### D11 — The S2-P3 gate, and where it stands

S2-P3 is a hard gate before go-live and is not waived (Klas waived only the backfill, ADR 0160 amendment). It is two counts
over listed `job_ads` (Active, `expires_at` null or not past, imported from Platsbanken), in the title, the description,
`company_name` **and** `url` (the four values the page prints). The first is a superset pattern over both families of forms: #2098's plain and 12-digit forms and #2123's
spaced-hyphen and `.`, `/`, `_` forms. The second is a date- and check-digit-validated count in SQL, by the same predicate as
`Personnummer.TryParse`. **The gate is the validated count: 0.** The SQL is written so that no cast can fail on a data value
(a cast error echoes the value, which would be an unintended read, CLAUDE.md §9.2 (e)), and only counts are written down. It is
taken after the first nightly snapshot sync since #2120 was deployed, so the earliest reading is the morning of 2026-10-12. The
date, the time and the two counts are recorded on #2090 and in this ADR.

**Readings (counts only).** 2026-10-12 03:54-03:55 UTC, release 1627: listed 39 390, shaped 177, validated 0. 2026-10-12 04:27 UTC, release 1628 (`9ca862013`; `--status` read consistent before and after): listed 39 409, shaped 177, validated 0 in the title, the description, the company name and the link; link host other than Arbetsförmedlingen 0. Reading 3, 2026-10-12 05:15 UTC, release 1628, `--status` read consistent before and after: listed 39 415, shaped 177, validated 0 in the title, the description, the company name and the link; link host other than Arbetsförmedlingen 0. The gate reads 0.

## Alternatives considered

B and C are the counterfactuals the necessity test (D2) needs. They are stated for Klas to confirm, add to or reject when he
approves.

### Alt A — Publish on Art. 6(1)(f) with these safeguards (proposed)
**For:** serves the purpose in D1; keeps the contact block, the organization number and the raw payload out; every remedy
(Tier B, Art. 21, the 410, the removal steps) exists and is tested.
**Against:** carries W1, W2 and W4 as residuals and W3 until #2123 is fixed; depends on the notice being found.

### Alt B — Publish structured fields only, without the description
**For:** removes W1 and shrinks W3, because the free text is where a name or a personnummer is.
**Against:** S3's `JobPosting` markup needs the full description on the page, and a page of fields alone would not serve a
searcher (D2). Not chosen.

### Alt C — Do not publish; keep the ads signed-in only
**For:** no new exposure.
**Against:** the epic's purpose is not met.

### Alt D — Rely on "already published by Arbetsförmedlingen"
**For:** the register's old wording.
**Against:** ADR 0106 K3 calls it the one argument Google Spain forecloses, and it is the opposite of a balanced assessment.
Rejected (D3).

## Consequences

### Positive
- The legitimate-interest assessment exists, with the weights that were missing, before the page goes live, and ADR 0160 D9.2
  has something to point to.
- The notice, the policy and the register can say the same true thing.
- The Art. 35(11) question is put to the controller in the open, with what it rests on.

### Negative and risks
- **The residuals W1, W2, W4** are accepted by the proposal, not removed. A person can still be findable by name for a while.
- **W3 is unmeasured** until S2-P3, and after go-live it is measured only when someone measures it.
- **An unsigned DPIA** sits under a processing whose audience changes (D8).
- **The assessment is as good as its facts.** The 22 % is a sample of 100 ads from 2026-07-13. Whether the ads are already
  indexed at Arbetsförmedlingen and what the free text holds in Art. 9 terms were not measured.

## Implementation

Ships under #2090 S2 with ADR 0165 and the three amendments (ADR 0053, 0017, 0160).

- `messages/{sv,en}/content-legal.json`: the `recruiterNotice` revision (D7), the privacy-policy sentence, the corrected line.
- `docs/runbooks/recruiter-pii-erasure.md`: step 2.4a (in the S2 PR).
- `docs/runbooks/gdpr-processing-register.md` (local, ADR 0072): the JobTech row's purpose and basis, pointing here. Edited in the
  main copy before `agents-done`.
- The S2-P3 reading, recorded on #2090 and entered in D11.
- Whether reply template B1 may carry one sentence that we have asked the search engines to remove the address is Klas's
  decision, and is taken only once step 2.4a is done.

## Sign-off

**Controller approval:** Klas Olsson, 2026-10-12, in the session's chat: the conclusion in D4 and D6 is approved. D8: an addendum to DPIA #456 §8-B, not a new full DPIA (written 2026-10-12, its text approved by Klas 2026-10-12 in reply to an explicit question, appended to the DPIA, local). This approval closes ADR 0106 K3.
**Search-engine properties:** Klas confirmed in the same chat that Google Search Console and Bing Webmaster Tools are both verified; he gave no date, and asked that it be recorded so. Measured 2026-10-12, public data only: `jobbliggaren.se` carries a `google-site-verification` DNS TXT record, which is a domain property; no Bing meta tag or `BingSiteAuth.xml` is served, so Bing's route is not measured.
**Signature:** `security-auditor`, 2026-10-12: signs D1–D11 and the revised `recruiterNotice` and
privacy-policy paragraph (sv and en) as pinned as signature 3 by `content-legal-signed-copy.test.ts`.
It does not cover the Amendment 2026-10-11: that Blocker stands with its grade, overridden by the
controller. The signature is given for a merge on 2026-10-12; it lapses with any D10 trigger or a
trigger of that Amendment, and does not carry over to a later change of the signed text.

## Amendment 2026-10-11 — Art. 9 in the free text: the controller's decision (Klas)

**The finding (kept, with its grade).** At the review of PR #2131 `security-auditor` raised a GDPR **Blocker**: ads for personal
assistance can describe the person who is to receive the assistance (a first name, an age, a place, a diagnosis), which is health
data about a third party; Art. 6(1)(f) is not a ground for it and she saw no Art. 9(2) ground (9(2)(e) needs the data subject to
have made it manifestly public, and the advertiser is often an assistance provider or a municipality). Her recommendation was to
exclude at least the occupation group Personliga assistenter from the single publication predicate (#2133).

**What is known and what is not.** Nothing here is a count of named persons. The only reading is vocabulary, counts only
(CLAUDE.md §9.2 (a)), box read 2026-10-11 about 11:50 UTC: 41 548 listed ads; Personliga assistenter `sq3e_WVv_Fjd` 2 048
(887 with a title of the form "assistent till/åt", 1 385 with a health word in the text, 25 in the title); Elevassistenter
`XW9L_tA9_WaX` 208 (52; 95); Behandlingsassistenter och socialpedagoger m.fl. `BWwk_fYX_S5B` 382 (23; 170); outside those groups
246 such titles and 136 titles with a health word. These are upper bounds on vocabulary. **How many ads name a person, and how
many of those carry health data about them, is not measured, by her or by the drafting session.**

**The decision.** Klas, as controller, on 2026-10-11 (in the session's chat, in reply to the escalation): the ads are public at
Arbetsförmedlingen, so **no occupation group is excluded**; the page shows every listed ad as published, and no further
exclusion is built until someone asks for a change. #2133 is closed unbuilt. Its
design stays the remedy if a trigger below fires: a named set of groups next to `PublishedSource` in `JobAdPublication`, so one
predicate serves every consumer.

**What this is, and is not.** It is the controller's override of a `security-auditor` GDPR Blocker (Art. 5(2) record). It is not
an accepted-risk route under CLAUDE.md §9.6: the bearers are third parties, so the bound in route (3) does not hold. It
**withdraws the remedy only**: the finding and its grade stand, `security-auditor` has not signed this part and does not by this
amendment, and an accepted risk does not become measured by being accepted. D6(c) and D8 item 1 are read with this amendment.

**Triggers that reopen it (home: this ADR and #2090; reader: Klas):** (1) any request or complaint, from a person or an
authority, that names an ad in these groups or says it holds health data (the single ad leaves through Tier B and the 410, ADR
0160 D9.3, and the exclusion in #2133 is built); (2) a counts-only measurement of named persons or ages in the text, if Klas
asks for one, that finds a non-trivial number; (3) the public copy being served to a bearer of a kind none of the
three bearer-absence readings covers (a new register of accounts, sends or readers).

## References

- ADR 0160 D4, D8, D9 · ADR 0165 · ADR 0106 (K3, K4, D1, D4, D5, A1, the amendments of 2026-07-26, 2026-10-10 and 2026-10-11) ·
  ADR 0087 D8(c) · ADR 0090 (DPIA #456) · ADR 0101 · ADR 0071 · ADR 0154
- DPIA #456, `docs/research/2026-07-03-dpia-456-historik-profilering-scb.md`, §B3 (risk register) and §B8 (recipients) (local)
- `docs/runbooks/recruiter-pii-erasure.md` §2.3, §2.4, §2.4a · `docs/runbooks/gdpr-processing-register.md` (local)
- `docs/reviews/2026-10-11-2090-s2-plan-cto.md` and the `security-auditor` plan read (`docs/reviews/2026-10-11-2090-s2-plan-*.md`,
  local) · `docs/reviews/2026-07-13-842-erasure-contract-cto-rebind.md` (K3 and K4 as first written, local)
- The GDPR articles as cited: Art. 5(1)(a), (c), 5(2), 6(1)(f), 6(4), 12, 14(2)(b), 14(5)(b), 17(1), 17(2), 19, 21, 35(1), 35(11),
  36; dataskyddslagen 3 kap. 10 §; Google Spain, C-131/12
- Google Search Central, job posting structured data (updated 2026-09-08, read 2026-10-11):
  https://developers.google.com/search/docs/appearance/structured-data/job-posting
- #2090 · #2091 · #2098 · #2123 · #841

## Amendment 2026-10-17 (#2090 S3, ADR 0171) — the record is made true (Art. 5(2)); approved by Klas 2026-10-17, signed by `security-auditor` 2026-10-17

D1–D11 and the earlier amendment stand and nothing above is rewritten. S3 puts a `JobPosting` data block on the listed `/jobb/<uuid>` page (ADR 0171). The block is built
from the anonymous read the page already makes, with the description HTML-escaped and a pinned key set (ADR 0171 D4). This amendment makes the record say what the page does.
It is made on `security-auditor`'s M2 of her plan read, `docs/reviews/2026-10-17-2090-s3-plan-security-auditor.md` (local).

**(i) D5 and W4: what "metadata from structured fields only" covers.** D5's "metadata from structured fields only" and W4's "a preview carries no free text" cover link
previews (OpenGraph and meta tags). The `JobPosting` data block carries the full description to search engines by design, as D2 foresaw when it rested necessity on S3's
markup.

**(ii) W4, what is left.** A copy shown in a search engine's job feature, removed by the 410 and by `validThrough`. Google states that the jobs experience can lag
("Users can still access the page through the jobs experience on Google even though the job has expired", Google Search Central, job posting structured data, page dated
2026-09-08, read 2026-10-17).

**(iii) D10 gains three triggers,** so that the list keeps its single home. They continue the numbering of D10:

5. Any **push** of a posting URL or its content to a third party: the Indexing API `URL_UPDATED`, an XML or job feed to an aggregator, or a Google partner submission.
6. A `JobPosting` on **any page other than** the listed `/jobb/<uuid>`.
7. A member **outside the pinned key set** of ADR 0171 D4, or any value the anonymous read does not carry.

**(iv) D7's recipients line stands.** "The public, and search engines" covers Google for Jobs and Bing in their job features; "andra" in the notice covers aggregator copies.
The `recruiterNotice` text is **not** changed (Klas's choice, 2026-10-17). How many aggregators ingest the markup is **not measured**.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-10-17, in the session's chat, to `security-auditor`'s escalation relayed verbatim: "Ja, ingen trigger (Rek.)" (trigger 1 does not
fire for S3) and "Ja, godkänt (Rek.)" (this amendment).
**Signature:** `security-auditor`, 2026-10-17, on her scoped re-check of PR [#2160](https://github.com/klasolsson81/jobbliggaren/pull/2160) at head `144fda24c`: signs this amendment, points (i)–(iv) and D10 triggers 5–7, read with ADR 0171 D4 as delivered — the description HTML escaped per text run before any tag is wrapped and emitted only in the tag set `p`, `ul`, `li`, `br`; `hiringOrganization` as `{@type, name}` only; `jobLocation.address` as `addressLocality`, `addressRegion` and `addressCountry` only; no `url`. It does not re-sign D1–D11, which her signature of 2026-10-12 covers, and it does not cover the Amendment 2026-10-11, which she has not signed. It lapses with any D10 trigger, 5–7 included, and with any change to this amendment's text or to ADR 0171 D4's key set or escaping; the edit that writes this line and marks the amendment Accepted does not reopen it.

ADR 0166 remains **Accepted** for D1–D11; this amendment is **Accepted** (approved by Klas and signed by `security-auditor`, both 2026-10-17).

## Amendment 2026-10-18 (#2090 S4, ADR 0174) — the D10 re-take for the job sitemap; approved by Klas 2026-10-18, signed by `security-auditor` 2026-10-18

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 1 names "the S4 sitemap", so it fires for S4 by its own text and there is nothing to interpret. The
conclusion is withdrawn **for the sitemap only**: the public list of every listed address, and the systematic discovery it produces. The page keeps its conclusion. The signatures of
`security-auditor` of 2026-10-12 and 2026-10-17 lapse "with any D10 trigger", by their own words; read with D10's scope rule, that lapse withdraws nothing from the page. Klas took the
conclusion again for the sitemap on 2026-10-18 (sign-off below). This amendment is the single home of the legal outcome for the sitemap: ADR 0174 D8 points here and does not restate it.
It follows the order of `security-auditor`'s section 1, and her M1–M3 and m1–m4, in her plan read of 2026-10-18 (`docs/reviews/2026-10-18-2090-s4-plan-security-auditor.md`, local). The merge
waits for her signature. Without it the processing would rest on a withdrawn conclusion, and the notice's "Vi har vägt de intressena mot dina rättigheter" would be untrue for it
(Art. 5(1)(a), 12(1), 14(2)(b)).

**(i) D1: unchanged,** and applied to the sitemap as written. The purpose is the same.

**(ii) D2, necessity: re-taken.** D2 listed "No sitemap before S4" among the measures that met necessity. It is replaced and not deleted. The replacement is the sitemap's own minimisation:
`loc` only; membership from `JobAdPublication.IsListed` only; no time of any kind; pull only (ADR 0174 D2, D3, D8).
- *Why a sitemap is needed.* No public, crawlable page links to a job page before S5. `security-auditor` grepped `src/` on 2026-10-18: outside the signed-in app the only job link is the
  `/gast` demo's `/gast/jobb/…`, and `robots.txt` disallows it. Without a sitemap, D1 is not met at scale.
- *Alternatives.* No sitemap: the purpose is not met. A sitemap of recent ads only: it would confine W5 to early erasures, but older open ads would have no way in until S5, and its effect
  on search is not measured; she does not require it. The Indexing API: more intrusive, and it fires trigger 5.

**(iii) D4: W1, W2 and W4 are re-weighed at full scale, and W5 is new.** With a sitemap, being findable by name is the expected case within days, and no longer an incidental one. W3 is
handled by (ix).
- *W1 and W2.* A name in running text, and a sole trader's company name, become searchable at scale and quickly. Arbetsförmedlingen's own `robots.txt`, read 2026-10-18, admits crawlers to
  `/platsbanken/annonser/` except two named bots and names no ad-level sitemap, so our copy may become the more discoverable copy of a recruiter's name. Whether Google indexes individual
  Platsbanken ads is **not measured**, and neither is how large a share of the listed ads Google will index.
- *W4.* The same text, unscrubbed, is available in bulk through Arbetsförmedlingen's open API, so the list adds little to bulk harvesting. A copy in a cache or an archive stays out of reach.
- **W5 — The erasure inference, at scale.** ADR 0160 D3 recorded a measured limitation, not an acceptance and not a graded finding, and it stays one. What S4 changes:
  1. enumeration of the listed ads becomes complete and free;
  2. an erased ad's drop from the list is visible by comparing two reads taken minutes apart;
  3. anyone who archives the sitemap can make the comparison later, against Arbetsförmedlingen's open historical dataset, and not only against its live API before the ad's deadline;
  4. ads erased by one request drop out in the same tick, and the name they share points at the person who asked.

  What does not change: the list cannot tell an ended ad from an erased one. Our list follows Arbetsförmedlingen's own removals within the 10-minute stream, so only an early drop,
  relative to Arbetsförmedlingen, carries the signal. Joining our id to Arbetsförmedlingen's ad still needs one page read while the ad is listed: the link to Arbetsförmedlingen is on the
  page and never in the sitemap, the wire or the `JobPosting`. Matching on the ad text joins them too, so the join is no protection to rely on. The design changes that would reduce the
  inference are worse. Keeping an erased URL listed contradicts Art. 17(2) and ADR 0160 D6, and updating the list less often gains nothing, because an erasure usually comes days before
  the deadline. No design change is required.

  *What is done:* `loc` only; no time of any kind; ids in id order; no Arbetsförmedlingen id anywhere; the identical 410; the drop within the hard bound.
  *What is left:* the inference, for an observer who joins and compares.

**(iv) D5 gains S4's safeguards:**
- the minimisation in (ii);
- the hard 15-minute bound: the API judges the snapshot's age when it is read and refuses an older one, a failed tick never re-stamps it, the web caches nothing, every answer is `no-store`,
  and there is no CDN (ADR 0050, Amendment 2026-08-04);
- the new rate limit, `public-job-ad-listed-ids`, 6 per 60 s per client address, approved by `security-auditor` on 2026-10-18;
- the runbook step, `docs/runbooks/recruiter-pii-erasure.md` §2.4a, step 2: it checks that an erased address has left the sitemap, and a 503 never counts as a reading.

**(v) D6(d), the possible consequences, is updated** to the expected case and to W5. The window in which an erased address can still be listed is at most 15 minutes, and the page answers
410 from the moment of erasure. The list carries an address and not the ad, so a crawler that follows it in that window gets the 410. Art. 17(1) is met by `JobAd.Erase`, and Art. 17(2) by
the drop within the bound and §2.4a. What is left is W5.

**(vi) D7: no change.** The notice ("sökmotorer kan indexera den … kan hittas via en sökmotor"; "Mottagare är därför allmänheten och sökmotorerna") and the privacy-policy sentence stay true,
and the `recruiterNotice` is not changed. Its sentence "Vi har vägt de intressena mot dina rättigheter" is true for the sitemap from Klas's approval below, so the merge cannot come before it.

**(vii) D8: a second addendum to DPIA #456 §8-B,** and not a new full DPIA (Klas, answer 2). The addendum of 2026-10-12 rated R-842-3 Med × High on the assumption that discovery is
incidental, and R-842-4 High × High as the residual, and it recorded no determination under Art. 36(1). The second addendum is a local file, written in the main copy by the driving session
on these terms:
1. R-842-3's likelihood is taken again for systematic discovery (`security-auditor`'s reading: High).
2. R-842-9, the W5 inference, is added at Low × Med.
3. R-842-8's stock is taken from the reading in (ix).
4. The Art. 36(1) determination: **this is not a high risk in that sense, so no prior consultation with IMY is owed.** The reasons are that these are professional-role contact details,
   published by the employer, who under Arbetsförmedlingen's terms must hold the contact person's consent (that consent is not our legal basis, D3); that the details are open at the
   source; that Art. 21 is met in full; and that Tier B, the 410 and the removal requests are in place. On those reasons the severity of R-842-3 and R-842-4 is re-taken to Med. Had Klas
   kept High × High, prior consultation would have been owed before S4 went live, and the question would already have applied to the public page.
5. The Art. 9 row is untouched.

**(viii) D10.** Trigger 1 fired for the S4 sitemap, and Klas took the conclusion again for the sitemap on 2026-10-18. This withdraws no finding and none of D4's residuals. Two triggers are
added, continuing the numbering after the amendment of 2026-10-17 (triggers 5–7):

8. A sitemap entry with any element besides `loc`, or a `loc` that is not the page's canonical.
9. Membership of the sitemap from anything other than `JobAdPublication.IsListed`, or a list answer served older than 15 minutes: the bound raised, made configurable, or a cache put in
   front of it.

**Trigger 5 is not fired by S4** (Klas, answer 3). A sitemap that crawlers pull is publication and not a push "to a third party": we send nothing to anyone. Klas's manual submission of the
index address in Search Console, or in Bing's sitemap tool, is also outside the trigger. It carries no posting URL and no content, it goes to recipients that D7 already names, and it
repeats what `robots.txt` already says. Inside the trigger stay Bing URL Submission, IndexNow, the Indexing API, the Search Console API and any automated ping. Pull only also keeps this the
search engines' own collection and not a transmission by us (Chapter V); a push would need its own Chapter V reading.

**(ix) D11: the merge-day reading (W3).** D4 calls W3 a gate, ADR 0160 D9.1 puts a personnummer on the public page in the Blocker class, and the sitemap makes the whole listed stock a
crawl target. The last reading was 2026-10-12 05:15 UTC (39 415 listed, validated 0). S4 takes a fresh S2-P3 reading on the day of the merge: the same query, counts only, before
`agents-done`. The validated count must be 0, and it is recorded in two places: here, and in the record table of `docs/runbooks/public-job-page-publication-count.md`. A count above 0 fires
trigger 2, and S4 stops.

**The merge-day reading (counts only).** 2026-10-18 01:27 UTC, release 1636 (`d7b242b12`), `--status` consistent, the same query blob as the earlier readings (`8c02e37`): listed 42 223, shaped
231 (all in the description), **validated 0** in the title, the description, the company name and the link; link host other than Arbetsförmedlingen 0. The gate reads 0. If the merge slips
past that UTC day, the reading is taken again before it.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-10-18, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-10-18-2090-s4-plan-security-auditor.md`, relayed verbatim by
the driving session through AskUserQuestion). His four answers, quoted without edits:
1. "Ja (Rek.)": the re-take of this ADR's conclusion for the sitemap, as (i)–(ix) list it.
2. "Ja, andra tillägget (Rek.)": a second addendum to DPIA #456 §8-B and not a new full DPIA, on the Art. 36(1) determination and the ratings in (vii).
3. "Ja, ingen trigger 5 (Rek.)": S4 does not fire trigger 5, on the reading in (viii).
4. "Ja, behåll (Rek.)": outside S4, the signed-in page keeps showing an ended ad while an erased ad answers 410. It is recorded in the ADR 0106 amendment of the same date and does not
   decide whether S4 can merge.

**Signature:** `security-auditor`, 2026-10-18, on her scoped re-check of PR [#2168](https://github.com/klasolsson81/jobbliggaren/pull/2168) at head `e7cf4bdbb`: signs this amendment, items (i)–(ix), D10 triggers 8 and 9 and the trigger-5 reading in (viii), read with ADR 0174 D1–D6 as delivered and with the second addendum to DPIA #456 §8-B as Klas approved its text on 2026-10-18 (local): every sitemap entry carries `loc` and nothing else, and a job entry's `loc` is the page's canonical from `publicJobAdUrl`; membership is from `JobAdPublication.IsListed` only; the API refuses a snapshot older than 15 minutes or stamped more than 5 seconds ahead of its clock, a read that fails or exceeds the ceiling publishes nothing, and a read that began earlier never replaces one that began later; every answer of `listed-ids` and of the four sitemap files is `no-store`, and the web caches nothing; the wire is exactly `ids`; `public-job-ad-listed-ids` allows 6 per 60 s per client address; nothing is pushed to anyone. It renews, for the page scope, her signature of 2026-10-12 (D1–D11 and signature 3; the notice is unchanged) and her signature of 2026-10-17 (the S3 amendment). It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override. It lapses with any D10 trigger that fires after it, 5, 8 and 9 included (trigger 1's "the S4 sitemap" is the firing this amendment answers), and with any change to this amendment's text, to the properties above or to that addendum; a merge-day reading appended to (ix) under its own rule does not reopen it unless its validated count is above 0, which is trigger 2. The edit that writes this line and marks the amendment Accepted does not reopen it.

ADR 0166 remains **Accepted** for D1–D11 for the page; this amendment is **Accepted** (approved by Klas and signed by `security-auditor`, both 2026-10-18).

## Amendment 2026-10-18 (#2090 S5, ADR 0176) — the D10 re-take for the public catalogue; approved by Klas 2026-10-18, signed by `security-auditor` 2026-10-18

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 1 names "the S5 catalogue", so it fires for S5 by its own text and there is nothing to interpret. The
conclusion is withdrawn **for the catalogue only**: the public paginated list of every listed ad's title and employer, and the reach it gives a reader. The page and the sitemap keep their
conclusions. The signature of `security-auditor` of 2026-10-18 for the sitemap lapses "with any D10 trigger that fires after it", by its own words; read with D10's scope rule, that lapse
withdraws nothing from the sitemap or the page, and it is renewed in the Signature below. Klas took the conclusion again for the catalogue on 2026-10-18 (sign-off below). This amendment is
the single home of the legal outcome for the catalogue: ADR 0176 D13 points here and does not restate it. It follows the order of `security-auditor`'s section 1, and her M1–M3 and m1–m6, in her
plan read of 2026-10-18 (`docs/reviews/2026-10-18-2090-s5-plan-security-auditor.md`, local). The merge waits for her signature. Without it the processing would rest on a withdrawn conclusion, and the notice's "Vi har vägt de intressena mot dina rättigheter" would be untrue for the
catalogue (Art. 5(1)(a), 12(1), 14(2)(b)).

**D1: unchanged,** and applied to the catalogue as written. The purpose explicitly names a search "for the work or the employer". The employer column serves that purpose.

**D2, necessity: re-taken.**
- *Why the catalogue is needed.* After S4, crawlers find job pages through the sitemap. Two things are still missing: a visitor without an account has no way to browse open ads, and no public
  page links to a job page. D1's "without an account, and … a place such a search lands" is therefore met for crawlers only.
- *The catalogue's own minimisation:*
  - six row members;
  - no free text or excerpt;
  - no `Url` and no Arbetsförmedlingen id;
  - no deadline;
  - no filter, sort or search;
  - content classified per request;
  - the list in `data-nosnippet`;
  - no row value and no count in the title, meta, OpenGraph or Twitter tags.
- *Alternatives the amendment names:*
  - the sitemap alone: the human and link path is not met;
  - titles without the employer: fails D1's "employer";
  - an excerpt: W1 on hub pages;
  - `noindex`: weighed under W4 below, and not required;
  - behind sign-in: not public.

**D3: unchanged.**

**D4, the weights:**
- **W1: unchanged by S5.** The catalogue carries no free text. Its links to every job page add no likelihood beyond what S4 made systematic.
- **W2: re-weighed at hub scale.** The employer name is the catalogue's main personal datum, 20 to a page, on indexable URLs. Measured on 2026-10-18 at 12:57 UTC, counts only, on the box:
  0 of the 41 860 listed ads that carry an organization number carry a personnummer-shaped one. The 410 listed ads without an organization number are of unknown kind, so the stock of sole
  traders is at most 410 of 42 270. What the catalogue adds is a second, transient URL per name, not a new datum: a page's rows move every tick. Rows are kept out of snippets and AI answers
  on both engines. *Left:* both engines still index the marked text, so a list URL can match a name until the next recrawl.
- **W3:** handled by D11.
- **W4: re-weighed.**
  - *Done:* snippet and AI-answer copies are suppressed. Link previews carry no row, because the OpenGraph image is the shared one and the description is static.
  - *Left:*
    - the index association until recrawl;
    - web-archive snapshots of list pages, which are a dated, permanent list of titles and employers and lie out of reach;
    - bulk harvesting, to which the catalogue adds little: the same title and employer are in Arbetsförmedlingen's open API.
- **W5 at catalogue scale.** What S5 changes:
  1. We offer the join from our id to title, employer, kommun or län and publication date, without a page read. That is 20 ads per request, so about 2 112 requests cover the whole set,
     against about 42 000 page views.
  2. An erased ad is absent from its catalogue page at once.
  3. Newest-first puts ads published together on one page, so ads erased by one request can vanish together from that page.
  4. The ad's publication date is public per row. It was already on the page.

  What does not change:
  - The list cannot tell an ended ad from an erased one.
  - Only an early drop, relative to Arbetsförmedlingen, carries the signal.
  - No Arbetsförmedlingen id and no `Url` appear anywhere on the catalogue.
  - **S4's sentence "Joining our id to Arbetsförmedlingen's ad still needs one page read" stays true of Arbetsförmedlingen's id. It is no longer true of the payload that names a person.** This
    amendment says so, so that S4's sentence is not read as covering the catalogue.

  The design changes that would reduce the inference are worse: content held in the snapshot would serve an erased ad's title and employer for up to 15 minutes, against Art. 17(1);
  back-filling rows does not hide an absence; and dropping the employer fails D1. No design change is required. Measured on 2026-10-18, **0 ads have ever been erased**, so W5 has no data
  subject yet and the rating is for the first erasure onward.

  *Done:* six members; content per request through `IsListed(now)`; the identical 410; no `asOf` anywhere; no Arbetsförmedlingen id. *Left:* the inference, now cheaper.

**D5 gains S5's safeguards:**
- the six-member DTO, pinned by a contract test and a wire test;
- content per request;
- membership, order and count from the one snapshot, within the 15-minute bound and the 5-second future tolerance;
- `no-store` on every answer;
- the policy `public-job-ad-catalogue`;
- `data-nosnippet` on the list (the wrapper also holds the count line and the pager, which is a stated delta against her plan-read condition that it be a `div` around the `<ol>` only);
- no row value and no count in metadata, and no JSON-LD;
- plain anchors on rows, and nothing that links to `/lediga-jobb` prefetches;
- no log line carrying a title, an employer or an id.

**D5's transparency line is stated as delivered** (her m1). D5 says the recruiter notice is "linked from every public page". As delivered, the notice is linked from the job page
(`public-job-ad.tsx:98`) and from the privacy policy (`integritet/page.tsx:77`), which every page's footer links (`site-footer.tsx`). The catalogue carries no ad text and no notice link.
The line was not true as delivered when it was signed on 2026-10-12, and this corrects the record (Art. 5(2)). Art. 14(5)(b) asks that the information be made publicly available, and it is.
No code changes, and `DESIGN.md` §8 is unchanged. The erasure runbook (`docs/runbooks/recruiter-pii-erasure.md` §2.4a) gains two sentences and no new check step: the
catalogue needs no check, because each row is classified at request time (an integration test pins it) and a row's position is not addressable; and "what cannot be reached" gains a search
engine's index copy of a list page, refreshed at its next crawl, whose rows are not quoted in snippets (her m4).

**D6:** (c) unchanged. (d) updated by W2, W4 and W5 above. (e) is D5. ADR 0160 D6 is read correctly: "now" holds for content, and order and count are list answers at most 15 minutes old.

**D7: no change,** and both texts were measured. The notice's "Annonsen visas också på en publik sida … Mottagare är därför allmänheten och sökmotorerna" and the policy's "Annonserna visas
också på en publik sida som sökmotorer kan indexera" stay true. The categories (title, employer) and the recipients are unchanged. The policy's organization-number paragraph
(`content-legal.json:128`) already addresses a sole trader ("Står ditt eget personnummer som organisationsnummer, eller förekommer du i annonsen …"). The notice's "Vi har vägt de intressena
mot dina rättigheter" becomes true for the catalogue only at Klas's approval, so the merge cannot come before it. Signature 3's pinned text does not change.

**D8: a third addendum to DPIA #456 §8-B,** and not a new full DPIA (Klas, answer 2). The second addendum's R-842-9 rests on "Joining our id to Arbetsförmedlingen's ad needs one page read
while the ad is listed" (`dpia-456 …:1166`), which the catalogue removes for the naming payload. Separately, the DPIA has never carried a row for W2, and W2 is the catalogue's main datum:
both addenda rate only "The recruiter". The third addendum is a local file, written in the main copy by the driving session on these terms:
1. R-842-9 is re-taken for the catalogue. `security-auditor`'s reading: **Med × Med**. The join that names costs one catalogue walk, and 0 erasures have been measured to date.
2. A new **R-842-10**: a sole trader's name in `company_name`, on the page, in `hiringOrganization` and in the catalogue. Her reading: **Low × Med**, with a stock of 0 of the 41 860 listed
   ads that carry an organization number and at most 410 unknown (2026-10-18, 12:57 UTC).
3. The Art. 36(1) determination is re-confirmed: **not a high risk, so no prior consultation with IMY is owed.**
4. R-842-3, R-842-4 and R-842-8 are unchanged, because the catalogue carries no free text.
5. The Art. 9 row is untouched.

Klas approved the **form** of the addendum on 2026-10-18 (answer 2), and its **text** the same day ("Ja (Rek.)"), with `security-auditor`'s corrections (a)–(d) applied (her M3).

**D9: unchanged.**

**D10.** Trigger 1 fired for the S5 catalogue, and Klas took the conclusion again for the catalogue on 2026-10-18. This withdraws no finding and none of D4's residuals. Three triggers are
added, continuing the numbering after the amendments of 2026-10-17 (5–7) and 2026-10-18 for S4 (8–9):

10. A catalogue row member outside the six, or any other ad value anywhere on a catalogue page. Also: a row value or the count in the page's title, meta, OpenGraph or Twitter tags, or the
    list rendered without `data-nosnippet`.
11. A catalogue row whose content is not read and classified through `JobAdPublication.IsListed` at request time. That covers content from the snapshot, any process or Next cache, ISR, a
    static render, a CDN, or a hand-written copy of the predicate.
12. Catalogue membership, order or count from anything other than the listed-ad snapshot that serves the sitemap, within its bound. Also: a filter, sort, search or place parameter on the
    catalogue. A place as a path is a new public page, which is trigger 1.

The readings recorded with them:
- **Trigger 5:** the catalogue pushes nothing. Klas's manual "Request indexing" of `/lediga-jobb` in Search Console, or submitting it in Bing's tool, is outside the trigger on S4's reasoning:
  the engine fetches the page itself, and the submission goes to recipients D7 already names. An API, IndexNow or automated submission stays inside the trigger.
- **Trigger 6:** not fired. The catalogue carries no JSON-LD, and the group test pins JSON-LD to one file.
- **Trigger 8:** not fired. The entry is `loc` only, and its `loc` is page 1's canonical from `publicCatalogueUrl`. A test pins the two as equal.
- **Trigger 9:** read as governing membership of the **job parts**. The pages part is a fixed list of site pages carrying no ad, and the hub is one of them. Read literally, the 14 marketing
  URLs would already fire it.

**D11: the merge-day reading (W3).** D11 is condition (1) of the conclusion being re-taken, and a reading is dated. The catalogue puts every listed title and employer on crawlable list pages
without a page read. The last reading was 2026-10-18 01:27 UTC (42 223 listed, validated 0), and new imports arrive continuously: nothing measures W3 continuously. S5 takes a fresh S2-P3
reading on the day of the merge: the same query blob (`8c02e37`), counts only, on the merge's UTC day, before `agents-done`. The validated count must be 0. It is recorded in two places: here,
and in the record table of `docs/runbooks/public-job-page-publication-count.md`. A count above 0 fires trigger 2, and S5 stops. If the merge slips past that UTC day, the reading is taken again.

**The merge-day reading (counts only).** 2026-10-18 at 17:12 UTC, query blob `8c02e37`, on release 1641 (`c14ac57a1`), `--status` consistent before (17:12:17Z) and after (17:12:44Z): listed 42 295, shaped 231 (all in the description), **validated 0**, link host not Arbetsförmedlingen 0.

**What the signature reads with** (her section 2). She signs the S5 amendment at her scoped re-check of the S5 PR's final head, read with ADR 0176 as delivered and with the third DPIA addendum
as Klas approves its text. The delivered properties:
- **The row.** Exactly six members, pinned by a contract test and a wire test, and its `id` is a lower-case GUID. The 200 body has exactly five keys. There is no `asOf` or stamp on the wire or
  on the page.
- **Content per request.** Every row's content is read per request through `JobAdPublication.IsListed(now)`, never from the snapshot or any cache. An ad erased after the sample is absent from
  its page at once (Testcontainers).
- **Membership, order and count.** They come from the one snapshot that also serves the sitemap, within its bound. A missing or stale snapshot is a 503. A failed read publishes neither view,
  and neither does a read over the ceiling.
- **Caching.** `no-store` is on the API's 200, 400, 404, 429 and 503, and on the web's 200, 404 and 500. The web caches nothing: no ISR, no static render, no `generateStaticParams`, no fetch
  revalidation.
- **Rate limit.** `public-job-ad-catalogue` allows 60 per 60 s per relayed client address. It is its own policy, never shared and never per user.
- **The page.** The list is in a `div data-nosnippet`. No row value and no number appear in the title, meta, OpenGraph or Twitter tags, and there is no JSON-LD. `sida` is the only parameter
  read. The canonical, the pager links and the sitemap entry all come from `publicCatalogueUrl`. Row links are plain anchors, and nothing that links to `/lediga-jobb` prefetches.
- **Logging.** No log line on either path carries a title, an employer or an id.
- **No push.** Nothing is pushed to anyone.

**The build conditions it also reads with** (her section 7):
1. The content read composes `JobAdPublication.IsListed(now)` in LINQ. If measurement M4 shows `Contains` does not translate, the port's Infrastructure implementation is `FromSql` with an
   interpolated, parameterised `= ANY(…)`, with `.Where(JobAdPublication.IsListed(now))` composed over it; never `FromSqlRaw` with concatenation (area 7, a Blocker) and never a hand-written SQL
   copy of the predicate (trigger 11). A narrow projection only, and the entity is never materialised (`RawPayload`).
2. The ceiling or a failed read publishes neither view, and S4's sampler tests run against the widened read.
3. `EnableSensitiveDataLogging` appears nowhere in `src/` (grep), the handler logs nothing, and the new web modules have no `console` call; their thrown errors carry no body or value.
4. The catalogue fetcher relays only `pickForwardedHeaders`, so no `Cookie` and no `Authorization` reach the API, and a test pins the key set.
5. Scope: no new PII field, recipient, sub-processor, transfer, migration, package, `deploy/` diff or ACL change. Edge exposure is unchanged (Caddy proxies only `web:3000`).

**Her S4 signature, and its renewal.** Her signature of 2026-10-18 for the sitemap (above, in the S4 amendment) does not survive as written, and does not need to. It lapses by its own words on
two grounds: it "lapses with any D10 trigger that fires after it", and trigger 1 fires now; and it is "read with ADR 0174 D1–D6 as delivered", and S5 changes D1 (the projection widens to
`(Id, PublishedAt)` and a second view is added) and D3 (15 URLs in the pages part). Read with D10's scope rule, that lapse withdraws nothing from the sitemap or from the page. She **renews** it
in the same signature, for the sitemap and page scope, on two conditions:
- S4's tests pass unchanged. The pages part's 14 becoming 15 is a stated change. *A stated delta (the CTO's triage):* the snapshot's factory now takes rows, so only the arrange lines of
  `ListedJobAdSnapshotTests.cs` and `GetListedJobAdIdsQueryHandlerTests.cs` change, `git diff -U0` shows no `Should*` line touched, and every other S4 test file is byte-identical.
- The S4 properties are re-verified at the S5 head: every entry is `loc` only, and a job entry's `loc` comes from `publicJobAdUrl`; membership comes from `IsListed` only; the two-edged bound
  holds; a failed read or a read over the ceiling publishes nothing, and compare-and-swap is kept; the wire is exactly `ids`; the policy is 6 per 60 s; nothing is pushed.

Through that renewal, her signatures of 2026-10-12 and 2026-10-17 are renewed again for the page. None of these covers the Amendment 2026-10-11 (Art. 9).

**Condition: one PR.** The snapshot widening is a preparatory commit inside the S5 PR and never merges ahead of it. Otherwise the sitemap's delivered D1 would change with no signature that
reads it.

**Other readings.**
- **The Amendment 2026-10-11 (Art. 9).** None of its three triggers fires with S5: no complaint, no measurement asked for, no new register of bearers. Titles appear in rows, but each title is
  already the job page's `<title>`. Her Blocker stands with its grade and remains unsigned. Its remedy (#2133) would reach the catalogue with no catalogue change, because both reads use
  `IsListed`.
- **Hubs (stage B).** Each hub is a new public page and fires trigger 1 by its own wording. W5 at kommun scale is that review's, not this one's.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-10-18, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-10-18-2090-s5-plan-security-auditor.md`, relayed verbatim by the
driving session through AskUserQuestion). His answers, quoted without edits:
1. "Ja (Rek.)": the re-take of this ADR's conclusion for the catalogue, as D1–D11 above list it, including the trigger-5 reading in D10.
2. "Ja, tredje tillägget (Rek.)": a third addendum to DPIA #456 §8-B and not a new full DPIA, and no Art. 36 prior consultation, on the ratings in D8.
3. "Ja (Rek.)", the same day, to her escalation in the PR review (`docs/reviews/2026-10-18-2172-security-auditor.md`): the addendum's text, with her corrections
   (a)–(d) applied.

**Signature:** `security-auditor`, 2026-10-18, on her scoped re-check of PR [#2180](https://github.com/klasolsson81/jobbliggaren/pull/2180) at head `4a1efbe66`: signs this amendment, D1–D11 as re-taken for the catalogue, D10 triggers 10–12, the readings for triggers 5, 6, 8 and 9, and D11's merge-day reading of 2026-10-18 at 17:12 UTC (validated 0), read with ADR 0176 as delivered and with the third addendum to DPIA #456 §8-B as Klas approved its text on 2026-10-18 (local): a catalogue row carries exactly six members and its `id` is a lower-case GUID, and no `asOf` or stamp is on the wire or the page; every row's content is read per request through `JobAdPublication.IsListed(now)`, never from the snapshot or any cache; membership, order and count come from the one listed-ad snapshot that serves the sitemap, within its 15-minute bound and 5-second future tolerance, a missing or stale snapshot is a 503, and a failed read or a read over the ceiling publishes neither view; `no-store` is on the API's 200, 400, 404, 429 and 503 and on the web's 200, 404 and 500, and the web caches nothing; `public-job-ad-catalogue` allows 60 per 60 s per relayed client address, its own policy, never shared and never per user; the count line, the list and the pager sit in one `data-nosnippet` block, no row value and no count reach the title, meta, OpenGraph or Twitter tags, and there is no JSON-LD; row links are plain anchors, and nothing that links to `/lediga-jobb` prefetches; the fetcher relays only `pickForwardedHeaders`; no log line carries a title, an employer or an id; nothing is pushed to anyone. It renews, for the sitemap and page scope, her signature of 2026-10-18 for S4, both of its conditions holding at this head, and through it her signatures of 2026-10-12 and 2026-10-17 for the page. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override. It lapses with any D10 trigger that fires after it, 5 and 8–12 included (trigger 1's "the S5 catalogue" is the firing this amendment answers), and with any change to this amendment's text, to the properties above or to that addendum. A merge after 2026-10-18 UTC needs a fresh reading appended to D11 under its own rule, which does not reopen it unless its validated count is above 0, which is trigger 2. The edit that writes this line and marks the amendment Accepted does not reopen it.

ADR 0166 remains **Accepted** for D1–D11 for the page, and for the sitemap by the amendment of 2026-10-18 for S4. This amendment is **Accepted** (approved by Klas and signed by `security-auditor`, both 2026-10-18).

## Amendment 2026-10-18 (#2090, ADR 0177) — the trigger-5 re-take for the Search Console read path; approved by Klas 2026-10-18, signed by `security-auditor` 2026-10-19

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 5 is "Any **push** of a posting URL or its content to a third party" (the amendment of 2026-10-17), and (viii) of the
amendment of 2026-10-18 for S4 kept "the Search Console API" inside it. The CTO's stage-B ruling B11 (local) says the same. This amendment narrows that inclusion for exactly one read path, which ADR 0177
designs, and keeps everything else inside. Klas took ADR 0166 again for that path on 2026-10-18 (sign-off below). No other D10 trigger fires: the path adds no public surface and no ad value anywhere.
This amendment is the single home of the legal outcome for the path and of triggers 13 and 14: ADR 0177 D4 points here and does not restate them. The Chapter V and recipient determination is recorded
once, in ADR 0177 D5, and point 5 points there. It follows the order of `security-auditor`'s section 1, points 1–8, in her plan read of 2026-10-18
(`docs/reviews/2026-10-18-seo-measurement-automation-security-auditor.md`, local). The merge waits for her signature on the final head.

**1. What is narrowed, as pinned form.** All of the following hold together, and anything outside them is not covered.
- **Calls.** `sites.get` (GET), `searchAnalytics.query` (POST) and `sitemaps.list` (GET), each at its constant endpoint under
  `https://www.googleapis.com/webmasters/v3/sites/sc-domain%3Ajobbliggaren.se`: the site itself, `/searchAnalytics/query` and `/sitemaps`.
- **Bodies.** The five `searchAnalytics.query` bodies equal the golden files `.github/scripts/samples/search-console/request-*.json`, with the window's two dates as their only variable. None carries a
  `dimensions` key, and none carries a filter that names a job-ad page or any posting URL. The one filter that matches a single page is `home`, `^https://jobbliggaren\.se/$`, which matches `/`, our own
  page, with no ad on it. The other three match the path prefixes `/jobb/` and `/lediga-jobb`, and every page outside those two and the home page.
- **`sitemaps.list`.** The parameters are only `siteUrl` and, on the second call, the fixed `sitemapIndex`, `https://jobbliggaren.se/sitemap.xml`.
- **One credential.** Workload Identity Federation through the one service account, scope `https://www.googleapis.com/auth/webmasters.readonly`, Restricted on `sc-domain:jobbliggaren.se`.
- **One caller.** The one workflow, `.github/workflows/search-console-read.yml`, on `main`, under `schedule` or `workflow_dispatch`.
- **Output.** Only the named fields of the run's job summary, plus one outcome annotation. The annotation carries no aggregate and no response value: it names the permission level and the window, or the
  request and the refusal class (ADR 0177 D1).

This narrows, for exactly that form, the sentence in (viii) of the amendment for S4 that keeps "the Search Console API" inside trigger 5, and the line in the CTO's stage-B ruling B11 that says the API
"stays inside trigger 5". The rest of B11 stands.

**2. Why this is not a push.** The calls send the property id, the filter of each page-type request (regexes over our own path prefixes), a date window and the index address. Google already holds the
index address: Klas submitted it, and `robots.txt` names it. No posting URL and no ad content goes to anyone. That is not a "push" in trigger 5's sense, by the same criterion S4's (viii) signed. Nothing
is pushed.

**3. What stays inside trigger 5.**
- `urlInspection.index.inspect` (any call), `sitemaps.submit` and `sitemaps.delete`, and `sites.add` and `sites.delete`.
- Any request carrying `dimensions`, whatever its value, and any filter that names a job-ad page or a posting URL.
- Any other credential: an OAuth refresh token, a JSON key, a Full or Owner user, the `webmasters` scope.
- Any other caller: an agent session, a cloud `/schedule`, a local machine, a second workflow.
- Every other API (the Indexing API, IndexNow, Bing, PSI, CrUX) and every automated ping.

**4. The residuals, written as residuals.** None of these is blocked by Google's permission model, and none is to be read as if it were.
- The credential can call URL Inspection, and with it send a posting URL to Google. `urlInspection.index.inspect` accepts `webmasters.readonly` (Google's reference, last updated 2024-07-23), and a
  Restricted user keeps URL Inspection (the CTO, ruling 6).
- It can read query- and page-level Performance data, because Restricted sees all of Performance. Only the fixed request bodies keep it from doing so.
- Every step in the job can mint the token: the OIDC request URL and bearer are set for the job, not for one step.
- Google's permission model is not the barrier for URL Inspection. The barrier is ours: the code, the attribute condition, and a reader for every change. The attribute condition binds the workflow file
  and not the script and the samples it runs, and its Google-side parts change without a diff. The reader is therefore two things: the exemption of `google-github-actions/auth` from Dependabot auto-merge
  in `dependabot-automerge.yml` (Klas's answer 3), and the review rule in ADR 0177 D4, under which `security-auditor` reads, before merge, every change to the workflow, the script, its suite and its
  samples, and every bump of an action the job runs. The suite's allow-list puts a new endpoint in front of her.
- The one limit Google does enforce is the Restricted level. Each run reads it with `sites.get` and stops on anything else (trigger 14).

**5. Chapter V and recipients.** No transfer, no Art. 28 relationship and no Art. 30 row arise, and D7, the recruiter notice, the privacy policy and the register are unchanged. The determination, and the
invariant it rests on, are recorded once, in ADR 0177 D5. The policy's own sentences stay true only while no dimension and no page or query value enters the path:
`web/jobbliggaren-web/messages/sv/content-legal.json:113` ("Loggar du inte in med Google eller GitHub sker inga överföringar av dina personuppgifter till länder utanför EU/EES") and `:382` ("inga verktyg
som Google Analytics"). Trigger 13 is what fires before that happens.

**6. D10 gains two triggers,** numbered on from the amendments of 2026-10-17 (5–7), 2026-10-18 for S4 (8–9) and 2026-10-18 for S5 (10–12):

13. Any change to the Search Console read path: its endpoints, methods, request bodies or query parameters; its OAuth scope; the service account's Search Console permission level; the kind of credential; the workload identity provider's attribute condition or attribute mapping, or the service account's IAM bindings or roles; or its callers, meaning any principal, workflow, event or agent session other than the one workflow on `main` under `schedule` or `workflow_dispatch`. The Google Cloud and Search Console parts are made outside any diff, and this trigger is read when Klas makes them.
14. A run of the read workflow refused with the class `keys` (a row carrying `keys`), `rows` (more than one row) or `path` (a sitemap path outside the pinned pattern), or a permission check that reads anything other than `siteRestrictedUser`.

*Why two triggers.* 13 is a change, read when it is proposed. 14 is an event, reported by a run. The CTO's single trigger ended in "a response that carries a query or a page value", which cannot be
observed unless the refusal names its class (ADR 0177 D2). When 14 fires, the revocation in `docs/runbooks/search-console-read.md` §4 applies.

The readings recorded with them:
- **Trigger 5:** not fired by the pinned form (points 1–3). Everything point 3 lists fires it.
- **Trigger 1:** not fired. The read path adds no public surface.
- **Triggers 6–12:** not fired. None of them is touched: no JSON-LD, no sitemap entry or membership, no catalogue row, content or membership.

**7. What kind of decision this is.** A D10 re-take by Klas, with `security-auditor`'s signature. It is not a CLAUDE.md §9.6 (3) acceptance: the bearers a widening would reach (searchers, and the
recruiters named in ads) are third parties, so (3)'s bound cannot hold.

**8. Sign-off**

**Controller approval:** Klas Olsson, 2026-10-18, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-10-18-seo-measurement-automation-security-auditor.md`, relayed by the
driving session through AskUserQuestion). The questions are quoted as asked, and his answers without edits:
1. To the question on the read path:

   > **Search Console-läsning i GitHub Actions.** API:t har ingen metod för Sidindexering, så fas 2-grindens fyra veckoläsningar gör du fortfarande själv i Search Console. Det som går att automatisera är månadens resultat per sidtyp (klick, visningar, CTR och position för startsidan, annonssidorna, /lediga-jobb och övriga sidor) och webbplatskartornas status (fel, varningar, senast hämtad). Ett schemalagt jobb på main skulle en gång i veckan kontrollera sin egen behörighet och sedan anropa två läsmetoder med fasta frågor. Ingen annonsadress skickas, inga sökfrågor eller sidadresser kommer tillbaka, och bara totaler hamnar i körningens sammanfattning. Den behörighet jobbet får kan ändå tekniskt sett skicka en annonsadress till URL-inspektionen och läsa sökfrågor. Det som hindrar det är inte Google utan vår egen granskade kod, och att bara just det här jobbet på main får logga in. Enligt ADR 0166 ligger hela Search Console-API:t inom trigger 5. Tar du om ADR 0166 för just den här läsvägen, så att den ligger utanför trigger 5 medan URL-inspektion, inskickning av webbplatskartor och allt annat stannar inom? security-auditor skriver under tillägget innan jobbet körs första gången. (Rek.: Ja.)

   "Ja (Rek.)": trigger 5 is re-taken for exactly the narrow read path, as points 1–7 list it.
2. To the question on how the job logs in to Google:

   > **Hur jobbet loggar in hos Google.** I stället för en nyckel till ett tjänstekonto, sparad som GitHub-hemlighet, rekommenderar vi Workload Identity Federation. GitHub intygar att det är just det här jobbet på main, och Google lämnar då ut kortlivade token till det jobbet. Den som används mot Search Console gäller i fem minuter. Det finns ingen nyckel som kan läcka eller behöver bytas. Du skapar ett eget Google Cloud-projekt bara för detta, en identitetspool och ett tjänstekonto utan roller och utan nyckel, och lägger till tjänstekontot som användare med behörigheten Begränsad i Search Console. Det sista visar också om det går, vilket Google inte dokumenterar. Ska vi göra så? (Rek.: Ja, WIF.)

   "Ja, WIF (Rek.)": Workload Identity Federation through one service account with no role and no key, a Restricted user in Search Console, as ADR 0177 D3 records it.
3. To her question on Dependabot (her M1):

   > **En fråga.** Dependabot slår i dag ihop uppdateringar av GitHub Actions av sig själv, utan att någon människa eller agent läser dem. Det mätte jag 2026-10-18: `dependabot-automerge.yml` släpper igenom `github_actions` på patch och minor, och main kräver ingen granskning. Inloggningssteget `google-github-actions/auth` kör med rätten att hämta jobbets Google-token. En ny version av det steget skulle alltså nå Google med vår behörighet utan att någon har läst den, och tillägget till ADR 0166 bygger på just den granskningen. **Ska `google-github-actions/auth` undantas från den automatiska sammanslagningen, på samma sätt som `github/codeql-action` undantogs 2026-08-08 (#1239)?** En uppdatering av steget blir då en vanlig PR som jag läser. Kostnaden är att den inte längre slås ihop av sig själv. Svarar du nej kan jag inte skriva under tillägget, eftersom det då påstår en granskning som inte sker. (Rek.: Ja.)

   "Ja (Rek.)": `google-github-actions/auth` is exempted from Dependabot auto-merge by name.

**Signature:** `security-auditor`, 2026-10-19, on her scoped re-check of PR [#2189](https://github.com/klasolsson81/jobbliggaren/pull/2189) at head `94a2b6cb5`.

**What it signs.** This amendment, points 1–8, D10 triggers 13 and 14, and the readings for triggers 1, 5 and 6–12 in point 6.

**What it is read with.** ADR 0177 D1–D7 as delivered, including what that ADR records as not measured. And `docs/runbooks/search-console-read.md` §1 as Klas recorded it in §3 on 2026-10-18 and 2026-10-19: steps 1–9 yes, step 10 not done.

**The properties it signs:**
- **The calls** are exactly `sites.get` (GET), five `searchAnalytics.query` (POST) and two `sitemaps.list` (GET), each at its constant endpoint under `sc-domain:jobbliggaren.se`.
- **The bodies.** The five equal the golden files, with the window's two dates as their only variable. None carries `dimensions`, and none carries a filter that names a job-ad page or a posting URL.
- **The credential** is Workload Identity Federation through `projects/489674759620/locations/global/workloadIdentityPools/github-actions/providers/search-console-read` and `sc-read@jobbliggaren-sc-read.iam.gserviceaccount.com`, with scope `webmasters.readonly` and a lifetime of 300 s. There is no credentials file and no exported variable. The provider's condition is ADR 0177 D3's, and its mapping carries no `actor`.
- **The workflow.** There is one, on `main`, under `schedule` or `workflow_dispatch`, with no inputs, `id-token: write` only and `timeout-minutes: 10`. It fetches its commit with `git` and no credential. It runs one action, `google-github-actions/auth` at `7c6bc770dae815cd3e89ee6cdf493a5fab2cc093`, which Dependabot does not auto-merge.
- **The permission.** Every run proceeds only on `siteRestrictedUser`.
- **The responses.** A response is accepted only as one JSON document in ADR 0177 D2's shapes. A refusal prints a request and a class from the closed set, never a value.
- **The output.** The aggregates reach only the run's job summary, and the outcome annotation carries none of them.
- **No agent** holds the credential, calls the API or opens either console.
- **Nothing** is pushed to anyone.

**What it signs only as stated:**
- Point 4's residuals are signed as residuals, never as barriers.
- The URL Inspection quota is no barrier, because step 10 was not done.
- The Google-side parts are signed as Klas's setup record states them. She did not measure them, and the first run measures the Restricted level.

**What it does not cover.** It renews no earlier signature, and it changes nothing in D1–D11 or in the S3, S4 and S5 amendments. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override.

**What it lapses with:**
- any D10 trigger that fires after it, 5, 13 and 14 included;
- any change to this amendment's text or to the properties above;
- any change to the workflow, the script, its suite or its samples, and any bump of an action the job runs, that merges without her read.

**What does not reopen it:**
- The first run's reading, appended under its own rule, unless it fires trigger 14.
- The edit that writes this line, replaces `<PENDING>` in the heading and marks the amendment Accepted.

**The first run's reading.** It is appended here under its own rule, with its date: the permission level that `sites.get` returned, and the outcome of the shape checks, which is either accepted or the
refusal class. A reading appended under this rule does not reopen the signature unless it fires trigger 14. Reading: pending: the first run on `main` after the merge.

ADR 0166 remains Accepted for D1–D11; this amendment is **Accepted** (approved by Klas 2026-10-18 and signed by `security-auditor` 2026-10-19).

## Amendment 2026-10-23 (#2090 S6b, ADR 0182) — the D10 re-take for the related section on a job page; approved by Klas 2026-10-23, signed by `security-auditor` 2026-10-24

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 1 fires for S6b on its head clause, "any widening of the public surface" (`senior-cto-advisor`, F6;
`security-auditor` agrees). Three reasons: the related read is a new anonymous read surface, the first since S5; the job page now carries other ads' titles and employers, from a read it did not
make before, so S3's decisive ground (the value comes from the read the page already makes) fails for it; and the section puts an occupation × place grouping of listed ads on every listed ad's
page, the axis that stage B gates for hubs. The conclusion is withdrawn **for the related section only**: the read `GET /api/v1/public/job-ads/{id}/related`, the section on `/jobb/<uuid>`
and the reach it gives a reader. The page, the sitemap, the catalogue and the Search Console read path keep their conclusions. Two signatures of `security-auditor` lapse "with any D10 trigger
that fires after it", by their own words: the S5 signature of 2026-10-18 and the Search Console signature of 2026-10-19. Read with D10's scope rule, neither lapse withdraws anything, and both are
renewed in the Signature below (her S15). Klas took the conclusion again for the section on 2026-10-23 (sign-off below). This amendment is the single home of the legal outcome for the section:
ADR 0182 D6 points here and does not restate it. It follows `security-auditor`'s M1, D by D, and her M2, M3, m2, m3 and S1–S16, in her plan read of 2026-10-23
(`docs/reviews/2026-10-23-2090-s6-plan-security-auditor.md`, local). The merge waits for her signature. Without it the processing would rest on a withdrawn conclusion, and the notice's "Vi har
vägt de intressena mot dina rättigheter" would be untrue for the section (Art. 5(1)(a), 12(1), 14(2)(b)).

**D1: unchanged,** and applied to the section as written. A visitor who has found one ad is shown the work, and other employers, in the same occupation group.

**D2, necessity: re-taken.**
- *Why the section is needed.* A visitor who lands on one job page from a search has no way to the next relevant ad without an account: the catalogue is newest first across Sweden and has no
  group or place filter. The section exists for that visitor, not for search (stage B, `:186`).
- *Its own minimisation:*
  - six row members, the catalogue's, and no free text or excerpt;
  - at most five rows, and at most one per employer, never the page's own employer;
  - every selection key read from the anchor's row on the server, and no parameter a caller can supply;
  - content read and classified per request through `JobAdPublication.IsListed(now)`;
  - the section in `data-nosnippet`;
  - nothing of it in the title, meta, OpenGraph or Twitter tags or in any JSON-LD;
  - no count and no "see more" link.
- *Alternatives the amendment names:*
  - no section: the visitor's path to the next relevant ad is not met;
  - a national, newest-first order: it costs the section its purpose and buys no Art. 9 reduction (below);
  - filling across groups by place: a related list with no relation, in practice a per-ad place listing;
  - a link from the section to a list of the group or the place: a new public page, which is trigger 1.

**D3: unchanged.**

**D4, the weights:**
- **W1: unchanged.** The section carries no free text.
- **W2: re-weighed.** The employer name is the section's main personal datum, and for a sole trader it can be a personal name. The section puts a name on more URLs than the catalogue does
  (every listed page in the group where the ad ranks among the first five employers), and on URLs that change more slowly: a job page is a stable address for as long as its ad is listed, and
  does not shift its rows at a five-minute refresh. Measured on 2026-10-23 at 18:38 UTC, counts only, on the box: 0 of the 44 290 listed ads that carry an organization number carry a
  personnummer-shaped one; 426 of 44 716 listed ads carry none, and their kind is unknown. The stock is read again on the merge day with D11. The 426 take no part in the section: an employer is
  its organization number (ADR 0182 D1). Rows are kept out of snippets and AI answers on both engines. *Left:* both engines still index the marked text, so another ad's page can match a name until that page's next crawl.
- **W3:** handled by D11.
- **W4: re-weighed.** An anchor page's index copy holds a related row until that page's next crawl. *Done:* snippet and AI-answer copies are suppressed; link previews carry no row, because the
  page's metadata is built from the anchor's own fields. *Left:* the index association until recrawl, and web-archive snapshots of job pages, out of reach.
- **W5: unchanged in kind.** The section offers no join the catalogue does not: the same six values, for ads the catalogue already lists. An erased ad leaves every section at once.
- **Art. 9.** Ads for personal assistance can describe the person who is to receive the assistance. The section shows no ad text. Ads about one assisted person come from one provider, and the
  section knows a provider by its organization number, takes at most one row per employer, never the page's own, and no ad without a number, so two ads about one person never stand in one section, on any page (ADR 0182 D1: the rule is load-bearing for Art. 9 as
  well as for relevance). Ads about different persons in one small kommun can stand side by side; that reveals nothing about any of them beyond what each row already shows on its own page and
  in the catalogue. `security-auditor` grades the kommun × group juxtaposition neither Blocker nor Major, so the CTO's pre-ruled national fallback does not apply: it would put rows from the same
  group on the same number of pages, changing which rows appear and not what they carry. None of the three triggers of the Amendment 2026-10-11 fires: no request or complaint, no measurement
  asked for, and the same public readers on the same pages, so no new register of bearers. Whether Klas's decision of 2026-10-11 covers the section was his to say and was not inferred: he
  answered that it does (sign-off, answer 1). Her Art. 9 Blocker keeps its grade and stays unsigned.

**D5 gains S6b's safeguards:**
- the six-member row, pinned by a contract test, a wire test and a boundary test, in an envelope of exactly one member, `items`;
- the employer is its organization number, and an ad without one takes no part, as a row or as an anchor; the number stays in the handler and is never on
  the wire or in a log;
- the route binds `{id:guid}` alone, and the query has one member, `Id`;
- every anchor that is not listed answers the identical 404 (unknown, never imported, archived, past its deadline, erased), with the predicate in the anchor read;
- content per request through `IsListed(now)`, never the entity, never a SQL copy of the predicate;
- `no-store` on the related route's 200, 400, 404 and 429;
- the policy `public-job-ad-related`, 60 per 60 s per relayed client address, its own, never shared;
- the web reader relays only `pickForwardedHeaders`, with a 2-second timeout, and any failure leaves the section out;
- the section in one `<section data-nosnippet>`, only on a listed ad's 200, and nothing of it in metadata or JSON-LD;
- plain anchors on rows;
- no log line carrying a title, an employer or an id.

**D6:** (c) unchanged. (d) updated by W2, W4 and W5 above. (e) is D5.

**D7: no change,** and both texts were measured by `security-auditor` on 2026-10-23: the notice and the policy read as they did at S5. The categories
(title, employer) and the recipients (the public, and search engines) are unchanged. The notice's "Vi har vägt de intressena mot dina rättigheter" becomes true for the section only at Klas's
approval, so the merge cannot come before it. Signature 3's pinned text does not change.

**D8: a fourth addendum to DPIA #456 §8-B,** and not a new full DPIA (Klas, answer 2). The third addendum's R-842-10 is limited by "A page's rows shift when the listed set changes, at the
five-minute refresh", which is not true of the section on a stable job page. The fourth addendum is a local file, written in the main copy by the driving session on these terms (her M2):
1. R-842-10 gains the related section and a limit that is true for it, and states that the section takes no row without an organization number and that an ad without one gets no
   section. Her reading: **Low × Med**, unchanged. The stock counts are read again, counts only, with D11.
2. R-842-9 is unchanged at **Med × Med**: the section gives no join beyond the catalogue's.
3. R-842-1, R-842-3, R-842-4 and R-842-8 are unchanged, because the section carries no free text.
4. The Art. 36(1) determination is re-confirmed: **not a high risk, so no prior consultation with IMY is owed.**
5. The Art. 9 row is untouched.

Klas approved the **form** of the addendum on 2026-10-23 (answer 2), and its **text** on 2026-10-24 (answer 3), with `security-auditor`'s corrections (a)–(e) applied and
senior-cto-advisor's choice (i) for the ads without an organization number.

**D9: unchanged.**

**D10.** Trigger 1 fired for the related section, and Klas took the conclusion again for it on 2026-10-23. This withdraws no finding and none of D4's residuals. Three triggers are added,
continuing the numbering after the amendments of 2026-10-17 (5–7), 2026-10-18 for S4 (8–9), 2026-10-18 for S5 (10–12) and 2026-10-18 for the Search Console read (13–14). Their wording is
`security-auditor`'s (her answer 4):

15. Any of these: a related row member outside the six of `PublicJobAdSummaryDto`; any other value of another ad anywhere on a job page; a related value in the page's title, meta, OpenGraph
    or Twitter tags, or in any JSON-LD; the related section rendered without `data-nosnippet`; the section on any answer other than a listed ad's 200 at `/jobb/<uuid>`.
16. A related row, or the anchor that selects it, whose content is not read and classified through `JobAdPublication.IsListed(now)` at request time. That covers content from the listed-ad
    snapshot, a precomputed or materialised table, any process or Next cache, ISR, a static render or a CDN, and a hand-written copy of the predicate.
17. Selection widened beyond the anchor-keyed rule. The rule is: the anchor's own occupation group; same kommun, then same län, then the rest, newest first; at most one row per employer and
    never the anchor's; at most five; no fallback across groups or by place alone. Widening means any of these: a selection key other than those; a second row per employer, or the anchor's own
    employer; a cap above five; any key, filter, sort or place a caller can supply, by query, path, header or cookie; any selection keyed by the visitor (sign-in state, history or location); a
    link from the section to a list of the group or the place. Such a list at its own address is a new public page, which is trigger 1. Dropping a tier is a narrowing and is deliberately not a
    trigger.

The readings recorded with them:
- **Trigger 2:** the merge-day reading in D11.
- **Trigger 5:** not fired. Nothing is pushed to anyone.
- **Triggers 6 and 7:** not fired. `buildJobPosting` takes the anchor's DTO only, and the group test pins JSON-LD to one file.
- **Triggers 8 and 9:** not touched. The sitemap is unchanged.
- **Triggers 10–12:** not fired. The catalogue's markup is unchanged by `PublicJobAdList`'s two new props (a render hashed the same before and after), and its membership, order and count are
  untouched.
- **Triggers 13 and 14:** not touched. The Search Console workflow, its script, suite and samples are unchanged.

**D11: the merge-day reading (W3).** D11 is condition (1) of the conclusion being re-taken, and a reading is dated. The section puts listed titles and employers on more pages. S6b takes a fresh
S2-P3 reading on the day of the merge: the same query blob (`8c02e37`), counts only, on the merge's UTC day, before `agents-done`. The validated count must be 0. The same reading takes the R-842-10 stock again, totals
only: listed, with an organization number, personnummer-shaped, without one, and listed with an organization number that is not ten characters, which must be 0, since both the
personnummer-shaped test and the employer key assume that one form (a count above 0 goes back to `senior-cto-advisor`). It is recorded in two places: here, and in the record table of
`docs/runbooks/public-job-page-publication-count.md`. A count above 0 fires trigger 2, and S6b stops. If the merge slips past that UTC day, the reading is taken
again.

**The merge-day reading (counts only).** 2026-10-24 at 03:18 UTC, query blob `8c02e37`, on release sequence 1657 (source `515b7424b`), `--status` consistent before (03:17:58Z) and after
(03:18:18Z): listed 43 602, shaped 215 (all in the description), **validated 0**, link host not Arbetsförmedlingen 0. The R-842-10 stock, the same minute, totals only: listed 43 602, with an
organization number 43 185, personnummer-shaped 0, without one 417, with one that is not ten characters 0.

**What the signature reads with** (her S1–S16). She signs at her scoped re-check of the S6b PR's final head, read with ADR 0182 as delivered and with the fourth DPIA addendum as Klas approves
its text. The delivered properties are those of D5 above and ADR 0182 D1–D5. Scope (her S14): no migration, package, `deploy/` diff, `proxy.ts` edit or ACL change; no new recipient,
sub-processor, transfer or PII field; nothing pushed; edge exposure unchanged.

**Her S5 and Search Console signatures, and their renewal (her S15).** Both lapse by their own words now, because trigger 1 fires after them; read with D10's scope rule, neither lapse withdraws
anything. She renews them in the same signature on two conditions:
- **S5:** S5's tests pass, with only the stated `PublicJobAdList` call-site delta (`git diff -U0`: no assertion line touched), and the S5 properties are re-verified at the S6b head.
- **Search Console:** the workflow, its script, suite and samples, and the `google-github-actions/auth` pin are byte-unchanged at the S6b head.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-10-23, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-10-23-2090-s6-plan-security-auditor.md`, relayed verbatim by the
driving session through AskUserQuestion). The questions are quoted as asked, and his answers without edits:
1. To her question 2, on the re-take:

   > 2. **S6b: godkänner du omprövningen för sektionen med liknande annonser på annonssidan?** Trigger 1 utlöses, eftersom sidan nu visar andra annonsers titel och arbetsgivare. Omprövningen gäller bara sektionen. Annonssidan, kartan och katalogen behåller sina slutsatser. Tillägget säger:
   >    - Syftet är oförändrat. Sektionen visar upp till fem andra öppna annonser i samma yrkesgrupp, först i samma kommun, sedan i samma län och sedan i resten av landet, nyast först. Den tar högst en annons per arbetsgivare och aldrig annonsens egen arbetsgivare. Varje rad visar samma sex uppgifter som katalogen, aldrig annonstext. Urvalet styrs bara av annonsen själv, så ingen besökare kan välja yrke eller ort. Sektionen märks så att Google och Bing inte citerar den, och inget ur den hamnar i sidans titel, beskrivning eller förhandsvisning.
   >    - Det som tillkommer: en arbetsgivares namn, som för en enskild firma kan vara ett personnamn, syns på fler sidor och kan ligga kvar där längre än i katalogen, eftersom en annonssida inte byter rader var femte minut. Sökmotorerna indexerar ändå texten, och en kopia hos dem eller i ett webbarkiv kan vi inte nå. En raderad annons försvinner direkt ur alla sektioner. Eftersom det högst är en annons per arbetsgivare försvinner annonser som raderats på samma begäran aldrig samtidigt ur en sektion.
   >    - Art. 9: annonser för personlig assistans kan beskriva den som ska få assistansen. Sektionen visar ingen annonstext, och regeln om en annons per arbetsgivare gör att två annonser om samma person aldrig står i samma sektion. Annonser om olika personer i samma lilla kommun kan stå bredvid varandra, men det avslöjar inget om någon av dem utöver det varje rad redan visar på sin egen sida. Jag kräver därför inte att ordningen efter kommun och län tas bort. Tillägget skriver att ditt beslut från 2026-10-11, att inte undanta någon yrkesgrupp, gäller även sektionen. Mitt Blocker-fynd står kvar med sin gradering.
   >    - Personnummerräkningen (S2-P3) görs om samma dag som S6b mergas, bara som antal, och måste visa 0.
   >    - Notisen och integritetspolicyn stämmer som de står och ändras inte.
   >    - Tre nya triggers (15–17) läggs till. Den första gäller en uppgift i sektionen utöver de sex, eller sektionen utan märkningen eller i sidans titel och beskrivning. Den andra gäller innehåll som inte läses vid varje visning. Den tredje gäller ett bredare urval än annonsens egen yrkesgrupp och ort, eller något som en besökare kan välja.
   >    - Mina signaturer för katalogen (2026-10-18) och för Search Console-läsningen (2026-10-19) förfaller enligt sina egna ord när trigger 1 utlöses. Det drar inte tillbaka något från dem, och jag förnyar båda när jag signerar.
   >
   >    (Rek.: Ja. Svarar du nej mergas inte S6b.)

   "Ja (Rek.)": the re-take of this ADR's conclusion for the related section, as D1–D11 above list it, including that his decision of 2026-10-11 covers the section, and triggers 15–17.
2. To her question 3, on the DPIA:

   > 3. **Godkänner du ett fjärde tillägg till DPIA:ns §8-B, inte en ny full DPIA och inget förhandssamråd med IMY?** Tredje tillägget säger att en enskild firmas namn visas på annonssidan, i Googles jobbdata och i katalogen, och att katalogens rader byts var femte minut. För sektionen stämmer inte det sista. Tillägget lägger till sektionen och skriver vad som gäller för den. Jag föreslår att bedömningarna står kvar: Låg × Medel för namnet och Medel × Medel för raderingsrisken. Räkningen av enskilda firmor görs om samma dag som mergen. Art. 9-raden berörs inte. Du godkänner texten när den är skriven. (Rek.: Ja. Utan tillägget signerar jag inte, och då mergas inte S6b.)

   "Ja (Rek.)": a fourth addendum to DPIA #456 §8-B and not a new full DPIA, and no Art. 36 prior consultation, on the ratings in D8.
3. To the question, asked 2026-10-24 after her round-1 escalation and senior-cto-advisor's ruling were relayed to him verbatim, "Godkänner du texten i det fjärde DPIA §8-B-tillägget
   (S6b) som den står ovan, med CTO:ns val att annonser utan organisationsnummer hålls utanför sektionen?": "Ja (Rek.)".

**Signature:** `security-auditor`, 2026-10-24, on her scoped re-check of PR [#2210](https://github.com/klasolsson81/jobbliggaren/pull/2210) at head `9595d44b6`: signs this amendment, D1–D11 as re-taken for the related section, D10 triggers 15–17, the readings for triggers 2 and 5–14 recorded under D10, and D11's merge-day reading of 2026-10-24 at 03:18 UTC (validated 0; personnummer-shaped 0; not ten characters 0), read with ADR 0182 as delivered and with the fourth addendum to DPIA #456 §8-B as Klas approved its text on 2026-10-24 (local): a related row carries exactly the six members of `PublicJobAdSummaryDto`, in an envelope of exactly one member, `items`; `GET /api/v1/public/job-ads/{id:guid}/related` binds the id alone, the query has one member, `Id`, and every selection key is read from the anchor's row on the server; the selection is the anchor's occupation group, same kommun, then same län, then the rest, newest first, at most five rows, with no fallback across groups or by place; an employer is its organization number, and two rows with one number or one name are one employer, so a section holds at most one row per employer and never the anchor's, by number or by name; an ad without an organization number is never a row, and an anchor without one answers an empty list after the anchor read alone, without asking the taxonomy port; the organization number stays in the handler's private row, whose `ToString()` redacts it, and is never on the wire or in a log; every anchor that is not listed answers the identical uncacheable 404, with `JobAdPublication.IsListed(now)` in the anchor read, and every row's content is read and classified per request through `IsListed(now)`, never from the entity, a snapshot, a cache or a copy of the predicate; `no-store` is on the 200, 400, 404 and 429; `public-job-ad-related` allows 60 per 60 s per relayed client address, its own policy, never shared; the web reader relays only `pickForwardedHeaders`, times out at 2 s, and any failure leaves the section out; the section sits in one `<section data-nosnippet>`, only on a listed ad's 200, with plain anchors, and no related value reaches the title, meta, OpenGraph or Twitter tags or any JSON-LD; nothing of the related read is logged; nothing is pushed to anyone. The Art. 9 paragraph's "never … in one section" is signed as a property of that selection rule, on the paragraph's own premise that ads about one assisted person come from one provider. It renews, for the page, sitemap and catalogue scope, her signature of 2026-10-18 for S5, S5's tests passing at this head with only the stated `PublicJobAdList` call-site delta and no test line removed, and through it her signatures of 2026-10-18 for S4 and of 2026-10-12 and 2026-10-17 for the page; and her signature of 2026-10-19 for the Search Console read path, whose workflow, script, suite, samples and `google-github-actions/auth` pin are byte-unchanged at this head. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 5–17 included (trigger 1's "any widening of the public surface" for the related section is the firing this amendment answers), and with any change to this amendment's text, to the properties above or to that addendum. A merge after 2026-10-24 UTC needs a fresh reading appended to D11 under its own rule, which does not reopen it unless its validated count is above 0, which is trigger 2, or its stock reads a personnummer-shaped organization number or one that is not ten characters. The edit that writes this line, updates the amendment's heading and marks the amendment Accepted does not reopen it.

ADR 0166 remains **Accepted** for D1–D11 for the page, and for the sitemap and the catalogue by their amendments. This amendment is **Accepted** (approved by Klas 2026-10-23 and 2026-10-24, and signed by
`security-auditor` 2026-10-24).

## Amendment 2026-10-24 — #2214 PR 1: the share row on the public job page, a pointer to ADR 0183 D7

- The share row on the public job page (ADR 0183 D4 and D5) fires no D10 trigger. Its plain anchors do not fire trigger 5, read with the S4 (viii) criterion.
- The reading, the list of what stays inside trigger 5 for the row, its conditions and the binding on agents are in ADR 0183 D7, which is their single home. They are not repeated here.
- No trigger is added, and no conclusion or signature of this ADR changes.
- Klas's answers of 2026-10-24 to the reading stand in ADR 0183 D7.

**Signature:** signed by `security-auditor` 2026-10-24, at her scoped re-check of PR #2216.

## Amendment 2026-10-25 (#2214 PR 1b, ADR 0183) — the D10 re-take for the application link on a job page; approved by Klas 2026-10-24, signed by `security-auditor` 2026-10-25

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 1 fires for the application link on its head clause, "any widening of the public surface": the anonymous read carries a value it never carried before, the employer's own application page, and the page prints it as a link on an indexable page. The conclusion is withdrawn **for the link only**: the `applicationUrl` member of `GET /api/v1/public/job-ads/{id}` and the link on `/jobb/<uuid>`. The page, the sitemap, the catalogue, the related section and the Search Console read path keep their conclusions. Klas took the conclusion again for the link on 2026-10-24 (sign-off below). This amendment is the single home of the legal outcome for the link: ADR 0183's amendment for PR 1b points here and does not restate it. It follows `security-auditor`'s plan read of 2026-10-24 (B-1, M-2, M-3, Minor 1, C-4) and of 2026-10-25 (K1, K2, M-1, M-2, Minors 1–3, C-11–C-20), both local: `docs/reviews/2026-10-24-share-plan-security-auditor.md` and `docs/reviews/2026-10-25-share-ansok-plan-security-auditor.md`. The merge waits for her signature.

**D1: unchanged,** and applied to the link. A visitor who has found an ad can apply for the job directly, without an account.

**D2, necessity: re-taken.**
- *Why the link is needed.* Without it, a visitor reaches the employer's application page only through the ad at Platsbanken, one page further, which Klas read as "Ingen ansök knapp" (ADR 0183 Context).
- *Its own minimisation:*
  - the stored value or null, never a rewritten string;
  - one gate, `PublicApplicationLink.Admit`, run in the content read after the publication predicate has returned Listed, which nulls a link that is a contact channel (trigger 19 below names its classes);
  - one anchor on the listed page's 200, `rel="nofollow noopener noreferrer"`, a plain `<a>` with no prefetch;
  - nothing of the link in the page's title, meta, OpenGraph or Twitter tags, in any JSON-LD, in the share row or its payload, in `PublicJobAdSummaryDto`, the catalogue, the sitemap or a related row, or in a log line;
  - the signed-in detail is unchanged: it shows the contact block (ADR 0106), so the gate is the public read's alone.
- *Alternatives:*
  - no link: the status quo, which costs the visitor the direct route;
  - the link without a gate: a phone number, a person's profile or a messaging channel in the link is a contact detail of a third party on an indexed page (`security-auditor`'s B-1, Blocker);
  - a redirect through our own origin: a request we would receive and could record at the click, which ADR 0183 D7 keeps out of the page.

**D3: unchanged.**

**D4, the balancing, for the link.** R-842-1 still holds "after Tier A": the gate applies Tier A's recogniser to the link in all three readings. A name in the link's address belongs to R-842-3's class and cannot be measured, as a name in the running text cannot. R-842-4 stands as the residual. The residuals, written as residuals and not closed here:
- (r1) a name in the link's address;
- (r2) a number glued to a letter, a digit or a hyphen (`/ref0701234567`, `/kontakt-0701234567`), which Tier A's lookbehind reads as an identifier by design;
- (r3) a contact channel on a host outside the lists, and a redirect on the employer's own host;
- (r4) a target page that changes after the import, or is harmful;
- (r5) Tier A's recall on URLs is not measured;
- (r6) any other difference between how .NET and a browser read the same address. The write rule refuses a tab, a line break or another control character and a host `IdnHost` cannot map, and the tests pin dot segments, IDN hosts and a backslash in the host.

A false positive, such as a phone-shaped applicant-tracking id, is accepted on the public page only, where the visitor keeps the link to the ad itself. W4 holds: the link is kept out of the title, meta, OpenGraph, Twitter tags and JSON-LD; cache and archive copies of the page carry it as they carry the text, out of reach, an unchanged residual. A preview fetcher does not follow it.

**D5–D7: unchanged.** The notice and the privacy policy stay true as they stand, with the same categories and recipients; the policy's sentence that the page never shows the contact details stays true because of the gate. (r1) is written here and not in the notice (Klas's answer to question 2 below).

**D8: unchanged, and no fifth addendum.** Klas answered question 3: no fifth addendum to DPIA #456 §8-B. With the gate no rating in §8-B changes premise. The addendum of 2026-10-12 lists what the page shows (title, company name, dates and full description) and does not name the link; no sentence in §8-B or its four addenda says the link is not public (`security-auditor`'s C-20, grepped in the main copy on 2026-10-25).

**D9: unchanged.**

**D10.** Trigger 1 fired for the link, and Klas took the conclusion again for it on 2026-10-24. This withdraws no finding and none of D4's residuals. Two triggers are added, continuing the numbering after the amendments for S3 (5–7), S4 (8–9), S5 (10–12), the Search Console read (13–14) and S6b (15–17). Their wording is `security-auditor`'s (her plan read of 2026-10-25):

18. The application link anywhere other than as the listed `/jobb/<uuid>` page's own application link on that page's 200: in the page's title, meta, OpenGraph or Twitter tags; in `JobPosting` or any other JSON-LD; in a preview image; in the share row's links or the share payload; in `PublicJobAdSummaryDto`, the catalogue, the sitemap or a related row; in a log line or an audit event. Also: the link rendered without `noreferrer`, through `next/link`, or with any `prefetch`, `preconnect`, `dns-prefetch`, `prerender` or Speculation Rules for its origin. The framework's own serialisation of that one anchor in the same response is the anchor, not a copy.
19. An application link on the anonymous read that has not passed the public gate: `ApplicationUrl.FromSource` when it is written, then `PublicApplicationLink.Admit` when it is read, after the publication predicate has returned Listed. `Admit` gives null when Tier A's recogniser (`RecruiterContactRedactor`) finds a span, or `PersonnummerScanner` a token, in the stored value or in its percent-decoded or form-decoded form; when the host, or a host it is a subdomain of, is in the fixed vocabulary of profile, social and messaging hosts, or the host is LinkedIn's and the path is not one of its job or company paths; or when the host, or a host it is a subdomain of, is in the fixed shortener list. Also: the gate weakened (a class, a host, a path rule or a decoding form removed, or a match loosened), bypassed (a read path that carries the link without `Admit`, or `Admit` before the predicate), or copied (a second implementation anywhere, the web included; the web schema's and the page's http(s) check is a form check and not a copy). Adding a host or a form to the gate narrows the surface and is not a trigger.

For LinkedIn the direction is the reverse of the two lists: a path added to its job and company paths admits more, which is trigger 19's "a match loosened"; one removed narrows. `PublicApplicationLinkTests` pins all three lists whole.

The readings recorded with them:
- **Trigger 2:** the merge-day reading in D11.
- **Triggers 3 and 4:** no event.
- **Trigger 5:** not fired. The link is a plain anchor the visitor clicks; nothing is pushed to anyone.
- **Triggers 6 and 7:** not fired. `job-posting-json-ld.ts` and its test are byte-unchanged; `url` and `directApply` stay never emitted (ADR 0171 D4; 28 links carried an Arbetsförmedlingen id on 2026-10-24).
- **Triggers 8–17:** not touched. The sitemap, the catalogue, the Search Console path and the related section are unchanged.
- **The Amendment 2026-10-11 (Art. 9):** that decision says the page shows every listed ad as published. The link is a field of the ad as published, on the ad's own page, and a slug mostly repeats the title; that is the decision's own wording, not a conclusion about a new surface, unlike S6b, which put other ads' values on the page. None of its triggers fires. `security-auditor`'s Blocker keeps its grade and stays unsigned.

**D11: the merge-day reading (W3).** S2-P3 counts the application link as a fifth field, for **every** listed ad and not only the links the gate admits: trigger 2 reads "a measured personnummer in a listed ad", the signed-in modal shows the link, a 0 over the superset is a 0 over the subset, and a gate in SQL would be trigger 19's second copy. It counts the link twice, as stored and percent-decoded (`%20`, `%2D`, `%2B`, `%2E`, `%2F`, `%5F`, `%09`, `%C2%A0`, either case). The query is the new blob of `docs/runbooks/public-job-page-publication-count.sql`, dry-run against a fixture (the runbook records it). The reading is taken on the merge's UTC day, before `agents-done`; the validated count must be 0 in both readings of the link and in every other field. A count above 0 fires trigger 2, and 1b stops. It is recorded here and in the runbook's record table.

**A pre-reading, not the merge-day reading** (counts only). 2026-10-25 at 20:07:52 UTC, the new blob, on release sequence 1670 (source `9b8260fb2`), `--status` consistent before and after: listed 43 428; shaped 825 in all, 660 in the link as stored, 660 in it decoded, 213 in the description; validated 0 in every field.

**The merge-day reading** (counts only). 2026-10-25 at 21:27:20 UTC, the new blob (`ea21c16`), on release sequence 1671 (source `10ff4274b`), `--status` consistent before and after (21:27:39 UTC): listed 43 436; shaped 825 in all, 660 in the link as stored, 660 in it decoded, 213 in the description; **validated 0** in every field and in both readings of the link. The same minute, `security-auditor`'s count (her review of the PR): 36 069 listed links, 0 with a raw tab, LF or CR, 0 hosts with a ZWNJ or ZWJ, 7 hosts with non-ASCII letters, all LDH or Latin letters, none with a label over 30 characters. If the merge slips past this UTC day, the reading is taken again.

**The gate's size** (counts only, read-only, each query dry-run first against a fixture with one row per class; `security-auditor`'s C-18):
- 2026-10-24 at 06:51 UTC, the vocabulary Klas's question carried: 39 of 36 288 listed links.
- 2026-10-25 at 16:19 UTC, the same vocabulary, release 1670: 38 of 36 054.
- 2026-10-25 at 20:48 UTC, the vocabulary as delivered (the 22 contact hosts, the 15 shorteners, LinkedIn outside `/jobs/` and `/company/`, Tier A in three readings), release 1670, `--status` consistent before and after: **39 of 36 065**. Tier A 30, none of them only in a decoded reading; contact hosts 3; shorteners 4; LinkedIn outside its job and company paths 2. The query is a SQL approximation of `Admit`: it does not map IDN hosts, and the 7 hosts it reads as not LDH all hold non-ASCII letters, which the gate maps to ASCII and then classifies.

**Her signatures, and their renewal.** Each of these lapses by its own words now, because trigger 1 fires after it:
- S6b, 2026-10-24 (#2210, `9595d44b6`), and with it the renewals it carried:
  - S5, 2026-10-18 (#2180);
  - through S5: S4, 2026-10-18 (#2168), and the page's signatures of 2026-10-12 (D1–D11 and signature 3) and 2026-10-17 (S3, #2160);
  - Search Console, 2026-10-19 (#2189).

Read with D10's scope rule, none of the lapses withdraws anything. The pointer amendment of 2026-10-24 (#2216) names no lapse ground and does not lapse; neither do ADR 0183 D7's readings or its amendment of 2026-10-25, which the link does not touch. The Amendment 2026-10-11 is, as always, not covered. She renews the lapsed signatures at 1b's final head on these conditions:
- **R1 (S6b):** the related read path, `PublicJobAdSummaryDto`, `PublicJobAdList` and their tests are byte-unchanged against `9b8260fb2`, the related section's markup in `public-job-ad.tsx` is untouched, and S6b's properties are verified again.
- **R2 (S5 and S4):** the catalogue's and the sitemap's code and tests are byte-unchanged, and `publicJobAdUrl` gives the same output.
- **R3 (the page and S3):** `content-legal.json` (sv and en), `content-legal-signed-copy.test.ts`, `job-posting-json-ld.ts` and its test are byte-unchanged, and `buildJobPosting` never reads `applicationUrl`.
- **R4 (Search Console):** the workflow, its script, suite and samples and the `auth` pin are byte-unchanged.
- **R5 (the pointer and ADR 0183 D7):** the share family, `/delningsbild`, `generateMetadata` and `deploy/` are byte-unchanged, and the test of the links out changes only by adding the admitted link.

In every suite, `git diff -U0` shows no removed `expect` or assertion line beyond the declared ones.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-10-24, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-10-24-share-plan-security-auditor.md`, relayed verbatim through AskUserQuestion). The questions are quoted as asked, and his answers without edits:
1. To her question 2, on the re-take:

   > 2. **PR 1b (Ansök): godkänner du omprövningen för länken till arbetsgivarens ansökningssida?** Trigger 1 utlöses ("varje utvidgning av den publika ytan"), eftersom den anonyma läsningen och sidan då bär ett värde de aldrig har burit. Trigger 7 utlöses inte så länge JobPosting-blocket är oförändrat. Omprövningen gäller bara länken; sidan, kartan, katalogen, sektionen med liknande annonser och Search Console-läsningen behåller sina slutsatser. Tillägget säger:
   >    - Syftet är oförändrat: den som hittar annonsen kan söka jobbet direkt, utan konto.
   >    - Mätt 2026-10-24 kl. 06:51 UTC, bara antal: 36 288 av 43 635 listade annonser har en ansökningslänk. Alla är http(s), ingen innehåller @, ingen har ett giltigt personnummer och ingen är en mailto-länk. De går till 2 714 olika webbplatser, nästan aldrig till Arbetsförmedlingen.
   >    - Det som tillkommer: telefonnummer tas inte bort ur ansökningslänkar vid import, och en länk kan peka på en persons profil. Mätt: 31 länkar med ett nummer i telefonform (en av dem i mobilformat), 1 till en personlig LinkedIn-profil, 3 till sociala medier och 4 förkortade länkar. Den publika sidan visar därför ingen ansökningslänk som innehåller ett nummer i telefonform, pekar på en persons profil, sociala medier eller en meddelandetjänst, eller är förkortad. 39 annonser förlorar länken på den publika sidan och behåller "Öppna annonsen". Inloggade ser länken som i dag.
   >    - Länken öppnas utan att adressen till vår sida skickas med, och vi skickar inget till någon.
   >    - Länken finns aldrig i sidans titel, beskrivning eller förhandsvisning, i JobPosting-blocket, i katalogen, i kartan eller i sektionen med liknande annonser.
   >    - Ett namn i en länkadress går inte att mäta, på samma sätt som ett namn i annonstexten. Radering av hela annonsen når länken också.
   >    - Personnummerräkningen (S2-P3) tar med länken som femte värde och görs om samma dag som PR 1b mergas, bara som antal, och måste visa 0. I dag visar den 0.
   >    - Notisen och integritetspolicyn stämmer som de står och ändras inte.
   >    - Två nya triggers (18 och 19). Den första gäller länken någon annanstans än som sidans egen länk, i sidans titel, beskrivning, förhandsvisning eller JobPosting-block, eller utan att adressen till vår sida hålls borta. Den andra gäller en länk som når den publika läsningen utan att ha passerat grinden, eller en grind som görs smalare.
   >    - Mina signaturer från 2026-10-24 (sektionen med liknande annonser) och de den förnyade förfaller enligt sina egna ord när trigger 1 utlöses. Det drar inte tillbaka något, och jag förnyar dem när jag signerar.
   >
   >    (Rek.: Ja. Svarar du nej byggs inte PR 1b, och sidan behåller "Öppna annonsen".)

   "Ja, med grinden (Rek.)": the re-take of this ADR's conclusion for the application link, with the gate, and triggers 18 and 19.
2. To her question 3, on the DPIA:

   > 3. **Godkänner du att inget femte tillägg till DPIA:ns §8-B skrivs för PR 1b?** Med grinden ovan bär länken varken e-post, telefonnummer, personnummer eller en persons profil, så ingen bedömning i §8-B ändrar förutsättning: R-842-1 gäller fortfarande efter borttagningen, ett namn i en länkadress hör till R-842-3, och R-842-4 står kvar som residual. Fjärde tilläggets bedömning att inget förhandssamråd med IMY behövs står. (Rek.: Ja. Vill du inte ha grinden behövs ett tillägg för R-842-1, och då signerar jag inte.)

   "Ja, inget tillägg (Rek.)": no fifth addendum to DPIA #456 §8-B. It holds only with the gate.

Her plan read of 2026-10-25 made the gate stricter than the one his answer named: Tier A in three readings (K1), LinkedIn admitted only on its job and company paths (K2), a personnummer refused in a decoded reading (M-1), and more hosts and shorteners (her Minor 1). That narrows the surface within his answer, and she escalated nothing.

**Signature:** `security-auditor`, 2026-10-25, on her scoped re-check of PR [#2239](https://github.com/klasolsson81/jobbliggaren/pull/2239) and its verification at the final head `e2e889916`: signs this amendment, D1–D11 as re-taken for the application link, D10 triggers 18 and 19, the readings for triggers 2 and 3–17 and for the Amendment 2026-10-11 recorded under D10, the residuals (r1)–(r6) as residuals, and D11's merge-day reading of 2026-10-25 at 21:27:20 UTC (validated 0 in every field and in both readings of the link; the same minute, 0 listed links with a raw tab, LF or CR and 0 hosts with a ZWNJ or ZWJ), read with Klas's answers to questions 2 and 3 as quoted above and with no fifth addendum to DPIA #456 §8-B: `PublicJobAdDto` carries exactly 16 members, and `ApplicationUrl` is set only from `PublicApplicationLink.Admit`, once, in the content read after the second `Classify` has returned Listed; `Admit` never throws and gives the stored value whole or null, never a rewritten string, and null when `ApplicationUrl.FromSource` no longer admits the value, when the host after `IdnHost` is not LDH ASCII, when the host or a domain it is a subdomain of is one of the 22 contact hosts or the 15 shorteners, when the host is LinkedIn's and the first path segment, as `AbsolutePath` resolves it and decoded, is neither `jobs` nor `company`, or when Tier A's recogniser finds a span in any of the value's readings; `FromSource` refuses anything but an absolute http(s) URL with a host, an `@` or `%40`, any control character, a host whose `IdnHost` cannot be formed or is not ASCII, and a validated personnummer in any reading; the readings are the stored, percent-decoded and form-decoded forms, each as it is and with any tab or line break removed; the three lists and the LinkedIn path set are pinned whole by `PublicApplicationLinkTests`; the page renders the link once, as a plain anchor with `target="_blank"` and `rel="nofollow noopener noreferrer"`, through no `next/link` and with no prefetch, and only on a listed ad's 200; the link is in no title, meta, OpenGraph or Twitter tag, in no JSON-LD, in no share link or share payload, in no preview image, in no `PublicJobAdSummaryDto`, catalogue, sitemap or related row, and in no log line; the signed-in detail is unchanged. It renews, for the page, sitemap, catalogue and related-section scope, her signature of 2026-10-24 for S6b (#2210), and through it her signatures of 2026-10-18 for S5 and S4 and of 2026-10-12 (D1–D11 and signature 3) and 2026-10-17 (S3) for the page; and her signature of 2026-10-19 for the Search Console read path. R1–R5 hold at this head: against `9b8260fb2` the related read path, `PublicJobAdSummaryDto`, `PublicJobAdList` and their tests, the catalogue's and the sitemap's code and tests, `publicJobAdUrl`, `content-legal.json` (sv and en), `content-legal-signed-copy.test.ts`, `job-posting-json-ld.ts` and its test, the Search Console workflow, script, suite, samples and `google-github-actions/auth` pin, the share family, `/delningsbild`, `generateMetadata` and `deploy/` are byte-unchanged, `buildJobPosting` never reads `applicationUrl`, and no assertion line is removed beyond the declared 15-to-16 member count. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 5–19 included (trigger 1's "any widening of the public surface" for the application link is the firing this amendment answers), and with any change to this amendment's text or to the properties above. A merge after 2026-10-25 UTC needs a fresh S2-P3 reading and the same count appended to D11 under its own rule, which does not reopen it unless its validated count is above 0, which is trigger 2, or the count reads a raw tab, LF or CR, or a ZWNJ or ZWJ host, above 0. The edit that writes this line, updates the amendment's heading and marks the amendment Accepted does not reopen it.

This amendment is **Accepted** (approved by Klas 2026-10-24, and signed by `security-auditor` 2026-10-25).

## Amendment 2026-11-19 (#2260, ADR 0186) — the D10 re-take for the junior list at `/junior`; approved by Klas 2026-11-19, signed by `security-auditor` 2026-11-20

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 1 fires for the junior list on its head clause, "any widening of the public surface": a new anonymous read, `GET /api/v1/public/job-ads/junior`, and a new public page that lists listed ads' titles and employers, narrowed by kommun and sorted by deadline, reached from a public post. Klas knew it fires when he decided the page on 2026-11-19. The conclusion is withdrawn **for the junior list only**: that read; the page at `/junior` with every combination of its three parameters; and the curated file `junior-it-list.v1.json` in the public repository. The page, the sitemap, the catalogue, the Search Console read path, the related section and the application link keep their conclusions. **[K]** Klas took the conclusion again for the junior list on 2026-11-19 (sign-off below). This amendment is the single home of the legal outcome for the junior list: ADR 0186 points here and does not restate it. It follows `security-auditor`'s plan read of 2026-11-19 (`docs/reviews/2026-11-19-2260-plan-security-auditor.md`, local). The merge waits for her signature. Without it the processing would rest on a withdrawn conclusion, and the notice's "Vi har vägt de intressena mot dina rättigheter" would be untrue for it (Art. 5(1)(a), 12(1), 14(2)(b)).

Sentences marked **[K]** are controller decisions, which Klas approved in the sign-off below; everything else is the record's facts and `security-auditor`'s reading.

**D1: unchanged,** and applied to the list as written. A person who looks for a first job in IT finds the open ads that fit that search, without an account.

**D2, necessity: re-taken.**
- *Why the list is needed.* The catalogue is newest first across Sweden with no filter (trigger 12), and the related section starts from an ad the visitor has already found. Neither lets a visitor without an account find the junior IT ads open now, or narrow them to a place.
- *Its own minimisation:*
  - seven row members: the catalogue's six and the deadline, which the job page already shows; no free text or excerpt; no `Url`, no application link and no Arbetsförmedlingen id on the wire or the page;
  - membership by one rule read from the ad itself: listed, in the Data/IT occupation field, and either in the curated set or titled by the headline pattern; nothing keyed by the visitor;
  - three parameters: kommun, one of two orders, page; no free-text search;
  - membership, order, count, kommun options and content read and classified per request through `JobAdPublication.IsListed(now)`;
  - `noindex, follow` on every answer, in no sitemap; no row value and no count in the title, meta, OpenGraph or Twitter tags; no JSON-LD;
  - the curated file carries Arbetsförmedlingen ids and nothing else from the reading.
- *Alternatives:*
  - a filter on the catalogue: trigger 12, and a place parameter on an indexable page is the pattern stage A rejected;
  - the list without a kommun filter: the visitor's "where" is not met, and the rows would be the same;
  - **[K]** an indexable list: each kommun view would be a place page in search results and would need the hub floor (N ≥ 100, E ≥ 25), which the junior set does not meet in most kommuner; Klas chose `noindex` on 2026-11-19;
  - behind sign-in: the post's readers have no account.

**D3: unchanged.**

**D4, the weights:**
- **W1: unchanged.** The list carries no free text.
- **W2: re-weighed at kommun scale.** The employer name is the list's main personal datum. A kommun view can hold a single row, so a sole trader's name can stand alone under a place. It is the row the ad's own page and the catalogue already show; the count beside the kommun adds nothing the row does not. What the view adds is reach for a direct visitor, by place. It adds no reach by name, because no answer of `/junior` is indexed. *Stock:* 2026-11-20 07:25Z, 142 listed junior ads, every one with an organisation number, 0 of personnummer shape, 0 without one, 0 not ten characters; 34 kommuner, 20 of them with exactly one junior ad. *Left:* a web-archive copy of a kommun view, out of reach.
- **W3:** handled by D11.
- **W4: narrowed for the list.** `noindex` keeps every answer out of the index, so there is no index association to wait out. A link preview, LinkedIn's included, carries the static title, description and shared image, never a row or a count. *Left:* web-archive copies, and copies readers make.
- **W5 at kommun scale.** What the list changes:
  1. A kommun view is a small, stable local list, so an early drop of one of its ads is visible from one request, without walking the catalogue.
  2. Ads erased by one request usually share an employer and often a kommun, so they can drop from one kommun view together.
  3. The deadline is public per row, so a drop before the deadline is visible without a page read. That alone is not the signal: employers end ads early all the time.
  4. The curated file gives the Arbetsförmedlingen id of up to 143 ads, so for those ads the comparison with Arbetsförmedlingen needs no page read. Joining the id to a row still needs a text match, which S4 already said is no protection to rely on.

  What does not change: the list cannot tell an ended ad from an erased one, and only a drop early relative to Arbetsförmedlingen carries the signal. **[K]** The design changes that would reduce the inference are worse: a kommun floor costs the filter its purpose in most kommuner; holding an erased row serves it against Art. 17(1); and removing an id from the curated file because of an erasure would publish a dated, permanent erasure signal, so the file is never edited for one (trigger 23). Erasures to date: 0 (`job_ads` erased, all time, 2026-11-20 07:25Z). *Done:* content, membership, count and options per request; no Arbetsförmedlingen id on the page or the wire; `noindex`. *Left:* the inference, at kommun scale.
- **The curated file.** `junior-it-list.v1.json`, an embedded resource in the public repository, holds 143 of the 144 Arbetsförmedlingen ids of Klas's reading of 2026-11-19: no label, year, place or note. By the record an external id is not personal data (`JobAd.Erase` keeps it on the tombstone on that ground, ADR 0106). Recorded beside that classification: the repository and its history are public and permanent from the first push, beyond the reach of an erasure on our side; and for an ad by a sole trader the id leads, through Arbetsförmedlingen's open API, to an organisation number that is a personnummer. Measured before the first push, counts only, on the box on 2026-11-20 at 07:10:52Z, over the reading's 144 ids: found 144; listed 142; outside the Data/IT groups 1; an organisation number of personnummer shape 0 (not ten digits 0, a third digit below 2 0); without an organisation number 0; erased 0. Klas, 2026-11-20, to whether that one id is left out: "Lämna ute det (Rek.)". It was removed inside a command that never printed it, in the unpushed commit that introduces the file, so no commit in the pushed history carries it; the file holds 143.
- **Art. 9.** The list holds only ads in the Data/IT occupation field, on both arms of its rule. None of the groups the Amendment 2026-10-11 names is in that field, so the list does not reach the processing that decision covers, and the decision is not extended to it. None of its three triggers fires. Her Art. 9 Blocker keeps its grade and stays unsigned.

**D5 gains the list's safeguards:** the seven-member row in a type of its own, pinned by a contract test and a wire test, with `PublicJobAdSummaryDto` unchanged; the answer's envelope of exactly two members, `rows` and `places`, and the kommun options `{municipalityConceptId, name, count}` and nothing else; the rule in D2 composed over `IsListed(now)` in one base query per request; three bound parameters and no free text; `no-store` on every answer; the policy `public-job-ad-junior-it`, 60 per 60 s per relayed client address, its own and never shared; `noindex, follow` on every answer and no sitemap entry; no row value and no count in metadata, and no JSON-LD; plain anchors on rows; the web reader relays only `pickForwardedHeaders`; no log line carrying a title, an employer or an id; no visitor-keyed measurement; the curated file's six keys pinned.

**D6:** (c) unchanged. (d) updated by W2, W4 and W5 above. (e) is D5.

**D7: no change.** The notice's "Annonsen visas också på en publik sida … Mottagare är därför allmänheten och sökmotorerna" and the policy's sentence stay true: the categories (title, employer, place, dates) and the recipients are those already named. The notice's "Vi har vägt de intressena mot dina rättigheter" becomes true for the list only at Klas's approval, so the merge cannot come before it. Signature 3's pinned text does not change.

**D8: a fifth addendum to DPIA #456 §8-B,** and not a new full DPIA (**[K]** Klas, answer 2), on the terms its text states: R-842-10 gains the list, unchanged at Low × Med; R-842-9 gains the kommun view, the deadline and the curated ids, unchanged at Med × Med; R-842-1, -3, -4 and -8 unchanged; the one new copy is the curated file; **[K]** the Art. 36(1) determination is re-confirmed, so no prior consultation with IMY is owed; the Art. 9 row is untouched. The addendum is a local file, written in the main copy by the driving session; Klas approves its text when it is written (her S2), and she does not sign an amendment whose DPIA no longer describes the processing.

**D9: unchanged.**

**D10.** Trigger 1 fired for the junior list, and Klas took the conclusion again for it on 2026-11-19. This withdraws no finding and none of D4's residuals. Four triggers are added, continuing the numbering after the amendments for S3 (5–7), S4 (8–9), S5 (10–12), the Search Console read (13–14), S6b (15–17) and the application link (18–19). Their wording is `security-auditor`'s:

20. The junior list made findable through a search engine: `noindex` removed from or weakened on any answer of `/junior`, with any combination of its parameters; `/junior` or any of its parameter addresses in any sitemap; a canonical from it to any other address; or a `robots.txt` rule that hides its `noindex` from a crawler. A place or another facet as a path (`/junior/<kommun>`) is a new public page, which is trigger 1.
21. A junior row member outside the seven (`id`, `title`, `companyName`, `municipalityName`, `regionName`, `publishedAt`, `expiresAt`), or any other ad value anywhere on the page; a row value or a count in the page's title, meta, OpenGraph or Twitter tags; any JSON-LD on the page; or any count or option keyed by employer.
22. Junior membership, order, count, kommun options or row content not read and classified through `JobAdPublication.IsListed(now)` at request time: a column, a snapshot, a precomputed or materialised table, any process or Next cache, ISR, a static render, a CDN, or a hand-written copy of the predicate. Also the selection widened: the Data/IT field dropped from either arm or widened, the headline pattern loosened, a parameter beyond kommun, the two orders and page, a free-text search, or any selection keyed by the visitor (sign-in state, history or location). Narrowing the pattern or the set is not a trigger.
23. The curated file carrying anything beyond its six keys (`//`, `juniorItListVersion`, `readAt`, `occupationFieldConceptId`, `headlinePattern`, `curatedExternalIds`), such as a label, a year, a place, a note, a title, an employer or our own id, or a comment about any single ad; ids added other than by a new reading taken by Klas, recorded with its date and a count like M4's; or any id removed because of an erasure, a request or a complaint. A new reading replaces the set as a new version.

The readings recorded with them:
- **Trigger 2:** the merge-day reading in D11.
- **Triggers 3 and 4:** no event known on 2026-11-19.
- **Trigger 5:** not fired by the list: nothing is pushed. **[K]** The post on Jobbliggaren's LinkedIn page that links to `/junior`, its first comment and any image or video are outside the trigger as long as they carry the address `/junior`, Klas's own words and aggregate counts only: no title, no employer, no `/jobb/<uuid>` address, no Arbetsförmedlingen link and no image of a row (Klas, answer 3). Anything else in them is a push of ad content to a third party, which is trigger 5 and needs its own reading, Chapter V included, before the post.
- **Triggers 6 and 7:** not fired. There is no JSON-LD on `/junior`, the group test pins JSON-LD to one file, and `job-posting-json-ld.ts` is unchanged.
- **Triggers 8 and 9:** not touched. The list is in no sitemap.
- **Triggers 10–12:** not fired. The catalogue's markup, membership, order and count are unchanged. **[K]** Trigger 12 is not met by moving a filter to another address: the junior list is a page of its own, re-taken here as trigger 1 requires, and the catalogue stays without a filter, sort, search or place parameter.
- **Triggers 13 and 14:** not touched.
- **Triggers 15–17:** not fired. The related section is unchanged.
- **Triggers 18 and 19:** not fired. No application link is on the junior wire or page.
- **The Amendment 2026-10-11 (Art. 9):** D4 above.

**D11: the merge-day reading (W3).** S2-P3 with the current blob (`ea21c16`), counts only, on the merge's UTC day, before `agents-done`; validated 0 in every field and in both readings of the link. The same minute, totals only, over the junior set as the handler defines it (the file's pattern and ids, the Data/IT groups): listed junior ads; with an organisation number; personnummer-shaped; without one; not ten characters; kommuner; kommuner with exactly one junior ad; and `job_ads` erased, all time. It is recorded here and in the record table of `docs/runbooks/public-job-page-publication-count.md`. A validated count above 0 fires trigger 2, and the PR stops. A personnummer-shaped or not-ten-characters count above 0 goes back to `security-auditor` before the merge. If the merge slips past that UTC day, the reading is taken again.

**The merge-day reading (counts only).** 2026-11-20, release sequence 1675 (source `354e4a926`), `--status` consistent before (07:24:50Z) and after (07:25:30Z). S2-P3 with query blob `ea21c16` (07:24:50–07:25:10Z): listed 43 431; shaped 801 (application link 626 stored and 626 decoded, description 219); **validated 0** in every field and in both readings of the link; link host other than Arbetsförmedlingen 0. The junior set as the handler defines it (the file's 143 ids and pattern, the Data/IT field's 12 groups; 07:25:28Z): 2026-11-20 07:25Z, 142 listed junior ads, every one with an organisation number, 0 of personnummer shape, 0 without one, 0 not ten characters; 34 kommuner, 20 of them with exactly one junior ad; `job_ads` erased, all time, 0. Recorded also in `docs/runbooks/public-job-page-publication-count.md`.

**What the signature reads with** (her S1–S16). She signs at her scoped re-check of the PR's final head, read with ADR 0186 as delivered and with the fifth addendum to DPIA #456 §8-B as Klas approves its text. The delivered properties are those of D5 above and ADR 0186 D1–D8. Scope (her S14): no migration, package, `deploy/` diff, ACL change or `PROTECTED_PREFIXES` change; no new recipient, sub-processor, transfer or PII field; nothing pushed to anyone; edge exposure unchanged.

**Her signatures, and their renewal.** Each of these lapses by its own words now, because trigger 1 fires after it:
- the application link, 2026-10-25 (#2239, `e2e889916`), and with it the renewals it carried:
  - S6b, 2026-10-24 (#2210);
  - through S6b: S5, #2180, and S4, #2168, both 2026-10-18, and the page's signatures of 2026-10-12 (D1–D11 and signature 3) and 2026-10-17 (S3, #2160);
  - Search Console, 2026-10-19 (#2189).

Read with D10's scope rule, none of the lapses withdraws anything. The pointer amendment of 2026-10-24 (#2216) names no lapse ground and does not lapse. The Amendment 2026-10-11 is, as always, not covered. She renews the lapsed signatures at the final head on these conditions:
- **R1 (the link):** `PublicJobAdDto`, `PublicApplicationLink`, their tests and the link's markup are byte-unchanged.
- **R2 (S6b):** the related read path and its tests are byte-unchanged, and `PublicJobAdList` and its tests are byte-unchanged (the junior row is a component of its own), so the related section's render is identical.
- **R3 (S5, S4):** the catalogue's and the sitemap's code and tests are byte-unchanged; the catalogue's render is identical; `publicJobAdUrl` and `publicCatalogueUrl` give the same output; the sitemap's pages part is unchanged.
- **R4 (the page, S3):** `content-legal.json` (sv, en), `content-legal-signed-copy.test.ts`, `job-posting-json-ld.ts` and its test are byte-unchanged.
- **R5 (Search Console):** the workflow, script, suite, samples and `auth` pin are byte-unchanged.
- **R6 (the pointer, ADR 0183 D7):** the share family, `/delningsbild`, the job page's `generateMetadata` and `deploy/` are byte-unchanged; `proxy.ts` is byte-unchanged or carries a stated delta that changes no existing route's branch.

In every suite, `git diff -U0` removes no assertion line beyond the declared ones: the group test's page list and reader list.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-11-19, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-11-19-2260-plan-security-auditor.md`, put to him through AskUserQuestion). The questions are quoted as she wrote them in the escalation, and his answers without edits:
1. To her question 1, on the re-take:

   > 1. **Godkänner du omprövningen för juniorlistan?** Den skrivs som ett daterat tillägg till ADR 0166 och säger:
   >    - Syftet är oförändrat: den som söker sitt första IT-jobb hittar de öppna annonserna utan konto.
   >    - Listan visar öppna annonser inom Data/IT som antingen finns bland de 144 annons-id du läste fram 2026-11-19 eller har en juniorrubrik. Varje rad visar titel, arbetsgivare, kommun, län, publiceringsdatum och sista ansökningsdag. Den visar aldrig annonstext, ansökningslänk eller länk till Arbetsförmedlingen. Man kan välja kommun och sortera på datum eller sista ansökningsdag, inget annat. Allt läses vid varje visning, så en raderad annons försvinner direkt ur listan, ur antalet och ur kommunvalet.
   >    - Sidan har noindex och finns inte i någon webbplatskarta. Därför kräver jag inget golv för kommunvalet. För ortssidor kräver jag minst 100 annonser och 25 arbetsgivare. En kommun med en enda annons visar samma rad som annonsens egen sida. Det som tillkommer är att den som besöker sidan kan hitta en arbetsgivare per ort, och för en enskild firma kan namnet vara ett personnamn. Tas noindex bort gäller golvet.
   >    - Risken att en radering kan härledas blir billigare i en liten kommun. Den som bevakar en kommun kan se en annons försvinna, och annonser som raderas på samma begäran kan försvinna samtidigt. Det skiljer fortfarande inte en avslutad annons från en raderad. Varje ändring som minskar risken gör kommunvalet eller raderingen sämre.
   >    - De 144 id:na ligger i det publika repot, utan etiketter, år, orter eller anteckningar. Ett id räknas inte som personuppgift i vår dokumentation. Men repot och dess historik är publika för alltid från första push, och för en enskild firma leder id:t via Arbetsförmedlingens öppna API till ett organisationsnummer som är ett personnummer. Därför räknas id:na mot databasen innan de pushas, bara som antal. Filen ändras aldrig för att en annons har raderats, eftersom en sådan ändring skulle bli en daterad, publik signal om raderingen.
   >    - Art. 9: listan visar bara annonser inom Data/IT. Ditt beslut från 2026-10-11 om personlig assistans berörs därför inte och behöver inte utvidgas.
   >    - Katalogen på /lediga-jobb får fortfarande inget filter. Juniorlistan är en egen sida, och den omprövas här.
   >    - Personnummerräkningen (S2-P3) görs om samma dag som PR 1 mergas, bara som antal, och måste visa 0. Samma minut räknas enskilda firmor i juniorlistan och antalet raderade annonser.
   >    - Notisen och integritetspolicyn stämmer som de står och ändras inte.
   >    - Fyra nya triggers (20–23) läggs till:
   >      - sidan blir sökbar;
   >      - en uppgift utöver de sju, eller en rad eller ett antal i sidans titel, beskrivning eller förhandsvisning;
   >      - något som inte läses vid varje visning, eller ett bredare urval;
   >      - id-filen får något utöver id:na, eller ändras för att en annons har raderats.
   >
   >    (Rek.: Ja. Svarar du nej mergas inte PR 1.)

   "Ja (Rek.)": the re-take of this ADR's conclusion for the junior list, as D1–D11 above list it, including that the list holds only Data/IT ads on both arms and so does not reach the processing his decision of 2026-10-11 covers, and triggers 20–23.
2. To her question 2, on the DPIA:

   > 2. **Godkänner du ett femte tillägg till DPIA:ns §8-B, inte en ny full DPIA och inget förhandssamråd med IMY?** Tilläggen anger i dag var en enskild firmas namn syns, och ingen av de listorna kan avgränsas till en ort. Det femte tillägget lägger till juniorlistan och id-filen och skriver vad som gäller för dem. Jag föreslår att bedömningarna står kvar: Låg × Medel för namnet och Medel × Medel för risken att en radering kan härledas. Art. 9-raden berörs inte. Du godkänner texten när den är skriven. (Rek.: Ja. Utan tillägget signerar jag inte, och då mergas inte PR 1.)

   "Ja (Rek.)": a fifth addendum to DPIA #456 §8-B and not a new full DPIA, and no Art. 36 prior consultation, on the ratings in D8.
3. To her question 3, on the LinkedIn post:

   > 3. **Bär LinkedIn-inlägget bara adressen /junior, dina egna ord och antal?** Frågan gäller inlägget, den första kommentaren och en eventuell bild eller video. Då skickar vi inga annonsuppgifter till LinkedIn, och trigger 5 utlöses inte. En annonstitel, en arbetsgivare, en annonsadress eller en skärmbild av listan i inlägget innebär att annonsinnehåll skickas till en tredje part. Det kräver en egen omprövning innan inlägget publiceras, med en bedömning av överföring till tredje land. (Rek.: Ja, bara adressen, mina egna ord och antal.)

   "Ja, bara det (Rek.)": the post, its first comment and any image or video carry only the address `/junior`, Klas's own words and aggregate counts, so trigger 5 is not fired; anything else in them needs its own reading before the post.

Earlier the same day, at the plan stage (ADR 0186), Klas decided the page itself: "Ny öppen sida /junior (Rek.)" and "noindex (Rek.)". D2 relies on both.

**Signature:** `security-auditor`, 2026-11-20, on her scoped re-check of PR [#2262](https://github.com/klasolsson81/jobbliggaren/pull/2262) at head `86f438e33`, re-verified at heads `c75f499c2` and `26e20ac27`: signs this amendment, D1–D11 as re-taken for the junior list, D10 triggers 20–23, the readings for triggers 2–19 and for the Amendment 2026-10-11 recorded under D10 (the trigger-5 reading for the LinkedIn post on Klas's answer 3 included), the residuals D4 names as *Left*, as residuals, the curated file's reading before its first push (2026-11-20 at 07:10:52 UTC, over the reading's 144 ids: found 144; listed 142; outside the Data/IT groups 1, left out on Klas's word "Lämna ute det (Rek.)" before the branch's first push, which GitHub registers at 07:21:04 UTC; personnummer-shaped 0; without an organisation number 0; erased 0), and D11's merge-day reading of 2026-11-20 at 07:24:50–07:25:30 UTC (validated 0 in every field and in both readings of the link; over the junior set, personnummer-shaped 0, without an organisation number 0 and not ten characters 0; `job_ads` erased, all time, 0), read with Klas's answers to questions 1–3 as quoted above and with the fifth addendum to DPIA #456 §8-B as Klas approved its text on 2026-11-20 (local): a junior row carries exactly the seven members of `PublicJuniorItJobAdDto` (`id`, `title`, `companyName`, `municipalityName`, `regionName`, `publishedAt`, `expiresAt`), its `id` a GUID, in an envelope of exactly `rows` and `places`, and a kommun option is `{municipalityConceptId, name, count}` and nothing else, with `PublicJobAdSummaryDto` and `PublicJobAdList` unchanged; membership is `JobAdPublication.IsListed(now)` and the Data/IT field's groups and either a curated id or the headline pattern, composed in LINQ into one base query from which the rows, the total and the kommun options are read per request at one `now`, with the ids and the pattern bound as parameters and never SQL text, the entity never materialised, and never a column, a snapshot, a cache or a copy of the predicate; a curated id outside the field never lists, and an ad removed by the stream, past its deadline, expired by `ExpireJobAdsJob` or erased leaves the rows, the total and the options in the same request; the API binds `municipality` (the concept-id form, at most 32 characters), `sortBy` (two values) and `page` (1–100, past the end a 404) and nothing else, and there is no free-text search; `no-store` is on the API's 200, 400, 404 and 429 and on the web's 200, 404 and 5xx, and the web caches nothing; `public-job-ad-junior-it` allows 60 per 60 s per relayed client address, its own policy, never shared; every 200 of `/junior`, the empty kommun included, is `noindex, follow` and its 404 is `noindex`, no sitemap entry or canonical names it, `robots.ts` is unchanged, no row value and no count reach the title, meta, OpenGraph or Twitter tags, there is no JSON-LD, rows are plain anchors, the pager never prefetches, and the page reads no session; the web reader relays only `pickForwardedHeaders`, with `no-store` and `redirect: "manual"`, and relays no cookie or `Authorization`; nothing of the junior read is logged beyond the handler's name and duration, and the loader's errors name no id; nothing is counted per visitor and no campaign parameter sets a cookie; the curated file carries exactly its six keys and 143 distinct eight-digit ids, pinned by the loader's test, and no commit in the pushed history carries an id the delivered file lacks; nothing is pushed to anyone. The Art. 9 paragraph is signed as a property of that rule, Data/IT on both arms, and not as an extension of Klas's decision of 2026-10-11. It renews, for the page, sitemap, catalogue, related-section and application-link scope, her signature of 2026-10-25 for the application link (#2239), and through it her signatures of 2026-10-24 for S6b (#2210), of 2026-10-18 for S5 (#2180) and S4 (#2168), and of 2026-10-12 (D1–D11 and signature 3) and 2026-10-17 (S3, #2160) for the page; and her signature of 2026-10-19 for the Search Console read path (#2189). R1–R6 hold at head `26e20ac27`: against `354e4a926`, `PublicJobAdDto`, `PublicApplicationLink`, `PublicJobAdSummaryDto`, `PublicJobAdList`, the related read path, the catalogue's and the sitemap's code, `publicJobAdUrl`, the job page's route, `content-legal.json` (sv and en), `content-legal-signed-copy.test.ts`, `job-posting-json-ld.ts`, the workflows, the share family, `/delningsbild`, `proxy.ts`, `robots.ts`, `deploy/` and their tests are byte-unchanged, except `seo-canonical.test.ts`, which leaves `./(public-job)/junior/page.tsx` out of its derivation by that exact path and pins it noindex with no canonical, its derivation over every page at `354e4a926` unchanged; and no assertion line is removed. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 5–23 included (trigger 1's "any widening of the public surface" for the junior list is the firing this amendment answers), and with any change to this amendment's text, to the properties above or to that addendum; a new reading that replaces the curated set is trigger 23 and needs its own count before its first push. A merge after 2026-11-20 UTC needs a fresh S2-P3 reading and the junior-set count appended to D11 under its own rule, which does not reopen it unless its validated count is above 0, which is trigger 2, or the junior set reads a personnummer-shaped organisation number or one that is not ten characters. A pure base merge onto `26e20ac27` does not reopen it. The edit that writes this line, updates the amendment's heading, marks the amendment Accepted, and changes ADR 0186's and its README row's "awaits security-auditor's signature" to signed does not reopen it.

ADR 0166 remains **Accepted** for D1–D11 for the page, and for the sitemap, the catalogue, the related section and the application link by their amendments. This amendment is **Accepted** (Klas 2026-11-19; signed by `security-auditor` 2026-11-20).

## Amendment 2026-11-20 (#2264, ADR 0187) — the D10 re-take for the junior list's stored assessment; approved by Klas 2026-11-20, signed by `security-auditor` 2026-11-20

D1–D11 and the earlier amendments stand, and nothing above is rewritten. D10's triggers 22 and 23, added by the Amendment 2026-11-19, fire for the junior list.

Trigger 22 fires on both of its halves:
- **The first half.** Membership is now computed from a verdict and a decision stored per ad in `job_ad_junior_assessments`, a precomputed table in the trigger's own words. A Worker sweep writes the verdict, and an audited admin command writes the decision.
- **The second half.** The selection widens beyond the headline pattern and the curated set. It adds rules over the title and the post-scrub description, Arbetsförmedlingen's own experience mark, a years reader, and Klas's decisions in an admin queue.

Trigger 23 fires because `junior-it-list.v1.json` is replaced by a rules file with more than its six keys, and because the reading's ids are added to.

The conclusion is withdrawn **for the junior list only**:
- `GET /api/v1/public/job-ads/junior`;
- the page at `/junior`, with every combination of its three parameters;
- the rules file `junior-rules.data-it.v1.json` in the public repository.

The page, the sitemap, the catalogue, the Search Console read path, the related section and the application link keep their conclusions. The junior filter on `/jobb` (#2261), a signed-in count or link on `/jobb` (#2265) and the admin queue are not public surfaces, so they lie outside the conclusion. Each composes `JuniorMembership` and never copies it.

**[K]** Klas took the conclusion again for the junior list on 2026-11-20 (sign-off below).

This amendment is the single home of the legal outcome for the change: ADR 0187 points here and does not restate it. It follows `security-auditor`'s plan read of 2026-11-20 (`docs/reviews/2026-11-20-2264-plan-security-auditor.md`, local). The merge waits for her signature. Without it the widened list would rest on a withdrawn conclusion, and the notice's "Vi har vägt de intressena mot dina rättigheter" would be untrue for it (Art. 5(1)(a), 12(1), 14(2)(b)).

**D1: unchanged.** A person who looks for a first job in IT finds the open ads that fit that search, without an account.

**D2, necessity: re-taken.**
- *Why the change is needed.* The headline rule finds about half of the junior ads (ADR 0186, R1), and the curated set ages as its ads close. The driving session's harness measured this against Klas's reading on 2026-11-20 at 10:00Z, counts only, over the rule file of commit `1be6f9976`. Its version is `1.0.0+a6bab50a` when a CRLF checkout hashes it and `1.0.0+0d07bb80` as LF. The delivered file has the same patterns, conditions, rule order and years block. It differs only in the `//` text, in the reading's ids, and in the four `auto` flags the criterion admits, and the harness sets those flags per criterion itself (`security-auditor`, measured at head `5b96cb60b`):
  - 250 of the reading's 254 ads were retrievable.
  - Under the criterion below, the automatic rules show 82 ads, 80 of them right; both wrong ones are labelled not junior. They exclude 48, 47 of them right. 120 go to the queue.
  - Over the 2 850 Data/IT ads listed in the snapshot, 256 are candidates. Under the criterion and without the reading, the rules give 84 a Junior verdict and 130 Unclear, and every other ad NotJunior. With the reading's ids as the first step, the list would hold 144, before any decision in the queue.
  - The queue for new ads: a mean of 4.0 a day over the last seven days, at most 9.
  - Arbetsförmedlingen's experience mark is present on 43 860 of 43 860 snapshot ads and on 894 of 894 stream upserts.

  *Not measured:* the precision is measured against the same reading the rules were tuned on, so it is optimistic. The no-signal outcome cannot be measured, because ads without a candidate signal were never read.
- *What is stored.*
  - **On `job_ads`, two nullable columns.** The ingest funnel (`SetSourcePayload`) writes both. The contact-scrub backfill (`ApplyContactScrubBackfill`) recomputes the fingerprint when it rewrites the text. No bulk write reaches either (`JobAdRawPayloadDerivationGuardTests`):
    - `experience_required`, Arbetsförmedlingen's boolean;
    - `junior_input_fingerprint`, a SHA-256 over the post-scrub title and description, the occupation group and the mark.
  - **In `job_ad_junior_assessments`, one row per classified ad,** keyed by the ad's id, with a foreign key to `job_ads` (`ON DELETE CASCADE`). The row holds:
    - the verdict, as an enum name;
    - the deciding rule's id, in lower-case kebab and taken from the file;
    - the rule-set version: the declared version and eight hex digits of SHA-256 over the file's bytes;
    - the classified fingerprint, a stamped copy of the input fingerprint the sweep read;
    - the time of classification;
    - Klas's decision, as an enum name, and its time, which a CHECK keeps whole.
  - **Nothing else.** No title, text, matched span, employer, organisation number or user id is stored, and no membership: the table holds verdicts and decisions, never the list. Who decided is recorded in `audit_log` and nowhere else.
  - **Art. 17.**
    - `Erase()` nulls the input fingerprint.
    - In the same unit of work, the erasure command deletes the erased ad's assessment row.
    - A sweep that read the ad before the erasure committed can write a row after it (`JuniorAssessmentErasureRaceTests`). So every tick of the sweep first deletes the assessments of erased ads, before its kill-switch and its field resolution, and does so again last. Such a row lasts until the next tick at most.
    - In `ErasureCascadeRegistry`, both fingerprints are classified `Erased`, with derivation grounds.
    - The experience mark, and the assessment's verdict, rule id, version and decision, are `NotRecruiterData`, under a ground that names the three writers.
- *Who writes them:*
  - **The ingest funnel** writes the mark and the input fingerprint, and classifies nothing. The contact-scrub backfill recomputes the fingerprint when it rewrites the text.
  - **The sweep,** `ClassifyJuniorJobAdsJob`, runs every two minutes. It takes the listed ads in the enabled field that either have no assessment, or have a stamped fingerprint that differs from the input fingerprint, or carry a rule-set version that is not current.
    - It reads an `AsNoTracking` projection of seven fields: id, external id, post-scrub title, description, occupation group, mark and input fingerprint. It never reads `raw_payload`, the contacts or the organisation number, and it never writes `job_ads`.
    - It creates or reclassifies the assessment through `JobAdJuniorAssessment.Classify` and `Reclassify`.
    - A match timeout yields Unclear under `match-timeout` and stamps the fingerprint, so the ad is not retried in a loop.
    - It deletes the assessments of erased ads at the start and at the end of every tick, whatever its kill-switch says.
  - **The decision** is written only by `DecideJuniorJobAdCommand`, through `JobAdJuniorAssessment.Decide`, under the Admin policy, audited as `Admin.JuniorDecisionRecorded` with the ad's id.
  - **An architecture test pins the callers** (`JuniorClassificationWriterGuardTests`, a source scan of `src/`). Only the sweep calls `JobAdJuniorAssessment.Classify` and `Reclassify` and builds a `JuniorFieldClassifier`. Only the decide handler calls `Decide`. In `src/`, the rules run only through `JuniorFieldClassifier`. The phase-0 measurement lives under `tests/`, outside the scan.
- *What stays per request.* Membership is `JuniorMembership.Of(assessments, groups)`: the ad's occupation group is among the enabled field's groups, and it has an assessment whose decision is `Junior`, or whose decision is absent and whose verdict is `Junior`. It is composed under `JobAdPublication.IsListed(now)` in every read of the list. The read does not filter by rule-set version. Content, order, count and kommun options come from that one base, per request.
- *The order of decision.* An ad in the enabled field is classified in this order:
  1. The reading's junior ids, as Junior under the reading's rule id.
  2. NotJunior under `no-signal`, for an ad that is not a candidate.
  3. For a candidate, the rules in file order. The first rule whose conditions all hold decides, and a rule that is not automatic yields Unclear under its own id.
  4. Unclear under `candidate-only`.

  A match timeout yields Unclear under `match-timeout`.

  Klas's decision is not a step of the classification. It is stored beside the verdict, and the read puts it first: `JuniorMembership` admits an ad whose decision is `Junior`, or whose decision is absent and whose verdict is `Junior`.

  **[K]** A rule is automatic only when its point precision against Klas's reading is at least 95 % on at least 10 cases. On 2026-11-20 four rules meet it:
  - `title-junior`, 70 of 70, shows;
  - `text-seek-junior`, 42 of 44, shows;
  - `title-senior`, 29 of 30, excludes;
  - `text-mentor-only`, 34 of 35, excludes.

  Every other rule yields Unclear under its own id, which puts the ad in the queue.
- *The queue.* `/admin/juniorjobb`, behind the Admin policy: internal processing by the controller himself, with no recipient.
  - A row carries the title, the employer, the kommun, the publication date, the last application day, the rules' verdict with its rule's label, and Klas's decision. It links to the ad's page, `/jobb/<id>`, by the ad's internal id.
  - It carries no ad text, no Arbetsförmedlingen id and no organisation number.
  - The tab *Visas på /junior* composes `JuniorMembership`. A test reads that tab and `/junior` through their real handlers over the same rows, and finds the same ads (`AdminJuniorQueueHandlerTests`).
  - Every tab composes `IsListed(now)`.
- *Alternatives:*
  - **The headline rule and the curated set alone** (ADR 0186): finds about half, and ages.
  - **The verdict and the decision as columns on `job_ads`.** Rejected by `senior-cto-advisor` on 2026-11-20. With columns, the sweep would have to load the whole ad, `raw_payload`, contacts and organisation number included, only to write four values. As its own aggregate, the sweep reads a narrow projection and never writes the ad.
  - **[K] The reading in both directions.** Rejected by Klas on 2026-11-20. "Not junior" is a datum of his reading that neither the ad nor the list shows, and it would be public for good. Its cost, measured the same day: 111 of the reading's not-junior ads are listed; under the criterion, 63 of them go to the queue once, 46 are excluded, and 2 are shown until Klas vetoes them.
  - **The rules in SQL at request time:** two regex engines again, the database's locale back in the match, and a scan of the description on every request.
  - **A model in ingestion:** an AGENTS.md §5 / ADR 0071 stop, not an option.
  - **A recurring agent run:** CLAUDE.md §9.2 (c).
  - **Every rule automatic:** fails the criterion.

**D3: unchanged.**

**D4, the weights:**
- **W1: unchanged.** The list carries no free text. The sweep reads the post-scrub description to reach a verdict and stores none of it.
- **W2 at the widened size.** As in the Amendment 2026-11-19, the employer name is the list's main personal datum, and a kommun view can hold a single row.
  - *Stock before the merge.* From the harness's M4 (b) line under the criterion, over Arbetsförmedlingen's snapshot on 2026-11-20 at 10:00Z (the rule file of commit `1be6f9976`; see D2), over the ads the criterion's automatic rules and the reading would show:
    - an organisation number of personnummer shape: 0;
    - without one: 0;
    - not ten characters: 0;
    - 34 kommuner, 20 of them with exactly one ad;
    - 2 ads without a kommun.
  - *Stock after the deploy:* D11.
  - *Left:* a web-archive copy of a kommun view, out of reach.
- **W3:** handled by D11.
- **W4: unchanged.** `noindex` on every answer.
- **W5 at the widened size.** What the change adds:
  1. Klas's decision is a second reason, besides closing, for an ad to leave `/junior` while it is still listed elsewhere. That makes a drop from the list a weaker erasure signal, not a stronger one.
  2. His decision is the remedy for a recruiter's complaint or objection about the list, and it never edits the file (trigger 23).
  3. An assessment is kept per ad, but every read composes `IsListed(now)`, so an erased ad still leaves the rows, the total and the kommun options in the same request. `Erase()` nulls its input fingerprint. The erasure command deletes its assessment row, and the next tick at the latest deletes a row that a racing sweep wrote.

  **[K]** The file's reading holds junior ids only, so it publishes no verdict the list does not show itself. Erasures to date: 0 (on the box, 2026-11-20 16:53Z and 16:58Z, release sequence 1681). *Left:* the inference at kommun scale, as before.
- **The rules file.** `junior-rules.data-it.v1.json`, an embedded resource in the public repository, replaces `junior-it-list.v1.json`. It carries:
  - the keys its loader test pins at `a860452fb`;
  - generic patterns, none of which names an employer, a person or a place, or quotes an ad;
  - the rules in their order, with their `auto` flags;
  - a reading block of exactly `ruleId` and `junior`.

  The reading holds 145 Platsbanken ids: all 143 of v1's, and 2 junior-labelled ids from the reading's later additions. Beyond v1, the reading has 3 junior-labelled ids. The driving session checked them against JobTech on 2026-11-20, counts only: 1 is outside the Data/IT field, and the file does not carry it; 2 were kept. Every v1 id is in the file (`v1_missing 0`, measured locally by `security-auditor` at head `5b96cb60b`), so no id has left the set, erased or not.

  By the record an external id is not personal data (ADR 0106). But the repository and its history are public and permanent from the first push. And for a sole trader's ad, the id leads through Arbetsförmedlingen's open API to an organisation number that is a personnummer.

  Measured before the first push, counts only, on the box on 2026-11-20 at 11:02:03Z, over the file's 145 ids and the Data/IT field's 12 occupation groups: found 145 (not found 0); listed 143; outside the Data/IT groups 0; erased 0; an organisation number of personnummer shape 0, not ten digits 0; without an organisation number 0. The file is never edited because of an erasure.
- **Profiling.** The rules evaluate a vacancy's stated requirements, not personal aspects of a natural person, and no decision about a person follows. The classification is not profiling within Art. 4(4), and Art. 22 does not apply.
- **Art. 9: unchanged.** Only the Data/IT field is enabled, and the field's groups are a read-side conjunct of membership. A test pins that exactly one field is enabled. Another field is trigger 22, and Art. 9 is read again for it.
- **The reading's working copy.** **[K]** A minimised copy of Klas's reading is kept outside every repository, at `C:\DOTNET-UTB\Jobbliggaren-junior-facit\junior-facit.json`. It holds the id, the label and the minimum and maximum years, and nothing else, and it exists to re-measure the rules. It is deleted on 2027-05-18, when the reading's last ad closes. It is not personal data on the record, and the processing register states it.

**D5 gains the change's safeguards:**
- Only two nullable columns are added to `job_ads`: the experience mark, which the ingest funnel alone writes, and the input fingerprint, which the ingest funnel writes and the contact-scrub backfill recomputes. No bulk write reaches either. The per-ad assessment table holds verdicts and decisions, and never membership, text or a matched span.
- Only the sweep writes a verdict, from the versioned file. Only the audited admin command writes a decision, and every read puts the decision ahead of the verdict. An architecture test pins the callers.
- Membership is `JuniorMembership`, composed per request under `IsListed(now)` with the enabled field's groups, in one base for the rows, the total and the options. It is never copied.
- The sweep reads a seven-field `AsNoTracking` projection, never `raw_payload`, the contacts or the organisation number, and never writes `job_ads`.
- A match timeout is recorded as Unclear and never retried in a loop.
- The sweep logs counts and an exception's type name only.
- The Domain enforces kebab rule ids and a closed version alphabet.
- An erasure nulls the input fingerprint and deletes the assessment row in one unit of work. Every tick of the sweep deletes, first and last, any assessment left on an erased ad.
- Exactly one field is enabled, and a test pins it.
- The reading block holds junior ids only.
- The queue is Admin-only and `private, no-store`, with no ad text.
- The junior row, envelope, page, reader, metadata and policy of the Amendment 2026-11-19 are unchanged.

**D6:** (c) unchanged. (d) updated by W2 and W5 above. (e) is D5.

**D7: no change.**
- The notice and the policy name the categories (title, employer, place, dates) and the recipients. They do not describe how the list is chosen, and `content-legal.json` (sv) carries no junior copy (2026-11-20).
- The notice's "Vi har vägt de intressena mot dina rättigheter" becomes true for the widened list only at Klas's approval, so the merge cannot come before it.
- Signature 3's pinned text does not change.

**D8: a sixth addendum to DPIA #456 §8-B,** on the terms its text states:
- R-842-10 gains the widened list, unchanged at Low × Med.
- R-842-9 gains the decision as a non-erasure reason to leave the list, unchanged at Med × Med.
- For the junior list it supersedes three statements of the fifth addendum: that the list is "titled by a fixed headline pattern", that "the list adds no store", and that "each row is classified per request".
- **[K]** The Art. 36(1) determination is re-confirmed.
- The Art. 9 row is untouched.

The addendum is a local file, written in the main copy by the driving session, and Klas approves its text.

**D9: unchanged.**

**D10.** Triggers 22 and 23 fired for the junior list, and Klas took the conclusion again on 2026-11-20. This withdraws no finding and none of D4's residuals. For the junior list, triggers 22 and 23 are replaced by the wording below, and trigger 24 is added. The wording is `security-auditor`'s:

22. Junior membership, order, count or kommun options not computed at request time from the per-ad assessments, as `JuniorMembership` defines it, under `JobAdPublication.IsListed(now)` and the enabled field's groups. The assessment table holds verdicts and decisions, one row per ad, and never membership. So this trigger covers all of these:
    - membership read instead from a stored membership flag or member list, a snapshot, any process or Next cache, ISR, a static render or a CDN;
    - a hand-written copy of `JuniorMembership` in place of a composition of it;
    - a verdict written by anything but the sweep, from the versioned rules file, through the assessment's classification methods;
    - a decision written by anything but the audited admin command, through `Decide`;
    - any rule, the reading included, outranking Klas's decision.

    Also any widening of the selection:
    - a second occupation field enabled, or the field widened;
    - a rule made automatic, or an automatic rule's pattern loosened, without a measurement against Klas's criterion of 2026-11-20 recorded with its date. The criterion is a point precision of at least 95 % on at least 10 cases, against his reading, or, once that copy is deleted, against his recorded decisions, by counts only;
    - a parameter beyond kommun, the two orders and page;
    - a free-text search;
    - any selection keyed by the visitor.

    Narrowing a rule, turning its `auto` off or removing it is not this trigger.
23. The rules file carrying any of these:
    - a key, at any level of the file, beyond those the loader maps at `a860452fb`;
    - a pattern that names an employer, a person or a place, or that quotes one ad;
    - a comment about any single ad;
    - a reading that holds anything beyond junior ids: a not-junior id, a direction, a label, a year, a place or a note.

    Also ids added other than by a new reading taken by Klas, recorded with its date and with a count like M3's before its first push; or any id removed because of an erasure, a request or a complaint. The remedy for a complaint or an objection is Klas's decision in the admin queue, never the file. A new reading replaces the set as a new version.
24. Any of these:
    - a stored junior value beyond the two `job_ads` columns (`experience_required`, `junior_input_fingerprint`) and the columns of `job_ad_junior_assessments` that the migration of `a860452fb` adds (the ad's id, verdict, rule id, rule-set version, classified fingerprint, classified at, decision, decided at), and above all a matched span;
    - that table holding membership, a title, an employer, or any value read from the ad's text;
    - the sweep reading anything beyond its projection (id, external id, post-scrub title and description, occupation group, experience mark, input fingerprint), in particular `raw_payload`, the contacts or the organisation number;
    - the sweep writing `job_ads`;
    - the purge of erased ads' assessments removed, made conditional, or moved after the sweep's kill-switch or field resolution; an erased ad keeping its input fingerprint;
    - a log line of the sweep carrying more than counts and an exception's type name, or a log line of the queue's handlers carrying more than the request's type name, its duration and, on failure, its exception;
    - ad text, an Arbetsförmedlingen id or an organisation number in the queue's rows.

The readings recorded with them:
- **Trigger 1:** not fired by the change. There is no new public page or read; a signed-in count and the queue are not public surfaces.
- **Trigger 2:** D11.
- **Triggers 3 and 4:** no event known on 2026-11-20.
- **Trigger 5:** not fired. Arbetsförmedlingen is read and nothing is pushed. Klas's answer 3 of 2026-11-19 on the LinkedIn post stands unchanged.
- **Triggers 6–19:** not fired; R1–R6 below.
- **Triggers 20 and 21:** not fired; R7 below.
- **The Amendment 2026-10-11 (Art. 9):** D4 above.

**D11: the readings (W2, W3).**
- **Before the merge,** on the merge's UTC day and before `agents-done`: S2-P3 with the current blob (`ea21c16`), counts only. It must read validated 0 in every field and in both readings of the link. It is recorded here and in `docs/runbooks/public-job-page-publication-count.md`. A validated count above 0 fires trigger 2, and the PR stops. If the merge slips past that UTC day, the reading is taken again.
- **After the deploy and before Klas publishes the post,** counts only:
  - listed Data/IT ads without an assessment (must be 0), and with a stale one;
  - listed ads by verdict and rule id, and listed decisions by value;
  - the listed juniors as `JuniorMembership` defines them, and of those: an organisation number of personnummer shape, without one, and not ten characters;
  - kommuner; kommuner with exactly one ad; ads without a kommun;
  - assessment rows of erased ads (must be 0). A row that a sweep wrote while racing an erasure lasts until the next tick, so a count above 0 is read again two ticks later. Also erased ads with an input fingerprint (must be 0);
  - `job_ads` erased, all time;
  - the list's own total, which must equal the listed juniors.

  A stale assessment is read against the version the release stores: the declared version, then the first eight hex digits of SHA-256 over the file's blob in the release commit (LF).

  A count above 0 in the three organisation-number fields goes back to `security-auditor` before the post.
- **Readings:** M4 (a), 2026-11-20 15:00–15:01Z, on release sequence 1679 (source `2565c0275`, `--status` consistent before and after), query blob `ea21c16`: listed 45 007; shaped 828 (222 in the description, 652 in the application link, stored and decoded alike); **validated 0** in every field and in both readings of the link. Recorded in `docs/runbooks/public-job-page-publication-count.md`. M4 (c), 2026-11-20 16:53Z, on release sequence 1681 (source `bc2235aba`, `--status` consistent): listed Data/IT ads without an assessment 0 of 2 957; the 152 effective juniors listed have an organisation number of personnummer shape 0, without one 0, not ten characters 0; 35 kommuner, 21 with exactly one ad; `job_ads` erased, all time, 0. Second reading 16:58Z: assessments of erased ads 0; erased ads with an input fingerprint 0.

**What the signature reads with.** She signs at her scoped re-check of the PR's final head, read with ADR 0187 as delivered and with the sixth addendum as Klas approves its text. The delivered properties are those of D5 above and of ADR 0187.

Scope:
- one migration: two nullable `job_ads` columns without a default, and one new table (single owner, with the `AppDbContext` hotspot);
- no package and no `deploy/` diff;
- no `PROTECTED_PREFIXES` or ACL change;
- no new recipient, sub-processor, transfer or personal-data field;
- nothing pushed to anyone;
- edge exposure unchanged.

**Her signatures, and their renewal.** Her signature of 2026-11-20 on the Amendment 2026-11-19 (#2262) lapses by its own words: triggers 22 and 23 fire after it, and its property "never a column, a snapshot, a cache or a copy of the predicate" changes. With it lapse the renewals it carried:
- the application link, 2026-10-25 (#2239);
- S6b, 2026-10-24 (#2210);
- S5 (#2180) and S4 (#2168), both 2026-10-18;
- the page's signatures of 2026-10-12 (D1–D11 and signature 3) and 2026-10-17 (S3, #2160);
- Search Console, 2026-10-19 (#2189).

Read with D10's scope rule, none of the lapses withdraws anything. The pointer amendment of 2026-10-24 (#2216) does not lapse. The Amendment 2026-10-11 is, as always, not covered. She renews the lapsed signatures at the final head on these conditions:
- **R1–R6:** as in the Amendment 2026-11-19, read against `0a7823d10`.
- **R7 (the junior list's public side):** against `0a7823d10`, the following are byte-unchanged, together with their tests:
  - `PublicJuniorItJobAdDto`, `PublicJuniorItPlaceDto`, `PublicJuniorItJobAdsPage`, `GetPublicJuniorItJobAdsQuery` and its validator;
  - the `/junior` route and the policy `public-job-ad-junior-it`;
  - `app/(public-job)/junior/`, `public-junior-it-list.tsx`, `public-junior-it-job-ad-list.tsx`, `lib/api/public-junior-it-job-ads.ts`, `lib/dto/public-junior-it-job-ads.ts` and `lib/job-ads/junior-it-params.ts`;
  - the `junior` block of `messages/{sv,en}/publicjob.json`;
  - `robots.ts` and `seo-canonical.test.ts`.

  The one exception is `PublicJuniorItJobAdsEndpointTests.cs`. Its seed helper now runs the real `ClassifyJuniorJobAdsJob`, so the seeded ad is classified (+6/−2: a `using`, two doc lines and the call). No assertion line changes.

  The handler is byte-unchanged, or carries a stated delta that changes no member of the wire. `IJuniorItJobAdQuery` keeps its two members, and only its implementation's membership predicate changes, to `JuniorMembership`.
- In every suite, `git diff -U0` removes no assertion line beyond the declared ones:
  - `JuniorItHeadlinePatternAgreementTests`, and the list-loader, predicate and resolver tests, retired with their subjects;
  - in `JuniorItJobAdQueryReadTests`, the curated- and headline-arm assertions, replaced by verdict- and decision-arm assertions. Its four exits (removal from the stream, a passed deadline, `ExpireJobAdsJob`, `Erase()`) are kept for the rows, the total and the options.

  Three assertions change a count and remove nothing: `RecurringJobIdsTests` (25 to 26, three lines) and `app-shell.test.tsx` (seven links to eight).

**Sign-off**

**Controller approval:** Klas Olsson, in the session's chat, by AskUserQuestion. The questions are quoted as they were put to him, and his answers without edits:
1. The criterion, at the phase-0 STOPP, 2026-11-20:

   > Vilket kriterium ska avgöra vilka juniorregler som får visa eller utesluta annonser automatiskt? (Mätt mot ditt facit: A slår på fyra regler med 97,6 % rätt bland visade, kö ca 4/dag. B slår inte på någon regel, kö ca 8/dag.)

   Answer: "A: ≥95 % och ≥10 fall (Rek.)".
2. `security-auditor`'s question 1, 2026-11-20:

   > security-auditor fråga 1: ska dina inte-junior-id:n ligga i det publika repot, med riktning? (Bara junior-id:n: 63 öppna inte-junior-annonser hamnar i kön en gång och 2 visas automatiskt tills du tar bort dem. Båda riktningarna: 0 och 0, id:na räknas på lådan före push.)

   Answer: "Bara junior-id:na (Rek.)".
3. Her question 2, 2026-11-20:

   > security-auditor fråga 2: får en minimerad kopia av facit (id, etikett, antal år; inga anteckningar eller orter) sparas efter att mappen raderas, till 2027-05-18, för att kunna mäta om reglerna?

   Answer: "Ja, utanför repot (Rek.)".
4. Her question on the re-take, 2026-11-20, its text shown as the preview of the recommended option:

   > Till Klas (security-auditor, #2264 juniorlistan, omprövningen): Med dina tre svar från i dag kan omprövningen skrivas. Den blir ett daterat tillägg till ADR 0166. PR:en mergas inte förrän du har godkänt tillägget och det sjätte DPIA-tillägget och jag har signerat. 1. Godkänner du omprövningen för juniorlistan?
   >
   > 1. Godkänner du omprövningen för juniorlistan? Den säger:
   > - Syftet är oförändrat: den som söker sitt första IT-jobb hittar de öppna annonserna utan konto.
   > - Varje öppen Data/IT-annons klassas i förväg i workern som junior, inte junior eller oklar. Utslaget sparas i en egen tabell, en rad per annons, tillsammans med regeln som avgjorde, och ditt beslut sparas på samma rad. Ingen annonstext sparas eller loggas. När en annons raderas, raderas dess rad samtidigt. En rad som workern skrev medan raderingen pågick tas bort senast vid workerns nästa körning.
   > - Ditt beslut i adminkön går före allt annat, sedan dina junior-id:n och sist reglerna. En regel visar eller utesluter annonser automatiskt bara om den har varit rätt i minst 95 % av fallen, på minst 10 fall, mot din läsning. Annonser som ingen sådan regel avgör hamnar i kön.
   > - I dag uppfyller fyra regler kravet. I mätningen visade de 82 annonser, och 80 av dem var rätt. Siffrorna är mätta mot samma läsning som reglerna har stämts av mot, så de är något optimistiska. Två av dina inte-junior-annonser visas tills du tar bort dem under fliken "Visas på /junior".
   > - Om en annons är öppen läses fortfarande vid varje visning. En raderad annons försvinner därför direkt ur listan, ur antalet och ur kommunvalet.
   > - Regelfilen i det publika repot innehåller bara dina 145 junior-id:n, utan etiketter, år, orter eller anteckningar, och inget mönster nämner en arbetsgivare, en person eller en ort. Id:na räknades på lådan innan de pushades, bara som antal: inget var raderat, inget låg utanför Data/IT och inget hade ett organisationsnummer med personnummerform. Filen ändras aldrig för att en annons har raderats. Klagar en arbetsgivare är ditt beslut i kön lösningen, inte filen.
   > - Kön syns bara för dig. Den visar rubrik, arbetsgivare, ort, publiceringsdatum, sista dag, reglernas utslag och ditt beslut, men ingen annonstext.
   > - Reglerna bedömer annonser, inte personer, så det är ingen profilering.
   > - Bara Data/IT är påslaget. Ett nytt yrkesområde kräver en ny omprövning och en ny bedömning av Art. 9.
   > - Kopian av ditt facit ligger utanför alla repon och raderas 2027-05-18.
   > - Notisen och integritetspolicyn stämmer som de står och ändras inte.
   > - Personnummerräkningen görs om samma dag som mergen, bara som antal, och måste visa 0. Efter driftsättningen, och innan du publicerar inlägget, räknas juniorlistan på lådan, bara som antal. Visar räkningen en enskild firma återkommer jag till dig innan inlägget går ut.
   > - Triggerna 22 och 23 skrivs om, och en trigger 24 läggs till. Omprövningen måste göras om i fyra fall:
   >   - Listan räknas fram på något annat sätt än ur bedömningarna vid varje visning, något annat än svepet eller ditt beslut avgör utslaget, eller en regel går före ditt beslut.
   >   - Urvalet blir bredare: ett nytt yrkesområde, en regel som blir automatisk utan mätning mot ditt krav, en ny parameter eller fritextsökning.
   >   - Regelfilen får något utöver junior-id:n och allmänna mönster, får id:n på annat sätt än genom en ny läsning av dig, eller ändras för att en annons har raderats eller för att någon har klagat.
   >   - Något sparas utöver de två nya kolumnerna på annonsen och bedömningstabellen, tabellen börjar bära själva listan eller text ur annonsen, svepet läser mer än rubrik, rensad text, yrkesgrupp och erfarenhetskrav, svepet loggar mer än antal och feltyp, svepet slutar ta bort bedömningar av raderade annonser, eller kön visar annonstext.
   >
   > (Rek.: Ja. Svarar du nej mergas inte PR:en.)

   Answer: "Ja (Rek.)".
5. Her question on the sixth addendum, 2026-11-20, its text shown the same way:

   > 2. Godkänner du det sjätte tillägget till DPIA:ns §8-B, som det står?
   >
   > 2. Godkänner du det sjätte tillägget till DPIA:ns §8-B, som det står? Tillägget säger:
   > - att listan klassas i förväg;
   > - att utslaget och ditt beslut sparas i en egen tabell, som raderas med annonsen;
   > - att svepet läser den rensade annonstexten utan att spara eller logga den;
   > - att kön är din egen behandling;
   > - att regelfilen bara har junior-id:n.
   >
   > Bedömningarna står kvar: Låg × Medel för arbetsgivarens namn och Medel × Medel för risken att en radering kan härledas. Inget förhandssamråd med IMY behövs, och Art. 9-raden berörs inte. (Rek.: Ja, som det står. Utan tillägget signerar jag inte, och då mergas inte PR:en.)

   Answer: "Ja, som det står (Rek.)".

**Signature:** `security-auditor`, 2026-11-20, on her scoped re-check of PR [#2268](https://github.com/klasolsson81/jobbliggaren/pull/2268) at head `a860452fb` against `0a7823d10` (`origin/main`, holding PR #2267): signs this amendment, D1–D11 as re-taken for the junior list, D10 triggers 22 and 23 as replaced and trigger 24 as added, the readings recorded under D10, and the residuals D4 names as *Left*, as residuals, read with Klas's five answers as quoted above and with the sixth addendum to DPIA #456 §8-B as he approved its text on 2026-11-20 (local). The properties signed are those of D5 and of ADR 0187 at that head: membership is `JuniorMembership.Of(db.JuniorAssessments, groups)`, composed under `JobAdPublication.IsListed(now)` into the one base of `/junior`'s rows, total and kommun options, and composed, never copied, by the admin queue's *Visas* tab and, after `Status == Active`, by the `/jobb` junior filter, whose parity with the open list over seven arms `ListJobAdsJuniorItFilterTests.Junior_AdmitsExactlyTheAdsTheOpenJuniorListLists` pins; the rules run only in the sweep, and `JuniorItPredicate`, `JuniorItSetResolver`, `junior-it-list.v1.json` and its loader are gone; `job_ads` gains exactly `experience_required` and `junior_input_fingerprint`, and `job_ad_junior_assessments` holds the id, verdict, rule id, rule-set version, classified fingerprint, classified at, decision and decided at, and nothing else; only the sweep classifies and only the audited decide command decides; the sweep reads its seven-field projection and never `raw_payload`, the contacts or the organisation number, which `ClassifyJuniorJobAdsJobStalenessTests` pins, never writes `job_ads`, logs counts and an exception's type name only, and deletes erased ads' assessments first and last in every tick, before its kill-switch; `Erase()` nulls the input fingerprint and the erasure command deletes the assessment in the same unit of work; the queue is Admin-only and `private, no-store`, with no ad text, Arbetsförmedlingen id or organisation number; the rules file loads under `JsonUnmappedMemberHandling.Disallow` with the top-level `"//"` as its one unread key, is checked out LF, hashes to `d7b3cb36`, and carries 145 junior ids and no other id, label, year, place or note, and no commit of it in the pushed history carries an id the delivered file lacks; exactly one field is enabled. The readings signed are R4 (M3, 2026-11-20 11:02:03Z) and D11's merge-day reading of 2026-11-20 15:00–15:01Z (release sequence 1679, blob `ea21c16`, validated 0). It renews, for the page, sitemap, catalogue, related-section, application-link and Search Console scope, the signatures that lapsed with her signature of 2026-11-20 on the Amendment 2026-11-19 (#2262): of 2026-10-25 (#2239), 2026-10-24 (#2210), 2026-10-18 (#2180, #2168), 2026-10-12 and 2026-10-17 (#2160), and 2026-10-19 (#2189). Her signature of 2026-11-20 on the plan read of #2261 (ADR 0186, Amendment 2026-11-20) has lapsed by its own words, and this re-take replaces it. R1–R7 hold at `a860452fb` against `0a7823d10`: every file R1–R6 and R7 name is byte-unchanged; `PublicJuniorItJobAdsEndpointTests.cs` is the declared +6/−2; `JuniorItJobAdQuery.cs` changes only its membership predicate; and the only removed assertion lines are the declared ones and `admin-routes.spec.ts`'s tab-order assertion, whose expected array moved byte-for-byte into a `const` that the same assertion still reads, which removes nothing. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 5–24 included, and with any change to this amendment's text, to the properties above, to the sixth addendum or to the rules file. A post-deploy reading (M4 (c)) above 0 goes back to her before the post if it is in the junior set's three organisation-number fields, in erased ads' assessment rows on the second reading two ticks later, or in erased ads with an input fingerprint. Writing M4 (c)'s counts into D11, W5 and the addendum does not otherwise reopen it. A merge after 2026-11-20 UTC needs a fresh S2-P3 reading appended to D11, which does not reopen it unless its validated count is above 0 (trigger 2). A pure base merge onto `a860452fb` does not reopen it. Nor does the edit that writes this line, fills this amendment's `<date>`, `<head>` and `<base>` with `2026-11-20`, `a860452fb` and `0a7823d10`, marks the amendment Accepted, and changes ADR 0187's status line and its README row from "Proposed until … signs" to signed.

ADR 0166 remains **Accepted**: for D1–D11 for the page; for the sitemap, the catalogue, the related section and the application link by their amendments; and for the junior list by the Amendment 2026-11-19 as this amendment re-takes it. This amendment is **Accepted**: approved by Klas 2026-11-20 and signed by `security-auditor` 2026-11-20.

## Amendment 2026-11-21 (#2284, ADR 0186) — no D10 trigger fires for the signed-in redirect from `/junior`; the junior list's signatures renewed; signed by `security-auditor` 2026-11-21

D1–D11 and the earlier amendments stand, and nothing above is rewritten. This is the form of the pointer amendment of 2026-10-24: no **[K]** sentence is taken again, and there is no approval row from Klas. It adds the renewal that `security-auditor`'s plan read of 2026-11-21 requires (`docs/reviews/2026-11-21-2284-plan-security-auditor.md`, local, Major 1). It is the single home of the legal outcome for the redirect: ADR 0186's Amendment 2026-11-21 and ADR 0018's Amendment 2026-11-21 point here and do not restate it. The merge waits for her signature. Her reason, in her words translated: without the renewal the list still rests on Klas's conclusion, but the record asserts a signature that has lapsed twice (Art. 5(2) and 30(1)).

**1. The two lapse grounds.**
- **The rules file changed.** Her signature of 2026-11-20 (#2268, the closing signature of the Amendment 2026-11-20) lapsed at the base by its own words: it lapses "with any change to … the rules file". #2280 (`14c367cc0`) changed the rules file from 1.0.0 to 1.1.0, a negation guard `notJunior` on `text-seek-junior`, so the property "hashes to `d7b3cb36`" no longer holds. No trigger fired. The change narrows a rule, and `notJunior` is an entry in the pattern map, not a key the loader maps, so trigger 23 does not fire. Read with D10's scope rule, no conclusion is withdrawn. With the signature lapsed the renewals it carried: the page (2026-10-12, D1–D11 and signature 3; 2026-10-17, S3, #2160), S4 (#2168) and S5 (#2180), both 2026-10-18, S6b (#2210, 2026-10-24), the application link (#2239, 2026-10-25) and Search Console (#2189, 2026-10-19). Her measurement of 2026-11-21: no renewal exists in ADR 0166 or ADR 0187, and `docs/reviews/` holds no `security-auditor` report for #2278, in the main copy or in this worktree.
- **The design makes a delivered property false.** ADR 0186 D8 says that a signed-in and an anonymous visitor get the same answer. Her signature of 2026-11-19 reads with it (the Amendment 2026-11-19, "What the signature reads with"), the Amendment 2026-11-20's D5 carries it on, and so does her S11 (`docs/reviews/2026-11-19-2260-plan-security-auditor.md:182`). At the address `/junior` it is false once the edge sends a request that carries the session cookie on. That is a second lapse ground, independent of the first.

**2. The trigger reading, and the property signed.** Her reading, verbatim:

*"No D10 trigger fires. Trigger 22 governs the junior list's selection; the edge sends a request that carries the session cookie to a surface outside the conclusion (the Amendment 2026-11-20: `/jobb`'s junior filter) and changes nothing the page selects for any request it answers."*

What it rests on (her plan read, answer 1):
- Trigger 22 governs the junior list's selection: membership, order, count and kommun options. "Any selection keyed by the visitor" stands among the widenings of that selection. The 307 changes which requests the page answers, not what the page selects.
- The target, `/jobb`'s junior filter, is outside the conclusion: the Amendment 2026-11-20 names it as not a public surface.
- It is the principle of #2265: "Sign-in decides who may read the number, not which ads are counted" (`docs/reviews/2026-11-20-2265-plan-security-auditor.md:75`).
- The redirect makes the public list's audience smaller. It widens nothing.
- ADR 0186's A2 read the example "(sign-in state, …)" without its object, the selection, and her Praise line in #2275 (`docs/reviews/2026-11-21-2275-security-auditor.md:100`) repeated A2's premise without testing it. This is the test, and A2 does not hold on that ground.
- No other trigger (1–24) fires. Trigger 1: the continuation document carries no ad text. Trigger 5: nothing is sent to anyone. Trigger 20: the document carries `noindex` and no canonical, a crawler has no cookie, `/jobb?` is disallowed, and `robots.ts` and the sitemap are untouched. Trigger 21: the document's title is the app's name, no row and no count. Triggers 23 and 24: neither the rules file, the sweep, the queue nor any stored value is touched by the design.
- The shared refresh driver is within what she can sign: it is the session cookie's own purpose (the cookie policy says it "håller dig inloggad", and of `refresh_after` that it "styr hur ofta din inloggning förnyas"); only requests that already carry the cookie are affected, never the cookieless public; it is the reviewed driver, moved out unchanged; and the refresh call carries only `Authorization` and the two forwarding headers, so D5's "no visitor-keyed measurement" holds. The exception for strictly necessary cookies applies, no notice text changes, and `content-legal-signed-copy.test.ts` is byte-unchanged since `a860452fb`. No new capability arises: on every protected path a client with any cookie can already reach `/auth/refresh`, bounded per client address (#1202). Her conditions are her Minors 2 and 3, a clear on exactly 401 only, and `no-store`.

The property she signs, verbatim:

*"The page reads no session and gives every request that reaches it the same answer. A GET or HEAD to `/junior` with a query the page accepts, carrying the session cookie, never reaches it: the edge answers with a `307`, `no-store`, to `/jobb` with the validated `municipality`, `junior=on` and `sortBy` — with no backend call when the refresh is not due or the request is a prefetch, otherwise after the shared refresh driver, carrying only that driver's cookies — and on exactly `401` it clears both cookies and gives the no-session answer. The junior read never carries the session, and the refresh call carries only `Authorization` and the two forwarding headers, so nothing attributes it to `/junior`."*

**3. The ground.** Klas-direktiv 2026-11-21: "inloggad besökare på /junior → /jobb?junior=on, också när länken öppnas från LinkedIn/Discord/FB". No decision lies with him here: no trigger fires, no **[K]** sentence changes, and `security-auditor` escalates nothing. He reads this amendment after the merge.

**4. The residuals R-a to R-f** are written, with their measurements, in ADR 0018's Amendment 2026-11-21 and are not restated here: R-a (a stale cookie), R-b (a kommun and an order chosen by another site), R-c (sandboxed popups), R-d (in-app browsers), R-e (the public list for a signed-in visitor, where a recruiter complaint under trigger 3 is read in a private window) and R-f (link previewers), with her two additions there: another site can make the session slide or rotate on `/junior` through the bounce, and the premise of #1893 and its race now reach `/junior`.

**5. The renewal, and its conditions.** At her scoped re-check of the final head she renews the junior list's signature of 2026-11-20 (#2268) and, through it, the signatures it carried (1, above), on these conditions, all read against the final base `51f1409a3`:
- **R1–R5:** as in the Amendment 2026-11-19.
- **R6, rewritten for this renewal** (her wording): *"`proxy.ts` carries three stated deltas: the refresh driver moved into a shared module, pure, proven by `proxy.test.ts` passing with `git diff -U0` removing no assertion line and lines 299–306 byte-unchanged; the continuation answer and `hopTarget` moved into their own module, `strictCookieBounce`'s decisions unchanged; one branch for exactly `/junior`. No other route's answer changes: `/jobb/<uuid>`, `/admin`, the protected gate, the org.nr wash, the prefetch rule and the matcher's exclusions."*
- **R7:** as in the Amendment 2026-11-20, the junior list's public side byte-unchanged with its tests.
- **The declared deltas:**
  - `RateLimiting` carries #2265's own policy, additions only (+7/−0 and +44/−0), and `public-job-ad-junior-it` is untouched.
  - The rules file at 1.1.0 (#2280, `14c367cc0`), which is the base's own state (1).
  - Her Minor 4, an R7 exception: `app/(public-job)/junior/page.tsx` changes only inside its docblock, which said "for everyone, signed in or not" (no longer true after this change) and "curated or carry a junior headline" (no longer true since #2264's stored assessment). `git diff` shows no code line.
  - `content-legal.json`, read as "`content-legal-signed-copy.test.ts` byte-unchanged and green", also if #2276 lands first.
  - `public-job-group.test.ts` gains lines only (the branch and the hand-over join its `PUBLIC_SURFACE`), and `seo-canonical.test.ts` is untouched.
  - `scripts/public-job-smoke.mjs` (the `frontend` job's HTTP contract): the junior check "for the visitor with no credential" now sends no session cookie, a one-line change to its request that removes no assertion. Its premise, that a request with the session cookie gets the same answer, is the one this amendment's second lapse ground makes false. Two checks are added: the signed-in 307, and a session the server no longer knows answered as none, with the list and both cookies cleared.
  - The edge-log inventory's first assertion, whose expected set grows to `id`, `municipality`, `page`, `sortBy` and `vidare`. The growth is declared (her answer 4), on her condition that none of the three added keys is entered on `AppSurfaceScrubbedParameters`.
- In every other suite, `git diff -U0` removes no assertion line.

**6. The merge-day reading.** A fresh S2-P3 reading and the junior set's counts, in the form of the Amendment 2026-11-20's D11, counts only (CLAUDE.md §9.2 (a)), on the merge's UTC day and before `agents-done`, recorded here and in the record table of `docs/runbooks/public-job-page-publication-count.md`. A count above 0 in any of the three organisation-number fields (personnummer-shaped, without one, not ten characters) goes back to `security-auditor`. A validated count above 0 fires trigger 2 and the PR stops, as D11 says.

D11, the merge-day reading, counts only, 2026-11-21. Release sequence 1684 (source `51f1409a3`), `--status` consistent before (21:42:34Z) and after (21:43:43Z). S2-P3 with query blob `ea21c16`, the current one (21:42:46–21:43:05Z): listed 44 097; shaped 804 (description 209, application link 639 stored and 639 decoded); **validated 0** in every field and in both readings of the link; link host other than Arbetsförmedlingen 0. The junior set in D11's form (21:43:40–21:43:41Z, the Data/IT field's 12 occupation groups, the release's rules version `1.1.0+2a7891ba`): listed Data/IT ads 2 907; without an assessment 0; with a stale one 0 by version and 0 by fingerprint; by verdict and rule id, Junior: `reading-2026-11-19` 140, `title-junior` 9, `text-seek-junior` 1; NotJunior: `no-signal` 2 639, `title-senior` 31, `text-mentor-only` 10; Unclear: `candidate-only` 25, `years-3-plus` 16, `text-early-career` 13, `flag-no-experience` 10, `text-junior-and-senior` 8, `text-new-graduate` 4, `title-thesis` 1; decisions 0; listed juniors 150, of them an organisation number of personnummer shape 0, without one 0, not ten characters 0; 34 kommuner, 20 with exactly one ad; 2 ads without a kommun; assessments of erased ads 0; erased ads with an input fingerprint 0; `job_ads` erased, all time, 0; the list's own total, read anonymously at 21:43:41Z, 150, equal to the listed juniors. Triggers 3 and 4: no event known to the session on 2026-11-21.

Read with D10's scope rule, this amendment withdraws nothing and lapses nothing beyond the two grounds in 1. The Amendment 2026-10-11 (Art. 9) is, as always, not covered.

**Signature:** `security-auditor`, 2026-11-21, on her scoped re-check of PR [#2286](https://github.com/klasolsson81/jobbliggaren/pull/2286) at head `446f05631` against `51f1409a3` (`origin/main`), with `ci` green at that head: signs this amendment, items 1–6 — the two lapse grounds; the reading that no D10 trigger, 1–24, fires for the signed-in redirect from `/junior`; the property in 2 as quoted there; the residuals R-a to R-f of ADR 0018's Amendment 2026-11-21, with her two additions, as residuals; and D11's merge-day reading of 2026-11-21 at 21:42:34–21:43:43 UTC (release sequence 1684, source `51f1409a3`; query blob `ea21c16`, the current one, validated 0 in every field and in both readings of the link, link host other than Arbetsförmedlingen 0; the junior set at rules version `1.1.0+2a7891ba`, without an assessment 0, stale 0 by version and 0 by fingerprint, decisions 0, listed juniors 150, equal to the list's own anonymous total, of them personnummer-shaped 0, without an organisation number 0 and not ten characters 0, assessments of erased ads 0, erased ads with an input fingerprint 0, `job_ads` erased, all time, 0; no event under triggers 3 and 4 known on 2026-11-21) — read with ADR 0186's and ADR 0018's Amendments 2026-11-21 as delivered and with the sixth addendum to DPIA #456 §8-B as Klas approved its text on 2026-11-20 (local), which states nothing the redirect makes false. The property in 2 holds at that head as delivered: the query it accepts is `juniorItHandover`'s, the page's own parse; on the `401` path the render's cookie header carries no session cookie; without the cookie, a cross-site top-level GET with such a query and no marker gets the continuation document, `no-store`, `noindex`, `no-referrer` and `Cross-Origin-Opener-Policy: same-origin`, whose hop is the list's own address with at most its three validated keys and the marker, and the hop that returns without the cookie is sent to that address without the marker only as a document navigation that is not cross-site, so neither the bounce nor the strip repeats; every other request reaches the page as before; `continuationAnswer` and the bounce refuse every target that is not a path on this origin and every target whose parsed path begins with `//`, so no caller can turn the refresh into a navigation to another host; and no session id reaches a Location, the document or a log. It renews, for the page, sitemap, catalogue, related-section, application-link and Search Console scope and for the junior list, her signature of 2026-11-20 on the Amendment 2026-11-20 (#2268, head `a860452fb`), its properties as signed there except that, at `/junior`, D8's "same answer" gives way to the property in 2, and that the rules file is at 1.1.0 (#2280), checked out LF, its SHA-256 beginning `2a7891ba`, with the same 145 distinct eight-digit junior ids and no change from `d7b3cb36` but the version and the `notJunior` pattern, used once, as a negated condition of `text-seek-junior`; and through it her signatures of 2026-10-25 (#2239), 2026-10-24 (#2210), 2026-10-18 (#2180, #2168), 2026-10-12 and 2026-10-17 (#2160), and 2026-10-19 (#2189). R1–R7 hold at `446f05631` against `51f1409a3`; and since `a860452fb` every file R1–R5 and R7 name, and the share family, `/delningsbild`, the job page's `generateMetadata` and `deploy/` — R6's first clause in the Amendment 2026-11-19, which her rewrite of R6 dropped — are byte-unchanged, except the declared deltas: `content-legal.json` (sv, en), changed in the base by #2272 and #2277, with `content-legal-signed-copy.test.ts` byte-unchanged and green; `RateLimitingOptions.cs` +44/−0 and `RateLimitingExtensions.cs` +7/−0, #2265's own policy, with `public-job-ad-junior-it` untouched; the rules file; and `app/(public-job)/junior/page.tsx`, changed inside its docblock only. `proxy.ts` carries R6's three stated deltas and `proxy.test.ts` is +117/−0 with lines 299–306 byte-unchanged; `strictCookieBounce`'s decisions are unchanged for every target it can form, its tests byte-unchanged and green, with `isSameSitePath`, moved with the continuation answer, now also refusing a target whose parsed path begins with `//`. Against `51f1409a3` the only assertion line removed is the edge-log inventory's first, whose expected set grows to `id`, `municipality`, `page`, `sortBy` and `vidare`, none of the three added keys on `AppSurfaceScrubbedParameters`; the smoke loses one request line and no assertion, and passed 70/70 in the `frontend` job at that head. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 1–24 included, and with any change to this amendment's text, to the properties above, to the sixth addendum or to the rules file. A merge after 2026-11-21 UTC needs a fresh S2-P3 reading and the junior set's counts appended to 6 under its own rule, which does not reopen it unless a count is above 0 where D11 requires 0 (a validated one is trigger 2) or in the three organisation-number fields, which comes back to her before the merge. A pure base merge onto `446f05631` does not reopen it. Nor does the edit that writes this line, marks this amendment Accepted as signed by `security-auditor` 2026-11-21, with no approval row from Klas, and changes ADR 0166's README row from "awaits her signature" to signed.

This amendment is **Accepted**: signed by `security-auditor` 2026-11-21, with no approval row from Klas.

## Amendment 2026-11-22 (#2293, ADR 0190) — the D10 re-take for an indexable `/junior`: its default view, only while a floor computed per request holds; approved by Klas 2026-11-22, signed by `security-auditor` 2026-11-22

D1–D11 and the earlier amendments stand and nothing above is rewritten. D10's trigger 20 fires for the junior list by its own text: it names "`noindex` removed from or weakened on any answer of `/junior`" and "`/junior` … in any sitemap". The conclusion is withdrawn **for the junior list's default view only**, the one view that becomes findable: all kommuner, newest first, page 1, at `/junior`, and its entry in the sitemap's pages part. The job page, the sitemap, the catalogue, the related section, the application link, the Search Console read and the rest of the junior list keep their conclusions. **[K]** Klas took the conclusion again for that view on 2026-11-22 (sign-off below). This amendment is the single home of the legal outcome for the indexed view: ADR 0190 points here and does not restate it, and ADR 0186's Amendment 2026-11-22 points here for its D8. It follows `security-auditor`'s plan read G1 of 2026-11-22 (`docs/reviews/2026-11-22-2293-plan-security-auditor.md`, local) and her ruling on the floor's employer key and on E in a printed reading (`docs/reviews/2026-11-22-2293-floor-key-security-auditor.md`, local). The merge waits for her signature. Without it the view would rest on a withdrawn conclusion, and the notice's "Vi har vägt de intressena mot dina rättigheter" would be untrue for the indexed view (Art. 5(1)(a), 12(1), 14(2)(b)).

Sentences marked **[K]** are controller decisions, which Klas approved in the sign-off below; everything else is the record's facts and `security-auditor`'s reading. **The text is proposed until she signs it:** the wording of triggers 20 and 21 in D10, and each reading in D10, is built from her M1, S1, P1–P8 and her ruling, and she confirms or rewords it at her scoped re-check. Where a reading rests on her own words it says so.

**D1: unchanged,** and applied to the view as written. A person who looks for a first job in IT finds the open ads that fit that search, without an account, and now also through Google or Bing.

**D2, necessity: re-taken.**
- *Why the view is needed.* The purpose is unchanged. The catalogue is newest first across Sweden with no filter, and the related section starts from an ad the visitor has already found; neither lets a searcher find the junior IT ads open now. One address, `/junior`, is where such a search lands.
- *Its own minimisation, S1:*
  - **Only the default view may be `index, follow`:** no kommun, newest first, page 1. It is indexable only while the floor holds (*The floor*, below).
  - **Every other answer stays `noindex, follow`:** a kommun view (0 of 33 kommuner meet the floor), the deadline order, page 2 and later, the empty kommun, the 404 and the 5xx, and the continuation document.
  - **Why page 1 only.** D1's "a place such a search lands" is met by one URL. Indexing seven more pages puts the other 129 rows into index associations for no purpose that the sitemap and the catalogue do not already serve (Art. 5(1)(c), 25(1)). Every page in the default order is acceptable on the catalogue's precedent and was not recommended.
  - **The canonical.** The default view names itself as its canonical, absolutely, so `vidare` and any unvalidated key can never reach it. A duplicate spelling (an ignored key, `page=1`, the default `sortBy`) carries the same canonical. A `noindex` answer names no canonical, as today: `noindex` beside a canonical to another address is a conflicting signal (ADR 0176 D1).
  - **The sitemap.** One entry in the pages part: `loc` only, equal to that canonical, so trigger 8 does not fire. No parameter address is ever listed, and the job parts are untouched.
  - **`robots.txt`** is unchanged. No rule for `/junior` or `/junior?`: a rule would hide the variants' `noindex`, and a blocked URL can be indexed from links alone.
  - **Kept.** The title, description and image stay fixed, with no row and no count (trigger 21). No JSON-LD of any kind (trigger 21; Google forbids `JobPosting` on list pages). The count line, the rows and the pager stay in the one `data-nosnippet` block, and the kommun form is inside it (her m2: an option's count goes false in a quoted snippet, ADR 0120).
- *Alternatives:* every page in the default order, **[K]** not chosen; keeping `noindex` (no re-take), **[K]** not chosen; a kommun or any other facet as an indexable path, which is trigger 1 and needs the floor on its own.

**D3: unchanged.**

**D4, the weights:**
- **W1: unchanged.** The list carries no free text, and the view adds none.
- **W2 at index scale.** Each of the 20 names on page 1 is already on its own indexed job page, in the job sitemap and on an indexed catalogue page. What indexing adds is an association between a name and "junior IT jobs" on one high-ranking URL, until the engine recrawls it. Google and Bing do not quote these rows in snippets or AI answers (`data-nosnippet`). *Stock:* 0 of 149 listed juniors without an organisation number (2026-11-22). *Left:* a burst of ads from one employer can fill page 1 while S still holds over the whole set; and engines other than Google and Bing may quote rows (not measured).
- **W3:** handled by D11.
- **W4.** Link previews stay static: the title, description and shared image carry no row and no count. *Left:* the index copy until recrawl, and more third-party copies (aggregators, archives, crawlers), all out of reach.
- **W5: unchanged in kind.** The kommun views stay `noindex`, so the kommun-scale inference stands as already rated (the Amendment 2026-11-19). The floor closing is a coarse aggregate change and not a per-person signal. Erasures to date: 0 (2026-11-21). R-842-9 stays Med × Med.

**D5 gains the view's safeguards** (her P1–P8):
- **P1–P5:** the indexable answers, the floor, the sitemap entry, `robots.txt`, and the metadata, JSON-LD and `data-nosnippet` rules, all as in D2 above and in *The floor* below.
- **P6:** every answer is `no-store` and nothing is cached. The reader relays only `pickForwardedHeaders`.
- **P7:** the seven-member row is unchanged. The envelope gains at most one boolean, the floor's outcome, so it is exactly `rows`, `places` and `floorHolds`.
- **P8:** no filter, sort or search is added. No migration, package, `deploy/`, `proxy.ts`, ACL or `PROTECTED_PREFIXES` change. No new recipient, transfer or PII field. Nothing is pushed: Klas's manual "Request indexing" in the Search Console UI stays outside trigger 5.

**D6:** (c) unchanged. (d) updated by W2 and W4 above; W5 is unchanged in kind. (e) is D5.

**D7: no change.** The notice and the policy stay true as written. `security-auditor` measured them in the Swedish text of `content-legal.json`:
- line 583: "sökmotorer kan indexera den … Mottagare är därför allmänheten och sökmotorerna";
- line 87: "en publik sida som sökmotorer kan indexera";
- line 604: "inte heller kopior som sökmotorer … har gjort".

The categories and the recipients are unchanged, which is the same reading her S5 made for the catalogue. The notice's "Vi har vägt de intressena mot dina rättigheter" becomes true for the indexed view only when Klas approves, so the merge cannot come first. Signature 3's pinned text does not change.

**D8: a seventh addendum to DPIA #456 §8-B,** and not a new full DPIA (**[K]** Klas, answer Q2), on the terms its text states. The fifth addendum says that no answer of the list is indexed (L1356, L1370) and counts that as the list's own remedy in its Art. 36(1) reasoning (L1380); the sixth says `noindex` (L1406, L1448). For the default view that no longer holds. A full DPIA is not needed: the indexed view is a subset of the already indexed catalogue, under the same `data-nosnippet` and per-request read, with the floor added. Her reading:
- R-842-10 stays Low × Med;
- R-842-9 stays Med × Med;
- **[K]** the Art. 36(1) determination is re-confirmed without the withdrawn remedy, so no prior consultation with IMY is owed;
- the Art. 9 row is untouched.

The addendum is owed. It is a local file, written in the main copy by the driving session, and Klas approves its text when it is written. She does not sign an amendment whose DPIA no longer describes the processing (her M2).

**D9: unchanged.**

**D10.** Trigger 20 fired for the junior list, and Klas took the conclusion again for the default view on 2026-11-22. This withdraws no finding and none of D4's residuals. **Trigger 20 is replaced and trigger 21 is extended**, as her M1 requires; triggers 22–24 and the earlier ones are unchanged. The wording is built from her M1 and S1 and is hers at signing:

20. The junior list made findable through a search engine in any way but this one. **The default view** is every answer of `/junior` whose validated parse is every kommun, newest first and page 1, whatever other key the request carries (an ignored key, `page=1`, the default `sortBy` or an empty `municipality` included). It alone may be `index, follow`, only while the floor holds at that request's own `now`, and it then names the bare absolute `/junior` as its canonical. The sitemap's pages part lists `/junior` once, `loc` only and equal to that canonical, whether or not the floor holds: while it fails, the entry stays and the page answers `noindex, follow`. Everything else fires:
    - `noindex` removed from or weakened on any other answer of `/junior` (a kommun, the deadline order, a later page, the empty kommun, a 404, a 5xx, the continuation document), with any combination of its parameters;
    - `index` on the default view while the floor fails or was not read, a failed read included;
    - a canonical on a `noindex` answer, or a canonical to any address but the bare absolute `/junior`;
    - any other `/junior` address in any sitemap, or the entry with any element besides `loc`;
    - a `robots.txt` rule that keeps a search engine's crawler from fetching any `/junior` address, since it must fetch a variant to read its `noindex`;
    - the floor weakened (a threshold lowered, the share rule loosened, or the definition of an employer in *The employer, for the floor* changed so that it splits where it merges), read over anything but the rows' own base at the request's `now`, stored, cached, banded or made configurable.

    A place or another facet as a path (`/junior/<kommun>`) is a new public page, which is trigger 1.
21. A junior row member outside the seven (`id`, `title`, `companyName`, `municipalityName`, `regionName`, `publishedAt`, `expiresAt`), or any other ad value anywhere on the page; a row value or a count in the page's title, meta, OpenGraph or Twitter tags; any JSON-LD on the page; any count or option keyed by employer; or a value of the floor other than its outcome, the one boolean `floorHolds` — E, S, a threshold, the largest employer's count or share, a separate term of E, or any value per employer — on the wire, on the page or in its tags, in a log line, or in a column, cache or file the application writes. N is the list's own total and stays where it already is, in the count line and `rows.totalCount`. A printed reading under *E in a printed reading* is not this trigger.

The readings recorded with them, for triggers 1–24:
- **Trigger 1:** not fired by the change. There is no new public page, read or recipient: the page and its read are the Amendment 2026-11-19's, and what changes is whether one view of the page is findable, which is trigger 20. The one added link on `/lediga-jobb`, in a paragraph under its band, carries no ad text. Each later PR of the line is a re-take of its own trigger (her M4): the junior list's filters trigger 22, the catalogue's trigger 12, an employer profile or any page at a path trigger 1.
- **Trigger 2:** the merge-day reading in D11.
- **Triggers 3 and 4:** read on the merge day with D11.
- **Trigger 5:** not fired. Nothing is pushed: the sitemap entry is read by crawlers, and Klas's manual "Request indexing" and URL Inspection in Search Console and in Bing's tool are outside the trigger on S4's reasoning (her P8).
- **Triggers 6 and 7:** not fired. There is no JSON-LD on `/junior`, the group test pins JSON-LD to one file, and `job-posting-json-ld.ts` is unchanged.
- **Trigger 8:** not fired. The new entry is `loc` only and equals the page's canonical: one function, `publicJuniorUrl()`, builds both.
- **Trigger 9:** not touched. The job parts, their membership and their bound are unchanged, and the pages part is static.
- **Triggers 10–12:** not fired. The catalogue's membership, order, count, rows and block are unchanged. The page gains one plain link to `/junior`, in a paragraph under its band and outside its `data-nosnippet` block, which carries no ad value, no count and no parameter, so trigger 12's "filter, sort, search or place parameter" is not met by it. The link is a declared R3 delta (below).
- **Triggers 13 and 14:** not touched. `/junior` is not a page type in the Search Console read; adding it would change the pinned request bodies, which is trigger 13 (her S5).
- **Triggers 15–17:** not fired. The related section is unchanged.
- **Triggers 18 and 19:** not fired. No application link is on the junior wire or page.
- **Trigger 20:** fires, and is re-taken above.
- **Trigger 21:** not fired as extended. The row keeps its seven members, and the envelope's one addition is the floor's boolean. No floor value other than that boolean reaches the wire, the tags, a log line or a store, and nothing is keyed by employer.
- **Trigger 22:** not fired. Membership, order, count and kommun options are read per request through `JobAdPublication.IsListed(now)`, as before. The floor is a third statement over the same base at the same `now`, stored and cached nowhere, and no parameter beyond kommun, the two orders and page is added.
- **Trigger 23:** not fired. The rules file is unchanged.
- **Trigger 24:** not fired. Nothing is stored for the floor. A band would be stored state and is this trigger: the per-request gate has no memory, so it closes at the opening numbers.
- **The Amendment 2026-10-11 (Art. 9):** the list holds only Data/IT ads on both arms, so Klas's decision of 2026-10-11 is not touched and is not extended.

**D11: the merge-day readings (W2, W3; her M3, S3).** Counts only (CLAUDE.md §9.2 (a)), on PR 1's merge UTC day and before `agents-done`, recorded here and in the record table of `docs/runbooks/public-job-page-publication-count.md`. Nothing carries over from the pre-reading of 2026-11-22 07:14Z. A validated count above 0 fires trigger 2 and the PR stops. A personnummer-shaped, without-a-number or not-ten-characters count above 0 goes back to `security-auditor` before the merge. If the merge slips past that UTC day, the readings are taken again.

- **S2-P3** with the current query blob (`ea21c16`): validated 0 in every field and in both readings of the link; link host other than Arbetsförmedlingen 0.
- **The junior set,** in the form of the Amendment 2026-11-21 item 6.
- **The floor,** at the same minute, by `docs/runbooks/junior-list-floor-count.sql`, which computes the definition in *The employer, for the floor*. N and E are totals, S is a boolean, and the per-employer grouping is never printed. Below E = 25 the reading prints "E under 25" in place of E and S.
- **The delivered default view,** read anonymously at the same minute, printing only its total and its robots value. The robots value must equal the floor's outcome. Rows are never printed (§9.2 (b)).
- **Triggers 3 and 4:** no event known.

| Reading | Value |
|---|---|
| Release sequence, source commit, and `--status` before and after | Release sequence 1687 (source `455500ab9`, this PR's base); `--status` consistent before (11:46:44Z) and after (11:47:07Z); read 2026-11-22 11:46:45–11:47:07Z |
| S2-P3: listed ads | 43 697 |
| S2-P3: shaped | 796 (the application link 635, decoded 635; the description 205) |
| S2-P3: validated, in every field and both readings of the link (must be 0) | **0** |
| S2-P3: link host other than Arbetsförmedlingen (must be 0) | **0** |
| Junior set: listed juniors | 148 |
| Junior set: organisation number of personnummer shape (must be 0) | **0** |
| Junior set: without an organisation number (must be 0) | **0** |
| Junior set: not ten characters (must be 0) | **0** |
| Junior set: verdicts by rule | Junior 148 (`reading-2026-11-19` 138, `title-junior` 9, `text-seek-junior` 1); NotJunior 2 645 (`no-signal` 2 605, `title-senior` 31, `text-mentor-only` 9); Unclear 77 (`candidate-only` 25, `years-3-plus` 16, `text-early-career` 13, `flag-no-experience` 10, `text-junior-and-senior` 8, `text-new-graduate` 4, `title-thesis` 1) |
| Junior set: decisions | none on 2 870 of 2 870 |
| Junior set: kommuner, those with exactly one ad, members without a kommun | 33, 19, 2 |
| Stale assessments, by version and by fingerprint (must be 0) | **0** by version (`1.1.0+2a7891ba`), **0** by fingerprint; listed Data/IT ads without an assessment 0 of 2 870 |
| Assessments of erased ads (must be 0; read again two ticks later if above 0) | **0** |
| Erased ads with an input fingerprint (must be 0) | **0** |
| `job_ads` erased, all time | 0 |
| Floor: `junior members (N)` | 148 |
| Floor: `distinct employers (E)`, or "E under 25" | 71 |
| Floor: `s_ok (no employer above half)`, or "E under 25" | true |
| Floor: `floor holds` | true |
| Floor: `kommuner meeting the floor` | 0 |
| The delivered default view, read anonymously: its total and its robots value | 148, `noindex, follow`: release 1687 predates this PR and has no floor. The total equals N. The robots value equal to the floor's outcome is read after the deploy, in the close-out's anonymous check |
| Triggers 3 and 4 | No event known (2026-11-22) |

### The floor (S1)

**The floor binds the national list.** It has three grounds:
- **The place ground** (local readers recognise a sole trader). It does not reach the national list, because the list's subject is not a place.
- **Size:** a name is one row among at least 100.
- **Dominance:** no employer holds most of a page that ranks (CTO B3).

The last two scale with an indexed list's size, not with its subject, so they apply here. Klas re-took the junior list on her sentence "Tas noindex bort gäller golvet" (the Amendment 2026-11-19). Reading it as place-only now would narrow a safeguard by reinterpretation.

**How it is enforced.**
- N ≥ 100, E ≥ 25, and no employer above 50 %.
- It is read on every request, at the page's `now`, from the rows' own base (`IsListed(now)` ∧ `JuniorMembership.Of`, over the enabled field's groups), in one statement.
- Only one boolean leaves the database. **S1, as ruling 2 below narrows it:** no value of E or S, and no per-employer value, appears on the wire, in metadata or in a log line. A printed reading carries no value of S and no per-employer value, and carries E only as S3 states.
- A failed read never yields `index`.

**Opening and closing.** A per-request gate has no memory, so it closes at the opening numbers. That is stricter than the hubs' 50/15 band, which needs stored state and so is trigger 24 and needs its own reading.

**When the floor fails.** The default view answers `noindex, follow` from the next request, and search engines drop it at their next crawl. The index association until then is W4's residual. No removal request is owed, because no erasure is involved.

**Measured 2026-11-22:** 149 listed juniors from 71 employers, no employer above half, so the floor held. G1 does not record the key behind the figure of 71, so it carries nothing over: the merge-day reading takes the floor again under that definition. Of the 149, 0 lacked an organisation number, so the choice of key changed nothing that day.

### The employer, for the floor (security-auditor Ruling 1)

**G1's sentence is withdrawn.** It read: "An employer is its organisation number, or its company name where it has none (ADR 0182 D1)". It misdescribes D1, which leaves out an ad without a number and treats rows with one name as one employer even under different numbers. Read as written it splits an employer in all three of the architect's cases.

**The definition.** Two rows are one employer when they share an organisation number or share a company name. A name is compared as `lower(btrim(company_name))`, the hub script's form. The floor evaluates this in one statement, at the handler's `now`, over the rows' composed base:
- **N** counts every row.
- **E** = distinct numbers + distinct names − distinct (number, name) pairs, over the rows that carry a number.
- **S** = the larger of the largest group by number and the largest group by name, over the rows that carry a number, **plus every row without a number**.
- The floor holds when N ≥ 100, E ≥ 25 and 2·S ≤ N.

**Ground.**
- A safeguard should merge when the key is unsure. Merging can only close the floor (`noindex`); splitting can only open it.
- The E formula never counts too many employers. Treat each number and each name as a node and each row as an edge between them. One employer is then one connected piece, and a graph has at least as many pieces as nodes minus edges.
- The S rule: each key's group lies inside one employer, so taking the larger of the two is never laxer than either key alone.
- A row without a number counts in N but proves nothing. D1 can leave such an ad out because it chooses rows for a section; `/junior` shows the row. So the row adds no employer, and it cannot be ruled out as the largest employer's. If the source stops sending numbers, the floor closes rather than quietly comparing spellings.
- Reading the number is proportionate. It stays inside the statement and only the boolean leaves, as in D1 (Art. 5(1)(c), 25(1)). A name-only key would split one number across names, and for a sole trader that splits one person's share in two.
- Not adopted: D1 as built, which chooses rows for a section and does not count a page that shows every row; and the hub script's name-only key.

**What this amendment records** (her items 1–6):
1. The definition above, as the floor's only definition of an employer. The code and the merge-day reading both compute it, and a change that splits where it merges is trigger 20.
2. That it replaces G1's sentence, and why.
3. How it relates to D1: the relation is the same. It differs where D1 may leave a row out and the floor may not, and it ignores case where D1 compares names exactly, which merges more.
4. That `seo-supply-count.sql:23` measures the hub gate and not this floor. The first hub step uses this definition, or records why not in its own trigger-1 re-take.
5. **The residual.** S can count too low only when the largest employer is a chain, that is, it changes both its number and its name across its ads (A–X, A–Y, B–Y). A grouped count cannot follow that chain.
6. Measured 2026-11-22: 0 of 149 listed juniors lack an organisation number, so the choice changed nothing that day. The merge-day reading takes the floor again under this definition.

**No simpler form is a fallback.** A smaller-of-two-keys for E, or one key for S, would weaken the floor, which is trigger 20. If one statement cannot carry the definition, it comes back to her, and the form goes to the CTO as the architect routes it.

**Records the definition makes true (her m1).** ADR 0106's junior row, because the floor reads the organisation number: its amendment of 2026-11-22 records that the statement reads it and only a boolean leaves, and `OrganizationNumberSurfacingGuardTests` lists `JuniorItJobAdQuery.cs` and `PublicListFloor.cs`.

### E in a printed reading (security-auditor Ruling 2)

**S3 governs printed readings, and S1's clause is narrowed.** A printed reading is the merge-day reading, the amendment, the runbook row, a PR body, or the session's chat (its transcript leaves the box). It may carry N and E as national totals:
- E is the floor's own E, the pair count. Below 25 the reading prints "E under 25" in place of E and S, and then the outcome.
- S prints only as yes or no. It is compared inside the statement, in the `seo-supply-count.sql:31-35` form.
- Never printed: the per-employer grouping, the largest employer's count or share, a top count, or the pair count's separate terms.

S1 now reads, verbatim: *No value of E or S, and no per-employer value, appears on the wire, in metadata or in a log line. A printed reading carries no value of S and no per-employer value, and carries E only as S3 states.*

**Ground.** E is a total, while S is about one employer. A distinct count over the national list is the form §9.2 (a) admits, and `seo-supply-count.sql` already prints it as `distinct_employers`. At 25 or more employers it cannot be one employer's own figure. Below 25 it can come close: at E = 1, N is that employer's own count. The largest employer's figure is a statistic about one employer; the public list links it to a name, and a tracked record keeps it after that employer's ads are erased (Art. 5(1)(c), (e), 17). The wire is stricter because the page needs only one bit (Art. 5(1)(c), 25(1); P7). What has already been printed fits the rule: "149 annonser från 71 arbetsgivare" is a total of this kind and is not a §9.2 (e) event.

### What the floor's tests pin (her Ruling 1, "What the floor's tests must pin")

Seeds go through production entry points. A listed ad without a number is a state the importer produces (`JobAdFacets.cs:177` turns a blank number into null, and 426 such ads were listed on 2026-10-23, ADR 0182 R5). All pins are SQL flips through the database provider.
1. **E never counts too many.** Each flip that brings E to 24 from a seed at the thresholds answers `false`: two employers share a number under two names; two employers share a name under two numbers; two employers' names differ only in case; one employer's rows carry no number. With 24 true employers, one employer split under each key and one employer chained across both keys (A–X, A–Y, B–Y) also answer `false`.
2. **S under both keys, with rows without a number charged to it.** An employer at exactly half holds. One more of its ads answers `false`, whether it adds a second name under its number, a second number under its name, or has no number under any name. A base where no row carries a number answers `false`, never an exception.
3. **The reading computes the same definition.** `docs/runbooks/junior-list-floor-count.sql` is run as committed over the flip seeds in the same Testcontainers class, and it gives the port's answer and prints exactly the labelled `junior members (N)`, `distinct employers (E)` or "E under 25", `s_ok (no employer above half)`, `floor holds` and `kommuner meeting the floor`.
4. **Only the boolean leaves.** One `bool` column at the reader; one boolean in the envelope; `JuniorItJobAdQuery.cs` on `OrganizationNumberSurfacingGuardTests.RawOrgNrReadingSourcePaths`.

### What the signature reads with, and the renewal

She signs at her scoped re-check of the PR's final head, read with ADR 0190 as delivered and with the seventh addendum to DPIA #456 §8-B as Klas approves its text. The delivered properties are P1–P8 above, the employer's definition and the four pins.

**Her signatures, and their renewal.** Her signature of 2026-11-21 (#2286) lapses by its own words, because trigger 20 fires after it, and with it the signatures it carried: #2268, #2239, #2210, #2180, #2168, #2160, the page of 2026-10-12 and #2189. Read with D10's scope rule, nothing outside the indexed view is withdrawn. She renews them at the final head on these conditions:
- **R1–R5:** as in the Amendment 2026-11-19. The declared deltas are `marketing-sitemap.ts` with its tests, the noindex set in `seo-canonical.test.ts`, and the smoke's path count.
- **R6:** `proxy.ts` is byte-unchanged.
- **R7:** the junior list's public side is byte-unchanged, except: the page's metadata; the envelope's boolean, with its strict schema and boundary test; the port's floor member; and the noindex assertions, narrowed to the variants.
- Also byte-unchanged: the rules file, the sweep, the queue, `content-legal.json` and `content-legal-signed-copy.test.ts`.
- `git diff -U0` removes no assertion line beyond the declared ones.

**The declared deltas, as the worktree's `git diff -U0` shows them on 2026-11-22; she reads the list again at the final head:**
- R3, the catalogue: one plain `<a href="/junior">` in a paragraph of its own under the band, outside the `data-nosnippet` block and not in the empty state (`catalogue.juniorLink`; `public-job-ad-catalogue.tsx`). DESIGN.md §6 keeps the band's line free of links. ADR 0176's Amendment 2026-11-22 records it.
- R7, the junior list's public side, beyond the four exceptions above: the kommun form moved inside the `data-nosnippet` block (m2); the copy, `publicjob.junior.metaTitle` (new), `metaDescription` and the band's line `lede` (Klas, ADR 0190 D6 rows 7 and 10); and the docblock of `public-junior-it-list.tsx`, whose sentence on signed-in visitors has been false since 2026-11-21.
- The junior list's backend, beyond the port's floor member:
  - `IJuniorItJobAdQuery`'s docblock, with its false regex reason deleted;
  - the handler's comment on the one instant;
  - `ListedJuniors` in `JuniorItJobAdQuery.cs`, the base the count, the page and the floor share, with the count's and the page's SQL pinned equal to their inline form by `TheCountAndThePage_SendTheStatementsOfTheirOwnInlineBase_SoTheSharedBaseChangesNoSql`;
  - `PublicListFloor`'s public surface, which ends in `Outcome`, one row or none, while the spread, the rule, the thresholds and `EmployerSpread` are internal; its private pair row's member is `OrganizationNumber`, and the row is on `OrganizationNumberSurfacingGuardTests.RawOrgNrCarriers` (`dotnet-architect`);
  - the `JobAdLifecycleReadRegistry` note for `MeetsFloorAsync`.
- The web, beyond the page's metadata and the envelope's boolean: `isIndexableJuniorItView` and `publicJuniorUrl` in `junior-it-params.ts`, with their tests; the sitemap's 16th `loc` and its docblock; `lighthouserc.json` and `lighthouse-server.mjs`, which now waits for `/junior` too; `public-catalogue-page.test.tsx` (tests added, no assertion removed); the stub's floor modes and the smoke's added checks; `fixtures.ts`.
- Test-only refactors: `JuniorItCountLatencyMeasurement` on the shared `JuniorLatencyCorpus`.
- `RateLimitingOptions.cs`: the `PublicJobAdJuniorIt` docblock, in `security-auditor`'s words; its numbers and the policy's tests byte-unchanged.
- The assertion lines removed, each replaced by an assertion of the new property:
  - `JuniorItJobAdQueryReadTests`: the statement count "2, the grouped count and the page", now three; the floor statement's `EXISTS` anywhere in its text, now at its start; and the floor reading's E and `s_ok` checked one at a time, now N equal to the list's total, `s_ok` masked whenever E is, and `s_ok` equal to the outcome from 100 ads up;
  - `PublicListFloorTests`: a row with no ads, a spread `SpreadOf` never yields, deleted (`code-reviewer`);
  - `JuniorItFloorLatencyMeasurement`: the plan pin over a statement the test composed, now over the statement `MeetsFloorAsync` sends, node by node;
  - `PublicJuniorItJobAdsEndpointTests`: the envelope's keys `rows` and `places`, now with `floorHolds`;
  - `PublicJuniorItJobAdDtoContractTests`: the envelope's properties `Places` and `Rows`, now with `FloorHolds`;
  - `public-job-smoke.mjs`: the pages part's 15 paths, now 16, and "no catalogue page beyond the first", now no address with a query string;
  - `public-job-group.test.ts`: the junior page's source pinned without `index: true`, `alternates` or `canonical`, now the indexing rule's own pin;
  - `seo-canonical.test.ts`: the junior page pinned `noindex` with no canonical in the derivation's left-out set, now narrowed to the variants and the failed floor, with the default view under the floor in the derived set;
  - `seo-metadata-routes.test.ts`: the pages part's last entry as the catalogue's first page, now second to last;
  - `junior-signed-in-redirect.spec.ts`: the `og:title` "Juniora IT-jobb", now the new title.
- `RateLimitingExtensions.cs`: one comment about the route's cost, made true.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-11-22, in the session's chat, to `security-auditor`'s escalation (`docs/reviews/2026-11-22-2293-plan-security-auditor.md`, put to him through AskUserQuestion), and to `senior-cto-advisor`'s K1. The questions are quoted as their owners wrote them, and his answers without edits:

Her escalation opened, in her words:

> **Till Klas (security-auditor, /junior sökbar och publika filter, planläsning 2026-11-22):** Att /junior blir sökbar utlöser ADR 0166 D10 trigger 20 enligt dess egna ord. Slutsatsen dras då tillbaka för det som blir sökbart, men inte för annonssidan, kartan, katalogen, sektionen med liknande annonser, ansökningslänken, Search Console-läsningen eller resten av juniorlistan. Min signatur från 2026-11-21 och de signaturer den förnyade förfaller enligt sina egna ord. Det drar inte tillbaka något, och jag förnyar dem när jag signerar. Den första PR:en får inte mergas, och går alltså inte live, förrän du har svarat och jag har signerat.

1. To the tracker flag, put by the driving session: the line lies outside the tracker's sequence (#1665 → #1664) and outside the CTO's order (#2287 → #2285 → #1665):

   "Ja, kör linjen nu (Rek.)". It answers the order in the tracker; `security-auditor` did not read it as an answer about the phase-2 gate (her question 3 below).
2. To her question 1, on the re-take:

   > 1. **Godkänner du omprövningen så att /junior kan hittas via sökmotorer, och i vilken omfattning?** Tillägget säger:
   >    - Syftet är oförändrat: den som söker sitt första IT-jobb hittar de öppna annonserna utan konto, nu också via Google eller Bing.
   >    - Bara listans förstasida utan val blir sökbar: alla orter, nyast först, sida 1. Den får sin egen kanoniska adress och en rad i webbplatskartan. Ortsval, sortering på sista ansökningsdag, sida 2 och senare och alla andra kombinationer behåller noindex och finns inte i någon webbplatskarta. robots.txt ändras inte.
   >    - Golvet gäller, som du godkände 2026-11-19 ("Tas noindex bort gäller golvet"). Förstasidan är sökbar bara så länge listan har minst 100 annonser från minst 25 arbetsgivare och ingen arbetsgivare har mer än hälften. Det räknas vid varje visning ur samma läsning som raderna, och bara utfallet ja eller nej lämnar läsningen. Faller golvet får sidan noindex från nästa visning, och sökmotorerna tar bort den när de läser om den. Mätt 2026-11-22: 149 annonser från 71 arbetsgivare, ingen över hälften. Ingen av de 33 orterna med en juniorannons klarar golvet, så ingen ortsvy kan bli sökbar.
   >    - Det som tillkommer: en arbetsgivares namn, som för en enskild firma kan vara ett personnamn, kan hittas via en sökmotor på /junior tills sökmotorn läser om sidan. Raderna, antalet och bläddringen är märkta så att Google och Bing inte citerar dem. Varje namn finns redan på annonsens egen sida och i katalogen, som redan går att hitta via sökmotorer. Risken att en radering kan härledas ändras inte, eftersom ortsvyerna behåller noindex.
   >    - Sidans titel, beskrivning och förhandsvisning är fast text utan rad och utan antal, och sidan får ingen strukturerad data.
   >    - Art. 9: listan visar bara Data/IT. Ditt beslut från 2026-10-11 berörs inte.
   >    - Notisen och integritetspolicyn stämmer som de står och ändras inte.
   >    - Personnummerräkningen (S2-P3) och räkningen av juniorlistan görs om samma dag som mergen, bara som antal, tillsammans med golvets utfall.
   >    - Trigger 20 skrivs om så att den gäller allt utom förstasidan när golvet håller.
   >
   >    Svarsalternativ:
   >    - "Ja, bara förstasidan (Rek.)": omprövningen som ovan.
   >    - "Ja, alla sidor i standardordningen": som ovan, men sida 2 och senare i ordningen nyast först blir också sökbara, var och en med egen kanonisk adress. Fler adresser bär då arbetsgivarnamn i sökmotorernas index, utan att syftet kräver det.
   >    - "Nej, behåll noindex": ingen omprövning. /junior förblir som i dag, och sökbarheten byggs inte.

   "Ja, bara förstasidan (Rek.)": the re-take of this ADR's conclusion for the default view, as D1–D11 above list it, with the floor, and trigger 20 rewritten and trigger 21 extended.
3. To her question 2, on the DPIA:

   > 2. **Godkänner du ett sjunde tillägg till DPIA:ns §8-B, inte en ny full DPIA och inget förhandssamråd med IMY?** Det femte och det sjätte tillägget säger att inget svar av listan finns i en sökmotors index, och det femte räknar det som listans eget skydd när det bedömer att inget förhandssamråd behövs. För förstasidan stämmer det inte längre. Det sjunde tillägget skriver vad som gäller. Jag föreslår att bedömningarna står kvar: Låg × Medel för arbetsgivarens namn och Medel × Medel för risken att en radering kan härledas, på samma skäl som för katalogen, som redan visar varje rad i listan på sökbara sidor. Art. 9-raden berörs inte. Du godkänner texten när den är skriven. (Rek.: Ja. Utan tillägget signerar jag inte, och då mergas inte PR:en.)
   >    - "Ja, sjunde tillägget (Rek.)": tillägget skrivs, och inget förhandssamråd behövs.
   >    - "Nej, en ny full DPIA": en DPIA enligt artikel 35.1 görs före mergen, och PR:en väntar.

   "Ja, sjunde tillägget (Rek.)": a seventh addendum to DPIA #456 §8-B and not a new full DPIA, and no Art. 36 prior consultation, on the ratings in D8. He approves the addendum's text when it is written.
4. To her conditional question 3 and `senior-cto-advisor`'s K1, put as one question. Hers, in full:

   > 3. **Bara om senior-cto-advisor bedömer att detta är ett steg i fas 2 i #2090: ska /junior bli sökbar nu, före fas 2-grinden?** Grinden kräver bland annat fyra veckors mätning av sidindexeringen och den andra avläsningen i ADR 0174 D5, och ingen av dem är gjord. Ditt "Ja, kör linjen nu" gällde ordningen i stegtrackern, och jag tolkar det inte som ett svar om grinden. (Rek.: senior-cto-advisor bedömer först. Frågan rör inte dataskyddet.)
   >    - "Ja, nu": linjen går före grinden.
   >    - "Nej, vänta på grinden": sökbarheten väntar tills grindens villkor är uppfyllda.

   The CTO judged it a step in phase 2 and put K1, in his words:

   > **K1 — Fas 2-grinden för /junior.** Grinden från 2026-10-18 (B1) säger att nya sidor som listar annonser och ska synas i sökmotorer väntar tills fem villkor håller. Katalogen har varit live i fyra veckor, och det villkoret är uppfyllt. Övriga villkor:
   > - ingen veckoavläsning av indexeringen är gjord;
   > - avläsning 1 i ADR 0174 saknas, och avläsning 2 förfaller 2026-11-23;
   > - CTO har inte valt gren A.
   >
   > En sökbar /junior är en sådan sida. Vill du häva grinden för just /junior, och bara för den?
   >
   > Bra att veta: sidan är sökbar bara så länge golvet håller. Det kräver minst 100 annonser och 25 arbetsgivare, och ingen arbetsgivare får ha mer än hälften. I dag håller det, med 149 annonser och 71 arbetsgivare. Men 140 av de 150 juniorannonserna 2026-11-21 kom från din läsning av 2026-11-19, och de stänger efter hand. Faller listan under golvet blir /junior noindex igen av sig själv, tills beslut i adminkön har fyllt på den.
   > - *Ja, bara /junior (Rek.):* ortssidor och yrkessidor väntar kvar på grinden. Det är en sida och inget mönster, och urvalet är vår egen klassning, inte en lista som Platsbanken redan visar. Den rör inte mätningen av jobbsidorna, och golvet prövas vid varje visning.
   > - *Nej, vänta på grinden:* /junior förblir noindex tills avläsningarna finns, tidigast om ungefär fyra veckor.

   "Ja, bara /junior (Rek.)": it answers K1 and, with it, her conditional question 3: the line goes before the gate for `/junior`, and place pages and occupation pages stay behind it.
5. The information she put to him with the questions, in her words, and not a decision:

   > Information, inget beslut:
   > - Arbetsgivarfiltret och fritextsökningen från /jobb kan inte bli publika i den här linjen utan egna bedömningar. Arbetsgivaren söks på organisationsnummer, och för en enskild firma är det ett personnummer. Fritextsökningen läser annonstexten, så den som söker på ett namn kan se när en radering slår igenom, och den når annonser som beskriver någons hälsa. Byggs någon av dem utan bedömning stoppar jag PR:en.
   > - Varje filter på /lediga-jobb och varje ny parameter på /junior kräver en egen omprövning. Så länge filtrerade vyer har noindex kräver jag inget golv för dem.
   > - Ett filter på yrkesgrupp når annonser för personlig assistans. Om ditt beslut från 2026-10-11 gäller ett sådant filter frågar jag dig i den PR:en. Filtret når också de fyra religiösa yrkesgrupperna. Valet av en av dem skrivs i dag i serverns fellogg när en sida svarar med fel, troligen tillsammans med besökarens adress. Det gäller redan /jobb, ska mätas och rättas i en egen PR och hindrar inte den första PR:en.
   > - Den som kommer från ett sökresultat utan att vara inloggad får först ett mellandokument och en omdirigering innan listan visas, på samma sätt som de som kommer från LinkedIn-inlägget i dag. Om Googles sökrobot skulle få mellandokumentet blir /junior inte sökbar. Det är inte mätt, och du kan läsa det själv med Search Consoles live-test efter mergen.

   Klas's other answers of the day (K2, K3, the copy and the link) are recorded in ADR 0190, D6.

**Signature:** `security-auditor`, 2026-11-22, on her scoped re-check of PR [#2296](https://github.com/klasolsson81/jobbliggaren/pull/2296) at head `1e10b6f48` against `455500ab9` (`origin/main`), with `ci` green at that head: signs this amendment — D1–D11 as re-taken for the junior list's default view; D10's trigger 20 as replaced and trigger 21 as extended, in her wording; the readings for triggers 1–24 and for the Amendment 2026-10-11 recorded under D10; *The floor*, *The employer, for the floor* (her Ruling 1, its residual as a residual) and *E in a printed reading* (her Ruling 2); the residuals D4 names as *Left*, as residuals; and D11's merge-day reading of 2026-11-22 at 11:46:45–11:47:07 UTC (release sequence 1687, source `455500ab9`, `--status` consistent before and after; query blob `ea21c16`, validated 0 in every field and in both readings of the link, link host other than Arbetsförmedlingen 0; the junior set as D11's table records it, its five rows in the form of the Amendment 2026-11-21 item 6 included, at rules version `1.1.0+2a7891ba`: without an assessment 0 of 2 870, stale 0 by version and 0 by fingerprint, listed juniors 148, of them personnummer-shaped 0, without an organisation number 0 and not ten characters 0, assessments of erased ads 0, erased ads with an input fingerprint 0, `job_ads` erased, all time, 0; the floor by `junior-list-floor-count.sql` at blob `520b458`: N 148, E 71, `s_ok` true, floor holds true, kommuner meeting the floor 0; the list's own anonymous total 148, equal to N; no event under triggers 3 and 4 known on 2026-11-22) — read with ADR 0190 as delivered and with the seventh addendum to DPIA #456 §8-B as Klas approved its text on 2026-11-22 (local). At that head only the default view — every request whose validated parse is every kommun, newest first, page 1 — is `index, follow`, and only when that request's read answers `floorHolds: true`, naming `publicJuniorUrl()`, the bare absolute `/junior`, as its canonical; every other answer, the empty kommun, the 404 and the 5xx included, is `noindex` and names no canonical; the pages part lists `/junior` once, `loc` only, built by the same function, and no other `/junior` address is in any sitemap; the floor is one statement, `PublicListFloor.Outcome` — `SpreadOf` over the list's own base (`JobAdPublication.IsListed(now)` and `JuniorMembership.Of` over the enabled field's groups), filtered by `Holds` — asked as one `SELECT EXISTS` at the handler's one `now` and never past the last page, computing her definition of an employer with N ≥ 100, E ≥ 25 and 2·S ≤ N as named values in code; `Outcome` is that class's one public member, while `SpreadOf`, `Holds`, the thresholds and `EmployerSpread` are internal; it returns one `bool` column, the envelope is exactly `rows`, `places` and `floorHolds` with the seven-member row unchanged, and the web's strict schema reads any answer without a boolean `floorHolds` as unavailable, so a failed read is never `index`; nothing of the floor is stored, cached or logged, `JuniorItJobAdQuery.cs` and `PublicListFloor.cs` are on `OrganizationNumberSurfacingGuardTests.RawOrgNrReadingSourcePaths`, and the floor's private pair row is on its `RawOrgNrCarriers`; her four pins hold, the third by running the committed SQL over every floor seed against the port's answer and the list's own total; the title, description and preview carry no row and no count, there is no JSON-LD, and the form, the count line, the rows and the pager sit in one `data-nosnippet` block; every answer is `no-store` and the reader relays only `pickForwardedHeaders`; `public-job-ad-junior-it` stays 60 per 60 s per relayed client address, its own policy, its numbers and tests byte-unchanged and its docblock in her words; no filter, sort, search, migration, package, `deploy/` diff, ACL or `PROTECTED_PREFIXES` change, recipient, transfer or personal-data field is added, and nothing is pushed. It renews, for the page, sitemap, catalogue, related-section, application-link and Search Console scope and for the junior list beyond its default view, her signature of 2026-11-21 (#2286, head `446f05631`), its properties as signed there except that the default view is as above, and through it her signatures of 2026-11-20 (#2268), 2026-10-25 (#2239), 2026-10-24 (#2210), 2026-10-18 (#2180, #2168), 2026-10-12 and 2026-10-17 (#2160) and 2026-10-19 (#2189). R1–R7 hold at that head against `455500ab9`: every file R1–R5 and R7 name, `proxy.ts`, `robots.ts`, the share family, `/delningsbild`, the job page's `generateMetadata`, `deploy/`, `content-legal.json` (sv, en), `content-legal-signed-copy.test.ts`, the rules file, the sweep and the queue are byte-unchanged, except the deltas this amendment declares; and `git diff -U0` removes no assertion line beyond the declared ones. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 1–24 included, and with any change to this amendment's text, to the properties above, to the seventh addendum or to the rules file. D11's anonymous read is taken again after the deploy, beside the floor at the same minute: `index` while the floor reads false is trigger 20, and this signature then lapses by its own words. A merge after 2026-11-22 UTC needs D11 taken again under its own rule, the floor included, which does not reopen it unless a count is above 0 where D11 requires 0 (a validated one is trigger 2) or in the three organisation-number fields, which comes back to her before the merge. A pure base merge onto that head does not reopen it. Nor does the edit that writes this line, marks this amendment Accepted as signed by `security-auditor` 2026-11-22 in its heading and its closing status, and changes ADR 0166's README row (deleting "and the merge-day readings pending") and ADR 0190's status, in that ADR and in its README row, from awaiting her signature to signed.

ADR 0166 remains **Accepted** for D1–D11 for the page, and for the sitemap, the catalogue, the related section, the application link and the junior list by their amendments. This amendment is **Accepted**: approved by Klas 2026-11-22, and signed by `security-auditor` 2026-11-22.

## Amendment 2026-12-06 (#2297, ADR 0190 D1 item 3) — the D10 re-take for `/junior`'s public filters: triggers 22, 20 and 21; approved by Klas 2026-12-06, signed by `security-auditor` 2026-12-07

D1–D11 and the earlier amendments stand and nothing above is rewritten. PR 2 of the line (#2297, ADR 0190 D1 item 3) gives `/junior` six public filters, on the one filter composition that `/jobb` shares, and three D10 triggers fire by their own text:
- **Trigger 22.** Its widenings name "a parameter beyond kommun, the two orders and page". The list now takes five axes besides the kommun (län, distans, yrkesgrupp, anställningsform and omfattning), reads an option and its count on each, and takes its page number from `sida`.
- **Trigger 20.** The default view is defined by the kommun, newest first and page 1. It is now defined by six axes, `distans`, the order and `sida`, and the page answers `?sida=1` with a 308.
- **Trigger 21.** The page carries options on five more axes, and its envelope gains them.

The conclusion is withdrawn for the junior list, as on 2026-11-20 (trigger 22) and 2026-11-22 (trigger 20). The job page, the sitemap, the catalogue, the related section, the application link and the Search Console read keep their conclusions, which D10's scope rule leaves alone. **[K]** Klas took the conclusion again for the junior list on 2026-12-06 (sign-off below). This amendment is the single home of that re-take: ADR 0190's Amendment 2026-12-06 points here and does not restate it, and ADR 0186's, ADR 0018's, ADR 0106's, ADR 0062's and ADR 0064's amendments of the same date point here for the legal outcome. It follows `security-auditor`'s plan read of 2026-12-06 (`docs/reviews/2026-12-06-2297-plan-security-auditor.md`, local) and her re-check of it (`docs/reviews/2026-12-06-2297-plan-security-auditor-recheck.md`, local). The merge waits for her signature. Klas's approval of the eighth addendum to DPIA #456 §8-B, also a condition of the merge, was given on 2026-12-06 (D8).

Sentences marked **[K]** are controller decisions, which Klas approved in the sign-off below; everything else is the record's facts and `security-auditor`'s reading. **The text is proposed until she signs it at the PR's final head.** The wording of triggers 22, 20 and 21 in D10 is hers, transcribed word for word. D5's (d) is reworded as her Minor 1 requires, in words this record composed from hers, and she confirms or rewords it when she signs. Where a reading rests on her own words it says so.

**D1: unchanged,** and applied to the filtered views as written.

**D2, D3 and D6: not re-taken here.** D2's S1 minimisation stands: only the default view may be `index, follow`, and every other answer stays `noindex, follow`. The default view is now what trigger 20 below defines: no value on any of the six axes, no `distans`, newest first and `sida` 1.

**D4, the weights: no weight moves.** Her Q3 reads that no rating moves.
- **W1: unchanged.** The list carries no free text, and the filters add none. `PublicJobAdFilter`'s members are exactly the six axes, and its one mapper, `ToJuniorItCriteria`, sets `Q`, `Employer` and `OccupationName` to nothing.
- **W2: unchanged in kind.** A filtered view can be narrow, one län, one yrkesgrupp or one anställningsform, so an employer's name can be one of few rows, as in a kommun view today. What limits it: every filtered answer is `noindex, follow` with no canonical and sits in the `data-nosnippet` block; no filter adds a value to the row; every name on a filtered view is already on its own indexed job page and in the catalogue; and single-row views already exist at kommun level. *Stock, counts only, on the box 2026-12-06, 20:17–20:36 UTC, regenerated by the readings `docs/runbooks/public-job-page-publication-count.md` describes:* 0 listed juniors with an organisation number of personnummer shape, 0 without an organisation number, and 16 of 28 kommuner and 4 of 16 län with exactly one listed junior. *Left:* as in the Amendment 2026-11-22.
- **W3:** handled by D11.
- **W4: unchanged.** Link previews stay static: the title, description and shared image carry no row and no count, and there is no JSON-LD.
- **W5: unchanged in kind.** A narrow view shows a drop when an ad leaves, as the kommun view did, and none of the views tells an ended ad from an erased one. `job_ads` erased, all time: 0 (2026-12-06, same reading). R-842-9 stays Med × Med.

**D5 gains the filters' safeguards.** The first seven items are her M5 (a)–(g), as ADR 0190 D1 item 3 states them, each with what delivers it and the test that pins it; the rest is what her plan read added. Breaking (a), (b) or the first half of (c) is a Blocker.
- **(a) The outer conjunct is `JobAdPublication.IsListed(now)`, never `Status == Active` alone.** Delivered by `JobAdSearchComposition.ApplyListedFilter(root, filter, now)`; `ApplyFilter` keeps `Status == Active` for the signed-in reads. The gate core is a private nested closed type behind a private `Compose`. Pinned by `PublicJobAdFilterGuardTests.TheListedGate_IsComposedOnlyByTheJuniorListsPort` and `TheGateCore_StaysInsideTheComposition`; by `JobAdLifecycleGateSqlTests`, which composes both gates over every dimension (`Active_NoAxis_ComposesTheGateAlone` through `Active_EveryAxisAndTheJuniorMembership_ComposeInTheirOrder`, and `Listed_NoAxis_ComposesTheGateAndTheMembership` through `Listed_EverySixAxes_ComposeInTheirOrder`); and, per statement and on the statements the handler actually runs, by `JuniorItJobAdQueryReadTests.Read_EveryQuery_ReadsTheStoredClassification_UnderTheListedGate_AndReadsANarrowRow`, a theory that runs the request with no axis and with every axis chosen, captures its seven statements and asserts the listed gate and the membership on each `FROM job_ads AS`, one `now`, and `SELECT EXISTS` at the floor's statement.
- **(b) A public DTO of its own, never `JobAdDto` or `ToDto()`.** The options are `PublicJuniorItOptionDto` (`ConceptId`, `Name`, `Count`) and `PublicJuniorItOptionsDto` (the five axes' options and the remote count); the row keeps its seven members. Pinned by `PublicJuniorItJobAdDtoContractTests` (`PublicJuniorItOptionDto_SurfacesExactlyTheseThreeProperties`, `PublicJuniorItOptionsDto_IsTheFiveAxesOptionsAndTheRemoteCount_AndNothingElse`, `Available_IsThePageTheOptionsAndTheFloorsOutcome_AndNothingElse`, `PublicJuniorItJobAdsPage_HasThreeArms_APageAPagePastTheEndAndAValueNotOffered`) and, for the web's strict schemas, by `PublicJuniorItJobAdsBoundaryTests.TheWebOptionSchemaHasExactlyTheKeysOfTheOption` and `TheWebOptionsSchemaHasExactlyTheKeysOfTheOptions`.
- **(c) A new anonymous route on its own IP bucket, never a signed-in route with `RequireAuthorization` dropped, and never `list-read`, `facet-counts`, `suggest`, `job-ad-suggest` or `taxonomy-read`.** The route and its policy `public-job-ad-junior-it` are unchanged: 60 per 60 s per relayed client address. Pinned by `PublicJuniorItJobAdsRateLimitWiringTests.The_junior_list_is_anonymous_and_carries_its_own_policy` and `The_junior_list_policy_sits_on_that_route_alone`, and by `RateLimitingOptionsTests.Defaults_PublicJobAdJuniorIt_Is60Per60sIn6Segments`, all three byte-unchanged. The route also gets a concurrency bulkhead (her M3, below).
- **(d), reworded as her Minor 1 requires: no recent-search capture (`RecentSearchCaptureGate`, `IRecentSearchCandidate`) and no `IAuthenticatedRequest`, and no shared component that brings a capture, or a Server Action other than the language switcher's `setLocaleAction`, onto a public page.** Her Minor 1 found the earlier wording wrong, because `setLocaleAction` is already on every public page through the footer. Delivered: the query is deliberately not an `IAuthenticatedRequest` (its docblock says so). Pinned by `PublicJobAdFilterGuardTests.ThePublicReads_NeverNameTheSignedInSearch` (no public read's signature names `JobAdFilterCriteria`, `IJobAdSearchQuery`, `RecentSearchCaptureGate` or `IRecentSearchCandidate`); by `RecentSearchCaptureConsumerTests.Only_the_capture_command_stores_a_recent_search` and `The_gate_is_asked_by_the_list_and_the_capture_command_only` (#2285, unchanged); and on the web by `public-job-group.test.ts`, describe "(public-job) import graph": "reaches no Server Action but the locale switcher's", "reaches no session, no authenticated fetch and no recent-search capture" and "pins the locale action to writing the locale cookie and nothing else", with "starts from the group's own modules and reaches the public lists' modules (the walk is not vacuous)" asserting the walk reads something.
- **(e) Public islands call only anonymous reads, through `pickForwardedHeaders`.** Pinned by `public-job-group.test.ts`, "reads no cookie, and the request's headers only through the forwarding relay", and by `public-junior-it-job-ads.test.ts`, "reads once, per request, uncached, relaying only the forwarded headers and following no redirect".
- **(f) Counts come from the rows' own membership, never from `/jobb`'s facet counts and never keyed by employer.** Pinned by `PublicJobAdFilterGuardTests.TheJuniorListsPort_NeverReachesTheSignedInSearch` (the port calls neither `FacetCountsAsync`, nor `ApplyFilter`, nor the signed-in search port), `ThePublicFilter_ReachesTheSharedCriteriaOnlyInTheJuniorListsPort`, `TheSharedCriteria_AreBuiltOnlyByTheSignedInReads_TheStoredSearchMapping_AndThePublicFilter` and `TheSharedCriteria_AreCopiedWithAChangeOnlyByTheComposition`; and by `Read_EveryQuery_…` above, which asserts a `GROUP BY` on each option statement and `organization_number` in the floor's statement alone.
- **(g) Every new public query key gets an edge-log verdict.** Pinned by `junior-it-edge-log-inventory.test.ts`, describe "/junior key inventory — an edge-log verdict per emitted query key": "gives every emitted key a verdict, and keeps none for a key it does not emit", "takes /jobb's verdict, the same object, for every key /jobb emits under the same name", "judges the occupation group must-not-reach, since some of its values reveal a faith (#2294)" and "has every must-not-reach key on the pin's app-surface list, and judges every pinned key it emits"; and for the hop's keys by `strict-cookie-bounce-edge-log-inventory.test.ts`: "judges every key the hop emits, and nothing it does not" and "filters at the edge every key judged must-not-reach".
- **M1, per-statement proof.** A member that has left the list reaches no row, total or option on any view, and no witness lifts the floor: `JuniorItJobAdQueryReadTests.Witness_AMemberThatLeftTheList_ReachesNoRowTotalOrOption_OnAnyView` (a theory over the ways a member leaves, with a positive control and a manual row declared unreachable) and `Floor_TheWitnessesThatLeftTheList_NeverLiftIt_OnAnyView`.
- **M2, `noindex` by construction.** `isIndexableJuniorItView` is structural equality between the validated parse and one default constant, so a member the default does not have is `noindex` without an edit. Pinned by `junior-it-params.test.ts`, "is true for the default query and false with any one member off its default" and "is false for a member the default does not have, so a new one is noindex without an edit", and by `seo-canonical.test.ts`, whose theories give every axis, `distans`, the deadline order, `sida` 2 and all of them together `{ index: false, follow: true }`, with the refused-as-not-found theories beside them.
- **M3, the route bulkhead.** `GET /api/v1/public/job-ads/junior` is held to eight calls in flight with no queue, in its own partition, in addition to the per-address bucket, which stays 60 per 60 s. The numbers' home is the docblocks in `RateLimitingOptions.cs`, written by `security-auditor`; ADR 0190's Amendment 2026-12-06 records the burst measurement. Pinned by `RateLimitingOptionsTests.Defaults_PublicJobAdJuniorItBulkhead_Is8InFlight_WithNoQueue` and `PublicJobAdJuniorItBulkheadTests.The_junior_route_admits_its_permits_across_addresses_refuses_the_next_and_admits_again_on_release`.
- **M4, the hand-over to the signed-in `/jobb`.** The 307 carries the six axes, `sortBy` and `junior=on`, one value each, and never `q`, `employer`, `occupationName`, `parked*`, `matchGrades`, `commit`, `page`, `sida` or any unknown key. The Location is built from the validated parse only, and a grammar-invalid value gets no 307. ADR 0018's Amendment 2026-12-06 records it as R-b. Pinned by `junior-it-handover.test.ts`, "puts no key on /jobb but the six axes, the filter and the order" and "carries every axis and distans to /jobb under /jobb's names (#2297)", and by `junior-it-signed-in-route.test.ts`, "puts no search, commit flag or employer on /jobb, whatever the request carried" and "serves no value the page does not read: a search, a commit flag, an employer, a click id or a stale page stay behind".
- **The floor stays national.** `MeetsFloorAsync(now)` takes no filter, so a filtered view neither lifts nor closes it. Pinned by `GetPublicJuniorItJobAdsQueryHandlerTests.Handle_PassesTheFilter_ToTheCountThePageAndTheOptions_AndNotToTheFloor` and `JuniorItJobAdQueryReadTests.Floor_IsTheWholeListsOutcome_ForAKommunTheDeadlineOrderAndALaterPage`.
- **A value the list does not offer is a 404 before any ad is read, and reaches no log line (her Q6, Q9).** The handler answers `NoSuchValue` after the vocabulary check and before a statement; the 404 body and the validator's messages echo no value. Pinned by `Handle_AValueTheListDoesNotOffer_IsNoSuchValue_BeforeAnyAdIsRead`; `PublicJuniorItJobAdsEndpointTests.A_value_the_taxonomy_does_not_know_on_its_axis_is_a_404_that_names_nothing_and_is_not_stored` (the groups outside the enabled field, among them the four religious groups and the three Amendment 2026-10-11 groups, unknown codes and a well-formed id no list holds) and `A_chosen_value_reaches_no_log_record_on_the_404_and_the_400_roads`; `GetPublicJuniorItJobAdsQueryValidatorTests.Validate_ARefusedValue_IsNeverEchoedInAMessage`; and on the web, "writes nothing to the console on a %i, so a chosen value reaches no log line" in `public-junior-it-job-ads.test.ts`.
- **Every option statement is registered.** `JobAdLifecycleReadRegistry` rewords the rows of `CountByMunicipalityAsync`, `ReadPageAsync` and `MeetsFloorAsync` and gains a `CountOptionsAsync` entry with four `Active` rows, the four option statements.

**D7: no change.** The notice and the policy stay true as written, read by her at Q7. The Swedish text of `content-legal.json` that the Amendment 2026-11-22 cites is "sökmotorer kan indexera den … Mottagare är därför allmänheten och sökmotorerna", "en publik sida som sökmotorer kan indexera" and "inte heller kopior som sökmotorer … har gjort". Her Q7 measured the first and found that it "describes only the ad's page, so PR 2 makes nothing in them false". `content-legal.json` (sv, en) is byte-unchanged (`git diff`, 2026-12-07), and `content-legal-signed-copy.test.ts` is not in the diff. The Amendment 2026-11-22 cites those sentences by line number, and the numbers have since drifted while the text is unchanged (her Minor 3); this amendment cites by quoted sentence. Signature 3's pinned text does not change.

**D8: an eighth addendum to DPIA #456 §8-B,** and not a new full DPIA (**[K]** Klas, answer K4). It is a local file, written in the main copy by the driving session in `docs/research/2026-07-03-dpia-456-historik-profilering-scb.md`, after the seventh addendum. It states what the filters change and what the list carries, corrects three earlier sentences, and re-takes the ratings:
- **What changes.** A visitor can narrow `/junior` on six axes, one value each, and sort it by publication date or deadline. Kommun, län and distans are one place dimension: an ad matches when it is in the chosen kommun, in the chosen län, or distans. Yrkesgrupp offers only the enabled field's groups, and the list and its API answer a group outside the field, and any value the taxonomy does not hold, with a 404 before any ad is read. For each axis the form shows the values present in the list with their number of ads, counted under every other chosen filter; a chosen value with no ad under the other filters is shown with 0. The page number travels as `sida`. The hand-over to the signed-in `/jobb` carries the chosen axes, the order and the junior filter, and nothing else.
- **What the list carries.** The rows are unchanged, the seven values the fifth addendum lists. There is no free-text search, no employer filter and no count or option by employer. Every row, total, option count and the floor is read per request at one moment through `JobAdPublication.IsListed`. Every filtered answer is `noindex, follow` with no canonical, and the floor is always computed over the whole list. The title, description and link preview stay fixed text, and the count line, the filter form, the rows and the pager sit in one `data-nosnippet` block.
- **Corrections.** The fifth addendum's three sentences on narrowing by one kommun, on the kommun selector and on the per-request read of "each row, the total and the kommun counts" are superseded. The seventh addendum's "and only while the list clears a floor" is corrected: the default view is in the sitemap's pages part at all times, and only its robots value and its canonical depend on the floor. Its "the kommun form" now reads "the filter form".
- **Ratings, unchanged:** R-842-10 stays **Low × Med**, and R-842-9 stays **Med × Med**. R-842-10 is taken again before the merge if the merge-day count of listed juniors with an organisation number of personnummer shape is above 0 (D11).
- **Art. 36(1)** is re-confirmed: the residual risks are not a high risk within its meaning, so no prior consultation with IMY is owed, and the remedy that no filtered answer is indexed stands and now covers every axis.
- **The Art. 9 row is untouched** (D10, below).
- **The other risks.** R-842-1, R-842-3, R-842-4 and R-842-8 are unchanged, since no view carries ad text. R-842-5, R-842-6 and R-842-7 are unchanged: nothing new is stored and no search on `/junior` is recorded. Caddy deletes the occupation keys from every log line, and the application writes no log line for a value it rejects; the other filter keys are public codes, kept under their recorded edge-log verdicts. R-842-2 is unchanged and its Art. 17(2) line in `docs/runbooks/recruiter-pii-erasure.md` §2.4a stands.

Klas approved the addendum's text on 2026-12-06 and it goes on the approval line in his own words (sign-off below). If a design point it states changes before the merge (the place model, the copy, the 404 or the hand-over), the text goes back to him. She does not sign an amendment whose DPIA no longer describes the processing (her M2 of the Amendment 2026-11-22).

**D9: unchanged.**

**D10.** Triggers 22, 20 and 21 fire for the junior list, and Klas took the conclusion again on 2026-12-06. This withdraws no finding and none of D4's residuals. The wording below is `security-auditor`'s, from her plan read and as she corrected it at her re-check (her N1), and it is the text Klas's answer K3 took, word for word. It changes the wording the Amendments 2026-11-20 and 2026-11-22 give for triggers 22, 20 and 21 where it says so, and every other sentence of those triggers stays. Triggers 1–19 and 23–24 are unchanged.

> **Trigger 22.** In the opening paragraph, "count or kommun options" becomes *"count, or any option or option count, not computed at request time — every statement of one request at that request's one `now` — … under `JobAdPublication.IsListed(now)` through `ApplyListedFilter`, never a copy of it and never `ApplyFilter`'s Active gate"*. Add the bullet *"an option read from /jobb's facet counts, or a hand-written copy of `ExcludeDimension`"*. In the list of widenings, the bullet that today reads "a parameter beyond kommun, the two orders and page" becomes:
> - *"a parameter beyond the six axes (kommun, län, distans, yrkesgrupp, anställningsform, omfattning), the two orders and `sida`; more than one value on an axis; a yrkesgrupp outside the enabled field's groups answered by the list's page or its API with anything but 404 (the proxy's 307 and its continuation document act before the page on grammar alone; their key set is ADR 0018 R-b's);"*
> - *"a free-text search, an employer key, `occupationName` or a parked-occupation key — on the page, the route or `PublicJobAdFilter`, whose members are exactly the six axes;"*
>
> The other bullets stay unchanged.
>
> **Trigger 20.** The default view becomes *"every answer whose validated parse has no value on any of the six axes, no `distans`, newest first and `sida` 1, whatever other key the request carries (an ignored key, a stale `page`, an empty axis, the default `sortBy` included)"*. Add *"the page answers `?sida=1` with a 308 built by `juniorItHref` from the validated parse only"*. The noindex bullet becomes *"any other answer — any axis value, `distans`, the deadline order, `sida` > 1, a filtered view with no rows, a 404 (`NoSuchValue`, past the end, malformed), a 5xx, the continuation document — with any combination; or indexability written as a list of excluded parameters rather than equality with the default parse"*. The floor clause becomes *"read over anything but the list's own unfiltered base, `IsListed(now)` ∧ `JuniorMembership` with no axis applied, at the request's `now`"*.
>
> **Trigger 21.** Add *"an option outside the six axes and the remote count; an option member beyond `conceptId`, its taxonomy `name` and `count`; an option or count keyed by employer"*, and *"a value a visitor learns because a row matches the chosen filter is not printed and is not this trigger; printing it on the row is"*. Everything else stays.

The readings recorded with them, for triggers 1–24:
- **Trigger 1:** not fired. There is no new public page, path or recipient. The six axes and `sida` are query keys of `/junior`, and a place or another facet as a path (`/junior/<kommun>`) would be this trigger, as the Amendment 2026-11-22 reads it. The junior list's filters are trigger 22's.
- **Trigger 2:** the merge-day reading in D11.
- **Triggers 3 and 4:** read on the merge day with D11.
- **Trigger 5:** not fired. Nothing is pushed.
- **Triggers 6 and 7:** not fired. There is no JSON-LD on `/junior`, and `job-posting-json-ld.ts` is not in the diff.
- **Trigger 8:** not fired. `marketing-sitemap.ts` is byte-unchanged, and the page's canonical is still built by `publicJuniorUrl()`.
- **Trigger 9:** not touched. The job parts, their membership and their bound are unchanged, and the pages part is static.
- **Triggers 10–12:** not fired. `public-job-ad-catalogue.tsx` is byte-unchanged and no catalogue handler is in the diff. The catalogue's filters are PR 3's own re-take of trigger 12.
- **Triggers 13 and 14:** not touched. `/junior` is not a page type in the Search Console read, and no file of that read is in the diff.
- **Triggers 15–17:** not fired. The related section is unchanged: `public-job-ad-related.ts` is byte-unchanged and its handler is not in the diff.
- **Triggers 18 and 19:** not fired. No application link is on the junior wire or page, and the row keeps its seven members.
- **Trigger 20:** fires, and is re-taken above.
- **Trigger 21:** fires, and is extended above. The options carry `conceptId`, the taxonomy `name` and `count` and nothing else, on the six axes and the remote count, and none is keyed by employer.
- **Trigger 22:** fires, and is re-taken above. Membership, order, count, every option and every option count are read per request, all seven statements at one `now`, through `ApplyListedFilter` and `JuniorMembership`; nothing is stored or cached.
- **Trigger 23:** not fired. The rules file, `JuniorRuleSet.cs` and the loader are byte-unchanged.
- **Trigger 24:** not fired. Nothing is stored for the floor, an option or a count, and no migration is in the diff.
- **The Amendment 2026-10-11 (Art. 9):** the row is untouched. Yrkesgrupp offers only the enabled Data/IT field's 12 groups (K4's text, 2026-12-06, measured against the taxonomy snapshot, version 30), none of which is a group Klas's decision of 2026-10-11 names, and the list and its API answer a group outside the field with a 404. The hand-over can carry such a group, as a well-formed value, only to the visitor's own signed-in `/jobb`, whose occupation filter offers every group, and Caddy deletes the occupation keys from every log line. What reopens the row: enabling another field, or a yrkesgrupp filter without the field limit (the public catalogue, #2293 PR 3).

**D11: the merge-day readings (W2, W3; her M3, S3).** Counts only (CLAUDE.md §9.2 (a)), on PR 2's merge UTC day and before `agents-done`, recorded here and in the record table of `docs/runbooks/public-job-page-publication-count.md`. Nothing carries over from the dated readings below. A validated count above 0 fires trigger 2 and the PR stops. A personnummer-shaped, without-a-number or not-ten-characters count above 0 goes back to `security-auditor` before the merge, and R-842-10 is taken again (D8). If the merge slips past that UTC day, the readings are taken again.

- **S2-P3** with the current query blob: validated 0 in every field and in both readings of the link; link host other than Arbetsförmedlingen 0.
- **The junior set,** in the form of the Amendment 2026-11-21 item 6.
- **The floor,** at the same minute, by `docs/runbooks/junior-list-floor-count.sql`. N and E are totals, S is a boolean, and the per-employer grouping is never printed. Below E = 25 the reading prints "E under 25" in place of E and S.
- **The four totals of ADR 0064's return condition r4,** which fix the latency corpus's size.
- **The delivered default view,** read anonymously at the same minute, printing only its total and its robots value, which must equal the floor's outcome. Rows are never printed (§9.2 (b)).
- **The occupation deletes in the running Caddy filter,** since D8's sentence "Caddy deletes the occupation keys from every log line" rests on them.
- **Triggers 3 and 4:** no event known.

The dated readings already taken, counts only, regenerated by `docs/runbooks/junior-list-floor-count.sql` and the readings `docs/runbooks/public-job-page-publication-count.md` describes. Neither is the merge-day reading; the merge-day column is appended when it is taken.

| Reading | PR 1 after its deploy, 2026-11-22, 13:53:50–13:53:53 UTC | Before PR 2's build, 2026-12-06, 20:17–20:36 UTC | PR 2's merge day, 2026-12-07, 07:15:14–07:16:02 UTC |
|---|---|---|---|
| Release sequence and source commit | 1688, `a42dadc1a` | not recorded | 1732, `784234ada`; `--status` consistent before (07:15:14Z) and after (07:16:02Z) |
| Floor: `junior members (N)` | 145 | 103 | 101 (query blob `520b458`, 07:15:50Z) |
| Floor: `distinct employers (E)` | 70 | 58 | 57 |
| Floor: `s_ok (no employer above half)` | true | true | true |
| Floor: `floor holds` | true | true | true |
| Floor: `kommuner meeting the floor` | 0 | 0 | 0 |
| The default view, read anonymously: total and robots value | 145, `index, follow`, canonical `/junior` | not recorded | 101, `index, follow` (07:15:52Z) |
| A variant of the view, read anonymously: robots value | `noindex, follow` | not recorded | not recorded |
| `/sitemap-sidor.xml` lists `/junior` | once | not recorded | not recorded |
| The field's ads: listed, any status, assessment rows | not recorded | 2 553, 13 781, 4 478 | 2 452, 13 791, 4 488 |
| Junior set: organisation number of personnummer shape (must be 0) | not recorded | **0** | **0** |
| Junior set: without an organisation number (must be 0) | not recorded | **0** | **0** |
| Junior set: organisation number not ten characters (must be 0) | not recorded | not recorded | **0** |
| Junior set: kommuner with a listed junior, of them with exactly one | not recorded | 28, 16 | 28, 16; 3 listed juniors without a kommun |
| Junior set: län with a listed junior, of them with exactly one | not recorded | 16, 4 | 16, 4 |
| Junior set: distans | not recorded | 2 | 2 |
| `job_ads` erased, all time | not recorded | 0 | 0 |
| Junior set at rules version `1.1.0+2a7891ba`: the field's groups, listed Data/IT ads, listed juniors | not recorded | not recorded | 12, 2 452, 101 |
| Junior set: without an assessment, stale by version, stale by fingerprint, decisions | not recorded | not recorded | 0, 0, 0, 0 |
| Junior set: by verdict and rule id | not recorded | not recorded | Junior: `reading-2026-11-19` 59, `title-junior` 42; NotJunior: `no-signal` 2 221, `title-senior` 28, `text-mentor-only` 13; Unclear: `candidate-only` 22, `text-early-career` 17, `years-3-plus` 16, `text-junior-and-senior` 15, `text-new-graduate` 10, `flag-no-experience` 5, `title-student` 3, `text-no-experience-needed` 1 |
| Junior set: assessments of erased ads, erased ads with an input fingerprint | not recorded | not recorded | 0, 0 |
| S2-P3, query blob `ea21c16`: listed, shaped, validated, link host other than Arbetsförmedlingen | not recorded | not recorded | 39 304, 648 (description 154; application link 518 stored, 518 decoded), **0**, 0 |
| The occupation deletes in the running Caddy filter | not recorded | not recorded | `delete occupationGroup`, `occupationName`, `parkedOccupationGroup`, `parkedOccupationName` in the running container's `/etc/caddy/Caddyfile`, lines 138–143 |
| Triggers 3 and 4 | not recorded | not recorded | no event known |

The first column is the reading her Q10 names, taken on #2293 in the comment of 2026-11-22T13:54:10Z, carried in here as her S3 requires. The second was taken before the build, from the box as it stood; it fixed the latency corpus's size and is the stock D4 and D8 cite.

### What the signature reads with, and the renewal

She signs at her scoped re-check of the PR's final head, read with ADR 0190 as delivered and amended, and with the eighth addendum to DPIA #456 §8-B as Klas approved its text. The delivered properties are D5's M5 (a)–(g), her M1–M4 and the options' contract, with their pins, and the readings under D10.

**Her signatures, and their renewal.** Her signature of 2026-11-22 (#2296, head `1e10b6f48`) lapses by its own words, "with any D10 trigger that fires after it, 1–24 included", because triggers 22, 20 and 21 fire after it, and with it the signatures it renewed: 2026-11-21 (#2286), 2026-11-20 (#2268), 2026-10-25 (#2239), 2026-10-24 (#2210), 2026-10-18 (#2180, #2168), 2026-10-12 and 2026-10-17 (#2160) and 2026-10-19 (#2189). Read with D10's scope rule, nothing outside the junior list's selection and public filters is withdrawn. She renews them at the final head on her Q7's conditions:
- **R1–R5:** byte-unchanged. That includes the catalogue and the sitemap, since `/lediga-jobb` is PR 3, and `content-legal.json` (sv, en) and its signed-copy test.
- **R6:** `proxy.ts` is byte-unchanged. The hand-over and route modules carry the stated delta of D5's M4. No other route's answer and no `strictCookieBounce` decision changes.
- **R7:** the declared deltas below.
- Also byte-unchanged: `robots.ts` and `marketing-sitemap.ts`; the rules file, the sweep and the queue; `JuniorMembership`, `JobAdPublication`, `PublicListFloor` and `junior-list-floor-count.sql`; and the hero count's SQL, for which the pin below stands (if it differs, the hero bucket comes back to her).
- `git diff -U0` removes no assertion line beyond the declared ones.

**The declared deltas, as `git diff -U0` from the branch's base shows them on 2026-12-07 at head `777351484`, the last commit before the records (77 files, +4537/−931 over 14 commits; regenerate with `git diff --shortstat 784234ada..777351484`); she reads the list again at the final head.** The records of this amendment's own edit are not in that count.
- **Byte-unchanged, measured by `git diff --quiet` on 2026-12-07:** `public-job-ad-catalogue.tsx`, `marketing-sitemap.ts`, `robots.ts`, `proxy.ts`, `content-legal.json` (sv, en), `job-posting-json-ld.ts`, `public-job-ad-related.ts`, the rules file with `JuniorRuleSet.cs` and its loader, `ClassifyJuniorJobAdsJob.cs`, `ListJuniorJobAdsQueryHandler.cs`, `JuniorMembership.cs`, `JobAdPublication.cs`, `PublicListFloor.cs` and `junior-list-floor-count.sql`. `content-legal-signed-copy.test.ts` is not in the diff. The route's policy `public-job-ad-junior-it` and its tests are byte-unchanged: `RateLimitingOptionsTests` gains one test and loses no line. `proxy.test.ts` is one line, `/junior?page=0` becoming `/junior?sida=0`.
- **R7, the junior list's backend:**
  - `IJuniorItJobAdQuery` and `JuniorItJobAdQuery`, folded in place under their names: `CountByMunicipalityAsync(now, filter)`, `ReadPageAsync(now, filter, sort, skip, take)` and the new `CountOptionsAsync(now, filter)`, with `MeetsFloorAsync(now)` unchanged. Both consumers move with it, `GetPublicJuniorItJobAdsQueryHandler` and `GetJuniorItJobAdCountQueryHandler`, the second passing `PublicJobAdFilter.None`. The hero count's statement is pinned equal to PR 1's by `TheDefaultView_AndTheHeroCount_SendPrOnesStatements`; the total and page statements of a view with an axis change shape, which is a declared delta (`dotnet-architect`'s Viktigt 5, local), covered by the r2 reading in ADR 0190's amendment.
  - The shared filter: `JobAdSearchComposition` (the gate core behind `ApplyFilter`, the new `ApplyListedFilter`, and `ExcludeDimension` moved in verbatim), `JobAdSearchQuery` (`ExcludeDimension` moved out; `/jobb`'s facet grouping is not in the move), and docblocks in `JobAdFilterCriteria` and `JobAdSearchTextResolver`.
  - `PublicJobAdFilter`, `PublicJuniorItVocabulary`, the query, the validator, `PublicJuniorItJobAdDto`, `PublicJuniorItJobAdsPage` (a third arm, `NoSuchValue`) and `PublicJuniorItJobAdLimits` (`MaxMunicipalityLength` removed; the grammar `^[A-Za-z0-9_-]{1,32}\z` is the validator's, per axis); the endpoint's parameters, with `NoSuchValue` answered 404 on the same route and bucket.
  - `RateLimitingOptions` and `RateLimitingExtensions`: the bulkhead member and its partition; `PublicJobAdJuniorIt`'s numbers are untouched.
  - The tests the changes above need, and `JobAdLifecycleReadRegistry`: the rows of `CountByMunicipalityAsync`, `ReadPageAsync` and `MeetsFloorAsync` reworded, and the `CountOptionsAsync` entry added.
- **R7, the web:**
  - `junior-it-params.ts`, rewritten around the new contract module `job-ad-url-contract.ts`, which `search-params.ts` imports and re-exports (`/jobb`'s names and its string pins are unchanged); `app/(public-job)/junior/page.tsx`; `public-junior-it-list.tsx` and the new `public-junior-it-filters.tsx`; the reader `public-junior-it-job-ads.ts` and its schema in `lib/dto`; `junior-it-handover.ts` and `junior-it-signed-in-route.ts`; the new `junior-it-edge-log-verdicts.ts` and the bounce's verdict module.
  - The copy: `publicjob.json` `junior.filters.*` replaces the old form keys, with `emptyFiltered` added and `countInPlace` and `emptyPlace` removed, and `jobads.json` gains the `dimensions` namespace, which `/jobb`'s `jobb-chip-panel.tsx`, `jobb-hero-filters.tsx` and `jobb-klass2-panel.tsx` now read for identical words. `metaTitle`, `metaDescription`, `title` and `lede` of the junior list are unchanged.
  - `globals.css`, the filter form's styles; the stub and the smoke, which also asserts that the form's one button sits in `<noscript>`.
  - Klas's K7 (ADR 0190, D6 row 16): the new client island `public-junior-it-filter-form.tsx`, which applies a choice by `router.push(juniorItHref(…), { scroll: false })` with the same keys the GET form submits; `public-junior-it-filters.tsx` renders the button inside `<noscript>`; `public-junior-it-list.tsx` puts the filters at one place in both states that carry them. `public-catalogue-page-focus.tsx` and `use-focus-main-on-change.ts` take an optional scope; the catalogue passes none, so its focus behaviour is unchanged.
- **Test-only and mechanical, no assertion removed:** `JobAdBrowsePlanFixture`, `JuniorItCountLatencyMeasurement`, `JuniorClassificationHarness`, `SearchTextResolvers`, `ListJobAdsJuniorItFilterTests`; `public-job-group.test.ts` gains an import line, a `PUBLIC_SURFACE` entry and the import-walk describe, and loses no assertion. For K7: `use-focus-main-on-change.test.tsx` gains a scope on its probe and three cases; `junior-it-edge-log-inventory.test.ts` gains a navigation mock and the `status` prop; `public-junior-it-page.test.tsx` gains a partial navigation mock and three cases.
- **The assertion lines removed, each replaced by an assertion of the new property:**
  - `GetPublicJuniorItJobAdsQueryHandlerTests`: `page.Places.ShouldBeEmpty()` is `page.Options.Municipalities.ShouldBeEmpty()`; `Handle_AChosenKommun_CountsThatKommunAlone_WhileThePlacesStillOfferEveryKommun` is `Handle_PassesTheFilter_ToTheCountThePageAndTheOptions_AndNotToTheFloor`; `Handle_AKommunWithNoListedAd_IsAnEmptyFirstPage_AndHasNoSecond` is `Handle_AChosenValueWithNoAd_IsAnEmptyFirstPage_WhoseOptionIsStillOffered_AndHasNoSecond`; the `Handle_ThePlaces_*` tests are `Handle_TheOptions_*`; and the string kommun argument of `ReadPageAsync` and `CountByMunicipalityAsync` is a `PublicJobAdFilter`.
  - `JuniorItJobAdQueryReadTests`: the `Places` assertions read `Options.Municipalities`, and a kommun with no listed junior is now offered at 0; `Commands.Count.ShouldBe(3)` is 7; the pins on the third statement (`SELECT EXISTS`, `organization_number`, one `bool` column) move to the seventh, with a `GROUP BY` asserted on the second to the fifth and no `organization_number` in the first six; `TheCountAndThePage_SendTheStatementsOfTheirOwnInlineBase_SoTheSharedBaseChangesNoSql` is `TheDefaultView_AndTheHeroCount_SendPrOnesStatements`; the listed-gate test is a theory over no axis and every axis.
  - `JuniorItFloorLatencyMeasurement`: `sent.Count.ShouldBe(3, …)` is 7; the "three statements" lines are replaced; the fixed page-100 view is the maximum p95 over `CandidateViewsAsync`; the corpus line prints the field's ads of any status and the assessment rows.
  - `JuniorItJobAdCountTests`: `list.Places` is `Options.Municipalities`.
  - `PublicJuniorItJobAdsEndpointTests`: the envelope's keys `rows`, `places` and `floorHolds` are `rows`, `options` and `floorHolds`; the place keys are the option keys `conceptId`, `name` and `count`; a well-formed kommun id the taxonomy does not hold was a 200 with an empty page and is now a 404, and the 200 case is a real kommun with no listed junior, offered at 0; and an id with a hyphen, which the old grammar refused with a 400, moves from the 400 theory to the 404 theory.
  - `GetPublicJuniorItJobAdsQueryValidatorTests`: the valid-kommun cases are `Validate_NoAxisInEitherOrder_IsValid` and `Validate_AConceptIdOnEveryAxis_WithDistans_IsValid`; `Validate_AKommunThatIsNoConceptId_IsInvalid` is `Validate_AValueThatIsNoConceptId_IsInvalid_OnEveryAxis`, in which a hyphen is now valid; the length-cap tests are `Validate_AConceptIdAtTheGrammarsLengthCap_IsValid` and `Validate_ARefusedValue_IsNeverEchoedInAMessage`.
  - `PublicJuniorItJobAdDtoContractTests`: `PublicJuniorItPlaceDto` is `PublicJuniorItOptionDto`; the envelope's properties `FloorHolds`, `Places` and `Rows` are `FloorHolds`, `Options` and `Rows`; the union's arms `Available` and `NoSuchPage` gain `NoSuchValue`; the query's properties `Municipality`, `Page` and `SortBy` are `Filter`, `Page` and `SortBy`.
  - `PublicJuniorItJobAdLimitsTests`: `MaxMunicipalityLength_HoldsAJobTechConceptId` is deleted with the constant, and the grammar's length cap is pinned by `Validate_AConceptIdAtTheGrammarsLengthCap_IsValid`.
  - `PublicJuniorItJobAdsBoundaryTests`: `TheWebPlaceSchemaHasExactlyTheKeysOfTheOption` is `TheWebOptionSchemaHasExactlyTheKeysOfTheOption`, with `TheWebOptionsSchemaHasExactlyTheKeysOfTheOptions` added.
  - `public-junior-it-page.test.tsx`: the reader is called with a query object and not positionally; the places' order "API's order" is options sorted by name; the `Ort` select and "Alla orter" are a fieldset with a legend and "Välj kommun"; the count line "20 lediga jobb i Göteborg" is "20 lediga jobb"; `emptyPlace` (no form, and "Alla orter" as the link) is `emptyFiltered` (filters open, one clear link); the 404 theory on `page` is the same on `sida`, with `page` an ignored key; the pager's `page=` links are `sida=`; the metadata theories on a kommun, an order and `page` 2 cover every axis, `distans`, the deadline order and `sida` 2 at 101 rows; the duplicate spelling `{page:"1"}` is `{page:"3"}` with an empty `region` and an empty `distans`.
  - `junior-it-params.test.ts`: the enumeration of `isIndexableJuniorItView` over kommun, order and page is structural-equality tests; the three-key parse tests cover the six axes and `sida`; the refused list keeps `Göteborg` and the 33-character value, and gains the hyphen-valid case as a parse that succeeds.
  - `seo-canonical.test.ts`: the noindex theory over a kommun, an order and `page` 2 covers every axis, `distans`, the deadline order, `sida` 2 and all of them together; `toMatchObject({index:false})` is `toEqual({index:false, follow:true})`; the mock `juniorFloor` is `juniorAnswer`, and `places: []` is `options`.
  - `public-junior-it-job-ads.test.ts`: positional arguments are a query object, and `places` is `options`.
  - `junior-it-handover.test.ts`: `page=3` is `sida=3`; "writes neither address…" covers empty axes; the three-key expectation is eight keys; `page=0` and `page=2.5` are the same cases on `sida`.
  - `junior-it-signed-in-route.test.ts`: `page=2` and `page=3` are `sida=2` and `sida=3`; `/junior?page=0` is `/junior?sida=0`; a stale `page=` is left behind.
  - `strict-cookie-bounce-edge-log-inventory.test.ts`: the set `municipality`, `page` and `sortBy` is the six axes, `distans`, `sortBy` and `sida`, and `page` goes.
  - `public-job-smoke.mjs`: the `/junior?page=1&utm_source…` canonical case, the `?page=2` noindex query, the kommun-only API passthrough check, and `?page=0` and `?page=9` in the 404 loop are re-keyed to `sida` and the six axes.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-12-06, in the session's chat (AskUserQuestion). The questions are quoted as the session put them, and his answers without edits. His answer K2, on the filter form's copy, is recorded in ADR 0190's Amendment 2026-12-06, D6.

1. To the tracker flag, asked 2026-12-06T19:27:58Z:

   > Prompten för #2297 skrevs 2026-11-23 (förväntad HEAD d4fb4063b); main står nu på dcfc7f80a, 24 commits senare, och #2366 (chippanelen) har sedan dess ändrat search-params.ts, edge-log-verdicts.ts och Caddyfile. Trackerns aktuella "Next" är inte #2297 utan PR K (#2365:s K3 (A)-filter, mvp P1, "byggs av en ny session"), som ingen worktree verkar ha startat. #2297 är P2 utan mvp men Klas-direkt (ADR 0190 D6: "Ja, kör linjen nu"). De två delar inga filer eller hotspots (jobads vs resumes). Hur vill du göra?
   >
   > - "Kör #2297 här (Rek.)": Den här sessionen planerar och bygger #2297 mot dagens main (dcfc7f80a). PR K rör inte samma filer och kan tas av en annan session när du vill.
   > - "#2297 här + PR K parallellt": Som ovan, och jag föreslår PR K som ett eget sessionskort så att trackerns mvp-steg rör sig samtidigt.
   > - "Byt till PR K": Följ trackern: den här sessionen tar PR K (#2365, mvp P1) i stället, och #2297 väntar.

   Answered 2026-12-06T19:29:24Z: "Kör här och starta PR K parallellt direkt". It answers the order in the tracker.
2. To K3, asked 2026-12-06T20:49:43Z, on the re-take:

   > K3, #2297: tar du om ADR 0166:s slutsats för juniorlistan med security-auditors formulering för trigger 22, 20 och 21, så som avsnitt K3 i filen jag just skickade lyder? Hennes signatur från 2026-11-22 faller när triggern utlöses, och hon förnyar den vid PR:ens slutliga head.
   >
   > - "Ja, jag tar om slutsatsen": Formuleringen går ordagrant in i ADR 0166:s Amendment för #2297.
   > - "Nej": PR 2 kan inte mergas som den är planerad, och vi stannar och tar fram ett nytt upplägg.

   Answered 2026-12-06T20:50:27Z: "Ja, jag tar om slutsatsen". Section K3 of the file, `docs/research/2026-12-06-2297-k3-k4-draft.md` (local), is D10's quoted wording above.
3. To K4, asked 2026-12-06T20:49:43Z, on the DPIA:

   > K4, #2297: godkänner du som personuppgiftsansvarig texten till det åttonde tillägget till DPIA #456 §8-B, så som avsnitt K4 i filen lyder? Ditt svar skrivs ordagrant in på godkännanderaden. Ändras någon av designpunkterna före merge går texten tillbaka till dig.
   >
   > - "Ja, jag godkänner texten": Tillägget läggs in i DPIA:n och registret rättas. Godkännandet är ett av villkoren för merge.
   > - "Nej, ändra texten": Skriv vad som ska ändras.

   Answered 2026-12-06T20:50:27Z: "Ja, jag godkänner texten". The eighth addendum's approval line carries it in his own words.

**Signature:** `security-auditor`, 2026-12-07, on her scoped re-check of PR [#2393](https://github.com/klasolsson81/jobbliggaren/pull/2393) at head `bebfae0f3` against `784234ada` (`origin/main`), with `ci` still running at that head, which must finish green there: signs this amendment — D1–D11 as re-taken for the junior list's public filters; D10's triggers 22, 20 and 21 in her wording, as Klas's K3 took it; the readings for triggers 1–24 and for the Amendment 2026-10-11 recorded under D10; D5's M5 (a)–(g), with (d) confirmed as worded, her M1–M4, the national floor, the 404 before any ad is read and the registered option statements, each with its pins as D5 names them; the residuals D4 names as *Left*, as residuals; and D11's merge-day reading of 2026-12-07 at 07:15:14–07:16:02 UTC (release sequence 1732, source `784234ada`, `--status` consistent before (07:15:14Z) and after (07:16:02Z); S2-P3 at query blob `ea21c16`, the current one: listed 39 304, shaped 648 (description 154, application link 518 stored and 518 decoded), validated 0 in every field and in both readings of the link, link host other than Arbetsförmedlingen 0; the junior set in the form of the Amendment 2026-11-21 item 6, at rules version `1.1.0+2a7891ba`: 12 groups, 2 452 listed Data/IT ads, without an assessment 0, stale 0 by version and 0 by fingerprint, decisions 0, listed juniors 101, of them personnummer-shaped 0, without an organisation number 0 and not ten characters 0; 28 kommuner with a listed junior, 16 of them with one, and 3 listed juniors without a kommun; 16 län, 4 of them with one; distans 2; assessments of erased ads 0, erased ads with an input fingerprint 0, `job_ads` erased, all time, 0; the floor by `junior-list-floor-count.sql` at blob `520b458`: N 101, E 57, `s_ok` true, floor holds true, kommuner meeting the floor 0; ADR 0064's r4: 2 452 listed in the field, 13 791 of any status, 4 488 assessment rows and 101 listed juniors, each below the r2 corpus's 14 882, 20 664, 20 664 and 3 845; the list's own anonymous default view at 07:15:52Z: 101, equal to N, and `index, follow`, equal to the floor's outcome; the running Caddy filter's deletes of `occupationGroup`, `occupationName`, `parkedOccupationGroup` and `parkedOccupationName` at lines 138–143 of the container's `/etc/caddy/Caddyfile`; no event under triggers 3 and 4 known on 2026-12-07) — read with ADR 0190 as delivered and amended 2026-12-06, and with the eighth addendum to DPIA #456 §8-B as Klas approved its text on 2026-12-06 (local), none of whose design points — the place model, the copy, the 404, the hand-over — the delta after his approval changes, so his K4 stands without a second question. At that head only the default view — every answer whose validated parse has no value on any of the six axes, no `distans`, newest first and `sida` 1 — is `index, follow`, and only while that request's read answers `floorHolds: true`, by structural equality with one default constant; every other answer is `noindex, follow` and names no canonical; the floor is computed over the list's own unfiltered base, never over a view; the wire is exactly `rows`, `options` and `floorHolds`, the row's seven members unchanged, every option exactly `conceptId`, `name` and `count` on the five axes, beside the remote count, none keyed by employer; a value the list does not offer is a 404 before any ad is read and reaches no log line; the hand-over to the signed-in `/jobb` carries the six axes, `sortBy` and `junior=on` from the validated parse only; the form is one GET form whose one button sits in `<noscript>`, and with JavaScript its client island — `public-junior-it-filter-form.tsx` with `public-junior-it-filter-select.tsx` and `public-junior-it-filter-check.tsx`, all three on `PUBLIC_SURFACE` — reads, stores and logs nothing and navigates only to `juniorItHref` of `parseJuniorItParams`'s parse, page 1, by `router.push`, or by `router.replace` for the same control's next choice once its pushed view has landed, a keyboard change on a closed select resting `SETTLE_MS`, 400 ms, so that a run of them navigates once, to its last value, and one settled choice costs at most one call to the route; the status region sits in the one `data-nosnippet` block with the form, the count line, the rows and the pager, and is empty on a fresh load; `public-job-ad-junior-it` stays 60 per 60 s per relayed client address, its numbers and tests byte-unchanged, beside a route bulkhead of 8 calls in flight with no queue, which refuses at once on the asynchronous acquire too; Half 1 of that bucket's docblock no longer carries "the filters are a plain GET form", and reads true; the locale action is pinned to `httpOnly`, `secure`, `sameSite: "lax"` and its `isLocale` return before `cookies()`; no migration, package, `deploy/` diff, recipient, transfer or personal-data field is added, nothing is stored for a view, an option or a count, and nothing is pushed. It renews, for the page, sitemap, catalogue, related-section, application-link and Search Console scope and for the junior list, her signature of 2026-11-22 (#2296, head `1e10b6f48`), its properties as signed there except where this amendment re-takes them (the default view, the envelope, the options, the six axes, `sida`, the bulkhead and the form), and through it her signatures of 2026-11-21 (#2286), 2026-11-20 (#2268), 2026-10-25 (#2239), 2026-10-24 (#2210), 2026-10-18 (#2180, #2168), 2026-10-12 and 2026-10-17 (#2160) and 2026-10-19 (#2189). R1–R7 hold at that head against `784234ada`: every file the amendment lists as byte-unchanged, `deploy/` and `PublicJuniorItJobAdsRateLimitWiringTests` are byte-unchanged; `RateLimitingOptionsTests` is +14/−0 and `proxy.test.ts` one line; the declared deltas are the amendment's, read at `777351484`, plus the fix delta `1cdcf9587..bebfae0f3` — the island's two new files and its rest, its history bookkeeping, `PUBLIC_SURFACE`'s three entries and the locale action's four pins, the docblock deletion above, the "applies without a button" wording in ADRs 0186 and 0190, D11's merge-day column and the runbook's two rows, and the tests the session declared (the status test's assertions taken after `ANNOUNCE_GAP_MS`, `FullTime` 17 with the stub's rows, the bulkhead test made async with one asynchronous refusal added, `PublicCriteria` built by `ToJuniorItCriteria`, an assessment row asserted after the sweep, and the scans assertion on the fixed "no axis" view); and `git diff -U0` removes no assertion line beyond the declared ones, the files that lose one being the same 17 the amendment names. It does not cover the Amendment 2026-10-11 (Art. 9), which she has not signed and which remains the controller's override; her Art. 9 Blocker keeps its grade. It lapses with any D10 trigger that fires after it, 1–24 included, and with any change to this amendment's text, to the properties above, to the eighth addendum or to the rules file. D11's anonymous read is taken again after the deploy, beside the floor at the same minute, with one filtered view: `index` on the default view while the floor reads false, or on any filtered view, is trigger 20, and this signature then lapses by its own words; appended to D11's table and the runbook under its own rule, that reading does not otherwise reopen it. A merge after 2026-12-07 UTC needs D11 taken again under its own rule, the floor and r4 included, which does not reopen it unless a count is above 0 where D11 requires 0 (a validated one is trigger 2) or in the three organisation-number fields, or an r4 total is above the corpus's, each of which comes back to her before the merge. A pure base merge onto `bebfae0f3` does not reopen it. Nor does the edit that writes this line, changes this amendment's heading from "awaiting `security-auditor`'s signature" to "signed by `security-auditor` 2026-12-07", replaces its closing status with "This amendment is **Accepted**: approved by Klas 2026-12-06, and signed by `security-auditor` 2026-12-07.", and changes ADR 0166's README row and ADR 0190's README row from awaiting her signature to signed by her 2026-12-07.

ADR 0166 remains **Accepted** for D1–D11 for the page, and for the sitemap, the catalogue, the related section, the application link and the junior list by their amendments. This amendment is **Accepted**: approved by Klas 2026-12-06, and signed by `security-auditor` 2026-12-07.

## Amendment 2026-12-23 (#2394, ADR 0190 D1 item 4) — the D10 re-take for the catalogue's public filters: trigger 12

D1–D11 and the earlier amendments stand and nothing above is rewritten. `/lediga-jobb` takes the six filters `/junior` has: kommun, län, distans, yrkesgrupp, anställningsform and omfattning, one value each. Trigger 12 names "a filter, sort, search or place parameter on the catalogue", so it fires and the conclusion is withdrawn for the catalogue until it is taken again here. The job page, the sitemap, the related section, the application link and the junior list keep theirs. Sentences marked **[K]** are controller decisions, which Klas approved in the sign-off below.

**What does not change.** The row keeps its six members. Its content is read live through `JobAdPublication.IsListed`. Membership, order and count still come from the listed-ad snapshot within its bound, and so do the new option counts. There is no free text (K3), no sort, and no filter, option or count by employer.

**D4, the weights.**
- **W1: unchanged.** The filters carry no free text and add no value to the row.
- **W2: unchanged in kind.** A filtered view can be narrow, so an employer's name can be one of few rows. Every such name is already on its own indexed job page and in the catalogue. Every filtered view is `noindex, follow` with no canonical, and its rows sit in the `data-nosnippet` block. For that reason `security-auditor` asks for no floor (her information of 2026-11-22).
- **W4: unchanged.** Title, description and preview carry no chosen value, no row and no count.
- **W5: unchanged in kind.** A narrow view shows a drop when an ad leaves, and does not tell an ended ad from an erased one. An erased ad is absent from its page at once. A count can hold it until the snapshot's next read, at most 15 minutes, as the catalogue's count does today.

**What a visitor's choice reveals.** Four occupation groups are religious offices, so a chosen group can say something about the person who chose it (#2294). The edge deletes `occupationGroup` and every request header from its log lines, the API writes no chosen value to a log, and the page sets no cookie and saves no search. Pinned by `public-catalogue-edge-log-inventory.test.ts`, `CaddyfileTokenScrubbingPinTests` and `PublicJobAdCatalogueEndpointTests.A_chosen_value_reaches_no_log_record_and_no_body`. The four groups are therefore offered. This replaces, for the catalogue, the condition in ADR 0190 D1 item 3 that an occupation filter leaves out the four `ReligiousOccupationGroups` (`security-auditor`, 2026-11-22). That condition guarded the visitor's choice, and the choice is now neither logged nor stored. The ads themselves describe an office and not a person's faith.

**Three groups are not offered as a filter [K].** The Amendment 2026-10-11 records that ads for Personliga assistenter, Elevassistenter and Behandlingsassistenter och socialpedagoger m.fl. can describe the person who is to be helped, health included. Klas decided there that no group is excluded from publication, and that stands: the ads are in the list, on their own pages and in every other filter. A list of one such group in one kommun is a new thing, because it gathers those ads for anyone who asks. The catalogue therefore offers no filter for the three, and an address that names one is a 404 (`OccupationGroupsWithoutPublicFilter`, held against the taxonomy by `OccupationGroupsWithoutPublicFilterArtefactTests`). The cost is that a visitor who looks for these jobs cannot filter on the group without an account. The finding of 2026-10-11, its grade and its triggers are untouched.

**D5, the safeguards,** as ADR 0190 D1 item 3 (a)–(g) asks, each with its pin:
- (a) Membership is the snapshot's, which is read through `IsListed`, and the in-memory filter admits exactly what `ApplyListedFilter` admits: `CatalogueFilterParityTests`.
- (b) Public types of its own: `PublicJobAdOptionDto` is a concept id, a name and a count. `PublicJobAdCatalogueBoundaryTests` holds the web's strict schemas equal to them.
- (c) The route and its budget are unchanged: anonymous, `public-job-ad-catalogue`, 60 per 60 s per address. A filtered request costs the database what an unfiltered one does, so no bulkhead is added.
- (d), (e) No recent-search capture, no session, no cookie, no Server Action but the language switcher's: `PublicJobAdFilterGuardTests`, `public-job-group.test.ts`.
- (f) Counts come from the list's own membership and never by employer: the parity test, and `PublicJobAdFilterGuardTests.ThePublicReads_NeverNameTheSignedInSearch`.
- (g) Every query key has an edge-log verdict, `filter` included.
- `noindex` by construction: `isIndexableCatalogueView` is equality with the whole list, pinned by `public-catalogue-url.test.ts`, `public-catalogue-page.test.tsx` and the HTTP smoke.

**D7: no change** to the notice or the policy: neither describes how the list can be narrowed.

**D8: a ninth addendum to DPIA #456 §8-B,** and not a new full DPIA. The eighth names a yrkesgrupp filter without the field limit as what reopens its Art. 9 row, and this is that filter. The row is read again with the three groups withheld. R-842-9 stays Med × Med and R-842-10 Low × Med. No prior consultation with IMY is owed.

**D11: not taken again.** The filters publish no ad, name or text that the catalogue does not already list.

**D10. Trigger 12 is replaced by:** *Catalogue membership, order, count or an option's count from anything other than the listed-ad snapshot that serves the sitemap, within its bound. Also any of these: a sort, a search, or a filter on the catalogue beyond kommun, län, distans, yrkesgrupp, anställningsform and omfattning with one value each; an option, a count or a filter by employer; a filter or an option for Personliga assistenter, Elevassistenter or Behandlingsassistenter och socialpedagoger m.fl., or a group taken out of `OccupationGroupsWithoutPublicFilter`; a view with a chosen filter or `filter=on` that is not `noindex`, has a canonical or is in the sitemap; a chosen value in the page's title, meta, OpenGraph or Twitter tags, or in a log, a store or an analytics event. A place or an occupation as a path is a new public page, which is trigger 1.* Triggers 1, 10 and 11 were read and do not fire: no new page, no new row member, and content still read live.

**The stock, counts only** (the box, 2026-12-23, 15:32 UTC): 47 086 listed ads; 710 distans; 858 name no kommun; 290 kommuner and 394 occupation groups have at least one ad.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-12-23. Asked whether he approves the look of the page, that the three occupation groups cannot be filtered on, and the texts of this amendment and of the ninth DPIA addendum, so that the filters go to production, he answered: "Ja, jag godkänner".

**Signature:** `security-auditor`, 2026-12-23, on PR [#2511](https://github.com/klasolsson81/jobbliggaren/pull/2511) at `7f2819c2a` plus the text changes and test pins in her report: signs this amendment for the catalogue's six filters with the three groups withheld, read with the ninth addendum to DPIA #456 §8-B, and renews her earlier signatures for the scopes this change leaves alone. It does not cover the Amendment 2026-10-11 (Art. 9), which remains the controller's decision; that finding keeps its grade. It lapses with any D10 trigger that fires after it.

Her conditions for the signature were the text changes in this amendment, Klas's yes, the ninth addendum in place, and tests for all three groups with `ci` green. All were met on 2026-12-23, with `ci` green at `643f1f48d`.

ADR 0166 remains **Accepted**. This amendment is **Accepted**: approved by Klas and signed by `security-auditor` 2026-12-23.

## Amendment 2026-12-23 (#2513) — the D10 re-take for the catalogue's last application day and its second order: triggers 10 and 12

D1–D11 and the earlier amendments stand and nothing above is rewritten. Each row of `/lediga-jobb` shows the ad's last application day, and the list can be ordered by it, as `/junior`'s can. Trigger 10 names "a catalogue row member outside the six" and trigger 12 "a sort", so both fire, and the conclusion is withdrawn for the catalogue until it is taken again here. The job page, the sitemap, the related section, the application link and the junior list keep theirs.

**What changes.**
- The row has a seventh member, `expiresAt`: the day the source stops publishing the ad, which the page labels "Sista ansökningsdag". It is the same type as `/junior`'s row. The job page already shows the value, and so does `/junior` for its ads.
- There are two orders: newest first, which stays the default, and earliest last application day first, with ads that have none last.
- The listed-ad snapshot in memory also holds each ad's last publication day, because the second order is taken from it. Nothing new is stored.
- An ad whose last day has passed since the snapshot's read is left out of the list, the count and the options' counts at once. Before, a count could hold it until the next read.

**What does not change.** No free text, no employer key, no filter, option, count or order by employer, and the three groups in `OccupationGroupsWithoutPublicFilter` stay out. The row's content is read live through `JobAdPublication.IsListed`. The related section's row keeps its six members.

**D4, the weights.**
- **W1: unchanged.** A date is not free text.
- **W2: unchanged.** The order puts no employer forward: it reads one date and nothing about who advertises. Every view in the second order is `noindex, follow` with no canonical, and the rows stay in the `data-nosnippet` block.
- **W4: unchanged.** Title, description and preview carry no row, no date, no count and no chosen order.
- **W5: unchanged in kind, and cheaper.** What the change adds:
  1. The last day of every listed ad can be read in one walk of the catalogue. Before, it took one job-page read per ad, except for the ads on `/junior`. A reader who saw an ad and later misses it can tell that it left before its last day, and a saved copy of the list allows the same comparison later.
  2. Ads that reached their last day no longer leave a gap on a page. A page with fewer rows than its count calls for therefore means that an ad left early, for whatever reason, since the snapshot's read.

  What does not change: an early departure alone is not the signal, because employers also end ads early (the Amendment 2026-11-19). Nothing on the site says which cause it was, and an ended and an erased ad give the identical 410. Only a drop that is early relative to Arbetsförmedlingen carries the signal. An erased ad is absent from its page at once, and a count can hold it for at most 15 minutes. Leaving the ended ads in would empty the first pages of the second order every night and would not remove the inference. Erasures to 2026-12-07: 0. R-842-9 stays Med × Med. *Left:* the inference.

**What a visitor's choice reveals.** An order says nothing about the person who chose it. The edge keeps `sortBy` in its log lines with the verdict it has for `/jobb` and `/junior`, pinned by `public-catalogue-edge-log-inventory.test.ts`.

**D5, the safeguards,** each with its pin:
- The row's members: `PublicJobAdListRowDtoContractTests`, the wire test in `PublicJobAdCatalogueEndpointTests`, and `PublicJobAdCatalogueBoundaryTests`, which holds the web's strict schema equal to the type. The related section's six: `PublicJobAdSummaryDtoContractTests` and `PublicJobAdRelatedBoundaryTests`.
- Order, membership and counts from the snapshot, equal to the shared composition in both orders, also after ads have ended: `CatalogueFilterParityTests`.
- No other order: `PublicJobAdListOrders`, read by the validators of both lists.
- `noindex` by construction: `isIndexableCatalogueView` is equality with the whole list in its default order, pinned by `public-catalogue-url.test.ts`, `public-catalogue-page.test.tsx` and the HTTP smoke.

**D7: no change** to the notice or the policy: neither names the row's values or the list's order.

**D8: a tenth addendum to DPIA #456 §8-B,** and not a new full DPIA. The third addendum says that the catalogue carries no deadline and no sort, and the ninth that the row keeps its six values. Neither is true from the merge. R-842-9 stays Med × Med and R-842-10 Low × Med. No prior consultation with IMY is owed.

**D11: not taken again.** The change publishes no ad, name or text that the catalogue does not already list.

**D10. In trigger 10,** "outside the six" is replaced by *outside the seven of `PublicJobAdListRowDto` (`id`, `title`, `companyName`, `municipalityName`, `regionName`, `publishedAt`, `expiresAt`)*. The rest of trigger 10 stands. Trigger 15 keeps the related row's six.

**D10. Trigger 12 is replaced by:** *Catalogue membership, order, count or an option's count from anything other than the listed-ad snapshot that serves the sitemap, within its bound, less the ads whose last publication day in that snapshot has passed at the request. Also any of these: an order other than newest first and earliest last application day first; a search; a filter on the catalogue beyond kommun, län, distans, yrkesgrupp, anställningsform and omfattning with one value each; an option, a count, a filter or an order by employer; a filter or an option for Personliga assistenter, Elevassistenter or Behandlingsassistenter och socialpedagoger m.fl., or a group taken out of `OccupationGroupsWithoutPublicFilter`; a view with a chosen filter, `filter=on` or an order other than newest first that is not `noindex`, has a canonical or is in the sitemap; a chosen value or order in the page's title, meta, OpenGraph or Twitter tags, in a store, in an analytics event or in a log, except a key that the edge keeps in its log lines under the verdict recorded for it on 2026-12-23. A place or an occupation as a path is a new public page, which is trigger 1.* The exception for the edge log states what #2394 already accepted, and widens nothing.

Triggers 1, 8, 9, 11, 15, 21 and 22 were read and do not fire: no new page; the sitemap still gets ids only, from the same snapshot; content is still read live; the related row keeps its six members and the junior row its seven; and the junior list's read is unchanged.

**Sign-off**

**Controller approval:** Klas Olsson, 2026-12-23. Asked whether he approves the look of the page, its two changed texts, this amendment and the tenth DPIA addendum, so that the change goes to production, he answered: "Ja, jag godkänner".

**Signature:** `security-auditor`, 2026-12-23, on PR [#2515](https://github.com/klasolsson81/jobbliggaren/pull/2515) at `c46a492ed` plus the text changes in her report: signs this amendment for the catalogue's seven-member row and its two orders, with D10 triggers 10 and 12 as worded here, read with the tenth addendum to DPIA #456 §8-B. Her signature of the same day for #2394 lapsed by its own words when these triggers fired. She renews it for the six filters with the three groups withheld, and renews her earlier signatures for the scopes this change leaves alone. It does not cover the Amendment 2026-10-11 (Art. 9), which remains the controller's decision; that finding keeps its grade. It lapses with any D10 trigger that fires after it.

Her conditions were the text changes in this amendment, the tenth addendum in place, Klas's yes, and `ci` green at the final head. The first three were met on 2026-12-23, with `ci` green at `928b0be0e`; the merge itself waits for `ci` on the commit that adds this sign-off.

ADR 0166 remains **Accepted**. This amendment is **Accepted**: approved by Klas and signed by `security-auditor` 2026-12-23.
