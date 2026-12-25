# ADR 0214 — The public job page quotes the ad's own requirements and merits, read by rule, given whole or left out, and never stored

**Date:** 2026-12-25
**Status:** Accepted
**Deciders:** Klas Olsson (product owner and controller; start of #2484 on 2026-12-24, and the answer in D8) ·
`security-auditor` (plan read of 2026-12-24: 0 Blocker, 0 Major, conditions V1–V7 in D8; her review of the diff is in the PR)
**Amends:** ADR 0160 (D4: the anonymous DTO grows from 16 to 17 members), by a dated amendment at the end of that file.
**Related:** [#2484](https://github.com/klasolsson81/jobbliggaren/issues/2484) · #2090 (the SEO epic) · #2483 (the monthly
reading) · #2487 (the count of similar ads, D9) · ADR 0071 (no AI in the product) · ADR 0106 (the import scrubs recruiter
contact details) · ADR 0120 (a rendered count is true or absent) · ADR 0166 (the legal basis of the page, D10's triggers) ·
ADR 0171 (the `JobPosting` block) · ADR 0182 (the related ads)

## Context

The job sitemap held about 45 500 ad pages on 2026-12-23. The text of each is the text Platsbanken shows, because that is
where it comes from. Google's spam policies name pages that reproduce a feed without a benefit of their own, and Klas's
direction for #2484 is to create real value and never text written for search engines. The issue asks which facts would
help someone decide whether to apply, computed from data we already hold, without AI, and names three candidates to test.

What the original shows was read on Platsbanken on 2026-12-24. It shows the deadline with the days left, the publication
date, and a list of qualifications where the employer filled in the structured fields. It does not pick requirements out
of the free text.

Most ads state their requirements in the free text only. In the sample under *Measurements*, 18.1 % of the ads carry a
structured `must_have` of any kind and 26.7 % a `nice_to_have`.

The reader that matching uses, `JobAdKeywordExtractor`, cannot give the page what the issue asks for. It returns
taxonomy labels, which are our words and not the ad's, and it keeps no quoted text and no position. ADR 0160 D4 also
names the extracted terms among what the anonymous DTO never carries.

## Decision

**D1. The page shows the sentences in which the ad itself says what it requires and what it calls a merit.** A section
"Krav och meriter i annonsen" sits in the card's body, above the whole ad text. It has at most two lists, "Krav" and
"Meriterande", of at most ten quotes each, in the ad's own order. An introduction says that they are quotes from the ad
text, picked automatically, and that the ad may state more requirements. The section has no count, no link, no button and
no summary of our own. With nothing to quote there is no section, and a list with no quote has no heading.

**D2. A quote is an exact piece of the description, given whole or left out.** The reader cuts at line and sentence
boundaries and drops a list marker and the white space around it. It changes nothing else. A piece shorter than 8 or
longer than 320 characters is left out, never shortened, and the same text is quoted once.

**D3. The reader is a pure, rule-based function** (`JobAdRequirementReader.Read`, in Application; no model, ADR 0071).
It reads the list under a requirement or merit heading, and outside such lists every sentence that carries a cue, such as
"krävs", "är ett krav", "meriterande" or "är ett plus". A negated cue gives nothing ("inget krav", "inget absolut krav",
"krävs inte", "du måste inte"), so a sentence that calls something a merit and no requirement is a merit only. A list
ends at a blank line, at another heading, at a line of another section, at a paragraph of prose, at a line with a contact
word or with what the import left in place of a contact detail, and after fourteen items. A list without bullets has
nothing that marks its end, so it also ends at a line that opens or ends the way the ad's running text does: the employer
speaking ("Vi …", "Stor vikt …"), a note on the selection, a welcome, an exclamation mark. A sentence that only introduces
something else is skipped.

**D4. The rules are a versioned data file**, `job-ad-requirement-rules.v1.json`, embedded in Infrastructure and loaded
once at host build. Every word list, pattern and threshold is in the file. A file the loader cannot map, a missing list,
or a pattern that does not compile fails the host start. A change to any pattern, word or threshold is a new
`ruleSetVersion` in a reviewed PR. Neither the file nor a test holds text from a real ad.

**D5. The work is bounded.** Every pattern is compiled for linear-time matching (`RegexOptions.NonBacktracking`), which
the loader enforces by refusing lookarounds and backreferences, and carries a one-second timeout as a backstop, well
under the five seconds the web waits for the read. A description longer than 30 000 characters is not read. A pattern
that runs out of time stops the reading with an exception, because half a list would present the requirements it dropped
as if they did not exist; the handler then serves the ad without quotes and logs the fault (D7). The reader's own loops
are linear in the text as well: a word is looked for back to the nearest white space of any kind, after the review found
that a tab or a no-break space made that search, and its copy, as long as the line.

**D6. The quotes are computed on every request and stored nowhere.** There is no column, no cache and no migration. A
change to the rules reaches every ad at the next request, and an erased ad (ADR 0160 D6) leaves no second copy behind.
The measured cost is under half a millisecond per ad.

**D7. One gate stands between the reader and the anonymous read** (`PublicRequirementQuotes.Read`, internal to
Application, beside `PublicApplicationLink`):

- It answers null for the three occupation groups the catalogue offers no public filter for
  (`OccupationGroupsWithoutPublicFilter`), whose ads can describe the person who is to receive the assistance, and for an
  ad with no occupation group, because nothing says that such an ad is not one of them.
- It drops a quote that is not found in the description character for character.
- It drops a quote that holds the marker the import leaves in place of a contact detail, the asterisks of a masked
  identity number, or anything the import's two recognisers find when they run again. Its neighbours stay.
- It drops a quote with a contact word, by the same rule that ends a list (`contactLine`), so a sentence outside a list
  that names whom to ask is not lifted up as a requirement. A name with no contact word beside it cannot be told from
  other words and is not caught.
- It answers null when nothing is left, never an object with two empty lists.

`GetPublicJobAdQueryHandler` asks the gate only after the second `Classify` has returned Listed, with the description of
the row it serves. A fault in reading the quotes costs the section and never the page: the handler serves the ad without
them and logs the ad's id and the kind of fault, and none of the ad's text.

**D8. The legal reading, and Klas's answer.** `security-auditor` read the plan against ADR 0166 on 2026-12-24.

- No D10 trigger fires. Every value in the section comes from the read the page already makes, as in S3 and S6a, and the
  page states nothing about a person that the description below the section does not state. ADR 0166 is not amended, no
  signature lapses, no DPIA addendum is written, and `content-legal.json` is unchanged.
- The record is this ADR and the amendment to ADR 0160.
- Her conditions, and where each is met:

| | Condition | Met by |
|---|---|---|
| V1 | Every quote is an exact piece of the description, and is read only after the second `Classify`, on the 200 | D2, D7 |
| V2 | A quote with the import's marker or a masked identity number is dropped, and the recognisers run again, gap-aware | D7 |
| V3 | An ad with no occupation group has no section | D7 |
| V4 | A list ends at a line with a contact word or the import's marker, and no quote holds either | D3, D7; the rule `contactLine` |
| V5 | Bounded work, and a failure gives no section, never an error page and never text in a log | D5, D7 |
| V6 | Nothing of the section outside the page body | D10 |
| V7 | The page does not imply that the list is complete | D1 |

- **The residual risk.** An assistance ad filed under another occupation group gets the section. The upper bound measured
  on 2026-10-11 is 246 titles with "assistent till/åt" and 136 with health words, of 41 548 listed ads. The section
  repeats sentences that stand in the same ad's text on the same page. A line that holds only a name and a role, with no
  contact word, can be quoted when it stands directly after a list without bullets; the name already stands in the ad
  text below, and the page's notice on contact persons covers it.
- **The finished change** was read by `security-auditor` on 2026-12-25: approved, with no blocker and no major finding.
  Her three minor findings are met in D5 and D7: the white-space search, the contact word in the gate, and a timeout that
  reaches the log.
- She would refuse: quotes for the three groups or for an ad without a group, a quote that is rewritten, shortened or
  joined, and quotes stored in a column or a cache or shown on another surface.
- **The question to Klas**, put together with the live look at the section (CLAUDE.md §12.1): may the job page show the
  section without the legal assessment of the page being taken again?
- **Klas's answer, 2026-12-25: yes.** The question was put to him with the recommendation and its cost (an ad in one of
  the three groups, or with no occupation group, gets no section), and with the unmerged section running on a local
  build for him to look at. He answered "Ja, merga" (yes, merge) to the release of PR #2545.

**D9. What was not built.**

- *Days left to apply, and how long the ad has been open.* The original already shows the days left, and the page already
  shows the deadline and the publication date. A computed number of days would also be wrong in every copy a search
  engine keeps.
- *How many similar ads are open, with a link to them.* It stays in #2487. It is a new read on the page that states a
  count, and ADR 0182's related section rests on having "no count and no 'see more' link", so it needs ADR 0166 taken
  again and a DPIA addendum (`security-auditor`, 2026-12-24).

**D10. Where the quotes never go.** Not into the title, the meta description, an OpenGraph or Twitter tag, the
`JobPosting` block, the share row, `PublicJobAdSummaryDto`, the catalogue, the related section, the sitemap or a log.
`job-posting-json-ld.ts` and its test are byte-unchanged. Citing the quotes there, as `qualifications` or `skills`, would
fire ADR 0166 D10 trigger 7. The signed-in job view does not show the section; that would be a decision of its own.

**D11. The wire.** `PublicJobAdDto` gains `RequirementQuotes`, on the wire
`"requirementQuotes": null | { "required": string[], "merits": string[] }`. The web schema reads it as optional, so a
web tier that is newer than the API shows no section, and a value of any other shape reads as null and never fails the
page.

## Measurements

Taken by the driving session on 2026-12-24 and 2026-12-25, on a sample of 3 576 open ads from JobTech's open search API,
at most 200 from each of 21 occupation fields. The sample is a local file and is not in the repository.

- **Coverage, with the shipped rules (1.0.0) and the C# reader, on each text after the import's two redactors:** at
  least one quote in 2 596 ads (72.6 %); a requirement in 1 477 (41.3 %); a merit in 2 239 (62.6 %); 8 975 quotes in all.
  By occupation field the share of ads with a quote runs from 31 % to 99 %.
- **Size:** two quotes in the median ad and seven at the 90th percentile; the cap of ten per list touches under one ad in
  a hundred. A quote is 63 characters at the median and 137 at the 90th percentile. The longest description is 7 744
  characters.
- **The gate:** the import's marker stands in the text of 1 541 ads and in none of their quotes. The gate dropped no
  quote in the sample.
- **Faults and time:** no exception and no timeout; 0.44 ms per ad on average on a developer laptop.
- **Precision, read by hand** on every k-th quote of the prototype's rules: of 104 requirements 100 were plain, three
  were conditional or pointed back at an earlier sentence, and one was a heading quoted as a statement, which the shipped
  rules now read as a heading. Of 101 merits 100 were plain, one was a requirement with a merit in brackets, and none was
  wrong.
- **The C# reader against the prototype:** the two differ in 2 of the 3 576 ads, both by the heading fix. The contact
  rule changed three ads, each by keeping one list item more, and removed nothing.
- **The final review's two rules, against the reader before them:** 33 quotes fewer and 3 more, in 29 ads, and the same
  2 596 ads with a section. Read by hand, 24 of the removed were lines after a list without bullets: about twenty were
  running text ("Välkommen med din ansökan!", "Stor vikt kommer att läggas vid personlig lämplighet."), and about four
  did say what the employer looks for, in the employer's own voice. Nine held a negation: three say that something is a
  merit and no requirement and are now merits, three say that something is not a requirement, and three state a
  requirement with a negation beside it. Two more openers of running text were tried and left out, because in the sample
  they ended three real lists and removed nothing wrong. The size figures above were taken before these two rules.

## What is not measured

- **Recall.** How many stated requirements the reader misses was not counted. The introduction on the page says that
  there may be more (V7).
- **The production corpus.** The numbers are from the sample, not from the stored rows.
- **Ads in English**, roughly one in twenty in the sample, mostly get no section, because the rules are Swedish.
- **The effect on search.** #2483's monthly reading measures it, first on 2027-01-20, against the rows of 2026-12-23 in
  `docs/runbooks/seo-measurement.md` §4.

## Alternatives considered

- **Show the labels `JobAdKeywordExtractor` finds.** Rejected: a label is our word for what the ad says, with no quote to
  check it against, and ADR 0160 D4 keeps the extracted terms off the anonymous read.
- **Read the quotes at import and store them.** Rejected: a migration and a backfill, a second copy of ad text to erase,
  and a rule change that reaches no stored ad until every ad is read again.
- **Read them in the web tier.** Rejected: the gate needs the import's recognisers, which live in the domain, and the
  API's answer is the one place every later reader of it would get the same quotes.
- **Show JobTech's structured `must_have` and `nice_to_have`.** Not built: fewer than one ad in five carries the first,
  and the original already shows them.
- **A model that summarises the ad.** Excluded by ADR 0071 and by the issue.

## Consequences

- A job page says something the original does not: which of the ad's sentences are its requirements and merits, before
  the reader has gone through the whole text.
- The page gets longer by the section, and the quoted sentences stand twice on it, once in the section and once in the
  ad text.
- A sentence the rules misread is shown as a requirement or a merit until the rule file is changed. The file is the one
  place to change, and each change is a version.
- Three occupation groups, and ads without a group, never get the section.
