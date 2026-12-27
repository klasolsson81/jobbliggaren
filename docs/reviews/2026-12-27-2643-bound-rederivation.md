# 2026-12-27 — #2643: the limit of a Branschbevakning derived again

Tracked on purpose (`git add -f`): ADR 0216 and four code comments cite it. It follows the protocol of
`2026-09-08-1706-bound-rederivation.md`, which stays as it is. Everything read from the server is a total. No organisation
number, name, watch or user was read out.

## Result

- **`MaxPerCriterion` stays at 2 500.** A member is now a matching company with an Active ad (ADR 0216).
- **It rests on the index `ix_job_ads_organization_number_status`.** With it, the everyday list has a p95 of 124 to 135 ms against
  the 300 ms of ADR 0045, and held in all 15 calm repeats. Five of the six disturbed ones went over. Without it the list uses
  most of the budget on a calm computer, and is estimated at close to 300 ms on the server.
- **The budget no longer binds the limit.** 3 000 also holds. The limit is still not raised, because no saved watch needs more:
  at 2 500 none of the seven is refused.
- **The dearest list costs more than the rate limit was set for.** See "The widest lists".

## The server, 2026-12-27

PostgreSQL 18.3, 4 cores, `shared_buffers` 640 MB, `work_mem` 8 MB.

| | |
|---|---:|
| Companies in the register / active | 1 197 098 / 786 185 |
| Ads / Active / Archived | 256 707 / 45 126 / 211 581 |
| Active ads with an organisation number | 44 766 |
| Companies with an Active ad | 7 107 |
| Archived ads of those companies | 184 305 |
| `job_ads` heap | 435 MB, 55 797 pages, 29 118 of them with an Active ad |
| Saved watches / refused | 7 / 4 |

Active ads per company:

| Ads | 1 | 2 | 3–4 | 5–9 | 10–19 | 20–49 | 50–99 | 100–199 | 200+ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Companies | 3 710 | 1 097 | 763 | 674 | 426 | 283 | 94 | 44 | 17 |

How many companies a choice matches:

| Choice | Largest, all companies | Largest, with an Active ad | Over 2 500 |
|---|---:|---:|---:|
| One code, one municipality | 24 533 | 155 | 0 (22 before) |
| One division, the whole country | not measured | 788 | 0 |
| One section, the whole country | not measured | 1 349 | 0 |
| Every industry, one municipality | not measured | 1 612 | 0 |
| Every industry, the whole country | 786 185 | about 7 100 | refused |

Counted with archived ads too, one division in the whole country reaches 2 362.

One code in the whole country, 702 codes: companies p50 6, p95 78; ads p50 20, p95 572. 14 codes have more than 2 000 ads
(`MaxSetSize`) and are not graded.

## The fixture

`CriterionListLatencyMeasurement`: a throwaway PostgreSQL 18.7 with the real migrations, the real handler and the server's memory
settings. 256 739 ads, 45 158 of them Active, 7 108 advertisers in the bands above, 64 185 pages, 31 200 with an Active ad. Every
organisation number is made up. The first fixture had 40 838 pages and was thrown away as too narrow.

One user has 20 criteria (`MaxPerUser`).

| Cohort | Each criterion |
|---|---|
| Everyday | 78 companies and 572 ads, the p95 of one code in the whole country |
| OldRule N | N companies and the same 572 ads: #1706's own cohort, kept as an upper estimate. A run no longer writes it |
| AtBound N | N companies, each with an Active ad: the widest set the limit admits |
| FarTail | exactly 2 000 ads, no ad in two criteria, so 40 000 ads are graded |

p95 is over 40 timed lists (20 in the comparisons and the widest lists) after five warm-ups. Repeats are interleaved, every other
one in reverse.

**The control.** Other sessions built and tested on the same computer. The early runs swung by a factor of three, with and without
the index. So a statement that only uses the processor is timed after every read, and a repeat is *disturbed* (a star below) when
the control's p95 is over 2,0 times its lowest p50 in the run. A disturbed repeat does not decide the limit. The rule was set after
the uncontrolled runs and before the controlled ones. Every run is listed at the end.

## The everyday list, with the index

p95 per repeat in ms. Budget 300.

| Only this user's criteria (regime A) | Repeats | Median | Worst calm |
|---|---|---:|---:|
| Everyday | 294,4* 131,1 136,8 143,8 136,9 129,0 135,0 | 135,0 | 143,8 |
| OldRule 1 000 | 153,0 159,6 208,9 151,9 152,2 167,3* 154,2 | 153,0 | 208,9 |
| OldRule 2 000 | 210,5* 171,2 155,5 150,9 171,8 181,0 168,8 | 168,8 | 181,0 |
| OldRule 2 500 | 174,5 297,7 232,9 205,2 215,4* 176,5 169,1 | 176,5 | 297,7 |
| OldRule 3 000 | 174,1 261,1 186,9 194,1 187,5 179,8 167,1 | 186,9 | 261,1 |

| Among 200 other criteria (regime B) | Repeats | Median | Worst calm |
|---|---|---:|---:|
| Everyday | 127,6 124,0 117,7 125,1 111,6 131,3 118,6 | 124,0 | 131,3 |
| OldRule 2 500 | 178,2 166,5 172,6 165,4 159,7 145,9 155,5 | 165,4 | 178,2 |

Regime B was run twice. In the first pass five of seven repeats were disturbed (158,1 and 186,5 in the calm ones, up to 983,2 in
the others), which is too few to read, so it was run again.

## Without the index

| | Without | With |
|---|---:|---:|
| Everyday, repeats | 236,6 228,4 219,3 | 115,8 117,2 124,2 |
| AtBound 2 500, repeats | 1 003,9* 1 139,1 821,5 | 245,0 333,4 278,7 |
| One criterion at 2 500: a page of ads (`/{id}/ads`), p95 | 79,0 | 27,4 |
| One criterion at 2 500: the count (`/{id}/ad-count`), p95 | 39,2 | 13,0 |

On a calm computer the everyday list holds without the index too, with 21 to 27 % to spare. In the uncontrolled run of 5 × 40 it
read 250,8 to 472,7.

**On the server, without the index.** The 40 ad statements of one list (count and id set, 20 times), timed in the database for 20
random sets of companies with an Active ad:

| Each set | Ads each | p50 | p95 |
|---|---:|---:|---:|
| 78 companies | 468 | 174,8 | 186,6 |
| 2 500 companies | 10 000, the count's ceiling | 3 490,6 | 3 750,1 |

That leaves out the profile, the grading and everything outside the database. An everyday list has 572 ads and not 468, so without
the index it would be close to 300 ms on the server. The wide list is more than three times dearer there than on the fixture.

**Why a lower limit does not help.** About 80 % of the rows read are Archived ads that are thrown away. The cost follows the
archive, which grows, and not the limit: the everyday list is under every candidate.

**The order of the columns.** `(status, organization_number)` and `(organization_number, status)` were as fast:

| p95 median, ms | Everyday | AtBound 2 500 |
|---|---:|---:|
| Status first (two runs) | 126,9 and 150,7 | 285,4 and 296,0 |
| Employer first (two runs, uncontrolled and controlled) | 124,9 and 117,2 | 274,5 and 278,7 |

The employer comes first, because the other order begins like `ix_job_ads_status_published_at_id`, which serves the job search.

## The widest lists, which the rate limit is priced on

With the index, p95 per repeat in ms:

| | Repeats | Uncontrolled runs, medians |
|---|---|---|
| FarTail, realistic profile | 289,0 459,9 542,4 | 290,0 and 747,2 |
| AtBound 1 000 | 204,5 491,5* 339,7 | 198,0 and 373,1 |
| AtBound 2 500 | 387,6 489,5 423,2 | 396,9 and 444,2 |
| FarTail, every occupation group, region and municipality stated | 979,4 1 078,7* 1 014,0 | 665,1 and 791,3 |

The control was at 1,1 to 1,9 in the calm repeats here, so these are high rather than low.

- `CompanyWatchCriteriaList` was set on 381,5 ms, measured on another computer. The dearest list with the index is still the graded
  one, 0,7 to 1,0 s here. Three a minute is 2 to 3 s of database time a minute, over the anchor of about 1 s. The index does not
  help the grading, which reads the ads by id. This list is not measured on the server, where it may be dearer.
- Without the index the dearest list is 20 criteria at the limit: 0,8 to 1,1 s here and about 3,5 s on the server.
- Neither state is near any account: the whole product holds 7 watches.

## The recompute

The candidate query on the server, with `EXISTS` against `job_ads`. The choices are examples made up for the measurement, not
saved watches:

| Choice | Time |
|---|---:|
| One code | 86–88 ms |
| Education and care, the whole country | 299 ms |
| Every industry, Stockholm | 783 ms |
| Every industry, the whole country (refused) | 1 227 ms |

- **`SweepBatchSize` 25.** 25 × 1,2 s is 30 s, half of the sweep's minute. 50 would fill it. 25 is over `MaxPerUser` (20), so one
  user cannot fill a batch.
- **The sweep waits 30 s for the lock.** A full run over today's 7 watches takes at most about 9 s, and over 25 of the dearest
  about 30 s. When a full run's logged `DurationSeconds` passes 30 s, take up the last rejected alternative in ADR 0216: the
  advertisers read once and passed to each query, 67 ms instead of 1,2 s.
- **The full run waits 15 minutes**, a quarter of its hour.

## Every run

p95 median in ms. A = only this user's criteria, B = among 200 others.

| Run | Index | Control | Everyday A | Everyday B | AtBound 2 500 | FarTail, all stated |
|---|---|---|---:|---:|---:|---:|
| 1 | none | no | 292,5 (worst 472,7) | 271,2 (317,1) | 1 027,0 | 1 043,0 |
| 2 | status first | no | 147,9 (166,0) | 158,2 (229,9) | 396,9 | 665,1 |
| 3 | employer first | no | 124,9 (149,0), 3 × 20 | — | 274,5 | — |
| 4 | employer first | no | 176,1 (183,4) | 255,9 (715,9) | 444,2 | 791,3 |
| 5 | employer first | yes | 135,0 (calm 143,8) | too few calm | 423,2 | 979,4 |
| 6 | employer first | yes | — | 124,0 (131,3) | — | — |

Run 4 was the most disturbed: in its comparison the everyday list read 636,5 without the index and 463,3 with it.

## Measure again

```bash
dotnet build tests/Jobbliggaren.Api.IntegrationTests
tests/Jobbliggaren.Api.IntegrationTests/bin/Debug/net10.0/Jobbliggaren.Api.IntegrationTests.exe \
  -class "Jobbliggaren.Api.IntegrationTests.CompanyWatches.CriterionListLatencyMeasurement" \
  -explicit on -showLiveOutput -noColor
```

About 17 minutes. `dotnet test` prints nothing for a test that passes.
