# ADR 0216 — A Branschbevakning stores only the companies that have an active ad, recomputed every hour, and the nightly scan reads no further than that set reaches

**Date:** 2026-12-27
**Status:** Accepted
**Deciders:** Klas Olsson (2026-12-27, #2643: the approach, and that a company's first ad may take up to an hour to show) · the
session on #2643 (the rest)
**Amends:** ADR 0139 (what a member is, and the daily cadence) · ADR 0175 D2 and D6 (how far the nightly scan reads and records)
**Related:** ADR 0045 (300 ms for a read) · ADR 0120 (a refusal is said, never a cut number) · #1706 (the limit's protocol)

ADR 0139 is not in this repository.

## Context

A Branschbevakning is a choice of industries and municipalities. The Worker works out which companies in the register match and
stores them, and every number the user sees is read from that stored set. A choice that matches more than 2 500 companies
(`CompanyWatchCriterionMember.MaxPerCriterion`) is refused: it stores nothing and shows no number.

After the register's first full sync in production (#2403), 4 of the 7 saved watches were refused. The refusal asks the user to
choose fewer industries or municipalities, and that often cannot help: one industry code in Stockholm alone matches up to
24 533 companies.

The limit counted the wrong thing. The register holds 786 185 active companies, and 7 107 of them had an active ad on
2026-12-27. Every number a watch shows is a number of active ads, so a company without one adds nothing to any answer, but it
counted against the limit.

| Choice, 2026-12-27 | Largest, all companies | Largest, companies with an active ad |
|---|---:|---:|
| One industry code, one municipality | 24 533 | 155 |
| One division, the whole country | not measured | 788 |
| One section, the whole country | not measured | 1 349 |
| Every industry, one municipality | not measured | 1 612 |
| Every industry, the whole country | 786 185 | about 7 100 |

## Decision

### 1. A member is a matching company with an active ad

The candidate query asks the register as before, and adds that the company has at least one ad with status Active. The limit
stays at 2 500 and now counts those companies. The breadth gate, the personnummer filter and the size refusal are unchanged. The
preview in the form and the list of companies still count every company that matches: they are about companies, not ads.

### 2. The set is recomputed every hour

The set now depends on the ads, which change all day. The full recompute goes from once a day to every hour, at minute 40. A new or
edited watch is still picked up within a minute by the sweep.

A company whose first active ad arrives between two runs is missing from the watch's numbers until the next one, at most an hour.
A company that is already in the set shows its new ads at once, because the ads are read live.

`MaxReadAgeHours` stays at 72. It is for a watch the job cannot process, not for a missed run.

### 3. The nightly scan reads no further than the set reaches

The scan records how far it has read and never looks back. If it read past the last recompute, it would report a first-time
advertiser's ad as absent and never look again. So:

- The read ends at the earliest of the scan's own end and two minutes (`IngestSettleWindow`) before the set was computed.
- The answer says how far it is complete, and the scan records that instant instead of its own.
- A later ad is read the next night. If no recompute has run since the last scan, nothing is recorded and nothing is lost.

Minute 40 puts a run at 22:40, before the scan at 22:55 Swedish time. The two crons are one decision.

### 4. An index on the ads' employer and status, in the same release

`job_ads` gets `ix_job_ads_organization_number_status`. Most ads of a company that advertises are archived, about 184 000 against
45 000 active ones, and without the index each of them is read from the table to be thrown away. The list of an ordinary user
with 20 watches then uses most of the 300 ms of ADR 0045, and is estimated at close to all of it on the server. A lower limit
does not help: the cost comes from the archive, which grows, and not from the limit.

- **`status` is a key and not a `WHERE`.** #821 bans a predicate on the ad's lifecycle, which can drift from the query and make
  the index unusable. A key cannot.
- **The employer comes first.** The other order is as fast, but it begins like `ix_job_ads_status_published_at_id`, which serves
  the ordinary job search, and would give the planner a new choice there.
- `ix_job_ads_organization_number` stays. Dropping it is a change of its own.

### 5. The limit is derived again and stays

`docs/reviews/2026-12-27-2643-bound-rederivation.md` has the measurement, by the protocol of #1706 and with the index in place.
`SweepBatchSize` goes from 50 to 25, because the widest choice the form can build now takes about a second to work out.

The largest storage per user (20 watches of 2 500 companies) follows from the limit and does not change. The rate limit
`CompanyWatchCriteriaList` was priced again. The dearest list is still the one with the most graded ads, it costs more than the
rate was set for, and the index does not help it. `security-auditor` kept 5 requests at once and 3 a minute: a lower rate would
stop ordinary page loads, and no account is near that list. The grounds are in the comment on the setting.

## Rejected

- **A higher limit.** 5 000 would still refuse 6 single codes and 18 divisions in one municipality, and #1706 measured 3 000 and
  4 000 over the time budget.
- **Releasing without the index**, and adding it later. The list would have little or no margin on the server in between, and the
  widest one would take about 3,5 seconds.
- **Companies with any ad, archived ones too.** No first-time advertiser would be missed, but the archive only grows, and one
  division in the whole country is already at 2 362.
- **No stored companies at all**, with the ads matched against the register in each request. It needs a new read path, a dropped
  table and a new security review, and gives the user nothing more.
- **Reading the advertisers once per run and passing them to each watch's query.** Faster for the widest choices (67 ms against
  1,2 s), but it sends thousands of organisation numbers, some of them possibly personnummer, as parameters. The simple form is
  enough for today's number of watches.

## Personal data

No new kind of data is stored, for the same purpose and no longer than before. A watch that was already answered stores fewer
companies. A watch that was refused stored nothing, and now stores its companies and its nightly hits. No organisation number
leaves the port. The largest number of member rows Klas accepted for a user, 50 000, is unchanged.

## Consequences

- Of the choices measured, only every industry in the whole country is refused.
- A company with its first active ad shows within an hour instead of within about ten minutes.
- If the recompute stands still, the nightly scan waits instead of skipping. A catch-up is still capped at seven days (ADR 0175 D6).
- The recompute's cost grows with the number of watches, times 0,1 to 1,2 seconds each. When the logged `DurationSeconds` of a full
  run passes 30 s, which is how long the minute sweep waits for it, take up the last rejected alternative again.

## What would change this

- Another reader of the stored companies that is not about active ads.
- More than 2 500 companies with an active ad in a choice that users make.
- A change to the limit, to the number of watches per user or to the largest graded set: measure again.
- Losing the index in section 4: the limit and the rate limit both rest on it.
