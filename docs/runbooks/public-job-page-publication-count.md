# The count before a job ad is published — S2-P3 (#2090, ADR 0160 D9.1)

**What it is.** A count of personnummer-shaped tokens in the five values the public job page prints for a **listed** job ad (the
title, the description, the company name, the link and, since #2214 PR 1b, the application link), taken on the production box before the page goes live. **Counts only**
(CLAUDE.md §9.2 (a)): no id, no text and no token is ever printed, and nothing is written down but the numbers and the date.

**The gate.** `validated_ads` / `any` must read **0**. A personnummer on a public, indexed page is Blocker-class (ADR 0160 D9.1,
dataskyddslagen 3 kap. 10 §), and a sole trader's organisation number is their personnummer (#841). More than 0 means the page does not
go live: wait for the next nightly snapshot (`sync-platsbanken-snapshot`, 02:00 UTC) and count again. The snapshot upserts every record and
`JobAd.ApplyContactRedaction` masks a personnummer in title and description each time, so no backfill is needed for a listed ad (Klas,
2026-10-11, waived S2-P2). A count that stays above 0 after a nightly run is a defect in the scrub, and its PR merges first. **The link is never masked at import**, so a token there stays until the ad leaves the listed set; if one is counted, that is a finding of its own,
not a reason to wait for the next run. The application link is refused at import when a validated personnummer shows in any of its
readings (`ApplicationUrl.FromSource`, since #2214 PR 1b). A link stored before that can hold one in a decoded reading until its ad is next
updated, and the public read runs the rule again (`PublicApplicationLink`).

**The gate measures the stock, not the flow.** It reads what is in the table on the day. An ad imported after go-live with a token in a
form #2123 describes (a space around the hyphen, `.`, `/`, `_`) is published unmasked and nothing here sees it. `security-auditor` therefore
requires #2123 merged and live, and a nightly run after it, before the page goes live, and this count taken on that release (ADR 0166 D4 W3, D11).

**When.** After the first nightly snapshot that ran on a release containing #2123 and #2120, and **on the day of the merge** that makes the
page live. A reading is never inherited from an earlier row of this table.

## Who may run it, and how

Klas's standing rule (CLAUDE.md §9.2): an agent session may read the box over SSH when what it reads is counts. This query prints
counts grouped by a field name and nothing else. Run it so that nothing else can reach the transcript: a failed run prints **nothing**
and the session reports the failure, not an error message (a database error can echo a value).

```bash
ssh jp-vps 'sudo docker exec -i jobbliggaren-postgres psql -U postgres -d jobbliggaren -tA -F " | " -q -v ON_ERROR_STOP=1' \
  < docs/runbooks/public-job-page-publication-count.sql 2>/dev/null
```

The statement is read-only, takes a `statement_timeout` of 180 s, and reads each listed ad's five fields once per shape, the application link twice.

## What it counts

- **listed** is the publication predicate's (`JobAdPublication.Classify`, ADR 0160 D2): imported from the published source
  (`external_source = 'Platsbanken'`, never the user-settable `source`), `status = 'Active'`, and `expires_at` null or `>= now()`.
  A reading with `listed_ads` near 0 is not a reading: it means the table is not the one that was meant.
- **shaped_ads**: an ad with a token of a personnummer *shape*: a run of digits, with the separators the Domain scanner accepts
  (`-`, `+`, a Unicode dash, U+2212, U+FF0D) and the #2123 forms (up to three space or zero-width characters around the separator, up to two separators in a row as in
  `811218 -- 9876` (#2137), `.`, `/`, `_`, split groups such as `81 12 18-9876` and `811218-98 76`). Fullwidth digits are folded to ASCII first, as the scanner does. The context number.
- **validated_ads**: the same, and the token passes the Domain's own test, `Personnummer.TryParse`: month 01-12, day 01-31 or 61-91
  (samordningsnummer), Luhn over the 10 significant digits. **The gate.** It is computed with string comparison and `ascii()`
  arithmetic on digits alone, so no cast can fail on a data value.
- **application_url** and **application_url_decoded**: the application link of every listed ad, as stored and with `%20`, `%2D`, `%2B`,
  `%2E`, `%2F`, `%5F`, `%09` and `%C2%A0` decoded, in either case. Every listed link is counted, not only the ones the public gate admits:
  a 0 over the superset is a 0 over the subset, and a gate in SQL would be a second copy of it (ADR 0166, the amendment for #2214 PR 1b,
  D10 trigger 19 and D11).
- **listed_ads_link_host_not_arbetsformedlingen**: informative. The importer picks an ad's address from three fields, so it is not always
  an Arbetsförmedlingen page; the page labels its link by host (`adSourceLink`) and says "hos Arbetsförmedlingen" only when it is one.

**What it does not see** (so a 0 is a floor of evidence, not a proof): a token split by a line break (the Domain deliberately does not
bridge one, `PersonnummerGapProfile`), a gap wider than three of the listed space and zero-width characters (ADR 0134 D7/R3, accepted), a
character class outside those listed, a token inside an image, and any shape not listed above. Three spellings the scanner's own pattern masks are measured
not to be counted (dry run 2026-10-12): a separator, a space and a separator again (`811218 - -9876`, `811218-- --9876`), and a
zero-width character between two separators (`811218-<ZWSP>-9876`); the query's separator run cannot straddle a gap. The scrub
and its tests are the primary control; this is the measurement of what reached the table anyway.

**Dry run.** The query was last run on 2026-10-12 against an ephemeral Postgres 18.6. The pre-change query first, on the 26-row fixture
of 2026-10-11 (valid plain, spaced, 12-digit, dot, slash, underscore, split groups, fullwidth with U+2212, thin space, fullwidth hyphen,
zero-width and narrow no-break-space around the hyphen, a phone number in front of a valid one, a token in the link; a Luhn-invalid
number, an organisation number, a 13-digit run, an archived, an expired and a non-imported ad): it counted the 23 listed rows and 14
validated description tokens, 1 in a title, 1 in a company name and 2 in a link (18 ads, 20 shaped), and excluded the rest, as on
2026-10-11. The widened query counted the same on the same 26 rows. Then one row per spelling, pre-change query against widened:
`811218--9876`, `811218 -- 9876`, `811218 --9876`, `811218-- 9876`, `811218.-9876`, `811218-/9876`, `19811218 -- 9876`,
`811218<ZWSP>--<ZWSP>9876` and an en dash followed by U+2212 each read 0 shaped and 0 validated before and 1 and 1 after;
`811218--9877` (Luhn-invalid) read 0 and 0 before and 1 shaped and 0 validated after; `811218---9876`, `811218 --- 9876` and
`811218 - - 9876` (three separators, or three visible columns, which the mask does not bridge either) read 0 and 0 in both.
Re-run it against such a fixture after any change to the query.

**Dry run, 2026-10-25 (#2214 PR 1b, the fifth field, blob `ea21c16`).** The 26-row fixture of 2026-10-11 is not kept anywhere, so a 23-row
fixture was rebuilt from the list above (plain, spaced, 12-digit, dot, slash, underscore, split groups, fullwidth with U+2212 in the
description; one valid token each in a title, a company name and a link; a Luhn-invalid number, an organisation number and a 13-digit run)
plus the application link: a valid token as stored, three only in a decoded reading (`%2D`, `%2d`, `%20`), a Luhn-invalid one, a null link,
and an archived, an expired and a non-imported ad carrying a valid token. The query of blob `8c02e37` and the new one read the same for the
four earlier fields: listed 20; shaped 10 in the description, 1 each in the title, the company name and the link; validated 8, 1, 1 and 1.
The new one also read the application link: shaped 2 as stored and 5 decoded, validated 1 and 4. The Luhn-invalid link was shaped and not
validated; the null link and the three unlisted ads were not counted.

## The query

`docs/runbooks/public-job-page-publication-count.sql`

## Record

| Date and time (UTC) | Release / sync run | listed | shaped (any) | validated (any) | title / description / company / url | application link, stored / decoded | link host not AF | Taken by |
|---|---|---|---|---|---|---|---|---|
| 2026-10-12 03:54-03:55 | Release 1627 (`e41eac850`, holds #2137) applied 01:49:35Z; the 02:00 snapshot ran on it, evidenced by `job_ads` autovacuum 02:05:51Z and the miss-tracking write 02:05:51Z (the worker was recreated 03:49Z by 1628, so its log is gone). Query `23cc0a4b9` (blob `297bfe6`) | 39 390 | 177 | **0** | shaped 0 / 177 / 0 / 0; validated 0 / 0 / 0 / 0 | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-12 04:27 | Release 1628 (`9ca862013`, holds #2137), `--status` consistent before (04:27:09Z) and after (04:27:31Z); the 02:00 snapshot ran on 1627 (evidence above). Query blob `8c02e37` (comment-only change from `297bfe6`: the length claim on shaped_ads removed) | 39 409 | 177 | **0** | shaped 177 in the description, no row printed for the others; validated: no row printed (0) | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-12 05:15 | Release 1628 (`9ca862013`), `--status` consistent before (05:14:58Z) and after (05:15:14Z), the merge day; same query blob `8c02e37` | 39 415 | 177 | **0** | shaped 177 in the description; validated: no row printed (0) | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-18 01:27 | Release 1636 (`d7b242b12`), `--status` consistent (01:27:54Z); the S4 merge day (ADR 0166 Amendment 2026-10-18 (ix)); same query blob `8c02e37` | 42 223 | 231 | **0** | shaped 231 in the description; validated: no row printed (0) | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-18 17:12 | Release 1641 (`c14ac57a1`), `--status` consistent before (17:12:17Z) and after (17:12:44Z); the S5 merge day (ADR 0166, the amendment for S5, D11); same query blob `8c02e37` | 42 295 | 231 | **0** | shaped 231 in the description; validated: no row printed (0) | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-24 03:18 | Release sequence 1657 (source `515b7424b`), `--status` consistent before (03:17:58Z) and after (03:18:18Z); the S6b merge day (ADR 0166, the amendment for S6b, D11); same query blob `8c02e37` | 43 602 | 215 | **0** | shaped 215 in the description; validated: no row printed (0) | not counted (before #2214 PR 1b) | 0 | Claude Code |
| 2026-10-25 21:27 | Release sequence 1671 (source `10ff4274b`), `--status` consistent before (21:27:20Z) and after (21:27:39Z); the #2214 PR 1b merge day (ADR 0166, the amendment for 1b, D11); query blob `ea21c16` | 43 436 | 825 | **0** | shaped 213 in the description; validated: no row printed (0) | shaped 660 / 660; validated: no row printed (0) | 0 | Claude Code |
| 2026-11-20 07:24-07:25 | Release sequence 1675 (source `354e4a926`), `--status` consistent before (07:24:50Z) and after (07:25:30Z); the #2260 junior list's merge day (ADR 0166, the amendment of 2026-11-19, D11); query blob `ea21c16` | 43 431 | 801 | **0** | shaped 219 in the description; validated: no row printed (0) | shaped 626 / 626; validated: no row printed (0) | 0 | Claude Code |
| 2026-11-20 15:00-15:01 | Release sequence 1679 (source `2565c0275`), `--status` consistent before (15:00:32Z) and after (15:01:03Z); the #2264 junior list's merge day (ADR 0166, the amendment of 2026-11-20, D11); query blob `ea21c16` | 45 007 | 828 | **0** | shaped 222 in the description; validated: no row printed (0) | shaped 652 / 652; validated: no row printed (0) | 0 | Claude Code |
| 2026-11-21 21:42-21:43 | Release sequence 1684 (source `51f1409a3`), `--status` consistent before (21:42:34Z) and after (21:43:43Z); the #2284 merge day (ADR 0166, the amendment of 2026-11-21, item 6); query blob `ea21c16` | 44 097 | 804 | **0** | shaped 209 in the description; validated: no row printed (0) | shaped 639 / 639; validated: no row printed (0) | 0 | Claude Code |
| 2026-11-22 11:46-11:47 | Release sequence 1687 (source `455500ab9`), `--status` consistent before (11:46:44Z) and after (11:47:07Z); the #2293 PR 1 merge day (ADR 0166, the Amendment 2026-11-22, D11); query blob `ea21c16` | 43 697 | 796 | **0** | shaped 205 in the description; validated 0 | shaped 635 / 635; validated 0 | 0 | Claude Code |
| 2026-12-07 07:15 | Release sequence 1732 (source `784234ada`), `--status` consistent before (07:15:14Z) and after (07:16:02Z); the #2297 merge day (ADR 0166, the Amendment 2026-12-06, D11); query blob `ea21c16` | 39 304 | 648 | **0** | shaped 154 in the description; validated 0 | shaped 518 / 518; validated 0 | 0 | Claude Code |

The record is also posted on [#2090](https://github.com/klasolsson81/jobbliggaren/issues/2090) with the same date.

## The junior list's floor — the merge-day reading (#2293)

ADR 0166's Amendment 2026-11-22 (D11) adds a reading to the merge day of a change to `/junior`'s indexed view, taken at the same
minute as the count above and run the same way:

```bash
ssh jp-vps 'sudo docker exec -i jobbliggaren-postgres psql -U postgres -d jobbliggaren -tA -F " | " -q -v ON_ERROR_STOP=1' \
  < docs/runbooks/junior-list-floor-count.sql 2>/dev/null
```

`docs/runbooks/junior-list-floor-count.sql` computes the floor's own definition of an employer (`PublicListFloor`; ADR 0166, the
Amendment 2026-11-22) over the list's base, in a read-only transaction, and prints five labelled lines: N and E as national totals,
"E under 25" in place of E and `s_ok` below 25, `s_ok` only as `true` or `false`, the outcome, and how many kommuner would meet the
floor on their own. `JuniorItJobAdQueryReadTests` runs the file over its seeds and asserts that it gives the port's answer.

What may be written down from it: those five values. Never the largest employer's count or share, a grouping per employer, a top
count, or E's separate terms (security-auditor, 2026-11-22).

At the same minute, three totals more and one anonymous read:
- What the measured envelope is compared with (ADR 0190; ADR 0064's amendment for #2293, r4): the listed ads in the Data/IT field,
  the ads in the field's groups of any status, and the rows of `job_ad_junior_assessments`, one total per line:
  ```bash
  ssh jp-vps 'sudo docker exec -i jobbliggaren-postgres psql -U postgres -d jobbliggaren -tA -q -v ON_ERROR_STOP=1' 2>/dev/null <<'SQL'
  BEGIN TRANSACTION READ ONLY;
  WITH grp AS (SELECT concept_id FROM taxonomy_concepts WHERE parent_concept_id = 'apaJ_2ja_LuF' AND kind = 'OccupationGroup')
  SELECT count(*) FROM job_ads
  WHERE external_id IS NOT NULL AND external_source = 'Platsbanken' AND status = 'Active'
    AND (expires_at IS NULL OR expires_at >= now()) AND occupation_group_concept_id IN (SELECT concept_id FROM grp)
  UNION ALL SELECT count(*) FROM job_ads WHERE occupation_group_concept_id IN (SELECT concept_id FROM grp)
  UNION ALL SELECT count(*) FROM job_ad_junior_assessments;
  ROLLBACK;
  SQL
  ```
- The delivered default view, read anonymously: its total and its robots value, which must equal the floor's outcome. No row is
  printed:
  `curl -s https://jobbliggaren.se/junior | grep -oE 'id="junior-count" class="jp-results-count"><b>[^<]*|<meta name="robots" content="[^"]*"'`

| Date and time (UTC) | Release | N | E | `s_ok` | Floor holds | Kommuner meeting the floor | In the field: listed / any status | Assessment rows | `/junior`: total, robots | Taken by |
|---|---|---|---|---|---|---|---|---|---|---|
| 2026-11-22 11:47 | Release sequence 1687 (source `455500ab9`), `--status` consistent before and after; query blob `520b458` | 148 | 71 | true | true | 0 | 2 870 / 12 284 | 2 978 | 148; `noindex, follow`, because release 1687 predates the floor | Claude Code |
| 2026-11-22 13:53:50–13:53:53 | Release 1688 (source `a42dadc1a`), PR 1's reading after the deploy; the `--status` check and the query blob are not recorded here | 145 | 70 | true | true | 0 | not recorded | not recorded | 145; `index, follow` | not recorded |
| 2026-12-07 07:15:50–07:15:52 | Release sequence 1732 (source `784234ada`), `--status` consistent before and after; the #2297 merge day; query blob `520b458` | 101 | 57 | true | true | 0 | 2 452 / 13 791 | 4 488 | 101; `index, follow` | Claude Code |

## After the merge — what is read, and what is not

The page is live for everyone, and every successful view of it is a `job_ads` row. A check that prints a title, an `og:` value or an `<h1>` is
a read of §9.2 (b) data, so the live check prints **none** of them.

1. Three pipelines, each printing only what the step allows (the canonical href holds only the uuid; titles, descriptions and company names are
   counted with `grep -c`, never printed):
   - `curl -s -o /dev/null -D - https://jobbliggaren.se/jobb/<uuid> | grep -iE '^(HTTP/|cache-control|x-robots-tag)'`
   - `curl -s https://jobbliggaren.se/jobb/<uuid> | grep -o 'rel="canonical" href="[^"]*"'`
   - `curl -s https://jobbliggaren.se/jobb/<uuid> | grep -c '<h1'`
2. **The uuid is chosen by Klas** (copied from his own signed-in view, an ad he picks) or comes from a query that returns an id and nothing else.
   An agent never lists ads to find one.
3. A random uuid must answer **404**, and `/robots.txt` must show every crawler in `app/robots.ts`'s training group blocked and `/jobb/` not disallowed.
4. **URL Inspection (the live test) is Klas's, in his own browser**, never an agent's, and never with an account signed in on the box (CLAUDE.md §9.2 (d)).
