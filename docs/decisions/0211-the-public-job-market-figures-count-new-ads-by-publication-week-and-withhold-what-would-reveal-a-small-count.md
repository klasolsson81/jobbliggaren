# ADR 0211 — The public job market figures count new ads by publication week, and withhold what would reveal a small count

**Date:** 2026-12-24
**Status:** Accepted
**Deciders:** Klas Olsson (start of #2485, 2026-12-24) · `security-auditor` (the floor, 2026-10-18, #2090)
**Related:** ADR 0106 (erasure) · ADR 0160 (`JobAdPublication`) · ADR 0174 (a snapshot held by the Api) · ADR 0154 (the Redis ACL)

## Context

`/insikter` publishes figures about the job market, computed from `job_ads` without AI, for anyone to read, cite and
download. `security-auditor` set a floor for such figures before they were built. Every published number is at least ten. No
hidden number may be worked out from the published ones. There is no employer dimension and nothing finer than län ×
occupation group × week. No figure counts ended, removed or erased ads, and no published cell changes when an ad is erased
or archived.

## Decision

1. **New ads by publication week**, not ads open now. A count over `PublishedAt`, län, occupation group, `Remote` and the
   import source reads only what `Erase()` and `Archive()` keep, so neither can move it. A count of open ads would. Ads
   of every status count the same, and an ad written by hand is never counted.
2. **The window** is the 12 newest complete ISO weeks, from Swedish midnight on Monday. The period for occupation groups is
   the newest 4. A län or group that is missing or unknown to the taxonomy is counted as none, never dropped, so sums hold.
3. **A cell is `exact`, `belowThreshold` (under ten, zero included) or `withheld`** (ten or more, hidden to protect another).
   Group lists and the län × group file carry exact cells only.
4. **What is withheld is computed, not a rule of thumb.** The tables form one closed chain in which every count leaves one
   sum and enters another, also the counts no surface shows: no län, no group, not remote. The tables a reader cannot rule
   out are then the circulations of a network, and `SmallCellSuppression` reads each small cell's range from it. For every
   count of 1 to 9, the published numbers add nothing to what the labels say: no narrower range, and no sign that a group of
   hidden cells holds fewer than ten together. When a number stands in the way, the path that hides the fewest ads is
   withheld.
5. **The Api counts and holds the result in memory**, as it does the listed ads (ADR 0174). A check every five minutes
   counts when nothing is published, when a new Swedish Monday has closed a week, and daily at 04:10 UTC, after the night's
   import. The start of the Api does not wait for it. A failed count keeps the previous figures and is tried again at the
   next check. Figures older than eight days, or stamped ahead of the clock, are not served. Nothing published is a 503 with
   `Retry-After`, never a 404 or zeros.
6. **The true counts never leave the call that read them.** They are not kept, logged or returned.

## Consequences

- No migration, no new Redis key and no server step.
- Checking one sum at a time ("a row that hides one cell must hide two") is not enough. A hidden cell that alone joins two
  groups of hidden cells is the difference of their sums, and two cells labelled "under ten" that add up to 18 are both 9.
  The tests hold both cases.
- Counted on the production database on 2026-12-24: 11,000 to 13,000 new ads a week, and in the period 1,069 län × group
  cells of at least ten against 3,606 of 1 to 9. The rule works mostly in that table.
- The stronger rule costs little. In a simulation with 22 län rows, 401 groups and 4,000 to 15,000 ads a week, no national,
  weekly or remote number was withheld, and at most 3 national group counts and 12 of about 1,000 län × group counts. At 1,500
  ads a week, 16 of 247 län-week numbers and 2 of 22 län totals were.
- Every release restarts the Api, so it counts again. A past week can therefore move by a few ads within a day, when the
  source imported late or corrected an ad. `computedAt` is the stamp that tells two versions apart, and the page shows it.
- **What the floor does not cover.** A reader who saves every day's figures can compare them, and a late import or a
  correction can move a cell across ten. A reader who knows the algorithm can reason about why a certain cell was withheld.
  Other public pages show counts of open ads, which are another measure and are not weighed here. A zero is not protected:
  that there were no ads says nothing about anyone's ad.

## Alternatives considered

- **Open ads per day.** It is what most readers would expect, but an erasure would show in it.
- **The Worker counts and Redis holds the result**, as for the landing page. The production ACL grants exact keys, so a new key
  stops every release until Klas has re-published the ACL.
- **Round or add noise to every number.** The figures could no longer be checked against the table or added up.
- **Count per request.** It would put twelve grouped reads behind an anonymous address.
